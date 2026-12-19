using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Yuwanovo.MaskPainter
{
    // v0.11.0：实时场景渲染预览。
    // 把当前可见图层的合成结果（原图+彩色叠加 / 仅黑白蒙版 / 原图+半透明叠加）实时写入一张预览贴图，
    // 再把它套到场景中「引用当前贴图的材质副本」上：只改 Renderer 当前使用的材质副本（Material clone + 预览贴图），
    // 不改原材质资产、不改原贴图；关闭预览/切图/保存场景/进入播放/关闭窗口时恢复 Renderer 原材质并销毁临时对象。
    public sealed partial class RealTimeMaskPainterWindow
    {
        private sealed class RealtimeMaterialOverride
        {
            public Renderer renderer;
            public Material[] originalMaterials;
            public Material[] previewMaterials;
            public readonly List<Material> clones = new List<Material>();
        }

        private const int RealtimePreviewMaxDim = 1024;

        private static readonly string[] RealtimePreviewModeNames = { "原图 + 彩色叠加", "仅黑白蒙版", "原图 + 半透明叠加" };

        private bool _realtimePreviewEnabled = true;
        private int _realtimePreviewMode; // 0=原图+彩色叠加 1=仅黑白蒙版 2=原图+半透明叠加
        private Texture2D _realtimePreviewTexture;
        private Color32[] _realtimePreviewPixels;
        private int _realtimePreviewW;
        private int _realtimePreviewH;
        private readonly List<RealtimeMaterialOverride> _realtimeOverrides = new List<RealtimeMaterialOverride>();
        private int _realtimeMatchedSlots;
        private int _realtimeMatchedRenderers;
        private int _realtimeMatchedProps;
        private bool _realtimeHooksRegistered;
        private bool _realtimeReapplyAfterSaveOrScene;
        private bool _realtimePendingUpdate;
        private double _realtimeLastUpdateTime = -10.0;

        // ------------------------------------------------------------
        // 生命周期 / 场景事件
        // ------------------------------------------------------------

        private void RegisterRealtimePreviewHooks()
        {
            if (_realtimeHooksRegistered) return;
            EditorSceneManager.sceneSaving += OnRealtimeSceneSaving;
            EditorSceneManager.sceneSaved += OnRealtimeSceneSaved;
            EditorSceneManager.sceneOpened += OnRealtimeSceneOpened;
            EditorSceneManager.sceneClosed += OnRealtimeSceneClosed;
            EditorApplication.playModeStateChanged += OnRealtimePlayModeChanged;
            _realtimeHooksRegistered = true;
        }

        private void UnregisterRealtimePreviewHooks()
        {
            if (!_realtimeHooksRegistered) return;
            EditorSceneManager.sceneSaving -= OnRealtimeSceneSaving;
            EditorSceneManager.sceneSaved -= OnRealtimeSceneSaved;
            EditorSceneManager.sceneOpened -= OnRealtimeSceneOpened;
            EditorSceneManager.sceneClosed -= OnRealtimeSceneClosed;
            EditorApplication.playModeStateChanged -= OnRealtimePlayModeChanged;
            _realtimeHooksRegistered = false;
        }

        private void OnRealtimeSceneSaving(Scene scene, string path)
        {
            // 保存前恢复原材质，避免把临时材质/预览贴图写进场景。
            if (_realtimeOverrides.Count > 0 || _realtimePreviewTexture != null)
            {
                _realtimeReapplyAfterSaveOrScene = _realtimePreviewEnabled && _targetTexture != null;
                RestoreRealtimePreview(false);
            }
        }

        private void OnRealtimeSceneSaved(Scene scene)
        {
            if (!_realtimeReapplyAfterSaveOrScene) return;
            _realtimeReapplyAfterSaveOrScene = false;
            ApplyRealtimePreviewIfNeeded();
        }

        private void OnRealtimeSceneOpened(Scene scene, OpenSceneMode mode)
        {
            RestoreRealtimePreview(false);
            if (_realtimePreviewEnabled && _targetTexture != null)
            {
                EditorApplication.delayCall += ReapplyRealtimePreviewDelayed;
            }
        }

        private void OnRealtimeSceneClosed(Scene scene)
        {
            RestoreRealtimePreview(false);
            if (_realtimePreviewEnabled && _targetTexture != null)
            {
                EditorApplication.delayCall += ReapplyRealtimePreviewDelayed;
            }
        }

        private void ReapplyRealtimePreviewDelayed()
        {
            if (this == null || !_realtimePreviewEnabled || _targetTexture == null) return;
            ApplyRealtimePreviewIfNeeded();
            Repaint();
        }

        private void OnRealtimePlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode)
            {
                RestoreRealtimePreview(false);
            }
            else if (state == PlayModeStateChange.EnteredEditMode)
            {
                if (_realtimePreviewEnabled && _targetTexture != null) ApplyRealtimePreviewIfNeeded();
            }
        }

        // ------------------------------------------------------------
        // 预览贴图生成
        // ------------------------------------------------------------

        private void EnsureRealtimePreviewTexture()
        {
            if (_targetTexture == null || _maskW <= 0 || _maskH <= 0) return;
            float scale = Mathf.Min(1f, RealtimePreviewMaxDim / (float)Mathf.Max(_maskW, _maskH));
            int pw = Mathf.Max(1, Mathf.RoundToInt(_maskW * scale));
            int ph = Mathf.Max(1, Mathf.RoundToInt(_maskH * scale));
            if (_realtimePreviewTexture != null && _realtimePreviewW == pw && _realtimePreviewH == ph) return;
            if (_realtimePreviewTexture != null)
            {
                DestroyImmediate(_realtimePreviewTexture);
                _realtimePreviewTexture = null;
            }
            _realtimePreviewTexture = new Texture2D(pw, ph, TextureFormat.RGBA32, false, false);
            _realtimePreviewTexture.hideFlags = HideFlags.HideAndDontSave;
            _realtimePreviewTexture.name = "MaskPainter_RealtimePreview";
            _realtimePreviewTexture.wrapMode = _targetTexture.wrapMode;
            _realtimePreviewTexture.filterMode = _targetTexture.filterMode;
            _realtimePreviewTexture.anisoLevel = _targetTexture.anisoLevel;
            _realtimePreviewW = pw;
            _realtimePreviewH = ph;
            _realtimePreviewPixels = new Color32[pw * ph];
        }

        private void UpdateRealtimePreviewTexture(bool force = false)
        {
            if (!_realtimePreviewEnabled || _targetTexture == null || _realtimePreviewTexture == null || _realtimeOverrides.Count == 0 || !HasValidMaskData()) return;
            double now = EditorApplication.timeSinceStartup;
            // 连续笔画期间轻微节流，避免每次鼠标移动都重算整张预览贴图；松手/其它操作会立即刷新。
            if (!force && _strokeActive && now - _realtimeLastUpdateTime < 0.04)
            {
                _realtimePendingUpdate = true;
                return;
            }
            _realtimePendingUpdate = false;
            _realtimeLastUpdateTime = now;
            EnsureBasePixels();
            if (_basePixels == null || _basePixels.Length != _maskW * _maskH) return;
            int pw = _realtimePreviewW;
            int ph = _realtimePreviewH;
            if (pw <= 0 || ph <= 0) return;
            if (_realtimePreviewPixels == null || _realtimePreviewPixels.Length != pw * ph) _realtimePreviewPixels = new Color32[pw * ph];
            List<MaskLayerNode> visible = GetVisibleLayersBottomToTop(_transformActive);
            int mode = _realtimePreviewMode;
            float overlayOpacity = Mathf.Clamp01(_overlayOpacity);
            bool gpuDone = false;
            if (GpuPreferFor(visible.Count, pw, ph))
            {
                Color32[] gpu;
                bool includeBase = mode != 1;
                float gpuScale = mode == 2 ? overlayOpacity : 1f;
                if (TryComposeVisibleGpu(0, 0, _maskW, _maskH, pw, ph, includeBase, gpuScale, out gpu, _transformActive))
                {
                    for (int py = 0; py < ph; py++)
                    {
                        int row = py * pw;
                        for (int px = 0; px < pw; px++)
                        {
                            Color32 c = gpu[row + px];
                            if (mode == 1) c = GrayFromStraightPremul(c);
                            _realtimePreviewPixels[row + px] = c;
                        }
                    }
                    gpuDone = true;
                }
            }
            if (!gpuDone)
            for (int py = 0; py < ph; py++)
            {
                int sy = Mathf.Min(_maskH - 1, (int)((py + 0.5f) * _maskH / ph));
                int srcRow = sy * _maskW;
                int row = py * pw;
                for (int px = 0; px < pw; px++)
                {
                    int sx = Mathf.Min(_maskW - 1, (int)((px + 0.5f) * _maskW / pw));
                    int idx = srcRow + sx;
                    Color32 baseC = _basePixels[idx];
                    float pr, pg, pb, pa;
                    Color32 o;
                    if (mode == 1)
                    {
                        CompositeLayersAt(visible, sx, sy, out pr, out pg, out pb, out pa);
                        // 仅黑白蒙版：与黑白导出一致（叠黑底取亮度），输出不透明灰度，便于作为遮罩贴图槽直接预览。
                        float gray = Mathf.Clamp01(0.299f * pr + 0.587f * pg + 0.114f * pb);
                        byte g = (byte)Mathf.RoundToInt(gray * 255f);
                        o = new Color32(g, g, g, 255);
                    }
                    else
                    {
                        // 把当前可见图层（含混合模式/不透明度）按 source-over 叠到底图上；mode 2 再用“半透明叠加”比例缩放图层覆盖度。
                        float layerScale = mode == 2 ? overlayOpacity : 1f;
                        CompositeOverBaseAt(visible, sx, sy, baseC, out pr, out pg, out pb, out pa, layerScale);
                        byte r, g, b, a;
                        MaskBlend.ToStraightBytes(pr, pg, pb, pa, out r, out g, out b, out a);
                        o = new Color32(r, g, b, a);
                    }
                    _realtimePreviewPixels[row + px] = o;
                }
            }
            _realtimePreviewTexture.SetPixels32(_realtimePreviewPixels);
            _realtimePreviewTexture.Apply(false);
            try { SceneView.RepaintAll(); } catch { }
        }

        // ------------------------------------------------------------
        // 材质匹配 / 应用 / 恢复
        // ------------------------------------------------------------

        private bool TextureMatchesRealtimeTarget(Texture tex, string targetPath)
        {
            if (tex == null) return false;
            if (tex == _targetTexture) return true;
            if (string.IsNullOrEmpty(targetPath)) return false;
            string p = AssetDatabase.GetAssetPath(tex);
            return !string.IsNullOrEmpty(p) && p == targetPath;
        }

        private void ApplyRealtimePreviewIfNeeded()
        {
            if (!_realtimePreviewEnabled || _targetTexture == null || !HasValidMaskData())
            {
                RestoreRealtimePreview(false);
                return;
            }
            RestoreRealtimePreview(false);
            EnsureBasePixels();
            if (_basePixels == null)
            {
                _realtimeMatchedSlots = 0;
                _realtimeMatchedRenderers = 0;
                _realtimeMatchedProps = 0;
                return;
            }
            EnsureRealtimePreviewTexture();
            if (_realtimePreviewTexture == null) return;
            string targetPath = AssetDatabase.GetAssetPath(_targetTexture);
            Scene scene = SceneManager.GetActiveScene();
            if (scene.IsValid())
            {
                GameObject[] roots = scene.GetRootGameObjects();
                for (int r = 0; r < roots.Length; r++)
                {
                    GameObject root = roots[r];
                    if (root == null) continue;
                    Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
                    for (int ri = 0; ri < renderers.Length; ri++)
                    {
                        Renderer renderer = renderers[ri];
                        if (renderer == null) continue;
                        Material[] mats = renderer.sharedMaterials;
                        if (mats == null || mats.Length == 0) continue;
                        Material[] newMats = null;
                        var owned = new List<Material>();
                        int matchedInRenderer = 0;
                        for (int i = 0; i < mats.Length; i++)
                        {
                            Material mat = mats[i];
                            if (mat == null) continue;
                            string[] props = mat.GetTexturePropertyNames();
                            List<string> matched = null;
                            for (int pi = 0; pi < props.Length; pi++)
                            {
                                if (TextureMatchesRealtimeTarget(mat.GetTexture(props[pi]), targetPath))
                                {
                                    if (matched == null) matched = new List<string>();
                                    matched.Add(props[pi]);
                                }
                            }
                            if (matched == null) continue;
                            Material clone = new Material(mat);
                            clone.hideFlags = HideFlags.HideAndDontSave;
                            clone.name = mat.name + " (MaskPreview)";
                            for (int mi = 0; mi < matched.Count; mi++) clone.SetTexture(matched[mi], _realtimePreviewTexture);
                            if (newMats == null) newMats = (Material[])mats.Clone();
                            newMats[i] = clone;
                            owned.Add(clone);
                            matchedInRenderer += matched.Count;
                        }
                        if (newMats == null || owned.Count == 0) continue;
                        var ov = new RealtimeMaterialOverride
                        {
                            renderer = renderer,
                            originalMaterials = (Material[])mats.Clone(),
                            previewMaterials = newMats
                        };
                        ov.clones.AddRange(owned);
                        _realtimeOverrides.Add(ov);
                        renderer.sharedMaterials = newMats;
                        _realtimeMatchedSlots += owned.Count;
                        _realtimeMatchedProps += matchedInRenderer;
                        _realtimeMatchedRenderers++;
                    }
                }
            }
            UpdateRealtimePreviewTexture(true);
        }

        private void RestoreRealtimePreview(bool repaintScene = true)
        {
            for (int i = 0; i < _realtimeOverrides.Count; i++)
            {
                RealtimeMaterialOverride ov = _realtimeOverrides[i];
                if (ov == null) continue;
                if (ov.renderer != null && ov.originalMaterials != null)
                {
                    try { ov.renderer.sharedMaterials = ov.originalMaterials; } catch { }
                }
                for (int c = 0; c < ov.clones.Count; c++)
                {
                    if (ov.clones[c] != null) DestroyImmediate(ov.clones[c]);
                }
            }
            _realtimeOverrides.Clear();
            _realtimeMatchedSlots = 0;
            _realtimeMatchedRenderers = 0;
            _realtimeMatchedProps = 0;
            _realtimePendingUpdate = false;
            if (_realtimePreviewTexture != null)
            {
                DestroyImmediate(_realtimePreviewTexture);
                _realtimePreviewTexture = null;
            }
            _realtimePreviewPixels = null;
            _realtimePreviewW = 0;
            _realtimePreviewH = 0;
            if (repaintScene)
            {
                try { SceneView.RepaintAll(); } catch { }
            }
        }

        private void FlushRealtimePreviewPending()
        {
            if (!_realtimePendingUpdate) return;
            if (_realtimePreviewEnabled && _targetTexture != null && _realtimeOverrides.Count > 0)
            {
                UpdateRealtimePreviewTexture(true);
            }
            else
            {
                _realtimePendingUpdate = false;
            }
        }

        // ------------------------------------------------------------
        // UI
        // ------------------------------------------------------------

        private string RealtimePreviewSummary()
        {
            if (!_realtimePreviewEnabled) return "";
            if (_realtimeMatchedSlots > 0)
            {
                return "；场景实时预览已应用 " + _realtimeMatchedSlots + " 个材质槽（" + _realtimeMatchedRenderers + " 个 Renderer）";
            }
            return "；场景实时预览未找到引用该贴图的场景材质";
        }

        private void SetRealtimePreviewEnabled(bool enabled)
        {
            if (_realtimePreviewEnabled == enabled) return;
            _realtimePreviewEnabled = enabled;
            if (enabled)
            {
                ApplyRealtimePreviewIfNeeded();
                if (_targetTexture != null && HasValidMaskData())
                {
                    if (_realtimeMatchedSlots > 0)
                        SetStatus("场景实时预览已开启：已应用 " + _realtimeMatchedSlots + " 个材质槽 / " + _realtimeMatchedRenderers + " 个 Renderer（" + RealtimePreviewModeNames[Mathf.Clamp(_realtimePreviewMode, 0, RealtimePreviewModeNames.Length - 1)] + "）；在 Scene 视图查看。", MessageType.Info);
                    else
                        SetStatus("场景实时预览已开启，但未找到引用当前贴图的场景材质（贴图可能在预制体/未加载场景中）。", MessageType.Warning);
                }
            }
            else
            {
                int slots = _realtimeMatchedSlots;
                RestoreRealtimePreview();
                SetStatus("场景实时预览已关闭：场景模型已恢复原始材质" + (slots > 0 ? "（恢复 " + slots + " 个材质槽）" : "") + "。", MessageType.Info);
            }
            Repaint();
        }

        private void SetRealtimePreviewMode(int mode)
        {
            mode = Mathf.Clamp(mode, 0, RealtimePreviewModeNames.Length - 1);
            if (_realtimePreviewMode == mode) return;
            _realtimePreviewMode = mode;
            if (_realtimePreviewEnabled && _realtimeOverrides.Count > 0) UpdateRealtimePreviewTexture(true);
            if (_targetTexture != null && HasValidMaskData())
            {
                SetStatus("场景预览内容：" + RealtimePreviewModeNames[mode] + (_realtimeMatchedSlots > 0 ? "（" + _realtimeMatchedSlots + " 个材质槽）" : "") + "。", MessageType.Info);
            }
            Repaint();
        }

        private void DrawRealtimePreviewOptions()
        {
            bool enabled = EditorGUILayout.ToggleLeft(new GUIContent("实时渲染到场景模型", "把当前图层合成结果实时应用到场景中引用当前贴图的材质副本；不改原材质/原贴图；关闭/切图/保存/进入播放/关窗时恢复。"), _realtimePreviewEnabled);
            if (enabled != _realtimePreviewEnabled) SetRealtimePreviewEnabled(enabled);
            if (!_realtimePreviewEnabled)
            {
                EditorGUILayout.LabelField("已关闭：场景模型显示原始材质。", EditorStyles.miniLabel);
                return;
            }
            int mode = EditorGUILayout.Popup("预览内容", _realtimePreviewMode, RealtimePreviewModeNames);
            if (mode != _realtimePreviewMode) SetRealtimePreviewMode(mode);
            if (_realtimeMatchedSlots > 0)
            {
                EditorGUILayout.LabelField("● 已应用 " + _realtimeMatchedSlots + " 个材质槽（" + _realtimeMatchedRenderers + " 个 Renderer / " + _realtimeMatchedProps + " 个贴图属性）", EditorStyles.miniLabel);
            }
            else
            {
                EditorGUILayout.LabelField("未找到引用当前贴图的场景材质；贴图可能只用于预制体或未加载场景。", EditorStyles.wordWrappedMiniLabel);
            }
            EditorGUILayout.LabelField("在 Scene 视图查看实时效果；预览贴图长边 ≤" + RealtimePreviewMaxDim + "。保存场景/切图/进入播放/关闭窗口时自动恢复原材质。", EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.LabelField("彩色叠加：图层按 source-over 叠到原图 RGBA 并更新 alpha；黑白：不透明灰度（黑=未绘制）；半透明：按左侧叠加比例。", EditorStyles.wordWrappedMiniLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("重新匹配材质并刷新", "场景里新增/更换了使用该贴图的模型后，点此重新检测并应用"), GUILayout.Height(22f)))
                {
                    ApplyRealtimePreviewIfNeeded();
                    if (_realtimeMatchedSlots > 0)
                        SetStatus("已重新匹配并刷新场景实时预览：" + _realtimeMatchedSlots + " 个材质槽 / " + _realtimeMatchedRenderers + " 个 Renderer。", MessageType.Info);
                    else
                        SetStatus("未找到引用当前贴图的场景材质。", MessageType.Warning);
                    Repaint();
                }
            }
        }
    }
}
