using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Yuwanovo.MaskPainter
{
    // v0.8.1：图层面板（缩略图 + Ctrl/Shift 多选 + 拖拽排序/拖入拖出分组）。
    public sealed partial class RealTimeMaskPainterWindow
    {
        private const float LayerRowHeight = 36f;
        private const float LayerThumbDrawSize = 28f;
        private const int LayerThumbTexSize = 32;

        private sealed class LayerRowInfo
        {
            public MaskLayerNode node;
            public int depth;
            public Rect rect;
            public List<MaskLayerNode> parent;
            public MaskLayerNode parentGroup;
            public int index;
        }

        private sealed class LayerDropTarget
        {
            public bool valid;
            public List<MaskLayerNode> parent;
            public int index;
            public bool intoGroup;
            public MaskLayerNode group;
            public float lineY;
        }

        private readonly List<LayerRowInfo> _layerRows = new List<LayerRowInfo>();
        // v0.12.8：图层不透明度/填充滑块的撤销合并（一次拖动只入栈一条）
        private MaskLayerNode _propUndoNode;
        private bool _propOpacityUndoPushed;
        private bool _propFillUndoPushed;
        private Rect _layerListRect;
        private float _layerContentHeight;
        private Rect _layerScrollbarTrack;
        private Rect _layerScrollbarThumb;
        private bool _layerScrollbarDrag;
        private float _layerScrollbarDragOffset;

        private MaskLayerNode _layerDragCandidate;
        private Vector2 _layerDragStartMouse;
        private Vector2 _layerDragMouse;
        private bool _layerDragActive;
        private MaskLayerNode _layerPendingSingleSelect;
        private readonly LayerDropTarget _layerDrop = new LayerDropTarget();

        private GUIStyle _layerRowIconStyle;
        private GUIStyle _layerNameStyle;
        private GUIStyle _layerNameSelectedStyle;
        private GUIStyle _layerGroupIconStyle;
        private GUIStyle _layerGhostStyle;
        private GUIStyle _layerEmptyStyle;

        // ------------------------------------------------------------
        // 多选状态辅助
        // ------------------------------------------------------------

        private void SelectOnly(MaskLayerNode node)
        {
            _selectedNodes.Clear();
            if (node != null) _selectedNodes.Add(node);
            _selectedNode = node;
            _selectionAnchor = node;
        }

        private static void CollectAllNodesTopToBottom(List<MaskLayerNode> nodes, List<MaskLayerNode> result)
        {
            if (nodes == null) return;
            for (int i = 0; i < nodes.Count; i++)
            {
                MaskLayerNode n = nodes[i];
                if (n == null) continue;
                result.Add(n);
                if (n.isGroup) CollectAllNodesTopToBottom(n.children, result);
            }
        }

        private MaskLayerNode FirstSelectedNode()
        {
            var all = new List<MaskLayerNode>();
            CollectAllNodesTopToBottom(_layerRoots, all);
            for (int i = 0; i < all.Count; i++)
            {
                if (_selectedNodes.Contains(all[i])) return all[i];
            }
            return _activeLayer;
        }

        private MaskLayerNode FirstSelectedLayer()
        {
            var all = new List<MaskLayerNode>();
            CollectAllNodesTopToBottom(_layerRoots, all);
            for (int i = 0; i < all.Count; i++)
            {
                if (!all[i].isGroup && _selectedNodes.Contains(all[i])) return all[i];
            }
            return null;
        }

        private bool HasSelectedGroup()
        {
            foreach (MaskLayerNode n in _selectedNodes)
            {
                if (n != null && n.isGroup) return true;
            }
            return false;
        }

        private bool HasSelectedAncestorIn(List<MaskLayerNode> nodes, MaskLayerNode target)
        {
            if (nodes == null) return false;
            for (int i = 0; i < nodes.Count; i++)
            {
                MaskLayerNode n = nodes[i];
                if (n == null) continue;
                if (n == target) return false;
                if (n.isGroup)
                {
                    if (_selectedNodes.Contains(n) && IsNodeInSubtree(n, target)) return true;
                    if (HasSelectedAncestorIn(n.children, target)) return true;
                }
            }
            return false;
        }

        /// <summary>按全树自顶向下顺序返回"顶层选中项"：若某选中项的祖先也被选中，只保留祖先，避免重复移动/删除。</summary>
        private List<MaskLayerNode> GetTopLevelSelectionInDisplayOrder()
        {
            var result = new List<MaskLayerNode>();
            var all = new List<MaskLayerNode>();
            CollectAllNodesTopToBottom(_layerRoots, all);
            for (int i = 0; i < all.Count; i++)
            {
                MaskLayerNode n = all[i];
                if (!_selectedNodes.Contains(n)) continue;
                if (HasSelectedAncestorIn(_layerRoots, n)) continue;
                result.Add(n);
            }
            return result;
        }

        // ------------------------------------------------------------
        // 缩略图
        // ------------------------------------------------------------

        private void EnsureLayerThumbnail(MaskLayerNode node)
        {
            if (node == null || node.isGroup || !HasLayerPixels(node)) return;
            if (node.thumbnail == null)
            {
                node.thumbnail = new Texture2D(LayerThumbTexSize, LayerThumbTexSize, TextureFormat.RGBA32, false, false);
                node.thumbnail.hideFlags = HideFlags.HideAndDontSave;
                node.thumbnail.wrapMode = TextureWrapMode.Clamp;
                node.thumbnail.filterMode = FilterMode.Bilinear;
                node.thumbnailDirty = true;
            }
            if (!node.thumbnailDirty) return;
            var px = new Color32[LayerThumbTexSize * LayerThumbTexSize];
            // 按图层内容（含画布外像素）等比适配到 32×32 缩略图，居中显示，保持画布外像素可见。
            float fit = Mathf.Min((float)LayerThumbTexSize / Mathf.Max(1, node.w), (float)LayerThumbTexSize / Mathf.Max(1, node.h));
            int dw = Mathf.Clamp(Mathf.RoundToInt(node.w * fit), 1, LayerThumbTexSize);
            int dh = Mathf.Clamp(Mathf.RoundToInt(node.h * fit), 1, LayerThumbTexSize);
            int ox = (LayerThumbTexSize - dw) / 2;
            int oy = (LayerThumbTexSize - dh) / 2;
            for (int y = 0; y < LayerThumbTexSize; y++)
            {
                for (int x = 0; x < LayerThumbTexSize; x++)
                {
                    Color32 c = new Color32(0, 0, 0, 0);
                    int lx = x - ox;
                    int ly = y - oy;
                    if (lx >= 0 && ly >= 0 && lx < dw && ly < dh)
                    {
                        int sx = Mathf.Clamp((int)((lx + 0.5f) * node.w / dw), 0, node.w - 1);
                        int sy = Mathf.Clamp((int)((ly + 0.5f) * node.h / dh), 0, node.h - 1);
                        c = node.pixels[sy * node.w + sx];
                    }
                    float a = c.a / 255f;
                    float checker = (((x / 6) + (y / 6)) & 1) == 0 ? 0.22f : 0.32f;
                    float inv = 1f - a;
                    float r = (c.r / 255f) * a + checker * inv;
                    float g = (c.g / 255f) * a + checker * inv;
                    float b = (c.b / 255f) * a + checker * inv;
                    px[y * LayerThumbTexSize + x] = new Color32(
                        (byte)Mathf.RoundToInt(Mathf.Clamp01(r) * 255f),
                        (byte)Mathf.RoundToInt(Mathf.Clamp01(g) * 255f),
                        (byte)Mathf.RoundToInt(Mathf.Clamp01(b) * 255f),
                        255);
                }
            }
            node.thumbnail.SetPixels32(px);
            node.thumbnail.Apply(false);
            node.thumbnailDirty = false;
        }

        private static void DestroyNodeThumbnailsRecursive(MaskLayerNode node)
        {
            if (node == null) return;
            if (node.thumbnail != null)
            {
                DestroyImmediate(node.thumbnail);
                node.thumbnail = null;
            }
            node.thumbnailDirty = true;
            if (node.isGroup && node.children != null)
            {
                for (int i = 0; i < node.children.Count; i++) DestroyNodeThumbnailsRecursive(node.children[i]);
            }
        }

        private void DestroyCurrentLayerThumbnails()
        {
            for (int i = 0; i < _layerRoots.Count; i++) DestroyNodeThumbnailsRecursive(_layerRoots[i]);
        }

        private static void DestroyCachedDocumentThumbnails(CachedDocument doc)
        {
            if (doc == null || doc.roots == null) return;
            for (int i = 0; i < doc.roots.Count; i++) DestroyNodeThumbnailsRecursive(doc.roots[i]);
        }

        private void DestroyAllLayerThumbnails()
        {
            DestroyCurrentLayerThumbnails();
            foreach (CachedDocument doc in _documentCache.Values) DestroyCachedDocumentThumbnails(doc);
        }

        // ------------------------------------------------------------
        // 右侧图层面板（顶部标题/按钮/名称 + 手绘可拖拽列表）
        // ------------------------------------------------------------

        private void DrawLayersPanel(Rect rect)
        {
            EnsureLayerStyles();
            if (_rightMiniStyle == null)
            {
                _rightMiniStyle = new GUIStyle(EditorStyles.miniLabel);
                _rightMiniStyle.alignment = TextAnchor.MiddleRight;
            }
            float x = rect.x;
            float w = rect.width;
            float y = rect.y;

            GUI.Label(new Rect(x, y, 60f, 20f), "图层", EditorStyles.boldLabel);
            string right = _selectedNodes.Count > 1
                ? "已选 " + _selectedNodes.Count + " 项"
                : "当前：" + (_activeLayer != null ? ShortenName(_activeLayer.name, 14) : "—");
            GUI.Label(new Rect(x + w - 180f, y, 180f, 20f), right, _rightMiniStyle);
            y += 22f;

            float bx = x;
            GUIStyle layerButtonStyle = EditorStyles.miniButton;
            using (new EditorGUI.DisabledScope(!HasValidMaskData()))
            {
                if (GUI.Button(new Rect(bx, y, 58f, 22f), new GUIContent("+ 图层", "新建图层（加在当前选中项上方；选中分组时加入组内）"), layerButtonStyle)) AddLayer();
                bx += 60f;
                if (GUI.Button(new Rect(bx, y, 58f, 22f), new GUIContent("+ 分组", "把当前选中的图层/分组编入新分组；只选中一个分组时新建子分组"), layerButtonStyle)) AddGroup();
                bx += 60f;
            }
            using (new EditorGUI.DisabledScope(_selectedNodes.Count == 0 || !HasValidMaskData()))
            {
                if (GUI.Button(new Rect(bx, y, 44f, 22f), new GUIContent("删除", "删除所选图层/分组（可 Alt+Z 撤销）"), layerButtonStyle)) DeleteSelected();
                bx += 46f;
            }
            using (new EditorGUI.DisabledScope(!HasSelectedGroup() || !HasValidMaskData()))
            {
                if (GUI.Button(new Rect(bx, y, 44f, 22f), new GUIContent("解组", "解散所选分组，把子层放回分组所在位置（可 Alt+Z 撤销）"), layerButtonStyle)) UngroupSelected();
                bx += 46f;
            }
            using (new EditorGUI.DisabledScope(_selectedNodes.Count == 0 || !HasValidMaskData()))
            {
                if (GUI.Button(new Rect(bx, y, 44f, 22f), new GUIContent("复制", "Ctrl+J：复制所选图层/分组（深拷贝像素，放在原项上方；可 Alt+Z 撤销）"), layerButtonStyle)) DuplicateSelected();
            }
            y += 26f;
            // v0.12.13：向下剪切（剪贴蒙版）按钮（Ctrl+Alt+G）；第二次触发取消。
            using (new EditorGUI.DisabledScope(!HasValidMaskData() || SelectedPixelLayerCount() == 0))
            {
                bool anyClip = SelectedHasClipping();
                Color prevBg = GUI.backgroundColor;
                if (anyClip) GUI.backgroundColor = new Color(0.24f, 0.52f, 0.92f, 1f);
                if (GUI.Button(new Rect(x, y, 126f, 22f), new GUIContent("向下剪切", "Ctrl+Alt+G：把所选像素图层剪贴到下方最近的非剪贴图层（仅在其像素不透明处显示，Photoshop 剪贴蒙版语义）；再次触发取消。分组暂不支持用作剪贴基底。"), layerButtonStyle))
                {
                    GUI.backgroundColor = prevBg;
                    ToggleClippingSelected();
                }
                GUI.backgroundColor = prevBg;
            }
            GUI.Label(new Rect(x + 132f, y + 3f, Mathf.Max(10f, w - 132f), 18f), "Ctrl+Alt+G", EditorStyles.miniLabel);
            y += 26f;

            GUI.Label(new Rect(x, y + 2f, 32f, 18f), "名称", EditorStyles.miniLabel);
            Rect nameRect = new Rect(x + 36f, y, Mathf.Max(10f, w - 36f), 20f);
            int selCount = _selectedNodes.Count;
            if (selCount == 1 && _selectedNode != null)
            {
                string newName = EditorGUI.TextField(nameRect, _selectedNode.name);
                if (newName != _selectedNode.name)
                {
                    if (!_renameUndoPushed || _renameUndoNode != _selectedNode)
                    {
                        PushLayerStructureUndo("重命名图层/分组");
                        _renameUndoPushed = true;
                        _renameUndoNode = _selectedNode;
                    }
                    _selectedNode.name = newName;
                    Repaint();
                }
            }
            else
            {
                using (new EditorGUI.DisabledScope(true))
                {
                    EditorGUI.TextField(nameRect, selCount > 1 ? "已选 " + selCount + " 项（可拖动/删除/编组）" : "");
                }
            }
            y += 24f;

            // v0.12.8：图层不透明度 / 填充滑块（单选像素图层；接入合成 + 撤销）
            MaskLayerNode propTarget = selCount == 1 && _selectedNode != null && !_selectedNode.isGroup ? _selectedNode : null;
            if (_propUndoNode != propTarget)
            {
                _propUndoNode = propTarget;
                _propOpacityUndoPushed = false;
                _propFillUndoPushed = false;
            }
            if (Event.current.type == EventType.MouseUp)
            {
                _propOpacityUndoPushed = false;
                _propFillUndoPushed = false;
            }
            using (new EditorGUI.DisabledScope(propTarget == null || !HasValidMaskData()))
            {
                int opPct = propTarget != null ? Mathf.RoundToInt(propTarget.opacity * 100f / 255f) : 100;
                int nopPct = EditorGUI.IntSlider(new Rect(x + 50f, y, Mathf.Max(40f, w - 64f), 18f), opPct, 0, 100);
                GUI.Label(new Rect(x, y + 1f, 48f, 16f), new GUIContent("不透明度", "图层不透明度 0–100%：按比例缩放该层合成 alpha；拖动实时反映到画布与场景预览；单选像素图层可调。"), EditorStyles.miniLabel);
                GUI.Label(new Rect(x + w - 14f, y + 1f, 14f, 16f), propTarget != null ? "%" : "—", EditorStyles.miniLabel);
                if (propTarget != null && nopPct != opPct)
                {
                    int nv = Mathf.Clamp(Mathf.RoundToInt(nopPct * 255f / 100f), 0, 255);
                    if (nv != propTarget.opacity)
                    {
                        if (!_propOpacityUndoPushed) { PushLayerStructureUndo("调整图层不透明度"); _propOpacityUndoPushed = true; }
                        propTarget.opacity = nv;
                        MarkEdited();
                    }
                }
                y += 20f;
                int flPct = propTarget != null ? Mathf.RoundToInt(propTarget.fill * 100f / 255f) : 100;
                int nflPct = EditorGUI.IntSlider(new Rect(x + 50f, y, Mathf.Max(40f, w - 64f), 18f), flPct, 0, 100);
                GUI.Label(new Rect(x, y + 1f, 48f, 16f), new GUIContent("填充", "图层填充 0–100%：按比例缩放该层像素自身 alpha（与不透明度相乘）；拖动实时反映到画布与场景预览；单选像素图层可调。"), EditorStyles.miniLabel);
                GUI.Label(new Rect(x + w - 14f, y + 1f, 14f, 16f), propTarget != null ? "%" : "—", EditorStyles.miniLabel);
                if (propTarget != null && nflPct != flPct)
                {
                    int nv = Mathf.Clamp(Mathf.RoundToInt(nflPct * 255f / 100f), 0, 255);
                    if (nv != propTarget.fill)
                    {
                        if (!_propFillUndoPushed) { PushLayerStructureUndo("调整图层填充"); _propFillUndoPushed = true; }
                        propTarget.fill = nv;
                        MarkEdited();
                    }
                }
                y += 20f;
                // v0.12.9：混合模式下拉（接入 CPU/GPU 合成、撤销/重做、工程保存）
                int blendIdx = propTarget != null ? MaskBlend.MenuIndex(propTarget.blendMode) : 0;
                GUI.Label(new Rect(x, y + 1f, 48f, 16f), new GUIContent("混合", "图层混合模式：与下方图层按所选模式合成（CPU/GPU 同公式，非分离模式自动用 CPU）；单选像素图层可调。"), EditorStyles.miniLabel);
                int newBlendIdx = EditorGUI.Popup(new Rect(x + 50f, y, Mathf.Max(60f, w - 50f), 18f), blendIdx, MaskBlend.MenuNames);
                if (propTarget != null && newBlendIdx != blendIdx)
                {
                    SetLayerBlendModeFromMenu(propTarget, newBlendIdx);
                }
                y += 22f;
            }
            y += 4f;

            if (!HasValidMaskData() || _layerRoots.Count == 0)
            {
                GUI.Label(new Rect(x, y, w, 40f), "先选择贴图；每个贴图会建立独立图层栈。", EditorStyles.wordWrappedMiniLabel);
                return;
            }

            // 两行提示在 264px 宽面板会折成 3 行；Footer 高度留足，避免最后一行被裁切。
            const float footerH = 62f;
            float footerY = rect.yMax - footerH;
            float listH = Mathf.Max(60f, footerY - 4f - y);
            Rect listRect = new Rect(x, y, w, listH);
            DrawLayerList(listRect);
            GUI.Label(new Rect(x, footerY, w, footerH),
                "选层 / Ctrl·Shift 多选 · 拖动排序或拖入分组 · 滚轮滚动\n向下剪切 Ctrl+Alt+G · 复制 Ctrl+J\n撤销 Alt+Z / 重做 Ctrl+Shift+Z",
                EditorStyles.wordWrappedMiniLabel);
        }

        /// <summary>v0.12.9：由混合模式下拉触发的统一入口（真实 UI 与探针同路径）；一次选择入一条结构撤销，随后 MarkEdited 即时重合成。</summary>
        private void SetLayerBlendModeFromMenu(MaskLayerNode target, int menuIndex)
        {
            if (target == null || target.isGroup || !HasValidMaskData()) return;
            if (menuIndex < 0 || menuIndex >= MaskBlend.MenuKeys.Length) return;
            string key = MaskBlend.MenuKeys[menuIndex];
            if (MaskBlend.NormalizeKey(target.blendMode) == key) return;
            PushLayerStructureUndo("调整图层混合模式");
            target.blendMode = key;
            MarkEdited();
        }

        // ------------------------------------------------------------
        // v0.12.13：向下剪切（剪贴蒙版）——真实 UI 按钮 / Ctrl+Alt+G / 探针共用同一入口
        // ------------------------------------------------------------

        private int SelectedPixelLayerCount()
        {
            int c = 0;
            foreach (MaskLayerNode n in _selectedNodes) if (n != null && !n.isGroup) c++;
            if (c == 0 && _selectedNodes.Count == 0 && _selectedNode != null && !_selectedNode.isGroup) c = 1;
            return c;
        }

        private bool SelectedHasClipping()
        {
            foreach (MaskLayerNode n in _selectedNodes) if (n != null && !n.isGroup && n.clipping) return true;
            if (_selectedNodes.Count == 0 && _selectedNode != null && !_selectedNode.isGroup && _selectedNode.clipping) return true;
            return false;
        }

        /// <summary>
        /// Photoshop 式“向下剪切 / 取消剪贴”：选中图层若有下方最近的非剪贴像素图层 → 设剪贴；
        /// 已剪贴的再次触发 → 取消。最底层、分组、无可依附基底会明确提示并跳过。一次操作一条结构撤销。
        /// </summary>
        private void ToggleClippingSelected()
        {
            if (!HasValidMaskData())
            {
                SetStatus("向下剪切：请先打开文档并选中像素图层。", MessageType.Warning);
                return;
            }
            var selected = new List<MaskLayerNode>();
            foreach (MaskLayerNode n in _selectedNodes) if (n != null) selected.Add(n);
            if (selected.Count == 0 && _selectedNode != null) selected.Add(_selectedNode);
            if (selected.Count == 0 && _activeLayer != null) selected.Add(_activeLayer);
            if (selected.Count == 0)
            {
                SetStatus("向下剪切：当前没有选中的图层。", MessageType.Warning);
                return;
            }
            var actions = new List<KeyValuePair<MaskLayerNode, bool>>();
            int groupSkipped = 0, noBaseSkipped = 0, onCount = 0, offCount = 0;
            for (int i = 0; i < selected.Count; i++)
            {
                MaskLayerNode n = selected[i];
                if (n == null) continue;
                if (n.isGroup) { groupSkipped++; continue; }
                if (n.clipping) { actions.Add(new KeyValuePair<MaskLayerNode, bool>(n, false)); offCount++; continue; }
                MaskLayerNode b;
                if (!TryFindClipBase(n, out b)) { noBaseSkipped++; continue; }
                actions.Add(new KeyValuePair<MaskLayerNode, bool>(n, true)); onCount++;
            }
            if (actions.Count == 0)
            {
                string why = noBaseSkipped > 0 ? "下方没有可依附的非剪贴像素图层（最底层无法向下剪贴）" : "分组暂不支持向下剪贴（仅像素图层可用）";
                if (groupSkipped > 0 && noBaseSkipped > 0) why = "分组暂不支持；且部分图层下方没有可依附的像素图层";
                SetStatus("向下剪切：" + why + "。", MessageType.Warning);
                return;
            }
            string label = onCount > 0 && offCount == 0 ? "向下剪贴" : (offCount > 0 && onCount == 0 ? "取消向下剪贴" : "切换向下剪贴");
            PushLayerStructureUndo(label);
            for (int i = 0; i < actions.Count; i++)
            {
                MaskLayerNode n = actions[i].Key;
                n.clipping = actions[i].Value;
            }
            string msg = (onCount > 0 ? "已向下剪贴 " + onCount + " 个图层" : "已取消 " + offCount + " 个图层的向下剪贴");
            if (onCount > 0 && offCount > 0) msg = "剪贴状态已切换：新剪贴 " + onCount + "，取消 " + offCount;
            if (groupSkipped > 0) msg += "；分组跳过 " + groupSkipped + " 项（不支持）";
            if (noBaseSkipped > 0) msg += "；无基底跳过 " + noBaseSkipped + " 项";
            MarkEdited();
            if (_layerRows.Count > 0) RebuildLayerRows();
            SetStatus("向下剪切：" + msg + "。", groupSkipped > 0 || noBaseSkipped > 0 ? MessageType.Warning : MessageType.Info);
            Repaint();
        }

        /// <summary>清理无基底的剪贴标记（如读入旧/异常工程；最底层剪贴无效，按普通图层处理并提示）。返回清理数量。</summary>
        private int NormalizeClipFlags()
        {
            var all = new List<MaskLayerNode>();
            CollectAllPixelLayersBottomToTop(_layerRoots, all, true);
            MaskLayerNode lastNonClip = null;
            int cleared = 0;
            for (int i = 0; i < all.Count; i++)
            {
                MaskLayerNode n = all[i];
                if (n == null) continue;
                if (n.clipping && lastNonClip == null) { n.clipping = false; cleared++; }
                if (!n.clipping) lastNonClip = n;
            }
            return cleared;
        }

        private void DrawLayerList(Rect listRect)
        {
            Event e = Event.current;
            if (e.type == EventType.Repaint)
            {
                _layerListRect = listRect;
                RebuildLayerRows();
                DrawLayerListRepaint(e);
            }
            else if (e.type == EventType.MouseDown || e.type == EventType.MouseDrag || e.type == EventType.MouseUp || e.type == EventType.ScrollWheel)
            {
                HandleLayerListMouse(e);
            }
        }

        private void FlattenVisibleRows(List<MaskLayerNode> nodes, int depth, MaskLayerNode parentGroup, List<KeyValuePair<MaskLayerNode, int>> flat, List<List<MaskLayerNode>> parents, List<MaskLayerNode> parentGroups, List<int> indices)
        {
            if (nodes == null) return;
            for (int i = 0; i < nodes.Count; i++)
            {
                MaskLayerNode n = nodes[i];
                if (n == null) continue;
                flat.Add(new KeyValuePair<MaskLayerNode, int>(n, depth));
                parents.Add(nodes);
                parentGroups.Add(parentGroup);
                indices.Add(i);
                if (n.isGroup && n.expanded) FlattenVisibleRows(n.children, depth + 1, n, flat, parents, parentGroups, indices);
            }
        }

        private void RebuildLayerRows()
        {
            _layerRows.Clear();
            _layerScrollbarTrack = Rect.zero;
            _layerScrollbarThumb = Rect.zero;
            if (_layerListRect.width <= 1f || _layerListRect.height <= 1f) return;

            var flat = new List<KeyValuePair<MaskLayerNode, int>>();
            var parents = new List<List<MaskLayerNode>>();
            var parentGroups = new List<MaskLayerNode>();
            var indices = new List<int>();
            FlattenVisibleRows(_layerRoots, 0, null, flat, parents, parentGroups, indices);

            _layerContentHeight = flat.Count * LayerRowHeight;
            float maxScroll = Mathf.Max(0f, _layerContentHeight - _layerListRect.height);
            _layerScroll = Mathf.Clamp(_layerScroll, 0f, maxScroll);

            bool needScrollbar = _layerContentHeight > _layerListRect.height + 0.5f;
            float rowsWidth = _layerListRect.width - (needScrollbar ? 12f : 0f);
            for (int i = 0; i < flat.Count; i++)
            {
                var row = new LayerRowInfo
                {
                    node = flat[i].Key,
                    depth = flat[i].Value,
                    parent = parents[i],
                    parentGroup = parentGroups[i],
                    index = indices[i],
                    rect = new Rect(_layerListRect.x, _layerListRect.y + i * LayerRowHeight - _layerScroll, rowsWidth, LayerRowHeight)
                };
                _layerRows.Add(row);
            }

            if (needScrollbar)
            {
                _layerScrollbarTrack = new Rect(_layerListRect.xMax - 10f, _layerListRect.y + 2f, 8f, _layerListRect.height - 4f);
                float trackH = _layerScrollbarTrack.height;
                float thumbH = Mathf.Clamp(_layerListRect.height * _layerListRect.height / Mathf.Max(1f, _layerContentHeight), 24f, trackH);
                float t = maxScroll > 0f ? _layerScroll / maxScroll : 0f;
                _layerScrollbarThumb = new Rect(_layerScrollbarTrack.x, _layerScrollbarTrack.y + (trackH - thumbH) * Mathf.Clamp01(t), _layerScrollbarTrack.width, thumbH);
            }
            if (!_layerDragActive) ResetLayerDropTarget();
        }

        private void ClampLayerScroll()
        {
            float maxScroll = Mathf.Max(0f, _layerContentHeight - _layerListRect.height);
            _layerScroll = Mathf.Clamp(_layerScroll, 0f, maxScroll);
        }

        private void ResetLayerDropTarget()
        {
            _layerDrop.valid = false;
            _layerDrop.parent = null;
            _layerDrop.index = 0;
            _layerDrop.intoGroup = false;
            _layerDrop.group = null;
            _layerDrop.lineY = 0f;
        }

        private void ClearLayerDragState()
        {
            _layerDragCandidate = null;
            _layerDragActive = false;
            _layerPendingSingleSelect = null;
            _layerScrollbarDrag = false;
            _layerScrollbarDragOffset = 0f;
            _layerDragMouse = Vector2.zero;
            ResetLayerDropTarget();
        }

        private void EnsureLayerStyles()
        {
            if (_layerNameStyle != null) return;
            _layerRowIconStyle = new GUIStyle(EditorStyles.miniLabel)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 11,
                clipping = TextClipping.Clip
            };
            _layerRowIconStyle.normal.textColor = new Color(0.88f, 0.88f, 0.88f, 1f);
            _layerNameStyle = new GUIStyle(EditorStyles.miniLabel)
            {
                alignment = TextAnchor.MiddleLeft,
                fontSize = 11,
                clipping = TextClipping.Clip,
                wordWrap = false
            };
            _layerNameStyle.normal.textColor = new Color(0.88f, 0.88f, 0.88f, 1f);
            _layerNameSelectedStyle = new GUIStyle(_layerNameStyle);
            _layerNameSelectedStyle.normal.textColor = Color.white;
            _layerNameSelectedStyle.fontStyle = FontStyle.Bold;
            _layerGroupIconStyle = new GUIStyle(EditorStyles.miniLabel)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 13,
                clipping = TextClipping.Clip
            };
            _layerGroupIconStyle.normal.textColor = new Color(0.86f, 0.92f, 1f, 1f);
            _layerGhostStyle = new GUIStyle(EditorStyles.miniLabel)
            {
                alignment = TextAnchor.MiddleLeft,
                fontSize = 11,
                clipping = TextClipping.Clip
            };
            _layerGhostStyle.normal.textColor = Color.white;
            _layerEmptyStyle = new GUIStyle(EditorStyles.miniLabel)
            {
                alignment = TextAnchor.MiddleCenter,
                wordWrap = true
            };
            _layerEmptyStyle.normal.textColor = new Color(0.7f, 0.7f, 0.7f, 1f);
        }

        private static Rect RowArrowRect(Rect rowRect, int depth)
        {
            float x = rowRect.x + 3f + depth * 12f;
            return new Rect(x, rowRect.y + (LayerRowHeight - 20f) * 0.5f, 20f, 20f);
        }

        private static Rect RowThumbRect(Rect rowRect, int depth)
        {
            float x = rowRect.x + 3f + depth * 12f + 20f;
            return new Rect(x, rowRect.y + (LayerRowHeight - LayerThumbDrawSize) * 0.5f, LayerThumbDrawSize, LayerThumbDrawSize);
        }

        private static Rect RowEyeRect(Rect rowRect, int depth)
        {
            Rect t = RowThumbRect(rowRect, depth);
            return new Rect(t.xMax + 4f, rowRect.y + (LayerRowHeight - 20f) * 0.5f, 20f, 20f);
        }

        private static Rect RowClipRect(Rect rowRect, int depth)
        {
            Rect e = RowEyeRect(rowRect, depth);
            return new Rect(e.xMax + 1f, rowRect.y + (LayerRowHeight - 20f) * 0.5f, 14f, 20f);
        }

        private void DrawLayerListRepaint(Event e)
        {
            EnsureLayerStyles();
            EditorGUI.DrawRect(_layerListRect, new Color(0.145f, 0.145f, 0.145f, 1f));

            if (_layerRows.Count == 0)
            {
                GUI.Label(new Rect(_layerListRect.x + 8f, _layerListRect.y + 12f, _layerListRect.width - 16f, 40f), "没有图层", _layerEmptyStyle);
                return;
            }

            var offset = new Vector2(_layerListRect.x, _layerListRect.y);
            GUI.BeginClip(_layerListRect);
            for (int i = 0; i < _layerRows.Count; i++)
            {
                LayerRowInfo row = _layerRows[i];
                if (row.rect.yMax < _layerListRect.y || row.rect.y > _layerListRect.yMax) continue;
                DrawLayerRow(row, offset);
            }
            if (_layerDragActive && _layerDrop.valid) DrawLayerDropIndicator(offset);
            GUI.EndClip();

            DrawLayerScrollbar();
            if (_layerDragActive) DrawLayerDragGhost();
        }

        private void DrawLayerThumb(Rect thumb, MaskLayerNode node)
        {
            EditorGUI.DrawRect(new Rect(thumb.x - 1f, thumb.y - 1f, thumb.width + 2f, thumb.height + 2f), new Color(0.05f, 0.05f, 0.05f, 1f));
            if (node.isGroup)
            {
                EditorGUI.DrawRect(thumb, new Color(0.26f, 0.30f, 0.36f, 1f));
                GUI.Label(thumb, "▣", _layerGroupIconStyle);
            }
            else
            {
                EnsureLayerThumbnail(node);
                if (node.thumbnail != null) GUI.DrawTexture(thumb, node.thumbnail, ScaleMode.ScaleToFit, true);
                else EditorGUI.DrawRect(thumb, new Color(0.18f, 0.18f, 0.18f, 1f));
            }
        }

        private void DrawLayerRow(LayerRowInfo row, Vector2 offset)
        {
            MaskLayerNode node = row.node;
            bool selected = _selectedNodes.Contains(node);
            bool active = _activeLayer == node;
            bool lead = _selectedNode == node && selected;
            // GUI.BeginClip 会把绘制原点平移裁剪矩形；裁剪内使用相对坐标。
            Rect r = new Rect(row.rect.x - offset.x, row.rect.y - offset.y, row.rect.width, row.rect.height);

            Color bg;
            if (selected) bg = new Color(0.24f, 0.52f, 0.92f, 1f);
            else if (active) bg = new Color(0.32f, 0.40f, 0.52f, 1f);
            else bg = new Color(1f, 1f, 1f, 0.03f);
            EditorGUI.DrawRect(r, bg);
            EditorGUI.DrawRect(new Rect(r.x, r.yMax - 1f, r.width, 1f), new Color(0f, 0f, 0f, 0.28f));
            if (lead) EditorGUI.DrawRect(new Rect(r.x, r.y, 2f, r.height), new Color(1f, 1f, 1f, 0.85f));

            GUI.Label(RowArrowRect(r, row.depth), node.isGroup ? (node.expanded ? "▾" : "▸") : "", _layerRowIconStyle);
            DrawLayerThumb(RowThumbRect(r, row.depth), node);
            GUI.Label(RowEyeRect(r, row.depth), node.visible ? "●" : "○", _layerRowIconStyle);

            Rect eye = RowEyeRect(r, row.depth);
            Rect clipRect = RowClipRect(r, row.depth);
            if (!node.isGroup && node.clipping)
            {
                Color oldContent = GUI.contentColor;
                GUI.contentColor = new Color(0.60f, 0.82f, 1f, 1f);
                GUI.Label(clipRect, new GUIContent("↳", "向下剪贴（Ctrl+Alt+G 取消）：仅在下方向下最近的非剪贴图层不透明处显示"), _layerRowIconStyle);
                GUI.contentColor = oldContent;
            }
            Rect nameRect = new Rect(clipRect.xMax + 1f, r.y, Mathf.Max(10f, r.xMax - clipRect.xMax - 5f), r.height);
            GUI.Label(nameRect, new GUIContent(ShortenName(node.name, 22), node.clipping && !node.isGroup ? "向下剪贴（剪贴蒙版）：仅在下方向下最近的非剪贴图层不透明处显示" : ""), selected ? _layerNameSelectedStyle : _layerNameStyle);
        }

        private void DrawLayerDropIndicator(Vector2 offset)
        {
            if (_layerDrop.intoGroup && _layerDrop.group != null)
            {
                for (int i = 0; i < _layerRows.Count; i++)
                {
                    if (_layerRows[i].node != _layerDrop.group) continue;
                    Rect r = new Rect(_layerRows[i].rect.x - offset.x, _layerRows[i].rect.y - offset.y, _layerRows[i].rect.width, _layerRows[i].rect.height);
                    EditorGUI.DrawRect(r, new Color(0.25f, 0.65f, 1f, 0.22f));
                    Color c = new Color(0.35f, 0.75f, 1f, 1f);
                    EditorGUI.DrawRect(new Rect(r.x, r.y, r.width, 2f), c);
                    EditorGUI.DrawRect(new Rect(r.x, r.yMax - 2f, r.width, 2f), c);
                    EditorGUI.DrawRect(new Rect(r.x, r.y, 2f, r.height), c);
                    EditorGUI.DrawRect(new Rect(r.xMax - 2f, r.y, 2f, r.height), c);
                    break;
                }
                return;
            }
            float y = Mathf.Clamp(_layerDrop.lineY - offset.y, 1f, _layerListRect.height - 1f);
            float x0 = 2f;
            float w = _layerListRect.width - (LayerScrollbarVisible() ? 16f : 4f);
            EditorGUI.DrawRect(new Rect(x0, y - 2f, w, 4f), new Color(0.25f, 0.65f, 1f, 1f));
            EditorGUI.DrawRect(new Rect(x0, y - 3.5f, 8f, 7f), new Color(0.55f, 0.82f, 1f, 1f));
        }

        private bool LayerScrollbarVisible()
        {
            return _layerScrollbarTrack.width > 0f;
        }

        private void DrawLayerScrollbar()
        {
            if (!LayerScrollbarVisible()) return;
            EditorGUI.DrawRect(_layerScrollbarTrack, new Color(0.09f, 0.09f, 0.09f, 1f));
            EditorGUI.DrawRect(_layerScrollbarThumb, _layerScrollbarDrag ? new Color(0.55f, 0.68f, 0.86f, 1f) : new Color(0.42f, 0.44f, 0.48f, 1f));
        }

        private void DrawLayerDragGhost()
        {
            var dragged = GetTopLevelSelectionInDisplayOrder();
            int count = Mathf.Max(1, dragged.Count);
            string text = "移动 " + count + " 项";
            if (_layerDrop.valid && _layerDrop.intoGroup && _layerDrop.group != null) text += " → " + ShortenName(_layerDrop.group.name, 8);
            else if (!_layerDrop.valid) text += "（不可放置）";
            const float gw = 168f;
            const float gh = 22f;
            float x = Mathf.Clamp(_layerDragMouse.x + 12f, _layerListRect.x, Mathf.Max(_layerListRect.x, _layerListRect.xMax - gw));
            float y = Mathf.Clamp(_layerDragMouse.y + 10f, _layerListRect.y, Mathf.Max(_layerListRect.y, _layerListRect.yMax - gh));
            Rect gr = new Rect(x, y, gw, gh);
            EditorGUI.DrawRect(gr, new Color(0.06f, 0.06f, 0.06f, 0.94f));
            EditorGUI.DrawRect(new Rect(gr.x, gr.y, 2f, gr.height), new Color(0.25f, 0.65f, 1f, 1f));
            GUI.Label(new Rect(gr.x + 8f, gr.y + 2f, gr.width - 12f, 18f), text, _layerGhostStyle);
        }

        // ------------------------------------------------------------
        // 鼠标交互：多选、滚动、拖拽
        // ------------------------------------------------------------

        private LayerRowInfo FindLayerRowAt(Vector2 mouse)
        {
            for (int i = 0; i < _layerRows.Count; i++)
            {
                if (_layerRows[i].rect.Contains(mouse)) return _layerRows[i];
            }
            return null;
        }

        private void UpdateLayerScrollFromScrollbar(float mouseY)
        {
            float trackY = _layerScrollbarTrack.y;
            float trackH = _layerScrollbarTrack.height;
            float thumbH = _layerScrollbarThumb.height;
            float range = Mathf.Max(1f, trackH - thumbH);
            float t = Mathf.Clamp01((mouseY - _layerScrollbarDragOffset - trackY) / range);
            float maxScroll = Mathf.Max(0f, _layerContentHeight - _layerListRect.height);
            _layerScroll = t * maxScroll;
            RebuildLayerRows();
        }

        private void HandleLayerListMouse(Event e)
        {
            if (_layerListRect.width <= 1f || _layerListRect.height <= 1f) return;
            Vector2 mouse = e.mousePosition;

            // 滚动条
            if (e.type == EventType.MouseDown && e.button == 0 && LayerScrollbarVisible() && _layerScrollbarTrack.Contains(mouse))
            {
                _layerScrollbarDrag = true;
                _layerScrollbarDragOffset = _layerScrollbarThumb.Contains(mouse) ? (mouse.y - _layerScrollbarThumb.y) : (_layerScrollbarThumb.height * 0.5f);
                UpdateLayerScrollFromScrollbar(mouse.y);
                e.Use();
                Repaint();
                return;
            }
            if (_layerScrollbarDrag)
            {
                if (e.type == EventType.MouseDrag)
                {
                    UpdateLayerScrollFromScrollbar(mouse.y);
                    e.Use();
                    Repaint();
                    return;
                }
                if (e.type == EventType.MouseUp)
                {
                    _layerScrollbarDrag = false;
                    e.Use();
                    Repaint();
                    return;
                }
            }

            // 滚轮
            if (e.type == EventType.ScrollWheel && _layerListRect.Contains(mouse))
            {
                // v0.12.13：Unity 的 ScrollWheel delta.y 向下为正，旧代码用 -= 把方向搞反：
                // 列表停在顶部时向下滚反而被 clamp 在 0 → 表现为“只能拖动排序、不能向下滚动”。
                _layerScroll += e.delta.y * LayerRowHeight * 2f;
                ClampLayerScroll();
                e.Use();
                Repaint();
                return;
            }

            // 拖拽中
            if (e.type == EventType.MouseDrag)
            {
                if (_layerDragCandidate != null)
                {
                    if (!_layerDragActive && (mouse - _layerDragStartMouse).sqrMagnitude >= 25f)
                    {
                        _layerDragActive = true;
                        _layerPendingSingleSelect = null;
                    }
                    if (_layerDragActive)
                    {
                        _layerDragMouse = mouse;
                        AutoScrollWhileDragging(mouse);
                        ComputeLayerDropTarget(mouse);
                        e.Use();
                        Repaint();
                    }
                }
                return;
            }

            // 释放
            if (e.type == EventType.MouseUp)
            {
                if (_layerDragCandidate != null)
                {
                    if (_layerDragActive)
                    {
                        ComputeLayerDropTarget(mouse);
                        if (_layerDrop.valid) ApplyLayerDrop();
                        ClearLayerDragState();
                        e.Use();
                        Repaint();
                        return;
                    }
                    if (_layerPendingSingleSelect != null && _selectedNodes.Count > 1)
                    {
                        MaskLayerNode node = _layerPendingSingleSelect;
                        SelectOnly(node);
                        if (node != null && !node.isGroup) _activeLayer = node;
                    }
                    _layerPendingSingleSelect = null;
                    ClearLayerDragState();
                    e.Use();
                    Repaint();
                    return;
                }
                return;
            }

            // 按下
            if (e.type == EventType.MouseDown && e.button == 0)
            {
                if (!_layerListRect.Contains(mouse)) return;
                LayerRowInfo row = FindLayerRowAt(mouse);
                if (row == null)
                {
                    if (_selectedNodes.Count > 1 && _activeLayer != null)
                    {
                        SelectOnly(_activeLayer);
                        e.Use();
                        Repaint();
                    }
                    return;
                }

                MaskLayerNode node = row.node;
                Rect arrowRect = RowArrowRect(row.rect, row.depth);
                Rect eyeRect = RowEyeRect(row.rect, row.depth);
                if (node.isGroup && arrowRect.Contains(mouse))
                {
                    bool collapsing = node.expanded;
                    node.expanded = !node.expanded;
                    if (collapsing) PruneSelectionUnderCollapsed(node);
                    ClearLayerDragState();
                    e.Use();
                    Repaint();
                    return;
                }
                if (eyeRect.Contains(mouse))
                {
                    PushLayerStructureUndo(node.visible ? "隐藏图层/分组" : "显示图层/分组");
                    node.visible = !node.visible;
                    MarkEdited();
                    ClearLayerDragState();
                    e.Use();
                    Repaint();
                    return;
                }

                _layerDragCandidate = node;
                _layerDragStartMouse = mouse;
                _layerDragMouse = mouse;
                _layerDragActive = false;

                bool ctrl = e.control || e.command;
                bool shift = e.shift;
                if (shift)
                {
                    _layerPendingSingleSelect = null;
                    ApplyShiftLayerSelection(node, ctrl);
                }
                else if (ctrl)
                {
                    _layerPendingSingleSelect = null;
                    ToggleLayerSelection(node);
                }
                else
                {
                    _selectionAnchor = node;
                    if (_selectedNodes.Contains(node) && _selectedNodes.Count > 1)
                    {
                        // 保持多选，允许直接拖动整组；单击（未拖动）释放时才收敛为单选。
                        _layerPendingSingleSelect = node;
                        _selectedNode = node;
                        if (!node.isGroup) _activeLayer = node;
                    }
                    else
                    {
                        SelectOnly(node);
                        if (!node.isGroup) _activeLayer = node;
                        _layerPendingSingleSelect = node;
                    }
                }
                e.Use();
                Repaint();
            }
        }

        private void PruneSelectionUnderCollapsed(MaskLayerNode group)
        {
            if (group == null) return;
            var remove = new List<MaskLayerNode>();
            foreach (MaskLayerNode n in _selectedNodes)
            {
                if (n != group && IsNodeInSubtree(group, n)) remove.Add(n);
            }
            for (int i = 0; i < remove.Count; i++) _selectedNodes.Remove(remove[i]);
            if (_selectedNodes.Count == 0) _selectedNodes.Add(group);
            if (_selectedNode == null || !_selectedNodes.Contains(_selectedNode)) _selectedNode = group;
            if (_selectionAnchor == null || !_selectedNodes.Contains(_selectionAnchor)) _selectionAnchor = group;
        }

        private void ToggleLayerSelection(MaskLayerNode node)
        {
            if (node == null) return;
            if (_selectedNodes.Contains(node))
            {
                if (_selectedNodes.Count > 1)
                {
                    _selectedNodes.Remove(node);
                    if (_activeLayer == node)
                    {
                        MaskLayerNode alt = FirstSelectedLayer();
                        if (alt != null) _activeLayer = alt;
                    }
                }
            }
            else
            {
                _selectedNodes.Add(node);
                if (!node.isGroup) _activeLayer = node;
            }
            _selectionAnchor = node;
            _selectedNode = _selectedNodes.Contains(node) ? node : (FirstSelectedLayer() ?? FirstSelectedNode());
            if (_selectedNode == null || !_selectedNodes.Contains(_selectedNode)) _selectedNode = FirstSelectedNode();
            if (_selectedNodes.Count == 0 && _selectedNode != null) _selectedNodes.Add(_selectedNode);
        }

        private void ApplyShiftLayerSelection(MaskLayerNode node, bool add)
        {
            if (node == null) return;
            MaskLayerNode anchor = _selectionAnchor;
            if (anchor == null || !ContainsNode(_layerRoots, anchor)) anchor = _selectedNode ?? node;
            int a = -1;
            int b = -1;
            for (int i = 0; i < _layerRows.Count; i++)
            {
                if (_layerRows[i].node == anchor) a = i;
                if (_layerRows[i].node == node) b = i;
            }
            if (a >= 0 && b >= 0)
            {
                if (!add) _selectedNodes.Clear();
                int lo = Mathf.Min(a, b);
                int hi = Mathf.Max(a, b);
                for (int i = lo; i <= hi; i++) _selectedNodes.Add(_layerRows[i].node);
            }
            else
            {
                if (!add) _selectedNodes.Clear();
                _selectedNodes.Add(node);
                anchor = node;
            }
            _selectedNode = node;
            _selectionAnchor = anchor;
            if (!node.isGroup) _activeLayer = node;
            else if (_activeLayer == null || !_selectedNodes.Contains(_activeLayer))
            {
                MaskLayerNode alt = FirstSelectedLayer();
                if (alt != null) _activeLayer = alt;
            }
            if (!_selectedNodes.Contains(_selectedNode)) _selectedNode = FirstSelectedNode();
        }

        private void AutoScrollWhileDragging(Vector2 mouse)
        {
            if (_layerListRect.width <= 1f || _layerListRect.height <= 1f) return;
            if (!_layerListRect.Contains(mouse)) return;
            float before = _layerScroll;
            if (mouse.y < _layerListRect.y + 22f) _layerScroll -= LayerRowHeight * 0.7f;
            else if (mouse.y > _layerListRect.yMax - 22f) _layerScroll += LayerRowHeight * 0.7f;
            if (!Mathf.Approximately(before, _layerScroll))
            {
                ClampLayerScroll();
                RebuildLayerRows();
            }
        }

        private void ComputeLayerDropTarget(Vector2 mouse)
        {
            ResetLayerDropTarget();
            var dragged = GetTopLevelSelectionInDisplayOrder();
            if (dragged.Count == 0 || _layerRows.Count == 0) return;
            if (!_layerListRect.Contains(mouse)) return;

            List<MaskLayerNode> parent = null;
            int index = 0;
            bool into = false;
            MaskLayerNode group = null;
            MaskLayerNode owner = null;
            float lineY = 0f;
            bool have = false;

            LayerRowInfo hit = FindLayerRowAt(mouse);
            if (hit != null)
            {
                float ly = mouse.y - hit.rect.y;
                if (hit.node.isGroup && ly >= LayerRowHeight * 0.28f && ly <= LayerRowHeight * 0.72f)
                {
                    into = true;
                    group = hit.node;
                    parent = hit.node.children;
                    index = 0;
                    owner = hit.node;
                    lineY = hit.rect.y;
                    have = true;
                }
                else
                {
                    bool before;
                    if (hit.node.isGroup) before = ly < LayerRowHeight * 0.5f;
                    else before = ly < LayerRowHeight * 0.5f;
                    parent = hit.parent;
                    index = hit.index + (before ? 0 : 1);
                    owner = hit.parentGroup;
                    lineY = before ? hit.rect.y : hit.rect.yMax;
                    have = true;
                }
            }
            else
            {
                LayerRowInfo first = _layerRows[0];
                LayerRowInfo last = _layerRows[_layerRows.Count - 1];
                if (mouse.y <= first.rect.y + 4f)
                {
                    parent = first.parent;
                    index = first.index;
                    owner = first.parentGroup;
                    lineY = first.rect.y;
                    have = true;
                }
                else if (mouse.y >= last.rect.yMax - 4f)
                {
                    parent = _layerRoots;
                    index = _layerRoots.Count;
                    owner = null;
                    lineY = last.rect.yMax;
                    have = true;
                }
            }
            if (!have || parent == null) return;
            if (owner != null)
            {
                for (int i = 0; i < dragged.Count; i++)
                {
                    if (dragged[i] == owner || IsNodeInSubtree(dragged[i], owner)) return;
                }
            }
            _layerDrop.valid = true;
            _layerDrop.parent = parent;
            _layerDrop.index = index;
            _layerDrop.intoGroup = into;
            _layerDrop.group = group;
            _layerDrop.lineY = lineY;
        }

        private void ApplyLayerDrop()
        {
            if (!_layerDrop.valid || _layerDrop.parent == null) return;
            var dragged = GetTopLevelSelectionInDisplayOrder();
            if (dragged.Count == 0) return;
            PushLayerStructureUndo("拖动排序/移动图层");

            List<MaskLayerNode> targetParent = _layerDrop.parent;
            int insertIndex = _layerDrop.index;
            int removedBefore = 0;
            for (int i = 0; i < dragged.Count; i++)
            {
                MaskLayerNode d = dragged[i];
                if (FindParentAndIndex(d, out List<MaskLayerNode> p, out int idx) && p == targetParent && idx < insertIndex) removedBefore++;
            }
            for (int i = 0; i < dragged.Count; i++)
            {
                if (FindParentAndIndex(dragged[i], out List<MaskLayerNode> p, out int idx)) p.RemoveAt(idx);
            }
            int target = Mathf.Clamp(insertIndex - removedBefore, 0, targetParent.Count);
            targetParent.InsertRange(target, dragged);
            if (_layerDrop.intoGroup && _layerDrop.group != null) _layerDrop.group.expanded = true;

            _selectedNodes.Clear();
            for (int i = 0; i < dragged.Count; i++) _selectedNodes.Add(dragged[i]);
            _selectedNode = dragged[0];
            _selectionAnchor = dragged[0];
            if (!_selectedNode.isGroup) _activeLayer = _selectedNode;
            if (_activeLayer == null || !ContainsNode(_layerRoots, _activeLayer)) _activeLayer = FirstLeaf(_layerRoots);
            NormalizeClipFlags();
            MarkEdited();
        }
    }
}
