using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Yuwanovo.MaskPainter
{
    // v0.8.0：右侧面板（上 1/3 PS 风格 HSV 调色板 + 前景/背景；下 2/3 图层/分组）+ 图层合成/导出。
    // v0.8.1：图层缩略图、多选与拖拽逻辑在 RealTimeMaskPainterWindow.LayerList.cs；右侧面板改为全手绘窗口坐标。
    public sealed partial class RealTimeMaskPainterWindow
    {
        private const float RightPanelWidth = 280f;

        private sealed class MaskLayerNode
        {
            public int id;
            public string name;
            public bool isGroup;
            public bool visible = true;
            public bool expanded = true;
            public Color32[] pixels;
            // v0.12.0：图层可变边界（画布坐标、左下原点；像素 w*h，行 0=图层底部），允许超出画布（PS 式保留画布外像素）。
            public int x;
            public int y;
            public int w;
            public int h;
            // v0.12.0：PSD 互通：不透明度（0..255）与混合键（PSD 4 字符键，见 MaskBlend）。
            public int opacity = 255;
            // v0.12.8：图层填充（0..255）：按比例缩放该层像素自身 alpha（与 opacity 相乘；当前无图层样式）
            public int fill = 255;
            public string blendMode = MaskBlend.Normal;
            // v0.12.13：向下剪贴（剪贴蒙版）：仅在该层下方最近的非剪贴像素图层不透明处显示。分组不支持剪贴。
            public bool clipping;
            // GPU 合成贴图缓存版本：像素/边界变化时递增。
            public int pixelVersion;
            public List<MaskLayerNode> children;
            public Texture2D thumbnail;
            public bool thumbnailDirty = true;
            // v0.12.3：默认底图层（所选贴图/图片作为图层内容，可直接画/擦/变换）；不作为独立底图合成。
            public bool isBaseLayer;
        }

        private readonly List<MaskLayerNode> _layerRoots = new List<MaskLayerNode>();
        private MaskLayerNode _activeLayer;
        private MaskLayerNode _selectedNode;
        private readonly HashSet<MaskLayerNode> _selectedNodes = new HashSet<MaskLayerNode>();
        private MaskLayerNode _selectionAnchor;
        private int _nextNodeId = 1;
        private int _nextLayerNumber = 1;
        private int _nextGroupNumber = 1;
        private float _layerScroll;

        // 同一窗口会话内切走再切回贴图时恢复图层文档（不跨窗口关闭/重编译持久化；最多缓存 6 份已编辑文档）。
        private sealed class CachedDocument
        {
            public List<MaskLayerNode> roots;
            public MaskLayerNode active;
            public MaskLayerNode selected;
            public List<MaskLayerNode> selectedNodes;
            public MaskLayerNode selectionAnchor;
            public int nextNodeId;
            public int nextLayerNumber;
            public int nextGroupNumber;
            public int nextGradientNumber;
            public bool dirty;
            public string lastSavedPath;
            public float layerScroll;
            public bool baseIsLayer;
        }

        private const int MaxCachedDocuments = 6;
        private readonly Dictionary<Texture2D, CachedDocument> _documentCache = new Dictionary<Texture2D, CachedDocument>();
        private readonly List<Texture2D> _documentCacheOrder = new List<Texture2D>();

        // 导出类型：0 = 不透明黑白蒙版（按亮度合成）；1 = 彩色图层 PNG（RGBA 透明）。
        private int _exportMode;

        // PS 风格前景/背景色；默认前景黑、背景白（与 Alt+Delete 填前景、Ctrl+Delete 填背景一致）。
        private Color32 _fgColor = new Color32(0, 0, 0, 255);
        private Color32 _bgColor = new Color32(255, 255, 255, 255);
        private int _activeSwatch; // 0=前景，1=背景（调色板编辑目标；画笔始终使用前景）
        private float _pickH;
        private float _pickS;
        private float _pickV;
        private Texture2D _hsvFieldTex;
        private Texture2D _hueStripTex;
        private float _hsvFieldTexHue = -1f;
        private bool _hsvFieldTexReady;
        private int _colorDrag; // 0 无，1 色域，2 色相条
        private Rect _colorFieldRect;
        private Rect _colorHueRect;
        private Rect _fgSwatchRect;
        private Rect _bgSwatchRect;
        private Rect _headerHexRect;
        private int _pendingColorPickerSwatch = -1;
        private GUIStyle _rightMiniStyle;

        // ------------------------------------------------------------
        // 颜色：默认值 / 调色板纹理 / 事件
        // ------------------------------------------------------------

        private void InitializeColorDefaults()
        {
            _fgColor = new Color32(0, 0, 0, 255);
            _bgColor = new Color32(255, 255, 255, 255);
            _activeSwatch = 0;
            _colorDrag = 0;
            SyncPickerFromActiveColor();
        }

        private Color32 ActiveSwatchColor()
        {
            return _activeSwatch == 0 ? _fgColor : _bgColor;
        }

        private Color32 BrushColor(bool background)
        {
            return background ? _bgColor : _fgColor;
        }

        private void SyncPickerFromActiveColor()
        {
            Color32 c = ActiveSwatchColor();
            Color.RGBToHSV(new Color(c.r / 255f, c.g / 255f, c.b / 255f), out _pickH, out _pickS, out _pickV);
            _pickH = Mathf.Repeat(_pickH, 1f);
            _hsvFieldTexHue = -1f;
        }

        private void SwapColors()
        {
            Color32 t = _fgColor;
            _fgColor = _bgColor;
            _bgColor = t;
            SyncPickerFromActiveColor();
            Repaint();
        }

        private void ResetColors()
        {
            _fgColor = new Color32(0, 0, 0, 255);
            _bgColor = new Color32(255, 255, 255, 255);
            _activeSwatch = 0;
            SyncPickerFromActiveColor();
            Repaint();
        }

        // v0.12.7：PS 式颜色调色器入口（点击前景/背景色块打开；支持 HSL / RGB / 色号与添加色号）。
        internal Color32 GetColorForPicker(int swatch)
        {
            return swatch == 1 ? _bgColor : _fgColor;
        }

        internal void SetColorFromPicker(int swatch, Color32 color)
        {
            if (swatch == 1) _bgColor = color; else _fgColor = color;
            if (_activeSwatch == swatch) SyncPickerFromActiveColor();
            _hsvFieldTexReady = false;
            Repaint();
        }

        private void OpenColorPickerForSwatch(int swatch)
        {
            _activeSwatch = swatch == 1 ? 1 : 0;
            SyncPickerFromActiveColor();
            // 在 OnGUI 的 MouseDown 中直接 ShowUtility 会破坏 Unity GUI 状态（窗口被关闭/重建）；
            // 延迟到 OnGUI 结束后再打开调色器。
            _pendingColorPickerSwatch = _activeSwatch;
            EditorApplication.delayCall -= FlushPendingColorPicker;
            EditorApplication.delayCall += FlushPendingColorPicker;
        }

        private void FlushPendingColorPicker()
        {
            int swatch = _pendingColorPickerSwatch;
            _pendingColorPickerSwatch = -1;
            if (swatch < 0 || this == null) return;
            MaskPainterColorPickerWindow.Open(this, swatch);
        }

        private static string ColorHex(Color32 c)
        {
            return "#" + c.r.ToString("X2") + c.g.ToString("X2") + c.b.ToString("X2");
        }

        private void DestroyColorTextures()
        {
            if (_hsvFieldTex != null) { DestroyImmediate(_hsvFieldTex); _hsvFieldTex = null; }
            if (_hueStripTex != null) { DestroyImmediate(_hueStripTex); _hueStripTex = null; }
            _hsvFieldTexReady = false;
            _hsvFieldTexHue = -1f;
        }

        private void EnsurePickerTextures()
        {
            if (_hueStripTex == null)
            {
                const int h = 128;
                _hueStripTex = new Texture2D(8, h, TextureFormat.RGBA32, false, false);
                _hueStripTex.hideFlags = HideFlags.HideAndDontSave;
                _hueStripTex.wrapMode = TextureWrapMode.Clamp;
                _hueStripTex.filterMode = FilterMode.Bilinear;
                var px = new Color32[8 * h];
                for (int y = 0; y < h; y++)
                {
                    // 纹理 row 0 在底部：底部 hue=0（红），顶部 hue→1（红）。
                    // 与指针/鼠标映射 hy = y + (1 - H) * height、H = 1 - (my-y)/height 保持一致。
                    float hue = (y + 0.5f) / h;
                    Color c = Color.HSVToRGB(Mathf.Repeat(hue, 1f), 1f, 1f);
                    Color32 col = new Color32((byte)Mathf.RoundToInt(Mathf.Clamp01(c.r) * 255f), (byte)Mathf.RoundToInt(Mathf.Clamp01(c.g) * 255f), (byte)Mathf.RoundToInt(Mathf.Clamp01(c.b) * 255f), 255);
                    for (int x = 0; x < 8; x++) px[y * 8 + x] = col;
                }
                _hueStripTex.SetPixels32(px);
                _hueStripTex.Apply(false);
            }
            if (_hsvFieldTex == null)
            {
                _hsvFieldTex = new Texture2D(128, 128, TextureFormat.RGBA32, false, false);
                _hsvFieldTex.hideFlags = HideFlags.HideAndDontSave;
                _hsvFieldTex.wrapMode = TextureWrapMode.Clamp;
                _hsvFieldTex.filterMode = FilterMode.Bilinear;
                _hsvFieldTexReady = false;
                _hsvFieldTexHue = -1f;
            }
        }

        private void EnsureHsvFieldTexture()
        {
            EnsurePickerTextures();
            if (_hsvFieldTex == null) return;
            if (_hsvFieldTexReady && Mathf.Abs(_hsvFieldTexHue - _pickH) < 0.0005f) return;
            const int n = 128;
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            {
                // 纹理 row 0 在底部：底部 V≈0（黑），顶部 V→1（亮）。
                // 与指针/鼠标映射 cy = y + (1 - V) * height、V = 1 - (my-y)/height 保持一致。
                float v = (y + 0.5f) / n;
                for (int x = 0; x < n; x++)
                {
                    float s = (x + 0.5f) / n;
                    Color c = Color.HSVToRGB(Mathf.Repeat(_pickH, 1f), s, v);
                    px[y * n + x] = new Color32((byte)Mathf.RoundToInt(Mathf.Clamp01(c.r) * 255f), (byte)Mathf.RoundToInt(Mathf.Clamp01(c.g) * 255f), (byte)Mathf.RoundToInt(Mathf.Clamp01(c.b) * 255f), 255);
                }
            }
            _hsvFieldTex.SetPixels32(px);
            _hsvFieldTex.Apply(false);
            _hsvFieldTexHue = _pickH;
            _hsvFieldTexReady = true;
        }

        private void ApplyPickerColor()
        {
            Color c = Color.HSVToRGB(Mathf.Repeat(_pickH, 1f), Mathf.Clamp01(_pickS), Mathf.Clamp01(_pickV));
            Color32 col = new Color32(
                (byte)Mathf.RoundToInt(Mathf.Clamp01(c.r) * 255f),
                (byte)Mathf.RoundToInt(Mathf.Clamp01(c.g) * 255f),
                (byte)Mathf.RoundToInt(Mathf.Clamp01(c.b) * 255f),
                255);
            if (_activeSwatch == 0) _fgColor = col;
            else _bgColor = col;
            Repaint();
        }

        private void SetColorFromField(Vector2 mouse)
        {
            if (_colorFieldRect.width <= 0f || _colorFieldRect.height <= 0f) return;
            _pickS = Mathf.Clamp01((mouse.x - _colorFieldRect.x) / _colorFieldRect.width);
            _pickV = 1f - Mathf.Clamp01((mouse.y - _colorFieldRect.y) / _colorFieldRect.height);
            ApplyPickerColor();
        }

        private void SetColorFromHue(Vector2 mouse)
        {
            if (_colorHueRect.height <= 0f) return;
            _pickH = 1f - Mathf.Clamp01((mouse.y - _colorHueRect.y) / _colorHueRect.height);
            _hsvFieldTexReady = false;
            ApplyPickerColor();
        }

        private void HandleColorMouse()
        {
            Event e = Event.current;
            if (e == null) return;
            if (e.type == EventType.MouseDown && e.button == 0)
            {
                if (_fgSwatchRect.Contains(e.mousePosition))
                {
                    OpenColorPickerForSwatch(0);
                    e.Use();
                    return;
                }
                if (_bgSwatchRect.Contains(e.mousePosition))
                {
                    OpenColorPickerForSwatch(1);
                    e.Use();
                    return;
                }
                if (_headerHexRect.Contains(e.mousePosition))
                {
                    OpenColorPickerForSwatch(_activeSwatch);
                    e.Use();
                    return;
                }
                if (_colorFieldRect.Contains(e.mousePosition))
                {
                    _colorDrag = 1;
                    SetColorFromField(e.mousePosition);
                    e.Use();
                    Repaint();
                    return;
                }
                if (_colorHueRect.Contains(e.mousePosition))
                {
                    _colorDrag = 2;
                    SetColorFromHue(e.mousePosition);
                    e.Use();
                    Repaint();
                    return;
                }
            }
            else if (e.type == EventType.MouseDrag && _colorDrag != 0)
            {
                if (_colorDrag == 1) SetColorFromField(e.mousePosition);
                else SetColorFromHue(e.mousePosition);
                e.Use();
                Repaint();
            }
            else if (e.type == EventType.MouseUp && _colorDrag != 0)
            {
                _colorDrag = 0;
                e.Use();
                Repaint();
            }
        }

        private static void DrawSwatch(Rect r, Color32 c, bool active)
        {
            EditorGUI.DrawRect(new Rect(r.x - 2f, r.y - 2f, r.width + 4f, r.height + 4f), active ? new Color(0.25f, 0.65f, 1f, 1f) : new Color(0.08f, 0.08f, 0.08f, 1f));
            EditorGUI.DrawRect(new Rect(r.x - 1f, r.y - 1f, r.width + 2f, r.height + 2f), new Color(0.85f, 0.85f, 0.85f, 1f));
            EditorGUI.DrawRect(r, new Color(c.r / 255f, c.g / 255f, c.b / 255f, 1f));
        }

        private static void DrawCrosshair(Vector2 p, float len)
        {
            Color dark = new Color(0f, 0f, 0f, 0.85f);
            EditorGUI.DrawRect(new Rect(p.x - len - 1f, p.y - 1f, len * 2f + 2f, 3f), dark);
            EditorGUI.DrawRect(new Rect(p.x - 1f, p.y - len - 1f, 3f, len * 2f + 2f), dark);
            EditorGUI.DrawRect(new Rect(p.x - len, p.y, len * 2f, 1f), Color.white);
            EditorGUI.DrawRect(new Rect(p.x, p.y - len, 1f, len * 2f), Color.white);
        }

        // ------------------------------------------------------------
        // 右侧面板：上 1/3 调色，下 2/3 图层
        // ------------------------------------------------------------

        private void DrawRightPanel(Rect rect)
        {
            float fullH = rect.height;
            float colorH = Mathf.Floor(fullH / 3f);
            Rect colorRect = new Rect(rect.x, rect.y, rect.width, colorH);
            Rect layersRect = new Rect(rect.x, colorRect.yMax + 6f, rect.width, fullH - colorH - 6f);

            if (Event.current.type == EventType.Repaint)
            {
                Color bg = new Color(0.19f, 0.19f, 0.19f, 1f);
                EditorGUI.DrawRect(new Rect(colorRect.x, colorRect.y, colorRect.width, colorRect.height - 3f), bg);
                EditorGUI.DrawRect(layersRect, bg);
            }

            DrawColorPanel(new Rect(colorRect.x + 8f, colorRect.y + 6f, colorRect.width - 16f, colorRect.height - 12f));
            DrawLayersPanel(new Rect(layersRect.x + 8f, layersRect.y + 6f, layersRect.width - 16f, layersRect.height - 10f));
        }

        private void DrawColorPanel(Rect rect)
        {
            if (rect.width < 80f || rect.height < 80f) return;
            if (_rightMiniStyle == null)
            {
                _rightMiniStyle = new GUIStyle(EditorStyles.miniLabel);
                _rightMiniStyle.alignment = TextAnchor.MiddleRight;
            }
            GUI.Label(new Rect(rect.x, rect.y, 80f, 18f), "颜色", EditorStyles.boldLabel);
            _headerHexRect = new Rect(rect.xMax - 130f, rect.y, 130f, 18f);
            GUI.Label(_headerHexRect, new GUIContent("#" + ColorHex(ActiveSwatchColor()).Substring(1), "当前调色目标色值；点击打开调色器（HSL / RGB / 色号）"), _rightMiniStyle);

            float y = rect.y + 20f;
            const float sw = 36f;
            _fgSwatchRect = new Rect(rect.x, y + 2f, sw, sw);
            _bgSwatchRect = new Rect(rect.x + 20f, y + 18f, sw, sw);
            DrawSwatch(_bgSwatchRect, _bgColor, _activeSwatch == 1);
            DrawSwatch(_fgSwatchRect, _fgColor, _activeSwatch == 0);

            float bx = rect.x + 66f;
            float bw = Mathf.Floor((rect.xMax - bx - 4f) * 0.5f);
            Color prevBg = GUI.backgroundColor;
            GUI.backgroundColor = _activeSwatch == 0 ? new Color(0.25f, 0.55f, 0.95f, 1f) : Color.white;
            if (GUI.Button(new Rect(bx, y, bw, 20f), new GUIContent("前景", "选择前景色为当前调色目标（HSV 区/交换等作用对象）；点击左侧色块打开调色器；画笔始终使用前景色")))
            {
                _activeSwatch = 0;
                SyncPickerFromActiveColor();
                Repaint();
            }
            GUI.backgroundColor = _activeSwatch == 1 ? new Color(0.25f, 0.55f, 0.95f, 1f) : Color.white;
            if (GUI.Button(new Rect(bx + bw + 4f, y, bw, 20f), new GUIContent("背景", "选择背景色为当前调色目标；点击左侧色块打开调色器；Shift+左键与 Ctrl+Delete 使用背景色")))
            {
                _activeSwatch = 1;
                SyncPickerFromActiveColor();
                Repaint();
            }
            GUI.backgroundColor = Color.white;
            if (GUI.Button(new Rect(bx, y + 23f, bw, 20f), new GUIContent("交换", "交换前景/背景 (X)"))) SwapColors();
            if (GUI.Button(new Rect(bx + bw + 4f, y + 23f, bw, 20f), new GUIContent("默认", "恢复 PS 默认：前景黑 / 背景白 (D)"))) ResetColors();
            GUI.backgroundColor = prevBg;
            GUI.Label(new Rect(bx, y + 44f, rect.xMax - bx, 15f), new GUIContent("前 " + ColorHex(_fgColor) + "  背 " + ColorHex(_bgColor), "点击前景/背景色块打开调色器（HSL / RGB / 色号 / 添加色号）"), EditorStyles.miniLabel);

            y += 62f;
            float hueW = 16f;
            float pickerH = Mathf.Max(40f, rect.yMax - y);
            _colorFieldRect = new Rect(rect.x, y, Mathf.Max(40f, rect.width - hueW - 8f), pickerH);
            _colorHueRect = new Rect(rect.xMax - hueW, y, hueW, pickerH);

            EnsureHsvFieldTexture();
            HandleColorMouse();
            GUI.DrawTexture(_colorFieldRect, _hsvFieldTex, ScaleMode.StretchToFill, false);
            GUI.DrawTexture(_colorHueRect, _hueStripTex, ScaleMode.StretchToFill, false);

            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(new Rect(_colorFieldRect.x - 1f, _colorFieldRect.y - 1f, _colorFieldRect.width + 2f, 1f), new Color(0.06f, 0.06f, 0.06f, 1f));
                EditorGUI.DrawRect(new Rect(_colorFieldRect.x - 1f, _colorFieldRect.yMax, _colorFieldRect.width + 2f, 1f), new Color(0.06f, 0.06f, 0.06f, 1f));
                EditorGUI.DrawRect(new Rect(_colorFieldRect.x - 1f, _colorFieldRect.y, 1f, _colorFieldRect.height), new Color(0.06f, 0.06f, 0.06f, 1f));
                EditorGUI.DrawRect(new Rect(_colorHueRect.xMax, _colorHueRect.y, 1f, _colorHueRect.height), new Color(0.06f, 0.06f, 0.06f, 1f));

                float cx = _colorFieldRect.x + Mathf.Clamp01(_pickS) * _colorFieldRect.width;
                float cy = _colorFieldRect.y + (1f - Mathf.Clamp01(_pickV)) * _colorFieldRect.height;
                DrawCrosshair(new Vector2(cx, cy), 5f);
                float hy = _colorHueRect.y + (1f - Mathf.Clamp01(_pickH)) * _colorHueRect.height;
                EditorGUI.DrawRect(new Rect(_colorHueRect.x + 1f, Mathf.Round(hy) - 1f, _colorHueRect.width - 2f, 2f), Color.white);
                EditorGUI.DrawRect(new Rect(_colorHueRect.x, Mathf.Round(hy) - 2f, _colorHueRect.width, 1f), new Color(0f, 0f, 0f, 0.8f));
                EditorGUI.DrawRect(new Rect(_colorHueRect.x, Mathf.Round(hy) + 2f, _colorHueRect.width, 1f), new Color(0f, 0f, 0f, 0.8f));
            }
        }

        // ------------------------------------------------------------
        // 图层/分组：数据操作
        // ------------------------------------------------------------

        private MaskLayerNode CreateLayerNode(string name, bool isGroup)
        {
            var node = new MaskLayerNode
            {
                id = _nextNodeId++,
                name = name,
                isGroup = isGroup,
                visible = true,
                expanded = true
            };
            if (isGroup) node.children = new List<MaskLayerNode>();
            else
            {
                node.x = 0;
                node.y = 0;
                node.w = Mathf.Max(0, _maskW);
                node.h = Mathf.Max(0, _maskH);
                node.pixels = new Color32[node.w * node.h];
            }
            return node;
        }

        private void InitializeLayersForNewMask()
        {
            _layerRoots.Clear();
            _nextNodeId = 1;
            _nextLayerNumber = 1;
            _nextGroupNumber = 1;
            _nextGradientNumber = 1;
            _renameUndoPushed = false;
            _renameUndoNode = null;
            _layerScroll = 0f;
            MaskLayerNode layer = CreateLayerNode("图层 1", false);
            _layerRoots.Add(layer);
            _activeLayer = layer;
            SelectOnly(layer);
            _nextLayerNumber = 2;
            ClearLayerDragState();
            _layerRows.Clear();
        }

        private void ClearLayerState()
        {
            _layerRoots.Clear();
            _activeLayer = null;
            SelectOnly(null);
            ClearLayerDragState();
            _layerRows.Clear();
            _nextNodeId = 1;
            _nextLayerNumber = 1;
            _nextGroupNumber = 1;
            _nextGradientNumber = 1;
            _renameUndoPushed = false;
            _renameUndoNode = null;
            _layerScroll = 0f;
        }

        private void ClearDocumentCache()
        {
            _documentCache.Clear();
            _documentCacheOrder.Clear();
        }

        private void RemoveCachedDocument(Texture2D key)
        {
            if (key == null) return;
            if (_documentCache.TryGetValue(key, out CachedDocument doc) && doc != null)
            {
                DestroyCachedDocumentThumbnails(doc);
            }
            _documentCache.Remove(key);
            _documentCacheOrder.Remove(key);
        }

        /// <summary>切走贴图前，把当前已编辑的图层文档放进会话缓存（不缓存空白默认文档）。</summary>
        private void CacheCurrentDocument()
        {
            if (_targetTexture == null || !HasValidMaskData()) return;
            bool worthCaching = _dirty || _undoStack.Count > 0 || _layerRoots.Count > 1 || CountLeafLayers() > 1;
            if (!worthCaching)
            {
                DestroyCurrentLayerThumbnails();
                RemoveCachedDocument(_targetTexture);
                return;
            }
            _documentCacheOrder.Remove(_targetTexture);
            _documentCache[_targetTexture] = new CachedDocument
            {
                roots = new List<MaskLayerNode>(_layerRoots),
                active = _activeLayer,
                selected = _selectedNode,
                selectedNodes = new List<MaskLayerNode>(_selectedNodes),
                selectionAnchor = _selectionAnchor,
                nextNodeId = _nextNodeId,
                nextLayerNumber = _nextLayerNumber,
                nextGroupNumber = _nextGroupNumber,
                nextGradientNumber = _nextGradientNumber,
                dirty = _dirty,
                lastSavedPath = _lastSavedPath,
                layerScroll = _layerScroll,
                baseIsLayer = _baseIsLayer
            };
            _documentCacheOrder.Add(_targetTexture);
            while (_documentCacheOrder.Count > MaxCachedDocuments)
            {
                Texture2D oldest = _documentCacheOrder[0];
                _documentCacheOrder.RemoveAt(0);
                if (_documentCache.TryGetValue(oldest, out CachedDocument evicted) && evicted != null) DestroyCachedDocumentThumbnails(evicted);
                _documentCache.Remove(oldest);
            }
        }

        /// <summary>切回贴图时恢复会话缓存的图层文档；失败则返回 false 走新建空白文档。</summary>
        private bool TryRestoreCachedDocument(Texture2D texture, int width, int height)
        {
            if (texture == null || width <= 0 || height <= 0) return false;
            if (!_documentCache.TryGetValue(texture, out CachedDocument doc) || doc == null || doc.roots == null || doc.roots.Count == 0) return false;
            bool valid = true;
            for (int i = 0; i < doc.roots.Count && valid; i++)
            {
                valid &= ValidateCachedLayers(doc.roots[i], width, height);
            }
            if (!valid || doc.active == null || doc.active.isGroup || !ContainsNode(doc.roots, doc.active))
            {
                RemoveCachedDocument(texture);
                return false;
            }
            _documentCache.Remove(texture);
            _documentCacheOrder.Remove(texture);
            _maskW = width;
            _maskH = height;
            _layerRoots.Clear();
            _layerRoots.AddRange(doc.roots);
            _activeLayer = doc.active;
            _selectedNodes.Clear();
            if (doc.selectedNodes != null)
            {
                for (int i = 0; i < doc.selectedNodes.Count; i++)
                {
                    if (doc.selectedNodes[i] != null && ContainsNode(_layerRoots, doc.selectedNodes[i])) _selectedNodes.Add(doc.selectedNodes[i]);
                }
            }
            if (_selectedNodes.Count == 0 && doc.selected != null && ContainsNode(_layerRoots, doc.selected)) _selectedNodes.Add(doc.selected);
            if (_selectedNodes.Count == 0) _selectedNodes.Add(_activeLayer);
            _selectedNode = (doc.selected != null && ContainsNode(_layerRoots, doc.selected)) ? doc.selected : null;
            if (_selectedNode == null || !_selectedNodes.Contains(_selectedNode)) _selectedNode = FirstSelectedNode();
            _selectionAnchor = (doc.selectionAnchor != null && ContainsNode(_layerRoots, doc.selectionAnchor)) ? doc.selectionAnchor : _selectedNode;
            _nextNodeId = doc.nextNodeId;
            _nextLayerNumber = doc.nextLayerNumber;
            _nextGroupNumber = doc.nextGroupNumber;
            _nextGradientNumber = doc.nextGradientNumber > 0 ? doc.nextGradientNumber : 1;
            _renameUndoPushed = false;
            _renameUndoNode = null;
            _dirty = doc.dirty;
            _lastSavedPath = doc.lastSavedPath ?? string.Empty;
            _layerScroll = doc.layerScroll;
            _baseIsLayer = doc.baseIsLayer;
            _baseSource = _targetTexture != null ? BaseSourceKind.TargetTexture : BaseSourceKind.None;
            ClearLayerDragState();
            _layerRows.Clear();
            ResetSelectionAndPen();
            InvalidateBasePixels();
            ClearUndoRedoHistory();
            _strokeActive = false;
            _hasLastUv = false;
            _panning = false;
            _zoom = 1f;
            _pan = Vector2.zero;
            _hoverInCanvas = false;
            UpdateMaskPreview();
            Repaint();
            return true;
        }

        private static bool ValidateCachedLayers(MaskLayerNode node, int width, int height)
        {
            if (node == null) return false;
            if (node.isGroup)
            {
                if (node.children == null) return false;
                for (int i = 0; i < node.children.Count; i++)
                {
                    if (!ValidateCachedLayers(node.children[i], width, height)) return false;
                }
                return true;
            }
            return HasLayerPixels(node);
        }

        private static bool FindParentAndIndex(List<MaskLayerNode> nodes, MaskLayerNode target, out List<MaskLayerNode> parent, out int index)
        {
            if (nodes != null)
            {
                for (int i = 0; i < nodes.Count; i++)
                {
                    MaskLayerNode n = nodes[i];
                    if (n == target)
                    {
                        parent = nodes;
                        index = i;
                        return true;
                    }
                    if (n != null && n.isGroup && n.children != null && FindParentAndIndex(n.children, target, out parent, out index))
                    {
                        return true;
                    }
                }
            }
            parent = null;
            index = -1;
            return false;
        }

        private bool FindParentAndIndex(MaskLayerNode target, out List<MaskLayerNode> parent, out int index)
        {
            return FindParentAndIndex(_layerRoots, target, out parent, out index);
        }

        private static bool IsNodeInSubtree(MaskLayerNode root, MaskLayerNode node)
        {
            if (root == null || node == null) return false;
            if (root == node) return true;
            if (!root.isGroup || root.children == null) return false;
            for (int i = 0; i < root.children.Count; i++)
            {
                if (IsNodeInSubtree(root.children[i], node)) return true;
            }
            return false;
        }

        private static bool ContainsNode(List<MaskLayerNode> nodes, MaskLayerNode node)
        {
            if (nodes == null || node == null) return false;
            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i] == node) return true;
                if (nodes[i] != null && nodes[i].isGroup && ContainsNode(nodes[i].children, node)) return true;
            }
            return false;
        }

        private static MaskLayerNode FirstLeaf(List<MaskLayerNode> nodes)
        {
            if (nodes == null) return null;
            for (int i = 0; i < nodes.Count; i++)
            {
                MaskLayerNode n = nodes[i];
                if (n == null) continue;
                if (!n.isGroup) return n;
                MaskLayerNode leaf = FirstLeaf(n.children);
                if (leaf != null) return leaf;
            }
            return null;
        }

        /// <summary>所有像素叶（含隐藏层/隐藏分组），bottom→top；需要按层级判断可见性时用 IsLayerEffectivelyVisible。</summary>
        private void CollectAllPixelLayersBottomToTop(List<MaskLayerNode> nodes, List<MaskLayerNode> result, bool includeTransforming)
        {
            if (nodes == null) return;
            for (int i = nodes.Count - 1; i >= 0; i--)
            {
                MaskLayerNode n = nodes[i];
                if (n == null) continue;
                if (n.isGroup) CollectAllPixelLayersBottomToTop(n.children, result, includeTransforming);
                else if (HasLayerPixels(n) && (includeTransforming || !IsTransformLayer(n))) result.Add(n);
            }
        }

        /// <summary>
        /// v0.12.13：可见合成顺序（bottom→top），带剪贴蒙版过滤：
        /// - 剪贴层若下方存在非剪贴基底但基底被隐藏，则剪贴层也隐藏（Photoshop 语义）；
        /// - 若下方根本没有非剪贴基底（如最底层被错误标为剪贴），按普通图层显示，避免内容消失。
        /// </summary>
        private List<MaskLayerNode> GetVisibleLayersBottomToTop(bool includeTransforming = false)
        {
            var list = new List<MaskLayerNode>();
            var all = new List<MaskLayerNode>();
            CollectAllPixelLayersBottomToTop(_layerRoots, all, includeTransforming);
            MaskLayerNode lastNonClip = null;
            for (int i = 0; i < all.Count; i++)
            {
                MaskLayerNode n = all[i];
                if (n.clipping)
                {
                    if (lastNonClip != null && !IsLayerEffectivelyVisible(lastNonClip)) continue;
                    if (IsLayerEffectivelyVisible(n)) list.Add(n);
                }
                else
                {
                    lastNonClip = n;
                    if (IsLayerEffectivelyVisible(n)) list.Add(n);
                }
            }
            return list;
        }

        /// <summary>剪贴基底：同一像素叶顺序中，向下最近的非剪贴层（含隐藏层；不把分组当作基底）。</summary>
        private bool TryFindClipBase(MaskLayerNode layer, out MaskLayerNode clipBase)
        {
            clipBase = null;
            if (layer == null || layer.isGroup) return false;
            var all = new List<MaskLayerNode>();
            CollectAllPixelLayersBottomToTop(_layerRoots, all, true);
            int idx = all.IndexOf(layer);
            for (int i = idx - 1; i >= 0; i--)
            {
                if (all[i] == null || all[i].clipping) continue;
                clipBase = all[i];
                return true;
            }
            return false;
        }

        private static bool IsNodeVisibleInTree(List<MaskLayerNode> nodes, MaskLayerNode target, bool ancestorVisible)
        {
            if (nodes == null) return false;
            for (int i = 0; i < nodes.Count; i++)
            {
                MaskLayerNode n = nodes[i];
                if (n == null) continue;
                bool vis = ancestorVisible && n.visible;
                if (n == target) return vis;
                if (n.isGroup && IsNodeVisibleInTree(n.children, target, vis)) return true;
            }
            return false;
        }

        private bool IsLayerEffectivelyVisible(MaskLayerNode layer)
        {
            return layer != null && IsNodeVisibleInTree(_layerRoots, layer, true);
        }

        private int CountLeafLayers()
        {
            int count = 0;
            CountLeafLayersRecursive(_layerRoots, ref count);
            return count;
        }

        private static void CountLeafLayersRecursive(List<MaskLayerNode> nodes, ref int count)
        {
            if (nodes == null) return;
            for (int i = 0; i < nodes.Count; i++)
            {
                MaskLayerNode n = nodes[i];
                if (n == null) continue;
                if (n.isGroup) CountLeafLayersRecursive(n.children, ref count);
                else count++;
            }
        }

        private void PruneUndoForDeletedNode(MaskLayerNode removed)
        {
            if (removed == null || _undoStack.Count == 0) return;
            for (int i = _undoStack.Count - 1; i >= 0; i--)
            {
                UndoState s = _undoStack[i];
                if (s != null && s.layer != null && IsNodeInSubtree(removed, s.layer))
                {
                    _undoStack.RemoveAt(i);
                    _undoMemoryBytes = Math.Max(0L, _undoMemoryBytes - s.estimatedBytes);
                }
                else if (s != null && s.tiles != null && s.layer != null && IsNodeInSubtree(removed, s.layer))
                {
                    _undoStack.RemoveAt(i);
                    _undoMemoryBytes = Math.Max(0L, _undoMemoryBytes - s.estimatedBytes);
                }
            }
            RecalculateUndoMemory();
        }

        private void AddLayer()
        {
            if (!HasValidMaskData()) return;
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
            PushLayerStructureUndo("新建图层");
            MaskLayerNode layer = CreateLayerNode("图层 " + _nextLayerNumber, false);
            _nextLayerNumber++;
            parent.Insert(Mathf.Clamp(index, 0, parent.Count), layer);
            _activeLayer = layer;
            SelectOnly(layer);
            MarkEdited();
        }

        private void AddGroup()
        {
            if (!HasValidMaskData()) return;
            List<MaskLayerNode> selected = GetTopLevelSelectionInDisplayOrder();
            if (selected.Count == 0) return;
            if (selected.Count == 1 && selected[0].isGroup)
            {
                // 只选中一个分组：在组内新建空子分组。
                MaskLayerNode parentGroup = selected[0];
                PushLayerStructureUndo("新建子分组");
                parentGroup.expanded = true;
                MaskLayerNode child = CreateLayerNode("分组 " + _nextGroupNumber, true);
                _nextGroupNumber++;
                parentGroup.children.Insert(0, child);
                SelectOnly(child);
                MarkEdited();
                return;
            }

            // 把当前选中的全部顶层项（一个或多个图层/分组）编入新分组，位置取最上面选中项的位置。
            MaskLayerNode first = selected[0];
            if (!FindParentAndIndex(first, out List<MaskLayerNode> parent, out int index)) return;
            PushLayerStructureUndo("编组");
            for (int i = 0; i < selected.Count; i++)
            {
                if (FindParentAndIndex(selected[i], out List<MaskLayerNode> p, out int idx)) p.RemoveAt(idx);
            }
            MaskLayerNode group = CreateLayerNode("分组 " + _nextGroupNumber, true);
            _nextGroupNumber++;
            for (int i = 0; i < selected.Count; i++) group.children.Add(selected[i]);
            parent.Insert(Mathf.Clamp(index, 0, parent.Count), group);
            SelectOnly(group);
            MarkEdited();
        }

        private void UngroupSelected()
        {
            if (!HasValidMaskData()) return;
            List<MaskLayerNode> selected = GetTopLevelSelectionInDisplayOrder();
            if (selected.Count == 0) return;
            var groups = new List<MaskLayerNode>();
            for (int i = 0; i < selected.Count; i++)
            {
                if (selected[i].isGroup) groups.Add(selected[i]);
            }
            if (groups.Count == 0) return;
            PushLayerStructureUndo("解组");
            var newSelection = new List<MaskLayerNode>();
            for (int i = 0; i < selected.Count; i++)
            {
                if (!selected[i].isGroup) newSelection.Add(selected[i]);
            }
            for (int g = 0; g < groups.Count; g++)
            {
                MaskLayerNode group = groups[g];
                if (!FindParentAndIndex(group, out List<MaskLayerNode> parent, out int index)) continue;
                int insert = index;
                for (int i = 0; i < group.children.Count; i++)
                {
                    MaskLayerNode child = group.children[i];
                    parent.Insert(insert++, child);
                    newSelection.Add(child);
                }
                parent.RemoveAt(index + group.children.Count);
            }
            _selectedNodes.Clear();
            for (int i = 0; i < newSelection.Count; i++) _selectedNodes.Add(newSelection[i]);
            if (_selectedNodes.Count == 0)
            {
                if (_activeLayer != null && ContainsNode(_layerRoots, _activeLayer)) _selectedNodes.Add(_activeLayer);
            }
            MaskLayerNode lead = newSelection.Count > 0 ? newSelection[0] : (_activeLayer != null ? _activeLayer : FirstLeaf(_layerRoots));
            _selectedNode = lead;
            _selectionAnchor = lead;
            if (_activeLayer == null || !ContainsNode(_layerRoots, _activeLayer)) _activeLayer = FirstLeaf(_layerRoots);
            MarkEdited();
        }

        private void DeleteSelected()
        {
            if (!HasValidMaskData()) return;
            List<MaskLayerNode> selected = GetTopLevelSelectionInDisplayOrder();
            if (selected.Count == 0) return;
            PushLayerStructureUndo("删除图层/分组");
            for (int i = 0; i < selected.Count; i++)
            {
                MaskLayerNode node = selected[i];
                DestroyNodeThumbnailsRecursive(node);
                if (FindParentAndIndex(node, out List<MaskLayerNode> parent, out int index)) parent.RemoveAt(index);
                PruneUndoForDeletedNode(node);
            }
            if (_activeLayer != null && !ContainsNode(_layerRoots, _activeLayer)) _activeLayer = null;
            if (FirstLeaf(_layerRoots) == null)
            {
                MaskLayerNode layer = CreateLayerNode("图层 " + _nextLayerNumber, false);
                _nextLayerNumber++;
                _layerRoots.Insert(0, layer);
                _activeLayer = layer;
            }
            if (_activeLayer == null) _activeLayer = FirstLeaf(_layerRoots);
            SelectOnly(_activeLayer);
            NormalizeClipFlags();
            MarkEdited();
        }

        private MaskLayerNode CloneNodeForDuplicate(MaskLayerNode src)
        {
            MaskLayerNode copy = CreateLayerNode(src.name + " 拷贝", src.isGroup);
            copy.visible = src.visible;
            copy.expanded = src.expanded;
            copy.opacity = src.opacity;
            copy.fill = src.fill;
            copy.blendMode = src.blendMode;
            copy.clipping = !src.isGroup && src.clipping;
            copy.thumbnailDirty = true;
            if (src.isGroup)
            {
                copy.children.Clear();
                if (src.children != null)
                {
                    for (int i = 0; i < src.children.Count; i++)
                    {
                        MaskLayerNode c = src.children[i];
                        if (c != null) copy.children.Add(CloneNodeForDuplicate(c));
                    }
                }
            }
            else
            {
                copy.x = src.x;
                copy.y = src.y;
                copy.w = src.w;
                copy.h = src.h;
                copy.pixels = src.pixels != null ? (Color32[])src.pixels.Clone() : null;
            }
            return copy;
        }

        /// <summary>复制当前所选图层/分组（深拷贝像素与子树），放在原项上方；可 Alt+Z 撤销。</summary>
        private void DuplicateSelected()
        {
            if (!HasValidMaskData()) return;
            List<MaskLayerNode> selected = GetTopLevelSelectionInDisplayOrder();
            if (selected.Count == 0) return;
            PushLayerStructureUndo(selected.Count > 1 ? "复制 " + selected.Count + " 项" : "复制图层/分组");
            var copies = new List<MaskLayerNode>();
            for (int i = 0; i < selected.Count; i++)
            {
                MaskLayerNode src = selected[i];
                if (!FindParentAndIndex(src, out List<MaskLayerNode> parent, out int index)) continue;
                MaskLayerNode copy = CloneNodeForDuplicate(src);
                parent.Insert(Mathf.Clamp(index, 0, parent.Count), copy);
                copies.Add(copy);
            }
            if (copies.Count == 0) return;
            _selectedNodes.Clear();
            MaskLayerNode firstLayerCopy = null;
            for (int i = 0; i < copies.Count; i++)
            {
                _selectedNodes.Add(copies[i]);
                if (firstLayerCopy == null && !copies[i].isGroup) firstLayerCopy = copies[i];
            }
            _selectedNode = copies[0];
            _selectionAnchor = copies[0];
            if (firstLayerCopy != null) _activeLayer = firstLayerCopy;
            else if (_activeLayer == null || !ContainsNode(_layerRoots, _activeLayer)) _activeLayer = FirstLeaf(_layerRoots);
            MarkEdited();
            SetStatus("已复制 " + copies.Count + " 项到原项上方（Ctrl+J；像素为独立副本，可 Alt+Z 撤销）。", MessageType.Info);
            Repaint();
        }

        // ------------------------------------------------------------
        // 图层/分组：UI
        // ------------------------------------------------------------

        private static string ShortenName(string name, int max)
        {
            if (string.IsNullOrEmpty(name)) return "（未命名）";
            if (name.Length <= max) return name;
            return name.Substring(0, Mathf.Max(1, max - 1)) + "…";
        }

        // ------------------------------------------------------------
        // 合成 / 预览 / 导出
        // ------------------------------------------------------------

        private void UpdateMaskPreviewFromLayers()
        {
            if (_maskW <= 0 || _maskH <= 0) return;
            bool transforming = _transformActive && _transformLayers.Count > 0;
            List<MaskLayerNode> visible = GetVisibleLayersBottomToTop(transforming);
            // 预览覆盖「画布 ∪ 可见图层 bounds」：画布外（pasteboard）也能看到图层内容，PS 式保留画布外像素。
            int minX = 0, minY = 0, maxX = _maskW, maxY = _maskH;
            for (int i = 0; i < visible.Count; i++)
            {
                MaskLayerNode n = visible[i];
                if (!HasLayerPixels(n)) continue;
                if (transforming && _transformLayers.Contains(n))
                {
                    int tx0, ty0, tx1, ty1;
                    if (TryGetTransformedLayerBounds(n, out tx0, out ty0, out tx1, out ty1))
                    {
                        minX = Math.Min(minX, tx0);
                        minY = Math.Min(minY, ty0);
                        maxX = Math.Max(maxX, tx1);
                        maxY = Math.Max(maxY, ty1);
                    }
                    continue;
                }
                minX = Math.Min(minX, n.x);
                minY = Math.Min(minY, n.y);
                maxX = Math.Max(maxX, n.x + n.w);
                maxY = Math.Max(maxY, n.y + n.h);
            }
            const int bboxLimit = 32768;
            minX = Math.Max(-bboxLimit, minX);
            minY = Math.Max(-bboxLimit, minY);
            maxX = Math.Min(_maskW + bboxLimit, maxX);
            maxY = Math.Min(_maskH + bboxLimit, maxY);
            int bw = Math.Max(1, maxX - minX);
            int bh = Math.Max(1, maxY - minY);
            _previewMinX = minX;
            _previewMinY = minY;
            _previewW = bw;
            _previewH = bh;
            // v0.12.12：预览分辨率自适应当前缩放（1 预览像素 ≈ 1 物理屏幕像素）：
            // 长边至少 PreviewSize(768)，最高 1:1 源像素；受 PreviewMaxDim(4096) 与最小 768 下限约束。
            // 旧实现固定 768：1865×2052 PSD（可见 bounds 2450×2052）预览仅 768×643（0.313×），放大后明显模糊。
            int tw, th;
            float targetScale = ComputePreviewTargetScale(bw, bh);
            tw = Mathf.Clamp(Mathf.RoundToInt(bw * targetScale), 1, PreviewMaxDim);
            th = Mathf.Clamp(Mathf.RoundToInt(bh * targetScale), 1, PreviewMaxDim);
            _previewScale = Mathf.Min(tw / (float)Mathf.Max(1, bw), th / (float)Mathf.Max(1, bh));
            if (_maskPreview == null || _previewTexW != tw || _previewTexH != th)
            {
                if (_maskPreview != null) DestroyImmediate(_maskPreview);
                _maskPreview = new Texture2D(tw, th, TextureFormat.RGBA32, false, false);
                _maskPreview.hideFlags = HideFlags.HideAndDontSave;
                _maskPreview.wrapMode = TextureWrapMode.Clamp;
                _maskPreview.filterMode = FilterMode.Bilinear;
                _previewTexW = tw;
                _previewTexH = th;
            }
            if (_previewPixels == null || _previewPixels.Length != tw * th)
            {
                _previewPixels = new Color32[tw * th];
            }
            EnsureBasePixels();
            float opacity = Mathf.Clamp01(_overlayOpacity);
            int mode = _displayMode;
            bool gpuDone = false;
            if (GpuPreferFor(visible.Count, tw, th))
            {
                Color32[] gpu;
                bool includeBase = mode == 0 || mode == 1;
                float gpuScale = (mode == 1 && !_baseIsLayer) ? opacity : 1f;
                if (TryComposeVisibleGpu(minX, minY, bw, bh, tw, th, includeBase, gpuScale, out gpu, transforming))
                {
                    for (int py = 0; py < th; py++)
                    {
                        int row = py * tw;
                        for (int px = 0; px < tw; px++)
                        {
                            Color32 c = gpu[row + px];
                            if (mode == 2)
                            {
                                c = GrayFromStraightPremul(c);
                            }
                            // v0.12.9：mode 3（仅彩色图层）保留 alpha，透明处交给画布棋盘格显示（不再烘焙暗色棋盘）。
                            _previewPixels[row + px] = c;
                        }
                    }
                    gpuDone = true;
                }
            }
            if (!gpuDone)
            {
                for (int py = 0; py < th; py++)
                {
                    int row = py * tw;
                    for (int px = 0; px < tw; px++)
                    {
                        _previewPixels[row + px] = ComputePreviewPixelCpu(px, py, minX, minY, bw, bh, tw, th, visible, mode, opacity);
                    }
                }
            }
            _maskPreview.SetPixels32(_previewPixels);
            _maskPreview.Apply(false);
            _previewNeedsFullRefresh = false;
            _previewViewDirty = false;
        }

        /// <summary>单个预览像素的 CPU 合成（与 GPU 预览同公式）；全量/增量预览共用，保证映射与结果一致。</summary>
        private Color32 ComputePreviewPixelCpu(int px, int py, int minX, int minY, int bw, int bh, int tw, int th,
            List<MaskLayerNode> visible, int mode, float opacity)
        {
            // 与 GPU CanvasPixelCenter 完全一致的整数映射：min + (2*p+1)*bw/(2*tw)（向下取整）。
            int cy = minY + Mathf.Clamp(((2 * py + 1) * bh) / (2 * th), 0, bh - 1);
            int cx = minX + Mathf.Clamp(((2 * px + 1) * bw) / (2 * tw), 0, bw - 1);
            bool inCanvas = cx >= 0 && cy >= 0 && cx < _maskW && cy < _maskH;
            Color32 baseC;
            if (!TryGetBasePixel(cx, cy, out baseC)) baseC = new Color32(0, 0, 0, 0);
            float pr, pg, pb, pa;
            if (mode == 2)
            {
                CompositeLayersAt(visible, cx, cy, out pr, out pg, out pb, out pa);
                float gray = Mathf.Clamp01(0.299f * pr + 0.587f * pg + 0.114f * pb);
                byte g = (byte)Mathf.RoundToInt(gray * 255f);
                return new Color32(g, g, g, 255);
            }
            if (mode == 3)
            {
                CompositeLayersAt(visible, cx, cy, out pr, out pg, out pb, out pa);
                byte mr, mg, mb, ma;
                MaskBlend.ToStraightBytes(pr, pg, pb, pa, out mr, out mg, out mb, out ma);
                return new Color32(mr, mg, mb, ma);
            }
            float scale = (mode == 1 && !_baseIsLayer) ? opacity : 1f;
            if (inCanvas) CompositeOverBaseAt(visible, cx, cy, baseC, out pr, out pg, out pb, out pa, scale);
            else CompositeLayersAt(visible, cx, cy, out pr, out pg, out pb, out pa, scale);
            byte rr, gg, bb, aa;
            MaskBlend.ToStraightBytes(pr, pg, pb, pa, out rr, out gg, out bb, out aa);
            return new Color32(rr, gg, bb, aa);
        }

        /// <summary>增量重算预览像素范围 [px0,px1)×[py0,py1)：用于画笔拖动期间只刷新脏区（避免整张预览/层贴图上传）。</summary>
        private void RecomputePreviewPixelsRange(int px0, int py0, int px1, int py1)
        {
            if (_previewPixels == null || _previewTexW <= 0 || _previewTexH <= 0 || _previewW <= 0 || _previewH <= 0) return;
            if (_previewPixels.Length != _previewTexW * _previewTexH) return;
            px0 = Mathf.Clamp(px0, 0, _previewTexW); px1 = Mathf.Clamp(px1, 0, _previewTexW);
            py0 = Mathf.Clamp(py0, 0, _previewTexH); py1 = Mathf.Clamp(py1, 0, _previewTexH);
            if (px0 >= px1 || py0 >= py1) return;
            EnsureBasePixels();
            List<MaskLayerNode> visible = GetVisibleLayersBottomToTop(false);
            float opacity = Mathf.Clamp01(_overlayOpacity);
            int mode = _displayMode;
            int minX = _previewMinX, minY = _previewMinY, bw = _previewW, bh = _previewH, tw = _previewTexW, th = _previewTexH;
            for (int py = py0; py < py1; py++)
            {
                int row = py * tw;
                for (int px = px0; px < px1; px++)
                {
                    _previewPixels[row + px] = ComputePreviewPixelCpu(px, py, minX, minY, bw, bh, tw, th, visible, mode, opacity);
                }
            }
        }

        private Color32[] BuildExportPixels(bool colorMode)
        {
            if (!HasValidMaskData()) return null;
            List<MaskLayerNode> visible = GetVisibleLayersBottomToTop();
            Color32[] gpu;
            if (TryComposeVisibleGpu(0, 0, _maskW, _maskH, _maskW, _maskH, false, 1f, out gpu))
            {
                if (colorMode) return gpu;
                var gray = new Color32[_maskW * _maskH];
                for (int i = 0; i < gray.Length; i++) gray[i] = GrayFromStraightPremul(gpu[i]);
                return gray;
            }
            var result = new Color32[_maskW * _maskH];
            for (int y = 0; y < _maskH; y++)
            {
                int row = y * _maskW;
                for (int x = 0; x < _maskW; x++)
                {
                    float pr, pg, pb, pa;
                    CompositeLayersAt(visible, x, y, out pr, out pg, out pb, out pa);
                    if (colorMode)
                    {
                        byte r, g, b, a;
                        MaskBlend.ToStraightBytes(pr, pg, pb, pa, out r, out g, out b, out a);
                        result[row + x] = new Color32(r, g, b, a);
                    }
                    else
                    {
                        float gray = Mathf.Clamp01(0.299f * pr + 0.587f * pg + 0.114f * pb);
                        byte g = (byte)Mathf.RoundToInt(gray * 255f);
                        result[row + x] = new Color32(g, g, g, 255);
                    }
                }
            }
            return result;
        }
    }
}
