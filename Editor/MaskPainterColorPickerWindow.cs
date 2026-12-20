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
    /// v0.12.7：PS 式调色器（点击主窗口前景/背景色块打开）。
    /// 支持 HSL（H 0–360° / S 0–100% / L 0–100%）与 RGB（0–255）数值输入、#RRGGBB 色号输入、色号点击与“添加色号/移除所选色号”。
    /// 修改实时应用到主窗口目标颜色（画笔/填充立即使用）；确定提交，取消/关闭窗口恢复原色。
    /// </summary>
    public sealed class MaskPainterColorPickerWindow : EditorWindow
    {
        private RealTimeMaskPainterWindow _owner;
        private int _target; // 0=前景 1=背景
        private Color32 _original;
        private Color32 _color;
        private bool _committed;
        private Vector2 _scroll;
        private int _hInt, _sInt, _lInt, _rInt, _gInt, _bInt;
        private string _hexText = "#000000";
        private State _status;
        private MessageType _statusType = MessageType.None;
        private readonly List<Color32> _custom = new List<Color32>();
        private int _selectedCustom = -1;
        private static readonly Color SelectedOutline = new Color(0.30f, 0.70f, 1f, 1f);

        private enum State { None, Info, Warning }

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
                win.minSize = new Vector2(440f, 500f);
                win.maxSize = new Vector2(560f, 820f);
            }
            win.Initialize(owner, target);
            if (created)
            {
                win.ShowUtility();
                win.position = new Rect(owner.position.x + Mathf.Max(24f, (owner.position.width - 500f) * 0.5f), owner.position.y + 80f, 500f, 640f);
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
            _status = State.None;
            _statusType = MessageType.None;
            _scroll = Vector2.zero;
            titleContent = new GUIContent("调色器 · " + (_target == 1 ? "背景色" : "前景色"));
            SyncFieldsFromColor(true);
        }

        private void OnDisable()
        {
            if (!_committed && _owner != null) _owner.SetColorFromPicker(_target, _original);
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

        private void ApplyColorInternal(Color32 c, bool setHexFromColor = true)
        {
            _color = new Color32(c.r, c.g, c.b, 255);
            if (_owner != null) _owner.SetColorFromPicker(_target, _color);
            SyncFieldsFromColor(setHexFromColor);
            Repaint();
        }

        private void SetStatus(string msg, MessageType type)
        {
            _status = string.IsNullOrEmpty(msg) ? State.None : (type == MessageType.Warning || type == MessageType.Error ? State.Warning : State.Info);
            _statusType = type;
            _statusText = msg ?? "";
            Repaint();
        }
        private string _statusText = "";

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

        public bool ApplyHexValue(string hex)
        {
            _hexText = hex ?? "";
            Color32 c;
            if (!MaskPainterColorUtil.TryParseHex(_hexText, out c)) { SetStatus("色号无效：请输入 #RGB 或 #RRGGBB（如 #FF8000）。", MessageType.Warning); return false; }
            ApplyColorInternal(c);
            _hexText = hex ?? "";
            SetStatus("", MessageType.None);
            return true;
        }

        public bool AddCurrentColorToSwatches()
        {
            if (MaskPainterColorPalette.Contains(MaskPainterColorPalette.Defaults(), _color) || MaskPainterColorPalette.Contains(_custom, _color))
            {
                SetStatus("该色号 " + MaskPainterColorUtil.Hex(_color) + " 已在色板中。", MessageType.Info);
                return false;
            }
            if (_custom.Count >= MaskPainterColorPalette.MaxCustom)
            {
                SetStatus("我的色号已达上限（" + MaskPainterColorPalette.MaxCustom + "）。", MessageType.Warning);
                return false;
            }
            _custom.Add(_color);
            _selectedCustom = _custom.Count - 1;
            MaskPainterColorPalette.SaveCustom(_custom);
            SetStatus("已添加色号 " + MaskPainterColorUtil.Hex(_color) + "（已保存到本机）。", MessageType.Info);
            return true;
        }

        public bool RemoveSelectedCustomSwatch()
        {
            if (_selectedCustom < 0 || _selectedCustom >= _custom.Count) return false;
            string hx = MaskPainterColorUtil.Hex(_custom[_selectedCustom]);
            _custom.RemoveAt(_selectedCustom);
            _selectedCustom = -1;
            MaskPainterColorPalette.SaveCustom(_custom);
            SetStatus("已移除色号 " + hx + "。", MessageType.Info);
            return true;
        }

        public bool SelectCustomSwatch(int index)
        {
            if (index < 0 || index >= _custom.Count) return false;
            _selectedCustom = index;
            ApplyColorInternal(_custom[index]);
            SetStatus("", MessageType.None);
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

        private void OnGUI()
        {
            if (_owner == null)
            {
                EditorGUILayout.Space(8f);
                EditorGUILayout.HelpBox("主窗口已关闭；调色器不再应用颜色。", MessageType.Info);
                if (GUILayout.Button("关闭", GUILayout.Height(24f))) Close();
                return;
            }
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            EditorGUILayout.Space(4f);
            EditorGUILayout.LabelField("调色器 · " + (_target == 1 ? "背景色" : "前景色"), EditorStyles.boldLabel);
            EditorGUILayout.LabelField("输入 HSL / RGB / 色号（#RGB 或 #RRGGBB）或点下方色号；修改立即作用到主窗口当前" + (_target == 1 ? "背景色（Shift+左键 / Ctrl+Delete）" : "前景色（画笔 / Alt+Delete）") + "。", EditorStyles.wordWrappedMiniLabel);

            // 原色 / 新色 预览
            Rect prev = GUILayoutUtility.GetRect(10f, 56f, GUILayout.ExpandWidth(true), GUILayout.Height(56f));
            if (Event.current.type == EventType.Repaint)
            {
                float halfW = Mathf.Floor((prev.width - 8f) * 0.5f);
                Rect oldR = new Rect(prev.x, prev.y, halfW, prev.height);
                Rect newR = new Rect(prev.x + halfW + 8f, prev.y, halfW, prev.height);
                DrawColorBlock(oldR, _original, "原色 " + MaskPainterColorUtil.Hex(_original), false);
                DrawColorBlock(newR, _color, "新色 " + MaskPainterColorUtil.Hex(_color), true);
            }
            EditorGUILayout.Space(4f);

            // HSL 数值
            int nh = _hInt, ns = _sInt, nl = _lInt, nr = _rInt, ng = _gInt, nb = _bInt;
            string nhex = _hexText;
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(new GUIContent("HSL", "色相/饱和度/亮度；H 0–360°，S/L 0–100%"), GUILayout.Width(34f));
                GUILayout.Label(new GUIContent("H°", "色相 0–360°"), GUILayout.Width(18f));
                nh = EditorGUILayout.IntField(nh, GUILayout.Width(52f));
                GUILayout.Label(new GUIContent("S%", "饱和度 0–100%"), GUILayout.Width(22f));
                ns = EditorGUILayout.IntField(ns, GUILayout.Width(46f));
                GUILayout.Label(new GUIContent("L%", "亮度 0–100%"), GUILayout.Width(22f));
                nl = EditorGUILayout.IntField(nl, GUILayout.Width(46f));
                GUILayout.FlexibleSpace();
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(new GUIContent("RGB", "红/绿/蓝 0–255"), GUILayout.Width(34f));
                GUILayout.Label("R", GUILayout.Width(14f)); nr = EditorGUILayout.IntField(nr, GUILayout.Width(52f));
                GUILayout.Label("G", GUILayout.Width(14f)); ng = EditorGUILayout.IntField(ng, GUILayout.Width(46f));
                GUILayout.Label("B", GUILayout.Width(14f)); nb = EditorGUILayout.IntField(nb, GUILayout.Width(46f));
                GUILayout.FlexibleSpace();
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(new GUIContent("色号", "输入 #RGB 或 #RRGGBB（如 #FF8000）"), GUILayout.Width(34f));
                nhex = EditorGUILayout.TextField(nhex, GUILayout.ExpandWidth(true));
                if (GUILayout.Button(new GUIContent("输入", "应用输入的色号（也可直接回车/失焦后生效）"), GUILayout.Width(44f), GUILayout.Height(18f)))
                {
                    ApplyHexValue(nhex);
                    GUIUtility.keyboardControl = 0;
                }
            }
            if (nh != _hInt || ns != _sInt || nl != _lInt)
            {
                ApplyHslValues(nh, ns, nl);
            }
            else if (nr != _rInt || ng != _gInt || nb != _bInt)
            {
                ApplyRgbValues(nr, ng, nb);
            }
            else if (nhex != _hexText)
            {
                ApplyHexValue(nhex);
            }

            if (_status != State.None)
            {
                EditorGUILayout.HelpBox(_statusText, _statusType == MessageType.Warning ? MessageType.Warning : MessageType.Info);
            }

            // 色板
            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField("色号（点击取色）", EditorStyles.boldLabel);
            var defaults = MaskPainterColorPalette.Defaults();
            DrawSwatchRows(defaults, false);
            if (_custom.Count > 0)
            {
                EditorGUILayout.LabelField("我的色号", EditorStyles.miniLabel);
                DrawSwatchRows(_custom, true);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                bool exists = MaskPainterColorPalette.Contains(defaults, _color) || MaskPainterColorPalette.Contains(_custom, _color);
                using (new EditorGUI.DisabledScope(exists || _custom.Count >= MaskPainterColorPalette.MaxCustom))
                {
                    if (GUILayout.Button(new GUIContent("添加色号", "把当前色号 " + MaskPainterColorUtil.Hex(_color) + " 加入“我的色号”（本机持久化）"), GUILayout.Height(24f)))
                        AddCurrentColorToSwatches();
                }
                using (new EditorGUI.DisabledScope(_selectedCustom < 0 || _selectedCustom >= _custom.Count))
                {
                    if (GUILayout.Button(new GUIContent("移除所选色号", "移除“我的色号”中选中的色号"), GUILayout.Height(24f)))
                        RemoveSelectedCustomSwatch();
                }
            }
            EditorGUILayout.LabelField("默认色板 12 色 + 我的色号（保存在本机 EditorPrefs，不写入工程/贴图）。", EditorStyles.miniLabel);

            EditorGUILayout.Space(8f);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(new GUIContent("取消", "恢复打开调色器前的颜色"), GUILayout.Width(80f), GUILayout.Height(26f))) CancelAndClose();
                if (GUILayout.Button(new GUIContent("确定", "应用当前颜色并关闭（修改已实时生效）"), GUILayout.Width(80f), GUILayout.Height(26f))) ConfirmAndClose();
            }
            EditorGUILayout.Space(4f);
            EditorGUILayout.EndScrollView();
        }

        private static void DrawColorBlock(Rect r, Color32 c, string label, bool active)
        {
            EditorGUI.DrawRect(new Rect(r.x - 1f, r.y - 1f, r.width + 2f, r.height + 2f), active ? SelectedOutline : new Color(0.06f, 0.06f, 0.06f, 1f));
            EditorGUI.DrawRect(new Rect(r.x, r.y, r.width, r.height), new Color(c.r / 255f, c.g / 255f, c.b / 255f, 1f));
            EditorGUI.DrawRect(new Rect(r.x, r.yMax - 16f, r.width, 16f), new Color(0f, 0f, 0f, 0.62f));
            var st = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleCenter };
            st.normal.textColor = Color.white;
            GUI.Label(new Rect(r.x, r.yMax - 16f, r.width, 16f), label, st);
        }

        private void DrawSwatchRows(List<Color32> colors, bool custom)
        {
            const int cols = 12;
            const float size = 26f;
            for (int start = 0; start < colors.Count; start += cols)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    int end = Mathf.Min(start + cols, colors.Count);
                    for (int i = start; i < end; i++)
                    {
                        Color32 c = colors[i];
                        bool selected = custom && _selectedCustom == i;
                        Rect r = GUILayoutUtility.GetRect(size, size, GUILayout.Width(size), GUILayout.Height(size));
                        if (GUI.Button(r, new GUIContent("", MaskPainterColorUtil.Hex(c) + (custom ? "（我的色号）" : "（默认色板）"))))
                        {
                            _selectedCustom = custom ? i : -1;
                            ApplyColorInternal(c);
                            SetStatus("", MessageType.None);
                        }
                        if (Event.current.type == EventType.Repaint)
                        {
                            EditorGUI.DrawRect(new Rect(r.x - 1f, r.y - 1f, r.width + 2f, r.height + 2f), selected ? SelectedOutline : new Color(0.05f, 0.05f, 0.05f, 1f));
                            EditorGUI.DrawRect(new Rect(r.x, r.y, r.width, r.height), new Color(c.r / 255f, c.g / 255f, c.b / 255f, 1f));
                            if (selected) EditorGUI.DrawRect(new Rect(r.x, r.y, r.width, 2f), Color.white);
                        }
                        GUILayout.Space(3f);
                    }
                    GUILayout.FlexibleSpace();
                }
            }
        }
    }
}
