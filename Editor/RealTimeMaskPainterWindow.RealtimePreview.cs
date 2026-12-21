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
    // v0.12.2：画笔拖动期间画布/实时预览走脏区增量（CPU 区间重算 + 小区域上传），松手后短延迟全量 GPU 刷新；
    // 同时把增量预览像素映射改为与 GPU CanvasPixelCenter 完全一致的整数公式（消除缩放时 1 像素错位）。
    public sealed partial class RealTimeMaskPainterWindow
    {
        private sealed class RealtimeMaterialOverride
        {
            public Renderer renderer;
            public Material[] originalMaterials;
            public Material[] previewMaterials;
            public readonly List<Material> clones = new List<Material>();
        }

        private const int RealtimePreviewMaxDim = 4096;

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
        // v0.12.2：画笔拖动期间增量预览（画布 + 实时场景）+ 松手后短延迟全量 GPU 刷新（保证最终精确一致）。
        private bool _previewNeedsFullRefresh;
        private double _previewFullRefreshAt;
        private bool _realtimeIncrementalPending;
        private bool _realtimeDirtyValid;
        private int _realtimeDirtyX0, _realtimeDirtyY0, _realtimeDirtyX1, _realtimeDirtyY1;
        private Color32[] _previewSubPixels;
        private Color32[] _realtimeSubPixels;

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
                // v0.12.3：底图作为默认图层内容时，不再叠独立底图；“半透明叠加”模式也按图层原样显示，避免整图变暗。
                bool includeBase = mode != 1 && !_baseIsLayer;
                float gpuScale = mode == 2 ? (_baseIsLayer ? 1f : overlayOpacity) : 1f;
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
            {
                for (int py = 0; py < ph; py++)
                {
                    int sy = Mathf.Min(_maskH - 1, ((2 * py + 1) * _maskH) / (2 * ph));
                    int row = py * pw;
                    for (int px = 0; px < pw; px++)
                    {
                        int sx = Mathf.Min(_maskW - 1, ((2 * px + 1) * _maskW) / (2 * pw));
                        _realtimePreviewPixels[row + px] = ComputeRealtimePixelCpu(sx, sy, visible, mode, overlayOpacity);
                    }
                }
            }
            _realtimePreviewTexture.SetPixels32(_realtimePreviewPixels);
            _realtimePreviewTexture.Apply(false);
            _realtimePendingUpdate = false;
            _realtimeIncrementalPending = false;
            _realtimeDirtyValid = false;
            try { SceneView.RepaintAll(); } catch { }
        }

        /// <summary>单个实时预览像素的 CPU 合成（全量/增量共用；与 GPU 实时预览同公式）。</summary>
        private Color32 ComputeRealtimePixelCpu(int sx, int sy, List<MaskLayerNode> visible, int mode, float overlayOpacity)
        {
            Color32 baseC = _baseIsLayer ? new Color32(0, 0, 0, 0) : _basePixels[sy * _maskW + sx];
            float pr, pg, pb, pa;
            if (mode == 1)
            {
                CompositeLayersAt(visible, sx, sy, out pr, out pg, out pb, out pa);
                float gray = Mathf.Clamp01(0.299f * pr + 0.587f * pg + 0.114f * pb);
                byte gy = (byte)Mathf.RoundToInt(gray * 255f);
                return new Color32(gy, gy, gy, 255);
            }
            float layerScale = mode == 2 ? (_baseIsLayer ? 1f : overlayOpacity) : 1f;
            CompositeOverBaseAt(visible, sx, sy, baseC, out pr, out pg, out pb, out pa, layerScale);
            byte r, g, b, a;
            MaskBlend.ToStraightBytes(pr, pg, pb, pa, out r, out g, out b, out a);
            return new Color32(r, g, b, a);
        }

        // ------------------------------------------------------------
        // v0.12.2：画笔拖动期间增量预览（画布 + 实时场景）
        // 目的：快速滑动时每个鼠标事件不再做整张预览的 GPU 合成 + 整层贴图上传（2048² 约 40~60ms/事件），
        // 改为只重算笔触脏区对应的预览像素（CPU，量级 1~3ms），松手后约 40ms 再做一次全量 GPU 刷新以恢复精确一致。
        // ------------------------------------------------------------

        /// <summary>PaintAt 在笔触进行中调用：按本次笔段脏区增量更新画布预览与实时预览；不触发整层贴图上传。</summary>
        private void UpdateStrokePreviewIncremental(Vector2 uvA, Vector2 uvB, bool hasSegment)
        {
            if (_maskPreview == null || _previewPixels == null || _previewTexW <= 0 || _previewTexH <= 0 || _previewW <= 0 || _previewH <= 0 ||
                _previewPixels.Length != _previewTexW * _previewTexH || _transformActive)
            {
                UpdateMaskPreview();
                return;
            }
            float r = Mathf.Max(0.5f, _brush.radiusPixels) + 2.5f;
            float ax = uvA.x * _maskW, ay = uvA.y * _maskH;
            float bx = uvB.x * _maskW, by = uvB.y * _maskH;
            float mnx = hasSegment ? Mathf.Min(ax, bx) : bx;
            float mny = hasSegment ? Mathf.Min(ay, by) : by;
            float mxx = hasSegment ? Mathf.Max(ax, bx) : bx;
            float mxy = hasSegment ? Mathf.Max(ay, by) : by;
            int x0 = Mathf.Clamp(Mathf.FloorToInt(mnx - r), 0, _maskW);
            int y0 = Mathf.Clamp(Mathf.FloorToInt(mny - r), 0, _maskH);
            int x1 = Mathf.Clamp(Mathf.CeilToInt(mxx + r), 0, _maskW);
            int y1 = Mathf.Clamp(Mathf.CeilToInt(mxy + r), 0, _maskH);
            if (x0 >= x1 || y0 >= y1) return;

            int tw = _previewTexW, th = _previewTexH, bw = _previewW, bh = _previewH, minX = _previewMinX, minY = _previewMinY;
            // 画布脏区 → 预览像素范围（保守 ±1~2px；映射公式与 ComputePreviewPixelCpu 完全一致）
            int px0 = Mathf.Clamp(Mathf.FloorToInt((x0 - minX) * (float)tw / bw - 0.5f) - 1, 0, tw - 1);
            int px1 = Mathf.Clamp(Mathf.CeilToInt((x1 - minX) * (float)tw / bw - 0.5f) + 1, 0, tw);
            int py0 = Mathf.Clamp(Mathf.FloorToInt((y0 - minY) * (float)th / bh - 0.5f) - 1, 0, th - 1);
            int py1 = Mathf.Clamp(Mathf.CeilToInt((y1 - minY) * (float)th / bh - 0.5f) + 1, 0, th);
            if (px0 < px1 && py0 < py1)
            {
                RecomputePreviewPixelsRange(px0, py0, px1, py1);
                int sw = px1 - px0, sh = py1 - py0;
                if (_previewSubPixels == null || _previewSubPixels.Length < sw * sh) _previewSubPixels = new Color32[sw * sh];
                for (int row = 0; row < sh; row++)
                    System.Array.Copy(_previewPixels, (py0 + row) * tw + px0, _previewSubPixels, row * sw, sw);
                _maskPreview.SetPixels32(px0, py0, sw, sh, _previewSubPixels, 0);
                _maskPreview.Apply(false);
            }
            UpdateRealtimeIncremental(x0, y0, x1, y1);
            _previewNeedsFullRefresh = true;
            _previewFullRefreshAt = EditorApplication.timeSinceStartup + 0.045;
        }

        private void UpdateRealtimeIncremental(int x0, int y0, int x1, int y1)
        {
            if (!_realtimePreviewEnabled || _targetTexture == null || _realtimePreviewTexture == null || _realtimeOverrides.Count == 0 || !HasValidMaskData()) return;
            int pw = _realtimePreviewW, ph = _realtimePreviewH;
            if (pw <= 0 || ph <= 0 || _realtimePreviewPixels == null || _realtimePreviewPixels.Length != pw * ph)
            {
                // 首次尚无实时预览像素：做一次全量（仅一次），后续走增量。
                UpdateRealtimePreviewTexture(true);
                return;
            }
            if (_realtimeDirtyValid)
            {
                if (x0 < _realtimeDirtyX0) _realtimeDirtyX0 = x0;
                if (y0 < _realtimeDirtyY0) _realtimeDirtyY0 = y0;
                if (x1 > _realtimeDirtyX1) _realtimeDirtyX1 = x1;
                if (y1 > _realtimeDirtyY1) _realtimeDirtyY1 = y1;
            }
            else
            {
                _realtimeDirtyValid = true;
                _realtimeDirtyX0 = x0; _realtimeDirtyY0 = y0; _realtimeDirtyX1 = x1; _realtimeDirtyY1 = y1;
            }
            if (EditorApplication.timeSinceStartup - _realtimeLastUpdateTime < 0.05)
            {
                _realtimeIncrementalPending = true;
                _realtimePendingUpdate = true;
                return;
            }
            ApplyRealtimeIncrementalDirty();
        }

        /// <summary>把累计的实时预览脏区做 CPU 增量重算并只上传实时预览贴图（不重传图层大贴图）。</summary>
        private void ApplyRealtimeIncrementalDirty()
        {
            if (!_realtimeDirtyValid)
            {
                _realtimeIncrementalPending = false;
                _realtimePendingUpdate = false;
                return;
            }
            int x0 = _realtimeDirtyX0, y0 = _realtimeDirtyY0, x1 = _realtimeDirtyX1, y1 = _realtimeDirtyY1;
            _realtimeDirtyValid = false;
            _realtimeIncrementalPending = false;
            _realtimePendingUpdate = false;
            if (!_realtimePreviewEnabled || _targetTexture == null || _realtimePreviewTexture == null || _realtimeOverrides.Count == 0 || !HasValidMaskData()) return;
            int pw = _realtimePreviewW, ph = _realtimePreviewH, W = _maskW, H = _maskH;
            if (pw <= 0 || ph <= 0 || _realtimePreviewPixels == null || _realtimePreviewPixels.Length != pw * ph)
            {
                UpdateRealtimePreviewTexture(true);
                return;
            }
            x0 = Mathf.Clamp(x0, 0, W); y0 = Mathf.Clamp(y0, 0, H);
            x1 = Mathf.Clamp(x1, 0, W); y1 = Mathf.Clamp(y1, 0, H);
            if (x0 >= x1 || y0 >= y1) return;
            EnsureBasePixels();
            if (_basePixels == null || _basePixels.Length != W * H) return;
            List<MaskLayerNode> visible = GetVisibleLayersBottomToTop(false);
            int mode = _realtimePreviewMode;
            float overlay = Mathf.Clamp01(_overlayOpacity);
            int px0 = Mathf.Clamp(Mathf.FloorToInt(x0 * (float)pw / W - 0.5f) - 1, 0, pw - 1);
            int px1 = Mathf.Clamp(Mathf.CeilToInt(x1 * (float)pw / W - 0.5f) + 1, 0, pw);
            int py0 = Mathf.Clamp(Mathf.FloorToInt(y0 * (float)ph / H - 0.5f) - 1, 0, ph - 1);
            int py1 = Mathf.Clamp(Mathf.CeilToInt(y1 * (float)ph / H - 0.5f) + 1, 0, ph);
            for (int py = py0; py < py1; py++)
            {
                int sy = Mathf.Min(H - 1, ((2 * py + 1) * H) / (2 * ph));
                if (sy < y0 || sy >= y1) continue;
                int row = py * pw;
                for (int px = px0; px < px1; px++)
                {
                    int sx = Mathf.Min(W - 1, ((2 * px + 1) * W) / (2 * pw));
                    if (sx < x0 || sx >= x1) continue;
                    _realtimePreviewPixels[row + px] = ComputeRealtimePixelCpu(sx, sy, visible, mode, overlay);
                }
            }
            int rsw = px1 - px0, rsh = py1 - py0;
            if (rsw > 0 && rsh > 0)
            {
                if (_realtimeSubPixels == null || _realtimeSubPixels.Length < rsw * rsh) _realtimeSubPixels = new Color32[rsw * rsh];
                for (int row = 0; row < rsh; row++)
                    System.Array.Copy(_realtimePreviewPixels, (py0 + row) * pw + px0, _realtimeSubPixels, row * rsw, rsw);
                _realtimePreviewTexture.SetPixels32(px0, py0, rsw, rsh, _realtimeSubPixels, 0);
            }
            _realtimePreviewTexture.Apply(false);
            _realtimeLastUpdateTime = EditorApplication.timeSinceStartup;
            try { SceneView.RepaintAll(); } catch { }
        }

        /// <summary>鼠标松开（画笔/橡皮擦）：先落地尚未应用的实时预览脏区，再安排短延迟全量 GPU 刷新（画布+实时）。</summary>
        private void OnStrokeEnded()
        {
            if (_strokeActive) return;
            ApplyRealtimeIncrementalDirty();
            _realtimePendingUpdate = false;
            _realtimeIncrementalPending = false;
            _previewNeedsFullRefresh = true;
            _previewFullRefreshAt = EditorApplication.timeSinceStartup + 0.04;
        }

        /// <summary>OnEditorUpdate 中调用：处理松手后的延迟全量刷新与实时预览待刷新（拖动中增量节流）。</summary>
        private void OnEditorUpdatePreviewTick()
        {
            double now = EditorApplication.timeSinceStartup;
            if (!_strokeActive && _previewNeedsFullRefresh && now >= _previewFullRefreshAt)
            {
                UpdateMaskPreview();
                return;
            }
            FlushRealtimePreviewPending();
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
            _realtimeIncrementalPending = false;
            _realtimeDirtyValid = false;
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
            if (!_realtimePendingUpdate && !_realtimeIncrementalPending) return;
            if (_strokeActive)
            {
                if (_realtimeIncrementalPending)
                {
                    // 拖动期间：增量脏区按 50ms 节流落地（不再每个 editor tick 全量重算实时预览）。
                    if (EditorApplication.timeSinceStartup - _realtimeLastUpdateTime >= 0.05) ApplyRealtimeIncrementalDirty();
                    return;
                }
                if (EditorApplication.timeSinceStartup - _realtimeLastUpdateTime < 0.05) return;
                if (_realtimePreviewEnabled && _targetTexture != null && _realtimeOverrides.Count > 0) UpdateRealtimePreviewTexture(true);
                else _realtimePendingUpdate = false;
                return;
            }
            if (_previewNeedsFullRefresh)
            {
                // 松手后的全量刷新会同时处理画布与实时预览，避免重复全量合成。
                _realtimePendingUpdate = false;
                _realtimeIncrementalPending = false;
                _realtimeDirtyValid = false;
                return;
            }
            if (_realtimePreviewEnabled && _targetTexture != null && _realtimeOverrides.Count > 0)
            {
                UpdateRealtimePreviewTexture(true);
            }
            else
            {
                _realtimePendingUpdate = false;
                _realtimeIncrementalPending = false;
                _realtimeDirtyValid = false;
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
            if (HasValidMaskData()) _dirty = true; // v0.12.5：预览开关随工程/恢复点保存（realtimeEnabled）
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
            if (HasValidMaskData()) _dirty = true; // v0.12.5：预览内容随工程/恢复点保存（realtimeMode）
            if (_realtimePreviewEnabled && _realtimeOverrides.Count > 0) UpdateRealtimePreviewTexture(true);
            if (_targetTexture != null && HasValidMaskData())
            {
                SetStatus("场景预览内容：" + RealtimePreviewModeNames[mode] + (_realtimeMatchedSlots > 0 ? "（" + _realtimeMatchedSlots + " 个材质槽）" : "") + "。", MessageType.Info);
            }
            Repaint();
        }

        private void DrawRealtimePreviewOptions()
        {
            // v0.12.5：精简实时预览 UI（方案一）——开关+刷新一行、预览内容一行、状态一行；详细说明收进 tooltip，不再占多行。
            using (new EditorGUILayout.HorizontalScope())
            {
                bool enabled = EditorGUILayout.ToggleLeft(new GUIContent("实时预览", "实时渲染到场景模型：把当前图层合成结果应用到场景中引用当前贴图的材质副本；不改原材质/原贴图；关闭/切图/保存/进入播放/关闭窗口时自动恢复；预览贴图长边 ≤" + RealtimePreviewMaxDim + "。"), _realtimePreviewEnabled);
                if (enabled != _realtimePreviewEnabled) SetRealtimePreviewEnabled(enabled);
                if (GUILayout.Button(new GUIContent("刷新", "场景里新增/更换了使用该贴图的模型后，重新检测并应用实时预览"), GUILayout.Width(42f), GUILayout.Height(18f)))
                {
                    ApplyRealtimePreviewIfNeeded();
                    if (_realtimeMatchedSlots > 0)
                        SetStatus("已重新匹配并刷新场景实时预览：" + _realtimeMatchedSlots + " 个材质槽 / " + _realtimeMatchedRenderers + " 个 Renderer。", MessageType.Info);
                    else
                        SetStatus("未找到引用当前贴图的场景材质。", MessageType.Warning);
                    Repaint();
                }
            }
            if (!_realtimePreviewEnabled)
            {
                EditorGUILayout.LabelField("已关闭（场景显示原始材质）", EditorStyles.miniLabel);
                return;
            }
            int mode = EditorGUILayout.Popup(new GUIContent("预览内容", "彩色叠加：图层按 source-over 合成（默认底图层=所选贴图时原图就在图层中）；仅黑白蒙版：不透明灰度（含底图层内容）；半透明叠加：按左侧叠加比例。"), _realtimePreviewMode, RealtimePreviewModeNames);
            if (mode != _realtimePreviewMode) SetRealtimePreviewMode(mode);
            if (_realtimeMatchedSlots > 0)
            {
                EditorGUILayout.LabelField(new GUIContent("● " + _realtimeMatchedSlots + " 槽 · " + _realtimeMatchedRenderers + "R · " + _realtimeMatchedProps + " 属性（Scene 查看）", "在 Scene 视图查看实时效果；保存场景/切图/进入播放/关闭窗口时自动恢复原材质。"), EditorStyles.miniLabel);
            }
            else
            {
                EditorGUILayout.LabelField("未匹配到场景材质（可能在预制体/未加载场景）", EditorStyles.miniLabel);
            }
        }
    }
}
