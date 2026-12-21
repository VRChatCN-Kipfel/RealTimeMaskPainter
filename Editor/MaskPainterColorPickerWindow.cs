using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Yuwanovo.MaskPainter
{
    /// <summary>v0.12.7：颜色工具（HSL/RGB 互转、#RGB/#RRGGBB 解析、色板持久化）。</summary>
    public static class MaskPainterColorUtil
    {
        public static string Hex(Color32 c)
        {
            return "#" + c.r.ToString("X2") + c.g.ToString("X2") + c.b.ToString("X2");
        }

        /// <summary>解析 #RGB / #RRGGBB / RGB / RRGGBB（忽略首尾空白；alpha 固定 255）。</summary>
        public static bool TryParseHex(string text, out Color32 c)
        {
            c = new Color32(0, 0, 0, 255);
            if (string.IsNullOrEmpty(text)) return false;
            string s = text.Trim();
            if (s.StartsWith("#", StringComparison.Ordinal)) s = s.Substring(1);
            if (s.Length == 3)
            {
                s = new string(new[] { s[0], s[0], s[1], s[1], s[2], s[2] });
            }
            if (s.Length != 6) return false;
            int r, g, b;
            if (!int.TryParse(s.Substring(0, 2), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out r)) return false;
            if (!int.TryParse(s.Substring(2, 2), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out g)) return false;
            if (!int.TryParse(s.Substring(4, 2), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out b)) return false;
            c = new Color32((byte)Mathf.Clamp(r, 0, 255), (byte)Mathf.Clamp(g, 0, 255), (byte)Mathf.Clamp(b, 0, 255), 255);
            return true;
        }

        /// <summary>HSL（H 0–360°，S/L 0..1）→ sRGB 8-bit。</summary>
        public static Color32 HslToRgb(float hDeg, float s, float l)
        {
            hDeg = Mathf.Repeat(hDeg, 360f);
            s = Mathf.Clamp01(s);
            l = Mathf.Clamp01(l);
            float c = (1f - Mathf.Abs(2f * l - 1f)) * s;
            float hp = hDeg / 60f;
            float x = c * (1f - Mathf.Abs(Mathf.Repeat(hp, 2f) - 1f));
            float r1 = 0f, g1 = 0f, b1 = 0f;
            if (hp < 1f) { r1 = c; g1 = x; }
            else if (hp < 2f) { r1 = x; g1 = c; }
            else if (hp < 3f) { g1 = c; b1 = x; }
            else if (hp < 4f) { g1 = x; b1 = c; }
            else if (hp < 5f) { r1 = x; b1 = c; }
            else { r1 = c; b1 = x; }
            float m = l - c * 0.5f;
            return new Color32(
                (byte)Mathf.Clamp(Mathf.RoundToInt((r1 + m) * 255f), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt((g1 + m) * 255f), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt((b1 + m) * 255f), 0, 255),
                255);
        }

        /// <summary>sRGB 8-bit → HSL（H 0–360°，S/L 0..1）。</summary>
        public static void RgbToHsl(Color32 c, out float hDeg, out float s, out float l)
        {
            float r = c.r / 255f, g = c.g / 255f, b = c.b / 255f;
            float max = Mathf.Max(r, Mathf.Max(g, b));
            float min = Mathf.Min(r, Mathf.Min(g, b));
            float d = max - min;
            l = (max + min) * 0.5f;
            if (d <= 1e-7f) { hDeg = 0f; s = 0f; return; }
            s = l > 0.5f ? d / Mathf.Max(1e-7f, 2f - max - min) : d / Mathf.Max(1e-7f, max + min);
            if (max == r) hDeg = 60f * (((g - b) / d) % 6f);
            else if (max == g) hDeg = 60f * (((b - r) / d) + 2f);
            else hDeg = 60f * (((r - g) / d) + 4f);
            hDeg = Mathf.Repeat(hDeg, 360f);
        }
    }

    /// <summary>v0.12.7：调色器色板（12 个默认色 + 用户“我的色号”，EditorPrefs 持久化）。</summary>
    public static class MaskPainterColorPalette
    {
        public const string PrefsKey = "MaskPainter.v012.ColorSwatches";
        public const int MaxCustom = 60;
        private static readonly string[] DefaultHex =
        {
            "#000000", "#FFFFFF", "#808080", "#C8C8C8",
            "#E53935", "#FB8C00", "#FDD835", "#43A047",
            "#00ACC1", "#1E88E5", "#8E24AA", "#D81B60"
        };
        private static List<Color32> _defaults;

        public static List<Color32> Defaults()
        {
            if (_defaults == null)
            {
                _defaults = new List<Color32>(DefaultHex.Length);
                for (int i = 0; i < DefaultHex.Length; i++)
                {
                    Color32 c;
                    if (MaskPainterColorUtil.TryParseHex(DefaultHex[i], out c)) _defaults.Add(c);
                }
            }
            return _defaults;
        }

        public static List<Color32> LoadCustom()
        {
            var list = new List<Color32>();
            string raw = EditorPrefs.GetString(PrefsKey, "");
            if (string.IsNullOrEmpty(raw)) return list;
            string[] parts = raw.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length && list.Count < MaxCustom; i++)
            {
                Color32 c;
                if (MaskPainterColorUtil.TryParseHex(parts[i], out c)) list.Add(c);
            }
            return list;
        }

        public static void SaveCustom(List<Color32> list)
        {
            if (list == null || list.Count == 0)
            {
                EditorPrefs.DeleteKey(PrefsKey);
                return;
            }
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < list.Count && i < MaxCustom; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(MaskPainterColorUtil.Hex(list[i]));
            }
            EditorPrefs.SetString(PrefsKey, sb.ToString());
        }

        public static bool Contains(List<Color32> list, Color32 c)
        {
            if (list == null) return false;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].r == c.r && list[i].g == c.g && list[i].b == c.b) return true;
            }
            return false;
        }
    }

    /// <summary>
    /// v0.12.8：参照 Photoshop 拾色器布局重做的调色器。
    /// 左侧色域（饱和度×明度）+ 竖向色相条；右侧新的/当前色块、确定/取消、HSL（H 0–360° / S、L 0–100%）与 RGB（0–255）输入、色号输入；
    /// 底部默认 12 色 + “我的色号”（添加/移除，EditorPrefs 持久化）。修改实时应用到主窗口目标颜色，确定提交、取消/关闭恢复。
    /// </summary>
    public sealed class MaskPainterColorPickerWindow : EditorWindow
    {
        private const float WinW = 780f;
        private const float WinH = 630f;
        private RealTimeMaskPainterWindow _owner;
        private int _target; // 0=前景 1=背景
        private Color32 _original;
        private Color32 _color;
        private bool _committed;
        private int _hInt, _sInt, _lInt, _rInt, _gInt, _bInt;
        private string _hexText = "#000000";
        private bool _hasStatus;
        private bool _statusWarning;
        private string _statusText = "";
        private readonly List<Color32> _custom = new List<Color32>();
        private int _selectedCustom = -1;

        // 色域/色相拾取
        private float _pickH, _pickS, _pickV = 1f;
        private float _fieldTexHue = -1f;
        private Texture2D _fieldTex;
        private Texture2D _hueTex;
        private int _drag; // 1 色域 2 色相
        private Rect _fieldRect;
        private Rect _hueRect;
        private static readonly Color SelectedOutline = new Color(0.30f, 0.70f, 1f, 1f);
        private static readonly Color PanelBg = new Color(0.168f, 0.168f, 0.168f, 1f);

        public int TargetSwatch { get { return _target; } }
        public Color32 CurrentColor { get { return _color; } }
        public Color32 OriginalColor { get { return _original; } }
        public int HueDegrees { get { return _hInt; } }
        public int SaturationPercent { get { return _sInt; } }
        public int LightnessPercent { get { return _lInt; } }
        public int Red { get { return _rInt; } }
        public int Green { get { return _gInt; } }
        public int Blue { get { return _bInt; } }
        public string HexText { get { return _hexText; } }
        public int CustomSwatchCount { get { return _custom.Count; } }
        public bool IsOpen { get { return _owner != null; } }

        public static MaskPainterColorPickerWindow Open(RealTimeMaskPainterWindow owner, int target)
        {
            if (owner == null) return null;
            var existing = Resources.FindObjectsOfTypeAll<MaskPainterColorPickerWindow>();
            MaskPainterColorPickerWindow win = existing != null && existing.Length > 0 ? existing[0] : null;
            bool created = win == null;
            if (win == null)
            {
                win = CreateInstance<MaskPainterColorPickerWindow>();
                win.minSize = new Vector2(WinW, WinH);
                win.maxSize = new Vector2(WinW, WinH);
            }
            win.Initialize(owner, target);
            if (created)
            {
                win.ShowUtility();
                win.position = new Rect(owner.position.x + Mathf.Max(16f, (owner.position.width - WinW) * 0.5f), owner.position.y + Mathf.Max(16f, (owner.position.height - WinH) * 0.5f), WinW, WinH);
            }
            win.Focus();
            return win;
        }

        public static void CloseForOwner(RealTimeMaskPainterWindow owner)
        {
            var all = Resources.FindObjectsOfTypeAll<MaskPainterColorPickerWindow>();
            if (all == null) return;
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i]._owner == owner)
                {
                    all[i]._committed = true;
                    all[i]._owner = null;
                    all[i].Close();
                }
            }
        }

        private void Initialize(RealTimeMaskPainterWindow owner, int target)
        {
            _owner = owner;
            _target = target == 1 ? 1 : 0;
            _original = owner.GetColorForPicker(_target);
            _color = _original;
            _committed = false;
            _custom.Clear();
            _custom.AddRange(MaskPainterColorPalette.LoadCustom());
            _selectedCustom = -1;
            _hasStatus = false;
            _statusWarning = false;
            _statusText = "";
            _drag = 0;
            titleContent = new GUIContent("调色器 · " + (_target == 1 ? "背景色" : "前景色"));
            SyncHsvFromColor();
            SyncFieldsFromColor(true);
        }

        private void OnDisable()
        {
            if (!_committed && _owner != null) _owner.SetColorFromPicker(_target, _original);
            DestroyTextures();
        }

        private void DestroyTextures()
        {
            if (_fieldTex != null) { DestroyImmediate(_fieldTex); _fieldTex = null; }
            if (_hueTex != null) { DestroyImmediate(_hueTex); _hueTex = null; }
            _fieldTexHue = -1f;
        }

        private void SyncHsvFromColor()
        {
            Color.RGBToHSV(new Color(_color.r / 255f, _color.g / 255f, _color.b / 255f), out _pickH, out _pickS, out _pickV);
            _pickH = Mathf.Repeat(_pickH, 1f);
            _fieldTexHue = -1f;
        }

        private void SyncFieldsFromColor(bool setHex)
        {
            float h, s, l;
            MaskPainterColorUtil.RgbToHsl(_color, out h, out s, out l);
            _hInt = Mathf.RoundToInt(h) % 360;
            if (_hInt < 0) _hInt += 360;
            _sInt = Mathf.Clamp(Mathf.RoundToInt(s * 100f), 0, 100);
            _lInt = Mathf.Clamp(Mathf.RoundToInt(l * 100f), 0, 100);
            _rInt = _color.r; _gInt = _color.g; _bInt = _color.b;
            if (setHex) _hexText = MaskPainterColorUtil.Hex(_color);
        }

        private void ApplyColorInternal(Color32 c, bool setHexFromColor = true, bool syncHsvFromColor = true)
        {
            _color = new Color32(c.r, c.g, c.b, 255);
            if (_owner != null) _owner.SetColorFromPicker(_target, _color);
            if (syncHsvFromColor) SyncHsvFromColor();
            SyncFieldsFromColor(setHexFromColor);
            Repaint();
        }

        private void SetStatus(string msg, bool warning)
        {
            _hasStatus = !string.IsNullOrEmpty(msg);
            _statusWarning = warning;
            _statusText = msg ?? "";
            Repaint();
        }

        // ---- 测试/外部可调用的同一输入路径 ----
        public void ApplyHslValues(int h, int s, int l)
        {
            h = ((h % 360) + 360) % 360;
            s = Mathf.Clamp(s, 0, 100);
            l = Mathf.Clamp(l, 0, 100);
            ApplyColorInternal(MaskPainterColorUtil.HslToRgb(h, s / 100f, l / 100f));
        }

        public void ApplyRgbValues(int r, int g, int b)
        {
            ApplyColorInternal(new Color32((byte)Mathf.Clamp(r, 0, 255), (byte)Mathf.Clamp(g, 0, 255), (byte)Mathf.Clamp(b, 0, 255), 255));
        }

        /// <summary>HSV 拾取（色域/色相条）：h/s/v 均为 0..1；与直接拖动色域/色相同一路径。</summary>
        public void ApplyHsvValues(float h01, float s01, float v01)
        {
            _pickH = Mathf.Repeat(h01, 1f);
            _pickS = Mathf.Clamp01(s01);
            _pickV = Mathf.Clamp01(v01);
            Color c = Color.HSVToRGB(_pickH, _pickS, _pickV);
            ApplyColorInternal(new Color32((byte)Mathf.RoundToInt(c.r * 255f), (byte)Mathf.RoundToInt(c.g * 255f), (byte)Mathf.RoundToInt(c.b * 255f), 255), true, false);
        }

        public bool ApplyHexValue(string hex)
        {
            _hexText = hex ?? "";
            Color32 c;
            if (!MaskPainterColorUtil.TryParseHex(_hexText, out c)) { SetStatus("色号无效：请输入 #RGB 或 #RRGGBB（如 #FF8000）。", true); return false; }
            ApplyColorInternal(c);
            _hexText = hex ?? "";
            SetStatus("", false);
            return true;
        }

        public bool AddCurrentColorToSwatches()
        {
            if (MaskPainterColorPalette.Contains(MaskPainterColorPalette.Defaults(), _color) || MaskPainterColorPalette.Contains(_custom, _color))
            {
                SetStatus("该色号 " + MaskPainterColorUtil.Hex(_color) + " 已在色板中。", false);
                return false;
            }
            if (_custom.Count >= MaskPainterColorPalette.MaxCustom)
            {
                SetStatus("我的色号已达上限（" + MaskPainterColorPalette.MaxCustom + "）。", true);
                return false;
            }
            _custom.Add(_color);
            _selectedCustom = _custom.Count - 1;
            MaskPainterColorPalette.SaveCustom(_custom);
            SetStatus("已添加色号 " + MaskPainterColorUtil.Hex(_color) + "（已保存到本机）。", false);
            return true;
        }

        public bool RemoveSelectedCustomSwatch()
        {
            if (_selectedCustom < 0 || _selectedCustom >= _custom.Count) return false;
            string hx = MaskPainterColorUtil.Hex(_custom[_selectedCustom]);
            _custom.RemoveAt(_selectedCustom);
            _selectedCustom = -1;
            MaskPainterColorPalette.SaveCustom(_custom);
            SetStatus("已移除色号 " + hx + "。", false);
            return true;
        }

        public bool SelectCustomSwatch(int index)
        {
            if (index < 0 || index >= _custom.Count) return false;
            _selectedCustom = index;
            ApplyColorInternal(_custom[index]);
            SetStatus("", false);
            return true;
        }

        public void ConfirmAndClose()
        {
            _committed = true;
            if (_owner != null) _owner.SetColorFromPicker(_target, _color);
            Close();
        }

        public void CancelAndClose()
        {
            _committed = true;
            if (_owner != null) _owner.SetColorFromPicker(_target, _original);
            Close();
        }

        // ---- 绘制 ----
        private void EnsureFieldTextures()
        {
            if (_hueTex == null)
            {
                const int h = 128;
                _hueTex = new Texture2D(8, h, TextureFormat.RGBA32, false, false);
                _hueTex.hideFlags = HideFlags.HideAndDontSave;
                _hueTex.wrapMode = TextureWrapMode.Clamp;
                _hueTex.filterMode = FilterMode.Bilinear;
                var px = new Color32[8 * h];
                for (int y = 0; y < h; y++)
                {
                    float hue = (y + 0.5f) / h;
                    Color c = Color.HSVToRGB(Mathf.Repeat(hue, 1f), 1f, 1f);
                    Color32 col = new Color32((byte)Mathf.RoundToInt(Mathf.Clamp01(c.r) * 255f), (byte)Mathf.RoundToInt(Mathf.Clamp01(c.g) * 255f), (byte)Mathf.RoundToInt(Mathf.Clamp01(c.b) * 255f), 255);
                    for (int x = 0; x < 8; x++) px[y * 8 + x] = col;
                }
                _hueTex.SetPixels32(px);
                _hueTex.Apply(false);
            }
            if (_fieldTex == null)
            {
                _fieldTex = new Texture2D(128, 128, TextureFormat.RGBA32, false, false);
                _fieldTex.hideFlags = HideFlags.HideAndDontSave;
                _fieldTex.wrapMode = TextureWrapMode.Clamp;
                _fieldTex.filterMode = FilterMode.Bilinear;
                _fieldTexHue = -1f;
            }
            if (_fieldTexHue < 0f || Mathf.Abs(_fieldTexHue - _pickH) > 0.0005f)
            {
                const int s = 128;
                var px = new Color32[s * s];
                for (int y = 0; y < s; y++)
                {
                    float v = (y + 0.5f) / s;
                    for (int x = 0; x < s; x++)
                    {
                        float sat = (x + 0.5f) / s;
                        Color c = Color.HSVToRGB(Mathf.Repeat(_pickH, 1f), sat, v);
                        px[y * s + x] = new Color32((byte)Mathf.RoundToInt(Mathf.Clamp01(c.r) * 255f), (byte)Mathf.RoundToInt(Mathf.Clamp01(c.g) * 255f), (byte)Mathf.RoundToInt(Mathf.Clamp01(c.b) * 255f), 255);
                    }
                }
                _fieldTex.SetPixels32(px);
                _fieldTex.Apply(false);
                _fieldTexHue = _pickH;
            }
        }

        private void UpdateFromField(Vector2 mouse)
        {
            float s = Mathf.Clamp01((mouse.x - _fieldRect.x) / Mathf.Max(1f, _fieldRect.width));
            float v = 1f - Mathf.Clamp01((mouse.y - _fieldRect.y) / Mathf.Max(1f, _fieldRect.height));
            ApplyHsvValues(_pickH, s, v);
        }

        private void UpdateFromHue(Vector2 mouse)
        {
            float t = Mathf.Clamp01((mouse.y - _hueRect.y) / Mathf.Max(1f, _hueRect.height));
            ApplyHsvValues(1f - t, _pickS, _pickV);
        }

        private void HandleFieldMouse()
        {
            Event e = Event.current;
            if (e == null) return;
            if (e.type == EventType.MouseDown && e.button == 0)
            {
                if (_fieldRect.Contains(e.mousePosition)) { _drag = 1; UpdateFromField(e.mousePosition); e.Use(); return; }
                if (_hueRect.Contains(e.mousePosition)) { _drag = 2; UpdateFromHue(e.mousePosition); e.Use(); return; }
            }
            else if (e.type == EventType.MouseDrag && _drag != 0)
            {
                if (_drag == 1) UpdateFromField(e.mousePosition); else UpdateFromHue(e.mousePosition);
                e.Use();
            }
            else if (e.type == EventType.MouseUp && _drag != 0)
            {
                _drag = 0;
                e.Use();
            }
        }

        private static void FillRect(Rect r, Color c) { EditorGUI.DrawRect(r, c); }

        private void DrawBlock(Rect r, Color32 c, bool active)
        {
            if (Event.current.type != EventType.Repaint) return;
            FillRect(new Rect(r.x - 1f, r.y - 1f, r.width + 2f, r.height + 2f), active ? SelectedOutline : new Color(0.05f, 0.05f, 0.05f, 1f));
            FillRect(r, new Color(c.r / 255f, c.g / 255f, c.b / 255f, 1f));
        }

        private bool ColorChip(Rect r, Color32 c, bool selected, string tooltip)
        {
            bool clicked = GUI.Button(r, new GUIContent("", tooltip));
            if (Event.current.type == EventType.Repaint)
            {
                FillRect(new Rect(r.x - 1f, r.y - 1f, r.width + 2f, r.height + 2f), selected ? SelectedOutline : new Color(0.05f, 0.05f, 0.05f, 1f));
                FillRect(new Rect(r.x, r.y, r.width, r.height), new Color(c.r / 255f, c.g / 255f, c.b / 255f, 1f));
                if (selected) FillRect(new Rect(r.x, r.y, r.width, 2f), Color.white);
            }
            return clicked;
        }

        private void OnGUI()
        {
            if (_owner == null)
            {
                EditorGUILayout.Space(8f);
                EditorGUILayout.HelpBox("主窗口已关闭；调色器不再应用颜色。", MessageType.Info);
                if (GUILayout.Button("关闭", GUILayout.Height(24f))) Close();
                return;
            }
            if (Event.current.type == EventType.Repaint) FillRect(new Rect(0, 0, position.width, position.height), PanelBg);
            EnsureFieldTextures();

            // 布局（固定窗口 780×630，参照 PS 拾色器：左色域+色相条，右预览/按钮/HSL/RGB/色号，底部色板）
            _fieldRect = new Rect(16f, 24f, 376f, 350f);
            _hueRect = new Rect(400f, 24f, 24f, 350f);
            Rect newRect = new Rect(440f, 28f, 88f, 62f);
            Rect curRect = new Rect(536f, 28f, 88f, 62f);
            Rect okRect = new Rect(640f, 28f, 118f, 28f);
            Rect cancelRect = new Rect(640f, 62f, 118f, 26f);
            Rect hexBtnRect = new Rect(646f, 304f, 72f, 20f);
            Rect addBtnRect = new Rect(540f, 428f, 104f, 24f);
            Rect removeBtnRect = new Rect(650f, 428f, 104f, 24f);

            // 色域 / 色相条（先处理鼠标，避免后续控件抢事件）
            HandleFieldMouse();
            GUI.DrawTexture(_fieldRect, _fieldTex, ScaleMode.StretchToFill, false);
            GUI.DrawTexture(_hueRect, _hueTex, ScaleMode.StretchToFill, false);
            if (Event.current.type == EventType.Repaint)
            {
                FillRect(new Rect(_fieldRect.x - 1f, _fieldRect.y - 1f, _fieldRect.width + 2f, 1f), new Color(0.05f, 0.05f, 0.05f, 1f));
                FillRect(new Rect(_fieldRect.x - 1f, _fieldRect.yMax, _fieldRect.width + 2f, 1f), new Color(0.05f, 0.05f, 0.05f, 1f));
                FillRect(new Rect(_fieldRect.x - 1f, _fieldRect.y, 1f, _fieldRect.height), new Color(0.05f, 0.05f, 0.05f, 1f));
                FillRect(new Rect(_fieldRect.xMax, _fieldRect.y, 1f, _fieldRect.height), new Color(0.05f, 0.05f, 0.05f, 1f));
                // 色域标记（圆环 + 十字）
                float cx = _fieldRect.x + Mathf.Clamp01(_pickS) * _fieldRect.width;
                float cy = _fieldRect.y + (1f - Mathf.Clamp01(_pickV)) * _fieldRect.height;
                FillRect(new Rect(cx - 6f, cy - 6f, 12f, 1f), Color.white); FillRect(new Rect(cx - 6f, cy + 6f, 12f, 1f), Color.white);
                FillRect(new Rect(cx - 6f, cy - 6f, 1f, 13f), Color.white); FillRect(new Rect(cx + 6f, cy - 6f, 1f, 13f), Color.white);
                FillRect(new Rect(cx - 7f, cy - 1f, 14f, 1f), new Color(0f, 0f, 0f, 0.8f)); FillRect(new Rect(cx - 1f, cy - 7f, 1f, 14f), new Color(0f, 0f, 0f, 0.8f));
                // 色相条指示
                float hy = _hueRect.y + (1f - Mathf.Clamp01(_pickH)) * _hueRect.height;
                FillRect(new Rect(_hueRect.x - 5f, hy - 3f, 4f, 6f), Color.white);
                FillRect(new Rect(_hueRect.x + _hueRect.width + 1f, hy - 3f, 4f, 6f), Color.white);
                FillRect(new Rect(_hueRect.x - 5f, hy - 1f, 4f, 2f), new Color(0f, 0f, 0f, 0.8f));
                FillRect(new Rect(_hueRect.x + _hueRect.width + 1f, hy - 1f, 4f, 2f), new Color(0f, 0f, 0f, 0.8f));
            }

            GUI.Label(new Rect(16f, 382f, 420f, 24f), new GUIContent(MaskPainterColorUtil.Hex(_color), "当前颜色（实时生效）"), EditorStyles.boldLabel);
            GUI.Label(new Rect(16f, 406f, 420f, 18f), "色域（饱和度×明度）/ 色相条：按住拖动取色", EditorStyles.miniLabel);

            // 预览
            GUI.Label(new Rect(440f, 8f, 80f, 16f), "新的", EditorStyles.miniLabel);
            GUI.Label(new Rect(536f, 8f, 80f, 16f), "当前", EditorStyles.miniLabel);
            DrawBlock(newRect, _color, true);
            DrawBlock(curRect, _original, false);
            if (GUI.Button(okRect, new GUIContent("确定", "应用当前颜色并关闭（修改已实时生效）"))) { ConfirmAndClose(); return; }
            if (GUI.Button(cancelRect, new GUIContent("取消", "恢复打开调色器前的颜色"))) { CancelAndClose(); return; }

            // HSL / RGB / 色号
            int nh = _hInt, ns = _sInt, nl = _lInt, nr = _rInt, ng = _gInt, nb = _bInt;
            string nhex = _hexText;
            GUI.Label(new Rect(440f, 104f, 40f, 18f), "HSL", EditorStyles.boldLabel);
            GUI.Label(new Rect(440f, 126f, 34f, 18f), new GUIContent("H°", "色相 0–360°"));
            nh = EditorGUI.IntField(new Rect(478f, 126f, 70f, 20f), nh);
            GUI.Label(new Rect(440f, 152f, 34f, 18f), new GUIContent("S%", "饱和度 0–100%"));
            ns = EditorGUI.IntField(new Rect(478f, 152f, 70f, 20f), ns);
            GUI.Label(new Rect(440f, 178f, 34f, 18f), new GUIContent("L%", "亮度 0–100%"));
            nl = EditorGUI.IntField(new Rect(478f, 178f, 70f, 20f), nl);
            GUI.Label(new Rect(440f, 204f, 40f, 18f), "RGB", EditorStyles.boldLabel);
            GUI.Label(new Rect(440f, 226f, 34f, 18f), "R");
            nr = EditorGUI.IntField(new Rect(478f, 226f, 70f, 20f), nr);
            GUI.Label(new Rect(440f, 252f, 34f, 18f), "G");
            ng = EditorGUI.IntField(new Rect(478f, 252f, 70f, 20f), ng);
            GUI.Label(new Rect(440f, 278f, 34f, 18f), "B");
            nb = EditorGUI.IntField(new Rect(478f, 278f, 70f, 20f), nb);
            GUI.Label(new Rect(440f, 306f, 34f, 18f), "色号");
            nhex = EditorGUI.TextField(new Rect(478f, 304f, 160f, 20f), nhex);
            if (GUI.Button(hexBtnRect, new GUIContent("输入", "应用输入的色号（#RGB 或 #RRGGBB）"))) { ApplyHexValue(nhex); GUIUtility.keyboardControl = 0; }
            if (nh != _hInt || ns != _sInt || nl != _lInt) ApplyHslValues(nh, ns, nl);
            else if (nr != _rInt || ng != _gInt || nb != _bInt) ApplyRgbValues(nr, ng, nb);
            else if (nhex != _hexText) ApplyHexValue(nhex);

            if (_hasStatus)
            {
                var st = new GUIStyle(EditorStyles.wordWrappedMiniLabel);
                st.normal.textColor = _statusWarning ? new Color(1f, 0.78f, 0.35f) : new Color(0.62f, 0.88f, 0.65f);
                GUI.Label(new Rect(440f, 332f, 322f, 44f), _statusText, st);
            }

            // 色板
            GUI.Label(new Rect(16f, 436f, 220f, 18f), "色板（点击取色）", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(MaskPainterColorPalette.Contains(MaskPainterColorPalette.Defaults(), _color) || MaskPainterColorPalette.Contains(_custom, _color) || _custom.Count >= MaskPainterColorPalette.MaxCustom))
            {
                if (GUI.Button(addBtnRect, new GUIContent("添加色号", "把当前色号 " + MaskPainterColorUtil.Hex(_color) + " 加入“我的色号”（本机持久化）"))) { AddCurrentColorToSwatches(); }
            }
            using (new EditorGUI.DisabledScope(_selectedCustom < 0 || _selectedCustom >= _custom.Count))
            {
                if (GUI.Button(removeBtnRect, new GUIContent("移除色号", "移除“我的色号”中选中的色号"))) { RemoveSelectedCustomSwatch(); }
            }
            var defaults = MaskPainterColorPalette.Defaults();
            for (int i = 0; i < defaults.Count; i++)
            {
                Rect r = new Rect(16f + i * 30f, 460f, 26f, 26f);
                if (ColorChip(r, defaults[i], false, MaskPainterColorUtil.Hex(defaults[i]) + "（默认色板）"))
                {
                    _selectedCustom = -1;
                    ApplyColorInternal(defaults[i]);
                    SetStatus("", false);
                }
            }
            GUI.Label(new Rect(16f, 494f, 220f, 16f), "我的色号", EditorStyles.miniLabel);
            for (int i = 0; i < _custom.Count; i++)
            {
                int row = i / 20, col = i % 20;
                Rect r = new Rect(16f + col * 30f, 512f + row * 30f, 26f, 26f);
                if (ColorChip(r, _custom[i], _selectedCustom == i, MaskPainterColorUtil.Hex(_custom[i]) + "（我的色号）"))
                {
                    _selectedCustom = i;
                    ApplyColorInternal(_custom[i]);
                    SetStatus("", false);
                }
            }
            if (_custom.Count == 0) GUI.Label(new Rect(16f, 514f, 500f, 16f), "（空：在色域/数值中选好颜色后点“添加色号”）", EditorStyles.miniLabel);
            GUI.Label(new Rect(16f, 604f, 748f, 18f), "HSL/RGB/色号输入后生效；色域/色相拖动实时生效；“确定”提交，“取消”恢复原色；“我的色号”存本机 EditorPrefs。", EditorStyles.miniLabel);
        }
    }
}
