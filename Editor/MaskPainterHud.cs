using RealTimeMaskPainter.Hardware;
using UnityEditor;
using UnityEngine;

namespace Yuwanovo.MaskPainter
{
    // v0.12.0：画布右下角常驻资源 HUD（CPU / 内存 / GPU / 显存；1 秒刷新；不点击展开；可在设置关闭）。
    public sealed partial class RealTimeMaskPainterWindow
    {
        private HardwareSampler _hwSampler;
        private double _hudNextSampleAt;
        private string _hudLine = "";
        private HardwareReading _hudReading;
        private bool _hudHasReading;

        private void EnsureHudSampler()
        {
            if (_hwSampler != null) return;
            _hwSampler = new HardwareSampler();
            _hwSampler.AdditionalManagedBytesProvider = () => UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
        }

        private void UpdateHudTick()
        {
            if (!MaskPainterSettings.ShowHud)
            {
                if (!string.IsNullOrEmpty(_hudLine))
                {
                    _hudLine = "";
                    Repaint();
                }
                return;
            }
            double now = EditorApplication.timeSinceStartup;
            if (now < _hudNextSampleAt) return;
            _hudNextSampleAt = now + 1.0;
            try
            {
                EnsureHudSampler();
                _hudReading = _hwSampler.Sample();
                _hudHasReading = true;
                _hudLine = HardwareHudFormatter.Format(_hudReading);
                Repaint();
            }
            catch
            {
                _hudLine = "CPU — · 内存 — · GPU — / 显存 —";
                _hudHasReading = false;
                Repaint();
            }
        }

        private void DisposeHud()
        {
            if (_hwSampler != null)
            {
                try { _hwSampler.Dispose(); } catch { }
                _hwSampler = null;
            }
            _hudLine = "";
            _hudHasReading = false;
            _hudNextSampleAt = 0;
        }

        private void DrawHudOverlay(Rect canvasRect)
        {
            if (!MaskPainterSettings.ShowHud) return;
            if (string.IsNullOrEmpty(_hudLine))
            {
                // 首次打开：立刻采一次（GPU 首拍可能 N/A，下一秒自动补真实值）。
                UpdateHudTick();
                if (string.IsNullOrEmpty(_hudLine)) return;
            }
            if (Event.current.type != EventType.Repaint) return;
            GUIStyle style = EditorStyles.whiteMiniLabel;
            Vector2 size = style.CalcSize(new GUIContent(_hudLine));
            float w = size.x + 18f;
            float h = 21f;
            float x = canvasRect.xMax - w - 10f;
            float y = canvasRect.yMax - h - 8f;
            if (x < canvasRect.x + 4f || y < canvasRect.y + 4f || w > canvasRect.width - 8f) return;
            Rect r = new Rect(x, y, w, h);
            EditorGUI.DrawRect(r, new Color(0.035f, 0.045f, 0.06f, 0.78f));
            EditorGUI.DrawRect(new Rect(r.x, r.y, r.width, 1f), new Color(1f, 1f, 1f, 0.10f));
            EditorGUI.DrawRect(new Rect(r.x, r.yMax - 1f, r.width, 1f), new Color(0f, 0f, 0f, 0.55f));
            Color old = GUI.contentColor;
            // 内存/CPU 偏高时变暖色提醒（与撤销内存警告区分：这里看进程整机占用）。
            Color textColor = new Color(0.88f, 0.92f, 0.96f, 0.96f);
            if (_hudHasReading)
            {
                long mem = _hudReading.ProcessWorkingSetBytes;
                if (_hudReading.ProcessCpuPercent >= 85f || mem > 8L * 1024 * 1024 * 1024) textColor = new Color(1f, 0.78f, 0.42f, 0.98f);
            }
            GUI.contentColor = textColor;
            GUI.Label(new Rect(r.x + 9f, r.y + 2f, r.width - 12f, h - 2f), _hudLine, style);
            GUI.contentColor = old;
        }
    }
}
