using System;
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
        // v0.12.4：UV 区域快速选择（按场景网格 UV 三角形/UV 岛）。0=自动 1=仅UV区域 2=颜色
        private int _quickUvMode;
        private UvIslandSet _uvIslandSet;
        private const int MaxUvSelectTriangles = 300000;
        private const float UvSelectSnapPx = 3f;
        // v0.12.5：边缘拓补（快速选择选区向外扩展 px；0=默认不扩展；调整时实时重算当前快速选择选区）
        private int _quickExpandPx;
        private bool _quickExpandHasContext;
        private byte[] _quickExpandRawFinal; // 未拓补的最终选区（已含加选/减选合成；边缘拓补在其上统一外扩）
        private byte[] _quickBaseUnExpanded; // 本次快速选择开始前的选区（未拓补基；用于加选/减选）
        private byte[] _quickExpandApplied;
        private string _quickExpandLabel;
        private string _quickExpandDetail;
        private const int MaxQuickExpandPx = 32;

        private sealed class UvIsland
        {
            public int id;
            public int triangleCount;
            public List<MaskSelection.UvTri> tris;
            public Vector2 uvMin;
            public Vector2 uvMax;
            public float areaUv;
        }

        private sealed class UvIslandSet
        {
            public Texture2D texture;
            public bool truncated;
            public readonly List<UvIsland> islands = new List<UvIsland>();
        }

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

        private void ApplySelectionResult(byte[] baseSelection, byte[] result, int count, int mode, string label, string detail = null, bool hardSubtract = false)
        {
            string detailSuffix = string.IsNullOrEmpty(detail) ? "" : "（" + detail + "）";
            if (result == null || count <= 0)
            {
                SetStatus(label + detailSuffix + "：没有选中像素。", MessageType.Info);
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
                    SetStatus(label + detailSuffix + "：当前没有可减选的选区。", MessageType.Info);
                    Repaint();
                    return;
                }
                combined = MaskSelection.CombineSubtract((byte[])baseSelection.Clone(), result);
                // v0.12.4：UV 区域减选时把被减区域的抗锯齿边缘也完全移除，避免相邻发撮边缘残留半透明覆盖度。
                if (hardSubtract)
                {
                    for (int i = 0; i < combined.Length; i++) if (result[i] != 0) combined[i] = 0;
                }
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
                SetStatus(action + detailSuffix + " 后没有剩余选区。", MessageType.Info);
                Repaint();
                return;
            }
            _selection = combined;
            _selectionCount = total;
            _hasSelection = true;
            RebuildSelectionOverlay(true);
            SetStatus(action + detailSuffix + "：" + total + " 像素。", MessageType.Info);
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
            // v0.12.4：UV 区域快速选择 —— 贴图有场景网格 UV 时，单击立即选中点击处的 UV 岛（发撮）。
            if (_quickUvMode != 2)
            {
                UvIslandSet uvSet = EnsureUvIslandSet();
                if (uvSet != null && uvSet.islands.Count > 0)
                {
                    _quickStrokeActive = false;
                    _quickHasLastUv = false;
                    _quickSeeds = null;
                    _quickModeEffective = ResolveSelectionMode(e.shift, e.alt, _quickMode);
                    _quickBaseSelection = _hasSelection && _selection != null ? (byte[])_selection.Clone() : null;
                    _quickBaseUnExpanded = CurrentSelectionAsRawBase();
                    SelectUvIslandAt(uvSet, uv);
                    return;
                }
                if (_quickUvMode == 1)
                {
                    SetStatus("UV 区域选择：当前贴图没有可用 UV 网格（请先点左侧“扫描整个场景”，或把识别方式切到“颜色”）。", MessageType.Warning);
                    Repaint();
                    return;
                }
                // 自动且无 UV 网格 → 退回颜色快速选择
            }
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
            _quickBaseUnExpanded = CurrentSelectionAsRawBase();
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
            _quickBaseUnExpanded = null;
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
            ApplyQuickSelectionResult(result, count, _quickBaseUnExpanded, _quickModeEffective, "快速选择", null, false);
        }

        // ------------------------------------------------------------
        // v0.12.5：快速选择 + 边缘拓补（实时重算当前快速选择选区）
        // ------------------------------------------------------------

        private void ClearQuickExpandContext()
        {
            _quickExpandHasContext = false;
            _quickExpandRawFinal = null;
            _quickBaseUnExpanded = null;
            _quickExpandApplied = null;
            _quickExpandLabel = null;
            _quickExpandDetail = null;
        }

        private byte[] CurrentSelectionAsRawBase()
        {
            if (_quickExpandHasContext && _selection != null && _hasSelection && ReferenceEquals(_selection, _quickExpandApplied) && _quickExpandRawFinal != null)
                return (byte[])_quickExpandRawFinal.Clone();
            return (_selection != null && _hasSelection) ? (byte[])_selection.Clone() : null;
        }

        private static byte[] HardSubtractSelection(byte[] baseSelection, byte[] subtract)
        {
            byte[] result = (byte[])baseSelection.Clone();
            if (subtract == null || subtract.Length != result.Length) return result;
            for (int i = 0; i < result.Length; i++) if (subtract[i] != 0) result[i] = 0;
            return result;
        }

        /// <summary>提交一次快速选择（UV/颜色）结果：先按模式对未拓补基合并出最终未拓补选区，再统一应用边缘拓补；保留上下文供滑杆实时重算。</summary>
        private void ApplyQuickSelectionResult(byte[] rawResult, int rawCount, byte[] baseUnExpanded, int mode, string label, string detail, bool hardSubtract)
        {
            if (rawResult == null) { ApplySelectionResult(baseUnExpanded, rawResult, rawCount, mode, label, detail, hardSubtract); return; }
            byte[] rawFinal;
            string action = label;
            if (mode == SelectionModeAdd)
            {
                rawFinal = baseUnExpanded != null && baseUnExpanded.Length == rawResult.Length
                    ? MaskSelection.CombineUnion((byte[])baseUnExpanded.Clone(), rawResult)
                    : (byte[])rawResult.Clone();
                if (baseUnExpanded != null && baseUnExpanded.Length == rawResult.Length) action = label + "加选";
            }
            else if (mode == SelectionModeSubtract)
            {
                if (baseUnExpanded == null || baseUnExpanded.Length != rawResult.Length)
                {
                    ApplySelectionResult(null, rawResult, rawCount, mode, label, detail, hardSubtract);
                    return;
                }
                rawFinal = hardSubtract ? HardSubtractSelection(baseUnExpanded, rawResult) : MaskSelection.CombineSubtract((byte[])baseUnExpanded.Clone(), rawResult);
                action = label + "减选";
            }
            else
            {
                rawFinal = (byte[])rawResult.Clone();
            }
            _quickExpandRawFinal = rawFinal;
            _quickExpandLabel = action;
            _quickExpandDetail = detail;
            _quickExpandHasContext = true;
            RecomputeQuickExpandedSelection();
        }

        private void RecomputeQuickExpandedSelection()
        {
            if (!_quickExpandHasContext || _quickExpandRawFinal == null || _maskW <= 0 || _maskH <= 0) return;
            byte[] expanded;
            if (_quickExpandPx > 0) expanded = MaskSelection.ExpandSelection(_quickExpandRawFinal, _maskW, _maskH, _quickExpandPx);
            else expanded = (byte[])_quickExpandRawFinal.Clone();
            int count = MaskSelection.CountSelected(expanded);
            string detail = _quickExpandDetail;
            if (_quickExpandPx > 0)
            {
                string ex = "边缘拓补 +" + _quickExpandPx + "px";
                detail = string.IsNullOrEmpty(detail) ? ex : detail + "，" + ex;
            }
            ApplySelectionResult(null, expanded, count, SelectionModeNew, _quickExpandLabel, detail, false);
            _quickExpandApplied = _selection;
        }

        /// <summary>设置边缘拓补像素（0–32）；若当前选区仍是最近一次快速选择结果则实时重算（蚂蚁线/像素统计/后续填充绘制同步）。</summary>
        private void SetQuickExpandPx(int px, bool applyToCurrent)
        {
            px = Mathf.Clamp(px, 0, MaxQuickExpandPx);
            if (_quickExpandPx == px) return;
            _quickExpandPx = px;
            if (applyToCurrent && _quickExpandHasContext && _quickExpandRawFinal != null)
            {
                if (_selection != null && _hasSelection && ReferenceEquals(_selection, _quickExpandApplied))
                {
                    RecomputeQuickExpandedSelection();
                }
                else
                {
                    // 选区已被其它工具/操作替换：不擅自改动当前选区，只让新值作用于下一次快速选择。
                    ClearQuickExpandContext();
                }
            }
            Repaint();
        }

        private bool IsUvQuickPointerMode()
        {
            if (_quickUvMode == 2) return false;
            if (_quickUvMode == 1) return true;
            return HasUvMeshRefs();
        }

        private GUIStyle _uvQuickCursorStyle;

        // ------------------------------------------------------------
        // 快速选择（UV 区域）光标样式：点击靶标（四角括号 + 十字准星 + "UV" 标签），
        // 不再使用画笔大小圆圈；黑底描边+亮青内线，亮/暗贴图上都清晰可见；固定屏幕尺寸，不随笔刷/缩放变化。
        // ------------------------------------------------------------

        private static void DrawCursorLineH(float x, float y, float len, float thickness, Color c)
        {
            EditorGUI.DrawRect(new Rect(x, y - thickness * 0.5f, len, thickness), c);
        }

        private static void DrawCursorLineV(float x, float y, float len, float thickness, Color c)
        {
            EditorGUI.DrawRect(new Rect(x - thickness * 0.5f, y, thickness, len), c);
        }

        private void DrawUvQuickCursor(Rect localBounds, Vector2 m)
        {
            if (_uvQuickCursorStyle == null)
            {
                _uvQuickCursorStyle = new GUIStyle(EditorStyles.miniBoldLabel)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = 10,
                    clipping = TextClipping.Clip,
                    padding = new RectOffset(0, 0, 0, 0)
                };
                _uvQuickCursorStyle.normal.textColor = new Color(0.78f, 0.98f, 1f, 1f);
            }
            Color shadow = new Color(0f, 0f, 0f, 0.9f);
            Color bright = new Color(0.35f, 0.9f, 1f, 1f);
            float x = m.x, y = m.y;
            // 十字准星（中空，避开正中心小点）
            float arm = 17f, gap = 5f;
            DrawCursorLineH(x - arm, y, arm - gap, 3f, shadow);
            DrawCursorLineH(x + gap, y, arm - gap, 3f, shadow);
            DrawCursorLineV(x, y - arm, arm - gap, 3f, shadow);
            DrawCursorLineV(x, y + gap, arm - gap, 3f, shadow);
            DrawCursorLineH(x - arm, y, arm - gap, 1f, bright);
            DrawCursorLineH(x + gap, y, arm - gap, 1f, bright);
            DrawCursorLineV(x, y - arm, arm - gap, 1f, bright);
            DrawCursorLineV(x, y + gap, arm - gap, 1f, bright);
            // 四角括号（点击靶标；固定 30×30 屏幕像素）
            float half = 14f, br = 5f;
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sy = -1; sy <= 1; sy += 2)
                {
                    float cx = x + sx * half;
                    float cy = y + sy * half;
                    DrawCursorLineH(sx < 0 ? cx : cx - br, cy, br, 3f, shadow);
                    DrawCursorLineV(cx, sy < 0 ? cy : cy - br, br, 3f, shadow);
                    DrawCursorLineH(sx < 0 ? cx : cx - br, cy, br, 1.2f, bright);
                    DrawCursorLineV(cx, sy < 0 ? cy : cy - br, br, 1.2f, bright);
                }
            }
            // 中心点
            EditorGUI.DrawRect(new Rect(x - 2.5f, y - 2.5f, 5f, 5f), shadow);
            EditorGUI.DrawRect(new Rect(x - 1f, y - 1f, 2f, 2f), bright);
            // "UV" 标签（深色底 + 青色描边；限制在画布内）
            const float bw = 30f, bh = 17f;
            float bx = Mathf.Clamp(x + 18f, 0f, Mathf.Max(0f, localBounds.width - bw));
            float by = Mathf.Clamp(y - 28f, 0f, Mathf.Max(0f, localBounds.height - bh));
            EditorGUI.DrawRect(new Rect(bx - 1.5f, by - 1.5f, bw + 3f, bh + 3f), shadow);
            EditorGUI.DrawRect(new Rect(bx - 1f, by - 1f, bw + 2f, bh + 2f), bright);
            EditorGUI.DrawRect(new Rect(bx, by, bw, bh), new Color(0.03f, 0.07f, 0.1f, 0.94f));
            GUI.Label(new Rect(bx, by, bw, bh), "UV", _uvQuickCursorStyle);
        }

        private bool CancelQuickSelectionEdit()
        {
            if (!_quickStrokeActive) return false;
            _quickStrokeActive = false;
            _quickHasLastUv = false;
            _quickSeeds = null;
            _quickBaseSelection = null;
            _quickBaseUnExpanded = null;
            ClearQuickExpandContext();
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
        // v0.12.4：UV 区域快速选择（贴图有场景网格 UV 时）
        // 数据来源：_uvRefs[targetTexture] 的网格 UV0 + 三角形（与 UV 线框同源）。
        // UV 岛 = 同一子网格内共享网格顶点边的三角形连通分量（UV 缝合处顶点重复 → 自动分开）。
        // 点击 → 命中 UV 岛（多岛重叠取面积最小；空白 3px 内吸附最近 UV 边缘）→ 光栅化选区（2×2 抗锯齿，内部无接缝）。
        // ------------------------------------------------------------

        private void InvalidateUvIslandSet()
        {
            _uvIslandSet = null;
        }

        private bool HasUvMeshRefs()
        {
            if (_targetTexture == null) return false;
            List<UvSubmeshRef> refs;
            return _uvRefs.TryGetValue(_targetTexture, out refs) && refs != null && refs.Count > 0;
        }

        private static bool IsFiniteUv(Vector2 v)
        {
            return !float.IsNaN(v.x) && !float.IsNaN(v.y) && !float.IsInfinity(v.x) && !float.IsInfinity(v.y);
        }

        private static void ExpandUvBounds(Vector2 v, ref Vector2 mn, ref Vector2 mx)
        {
            if (v.x < mn.x) mn.x = v.x;
            if (v.y < mn.y) mn.y = v.y;
            if (v.x > mx.x) mx.x = v.x;
            if (v.y > mx.y) mx.y = v.y;
        }

        private static int FindTriRoot(List<int> parent, int x)
        {
            while (parent[x] != x)
            {
                parent[x] = parent[parent[x]];
                x = parent[x];
            }
            return x;
        }

        private static void UnionTriSets(List<int> parent, int a, int b)
        {
            a = FindTriRoot(parent, a);
            b = FindTriRoot(parent, b);
            if (a != b) parent[b] = a;
        }

        private static void UnionTriEdge(Dictionary<long, int> edgeFirst, List<int> parent, int tid, int va, int vb)
        {
            int lo = Mathf.Min(va, vb);
            int hi = Mathf.Max(va, vb);
            long key = ((long)lo << 32) | (uint)hi;
            int other;
            if (edgeFirst.TryGetValue(key, out other)) UnionTriSets(parent, tid, other);
            else edgeFirst[key] = tid;
        }

        /// <summary>构建（并缓存）当前贴图的 UV 岛数据；无网格 UV/无有效三角形时返回 null。</summary>
        private UvIslandSet EnsureUvIslandSet()
        {
            if (_targetTexture == null) return null;
            if (_uvIslandSet != null && _uvIslandSet.texture == _targetTexture) return _uvIslandSet;
            _uvIslandSet = null;
            List<UvSubmeshRef> refs;
            if (!_uvRefs.TryGetValue(_targetTexture, out refs) || refs == null || refs.Count == 0) return null;
            var set = new UvIslandSet { texture = _targetTexture };
            int nextIslandId = 0;
            int totalTris = 0;
            for (int r = 0; r < refs.Count; r++)
            {
                Mesh mesh = refs[r].mesh;
                if (mesh == null) continue;
                Vector2[] uvs;
                int[] indices;
                try
                {
                    uvs = mesh.uv;
                    indices = mesh.GetTriangles(refs[r].submesh);
                }
                catch (Exception) { continue; }
                if (uvs == null || uvs.Length == 0 || indices == null || indices.Length < 3) continue;
                var parent = new List<int>();
                var localTris = new List<MaskSelection.UvTri>();
                var edgeFirst = new Dictionary<long, int>();
                for (int i = 0; i + 2 < indices.Length; i += 3)
                {
                    if (totalTris >= MaxUvSelectTriangles) { set.truncated = true; break; }
                    int ia = indices[i], ib = indices[i + 1], ic = indices[i + 2];
                    if (ia < 0 || ib < 0 || ic < 0 || ia >= uvs.Length || ib >= uvs.Length || ic >= uvs.Length) continue;
                    Vector2 a = uvs[ia], b = uvs[ib], c = uvs[ic];
                    if (!IsFiniteUv(a) || !IsFiniteUv(b) || !IsFiniteUv(c)) continue;
                    float area2 = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
                    if (Mathf.Abs(area2) <= 1e-10f) continue;
                    int tid = localTris.Count;
                    localTris.Add(new MaskSelection.UvTri(a, b, c));
                    parent.Add(tid);
                    UnionTriEdge(edgeFirst, parent, tid, ia, ib);
                    UnionTriEdge(edgeFirst, parent, tid, ib, ic);
                    UnionTriEdge(edgeFirst, parent, tid, ic, ia);
                    totalTris++;
                }
                if (localTris.Count == 0) continue;
                var groups = new Dictionary<int, UvIsland>();
                for (int t = 0; t < localTris.Count; t++)
                {
                    int root = FindTriRoot(parent, t);
                    UvIsland island;
                    if (!groups.TryGetValue(root, out island))
                    {
                        island = new UvIsland
                        {
                            id = nextIslandId++,
                            tris = new List<MaskSelection.UvTri>(),
                            uvMin = new Vector2(float.MaxValue, float.MaxValue),
                            uvMax = new Vector2(float.MinValue, float.MinValue)
                        };
                        groups[root] = island;
                    }
                    MaskSelection.UvTri tri = localTris[t];
                    island.tris.Add(tri);
                    island.triangleCount++;
                    ExpandUvBounds(tri.a, ref island.uvMin, ref island.uvMax);
                    ExpandUvBounds(tri.b, ref island.uvMin, ref island.uvMax);
                    ExpandUvBounds(tri.c, ref island.uvMin, ref island.uvMax);
                    island.areaUv += Mathf.Abs((tri.b.x - tri.a.x) * (tri.c.y - tri.a.y) - (tri.b.y - tri.a.y) * (tri.c.x - tri.a.x)) * 0.5f;
                }
                foreach (KeyValuePair<int, UvIsland> kv in groups) set.islands.Add(kv.Value);
                if (set.truncated) break;
            }
            if (set.islands.Count == 0) return null;
            _uvIslandSet = set;
            return set;
        }

        private void SelectUvIslandAt(UvIslandSet set, Vector2 uv)
        {
            if (set == null || set.islands.Count == 0) return;
            Vector2 p = new Vector2(Mathf.Clamp01(uv.x), Mathf.Clamp01(uv.y));
            UvIsland best = null;
            int hitIslands = 0;
            for (int i = 0; i < set.islands.Count; i++)
            {
                UvIsland isl = set.islands[i];
                if (p.x < isl.uvMin.x - 1e-5f || p.x > isl.uvMax.x + 1e-5f || p.y < isl.uvMin.y - 1e-5f || p.y > isl.uvMax.y + 1e-5f) continue;
                bool hit = false;
                for (int t = 0; t < isl.tris.Count; t++)
                {
                    MaskSelection.UvTri tri = isl.tris[t];
                    if (MaskSelection.PointInTriangle(p, tri.a, tri.b, tri.c)) { hit = true; break; }
                }
                if (!hit) continue;
                hitIslands++;
                if (best == null || isl.areaUv < best.areaUv) best = isl;
            }
            bool snapped = false;
            float snapDist = 0f;
            bool holeFilled = false;
            byte[] cachedMask = null;
            if (best == null && _maskW > 0 && _maskH > 0)
            {
                // 点击空白/边缘：在画布像素 3px 内吸附最近的 UV 三角形所属岛（避免点在线缝旁选不中）。
                float tolPx = UvSelectSnapPx;
                float padX = tolPx / _maskW;
                float padY = tolPx / _maskH;
                float nearest = float.MaxValue;
                for (int i = 0; i < set.islands.Count; i++)
                {
                    UvIsland isl = set.islands[i];
                    if (p.x < isl.uvMin.x - padX || p.x > isl.uvMax.x + padX || p.y < isl.uvMin.y - padY || p.y > isl.uvMax.y + padY) continue;
                    for (int t = 0; t < isl.tris.Count; t++)
                    {
                        MaskSelection.UvTri tri = isl.tris[t];
                        float d = MaskSelection.PointToTriangleDistancePx(p, tri.a, tri.b, tri.c, _maskW, _maskH);
                        if (d < nearest)
                        {
                            nearest = d;
                            best = isl;
                        }
                    }
                }
                if (nearest > tolPx) best = null;
                else if (best != null) { snapped = true; snapDist = nearest; }
            }
            if (best == null && _maskW > 0 && _maskH > 0)
            {
                // v0.12.6：点击落在 UV 岛内部的封闭空隙（>3px 吸附范围）时，用最近岛“填实内部空隙”后的掩码判断并选中，
                // 避免内部小片成为无法选中的死角；真正的外部空白仍不选。
                const float holeFallbackPx = 64f;
                float nearest = float.MaxValue;
                UvIsland nearIsland = null;
                for (int i = 0; i < set.islands.Count; i++)
                {
                    UvIsland isl = set.islands[i];
                    for (int t = 0; t < isl.tris.Count; t++)
                    {
                        MaskSelection.UvTri tri = isl.tris[t];
                        float d = MaskSelection.PointToTriangleDistancePx(p, tri.a, tri.b, tri.c, _maskW, _maskH);
                        if (d < nearest) { nearest = d; nearIsland = isl; }
                    }
                }
                if (nearIsland != null && nearest <= holeFallbackPx)
                {
                    int fc;
                    byte[] fm = MaskSelection.RasterizeUvTriangles(nearIsland.tris, _maskW, _maskH, out fc);
                    int qx = Mathf.Clamp(Mathf.FloorToInt(p.x * _maskW), 0, _maskW - 1);
                    int qy = Mathf.Clamp(Mathf.FloorToInt(p.y * _maskH), 0, _maskH - 1);
                    if (fm != null && fm[qy * _maskW + qx] != 0)
                    {
                        best = nearIsland;
                        cachedMask = fm;
                        holeFilled = true;
                        snapped = false;
                    }
                }
            }
            if (best == null)
            {
                SetStatus("UV 区域选择：点击位置不在任何 UV 区域内（请点在发撮内部；空白处不选；可把识别方式切到“颜色”快速选择）。", MessageType.Info);
                Repaint();
                return;
            }
            int count;
            byte[] result = cachedMask ?? MaskSelection.RasterizeUvTriangles(best.tris, _maskW, _maskH, out count);
            count = MaskSelection.CountSelected(result);
            if (result == null || count <= 0)
            {
                SetStatus("UV 区域选择：该 UV 区域在画布内没有可绘制像素。", MessageType.Info);
                Repaint();
                return;
            }
            string detail = "UV 岛 #" + best.id + "，" + best.triangleCount + " 三角形";
            if (snapped) detail += "，吸附最近边缘 " + snapDist.ToString("0.0") + "px";
            if (holeFilled) detail += "，内部空隙已填实";
            if (hitIslands > 1) detail += "，重叠 " + hitIslands + " 个取面积最小";
            if (set.truncated) detail += "，UV 三角形过多已截断";
            ApplyQuickSelectionResult(result, count, _quickBaseUnExpanded, _quickModeEffective, "UV 区域选择", detail, true);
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
            // v0.12.5：边缘拓补（左侧列表下方；默认 0；滑杆实时重算最近一次快速选择选区）
            using (new EditorGUILayout.HorizontalScope())
            {
                int newExpand = EditorGUILayout.IntSlider(new GUIContent("边缘拓补", "边缘拓补（像素）：把快速选择选区边缘向外扩展 N 像素（抗锯齿外扩），解决贴边过紧/漏边；0=不扩展（默认）。调整时实时更新选区/蚂蚁线/像素统计；后续填充/绘制/蒙版使用拓补后的选区。"), _quickExpandPx, 0, MaxQuickExpandPx);
                bool reset = GUILayout.Button(new GUIContent("归零", "恢复边缘拓补为 0（默认，不扩展）"), GUILayout.Width(40f));
                if (reset) newExpand = 0;
                if (newExpand != _quickExpandPx) SetQuickExpandPx(newExpand, true);
            }
            _quickUvMode = GUILayout.Toolbar(_quickUvMode, new[] { "自动", "UV 区域", "颜色" });
            bool uvRefs = HasUvMeshRefs();
            if (uvRefs)
            {
                EditorGUILayout.LabelField("UV 网格：可用（来自场景网格 UV0；点击发撮→按 UV 边缘选中整个 UV 区域）", EditorStyles.wordWrappedMiniLabel);
            }
            else
            {
                EditorGUILayout.LabelField("UV 网格：当前贴图未关联场景网格 UV（自动→颜色快速选择；可先点左侧“扫描整个场景”）", EditorStyles.wordWrappedMiniLabel);
            }
            bool useUv = _quickUvMode == 1 || (_quickUvMode == 0 && uvRefs);
            if (useUv)
            {
                EditorGUILayout.LabelField("UV 区域：单击发撮→选中所在 UV 岛（按 UV 边缘，2×2 抗锯齿）；Shift 加选 / Alt 减选；空白不选（3px 吸附）；拖动不累计。", EditorStyles.wordWrappedMiniLabel);
            }
            else if (_quickUvMode == 1)
            {
                EditorGUILayout.LabelField("UV 区域：当前贴图无 UV 网格（先扫描场景/网格 UV，或切到“颜色”）。", EditorStyles.wordWrappedMiniLabel);
            }
            else
            {
                EditorGUILayout.LabelField("颜色：按住左键涂抹，连续选中相近颜色区域；Shift 加选 / Alt 减选；[ ] 调笔刷；Esc 取消当前笔画。", EditorStyles.wordWrappedMiniLabel);
            }
            if (!useUv)
            {
                float maxR = Mathf.Clamp(Mathf.Min(_maskW, _maskH) * 0.5f, 8f, 512f);
                _quickRadiusPx = EditorGUILayout.Slider("笔刷大小(px)", _quickRadiusPx, 4f, maxR);
                _quickTolerance = Mathf.RoundToInt(EditorGUILayout.Slider("颜色容差", _quickTolerance, 0, 128));
                _quickAutoEnhance = EditorGUILayout.Toggle(new GUIContent("边缘增强", "在选区外缘加 1px 过渡覆盖度，减少锯齿（类似 PS Auto-Enhance）"), _quickAutoEnhance);
            }
            else
            {
                EditorGUILayout.LabelField("UV 区域模式：单击即选；笔刷大小/颜色容差仅“颜色”模式使用。顶部“UV网格”只控制网格线显示。", EditorStyles.wordWrappedMiniLabel);
            }
            if (_quickExpandHasContext && _selection != null && _hasSelection && ReferenceEquals(_selection, _quickExpandApplied))
            {
                EditorGUILayout.LabelField("当前选区来自最近一次快速选择" + (_quickExpandPx > 0 ? "（已外扩 +" + _quickExpandPx + "px）" : "（未拓补）") + "；调整“边缘拓补”会实时更新选区/蚂蚁线/像素统计。", EditorStyles.wordWrappedMiniLabel);
            }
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
