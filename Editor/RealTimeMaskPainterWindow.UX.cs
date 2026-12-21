using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Yuwanovo.MaskPainter
{
    // v0.10.0：结构撤销、吸管、矩形/椭圆选框、全选/反选、保存栏常驻与界面整理。
    public sealed partial class RealTimeMaskPainterWindow
    {
        // ------------------------------------------------------------
        // 图层结构撤销（增删/移动/编组/解组/显隐/拖拽/重命名）
        // 快照保存原节点对象与其连接关系；撤销时把同一批节点重新挂回，像素引用不复制。
        // ------------------------------------------------------------

        private sealed class LayerNodeState
        {
            public string name;
            public bool isGroup;
            public bool visible;
            public bool expanded;
            // v0.12.8：图层属性（不透明度/填充/混合）也进入结构快照，供滑块撤销与结构撤销恢复
            public int opacity;
            public int fill;
            public string blendMode;
            // v0.12.13：向下剪贴 + 位置（移动工具需要结构快照能回退 x/y）
            public bool clipping;
            public int x, y;
            public List<MaskLayerNode> children;
        }

        private sealed class LayerStructureSnapshot
        {
            public readonly List<MaskLayerNode> roots = new List<MaskLayerNode>();
            public readonly Dictionary<MaskLayerNode, LayerNodeState> states = new Dictionary<MaskLayerNode, LayerNodeState>();
            public MaskLayerNode active;
            public MaskLayerNode selected;
            public MaskLayerNode anchor;
            public readonly List<MaskLayerNode> selectedNodes = new List<MaskLayerNode>();
            public int nextLayerNumber;
            public int nextGroupNumber;
            public int nextGradientNumber;
            public float layerScroll;
        }

        private MaskLayerNode _renameUndoNode;
        private bool _renameUndoPushed;
        private bool _showShortcutHelp;

        private void CaptureLayerNodes(List<MaskLayerNode> nodes, LayerStructureSnapshot snap)
        {
            if (nodes == null) return;
            for (int i = 0; i < nodes.Count; i++)
            {
                MaskLayerNode n = nodes[i];
                if (n == null) continue;
                var st = new LayerNodeState
                {
                    name = n.name,
                    isGroup = n.isGroup,
                    visible = n.visible,
                    expanded = n.expanded,
                    opacity = n.opacity,
                    fill = n.fill,
                    blendMode = n.blendMode,
                    clipping = n.clipping,
                    x = n.x,
                    y = n.y,
                    children = n.isGroup && n.children != null ? new List<MaskLayerNode>(n.children) : null
                };
                snap.states[n] = st;
                if (n.isGroup && n.children != null) CaptureLayerNodes(n.children, snap);
            }
        }

        private LayerStructureSnapshot CaptureLayerStructure()
        {
            var snap = new LayerStructureSnapshot
            {
                active = _activeLayer,
                selected = _selectedNode,
                anchor = _selectionAnchor,
                nextLayerNumber = _nextLayerNumber,
                nextGroupNumber = _nextGroupNumber,
                nextGradientNumber = _nextGradientNumber,
                layerScroll = _layerScroll
            };
            snap.roots.AddRange(_layerRoots);
            foreach (MaskLayerNode n in _selectedNodes)
            {
                if (n != null) snap.selectedNodes.Add(n);
            }
            CaptureLayerNodes(_layerRoots, snap);
            return snap;
        }

        private void PushLayerStructureUndo(string actionLabel)
        {
            if (!HasValidMaskData()) return;
            LayerStructureSnapshot snap = CaptureLayerStructure();
            PushUndoState(new UndoState
            {
                layerStructure = snap,
                label = actionLabel
            });
        }

        private bool RestoreLayerStructure(LayerStructureSnapshot snap)
        {
            if (snap == null || snap.roots == null) return false;
            foreach (KeyValuePair<MaskLayerNode, LayerNodeState> kv in snap.states)
            {
                MaskLayerNode n = kv.Key;
                LayerNodeState st = kv.Value;
                if (n == null) continue;
                n.name = st.name;
                n.isGroup = st.isGroup;
                n.visible = st.visible;
                n.expanded = st.expanded;
                n.opacity = st.opacity;
                n.fill = st.fill;
                n.blendMode = st.blendMode;
                n.clipping = !n.isGroup && st.clipping;
                n.x = st.x;
                n.y = st.y;
                n.children = st.children != null ? new List<MaskLayerNode>(st.children) : null;
                n.thumbnailDirty = true;
                if (n.thumbnail != null)
                {
                    DestroyImmediate(n.thumbnail);
                    n.thumbnail = null;
                }
            }
            _layerRoots.Clear();
            for (int i = 0; i < snap.roots.Count; i++)
            {
                if (snap.roots[i] != null) _layerRoots.Add(snap.roots[i]);
            }
            if (_layerRoots.Count == 0) return false;

            _selectedNodes.Clear();
            for (int i = 0; i < snap.selectedNodes.Count; i++)
            {
                MaskLayerNode n = snap.selectedNodes[i];
                if (n != null && snap.states.ContainsKey(n) && ContainsNode(_layerRoots, n)) _selectedNodes.Add(n);
            }
            if (_selectedNodes.Count == 0)
            {
                MaskLayerNode leaf = FirstLeaf(_layerRoots);
                if (leaf != null) _selectedNodes.Add(leaf);
            }
            _selectedNode = (snap.selected != null && snap.states.ContainsKey(snap.selected) && _selectedNodes.Contains(snap.selected)) ? snap.selected : null;
            if (_selectedNode == null)
            {
                foreach (MaskLayerNode n in _selectedNodes) { _selectedNode = n; break; }
            }
            _selectionAnchor = (snap.anchor != null && snap.states.ContainsKey(snap.anchor)) ? snap.anchor : _selectedNode;
            _activeLayer = (snap.active != null && !snap.active.isGroup && snap.states.ContainsKey(snap.active)) ? snap.active : FirstLeaf(_layerRoots);
            if (_activeLayer == null)
            {
                if (_selectedNode != null && !_selectedNode.isGroup) _activeLayer = _selectedNode;
                else _activeLayer = FirstLeaf(_layerRoots);
            }
            _nextLayerNumber = snap.nextLayerNumber;
            _nextGroupNumber = snap.nextGroupNumber;
            _nextGradientNumber = snap.nextGradientNumber > 0 ? snap.nextGradientNumber : 1;
            _layerScroll = snap.layerScroll;
            ClearLayerDragState();
            _layerRows.Clear();
            _renameUndoPushed = false;
            _renameUndoNode = null;
            MarkEdited();
            return true;
        }

        // ------------------------------------------------------------
        // 吸管（v0.11.1：默认取“画布所见合成色”，可切换 当前图层/原图；1×1 / 3×3 / 5×5 平均）
        // 左键前景、Shift 左键背景；画笔/橡皮擦下 Alt+左键临时取前景。
        // ------------------------------------------------------------

        private int _eyedropperSource; // 0=合成结果（画布所见） 1=当前图层 2=原图
        private int _eyedropperSampleIndex; // 0=1×1 1=3×3 2=5×5
        private static readonly string[] EyedropperSourceNames = { "合成结果（画布所见）", "当前图层", "原图" };
        private static readonly string[] EyedropperSampleNames = { "1×1（单像素）", "3×3 平均", "5×5 平均" };
        private static readonly int[] EyedropperSampleSizes = { 1, 3, 5 };
        private const float EyedropperCanvasBackground = 0.10f; // 与 DrawCanvas 的画布底色一致

        /// <summary>按当前画布显示模式计算单个像素“画布所见”的颜色（不含选区/UV/选框等覆盖层）。</summary>
        private Color32 SampleCanvasVisiblePixel(List<MaskLayerNode> visible, int cx, int cy, out bool usedLayer)
        {
            usedLayer = false;
            Color32 baseC;
            if (!TryGetBasePixel(cx, cy, out baseC)) baseC = new Color32(0, 0, 0, 0);
            float pr, pg, pb, pa;
            if (_displayMode == 2)
            {
                CompositeLayersAt(visible, cx, cy, out pr, out pg, out pb, out pa);
                float gray = Mathf.Clamp01(0.299f * pr + 0.587f * pg + 0.114f * pb);
                byte g = (byte)Mathf.RoundToInt(gray * 255f);
                return new Color32(g, g, g, 255);
            }
            if (_displayMode == 3)
            {
                CompositeLayersAt(visible, cx, cy, out pr, out pg, out pb, out pa);
                if (pa > 1e-5f)
                {
                    usedLayer = true;
                    byte r, g, b, a;
                    MaskBlend.ToStraightBytes(pr, pg, pb, pa, out r, out g, out b, out a);
                    return new Color32(r, g, b, a);
                }
                if (_baseIsLayer)
                {
                    Color32 rc;
                    if (TryGetReferencePixel(cx, cy, out rc)) return new Color32(rc.r, rc.g, rc.b, 255);
                }
                return new Color32(baseC.r, baseC.g, baseC.b, 255);
            }
            // 模式 0/1：底图 + 可见图层（模式 1 用“半透明叠加”比例），再叠到画布底色（不透明）。
            float bg = EyedropperCanvasBackground;
            float scale = (_displayMode == 1 && !_baseIsLayer) ? Mathf.Clamp01(_overlayOpacity) : 1f;
            CompositeOverBaseAt(visible, cx, cy, baseC, out pr, out pg, out pb, out pa, scale);
            float keep = 1f - pa;
            return new Color32(
                (byte)Mathf.RoundToInt(Mathf.Clamp01(pr + bg * keep) * 255f),
                (byte)Mathf.RoundToInt(Mathf.Clamp01(pg + bg * keep) * 255f),
                (byte)Mathf.RoundToInt(Mathf.Clamp01(pb + bg * keep) * 255f),
                255);
        }

        private bool TrySampleEyedropper(int cx, int cy, out Color32 color, out string note)
        {
            color = new Color32(0, 0, 0, 255);
            note = "";
            EnsureBasePixels();
            if (_maskW <= 0 || _maskH <= 0)
            {
                note = "无法读取贴图像素";
                return false;
            }
            int size = EyedropperSampleSizes[Mathf.Clamp(_eyedropperSampleIndex, 0, EyedropperSampleSizes.Length - 1)];
            int half = size / 2;
            int source = Mathf.Clamp(_eyedropperSource, 0, 2);
            List<MaskLayerNode> visible = source == 0 ? GetVisibleLayersBottomToTop() : null;
            MaskLayerNode active = _activeLayer != null && !_activeLayer.isGroup && HasLayerPixels(_activeLayer) ? _activeLayer : null;
            if (source == 1 && active == null)
            {
                note = "当前没有可用的活动图层";
                return false;
            }
            long sumR = 0, sumG = 0, sumB = 0;
            double pmR = 0, pmG = 0, pmB = 0, sumA = 0;
            int count = 0;
            bool anyUncoveredMode3 = false;
            for (int dy = -half; dy <= half; dy++)
            {
                int y = Mathf.Clamp(cy + dy, 0, _maskH - 1);
                for (int dx = -half; dx <= half; dx++)
                {
                    int x = Mathf.Clamp(cx + dx, 0, _maskW - 1);
                    if (source == 2)
                    {
                        Color32 b;
                        if (!TryGetReferencePixel(x, y, out b)) b = new Color32(0, 0, 0, 0);
                        sumR += b.r; sumG += b.g; sumB += b.b;
                        count++;
                    }
                    else if (source == 1)
                    {
                        Color32 p;
                        if (TryGetLayerPixel(active, x, y, out p) && p.a > 0)
                        {
                            double a = p.a / 255.0;
                            pmR += p.r * a; pmG += p.g * a; pmB += p.b * a;
                            sumA += a;
                            count++;
                        }
                    }
                    else
                    {
                        bool used;
                        Color32 c = SampleCanvasVisiblePixel(visible, x, y, out used);
                        if (_displayMode == 3)
                        {
                            if (used)
                            {
                                sumR += c.r; sumG += c.g; sumB += c.b;
                                count++;
                            }
                            else
                            {
                                anyUncoveredMode3 = true;
                            }
                        }
                        else
                        {
                            sumR += c.r; sumG += c.g; sumB += c.b;
                            count++;
                        }
                    }
                }
            }
            if (source == 1)
            {
                if (count == 0 || sumA <= 1e-9)
                {
                    note = "当前图层该处透明（无覆盖），颜色未改变";
                    return false;
                }
                color = new Color32(
                    (byte)Mathf.RoundToInt(Mathf.Clamp01((float)(pmR / sumA) / 255f) * 255f),
                    (byte)Mathf.RoundToInt(Mathf.Clamp01((float)(pmG / sumA) / 255f) * 255f),
                    (byte)Mathf.RoundToInt(Mathf.Clamp01((float)(pmB / sumA) / 255f) * 255f),
                    255);
                return true;
            }
            if (count == 0 && anyUncoveredMode3)
            {
                // 仅彩色图层模式下该处没有图层覆盖：退回原图颜色，避免吸到“透明/棋盘格”。
                for (int dy = -half; dy <= half; dy++)
                {
                    int y = Mathf.Clamp(cy + dy, 0, _maskH - 1);
                    for (int dx = -half; dx <= half; dx++)
                    {
                            int x = Mathf.Clamp(cx + dx, 0, _maskW - 1);
                            Color32 b;
                            if (!TryGetReferencePixel(x, y, out b)) b = new Color32(0, 0, 0, 0);
                        sumR += b.r; sumG += b.g; sumB += b.b;
                        count++;
                    }
                }
                note = "该处无图层覆盖，改取原图颜色";
            }
            else if (count == 0)
            {
                note = "没有可取样像素";
                return false;
            }
            else if (_displayMode == 3 && anyUncoveredMode3)
            {
                note = "部分邻域无图层覆盖，仅平均有覆盖的图层颜色";
            }
            color = new Color32(
                (byte)Mathf.RoundToInt((float)sumR / count),
                (byte)Mathf.RoundToInt((float)sumG / count),
                (byte)Mathf.RoundToInt((float)sumB / count),
                255);
            return true;
        }

        private void SampleColorAt(Vector2 uv, bool toBackground)
        {
            if (!HasValidMaskData())
            {
                SetStatus("吸管：当前没有可用的贴图/图层文档。", MessageType.Warning);
                return;
            }
            EnsureBasePixels();
            if (_basePixels == null || _basePixels.Length != _maskW * _maskH)
            {
                SetStatus("无法读取贴图像素，吸管不可用（先确认贴图仍可读）。", MessageType.Warning);
                return;
            }
            int x = Mathf.Clamp((int)(Mathf.Clamp01(uv.x) * _maskW), 0, _maskW - 1);
            int y = Mathf.Clamp((int)(Mathf.Clamp01(uv.y) * _maskH), 0, _maskH - 1);
            Color32 c;
            string note;
            if (!TrySampleEyedropper(x, y, out c, out note))
            {
                SetStatus("吸管：" + note + "。", MessageType.Warning);
                Repaint();
                return;
            }
            if (toBackground)
            {
                _bgColor = c;
                _activeSwatch = 1;
            }
            else
            {
                _fgColor = c;
                _activeSwatch = 0;
            }
            SyncPickerFromActiveColor();
            int src = Mathf.Clamp(_eyedropperSource, 0, 2);
            int si = Mathf.Clamp(_eyedropperSampleIndex, 0, EyedropperSampleNames.Length - 1);
            SetStatus("吸管：" + EyedropperSourceNames[src] + " · " + EyedropperSampleNames[si] + " 取色 " + ColorHex(c) + " → " +
                      (toBackground ? "背景色" : "前景色") + (note.Length > 0 ? "（" + note + "）" : "") + "。", MessageType.Info);
            Repaint();
        }

        private void HandleEyedropperMouseDown(Vector2 uv, Event e)
        {
            SampleColorAt(uv, e.shift);
        }

        /// <summary>吸管光标：十字准星 + 中心 1px 点（不遮挡目标像素），3×3/5×5 时显示取样范围框，并悬停预览色块与 hex。</summary>
        private void DrawEyedropperCursor(Rect canvasRect, Rect drawRect)
        {
            if (_maskW <= 0 || _maskH <= 0) return;
            EnsureBasePixels();
            Vector2 local = new Vector2(_hoverMouse.x - canvasRect.x, _hoverMouse.y - canvasRect.y);
            float mx = Mathf.Round(local.x);
            float my = Mathf.Round(local.y);
            if (mx < 0f || my < 0f || mx > canvasRect.width || my > canvasRect.height) return;
            float maskScale = drawRect.width / Mathf.Max(1, _maskW);
            int si = Mathf.Clamp(_eyedropperSampleIndex, 0, EyedropperSampleSizes.Length - 1);
            int ssize = EyedropperSampleSizes[si];
            Color dark = new Color(0f, 0f, 0f, 0.86f);
            Color white = new Color(1f, 1f, 1f, 0.98f);
            // 取样范围框：3×3 / 5×5 时显示实际取样区域；1×1 不画框，保持十字中心干净。
            if (ssize > 1)
            {
                float half = Mathf.Max(4.5f, ssize * maskScale * 0.5f);
                float x0 = mx - half;
                float y0 = my - half;
                float sz = half * 2f;
                EditorGUI.DrawRect(new Rect(x0 - 1f, y0 - 1f, sz + 2f, 1f), dark);
                EditorGUI.DrawRect(new Rect(x0 - 1f, y0 + sz, sz + 2f, 1f), dark);
                EditorGUI.DrawRect(new Rect(x0 - 1f, y0 - 1f, 1f, sz + 2f), dark);
                EditorGUI.DrawRect(new Rect(x0 + sz, y0 - 1f, 1f, sz + 2f), dark);
                EditorGUI.DrawRect(new Rect(x0, y0, sz, 1f), white);
                EditorGUI.DrawRect(new Rect(x0, y0 + sz - 1f, sz, 1f), white);
                EditorGUI.DrawRect(new Rect(x0, y0, 1f, sz), white);
                EditorGUI.DrawRect(new Rect(x0 + sz - 1f, y0, 1f, sz), white);
            }
            // 十字准星：四臂（中心留 4px 空隙），黑描边 + 白线；中心 1px 白点 + 黑边精确指示取样像素。
            const float gap = 4f;
            const float arm = 10f;
            EditorGUI.DrawRect(new Rect(mx - gap - arm, my - 1f, arm, 3f), dark);
            EditorGUI.DrawRect(new Rect(mx + gap, my - 1f, arm, 3f), dark);
            EditorGUI.DrawRect(new Rect(mx - 1f, my - gap - arm, 3f, arm), dark);
            EditorGUI.DrawRect(new Rect(mx - 1f, my + gap, 3f, arm), dark);
            EditorGUI.DrawRect(new Rect(mx - gap - arm + 1f, my, arm - 1f, 1f), white);
            EditorGUI.DrawRect(new Rect(mx + gap, my, arm - 1f, 1f), white);
            EditorGUI.DrawRect(new Rect(mx, my - gap - arm + 1f, 1f, arm - 1f), white);
            EditorGUI.DrawRect(new Rect(mx, my + gap, 1f, arm - 1f), white);
            EditorGUI.DrawRect(new Rect(mx - 1f, my - 1f, 3f, 3f), dark);
            EditorGUI.DrawRect(new Rect(mx, my, 1f, 1f), white);

            if (!TryGetUv(drawRect, _hoverMouse, out Vector2 uv)) return;
            int sx = Mathf.Clamp((int)(Mathf.Clamp01(uv.x) * _maskW), 0, _maskW - 1);
            int sy = Mathf.Clamp((int)(Mathf.Clamp01(uv.y) * _maskH), 0, _maskH - 1);
            Color32 c;
            string note;
            bool ok = TrySampleEyedropper(sx, sy, out c, out note);
            const float th = 24f;
            if (ok)
            {
                string label = ColorHex(c) + " · " + (ssize == 1 ? "1×1" : (ssize == 3 ? "3×3" : "5×5"));
                const float tw = 112f;
                float tx = mx + 16f;
                if (tx + tw > canvasRect.width - 4f) tx = mx - 16f - tw;
                float ty = my - 36f;
                if (ty < 4f) ty = my + 18f;
                if (ty + th > canvasRect.height - 4f) ty = canvasRect.height - th - 4f;
                tx = Mathf.Clamp(tx, 4f, Mathf.Max(4f, canvasRect.width - tw - 4f));
                ty = Mathf.Clamp(ty, 4f, Mathf.Max(4f, canvasRect.height - th - 4f));
                EditorGUI.DrawRect(new Rect(tx, ty, tw, th), new Color(0.055f, 0.055f, 0.055f, 0.94f));
                EditorGUI.DrawRect(new Rect(tx, ty, tw, 1f), new Color(1f, 1f, 1f, 0.22f));
                EditorGUI.DrawRect(new Rect(tx, ty + th - 1f, tw, 1f), new Color(0f, 0f, 0f, 0.6f));
                EditorGUI.DrawRect(new Rect(tx + 5f, ty + 3f, 18f, 18f), new Color(0f, 0f, 0f, 0.9f));
                EditorGUI.DrawRect(new Rect(tx + 6f, ty + 4f, 16f, 16f), new Color32(c.r, c.g, c.b, 255));
                GUI.Label(new Rect(tx + 27f, ty + 3f, tw - 31f, 18f), label, EditorStyles.whiteMiniLabel);
            }
            else if (!string.IsNullOrEmpty(note))
            {
                string shortNote = note.Contains("透明") ? "当前图层透明" : (note.Contains("活动图层") ? "无活动图层" : "该处不可取样");
                const float tw = 96f;
                float tx = mx + 16f;
                if (tx + tw > canvasRect.width - 4f) tx = mx - 16f - tw;
                float ty = my - 30f;
                if (ty < 4f) ty = my + 18f;
                if (ty + th > canvasRect.height - 4f) ty = canvasRect.height - th - 4f;
                tx = Mathf.Clamp(tx, 4f, Mathf.Max(4f, canvasRect.width - tw - 4f));
                ty = Mathf.Clamp(ty, 4f, Mathf.Max(4f, canvasRect.height - th - 4f));
                EditorGUI.DrawRect(new Rect(tx, ty, tw, th), new Color(0.055f, 0.055f, 0.055f, 0.94f));
                EditorGUI.DrawRect(new Rect(tx, ty, tw, 1f), new Color(1f, 1f, 1f, 0.22f));
                GUI.Label(new Rect(tx + 8f, ty + 4f, tw - 12f, 18f), shortNote, EditorStyles.whiteMiniLabel);
            }
        }

        private void DrawEyedropperToolOptions()
        {
            EditorGUILayout.LabelField("吸管", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("左键取前景、Shift+左键取背景（画笔/橡皮下 Alt+左键临时吸前景）；点击才取色，悬停预览色块/hex。", EditorStyles.wordWrappedMiniLabel);
            _eyedropperSource = EditorGUILayout.Popup("取样范围", Mathf.Clamp(_eyedropperSource, 0, EyedropperSourceNames.Length - 1), EyedropperSourceNames);
            _eyedropperSampleIndex = EditorGUILayout.Popup("取样大小", Mathf.Clamp(_eyedropperSampleIndex, 0, EyedropperSampleNames.Length - 1), EyedropperSampleNames);
            EditorGUILayout.LabelField("光标：十字准星 + 中心 1px 点；3×3/5×5 显示取样框。", EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.LabelField("合成结果=当前画布所见（含显示模式/底色/叠加；黑白取灰度）；当前图层=活动层覆盖度平均；原图=原始贴图 RGB。", EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.LabelField("取色后前景/背景、右侧颜色区与调色器同步；3×3/5×5 用于平均噪点/AA 边缘。", EditorStyles.miniLabel);
            EditorGUILayout.LabelField("当前：前景 " + ColorHex(_fgColor) + " · 背景 " + ColorHex(_bgColor), EditorStyles.miniLabel);
        }

        // ------------------------------------------------------------
        // 全选 / 反选 / 取消（选区操作行 + 快捷键）
        // ------------------------------------------------------------

        private void SelectAllPixels()
        {
            if (!HasValidMaskData()) return;
            byte[] all = MaskSelection.SelectAll(_maskW, _maskH);
            if (all == null) return;
            _selection = all;
            _hasSelection = true;
            _selectionCount = _maskW * _maskH;
            RebuildSelectionOverlay(true);
            SetStatus("已全选：" + _selectionCount + " 像素（Ctrl+D 取消，Ctrl+Shift+I 反选）。", MessageType.Info);
            Repaint();
        }

        private void InvertPixelSelection()
        {
            if (!HasValidMaskData()) return;
            if (!_hasSelection || _selection == null || _selection.Length != _maskW * _maskH)
            {
                SetStatus("当前没有选区可反选；可先 Ctrl+A 全选或用选区工具建立选区。", MessageType.Info);
                Repaint();
                return;
            }
            byte[] inv = MaskSelection.InvertSelection(_selection);
            if (inv == null || inv.Length != _maskW * _maskH)
            {
                SetStatus("反选失败：选区数据异常。", MessageType.Warning);
                return;
            }
            int count = MaskSelection.CountSelected(inv);
            if (count <= 0)
            {
                DeselectSelection();
                SetStatus("已反选：没有剩余像素，选区已取消。", MessageType.Info);
                Repaint();
                return;
            }
            _selection = inv;
            _hasSelection = true;
            _selectionCount = count;
            RebuildSelectionOverlay(true);
            SetStatus("已反选：" + count + " 像素。", MessageType.Info);
            Repaint();
        }

        private void DrawSelectionActionsRow()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("全选", "Ctrl+A：全选画布（之后绘画/填充/渐变作用于整层）"), GUILayout.Height(22f))) SelectAllPixels();
                using (new EditorGUI.DisabledScope(!_hasSelection))
                {
                    if (GUILayout.Button(new GUIContent("反选", "Ctrl+Shift+I：反选当前选区（覆盖度按 255-cov）"), GUILayout.Height(22f))) InvertPixelSelection();
                    if (GUILayout.Button(new GUIContent("取消", "Ctrl+D：取消当前选区"), GUILayout.Height(22f))) DeselectSelection();
                }
            }
        }

        // ------------------------------------------------------------
        // 矩形 / 椭圆选框工具（M）
        // ------------------------------------------------------------

        private bool _marqueeEllipse;
        private bool _marqueeAntiAlias = true;
        private int _marqueeMode = SelectionModeNew;
        private bool _marqueeActive;
        private int _marqueeModeEffective;
        private Vector2 _marqueeStartUv;
        private Vector2 _marqueeEndUv;
        // v0.12.13：Shift 拖拽 = 等边正方形（像素等宽高）；记录原始鼠标与 Shift 状态。
        private Vector2 _marqueeRawUv;
        private bool _marqueeShiftHeld;

        private void HandleMarqueeMouseDown(Vector2 uv, Event e)
        {
            if (!HasValidMaskData()) return;
            _marqueeActive = true;
            _marqueeStartUv = uv;
            _marqueeRawUv = uv;
            _marqueeShiftHeld = e.shift;
            _marqueeEndUv = e.shift ? ConstrainMarqueeSquare(uv) : uv;
            // v0.12.13：选区模式改用工具选项（新建/加选/减选）+ Alt 减选；Shift 专用于等边约束。
            _marqueeModeEffective = ResolveSelectionMode(false, e.alt, _marqueeMode);
            Repaint();
        }

        private void HandleMarqueeMouseDrag(Vector2 uv, bool shift)
        {
            if (!_marqueeActive) return;
            _marqueeRawUv = uv;
            _marqueeShiftHeld = shift;
            _marqueeEndUv = shift ? ConstrainMarqueeSquare(uv) : uv;
            Repaint();
        }

        private void HandleMarqueeMouseUp(Vector2 uv, bool shift)
        {
            if (!_marqueeActive) return;
            _marqueeActive = false;
            _marqueeRawUv = uv;
            bool square = shift || _marqueeShiftHeld;
            _marqueeEndUv = square ? ConstrainMarqueeSquare(uv) : uv;
            float dx = Mathf.Abs(_marqueeEndUv.x - _marqueeStartUv.x) * _maskW;
            float dy = Mathf.Abs(_marqueeEndUv.y - _marqueeStartUv.y) * _maskH;
            if (dx < 1.5f || dy < 1.5f)
            {
                SetStatus("选框太小，已取消；按住左键拖出一段区域再松开。", MessageType.Info);
                Repaint();
                return;
            }
            byte[] baseSelection = (_hasSelection && _selection != null && _selection.Length == _maskW * _maskH) ? (byte[])_selection.Clone() : null;
            int count;
            byte[] result = MaskSelection.RasterizeMarquee(_marqueeStartUv, _marqueeEndUv, _maskW, _maskH, _marqueeEllipse, _marqueeAntiAlias, out count);
            if (result == null || count <= 0)
            {
                SetStatus("选框没有选中任何像素。", MessageType.Info);
                Repaint();
                return;
            }
            string label = (_marqueeEllipse ? "椭圆选框" : "矩形选框") + (_marqueeAntiAlias ? "" : "（无抗锯齿）");
            ApplySelectionResult(baseSelection, result, count, _marqueeModeEffective, label);
            Repaint();
        }

        /// <summary>以起点为锚，把当前 UV 约束为像素等宽高的正方形（不固定像素尺寸；受画布边界裁剪）。</summary>
        private Vector2 ConstrainMarqueeSquare(Vector2 rawUv)
        {
            float W = Mathf.Max(1, _maskW), H = Mathf.Max(1, _maskH);
            float sx = _marqueeStartUv.x * W, sy = _marqueeStartUv.y * H;
            float dx = rawUv.x * W - sx, dy = rawUv.y * H - sy;
            float side = Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy));
            if (side <= 1e-4f) return _marqueeStartUv;
            float signX = dx >= 0f ? 1f : -1f;
            float signY = dy >= 0f ? 1f : -1f;
            float availX = Mathf.Max(0f, signX > 0f ? W - sx : sx);
            float availY = Mathf.Max(0f, signY > 0f ? H - sy : sy);
            side = Mathf.Min(side, Mathf.Min(availX, availY));
            return new Vector2((sx + signX * side) / W, (sy + signY * side) / H);
        }

        private bool CancelMarqueeEdit()
        {
            if (!_marqueeActive) return false;
            _marqueeActive = false;
            SetStatus("已取消选框。", MessageType.Info);
            Repaint();
            return true;
        }

        private void DrawMarqueeGuide(Rect clipRect, Rect drawRect)
        {
            if (!_marqueeActive) return;
            Vector2 clipOrigin = new Vector2(clipRect.x, clipRect.y);
            Vector2 a = UvToCanvas(drawRect, _marqueeStartUv) - clipOrigin;
            Vector2 b = UvToCanvas(drawRect, _marqueeEndUv) - clipOrigin;
            float x0 = Mathf.Min(a.x, b.x);
            float x1 = Mathf.Max(a.x, b.x);
            float y0 = Mathf.Min(a.y, b.y);
            float y1 = Mathf.Max(a.y, b.y);
            if (x1 - x0 < 1f || y1 - y0 < 1f) return;
            // 等边约束时绘制同样的矩形引导（_marqueeEndUv 已按像素等宽高计算）。

            Color fill = new Color(0.35f, 0.72f, 1f, 0.12f);
            Color dark = new Color(0f, 0f, 0f, 0.85f);
            Color light = new Color(1f, 1f, 1f, 0.95f);
            if (!_marqueeEllipse)
            {
                EditorGUI.DrawRect(new Rect(x0, y0, x1 - x0, y1 - y0), fill);
                Vector2 p0 = new Vector2(x0, y0), p1 = new Vector2(x1, y0), p2 = new Vector2(x1, y1), p3 = new Vector2(x0, y1);
                DrawGuiLine(p0, p1, dark, 4f); DrawGuiLine(p1, p2, dark, 4f); DrawGuiLine(p2, p3, dark, 4f); DrawGuiLine(p3, p0, dark, 4f);
                DrawGuiLine(p0, p1, light, 2f); DrawGuiLine(p1, p2, light, 2f); DrawGuiLine(p2, p3, light, 2f); DrawGuiLine(p3, p0, light, 2f);
                DrawGuiMarqueeHandle(p0); DrawGuiMarqueeHandle(p1); DrawGuiMarqueeHandle(p2); DrawGuiMarqueeHandle(p3);
            }
            else
            {
                float cx = (x0 + x1) * 0.5f;
                float cy = (y0 + y1) * 0.5f;
                float rx = (x1 - x0) * 0.5f;
                float ry = (y1 - y0) * 0.5f;
                const int segments = 72;
                Vector2 prev = new Vector2(cx + rx, cy);
                for (int i = 1; i <= segments; i++)
                {
                    float ang = i / (float)segments * Mathf.PI * 2f;
                    Vector2 cur = new Vector2(cx + Mathf.Cos(ang) * rx, cy + Mathf.Sin(ang) * ry);
                    DrawGuiLine(prev, cur, dark, 4f);
                    prev = cur;
                }
                prev = new Vector2(cx + rx, cy);
                for (int i = 1; i <= segments; i++)
                {
                    float ang = i / (float)segments * Mathf.PI * 2f;
                    Vector2 cur = new Vector2(cx + Mathf.Cos(ang) * rx, cy + Mathf.Sin(ang) * ry);
                    DrawGuiLine(prev, cur, light, 2f);
                    prev = cur;
                }
                DrawGuiMarqueeHandle(new Vector2(cx + rx, cy));
                DrawGuiMarqueeHandle(new Vector2(cx - rx, cy));
                DrawGuiMarqueeHandle(new Vector2(cx, cy + ry));
                DrawGuiMarqueeHandle(new Vector2(cx, cy - ry));
            }
        }

        private static void DrawGuiMarqueeHandle(Vector2 p)
        {
            EditorGUI.DrawRect(new Rect(p.x - 5f, p.y - 5f, 10f, 10f), new Color(0f, 0f, 0f, 0.9f));
            EditorGUI.DrawRect(new Rect(p.x - 3f, p.y - 3f, 6f, 6f), new Color(1f, 1f, 1f, 1f));
        }

        private void DrawMarqueeToolOptions()
        {
            EditorGUILayout.LabelField("矩形 / 椭圆选框", EditorStyles.boldLabel);
            _marqueeMode = GUILayout.Toolbar(_marqueeMode, new[] { "新建", "加选", "减选" });
            int shape = EditorGUILayout.Popup("形状", _marqueeEllipse ? 1 : 0, new[] { "矩形", "椭圆" });
            _marqueeEllipse = shape == 1;
            _marqueeAntiAlias = EditorGUILayout.Toggle(new GUIContent("抗锯齿", "椭圆/矩形边缘按覆盖度柔化（0–255）"), _marqueeAntiAlias);
            EditorGUILayout.LabelField("按住左键拖出选框，松开建立选区；按住 Shift 拖拽=等边正方形（不固定像素尺寸）；Alt 减选；加选/减选用上方模式；Esc 取消。", EditorStyles.wordWrappedMiniLabel);
        }

        // ------------------------------------------------------------
        // 左栏小节 / 保存栏 / 快捷键折叠
        // ------------------------------------------------------------

        private void DrawSectionHeader(string title)
        {
            EditorGUILayout.Space(6f);
            Rect r = GUILayoutUtility.GetRect(1f, 1f, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(new Rect(r.x, r.y + 1f, r.width, 1f), new Color(1f, 1f, 1f, 0.075f));
            EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
        }

        private void DrawSaveFooter(Rect rect)
        {
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(rect, new Color(0.155f, 0.16f, 0.17f, 1f));
                EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, 1f), new Color(1f, 1f, 1f, 0.12f));
                EditorGUI.DrawRect(new Rect(rect.x, rect.y, 2f, rect.height), new Color(0.25f, 0.58f, 0.98f, 0.85f));
            }
            float oldLabelWidth = EditorGUIUtility.labelWidth;
            Color oldContent = GUI.contentColor;
            EditorGUIUtility.labelWidth = 60f;
            GUILayout.BeginArea(new Rect(rect.x + 9f, rect.y + 4f, rect.width - 16f, rect.height - 6f));
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("保存 / 导出", EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                // v0.12.8：给“打开…/新建”足够宽度，避免中文/省略号被裁切
            if (GUILayout.Button(new GUIContent("打开…", "打开 .mpmask 工程，或直接选择 .psd/.psb 进行分层烘焙导入（Ctrl+O）"), EditorStyles.miniButton, GUILayout.Width(58f), GUILayout.Height(20f))) OpenProjectDialog();
                GUILayout.Space(3f);
                if (GUILayout.Button(new GUIContent("新建", "新建空白文档（1024×1024，透明底图）"), EditorStyles.miniButton, GUILayout.Width(48f), GUILayout.Height(20f))) NewBlankDocument(1024, 1024);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!HasValidMaskData()))
                {
                    if (GUILayout.Button(new GUIContent("保存", "Ctrl+S：覆盖当前文件；未保存过则按默认格式保存/另存为"), GUILayout.Height(28f), GUILayout.ExpandWidth(true)))
                    {
                        SaveCurrent();
                    }
                    if (GUILayout.Button(new GUIContent("另存为", "Ctrl+Alt+S / Ctrl+Shift+S：选择工程/PSD/PNG/JPEG 与路径"), GUILayout.Height(28f), GUILayout.Width(62f)))
                    {
                        OpenSaveAsDialog();
                    }
                    if (GUILayout.Button(new GUIContent("导出…", "导出副本：工程/PSD/PNG/JPEG；不改当前文件与保存路径"), GUILayout.Height(28f), GUILayout.Width(56f)))
                    {
                        OpenExportDialog(false);
                    }
                }
            }
            // 保存状态（不弹窗，原地反馈）
            if (_dirty)
            {
                GUI.contentColor = new Color(1f, 0.80f, 0.36f);
                EditorGUILayout.LabelField("● 未保存更改" + (_lastSavedAtTime >= 0 ? "（上次保存 " + _lastSavedAtText + "）" : ""), EditorStyles.miniLabel);
                GUI.contentColor = oldContent;
            }
            else if (_lastSavedAtTime >= 0)
            {
                GUI.contentColor = new Color(0.50f, 0.90f, 0.58f);
                EditorGUILayout.LabelField("✓ 已保存 " + _lastSavedAtText, EditorStyles.miniLabel);
                GUI.contentColor = oldContent;
            }
            else
            {
                EditorGUILayout.LabelField("尚未保存到文件（Ctrl+S 保存 / 另存为）", EditorStyles.miniLabel);
            }
            if (!string.IsNullOrEmpty(_autoSaveText))
            {
                GUI.contentColor = new Color(0.55f, 0.78f, 1f);
                EditorGUILayout.LabelField("↺ " + _autoSaveText + "（恢复点）", EditorStyles.miniLabel);
                GUI.contentColor = oldContent;
            }
            if (!string.IsNullOrEmpty(_saveFeedback) && _saveFeedbackType == MessageType.Error)
            {
                GUI.contentColor = new Color(1f, 0.46f, 0.42f);
                EditorGUILayout.LabelField(_saveFeedback, EditorStyles.wordWrappedMiniLabel);
                GUI.contentColor = oldContent;
            }
            string fileLabel = _currentFileFormat == 1 ? "当前：工程 " + System.IO.Path.GetFileName(_currentFilePath)
                : _currentFileFormat == 2 ? "当前：PSD " + System.IO.Path.GetFileName(_currentFilePath)
                : "当前：未保存文档（" + DocumentDisplayName() + "）";
            EditorGUILayout.LabelField(new GUIContent(fileLabel, string.IsNullOrEmpty(_currentFilePath) ? "Ctrl+S 首次保存；默认格式可在设置中修改" : _currentFilePath), EditorStyles.miniLabel);
            if (MaskPainterSettings.LockSceneSave || MaskSceneSaveLock.IsActive)
            {
                if (MaskSceneSaveLock.IsActive)
                {
                    GUI.contentColor = new Color(0.62f, 0.86f, 1f);
                    EditorGUILayout.LabelField(new GUIContent("场景保存已锁定：Ctrl+S / Ctrl+Shift+S 不保存场景", MaskSceneSaveLock.StatusMessage), EditorStyles.miniLabel);
                    GUI.contentColor = oldContent;
                }
                else
                {
                    GUI.contentColor = new Color(1f, 0.72f, 0.38f);
                    EditorGUILayout.LabelField(new GUIContent("场景保存锁定不可用（点此查看设置）", MaskSceneSaveLock.StatusMessage), EditorStyles.miniLabel);
                    GUI.contentColor = oldContent;
                }
            }
            if (_recoveries.Count > 0)
            {
                RecoveryInfo rec = _recoveries[0];
                if (rec != null)
                {
                    GUI.contentColor = new Color(1f, 0.85f, 0.48f);
                    GUILayout.Label(new GUIContent("↺ 发现自动保存：" + ShortenName(rec.displayName, 12) + "（" + rec.savedAtText + "）" + (_recoveries.Count > 1 ? " 等 " + _recoveries.Count + " 个" : ""), rec.sourcePath), EditorStyles.miniLabel);
                    GUI.contentColor = oldContent;
                    EditorGUILayout.LabelField("恢复点未覆盖原文件；恢复后请另存/保存", EditorStyles.miniLabel);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.FlexibleSpace();
                        if (GUILayout.Button(new GUIContent("恢复", "打开恢复点（当前文档未保存更改会先询问）"), EditorStyles.miniButton, GUILayout.Width(64f), GUILayout.Height(20f))) RecoverFrom(rec);
                        if (GUILayout.Button(new GUIContent("忽略", "删除该恢复点"), EditorStyles.miniButton, GUILayout.Width(64f), GUILayout.Height(20f))) IgnoreRecovery(rec);
                    }
                }
            }
            GUILayout.EndArea();
            EditorGUIUtility.labelWidth = oldLabelWidth;
            GUI.contentColor = oldContent;
        }
    }
}
