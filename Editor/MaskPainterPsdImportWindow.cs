using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using Yuwanovo.MaskPainter.Psd;

namespace Yuwanovo.MaskPainter
{
    /// <summary>v0.12.0：PSD 导入前确认窗（强制栅格化清单、警告、底图规则；继续导入/取消）。</summary>
    public sealed class MaskPainterPsdImportWindow : EditorWindow
    {
        private static RealTimeMaskPainterWindow _owner;
        private string _absPath = "";
        private byte[] _bytes;
        private string _fileName = "";
        private PsdImportResult _preview;
        private bool _isNewDoc;
        private bool _existingHasBase;
        private int _basePolicy;
        private int _previewPolicy;
        private bool _busy;
        private string _error = "";
        private Vector2 _scroll;
        private Vector2 _forcedScroll;

        private static readonly string[] BasePolicyNames =
        {
            "自动（推荐）：本工具 PSD 按底图标记；外部 PSD 默认最底层作底图",
            "全部作为图层（透明底图，不设底图）",
            "最底层作底图（忽略底图标记）"
        };

        public static void Open(RealTimeMaskPainterWindow owner, string absPath, byte[] bytes, string fileName,
            PsdImportResult preview, bool isNewDoc, bool existingHasBase, int previewPolicy)
        {
            _owner = owner;
            var existing = Resources.FindObjectsOfTypeAll<MaskPainterPsdImportWindow>();
            MaskPainterPsdImportWindow win = existing != null && existing.Length > 0 ? existing[0] : null;
            if (win == null)
            {
                win = CreateInstance<MaskPainterPsdImportWindow>();
                win.titleContent = new GUIContent("PSD 导入确认");
                win.minSize = new Vector2(560f, 600f);
                win.maxSize = new Vector2(720f, 900f);
                win.ShowUtility();
            }
            win._absPath = absPath;
            win._bytes = bytes;
            win._fileName = fileName;
            win._preview = preview;
            win._isNewDoc = isNewDoc;
            win._existingHasBase = existingHasBase;
            win._previewPolicy = previewPolicy;
            win._basePolicy = previewPolicy;
            win._busy = false;
            win._error = "";
            win._scroll = Vector2.zero;
            win._forcedScroll = Vector2.zero;
            win.Focus();
        }

        private void OnGUI()
        {
            if (_owner == null || _preview == null)
            {
                EditorGUILayout.HelpBox("主窗口已关闭或预览数据无效。", MessageType.Warning);
                if (GUILayout.Button("关闭", GUILayout.Height(26f))) Close();
                return;
            }
            using (var sv = new EditorGUILayout.ScrollViewScope(_scroll))
            {
                _scroll = sv.scrollPosition;
                EditorGUILayout.Space(6f);
                EditorGUILayout.LabelField("PSD 导入确认", EditorStyles.boldLabel);
                EditorGUILayout.LabelField("文件：" + _fileName + "   ·   " + _preview.Width + "×" + _preview.Height + "   ·   图层 " + _preview.LayerCount +
                    (_preview.SourceBitDepth != 8 ? "   ·   位深 " + _preview.SourceBitDepth + "-bit → 8-bit" : "") +
                    (string.IsNullOrEmpty(_preview.MetadataJson) ? "" : "   ·   含本工具底图标记"), EditorStyles.wordWrappedMiniLabel);
                EditorGUILayout.LabelField(_isNewDoc
                    ? "导入为新文档：保留分层/组/顺序/显隐；文字/形状/智能对象用缓存像素栅格化（不合并）；调整/填充/效果按影响范围烘焙；蒙版折进 alpha。"
                    : "追加到当前文档：PSD 全部作为图层叠加在当前图层栈顶部，现有底图不变；当前文件不变；可 Alt+Z 撤销整次导入。", EditorStyles.wordWrappedMiniLabel);
                EditorGUILayout.LabelField("不调用 Photoshop、不合并图层；PSD 副本复制到 Assets/MaskPainter/PSD/（内容哈希去重）。" +
                    (_isNewDoc ? "导入后若副本存在，则作为当前 PSD 文件；Ctrl+S 写回该副本（不改原 PSD 原件）。" : ""), EditorStyles.wordWrappedMiniLabel);

                EditorGUILayout.Space(6f);
                EditorGUILayout.LabelField("底图规则", EditorStyles.boldLabel);
                if (_isNewDoc)
                {
                    _basePolicy = EditorGUILayout.Popup("外部 PSD 底图处理", _basePolicy, BasePolicyNames);
                    EditorGUILayout.LabelField("• 自动：本工具导出的 PSD 用 0x4D50 标记还原底图；外部 PSD 默认把最底层可见像素层作为底图（其余层保留）。\n• 全部作为图层：不设底图（透明底），所有层（含原最底层）都出现在图层列表。\n• 最底层作底图：忽略标记，强制把最底层像素图层提为底图。", EditorStyles.wordWrappedMiniLabel);
                }
                else
                {
                    EditorGUILayout.HelpBox(_existingHasBase
                        ? "当前文档已有底图：按规则全部作为图层叠加，底图保持不变（不做底图替换）。"
                        : "当前文档没有底图：PSD 全部作为图层叠加，画布尺寸保持当前文档不变。", MessageType.Info);
                }

                // 强制栅格化清单
                int forcedCount = _preview.ForcedRasterizations != null ? _preview.ForcedRasterizations.Count : 0;
                EditorGUILayout.Space(6f);
                EditorGUILayout.LabelField("需要强制栅格化 / 烘焙的图层（" + forcedCount + "）", EditorStyles.boldLabel);
                if (forcedCount == 0)
                {
                    EditorGUILayout.LabelField("无：全部图层可直接以像素层读取/保留。", EditorStyles.wordWrappedMiniLabel);
                }
                else
                {
                    EditorGUILayout.LabelField("以下图层会从文字/形状/智能对象/调整层/填充/效果等转为像素层（保留层名、顺序、显隐、不透明度、混合；不合并多图层）；继续导入即确认。", EditorStyles.wordWrappedMiniLabel);
                    _forcedScroll = EditorGUILayout.BeginScrollView(_forcedScroll, GUILayout.Height(170f));
                    int shown = 0;
                    for (int i = 0; i < forcedCount && shown < 400; i++)
                    {
                        ForcedRasterNote n = _preview.ForcedRasterizations[i];
                        if (n == null) continue;
                        string kind = string.IsNullOrEmpty(n.Kind) ? "" : ("[" + n.Kind + "] ");
                        string reason = string.IsNullOrEmpty(n.Reason) ? "" : (" — " + n.Reason);
                        EditorGUILayout.LabelField("• " + kind + (string.IsNullOrEmpty(n.LayerName) ? "（未命名）" : n.LayerName) + reason, EditorStyles.wordWrappedMiniLabel);
                        shown++;
                    }
                    if (forcedCount > shown)
                        EditorGUILayout.LabelField("… 其余 " + (forcedCount - shown) + " 项略（详见导入日志）", EditorStyles.miniLabel);
                    EditorGUILayout.EndScrollView();
                }

                int warnCount = _preview.Warnings != null ? _preview.Warnings.Count : 0;
                if (warnCount > 0)
                {
                    EditorGUILayout.Space(4f);
                    EditorGUILayout.LabelField("解析/保真警告（" + warnCount + "）", EditorStyles.boldLabel);
                    int maxW = Mathf.Min(warnCount, 12);
                    for (int i = 0; i < maxW; i++) EditorGUILayout.LabelField("• " + _preview.Warnings[i], EditorStyles.wordWrappedMiniLabel);
                    if (warnCount > maxW) EditorGUILayout.LabelField("… 其余 " + (warnCount - maxW) + " 条警告略（已写入控制台/导入状态）", EditorStyles.miniLabel);
                }

                if (!string.IsNullOrEmpty(_error))
                {
                    EditorGUILayout.Space(4f);
                    EditorGUILayout.HelpBox(_error, MessageType.Error);
                }

                EditorGUILayout.Space(8f);
                using (new EditorGUI.DisabledScope(_busy))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button(_busy ? "正在导入…" : "继续导入", GUILayout.Height(32f)))
                        {
                            DoImport();
                        }
                        if (GUILayout.Button("取消", GUILayout.Width(80f), GUILayout.Height(32f)))
                        {
                            Close();
                        }
                    }
                }
                EditorGUILayout.LabelField("提示：导入大 PSD 时会显示可取消的进度条；失败/取消不会改动当前文档。", EditorStyles.wordWrappedMiniLabel);
                EditorGUILayout.Space(8f);
            }
        }

        private void DoImport()
        {
            if (_owner == null || _preview == null || _busy) return;
            _busy = true;
            _error = "";
            string err;
            bool ok = false;
            try
            {
                ok = _owner.ApplyPsdImport(_absPath, _bytes, _fileName, _basePolicy, _preview, _previewPolicy, out err);
            }
            catch (Exception ex)
            {
                err = ex.Message;
            }
            _busy = false;
            if (ok)
            {
                Close();
                if (_owner != null) _owner.Repaint();
            }
            else
            {
                _error = string.IsNullOrEmpty(err) ? "PSD 导入失败。" : err;
                Repaint();
            }
        }
    }
}
