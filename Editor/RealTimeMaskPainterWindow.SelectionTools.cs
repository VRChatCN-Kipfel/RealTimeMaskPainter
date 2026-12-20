using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Yuwanovo.MaskPainter
{
    // v0.9.0：PS 式快速选择 / 自由套索 / 渐变工具；所有绘画与渐变都受像素选区限制。
    public sealed partial class RealTimeMaskPainterWindow
    {
        private const int SelectionModeNew = 0;
        private const int SelectionModeAdd = 1;
        private const int SelectionModeSubtract = 2;
        private const int LassoOverlaySize = 1024;
        private const int GradientPreviewSize = 256;

        private static readonly string[] GradientTypeNames = { "线性", "径向", "角度", "反射", "菱形" };
        private static readonly string[] GradientPresetNames = { "前景 → 背景", "前景 → 透明", "背景 → 透明", "黑 → 白" };

        // 快速选择
        private float _quickRadiusPx = 48f;
        private int _quickTolerance = 32;
        private int _quickMode = SelectionModeNew;
        private bool _quickAutoEnhance = true;
        private byte[] _quickSeeds;
        private byte[] _quickBaseSelection;
        private byte[] _quickSelectionBefore;
        private bool _quickHadSelectionBefore;
        private bool _quickStrokeActive;
        private int _quickModeEffective;
        private Vector2 _quickLastUv;
        private bool _quickHasLastUv;
        private double _quickLastComputeTime = -10.0;

        // 套索
        private readonly List<Vector2> _lassoPoints = new List<Vector2>();
        private bool _lassoActive;
        private int _lassoMode = SelectionModeNew;
        private int _lassoModeEffective;
        private bool _lassoAntiAlias = true;
        private float _lassoFeatherPx = 0f;
        private Texture2D _lassoOverlay;
        private Color32[] _lassoOverlayPixels;

        // 渐变
        private int _gradientType = MaskGradient.TypeLinear;
        private int _gradientPreset = MaskGradient.PresetForegroundToBackground;
        private bool _gradientReverse;
        private float _gradientOpacity = 1f;
        private int _nextGradientNumber = 1;
        private bool _gradientDragging;
        private Vector2 _gradientStartUv;
        private Vector2 _gradientEndUv;
        private Texture2D _gradientPreview;
        private Color32[] _gradientPreviewPixels;

        private byte[] ActiveSelectionMask()
        {
            if (!_hasSelection || _selection == null || _selection.Length != _maskW * _maskH) return null;
            return _selection;
        }

        private static int ResolveSelectionMode(bool shift, bool alt, int baseMode)
        {
            if (alt) return SelectionModeSubtract;
            if (shift) return SelectionModeAdd;
            return baseMode;
        }

        private void ResetSelectionToolState()
        {
            _quickStrokeActive = false;
            _quickHasLastUv = false;
            _quickSeeds = null;
            _quickBaseSelection = null;
            _quickSelectionBefore = null;
            _quickHadSelectionBefore = false;
            _lassoActive = false;
            _lassoPoints.Clear();
            DestroyLassoOverlay();
            _marqueeActive = false;
            _gradientDragging = false;
            DestroyGradientPreview();
        }

        private void CleanupSelectionTools()
        {
            ResetSelectionToolState();
        }

        // ------------------------------------------------------------
        // 选区结果合并（新建 / 加选 / 减选）——快速选择与套索共用
        // ------------------------------------------------------------

        private void ApplySelectionResult(byte[] baseSelection, byte[] result, int count, int mode, string label)
        {
            if (result == null || count <= 0)
            {
                SetStatus(label + "：没有选中像素。", MessageType.Info);
                Repaint();
                return;
            }
            byte[] combined;
            string action;
            if (mode == SelectionModeAdd)
            {
                if (baseSelection != null && baseSelection.Length == result.Length)
                {
                    combined = MaskSelection.CombineUnion((byte[])baseSelection.Clone(), result);
                    action = label + "加选";
                }
                else
                {
                    combined = result;
                    action = label;
                }
            }
            else if (mode == SelectionModeSubtract)
            {
                if (baseSelection == null || baseSelection.Length != result.Length)
                {
                    SetStatus(label + "：当前没有可减选的选区。", MessageType.Info);
                    Repaint();
                    return;
                }
                combined = MaskSelection.CombineSubtract((byte[])baseSelection.Clone(), result);
                action = label + "减选";
            }
            else
            {
                combined = result;
                action = label;
            }
            int total = MaskSelection.CountSelected(combined);
            if (total <= 0)
            {
                if (_hasSelection) DeselectSelection();
                SetStatus(action + "后没有剩余选区。", MessageType.Info);
                Repaint();
                return;
            }
            _selection = combined;
            _selectionCount = total;
            _hasSelection = true;
            RebuildSelectionOverlay(true);
            SetStatus(action + "：" + total + " 像素。", MessageType.Info);
            Repaint();
        }

        // ------------------------------------------------------------
        // 快速选择工具（PS Quick Selection 风格：可调笔刷 + 连续颜色区域 + 边缘增强）
        // ------------------------------------------------------------

        private void EnsureQuickSeeds()
        {
            if (_quickSeeds == null || _quickSeeds.Length != _maskW * _maskH) _quickSeeds = new byte[_maskW * _maskH];
        }

        private void StampQuickSeeds(Vector2 uv, bool hasSegment)
        {
            if (!HasValidMaskData()) return;
            EnsureQuickSeeds();
            Vector2 b = MaskPainterBrush.UvToPixel(uv, _maskW, _maskH);
            float radius = Mathf.Max(2f, _quickRadiusPx);
            if (hasSegment)
            {
                Vector2 a = MaskPainterBrush.UvToPixel(_quickLastUv, _maskW, _maskH);
                float dist = Vector2.Distance(a, b);
                if (dist > 0.01f)
                {
                    int steps = Mathf.Min(256, Mathf.CeilToInt(dist / Mathf.Max(1f, radius * 0.35f)));
                    for (int i = 1; i <= steps; i++)
                    {
                        StampQuickSeedAt(Vector2.Lerp(a, b, i / (float)steps), radius);
                    }
                    return;
                }
            }
            StampQuickSeedAt(b, radius);
        }

        private void StampQuickSeedAt(Vector2 center, float radius)
        {
            int w = _maskW;
            int h = _maskH;
            int x0 = Mathf.Max(0, Mathf.FloorToInt(center.x - radius));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(center.y - radius));
            int x1 = Mathf.Min(w - 1, Mathf.CeilToInt(center.x + radius));
            int y1 = Mathf.Min(h - 1, Mathf.CeilToInt(center.y + radius));
            float rr = radius * radius;
            for (int y = y0; y <= y1; y++)
            {
                float dy = (y + 0.5f) - center.y;
                int row = y * w;
                for (int x = x0; x <= x1; x++)
                {
                    float dx = (x + 0.5f) - center.x;
                    if (dx * dx + dy * dy <= rr) _quickSeeds[row + x] = 255;
                }
            }
        }

        private void HandleQuickSelectionMouseDown(Vector2 uv, Event e)
        {
            if (!HasValidMaskData()) return;
            if (ReferenceCanvasPixels() == null)
            {
                SetStatus("无法读取原始贴图像素，快速选择不可用。", MessageType.Warning);
                return;
            }
            _quickSeeds = new byte[_maskW * _maskH];
            _quickModeEffective = ResolveSelectionMode(e.shift, e.alt, _quickMode);
            _quickHadSelectionBefore = _hasSelection && _selection != null;
            _quickSelectionBefore = _quickHadSelectionBefore ? (byte[])_selection.Clone() : null;
            _quickBaseSelection = _quickHadSelectionBefore ? (byte[])_selection.Clone() : null;
            _quickStrokeActive = true;
            _quickHasLastUv = false;
            _quickLastComputeTime = -10.0;
            _quickLastUv = uv;
            _quickHasLastUv = true;
            StampQuickSeeds(uv, false);
            ComputeQuickSelection();
        }

        private void HandleQuickSelectionMouseDrag(Vector2 uv)
        {
            if (!_quickStrokeActive) return;
            StampQuickSeeds(uv, _quickHasLastUv);
            _quickLastUv = uv;
            _quickHasLastUv = true;
            double now = EditorApplication.timeSinceStartup;
            if (now - _quickLastComputeTime >= 0.045)
            {
                ComputeQuickSelection();
            }
            else
            {
                Repaint();
            }
        }

        private void HandleQuickSelectionMouseUp(Vector2 uv)
        {
            if (!_quickStrokeActive) return;
            StampQuickSeeds(uv, _quickHasLastUv);
            _quickStrokeActive = false;
            _quickHasLastUv = false;
            ComputeQuickSelection();
            _quickBaseSelection = null;
            _quickSelectionBefore = null;
            _quickHadSelectionBefore = false;
            _quickSeeds = null;
        }

        private void ComputeQuickSelection()
        {
            Color32[] refPx = ReferenceCanvasPixels();
            if (!HasValidMaskData() || _quickSeeds == null || refPx == null) return;
            _quickLastComputeTime = EditorApplication.timeSinceStartup;
            int count;
            byte[] result = MaskSelection.QuickSelect(refPx, _maskW, _maskH, _quickSeeds, _quickTolerance, _quickAutoEnhance, out count);
            ApplySelectionResult(_quickBaseSelection, result, count, _quickModeEffective, "快速选择");
        }

        private bool CancelQuickSelectionEdit()
        {
            if (!_quickStrokeActive) return false;
            _quickStrokeActive = false;
            _quickHasLastUv = false;
            _quickSeeds = null;
            _quickBaseSelection = null;
            if (_quickHadSelectionBefore && _quickSelectionBefore != null && _quickSelectionBefore.Length == _maskW * _maskH)
            {
                _selection = (byte[])_quickSelectionBefore.Clone();
                _selectionCount = MaskSelection.CountSelected(_selection);
                _hasSelection = true;
                RebuildSelectionOverlay(true);
            }
            else if (_quickSelectionBefore == null && _quickHadSelectionBefore == false)
            {
                _selection = null;
                _selectionCount = 0;
                _hasSelection = false;
                _selectionEdgeIndices.Clear();
                DestroySelectionOverlay();
            }
            _quickSelectionBefore = null;
            _quickHadSelectionBefore = false;
            SetStatus("已取消快速选择笔画。", MessageType.Info);
            Repaint();
            return true;
        }

        // ------------------------------------------------------------
        // 自由套索工具（PS Lasso 风格：按住描边，松开闭合，抗锯齿/羽化）
        // ------------------------------------------------------------

        private void HandleLassoToolMouseDown(Vector2 uv, Event e)
        {
            if (!HasValidMaskData()) return;
            _lassoActive = true;
            _lassoPoints.Clear();
            _lassoPoints.Add(uv);
            _lassoModeEffective = ResolveSelectionMode(e.shift, e.alt, _lassoMode);
            DestroyLassoOverlay();
            Repaint();
        }

        private void HandleLassoToolMouseDrag(Vector2 uv)
        {
            if (!_lassoActive) return;
            if (_lassoPoints.Count > 0)
            {
                Vector2 last = _lassoPoints[_lassoPoints.Count - 1];
                if ((uv - last).sqrMagnitude < 0.0000012f) return;
            }
            if (_lassoPoints.Count < 8192) _lassoPoints.Add(uv);
            RebuildLassoOverlay();
            Repaint();
        }

        private void HandleLassoToolMouseUp(Vector2 uv)
        {
            if (!_lassoActive) return;
            _lassoActive = false;
            if (_lassoPoints.Count > 0)
            {
                Vector2 last = _lassoPoints[_lassoPoints.Count - 1];
                if ((uv - last).sqrMagnitude > 0.0000004f) _lassoPoints.Add(uv);
            }
            DestroyLassoOverlay();
            if (_lassoPoints.Count < 3)
            {
                _lassoPoints.Clear();
                SetStatus("套索至少需要拖动出一段闭合区域。", MessageType.Info);
                Repaint();
                return;
            }
            byte[] baseSelection = (_hasSelection && _selection != null && _selection.Length == _maskW * _maskH) ? (byte[])_selection.Clone() : null;
            int count;
            byte[] result = MaskSelection.RasterizePolygon(_lassoPoints, _maskW, _maskH, _lassoAntiAlias, _lassoFeatherPx, out count);
            _lassoPoints.Clear();
            if (result == null || count <= 0)
            {
                SetStatus("套索没有围出有效面积。", MessageType.Info);
                Repaint();
                return;
            }
            string label = "套索" + (_lassoAntiAlias ? "（抗锯齿）" : "") + (_lassoFeatherPx > 0.05f ? "（羽化 " + _lassoFeatherPx.ToString("0.#") + "px）" : "");
            ApplySelectionResult(baseSelection, result, count, _lassoModeEffective, label);
        }

        private bool CancelLassoEdit()
        {
            if (!_lassoActive && _lassoPoints.Count == 0) return false;
            _lassoActive = false;
            _lassoPoints.Clear();
            DestroyLassoOverlay();
            SetStatus("已取消套索。", MessageType.Info);
            Repaint();
            return true;
        }

        private void DestroyLassoOverlay()
        {
            if (_lassoOverlay != null)
            {
                DestroyImmediate(_lassoOverlay);
                _lassoOverlay = null;
            }
            _lassoOverlayPixels = null;
        }

        private void RebuildLassoOverlay()
        {
            if (_lassoPoints.Count < 2)
            {
                DestroyLassoOverlay();
                return;
            }
            int size = LassoOverlaySize;
            if (_lassoOverlay == null)
            {
                _lassoOverlay = new Texture2D(size, size, TextureFormat.RGBA32, false, false);
                _lassoOverlay.hideFlags = HideFlags.HideAndDontSave;
                _lassoOverlay.wrapMode = TextureWrapMode.Clamp;
                _lassoOverlay.filterMode = FilterMode.Bilinear;
            }
            if (_lassoOverlayPixels == null || _lassoOverlayPixels.Length != size * size) _lassoOverlayPixels = new Color32[size * size];
            System.Array.Clear(_lassoOverlayPixels, 0, _lassoOverlayPixels.Length);
            Color32 outline = new Color32(0, 0, 0, 230);
            Color32 main = new Color32(70, 255, 255, 255);
            for (int pass = 0; pass < 2; pass++)
            {
                Color32 c = pass == 0 ? outline : main;
                int thickness = pass == 0 ? 3 : 1;
                for (int i = 0; i + 1 < _lassoPoints.Count; i++)
                {
                    RasterizeLine(_lassoOverlayPixels, size, _lassoPoints[i], _lassoPoints[i + 1], c, thickness);
                }
            }
            int sx = Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(_lassoPoints[0].x) * (size - 1)), 0, size - 1);
            int sy = Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(_lassoPoints[0].y) * (size - 1)), 0, size - 1);
            PlotSquare(_lassoOverlayPixels, size, sx, sy, 3, new Color32(0, 0, 0, 255));
            PlotSquare(_lassoOverlayPixels, size, sx, sy, 1, new Color32(255, 255, 255, 255));
            _lassoOverlay.SetPixels32(_lassoOverlayPixels);
            _lassoOverlay.Apply(false);
        }

        // ------------------------------------------------------------
        // 渐变工具（PS Gradient 风格：5 种类型/预设/反向/不透明度；每次生成新图层；受选区限制）
        // ------------------------------------------------------------

        private MaskGradient.GradientSettings BuildGradientSettings()
        {
            return new MaskGradient.GradientSettings
            {
                type = _gradientType,
                preset = _gradientPreset,
                reverse = _gradientReverse,
                opacity = _gradientOpacity,
                foreground = _fgColor,
                background = _bgColor
            };
        }

        private Vector2 ConstrainGradientEnd(Vector2 startUv, Vector2 endUv)
        {
            Vector2 s = new Vector2(startUv.x * _maskW, startUv.y * _maskH);
            Vector2 e = new Vector2(endUv.x * _maskW, endUv.y * _maskH);
            Vector2 d = e - s;
            float len = d.magnitude;
            if (len < 1e-4f) return endUv;
            float step = Mathf.PI / 4f;
            float angle = Mathf.Atan2(d.y, d.x);
            float snapped = Mathf.Round(angle / step) * step;
            Vector2 e2 = s + new Vector2(Mathf.Cos(snapped), Mathf.Sin(snapped)) * len;
            return new Vector2(Mathf.Clamp01(e2.x / Mathf.Max(1, _maskW)), Mathf.Clamp01(e2.y / Mathf.Max(1, _maskH)));
        }

        private void HandleGradientMouseDown(Vector2 uv)
        {
            if (!HasValidMaskData()) return;
            _gradientDragging = true;
            _gradientStartUv = uv;
            _gradientEndUv = uv;
            DestroyGradientPreview();
            Repaint();
        }

        private void HandleGradientMouseDrag(Vector2 uv, bool constrain)
        {
            if (!_gradientDragging) return;
            _gradientEndUv = constrain ? ConstrainGradientEnd(_gradientStartUv, uv) : uv;
            BuildGradientPreview();
            Repaint();
        }

        private void HandleGradientMouseUp(Vector2 uv, bool constrain)
        {
            if (!_gradientDragging) return;
            Vector2 start = _gradientStartUv;
            Vector2 end = constrain ? ConstrainGradientEnd(start, uv) : uv;
            _gradientEndUv = end;
            _gradientDragging = false;
            DestroyGradientPreview();
            Vector2 ds = new Vector2((end.x - start.x) * _maskW, (end.y - start.y) * _maskH);
            if (ds.magnitude < 2f)
            {
                SetStatus("渐变拖动距离太短，已取消。", MessageType.Info);
                Repaint();
                return;
            }
            CommitGradientLayer(start, end);
        }

        private bool CancelGradientDrag()
        {
            if (!_gradientDragging) return false;
            _gradientDragging = false;
            DestroyGradientPreview();
            SetStatus("已取消渐变。", MessageType.Info);
            Repaint();
            return true;
        }

        private void DestroyGradientPreview()
        {
            if (_gradientPreview != null)
            {
                DestroyImmediate(_gradientPreview);
                _gradientPreview = null;
            }
            _gradientPreviewPixels = null;
        }

        private void BuildGradientPreview()
        {
            if (!HasValidMaskData()) return;
            int size = GradientPreviewSize;
            if (_gradientPreview == null)
            {
                _gradientPreview = new Texture2D(size, size, TextureFormat.RGBA32, false, false);
                _gradientPreview.hideFlags = HideFlags.HideAndDontSave;
                _gradientPreview.wrapMode = TextureWrapMode.Clamp;
                _gradientPreview.filterMode = FilterMode.Bilinear;
            }
            if (_gradientPreviewPixels == null || _gradientPreviewPixels.Length != size * size) _gradientPreviewPixels = new Color32[size * size];
            MaskGradient.GradientSettings settings = BuildGradientSettings();
            Vector2 startPx = new Vector2(_gradientStartUv.x * _maskW, _gradientStartUv.y * _maskH);
            Vector2 endPx = new Vector2(_gradientEndUv.x * _maskW, _gradientEndUv.y * _maskH);
            byte[] sel = ActiveSelectionMask();
            for (int py = 0; py < size; py++)
            {
                float v = (py + 0.5f) / size;
                float my = v * _maskH;
                int sy = Mathf.Clamp((int)(v * _maskH), 0, _maskH - 1);
                for (int px = 0; px < size; px++)
                {
                    float u = (px + 0.5f) / size;
                    float mx = u * _maskW;
                    Color32 c = MaskGradient.Evaluate(mx, my, startPx, endPx, settings);
                    if (sel != null)
                    {
                        int sx = Mathf.Clamp((int)(u * _maskW), 0, _maskW - 1);
                        float cov = sel[sy * _maskW + sx] / 255f;
                        c.a = (byte)Mathf.RoundToInt(c.a * cov);
                        if (c.a == 0) c = new Color32(0, 0, 0, 0);
                    }
                    _gradientPreviewPixels[py * size + px] = c;
                }
            }
            _gradientPreview.SetPixels32(_gradientPreviewPixels);
            _gradientPreview.Apply(false);
        }

        private void CommitGradientLayer(Vector2 startUv, Vector2 endUv)
        {
            if (!HasValidMaskData()) return;
            byte[] sel = ActiveSelectionMask();
            int nonZero;
            Color32[] pixels = MaskGradient.BuildLayerPixels(_maskW, _maskH, startUv, endUv, BuildGradientSettings(), sel, out nonZero);
            if (pixels == null || nonZero <= 0)
            {
                SetStatus("渐变没有产生任何像素。", MessageType.Info);
                Repaint();
                return;
            }

            MaskLayerNode prevActive = _activeLayer;
            MaskLayerNode prevSelected = _selectedNode;
            MaskLayerNode prevAnchor = _selectionAnchor;
            var prevSet = new List<MaskLayerNode>(_selectedNodes);
            int prevGradientNumber = _nextGradientNumber;

            string layerName = "渐变 " + _nextGradientNumber;
            _nextGradientNumber++;

            List<MaskLayerNode> parent;
            int index;
            if (_selectedNode != null)
            {
                if (_selectedNode.isGroup)
                {
                    _selectedNode.expanded = true;
                    parent = _selectedNode.children;
                    index = 0;
                }
                else if (FindParentAndIndex(_selectedNode, out parent, out index))
                {
                    index = Mathf.Clamp(index, 0, parent.Count);
                }
                else
                {
                    parent = _layerRoots;
                    index = 0;
                }
            }
            else
            {
                parent = _layerRoots;
                index = 0;
            }
            if (parent == null) parent = _layerRoots;

            MaskLayerNode layer = CreateLayerNode(layerName, false);
            layer.pixels = pixels;
            layer.thumbnailDirty = true;
            parent.Insert(Mathf.Clamp(index, 0, parent.Count), layer);
            _activeLayer = layer;
            SelectOnly(layer);
            MarkEdited();

            PushUndoState(new UndoState
            {
                createdLayer = layer,
                restoreActive = prevActive,
                restoreSelected = prevSelected,
                restoreSelectedNodes = prevSet,
                restoreAnchor = prevAnchor,
                restoreGradientNumber = prevGradientNumber,
                label = "渐变图层「" + layerName + "」"
            });

            string typeName = _gradientType >= 0 && _gradientType < GradientTypeNames.Length ? GradientTypeNames[_gradientType] : "线性";
            string presetName = _gradientPreset >= 0 && _gradientPreset < GradientPresetNames.Length ? GradientPresetNames[_gradientPreset] : "前景 → 背景";
            SetStatus("已新建渐变图层「" + layerName + "」：" + typeName + " · " + presetName + (sel != null ? " · 仅填充选区" : " · 填充整层") + "。", MessageType.Info);
            Repaint();
        }

        private void DrawGradientGuide(Rect clipRect, Rect drawRect)
        {
            if (!_gradientDragging) return;
            Vector2 clipOrigin = new Vector2(clipRect.x, clipRect.y);
            Vector2 a = UvToCanvas(drawRect, _gradientStartUv) - clipOrigin;
            Vector2 b = UvToCanvas(drawRect, _gradientEndUv) - clipOrigin;
            DrawGuiLine(a, b, new Color(0f, 0f, 0f, 0.85f), 4f);
            DrawGuiLine(a, b, new Color(1f, 1f, 1f, 0.95f), 2f);
            DrawGuiGradientHandle(a, new Color(1f, 1f, 1f, 1f));
            DrawGuiGradientHandle(b, new Color(0.35f, 0.78f, 1f, 1f));
        }

        private static void DrawGuiLine(Vector2 a, Vector2 b, Color color, float thickness)
        {
            float dist = Vector2.Distance(a, b);
            int steps = Mathf.Max(1, Mathf.CeilToInt(dist / 3f));
            for (int i = 0; i <= steps; i++)
            {
                Vector2 p = Vector2.Lerp(a, b, i / (float)steps);
                EditorGUI.DrawRect(new Rect(p.x - thickness * 0.5f, p.y - thickness * 0.5f, thickness, thickness), color);
            }
        }

        private static void DrawGuiGradientHandle(Vector2 p, Color fill)
        {
            EditorGUI.DrawRect(new Rect(p.x - 6f, p.y - 6f, 12f, 12f), new Color(0f, 0f, 0f, 0.9f));
            EditorGUI.DrawRect(new Rect(p.x - 4f, p.y - 4f, 8f, 8f), fill);
        }

        // ------------------------------------------------------------
        // 工具选项 UI
        // ------------------------------------------------------------

        private void DrawQuickSelectionToolOptions()
        {
            EditorGUILayout.LabelField("快速选择", EditorStyles.boldLabel);
            _quickMode = GUILayout.Toolbar(_quickMode, new[] { "新建", "加选", "减选" });
            float maxR = Mathf.Clamp(Mathf.Min(_maskW, _maskH) * 0.5f, 8f, 512f);
            _quickRadiusPx = EditorGUILayout.Slider("笔刷大小(px)", _quickRadiusPx, 4f, maxR);
            _quickTolerance = Mathf.RoundToInt(EditorGUILayout.Slider("颜色容差", _quickTolerance, 0, 128));
            _quickAutoEnhance = EditorGUILayout.Toggle(new GUIContent("边缘增强", "在选区外缘加 1px 过渡覆盖度，减少锯齿（类似 PS Auto-Enhance）"), _quickAutoEnhance);
            EditorGUILayout.LabelField("按住左键涂抹，自动连续选中相近颜色区域；拖得越多覆盖越广。Shift 加选 / Alt 减选（覆盖上方模式）；[ ] 调笔刷；Esc 取消当前笔画。", EditorStyles.wordWrappedMiniLabel);
        }

        private void DrawLassoToolOptions()
        {
            EditorGUILayout.LabelField("套索（自由手绘）", EditorStyles.boldLabel);
            _lassoMode = GUILayout.Toolbar(_lassoMode, new[] { "新建", "加选", "减选" });
            _lassoAntiAlias = EditorGUILayout.Toggle("抗锯齿", _lassoAntiAlias);
            _lassoFeatherPx = EditorGUILayout.Slider("羽化(px)", _lassoFeatherPx, 0f, 24f);
            EditorGUILayout.LabelField("按住左键在画布上自由描边，松开自动闭合成选区；Shift 加选 / Alt 减选（覆盖上方模式）；Esc 取消当前套索。", EditorStyles.wordWrappedMiniLabel);
        }

        private void DrawGradientToolOptions()
        {
            EditorGUILayout.LabelField("渐变（每次新建图层）", EditorStyles.boldLabel);
            _gradientType = EditorGUILayout.Popup("渐变类型", _gradientType, GradientTypeNames);
            _gradientPreset = EditorGUILayout.Popup("颜色", _gradientPreset, GradientPresetNames);
            _gradientReverse = EditorGUILayout.Toggle("反向", _gradientReverse);
            _gradientOpacity = EditorGUILayout.Slider("不透明度", _gradientOpacity, 0f, 1f);
            EditorGUILayout.LabelField("按住左键在画布上拖动：起点=第一种颜色，终点=第二种颜色；按住 Shift 约束到 45°。松开后自动在当前层上方新建「渐变 N」图层（选中分组则建在组内），不会破坏当前层；有选区时只填充选区内。Esc 取消当前拖动。", EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.LabelField("渐变类型参考 PS：线性 / 径向 / 角度（绕起点逆时针扫一圈）/ 反射（起点两侧镜像）/ 菱形。", EditorStyles.miniLabel);
            if (_hasSelection) EditorGUILayout.LabelField("当前选区：" + _selectionCount + " 像素（渐变仅填充选区内）", EditorStyles.miniLabel);
        }
    }
}
