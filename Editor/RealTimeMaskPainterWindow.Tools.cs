using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Yuwanovo.MaskPainter
{
    public sealed partial class RealTimeMaskPainterWindow
    {
        private enum MaskTool
        {
            Brush = 0,
            Eraser = 1,
            QuickSelection = 2,
            Lasso = 3,
            Marquee = 4,
            Gradient = 5,
            MagicWand = 6,
            Pen = 7,
            Eyedropper = 8,
            // v0.12.13：移动工具（移动图层 / 移动组）
            Move = 9
        }

        private enum PenDragKind
        {
            None = 0,
            NewAnchor = 1,
            Anchor = 2,
            HandleIn = 3,
            HandleOut = 4,
            // v0.12.2：拖动已有锚点拉出/调整对称曲线手柄（PS 钢笔语义）；Ctrl+拖动仍为移动锚点（Anchor）。
            AnchorCurve = 5,
            // v0.12.2：直接拖动闭合路径的某一段曲线（含最后一段）调整曲率。
            Segment = 6
        }

        private sealed class PenAnchor
        {
            public Vector2 pos;
            public Vector2 inHandle;
            public Vector2 outHandle;
            public bool smooth = true;
        }

        private const int SelectionOverlaySize = 1024;
        private const int PenOverlaySize = 1024;
        private const float PenSnapPixels = 14f;
        private const float PenAnchorHitPixels = 8f;
        private const float PenHandleHitPixels = 7f;
        private const float PenSegmentHitPixels = 6f;

        private MaskTool _tool = MaskTool.Brush;
        // v0.12.13：移动工具状态。0=移动图层（仅选中/激活像素层），1=移动组（所选/激活项所属分组，整组移动）。
        private int _moveTargetMode;
        private bool _moveCandidate;
        private bool _moveActive;
        private Vector2 _moveStartMouse;
        private readonly List<MaskLayerNode> _moveLayers = new List<MaskLayerNode>();
        private readonly List<Vector2Int> _moveStartPositions = new List<Vector2Int>();
        private string _moveLabel = "移动图层";
        private int _wandTolerance = 32;
        private bool _wandContiguous = true;
        private bool _wandAntiAlias = true;
        private Color32[] _basePixels;
        private Texture2D _basePixelsFor;
        // v0.12.3：底图已作为默认图层内容（所选贴图/图片层）。此时 _basePixels 仅作“原图参考”（吸管/魔棒/快速选择），
        // 不再作为独立底图参与合成/导出/实时预览；底图内容就是 isBaseLayer 图层。
        private bool _baseIsLayer;

        private byte[] _selection;
        private bool _hasSelection;
        private int _selectionCount;
        private Texture2D _selectionOverlay;
        private Color32[] _selectionOverlayPixels;
        private readonly List<int> _selectionEdgeIndices = new List<int>();
        private int _antsPhase;
        private double _lastAntsTime;
        // v0.12.6：选区覆盖层来源（检测选区数组/尺寸变化，强制重算边并彻底清空旧蚂蚁线，避免旧边界/重影残留）
        private byte[] _selectionOverlaySource;
        private int _selectionOverlayMaskW;
        private int _selectionOverlayMaskH;

        private readonly List<List<PenAnchor>> _penContours = new List<List<PenAnchor>>();
        private readonly List<PenAnchor> _penCurrent = new List<PenAnchor>();
        private Texture2D _penOverlay;
        private Color32[] _penOverlayPixels;
        private PenDragKind _penDragKind = PenDragKind.None;
        private int _penDragContour = -1;
        private int _penDragAnchor = -1;
        private int _penDragSegment = -1;
        private Vector2 _penDragOffset;
        private Rect _penDrawRect;
        private Vector2 _penDragStartUv;
        private Vector2 _penDragStartPos;
        private Vector2 _penDragStartIn;
        private Vector2 _penDragStartOut;
        private bool _penDragStartSmooth = true;
        private Vector2 _penDragSegAIn, _penDragSegAOut, _penDragSegBIn, _penDragSegBOut;
        private bool _penDragSegASmooth = true, _penDragSegBSmooth = true;
        private bool _penDragWasNewAnchor;
        private bool _penUndoPushed;

        private void InitializeTools()
        {
            EditorApplication.update -= OnEditorUpdate;
            EditorApplication.update += OnEditorUpdate;
        }

        private void CleanupTools()
        {
            EditorApplication.update -= OnEditorUpdate;
            EditorApplication.delayCall -= FlushPendingColorPicker;
            MaskPainterColorPickerWindow.CloseForOwner(this);
            DestroySelectionOverlay();
            DestroyPenOverlay();
            CleanupSelectionTools();
            _selection = null;
            _selectionEdgeIndices.Clear();
            _hasSelection = false;
            _selectionCount = 0;
            _penContours.Clear();
            _penCurrent.Clear();
            ResetPenDrag();
            InvalidateBasePixels();
        }

        private void OnEditorUpdate()
        {
            UpdateHudTick();
            UpdateAutoSaveTick();
            TrimUndoIfSettingsChanged();
            OnEditorUpdatePreviewTick();
            if (_strokeActive) return; // 笔画拖动期间跳过选区蚂蚁线重建/额外重绘，避免 10Hz 叠加卡顿
            if (!_hasSelection) return;
            // 聚焦/鼠标悬停时 10Hz；失焦且无悬停时降频到 4Hz：既不冻结观感，也减少后台空转。
            bool engaged = EditorWindow.focusedWindow == this || EditorWindow.mouseOverWindow == this;
            double interval = engaged ? 0.10 : 0.40;
            double now = EditorApplication.timeSinceStartup;
            if (now - _lastAntsTime < interval) return;
            _lastAntsTime = now;
            _antsPhase = (_antsPhase + 1) % 32;
            RebuildSelectionOverlay(false);
            Repaint();
        }

        private void InvalidateBasePixels()
        {
            _basePixels = null;
            _basePixelsFor = null;
        }

        private void ResetSelectionAndPen()
        {
            _selection = null;
            _selectionEdgeIndices.Clear();
            _hasSelection = false;
            _selectionCount = 0;
            DestroySelectionOverlay();
            _penContours.Clear();
            _penCurrent.Clear();
            ResetPenDrag();
            DestroyPenOverlay();
            ResetSelectionToolState();
            ClearQuickExpandContext();
        }

        private void DestroySelectionOverlay()
        {
            if (_selectionOverlay != null)
            {
                DestroyImmediate(_selectionOverlay);
                _selectionOverlay = null;
            }
            _selectionOverlayPixels = null;
            _selectionOverlaySource = null;
            _selectionOverlayMaskW = 0;
            _selectionOverlayMaskH = 0;
        }

        private void DestroyPenOverlay()
        {
            if (_penOverlay != null)
            {
                DestroyImmediate(_penOverlay);
                _penOverlay = null;
            }
            _penOverlayPixels = null;
        }

        // ------------------------------------------------------------
        // 左侧竖向工具栏 / 工具选项 UI
        // ------------------------------------------------------------

        private void DrawVerticalToolColumn()
        {
            using (new EditorGUILayout.VerticalScope())
            {
                GUILayout.Space(2f);
                DrawToolGroupLabel("移动");
                DrawToolButton(MaskTool.Move, "移动", "V / 移动：拖动移动所选内容（工具选项可切换“移动图层”/“移动组”）；只影响目标图层，不误动其他图层；可 Alt+Z 撤销");
                GUILayout.Space(4f);
                DrawToolGroupLabel("绘制");
                DrawToolButton(MaskTool.Brush, "画笔", "B / 画笔：前景色绘制；Shift+左键用背景色；Alt+左键吸色；有选区只画选区内");
                DrawToolButton(MaskTool.Eraser, "橡皮", "E / 橡皮擦：按住擦除当前层 alpha；Alt+左键吸色；有选区只擦选区内");
                GUILayout.Space(4f);
                DrawToolGroupLabel("选区");
            DrawToolButton(MaskTool.QuickSelection, "快速选择", "Q / 快速选择：贴图有 UV 网格时，单击发撮直接选中所在 UV 区域（UV 岛）；无 UV 时按住涂抹按颜色选取；Shift 加选 / Alt 减选");
                DrawToolButton(MaskTool.Lasso, "套索", "L / 套索：按住自由描边，松开自动闭合成选区；Shift 加选 / Alt 减选");
                DrawToolButton(MaskTool.Marquee, "选框", "M / 矩形·椭圆选框：拖出选区；Shift 拖拽=等边正方形（像素等宽高）；Alt 减选；新建/加选/减选用工具选项");
                DrawToolButton(MaskTool.MagicWand, "魔棒", "W / 魔棒：点击原图按颜色建立选区");
                DrawToolButton(MaskTool.Pen, "钢笔", "P / 钢笔：贝塞尔路径转选区");
                GUILayout.Space(4f);
                DrawToolGroupLabel("颜色 / 填充");
                DrawToolButton(MaskTool.Gradient, "渐变", "G / 渐变：拖动定义方向，松手新建渐变图层；只在选区内生效");
                DrawToolButton(MaskTool.Eyedropper, "吸管", "I / 吸管：十字准星精确取色（悬停预览色块/hex；可切 合成结果/当前图层/原图、1×1/3×3/5×5）→前景色；Shift+点击→背景色；画笔/橡皮 Alt+左键也可吸色");
                GUILayout.Space(4f);
                GUILayout.Label("工具", EditorStyles.centeredGreyMiniLabel);
            }
        }

        private void DrawToolGroupLabel(string label)
        {
            GUILayout.Label(label, EditorStyles.centeredGreyMiniLabel);
            GUILayout.Space(1f);
        }

        private void DrawToolButton(MaskTool tool, string label, string tooltip)
        {
            bool active = _tool == tool;
            Color previous = GUI.backgroundColor;
            if (active) GUI.backgroundColor = new Color(0.25f, 0.55f, 0.95f, 1f);
            else GUI.backgroundColor = new Color(0.34f, 0.34f, 0.36f, 1f);
            if (GUILayout.Button(new GUIContent(label, tooltip), GUILayout.Width(56f), GUILayout.Height(36f)))
            {
                SelectTool(tool);
            }
            GUI.backgroundColor = previous;
        }

        /// <summary>切换当前工具（左侧竖排按钮与工具快捷键共用）。</summary>
        private void SelectTool(MaskTool tool)
        {
            if (_transformActive) ConfirmTransform();
            if (_tool == tool) return;
            ResetSelectionToolState();
            _tool = tool;
            _strokeActive = false;
            _hasLastUv = false;
            ResetPenDrag();
            Repaint();
        }

        // ------------------------------------------------------------
        // v0.12.13：移动工具（移动图层 / 移动组）
        // 只移动明确目标；组模式递归移动组内全部像素叶子，不会误动未选中的其他图层/分组。
        // ------------------------------------------------------------

        private void DrawMoveToolOptions()
        {
            EditorGUILayout.LabelField("移动工具", EditorStyles.boldLabel);
            _moveTargetMode = GUILayout.Toolbar(_moveTargetMode, new[] { "移动图层", "移动组" });
            if (_moveTargetMode == 0)
                EditorGUILayout.LabelField("移动图层：拖动只移动当前选中的像素图层（多选则一起移动）；分组不会被单层移动带动，其他图层不动。", EditorStyles.wordWrappedMiniLabel);
            else
                EditorGUILayout.LabelField("移动组：选中分组→整组移动；选中组内像素层→移动其所在分组；选中根层→只移动该层。只动目标组内像素图层。", EditorStyles.wordWrappedMiniLabel);
            if (_activeLayer != null)
                EditorGUILayout.LabelField("当前层：" + ShortenName(_activeLayer.name, 18) + (_moveTargetMode == 1 ? "（按所属分组解析）" : ""), EditorStyles.miniLabel);
            EditorGUILayout.LabelField("按住左键在画布拖动；Shift 拖动=仅水平/垂直；Alt+Z 撤销。", EditorStyles.wordWrappedMiniLabel);
        }

        private MaskLayerNode FindParentGroupRec(List<MaskLayerNode> nodes, MaskLayerNode target, MaskLayerNode parent)
        {
            if (nodes == null) return null;
            for (int i = 0; i < nodes.Count; i++)
            {
                MaskLayerNode n = nodes[i];
                if (n == null) continue;
                if (n == target) return parent;
                if (n.isGroup && n.children != null)
                {
                    MaskLayerNode r = FindParentGroupRec(n.children, target, n);
                    if (r != null) return r;
                }
            }
            return null;
        }

        private void CollectMoveLeaves(MaskLayerNode n, List<MaskLayerNode> result, HashSet<MaskLayerNode> seen)
        {
            if (n == null) return;
            if (n.isGroup)
            {
                if (n.children != null) for (int i = 0; i < n.children.Count; i++) CollectMoveLeaves(n.children[i], result, seen);
                return;
            }
            if (HasLayerPixels(n) && !IsLayerEffectivelyEmpty(n) && seen.Add(n)) result.Add(n);
        }

        private bool PrepareMoveTargets()
        {
            _moveLayers.Clear();
            _moveStartPositions.Clear();
            _moveLabel = _moveTargetMode == 0 ? "移动图层" : "移动组";
            var top = GetTopLevelSelectionInDisplayOrder();
            if (top.Count == 0)
            {
                if (_selectedNode != null) top.Add(_selectedNode);
                else if (_activeLayer != null) top.Add(_activeLayer);
            }
            if (top.Count == 0)
            {
                SetStatus("移动：请先选中图层或分组。", MessageType.Warning);
                return false;
            }
            var seen = new HashSet<MaskLayerNode>();
            if (_moveTargetMode == 0)
            {
                bool hadGroup = false;
                for (int i = 0; i < top.Count; i++)
                {
                    MaskLayerNode n = top[i];
                    if (n == null) continue;
                    if (n.isGroup) { hadGroup = true; continue; }
                    CollectMoveLeaves(n, _moveLayers, seen);
                }
                if (_moveLayers.Count == 0)
                {
                    SetStatus(hadGroup ? "移动图层：当前选中的是分组；请切换到“移动组”，或选中一个像素图层。" : "移动图层：所选图层没有可移动的像素内容。", MessageType.Warning);
                    return false;
                }
            }
            else
            {
                var targets = new HashSet<MaskLayerNode>();
                for (int i = 0; i < top.Count; i++)
                {
                    MaskLayerNode n = top[i];
                    if (n == null) continue;
                    if (n.isGroup) targets.Add(n);
                    else
                    {
                        MaskLayerNode pg = FindParentGroupRec(_layerRoots, n, null);
                        targets.Add(pg ?? n);
                    }
                }
                foreach (MaskLayerNode t in targets) CollectMoveLeaves(t, _moveLayers, seen);
                if (_moveLayers.Count == 0)
                {
                    SetStatus("移动组：所选分组内没有可移动的像素图层。", MessageType.Warning);
                    return false;
                }
            }
            for (int i = 0; i < _moveLayers.Count; i++) _moveStartPositions.Add(new Vector2Int(_moveLayers[i].x, _moveLayers[i].y));
            return true;
        }

        private void HandleMoveMouseDown(Event e)
        {
            _moveActive = false;
            _moveStartMouse = e.mousePosition;
            _moveCandidate = PrepareMoveTargets();
            if (_moveCandidate)
            {
                SetStatus(_moveLabel + "：已选 " + _moveLayers.Count + " 个像素层，拖动以移动。", MessageType.Info);
                Repaint();
            }
        }

        private void HandleMoveMouseDrag(Vector2 mouse, float displayScale, bool shift)
        {
            if (!_moveCandidate || _moveLayers.Count == 0) return;
            Vector2 delta = mouse - _moveStartMouse;
            if (!_moveActive)
            {
                if (delta.sqrMagnitude < 4f) return;
                PushLayerStructureUndo(_moveLabel);
                _moveActive = true;
            }
            float scale = Mathf.Max(1e-4f, displayScale);
            float fdx = delta.x / scale;
            float fdy = -delta.y / scale;
            if (shift)
            {
                if (Mathf.Abs(fdx) >= Mathf.Abs(fdy)) fdy = 0f;
                else fdx = 0f;
            }
            int dx = Mathf.RoundToInt(fdx);
            int dy = Mathf.RoundToInt(fdy);
            for (int i = 0; i < _moveLayers.Count; i++)
            {
                MaskLayerNode n = _moveLayers[i];
                Vector2Int s = _moveStartPositions[i];
                n.x = s.x + dx;
                n.y = s.y + dy;
            }
            MarkEdited();
            Repaint();
        }

        private void HandleMoveMouseUp()
        {
            if (_moveCandidate && _moveActive && _moveLayers.Count > 0 && _moveStartPositions.Count == _moveLayers.Count)
            {
                int dx = _moveLayers[0].x - _moveStartPositions[0].x;
                int dy = _moveLayers[0].y - _moveStartPositions[0].y;
                SetStatus(_moveLabel + "：已移动 " + _moveLayers.Count + " 个像素层（Δ " + dx + ", " + dy + " px）。", MessageType.Info);
            }
            _moveCandidate = false;
            _moveActive = false;
            _moveLayers.Clear();
            _moveStartPositions.Clear();
            Repaint();
        }

        private void CancelMoveGesture()
        {
            _moveCandidate = false;
            _moveActive = false;
            _moveLayers.Clear();
            _moveStartPositions.Clear();
        }

        private void DrawBrushToolOptions(bool eraser = false)
        {
            EditorGUILayout.LabelField(eraser ? "橡皮擦" : "画笔", EditorStyles.boldLabel);
            if (_activeLayer != null)
            {
                EditorGUILayout.LabelField("当前层：" + ShortenName(_activeLayer.name, 14) + (IsLayerEffectivelyVisible(_activeLayer) ? "" : "（已隐藏）"), EditorStyles.miniLabel);
            }
            if (eraser)
            {
                EditorGUILayout.LabelField("按住左键擦除当前图层 alpha（透明=擦掉）；强度=一次擦除量，硬度=边缘；Alt+左键吸色。", EditorStyles.wordWrappedMiniLabel);
                if (_hasSelection) EditorGUILayout.LabelField("当前有选区：橡皮擦只擦选区内；选区外不受影响。", EditorStyles.wordWrappedMiniLabel);
            }
            else
            {
            EditorGUILayout.LabelField("前景 " + ColorHex(_fgColor) + " · 背景 " + ColorHex(_bgColor) + "（左键前景；Shift+左键背景；Alt+左键吸色；右侧色块/调色器调色）", EditorStyles.wordWrappedMiniLabel);
                if (_hasSelection) EditorGUILayout.LabelField("当前有选区：画笔只画选区内；填充/反相/清空也只影响选区内。", EditorStyles.wordWrappedMiniLabel);
            }
            float maxBrush = Mathf.Clamp(Mathf.Min(_maskW, _maskH), 2f, 512f);
            _brush.radiusPixels = EditorGUILayout.Slider("大小(px)", _brush.radiusPixels, 1f, maxBrush);
            _brush.strength = EditorGUILayout.Slider("强度", _brush.strength, 0.05f, 1f);
            _brush.hardness = EditorGUILayout.Slider("边缘硬度", _brush.hardness, 0f, 1f);
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(_undoStack.Count == 0))
                {
                    if (GUILayout.Button("撤销 ×" + _undoStack.Count, GUILayout.Height(22f))) UndoLast();
                }
                using (new EditorGUI.DisabledScope(_redoStack.Count == 0))
                {
                    if (GUILayout.Button(_redoStack.Count > 0 ? "重做 ×" + _redoStack.Count : "重做", GUILayout.Height(22f))) RedoLast();
                }
                if (GUILayout.Button(new GUIContent("反相", "反相当前图层已绘制像素的 RGB（保持透明度）；有选区时只反相选区内"), GUILayout.Height(22f))) InvertMask();
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("填充前景", "用当前前景色填充当前图层；有选区时只填选区内"), GUILayout.Height(22f))) FillMask(true);
                if (GUILayout.Button(new GUIContent("清空当前层", "清空当前图层（其它图层保留）；有选区时只清选区内"), GUILayout.Height(22f))) ClearMaskContent();
            }
        }

        private void DrawMagicWandToolOptions()
        {
            EditorGUILayout.LabelField("魔棒", EditorStyles.boldLabel);
            _wandTolerance = Mathf.RoundToInt(EditorGUILayout.Slider("容差", _wandTolerance, 0, 255));
            _wandContiguous = EditorGUILayout.Toggle("连续", _wandContiguous);
            _wandAntiAlias = EditorGUILayout.Toggle("抗锯齿", _wandAntiAlias);
            EditorGUILayout.LabelField("点击原图任意位置，按颜色相似度选区（取样自原始贴图）。抗锯齿只柔化选区外缘。", EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.LabelField("Shift+点击 = 加选；Alt+点击 = 减选。选区填色用前景/背景色（Alt+Del / Ctrl+Del）。", EditorStyles.wordWrappedMiniLabel);
            if (_hasSelection) EditorGUILayout.LabelField("当前选区：" + _selectionCount + " 像素", EditorStyles.miniLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(_undoStack.Count == 0))
                {
                    if (GUILayout.Button("撤销", GUILayout.Height(22f))) UndoLast();
                }
                using (new EditorGUI.DisabledScope(!_hasSelection))
                {
                    if (GUILayout.Button("取消选区", GUILayout.Height(22f))) DeselectSelection();
                }
            }
        }

        private void DrawPenToolOptions()
        {
            EditorGUILayout.LabelField("钢笔（贝塞尔）", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("单击=角点；拖动=平滑点；点起点闭合。闭合后拖锚点/重合点=调对称手柄；Ctrl+拖锚点=移动；拖路径段=弯曲线段。", EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.LabelField("Alt+点锚点=收出一侧手柄；Alt+拖手柄=单侧；Ctrl+Enter=合并转选区；Esc=取消。", EditorStyles.wordWrappedMiniLabel);
            if (_penContours.Count > 0 || _penCurrent.Count > 0)
            {
                EditorGUILayout.LabelField("路径：" + _penContours.Count + " 条闭合 / 当前 " + _penCurrent.Count + " 个锚点", EditorStyles.miniLabel);
            }
            using (new EditorGUI.DisabledScope(_penCurrent.Count < 2))
            {
                if (GUILayout.Button("闭合当前路径", GUILayout.Height(22f))) CloseCurrentPenContour();
            }
            using (new EditorGUI.DisabledScope(_penContours.Count == 0 && _penCurrent.Count < 2))
            {
                if (GUILayout.Button("转为选区 (Ctrl+Enter)", GUILayout.Height(22f))) ConvertPenPathToSelection();
            }
            using (new EditorGUI.DisabledScope(_penContours.Count == 0 && _penCurrent.Count == 0))
            {
                if (GUILayout.Button("清除全部钢笔路径", GUILayout.Height(22f))) ClearPenPaths();
            }
        }

        // ------------------------------------------------------------
        // 选区 / 填充
        // ------------------------------------------------------------

        private void EnsureBasePixels()
        {
            if (_maskW <= 0 || _maskH <= 0) return;
            if (_basePixels != null && _basePixels.Length == _maskW * _maskH)
            {
                // 导入图片/工程内嵌/PSD 底图：保持，不用目标贴图覆盖。
                if (_baseSource == BaseSourceKind.ImportedImage) return;
                // 透明底图（空白文档）：保持。
                if (_baseSource == BaseSourceKind.None) return;
                // 贴图底图：必须来自当前所选贴图，缓存不匹配时重读（避免切图/恢复后底图不随所选贴图）。
                if (_baseSource == BaseSourceKind.TargetTexture && _basePixelsFor == _targetTexture) return;
            }
            _basePixels = new Color32[_maskW * _maskH];
            if (_targetTexture != null)
            {
                CopyTexturePixels(_targetTexture, _basePixels, _maskW, _maskH);
                _basePixelsFor = _targetTexture;
            }
            else
            {
                _basePixelsFor = null;
            }
        }

        // ------------------------------------------------------------
        // v0.12.3：默认底图层（所选贴图/图片作为图层内容）
        // ------------------------------------------------------------

        private static bool IsPixelArrayTransparent(Color32[] px)
        {
            if (px == null) return true;
            for (int i = 0; i < px.Length; i++) if (px[i].a != 0) return false;
            return true;
        }

        /// <summary>查找默认底图层（isBaseLayer 的像素层，最底优先）。</summary>
        private MaskLayerNode FindBaseLayer()
        {
            return FindBaseLayerRecursive(_layerRoots);
        }

        private static MaskLayerNode FindBaseLayerRecursive(List<MaskLayerNode> nodes)
        {
            if (nodes == null) return null;
            for (int i = nodes.Count - 1; i >= 0; i--)
            {
                MaskLayerNode n = nodes[i];
                if (n == null) continue;
                if (n.isGroup)
                {
                    MaskLayerNode r = FindBaseLayerRecursive(n.children);
                    if (r != null) return r;
                }
                else if (n.isBaseLayer && HasLayerPixels(n))
                {
                    return n;
                }
            }
            return null;
        }

        /// <summary>“原图/底图参考”像素（画布尺寸）：优先默认底图层当前内容，其次独立底图缓存。吸管/魔棒/快速选择使用。</summary>
        private Color32[] ReferenceCanvasPixels()
        {
            if (_maskW <= 0 || _maskH <= 0) return null;
            MaskLayerNode baseLayer = _baseIsLayer ? FindBaseLayer() : null;
            if (baseLayer != null && baseLayer.pixels != null)
            {
                if (baseLayer.x == 0 && baseLayer.y == 0 && baseLayer.w == _maskW && baseLayer.h == _maskH && baseLayer.pixels.Length == _maskW * _maskH)
                    return baseLayer.pixels;
                var canvas = new Color32[_maskW * _maskH];
                int x0 = Mathf.Max(0, baseLayer.x), y0 = Mathf.Max(0, baseLayer.y);
                int x1 = Mathf.Min(_maskW, baseLayer.x + baseLayer.w), y1 = Mathf.Min(_maskH, baseLayer.y + baseLayer.h);
                for (int y = y0; y < y1; y++)
                {
                    int ly = y - baseLayer.y;
                    int row = y * _maskW;
                    for (int x = x0; x < x1; x++)
                        canvas[row + x] = baseLayer.pixels[ly * baseLayer.w + (x - baseLayer.x)];
                }
                return canvas;
            }
            EnsureBasePixels();
            return _basePixels != null && _basePixels.Length == _maskW * _maskH ? _basePixels : null;
        }

        private bool TryGetReferencePixel(int cx, int cy, out Color32 c)
        {
            c = new Color32(0, 0, 0, 0);
            if (_maskW <= 0 || _maskH <= 0 || cx < 0 || cy < 0 || cx >= _maskW || cy >= _maskH) return false;
            MaskLayerNode baseLayer = _baseIsLayer ? FindBaseLayer() : null;
            if (baseLayer != null && HasLayerPixels(baseLayer) && TryGetLayerPixel(baseLayer, cx, cy, out c)) return true;
            EnsureBasePixels();
            if (_basePixels != null && _basePixels.Length == _maskW * _maskH)
            {
                c = _basePixels[cy * _maskW + cx];
                return true;
            }
            return false;
        }

        /// <summary>采样比较底图像素与贴图是否同一图（用于旧工程迁移判定）。</summary>
        private bool BaseMatchesTexture(Color32[] basePx, Texture2D tex)
        {
            if (basePx == null || tex == null || _maskW <= 0 || _maskH <= 0 || basePx.Length != _maskW * _maskH) return false;
            if (tex.width != _maskW || tex.height != _maskH) return false;
            var refPx = new Color32[_maskW * _maskH];
            CopyTexturePixels(tex, refPx, _maskW, _maskH);
            int samples = 0, diffs = 0;
            for (int y = 0; y < _maskH; y += 8)
            {
                int row = y * _maskW;
                for (int x = 0; x < _maskW; x += 8)
                {
                    Color32 a = basePx[row + x], b = refPx[row + x];
                    int d = Math.Max(Math.Max(Math.Abs(a.r - b.r), Math.Abs(a.g - b.g)), Math.Max(Math.Abs(a.b - b.b), Math.Abs(a.a - b.a)));
                    samples++;
                    if (d > 4) diffs++;
                }
            }
            return samples > 0 && diffs * 100 <= samples * 2;
        }

        private static bool PixelsMatchSample(Color32[] a, Color32[] b, int w, int h)
        {
            if (a == null || b == null || a.Length != w * h || b.Length != w * h) return false;
            int samples = 0, diffs = 0;
            for (int y = 0; y < h; y += 8)
            {
                int row = y * w;
                for (int x = 0; x < w; x += 8)
                {
                    Color32 p = a[row + x], q = b[row + x];
                    int d = Math.Max(Math.Max(Math.Abs(p.r - q.r), Math.Abs(p.g - q.g)), Math.Max(Math.Abs(p.b - q.b), Math.Abs(p.a - q.a)));
                    samples++;
                    if (d > 4) diffs++;
                }
            }
            return samples > 0 && diffs * 100 <= samples * 2;
        }

        private MaskLayerNode FindEmptyLayerForBase(MaskLayerNode except = null)
        {
            // 1) 当前活动层为空 → 优先复用（用户看到“图层 N”空白层被贴图替换）
            if (_activeLayer != null && !_activeLayer.isGroup && _activeLayer != except && IsLayerEffectivelyEmpty(_activeLayer) &&
                !IsBaseContentLayer(_activeLayer)) return _activeLayer;
            // 2) 顶层空叶（从最底向上）
            MaskLayerNode r = FindEmptyLeaf(_layerRoots, except, false);
            if (r != null) return r;
            // 3) 分组内空叶
            return FindEmptyLeaf(_layerRoots, except, true);
        }

        private static MaskLayerNode FindEmptyLeaf(List<MaskLayerNode> nodes, MaskLayerNode except, bool insideGroup)
        {
            if (nodes == null) return null;
            for (int i = nodes.Count - 1; i >= 0; i--)
            {
                MaskLayerNode n = nodes[i];
                if (n == null || n == except) continue;
                if (n.isGroup)
                {
                    if (insideGroup)
                    {
                        MaskLayerNode r = FindEmptyLeaf(n.children, except, true);
                        if (r != null) return r;
                    }
                }
                else if (!n.isBaseLayer && IsLayerEffectivelyEmpty(n)) return n;
            }
            return null;
        }

        private static bool IsBaseContentLayer(MaskLayerNode n)
        {
            return n != null && n.isBaseLayer;
        }

        private bool HasAnyNonEmptyLayerExcept(MaskLayerNode except)
        {
            return HasAnyNonEmptyLayerRecursive(_layerRoots, except);
        }

        private static bool HasAnyNonEmptyLayerRecursive(List<MaskLayerNode> nodes, MaskLayerNode except)
        {
            if (nodes == null) return false;
            for (int i = 0; i < nodes.Count; i++)
            {
                MaskLayerNode n = nodes[i];
                if (n == null || n == except) continue;
                if (n.isGroup) { if (HasAnyNonEmptyLayerRecursive(n.children, except)) return true; }
                else if (HasLayerPixels(n) && !IsLayerEffectivelyEmpty(n)) return true;
            }
            return false;
        }

        private void ApplyLayerAsBaseContent(MaskLayerNode layer, Color32[] pixels, int W, int H, string name, bool isBase)
        {
            if (layer == null) return;
            layer.isGroup = false;
            layer.x = 0; layer.y = 0; layer.w = W; layer.h = H;
            layer.pixels = pixels;
            layer.visible = true;
            layer.expanded = true;
            layer.opacity = 255;
            layer.blendMode = MaskBlend.Normal;
            layer.isBaseLayer = isBase;
            layer.thumbnailDirty = true;
            layer.pixelVersion++;
            if (!string.IsNullOrEmpty(name)) layer.name = name;
        }

        private MaskLayerNode AddBaseLayerNode(string name, Color32[] pixels, int W, int H, bool isBase)
        {
            var n = new MaskLayerNode
            {
                id = _nextNodeId++,
                name = string.IsNullOrEmpty(name) ? "底图" : name,
                isGroup = false,
                visible = true,
                expanded = true,
                opacity = 255,
                blendMode = MaskBlend.Normal,
                x = 0, y = 0, w = W, h = H,
                pixels = pixels,
                isBaseLayer = isBase,
                thumbnailDirty = true,
                pixelVersion = 1
            };
            _layerRoots.Add(n); // roots 末尾 = 最底
            return n;
        }

        private string LayerNameForTexture(Texture2D texture)
        {
            string n = texture != null && !string.IsNullOrEmpty(texture.name) ? texture.name : "贴图";
            // 避免与已有普通图层重名（仅用于显示）
            if (FindLayerByName(_layerRoots, n) != null) n += " (底图)";
            return n;
        }

        private static MaskLayerNode FindLayerByName(List<MaskLayerNode> nodes, string name)
        {
            if (nodes == null) return null;
            for (int i = 0; i < nodes.Count; i++)
            {
                MaskLayerNode n = nodes[i];
                if (n == null) continue;
                if (!n.isGroup && n.name == name) return n;
                if (n.isGroup)
                {
                    MaskLayerNode r = FindLayerByName(n.children, name);
                    if (r != null) return r;
                }
            }
            return null;
        }

        /// <summary>
        /// v0.12.3：选贴图/恢复贴图文档时，确保“默认底图层”= 所选贴图：
        /// - 已有 isBaseLayer 层：仅更新参考底图（不覆盖用户编辑）；
        /// - 旧文档（独立底图=贴图/导入图）：把底图迁为图层保留，再把所选贴图作为最底默认层；
        /// - 无底图：复用空白层（如“图层 1/3”）或新增最底默认层。
        /// 完成后 _baseIsLayer=true：合成/导出/实时预览不再叠独立底图（贴图层即底图）。
        /// </summary>
        private bool EnsureSelectedTextureAsDefaultLayer(Texture2D texture)
        {
            if (texture == null || _maskW <= 0 || _maskH <= 0 || !HasValidMaskData()) return false;
            int W = _maskW, H = _maskH;
            Color32[] targetPx = null;
            if (_baseSource == BaseSourceKind.TargetTexture && _basePixels != null && _basePixels.Length == W * H && _basePixelsFor == texture)
                targetPx = _basePixels;
            if (targetPx == null)
            {
                targetPx = new Color32[W * H];
                CopyTexturePixels(texture, targetPx, W, H);
            }
            MaskLayerNode baseLayer = FindBaseLayer();
            if (baseLayer != null)
            {
                _baseIsLayer = true;
                _baseSource = BaseSourceKind.TargetTexture;
                _basePixels = targetPx;
                _basePixelsFor = texture;
                UpdateMaskPreview();
                ApplyRealtimePreviewIfNeeded();
                Repaint();
                return false;
            }
            // 旧版丢失 isBaseLayer 标记但图层内容就是所选贴图（例如被旧版重新保存过的工程）：直接认领该层。
            MaskLayerNode existingMatch = FindLayerMatchingReference(targetPx, W, H);
            if (existingMatch != null)
            {
                existingMatch.isBaseLayer = true;
                existingMatch.thumbnailDirty = true;
                _baseIsLayer = true;
                _baseSource = BaseSourceKind.TargetTexture;
                _basePixels = targetPx;
                _basePixelsFor = texture;
                _dirty = true;
                UpdateMaskPreview();
                ApplyRealtimePreviewIfNeeded();
                Repaint();
                return true;
            }
            Color32[] oldBase = null;
            bool oldBaseIsTarget = false;
            if (_basePixels != null && _basePixels.Length == W * H && !IsPixelArrayTransparent(_basePixels))
            {
                if (_baseSource == BaseSourceKind.TargetTexture && BaseMatchesTexture(_basePixels, texture)) { oldBase = _basePixels; oldBaseIsTarget = true; }
                else if (_baseSource == BaseSourceKind.ImportedImage) oldBase = _basePixels;
            }
            bool changed = false;
            // 非贴图的独立底图（导入/PSD）：先迁为普通图层保留，避免丢数据
            if (oldBase != null && !oldBaseIsTarget)
            {
                string nm = string.IsNullOrEmpty(_docName) ? "底图" : (_docName + " 底图");
                MaskLayerNode importedLayer = FindEmptyLayerForBase(null);
                if (importedLayer != null) ApplyLayerAsBaseContent(importedLayer, oldBase, W, H, nm, false);
                else AddBaseLayerNode(nm, oldBase, W, H, false);
                changed = true;
            }
            Color32[] contentPx = oldBaseIsTarget ? oldBase : targetPx;
            MaskLayerNode reuse = FindEmptyLayerForBase(null);
            MaskLayerNode texLayer;
            if (reuse != null)
            {
                ApplyLayerAsBaseContent(reuse, contentPx, W, H, LayerNameForTexture(texture), true);
                texLayer = reuse;
                changed = true;
            }
            else
            {
                texLayer = AddBaseLayerNode(LayerNameForTexture(texture), contentPx, W, H, true);
                changed = true;
            }
            _baseIsLayer = true;
            _baseSource = BaseSourceKind.TargetTexture;
            _basePixels = targetPx;
            _basePixelsFor = texture;
            if (texLayer != null)
            {
                if (!HasAnyNonEmptyLayerExcept(texLayer))
                {
                    _activeLayer = texLayer;
                    SelectOnly(texLayer);
                }
                else if (_activeLayer == null || _activeLayer.isGroup || !ContainsNode(_layerRoots, _activeLayer))
                {
                    _activeLayer = texLayer;
                }
            }
            if (changed) _dirty = true;
            DestroyAllLayerThumbnails();
            UpdateMaskPreview();
            ApplyRealtimePreviewIfNeeded();
            Repaint();
            return changed;
        }

        private void MagicWandSelectAt(Vector2 uv, bool addToSelection, bool subtractFromSelection)
        {
            if (_maskW <= 0 || _maskH <= 0) return;
            Color32[] refPx = ReferenceCanvasPixels();
            if (refPx == null)
            {
                SetStatus("无法读取原始贴图像素。", MessageType.Warning);
                return;
            }
            int sx = Mathf.Clamp(Mathf.FloorToInt(uv.x * _maskW), 0, _maskW - 1);
            int sy = Mathf.Clamp(Mathf.FloorToInt(uv.y * _maskH), 0, _maskH - 1);
            int count;
            byte[] sel = MaskSelection.MagicWand(refPx, _maskW, _maskH, sx, sy, _wandTolerance, _wandContiguous, _wandAntiAlias, out count);
            if (sel == null || count <= 0)
            {
                SetStatus("魔棒没有选中任何像素。", MessageType.Warning);
                return;
            }
            string action = "魔棒选区";
            if (addToSelection && _hasSelection && _selection != null && _selection.Length == sel.Length)
            {
                _selection = MaskSelection.CombineUnion(_selection, sel);
                _selectionCount = MaskSelection.CountSelected(_selection);
                action = "魔棒加选";
            }
            else if (subtractFromSelection && !addToSelection && _hasSelection && _selection != null && _selection.Length == sel.Length)
            {
                _selection = MaskSelection.CombineSubtract(_selection, sel);
                _selectionCount = MaskSelection.CountSelected(_selection);
                action = "魔棒减选";
                if (_selectionCount <= 0)
                {
                    DeselectSelection();
                    SetStatus("魔棒减选后选区为空。", MessageType.Info);
                    return;
                }
            }
            else
            {
                _selection = sel;
                _selectionCount = count;
                _hasSelection = true;
            }
            RebuildSelectionOverlay(true);
            SetStatus(action + "：" + _selectionCount + " 像素（容差 " + _wandTolerance + (_wandContiguous ? "，连续" : "，全图") + (_wandAntiAlias ? "，抗锯齿" : "") + "）。", MessageType.Info);
            Repaint();
        }

        private void DeselectSelection()
        {
            if (!_hasSelection && _selection == null) return;
            _selection = null;
            _selectionEdgeIndices.Clear();
            _hasSelection = false;
            _selectionCount = 0;
            DestroySelectionOverlay();
            ClearQuickExpandContext();
            SetStatus("已取消选区。", MessageType.Info);
            Repaint();
        }

        private void FillSelection(bool foreground)
        {
            if (!_hasSelection || _selection == null || !HasValidMaskData() || _activeLayer == null)
            {
                SetStatus("没有选区：先用魔棒或钢笔建立选区。", MessageType.Warning);
                return;
            }
            EnsureLayerCoversCanvas(_activeLayer);
            PushUndoForCurrentOperation(_selection, "填充选区（" + ShortenName(_activeLayer.name, 10) + "）");
            Color32 color = BrushColor(!foreground);
            FillLayerPixels(_activeLayer, color, _selection);
            MarkEdited();
            SetStatus("已用" + (foreground ? "前景色 " : "背景色 ") + ColorHex(color) + " 填充选区（当前层「" + ShortenName(_activeLayer.name, 12) + "」）。", MessageType.Info);
        }

        private void RebuildSelectionOverlay(bool recomputeEdges)
        {
            if (!_hasSelection || _selection == null || _maskW <= 0 || _maskH <= 0)
            {
                DestroySelectionOverlay();
                return;
            }
            // v0.12.6：选区数组/画布尺寸变化时必重算边（即使调用方传 false）；每次重建都清空覆盖层像素，杜绝旧线/残段。
            if (!ReferenceEquals(_selectionOverlaySource, _selection) || _selectionOverlayMaskW != _maskW || _selectionOverlayMaskH != _maskH)
            {
                recomputeEdges = true;
                _selectionOverlaySource = _selection;
                _selectionOverlayMaskW = _maskW;
                _selectionOverlayMaskH = _maskH;
            }
            int size = SelectionOverlaySize;
            if (_selectionOverlay == null)
            {
                _selectionOverlay = new Texture2D(size, size, TextureFormat.RGBA32, false, false);
                _selectionOverlay.hideFlags = HideFlags.HideAndDontSave;
                _selectionOverlay.wrapMode = TextureWrapMode.Clamp;
                _selectionOverlay.filterMode = FilterMode.Bilinear;
                recomputeEdges = true;
            }
            if (_selectionOverlayPixels == null || _selectionOverlayPixels.Length != size * size)
            {
                _selectionOverlayPixels = new Color32[size * size];
                recomputeEdges = true;
            }

            Array.Clear(_selectionOverlayPixels, 0, _selectionOverlayPixels.Length);
            if (recomputeEdges)
            {
                _selectionEdgeIndices.Clear();
                for (int py = 0; py < size; py++)
                {
                    int sy = Mathf.Min(_maskH - 1, (int)((py + 0.5f) * _maskH / size));
                    int row = py * size;
                    for (int px = 0; px < size; px++)
                    {
                        int sx = Mathf.Min(_maskW - 1, (int)((px + 0.5f) * _maskW / size));
                        bool c = _selection[sy * _maskW + sx] >= 128;
                        bool l = sx > 0 && _selection[sy * _maskW + sx - 1] >= 128;
                        bool r = sx < _maskW - 1 && _selection[sy * _maskW + sx + 1] >= 128;
                        bool d = sy > 0 && _selection[(sy - 1) * _maskW + sx] >= 128;
                        bool u = sy < _maskH - 1 && _selection[(sy + 1) * _maskW + sx] >= 128;
                        if (c != l || c != r || c != d || c != u)
                        {
                            _selectionEdgeIndices.Add(row + px);
                        }
                    }
                }
            }

            Color32 black = new Color32(0, 0, 0, 255);
            Color32 white = new Color32(255, 255, 255, 255);
            for (int k = 0; k < _selectionEdgeIndices.Count; k++)
            {
                int index = _selectionEdgeIndices[k];
                int px = index % size;
                int py = index / size;
                bool whiteDash = (((px + py + _antsPhase) / 4) & 1) == 0;
                _selectionOverlayPixels[index] = whiteDash ? white : black;
            }
            _selectionOverlay.SetPixels32(_selectionOverlayPixels);
            _selectionOverlay.Apply(false);
        }

        // ------------------------------------------------------------
        // 钢笔（贝塞尔）路径
        // ------------------------------------------------------------

        private static Vector2 UvToCanvas(Rect draw, Vector2 uv)
        {
            return new Vector2(draw.x + uv.x * draw.width, draw.y + (1f - uv.y) * draw.height);
        }

        private static Vector2 MouseToUvClamped(Rect draw, Vector2 mouse)
        {
            if (draw.width <= 0f || draw.height <= 0f) return Vector2.zero;
            float u = (mouse.x - draw.x) / draw.width;
            float v = 1f - (mouse.y - draw.y) / draw.height;
            return new Vector2(Mathf.Clamp01(u), Mathf.Clamp01(v));
        }

        private void HandlePenMouseDown(Vector2 uv, Vector2 mouse, Rect draw, bool altDown = false, bool ctrlDown = false)
        {
            _penDrawRect = draw;
            _penDragStartUv = uv;
            _penDragSegment = -1;

            // 点击靠近起点锚点（有至少 2 个锚点）时自动吸附闭合，不需要精确重合
            // 按住 Alt 时优先做“打断锚点手柄”，不触发闭合。
            if (!altDown && _penCurrent.Count >= 2)
            {
                Vector2 first = UvToCanvas(draw, _penCurrent[0].pos);
                if (Vector2.Distance(first, mouse) <= PenSnapPixels)
                {
                    // 闭合后仍可继续编辑：若最后锚点与起点重合（PS 式“重合闭合”），
                    // 本次按下可继续拖动最后锚点（不移动则不产生任何改动）；也可松开后再次拖动任意闭合锚点/手柄。
                    int lastIndex = _penCurrent.Count - 1;
                    Vector2 last = UvToCanvas(draw, _penCurrent[lastIndex].pos);
                    bool lastCoincides = Vector2.Distance(first, last) <= PenSnapPixels;
                    CloseCurrentPenContour();
                    if (lastCoincides && _penContours.Count > 0)
                    {
                        int c = _penContours.Count - 1;
                        List<PenAnchor> closed = _penContours[c];
                        if (closed.Count > 0)
                        {
                            int li = closed.Count - 1;
                            PenAnchor a = closed[li];
                            // 普通拖动（未按 Ctrl）：拉出/调整最后锚点的对称手柄来弯曲最后一段曲线；
                            // Ctrl+拖动：移动最后锚点（保持 v0.12.1 的“最后锚点可拖动”移动能力）。
                            _penDragKind = ctrlDown ? PenDragKind.Anchor : PenDragKind.AnchorCurve;
                            _penDragContour = c;
                            _penDragAnchor = li;
                            _penDragOffset = a.pos - uv;
                            _penDragStartPos = a.pos;
                            _penDragStartIn = a.inHandle;
                            _penDragStartOut = a.outHandle;
                            _penDragStartSmooth = a.smooth;
                            _penDragWasNewAnchor = false;
                            _penUndoPushed = false;
                            RebuildPenOverlay();
                            Repaint();
                        }
                    }
                    return;
                }
            }

            if (altDown)
            {
                int breakContour;
                int breakAnchor;
                PenDragKind breakKind;
                if (HitTestPen(draw, mouse, out breakContour, out breakAnchor, out breakKind, true))
                {
                    BreakPenOutgoingHandle(breakContour, breakAnchor);
                    return;
                }
            }

            int hitContour;
            int hitAnchor;
            PenDragKind hitKind;
            if (HitTestPen(draw, mouse, out hitContour, out hitAnchor, out hitKind))
            {
                // 拖动锚点（普通）= 拉出/调整对称曲线手柄（PS 钢笔语义）；Ctrl+拖动锚点 = 移动锚点。
                _penDragKind = (hitKind == PenDragKind.Anchor && !ctrlDown) ? PenDragKind.AnchorCurve : hitKind;
                _penDragContour = hitContour;
                _penDragAnchor = hitAnchor;
                PenAnchor anchor = GetPenAnchor(hitContour, hitAnchor);
                _penDragOffset = anchor != null ? anchor.pos - uv : Vector2.zero;
                if (anchor != null)
                {
                    _penDragStartPos = anchor.pos;
                    _penDragStartIn = anchor.inHandle;
                    _penDragStartOut = anchor.outHandle;
                    _penDragStartSmooth = anchor.smooth;
                }
                _penDragWasNewAnchor = false;
                _penUndoPushed = false;
                return;
            }

            // v0.12.2：未命中锚点/手柄时，若已闭合路径的某一段（含最后一段）在命中范围内，
            // 拖动该段来弯曲曲线（否则会错误地开始新路径/新增锚点）。
            if (_penCurrent.Count == 0)
            {
                int segContour;
                int segIndex;
                if (HitTestPenSegment(draw, mouse, out segContour, out segIndex))
                {
                    _penDragKind = PenDragKind.Segment;
                    _penDragContour = segContour;
                    _penDragSegment = segIndex;
                    _penDragAnchor = segIndex;
                    List<PenAnchor> list = _penContours[segContour];
                    PenAnchor sa = list[segIndex];
                    PenAnchor sb = list[(segIndex + 1) % list.Count];
                    _penDragSegAIn = sa.inHandle;
                    _penDragSegAOut = sa.outHandle;
                    _penDragSegASmooth = sa.smooth;
                    _penDragSegBIn = sb.inHandle;
                    _penDragSegBOut = sb.outHandle;
                    _penDragSegBSmooth = sb.smooth;
                    _penDragStartPos = sa.pos;
                    _penDragStartIn = sa.inHandle;
                    _penDragStartOut = sa.outHandle;
                    _penDragStartSmooth = sa.smooth;
                    _penDragWasNewAnchor = false;
                    _penUndoPushed = false;
                    return;
                }
            }

            var newAnchor = new PenAnchor
            {
                pos = new Vector2(Mathf.Clamp01(uv.x), Mathf.Clamp01(uv.y)),
                inHandle = Vector2.zero,
                outHandle = Vector2.zero
            };
            PushPenUndo("添加钢笔锚点");
            _penCurrent.Add(newAnchor);
            _penDragStartPos = newAnchor.pos;
            _penDragStartIn = Vector2.zero;
            _penDragStartOut = Vector2.zero;
            _penDragStartSmooth = true;
            _penDragWasNewAnchor = true;
            _penUndoPushed = true;
            _penDragKind = PenDragKind.NewAnchor;
            _penDragContour = -1;
            _penDragAnchor = _penCurrent.Count - 1;
            RebuildPenOverlay();
            Repaint();
        }

        private bool IsPenDragging()
        {
            return _penDragKind != PenDragKind.None;
        }

        private void ResetPenDrag()
        {
            _penDragKind = PenDragKind.None;
            _penDragContour = -1;
            _penDragAnchor = -1;
            _penDragSegment = -1;
            _penDragOffset = Vector2.zero;
            _penDragStartUv = Vector2.zero;
            _penDragWasNewAnchor = false;
            _penUndoPushed = false;
        }

        private static PenAnchor ClonePenAnchor(PenAnchor a)
        {
            if (a == null) return null;
            return new PenAnchor { pos = a.pos, inHandle = a.inHandle, outHandle = a.outHandle, smooth = a.smooth };
        }

        /// <summary>记录一步钢笔/选区状态快照（供撤销：加锚点、拖锚点/手柄、打断手柄、闭合、清空、转选区）。</summary>
        private void PushPenUndo(string label)
        {
            PushUndoState(BuildPenUndoState(label));
        }

        /// <summary>v0.12.9：构建当前钢笔/选区快照（PushPenUndo 与撤销→重做逆向捕获共用）。</summary>
        private UndoState BuildPenUndoState(string label)
        {
            var state = new UndoState
            {
                penSnapshot = true,
                penContours = new List<List<PenAnchor>>(),
                penCurrent = new List<PenAnchor>(),
                selection = _selection != null ? (byte[])_selection.Clone() : null,
                hasSelection = _hasSelection,
                selectionCount = _selectionCount,
                label = label
            };
            for (int c = 0; c < _penContours.Count; c++)
            {
                var copy = new List<PenAnchor>();
                for (int i = 0; i < _penContours[c].Count; i++) copy.Add(ClonePenAnchor(_penContours[c][i]));
                state.penContours.Add(copy);
            }
            for (int i = 0; i < _penCurrent.Count; i++) state.penCurrent.Add(ClonePenAnchor(_penCurrent[i]));
            return state;
        }

        private void RestorePenUndoState(UndoState state)
        {
            _penContours.Clear();
            if (state.penContours != null)
            {
                for (int c = 0; c < state.penContours.Count; c++)
                {
                    var copy = new List<PenAnchor>();
                    for (int i = 0; i < state.penContours[c].Count; i++) copy.Add(ClonePenAnchor(state.penContours[c][i]));
                    _penContours.Add(copy);
                }
            }
            _penCurrent.Clear();
            if (state.penCurrent != null)
            {
                for (int i = 0; i < state.penCurrent.Count; i++) _penCurrent.Add(ClonePenAnchor(state.penCurrent[i]));
            }
            ResetPenDrag();
            _selection = state.selection != null ? (byte[])state.selection.Clone() : null;
            _hasSelection = state.hasSelection && _selection != null && _selection.Length == _maskW * _maskH;
            _selectionCount = _hasSelection ? state.selectionCount : 0;
            if (_hasSelection) RebuildSelectionOverlay(true);
            else
            {
                _selectionEdgeIndices.Clear();
                DestroySelectionOverlay();
            }
            RebuildPenOverlay();
        }

        /// <summary>Esc：优先取消当前拖拽（恢复锚点/移除刚建锚点），否则取消未闭合路径。</summary>
        private bool CancelPenEdit()
        {
            if (_penDragKind != PenDragKind.None)
            {
                PenAnchor anchor = GetPenAnchor(_penDragContour, _penDragAnchor);
                if (_penDragWasNewAnchor && _penDragContour < 0 && anchor != null)
                {
                    int index = _penCurrent.IndexOf(anchor);
                    if (index >= 0) _penCurrent.RemoveAt(index);
                }
                else if (_penDragKind == PenDragKind.Segment && _penDragContour >= 0 && _penDragContour < _penContours.Count)
                {
                    List<PenAnchor> list = _penContours[_penDragContour];
                    if (list != null && list.Count > 0 && _penDragSegment >= 0 && _penDragSegment < list.Count)
                    {
                        PenAnchor sa = list[_penDragSegment];
                        PenAnchor sb = list[(_penDragSegment + 1) % list.Count];
                        sa.inHandle = _penDragSegAIn;
                        sa.outHandle = _penDragSegAOut;
                        sa.smooth = _penDragSegASmooth;
                        sb.inHandle = _penDragSegBIn;
                        sb.outHandle = _penDragSegBOut;
                        sb.smooth = _penDragSegBSmooth;
                    }
                }
                else if (anchor != null)
                {
                    anchor.pos = _penDragStartPos;
                    anchor.inHandle = _penDragStartIn;
                    anchor.outHandle = _penDragStartOut;
                    anchor.smooth = _penDragStartSmooth;
                }
                // 本次拖拽已压入的撤销快照与恢复后的状态相同，弹出避免留下“无效果撤销”。
                if (_penUndoPushed && _undoStack.Count > 0) _undoStack.RemoveAt(_undoStack.Count - 1);
                ResetPenDrag();
                RebuildPenOverlay();
                SetStatus("已取消当前钢笔拖拽。", MessageType.Info);
                Repaint();
                return true;
            }
            if (_penCurrent.Count > 0)
            {
                PushPenUndo("取消未闭合路径");
                _penCurrent.Clear();
                ResetPenDrag();
                RebuildPenOverlay();
                SetStatus("已取消当前未闭合的钢笔路径。", MessageType.Info);
                Repaint();
                return true;
            }
            return false;
        }

        private void HandlePenMouseDrag(Vector2 uv, bool breakSymmetry)
        {
            if (_penDragKind == PenDragKind.None) return;
            PenAnchor anchor = GetPenAnchor(_penDragContour, _penDragAnchor);
            if (anchor == null) return;

            if (_penDragKind != PenDragKind.NewAnchor && !_penUndoPushed)
            {
                PushPenUndo("调整钢笔锚点/手柄");
                _penUndoPushed = true;
            }

            if (_penDragKind == PenDragKind.NewAnchor)
            {
                Vector2 mouse = UvToCanvas(_penDrawRect, uv);
                Vector2 anchorCanvas = UvToCanvas(_penDrawRect, anchor.pos);
                if (Vector2.Distance(mouse, anchorCanvas) > 3f)
                {
                    Vector2 handle = uv - anchor.pos;
                    anchor.outHandle = handle;
                    if (breakSymmetry)
                    {
                        anchor.inHandle = Vector2.zero;
                        anchor.smooth = false;
                    }
                    else
                    {
                        anchor.inHandle = -handle;
                        anchor.smooth = true;
                    }
                }
                RebuildPenOverlay();
                Repaint();
                return;
            }

            if (_penDragKind == PenDragKind.Anchor)
            {
                anchor.pos = new Vector2(Mathf.Clamp01(uv.x + _penDragOffset.x), Mathf.Clamp01(uv.y + _penDragOffset.y));
            }
            else if (_penDragKind == PenDragKind.AnchorCurve)
            {
                // 普通拖动锚点/闭合重合点：拉出或调整对称方向手柄，从而弯曲进入/离开该锚点的曲线（含闭合最后一段）。
                Vector2 mouse = UvToCanvas(_penDrawRect, uv);
                Vector2 anchorCanvas = UvToCanvas(_penDrawRect, anchor.pos);
                if (Vector2.Distance(mouse, anchorCanvas) > 1.5f)
                {
                    Vector2 handle = uv - anchor.pos;
                    anchor.outHandle = handle;
                    if (breakSymmetry)
                    {
                        anchor.inHandle = Vector2.zero;
                        anchor.smooth = false;
                    }
                    else
                    {
                        anchor.inHandle = -handle;
                        anchor.smooth = true;
                    }
                }
            }
            else if (_penDragKind == PenDragKind.Segment)
            {
                // 直接拖动曲线段（含闭合最后一段）：同步平移该段两端控制点；直线段拖动时拉出平滑曲线。
                if (_penDragContour >= 0 && _penDragContour < _penContours.Count)
                {
                    List<PenAnchor> list = _penContours[_penDragContour];
                    if (list != null && list.Count > 0 && _penDragSegment >= 0 && _penDragSegment < list.Count)
                    {
                        PenAnchor sa = list[_penDragSegment];
                        PenAnchor sb = list[(_penDragSegment + 1) % list.Count];
                        Vector2 delta = uv - _penDragStartUv;
                        Vector2 baseOutA = _penDragSegAOut;
                        Vector2 baseInB = _penDragSegBIn;
                        if (baseOutA.sqrMagnitude < 1e-10f && baseInB.sqrMagnitude < 1e-10f)
                        {
                            // 直线段：先给两端各 1/3 的共线控制点（形状仍是直线），再整体随光标平移。
                            Vector2 d = sb.pos - sa.pos;
                            baseOutA = d / 3f;
                            baseInB = -d / 3f;
                        }
                        Vector2 move = delta * (4f / 3f);
                        Vector2 outA = baseOutA + move;
                        Vector2 inB = baseInB + move;
                        sa.outHandle = outA;
                        sb.inHandle = inB;
                        if (sa.smooth) sa.inHandle = -outA;
                        if (sb.smooth) sb.outHandle = -inB;
                    }
                }
            }
            else if (_penDragKind == PenDragKind.HandleOut)
            {
                Vector2 handle = uv - anchor.pos;
                anchor.outHandle = handle;
                if (breakSymmetry)
                {
                    anchor.smooth = false;
                }
                else if (anchor.smooth)
                {
                    anchor.inHandle = -handle;
                }
            }
            else if (_penDragKind == PenDragKind.HandleIn)
            {
                Vector2 handle = uv - anchor.pos;
                anchor.inHandle = handle;
                if (breakSymmetry)
                {
                    anchor.smooth = false;
                }
                else if (anchor.smooth)
                {
                    anchor.outHandle = -handle;
                }
            }
            RebuildPenOverlay();
            Repaint();
        }

        private void HandlePenMouseUp()
        {
            if (_penDragKind == PenDragKind.None) return;
            ResetPenDrag();
            RebuildPenOverlay();
            Repaint();
        }

        private PenAnchor GetPenAnchor(int contour, int index)
        {
            List<PenAnchor> list;
            if (contour < 0) list = _penCurrent;
            else if (contour < _penContours.Count) list = _penContours[contour];
            else return null;
            if (list == null || index < 0 || index >= list.Count) return null;
            return list[index];
        }

        private bool HitTestPen(Rect draw, Vector2 mouse, out int contour, out int index, out PenDragKind kind, bool anchorOnly = false)
        {
            float best = float.MaxValue;
            int bestScore = -1;
            contour = -1;
            index = -1;
            kind = PenDragKind.None;
            for (int c = -1; c < _penContours.Count; c++)
            {
                List<PenAnchor> list = c < 0 ? _penCurrent : _penContours[c];
                if (list == null) continue;
                // 命中优先级：当前未闭合路径 > 后画/上层的闭合路径；同层内锚点 > 手柄；重合时后加入/最后的锚点优先（PS 顶层语义）。
                int cScore = c < 0 ? 10000 : 1000 + c * 20;
                for (int i = 0; i < list.Count; i++)
                {
                    PenAnchor a = list[i];
                    Vector2 ap = UvToCanvas(draw, a.pos);
                    if (!anchorOnly && a.inHandle.sqrMagnitude > 1e-10f)
                    {
                        Vector2 hp = UvToCanvas(draw, a.pos + a.inHandle);
                        float d = Vector2.Distance(mouse, hp);
                        ConsiderPenHit(d, PenHandleHitPixels, cScore + 1 + i, PenDragKind.HandleIn, c, i, ref best, ref bestScore, ref contour, ref index, ref kind);
                    }
                    if (!anchorOnly && a.outHandle.sqrMagnitude > 1e-10f)
                    {
                        Vector2 hp = UvToCanvas(draw, a.pos + a.outHandle);
                        float d = Vector2.Distance(mouse, hp);
                        ConsiderPenHit(d, PenHandleHitPixels, cScore + 1 + i, PenDragKind.HandleOut, c, i, ref best, ref bestScore, ref contour, ref index, ref kind);
                    }
                    float da = Vector2.Distance(mouse, ap);
                    ConsiderPenHit(da, PenAnchorHitPixels, cScore + 3 + i, PenDragKind.Anchor, c, i, ref best, ref bestScore, ref contour, ref index, ref kind);
                }
            }
            return kind != PenDragKind.None;
        }

        private static void ConsiderPenHit(float d, float radius, int score, PenDragKind k, int c, int i,
            ref float best, ref int bestScore, ref int contour, ref int index, ref PenDragKind kind)
        {
            if (d > radius) return;
            // 距离明显更近才替换；0.75px 内视为重合，按优先级（后加入/最后的锚点、锚点优先）取顶层。
            if (d < best - 0.75f || (Mathf.Abs(d - best) <= 0.75f && score > bestScore))
            {
                best = d;
                bestScore = score;
                contour = c;
                index = i;
                kind = k;
            }
        }

        /// <summary>命中已闭合路径的曲线段（含最后一段/闭合段）：未命中锚点/手柄时，用于直接拖动曲线段调整曲率。</summary>
        private bool HitTestPenSegment(Rect draw, Vector2 mouse, out int contour, out int segment)
        {
            contour = -1;
            segment = -1;
            float best = 0f;
            bool found = false;
            // 后画的路径 / 最后一段优先（重合时取顶层、最后一段）。
            for (int c = _penContours.Count - 1; c >= 0; c--)
            {
                List<PenAnchor> list = _penContours[c];
                if (list == null || list.Count < 2) continue;
                int n = list.Count;
                for (int s = n - 1; s >= 0; s--)
                {
                    PenAnchor a = list[s];
                    PenAnchor b = list[(s + 1) % n];
                    Vector2 p0 = a.pos, p1 = b.pos;
                    Vector2 c1 = p0 + a.outHandle;
                    Vector2 c2 = p1 + b.inHandle;
                    bool curved = a.outHandle.sqrMagnitude > 1e-10f || b.inHandle.sqrMagnitude > 1e-10f;
                    const int steps = 16;
                    Vector2 prev = UvToCanvas(draw, p0);
                    for (int i = 1; i <= steps; i++)
                    {
                        Vector2 uv = curved ? EvaluateCubic(p0, c1, c2, p1, i / (float)steps) : Vector2.Lerp(p0, p1, i / (float)steps);
                        Vector2 cur = UvToCanvas(draw, uv);
                        float d = DistancePointSegment(mouse, prev, cur);
                        if (d <= PenSegmentHitPixels && (!found || d < best - 0.5f))
                        {
                            found = true;
                            best = d;
                            contour = c;
                            segment = s;
                        }
                        prev = cur;
                    }
                }
            }
            return found;
        }

        private static float DistancePointSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float len2 = ab.sqrMagnitude;
            if (len2 <= 1e-8f) return Vector2.Distance(p, a);
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2);
            return Vector2.Distance(p, a + ab * t);
        }

        /// <summary>
        /// Alt+点击锚点：按 Photoshop 的行为，只收回“出方向”手柄（向前延伸的那根），
        /// 保留“入方向”手柄，因此进入该锚点的已有曲线形状不变。
        /// </summary>
        private void BreakPenOutgoingHandle(int contour, int index)
        {
            PenAnchor anchor = GetPenAnchor(contour, index);
            if (anchor == null) return;
            PushPenUndo("打断出方向手柄");
            bool hadOutgoing = anchor.outHandle.sqrMagnitude > 1e-10f;
            anchor.outHandle = Vector2.zero;
            anchor.smooth = false;
            ResetPenDrag();
            RebuildPenOverlay();
            SetStatus(hadOutgoing
                ? "已收回出方向手柄（保留入方向手柄，已有曲线不变）。"
                : "该锚点没有出方向手柄可收回（入方向手柄保留）。", MessageType.Info);
            Repaint();
        }

        private void CloseCurrentPenContour()
        {
            if (_penCurrent.Count < 2)
            {
                SetStatus("钢笔路径至少需要 2 个锚点才能闭合。", MessageType.Warning);
                return;
            }
            PushPenUndo("闭合钢笔路径");
            _penContours.Add(new List<PenAnchor>(_penCurrent));
            _penCurrent.Clear();
            ResetPenDrag();
            RebuildPenOverlay();
            SetStatus("路径已闭合；拖动锚点/重合点=拉出或调整曲线手柄（含最后一段），Ctrl+拖动锚点=移动，直接拖动路径段=弯曲该段；Ctrl+Enter 转为选区（可继续画其它路径再合并）。", MessageType.Info);
            Repaint();
        }

        private void ClearPenPaths()
        {
            if (_penContours.Count == 0 && _penCurrent.Count == 0)
            {
                ResetPenDrag();
                DestroyPenOverlay();
                return;
            }
            PushPenUndo("清除钢笔路径");
            _penContours.Clear();
            _penCurrent.Clear();
            ResetPenDrag();
            DestroyPenOverlay();
            Repaint();
        }

        private void ConvertPenPathToSelection()
        {
            if (_maskW <= 0 || _maskH <= 0) return;
            var polygons = new List<List<Vector2>>();
            for (int i = 0; i < _penContours.Count; i++)
            {
                List<Vector2> poly = FlattenPenContour(_penContours[i], true);
                if (poly.Count >= 3) polygons.Add(poly);
            }
            if (_penCurrent.Count >= 2)
            {
                List<Vector2> poly = FlattenPenContour(_penCurrent, true);
                if (poly.Count >= 3) polygons.Add(poly);
            }
            if (polygons.Count == 0)
            {
                SetStatus("没有可转换的钢笔路径（至少 2 个锚点并围出面积）。", MessageType.Warning);
                return;
            }
            var sel = new byte[_maskW * _maskH];
            for (int i = 0; i < polygons.Count; i++)
            {
                MaskSelection.FillPolygon(sel, _maskW, _maskH, polygons[i]);
            }
            int count = MaskSelection.CountSelected(sel);
            if (count <= 0)
            {
                SetStatus("钢笔路径没有围出有效面积（2 个直线锚点闭合没有面积；可拖出手柄或增加锚点）。", MessageType.Warning);
                return;
            }
            PushPenUndo("钢笔转选区");
            _selection = sel;
            _selectionCount = count;
            _hasSelection = true;
            _penContours.Clear();
            _penCurrent.Clear();
            ResetPenDrag();
            DestroyPenOverlay();
            RebuildSelectionOverlay(true);
            SetStatus("钢笔路径已转为选区：" + count + " 像素。Alt+Delete 填黑，Ctrl+Delete 填白。", MessageType.Info);
            Repaint();
        }

        private static List<Vector2> FlattenPenContour(List<PenAnchor> anchors, bool closed)
        {
            var points = new List<Vector2>();
            if (anchors == null || anchors.Count == 0) return points;
            int n = anchors.Count;
            int segments = closed ? n : n - 1;
            if (segments <= 0)
            {
                for (int i = 0; i < n; i++) points.Add(anchors[i].pos);
                return points;
            }
            for (int s = 0; s < segments; s++)
            {
                PenAnchor a = anchors[s];
                PenAnchor b = anchors[(s + 1) % n];
                Vector2 p0 = a.pos;
                Vector2 p1 = b.pos;
                Vector2 c1 = p0 + a.outHandle;
                Vector2 c2 = p1 + b.inHandle;
                bool curved = a.outHandle.sqrMagnitude > 1e-10f || b.inHandle.sqrMagnitude > 1e-10f;
                if (s == 0) points.Add(p0);
                if (!curved)
                {
                    points.Add(p1);
                }
                else
                {
                    const int steps = 24;
                    for (int i = 1; i <= steps; i++)
                    {
                        points.Add(EvaluateCubic(p0, c1, c2, p1, i / (float)steps));
                    }
                }
            }
            return points;
        }

        private static Vector2 EvaluateCubic(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
        {
            float u = 1f - t;
            float tt = t * t;
            float uu = u * u;
            float uuu = uu * u;
            float ttt = tt * t;
            return p0 * uuu + p1 * (3f * uu * t) + p2 * (3f * u * tt) + p3 * ttt;
        }

        private void RebuildPenOverlay()
        {
            bool hasAny = _penContours.Count > 0 || _penCurrent.Count > 0;
            if (!hasAny)
            {
                DestroyPenOverlay();
                return;
            }
            int size = PenOverlaySize;
            if (_penOverlay == null)
            {
                _penOverlay = new Texture2D(size, size, TextureFormat.RGBA32, false, false);
                _penOverlay.hideFlags = HideFlags.HideAndDontSave;
                _penOverlay.wrapMode = TextureWrapMode.Clamp;
                _penOverlay.filterMode = FilterMode.Bilinear;
            }
            if (_penOverlayPixels == null || _penOverlayPixels.Length != size * size)
            {
                _penOverlayPixels = new Color32[size * size];
            }
            Array.Clear(_penOverlayPixels, 0, _penOverlayPixels.Length);

            Color32 outline = new Color32(0, 0, 0, 230);
            Color32 main = new Color32(70, 255, 255, 255);
            DrawPenPathsPass(outline, 3);
            DrawPenPathsPass(main, 1);
            DrawPenHandlesPass();
            DrawPenAnchorsPass();
            _penOverlay.SetPixels32(_penOverlayPixels);
            _penOverlay.Apply(false);
        }

        private void DrawPenPathsPass(Color32 color, int thickness)
        {
            int size = PenOverlaySize;
            for (int c = 0; c < _penContours.Count; c++)
            {
                List<Vector2> pts = FlattenPenContour(_penContours[c], true);
                for (int i = 0; i + 1 < pts.Count; i++)
                {
                    RasterizeLine(_penOverlayPixels, size, pts[i], pts[i + 1], color, thickness);
                }
            }
            if (_penCurrent.Count > 0)
            {
                List<Vector2> pts = FlattenPenContour(_penCurrent, false);
                for (int i = 0; i + 1 < pts.Count; i++)
                {
                    RasterizeLine(_penOverlayPixels, size, pts[i], pts[i + 1], color, thickness);
                }
            }
        }

        private void DrawPenHandlesPass()
        {
            int size = PenOverlaySize;
            for (int c = -1; c < _penContours.Count; c++)
            {
                List<PenAnchor> list = c < 0 ? _penCurrent : _penContours[c];
                if (list == null) continue;
                for (int i = 0; i < list.Count; i++)
                {
                    PenAnchor a = list[i];
                    if (a.inHandle.sqrMagnitude > 1e-10f)
                    {
                        DrawPenHandle(size, a.pos, a.pos + a.inHandle);
                    }
                    if (a.outHandle.sqrMagnitude > 1e-10f)
                    {
                        DrawPenHandle(size, a.pos, a.pos + a.outHandle);
                    }
                }
            }
        }

        private void DrawPenHandle(int size, Vector2 anchorUv, Vector2 handleUv)
        {
            RasterizeLine(_penOverlayPixels, size, anchorUv, handleUv, new Color32(0, 0, 0, 200), 2);
            RasterizeLine(_penOverlayPixels, size, anchorUv, handleUv, new Color32(255, 200, 60, 255), 1);
            int x = Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(handleUv.x) * (size - 1)), 0, size - 1);
            int y = Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(handleUv.y) * (size - 1)), 0, size - 1);
            PlotSquare(_penOverlayPixels, size, x, y, 3, new Color32(0, 0, 0, 255));
            PlotSquare(_penOverlayPixels, size, x, y, 2, new Color32(255, 200, 60, 255));
        }

        private void DrawPenAnchorsPass()
        {
            int size = PenOverlaySize;
            for (int c = 0; c < _penContours.Count; c++)
            {
                List<PenAnchor> list = _penContours[c];
                for (int i = 0; i < list.Count; i++) DrawAnchor(_penOverlayPixels, size, list[i].pos);
            }
            for (int i = 0; i < _penCurrent.Count; i++) DrawAnchor(_penOverlayPixels, size, _penCurrent[i].pos);
        }

        private static void DrawAnchor(Color32[] pixels, int size, Vector2 uv)
        {
            int x = Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(uv.x) * (size - 1)), 0, size - 1);
            int y = Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(uv.y) * (size - 1)), 0, size - 1);
            PlotSquare(pixels, size, x, y, 3, new Color32(0, 0, 0, 255));
            PlotSquare(pixels, size, x, y, 1, new Color32(255, 255, 255, 255));
        }

        private static void RasterizeLine(Color32[] pixels, int size, Vector2 aUv, Vector2 bUv, Color32 color, int thickness)
        {
            int x0 = Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(aUv.x) * (size - 1)), 0, size - 1);
            int y0 = Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(aUv.y) * (size - 1)), 0, size - 1);
            int x1 = Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(bUv.x) * (size - 1)), 0, size - 1);
            int y1 = Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(bUv.y) * (size - 1)), 0, size - 1);
            int dx = Mathf.Abs(x1 - x0);
            int sx = x0 < x1 ? 1 : -1;
            int dy = -Mathf.Abs(y1 - y0);
            int sy = y0 < y1 ? 1 : -1;
            int err = dx + dy;
            int radius = Mathf.Max(0, thickness / 2);
            while (true)
            {
                PlotSquare(pixels, size, x0, y0, radius, color);
                if (x0 == x1 && y0 == y1) break;
                int e2 = 2 * err;
                if (e2 >= dy)
                {
                    err += dy;
                    x0 += sx;
                }
                if (e2 <= dx)
                {
                    err += dx;
                    y0 += sy;
                }
            }
        }

        private static void PlotSquare(Color32[] pixels, int size, int cx, int cy, int radius, Color32 color)
        {
            for (int y = cy - radius; y <= cy + radius; y++)
            {
                if (y < 0 || y >= size) continue;
                for (int x = cx - radius; x <= cx + radius; x++)
                {
                    if (x < 0 || x >= size) continue;
                    pixels[y * size + x] = color;
                }
            }
        }
    }
}
