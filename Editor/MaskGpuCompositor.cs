using System;
using System.Collections.Generic;
using UnityEngine;

namespace Yuwanovo.MaskPainter
{
    /// <summary>GPU 合成输入层（画布坐标、左下原点；pixels 行 0=底部；straight RGBA）。</summary>
    public sealed class MaskGpuLayer
    {
        public int id;
        public Color32[] pixels;
        public int x;
        public int y;
        public int w;
        public int h;
        public int opacity = 255;
        public int fill = 255;
        public string blend = MaskBlend.Normal;
        public int version;
        // v0.12.1：变换中的实时预览——按目标中心/尺寸/角度把源层逆采样后参与合成（与 Confirm 重采样同公式）。
        public bool useTransform;
        public float tfCenterX, tfCenterY, tfW, tfH, tfAngle;
    }

    /// <summary>
    /// v0.12.0 GPU 合成器（Hidden/MaskPainterCompose；Editor-only；线性 RT 原始字节运算以对齐 CPU 参考实现）。
    /// 负责：按 bounds 叠放层 + 底图、分离型混合模式 + 不透明度（与 MaskBlend 同公式）。
    /// 非分离型混合（hue/sat/color/luminosity/darker/lighter color）、dissolve、pass 会返回不支持，由调用方回退 CPU。
    /// 任何异常/Shader 不可用/设备不支持 → 返回 false，调用方回退 CPU；不抛异常。
    /// </summary>
    public static class MaskGpuCompositor
    {
        private sealed class LayerTexCache
        {
            public Texture2D tex;
            public int version;
            public int w;
            public int h;
            public Color32[] refPixels;
        }

        private static Shader _shader;
        private static Material _material;
        private static bool _initTried;
        private static bool _available;
        private static int _failCount;
        private static readonly Dictionary<int, LayerTexCache> _layerTextures = new Dictionary<int, LayerTexCache>();
        private static Texture2D _baseTexture;
        private static Color32[] _baseRef;
        private static int _baseW;
        private static int _baseH;

        public static bool ForceCpuForTest;
        public static string LastError = "";
        public static string LastStatus = "";
        public static int LastLayerCount;
        public static int LastOutWidth;
        public static int LastOutHeight;

        private static int _IdMainTex, _IdBackdrop, _IdOutSize, _IdOutRes, _IdBBoxOrigin, _IdCanvasSize, _IdLayerOrigin, _IdLayerSize, _IdOpacity, _IdBlend;
        private static int _IdSrcSize, _IdTfCenter, _IdTfSize, _IdTfAngle;
        private static int _IdUseTransform;

        private static void EnsureInit()
        {
            if (_initTried) return;
            _initTried = true;
            try
            {
                if (ForceCpuForTest) { _available = false; LastError = "ForceCpuForTest"; return; }
                if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                {
                    _available = false;
                    LastError = "无图形设备";
                    return;
                }
                if (SystemInfo.graphicsShaderLevel < 30)
                {
                    _available = false;
                    LastError = "Shader Model < 3.0";
                    return;
                }
                _shader = Shader.Find("Hidden/MaskPainterCompose");
                if (_shader == null)
                {
                    _available = false;
                    LastError = "未找到 Shader Hidden/MaskPainterCompose（请确认 Shaders/MaskPainterCompose.shader 已随插件导入）";
                    return;
                }
                if (!_shader.isSupported)
                {
                    _available = false;
                    LastError = "Shader 不被当前图形 API 支持";
                    return;
                }
                _material = new Material(_shader);
                _material.hideFlags = HideFlags.HideAndDontSave;
                _IdMainTex = Shader.PropertyToID("_MainTex");
                _IdBackdrop = Shader.PropertyToID("_Backdrop");
                _IdOutSize = Shader.PropertyToID("_OutSize");
                _IdOutRes = Shader.PropertyToID("_OutRes");
                _IdBBoxOrigin = Shader.PropertyToID("_BBoxOrigin");
                _IdCanvasSize = Shader.PropertyToID("_CanvasSize");
                _IdLayerOrigin = Shader.PropertyToID("_LayerOrigin");
                _IdLayerSize = Shader.PropertyToID("_LayerSize");
                _IdOpacity = Shader.PropertyToID("_Opacity");
                _IdBlend = Shader.PropertyToID("_Blend");
                _IdSrcSize = Shader.PropertyToID("_SrcSize");
                _IdTfCenter = Shader.PropertyToID("_TfCenter");
                _IdTfSize = Shader.PropertyToID("_TfSize");
                _IdTfAngle = Shader.PropertyToID("_TfAngle");
                _IdUseTransform = Shader.PropertyToID("_UseTransform");
                _available = true;
                LastError = "";
            }
            catch (Exception ex)
            {
                _available = false;
                LastError = ex.Message;
            }
        }

        public static bool IsAvailable
        {
            get
            {
                if (ForceCpuForTest) return false;
                EnsureInit();
                return _available && _failCount < 3;
            }
        }

        public static string UnavailableReason
        {
            get
            {
                EnsureInit();
                if (ForceCpuForTest) return "ForceCpuForTest";
                if (_failCount >= 3) return "GPU 连续失败已回退：" + LastError;
                return _available ? "" : LastError;
            }
        }

        /// <summary>GPU 支持的分离型混合模式 → shader id；不支持（非分离/dissolve/pass）返回 -1。</summary>
        public static int BlendId(string key)
        {
            switch (MaskBlend.NormalizeKey(key))
            {
                case MaskBlend.Normal: return 0;
                case MaskBlend.Multiply: return 1;
                case MaskBlend.Screen: return 2;
                case MaskBlend.Overlay: return 3;
                case MaskBlend.Darken: return 4;
                case MaskBlend.Lighten: return 5;
                case MaskBlend.ColorDodge: return 6;
                case MaskBlend.ColorBurn: return 7;
                case MaskBlend.HardLight: return 8;
                case MaskBlend.SoftLight: return 9;
                case MaskBlend.Difference: return 10;
                case MaskBlend.Exclusion: return 11;
                case MaskBlend.LinearDodge: return 12;
                case MaskBlend.LinearBurn: return 13;
                case MaskBlend.LinearLight: return 14;
                case MaskBlend.VividLight: return 15;
                case MaskBlend.PinLight: return 16;
                case MaskBlend.HardMix: return 17;
                case MaskBlend.Subtract: return 18;
                case MaskBlend.Divide: return 19;
                default: return -1;
            }
        }

        public static bool SupportsBlend(string key)
        {
            return BlendId(key) >= 0;
        }

        public static void ResetCache()
        {
            foreach (var kv in _layerTextures)
            {
                if (kv.Value != null && kv.Value.tex != null) UnityEngine.Object.DestroyImmediate(kv.Value.tex);
            }
            _layerTextures.Clear();
            if (_baseTexture != null) { UnityEngine.Object.DestroyImmediate(_baseTexture); _baseTexture = null; }
            _baseRef = null;
            _baseW = _baseH = 0;
        }

        public static void Dispose()
        {
            ResetCache();
            if (_material != null) { UnityEngine.Object.DestroyImmediate(_material); _material = null; }
            _shader = null;
            _initTried = false;
            _available = false;
            _failCount = 0;
        }

        /// <summary>
        /// GPU 自由变换重采样：把 src（ow×oh）按中心/宽高/角度映射到目标包围盒 (nx,ny,nw,nh)，双线性 + alpha 预乘加权，输出 straight RGBA（行 0=底部）。
        /// 与 MaskPainterWindow.Transform 的 CPU SampleFlatBilinear 同公式；失败返回 false（调用方回退 CPU）。
        /// </summary>
        public static bool ResampleTransform(Color32[] src, int ow, int oh, int nx, int ny, int nw, int nh,
            float centerX, float centerY, float targetW, float targetH, float angleDeg,
            out Color32[] result, out string error)
        {
            result = null;
            error = "";
            if (!IsAvailable) { error = string.IsNullOrEmpty(UnavailableReason) ? "GPU 不可用" : UnavailableReason; return false; }
            if (src == null || ow <= 0 || oh <= 0 || src.Length != ow * oh || nw <= 0 || nh <= 0 || nw > 16384 || nh > 16384 || (long)nw * nh > 120000000L)
            {
                error = "变换参数/尺寸无效";
                return false;
            }
            Texture2D srcTex = null;
            RenderTexture rt = null;
            try
            {
                Material mat = _material;
                srcTex = CreateLinearTexture(ow, oh, src);
                rt = RenderTexture.GetTemporary(nw, nh, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
                rt.filterMode = FilterMode.Point;
                rt.wrapMode = TextureWrapMode.Clamp;
                mat.SetVector(_IdOutRes, new Vector4(nw, nh, 0f, 0f));
                mat.SetVector(_IdOutSize, new Vector4(nw, nh, 0f, 0f));
                mat.SetVector(_IdBBoxOrigin, new Vector4(nx, ny, 0f, 0f));
                mat.SetVector(_IdSrcSize, new Vector4(ow, oh, 0f, 0f));
                mat.SetVector(_IdTfCenter, new Vector4(centerX, centerY, 0f, 0f));
                mat.SetVector(_IdTfSize, new Vector4(targetW, targetH, 0f, 0f));
                mat.SetFloat(_IdTfAngle, angleDeg * Mathf.Deg2Rad);
                Graphics.Blit(srcTex, rt, mat, 3);
                var readTex = new Texture2D(nw, nh, TextureFormat.RGBA32, false, true);
                readTex.hideFlags = HideFlags.HideAndDontSave;
                try
                {
                    RenderTexture prev = RenderTexture.active;
                    RenderTexture.active = rt;
                    readTex.ReadPixels(new Rect(0, 0, nw, nh), 0, 0, false);
                    readTex.Apply(false, false);
                    RenderTexture.active = prev;
                    result = readTex.GetPixels32();
                }
                finally { UnityEngine.Object.DestroyImmediate(readTex); }
                _failCount = 0;
                LastError = "";
                LastStatus = "GPU 变换重采样 → " + nw + "×" + nh + "（角度 " + angleDeg.ToString("0.#") + "°）";
                return result != null && result.Length == nw * nh;
            }
            catch (Exception ex)
            {
                _failCount++;
                LastError = ex.Message;
                error = "GPU 变换异常：" + ex.Message;
                result = null;
                return false;
            }
            finally
            {
                if (srcTex != null) UnityEngine.Object.DestroyImmediate(srcTex);
                if (rt != null) RenderTexture.ReleaseTemporary(rt);
            }
        }

        private static Texture2D CreateLinearTexture(int w, int h, Color32[] pixels)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, true); // linear=true：原始 sRGB 字节参与运算，与 CPU 参考一致
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            return tex;
        }

        private static Texture2D GetLayerTexture(MaskGpuLayer layer)
        {
            LayerTexCache c;
            if (_layerTextures.TryGetValue(layer.id, out c) && c != null && c.tex != null &&
                c.version == layer.version && c.w == layer.w && c.h == layer.h && ReferenceEquals(c.refPixels, layer.pixels))
            {
                return c.tex;
            }
            if (c != null && c.tex != null) UnityEngine.Object.DestroyImmediate(c.tex);
            Texture2D tex = CreateLinearTexture(layer.w, layer.h, layer.pixels);
            if (c == null) { c = new LayerTexCache(); _layerTextures[layer.id] = c; }
            c.tex = tex;
            c.version = layer.version;
            c.w = layer.w;
            c.h = layer.h;
            c.refPixels = layer.pixels;
            return tex;
        }

        private static Texture2D GetBaseTexture(Color32[] basePixels, int canvasW, int canvasH)
        {
            if (basePixels == null || basePixels.Length != canvasW * canvasH) return null;
            if (_baseTexture != null && ReferenceEquals(_baseRef, basePixels) && _baseW == canvasW && _baseH == canvasH) return _baseTexture;
            if (_baseTexture != null) { UnityEngine.Object.DestroyImmediate(_baseTexture); _baseTexture = null; }
            _baseTexture = CreateLinearTexture(canvasW, canvasH, basePixels);
            _baseRef = basePixels;
            _baseW = canvasW;
            _baseH = canvasH;
            return _baseTexture;
        }

        /// <summary>
        /// 把 layers（bottom→top）按画布坐标叠到（可选）底图上，输出覆盖 bbox 区域的 outW×outH straight RGBA（行 0=底部）。
        /// bboxX/bboxY/bboxW/bboxH 为画布坐标（可负/超画布）；basePixels 为画布尺寸。失败返回 false（error 说明）。
        /// </summary>
        public static bool Compose(Color32[] basePixels, List<MaskGpuLayer> layers, int canvasW, int canvasH,
            int bboxX, int bboxY, int bboxW, int bboxH, int outW, int outH, bool includeBase, float layerOpacityScale,
            out Color32[] result, out string error)
        {
            result = null;
            error = "";
            if (!IsAvailable)
            {
                error = string.IsNullOrEmpty(UnavailableReason) ? "GPU 不可用" : UnavailableReason;
                return false;
            }
            if (canvasW <= 0 || canvasH <= 0 || bboxW <= 0 || bboxH <= 0 || outW <= 0 || outH <= 0 || outW > 16384 || outH > 16384)
            {
                error = "尺寸无效";
                return false;
            }
            if (layers == null) layers = new List<MaskGpuLayer>();
            RenderTexture rtA = null, rtB = null;
            RenderTexture rtFinal = null;
            try
            {
                // 预校验：不支持混合模式的层 → 回退 CPU。
                var blendIds = new int[layers.Count];
                for (int i = 0; i < layers.Count; i++)
                {
                    MaskGpuLayer l = layers[i];
                    if (l == null || l.w <= 0 || l.h <= 0 || l.pixels == null || l.pixels.Length != l.w * l.h)
                    {
                        error = "图层像素无效";
                        return false;
                    }
                    int bid = BlendId(l.blend);
                    if (bid < 0)
                    {
                        error = "GPU 合成暂不支持混合模式「" + MaskBlend.DisplayName(l.blend) + "」";
                        return false;
                    }
                    blendIds[i] = bid;
                }

                Material mat = _material;
                // 中间层用半浮点 RT：避免每层 8-bit 量化误差累积（CPU 侧为 float 预乘累加，只在最后取整）；
                // 最后用 COPY pass 写一次 ARGB32 再读回，量化只发生一次。
                RenderTextureFormat midFmt = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf) ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGB32;
                rtA = RenderTexture.GetTemporary(outW, outH, 0, midFmt, RenderTextureReadWrite.Linear);
                rtA.filterMode = FilterMode.Bilinear;
                rtA.wrapMode = TextureWrapMode.Clamp;
                rtB = RenderTexture.GetTemporary(outW, outH, 0, midFmt, RenderTextureReadWrite.Linear);
                rtB.filterMode = FilterMode.Bilinear;
                rtB.wrapMode = TextureWrapMode.Clamp;
                rtFinal = RenderTexture.GetTemporary(outW, outH, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
                rtFinal.filterMode = FilterMode.Point;
                rtFinal.wrapMode = TextureWrapMode.Clamp;

                mat.SetVector(_IdOutSize, new Vector4(bboxW, bboxH, 0f, 0f));
                mat.SetVector(_IdOutRes, new Vector4(outW, outH, 0f, 0f));
                mat.SetVector(_IdBBoxOrigin, new Vector4(bboxX, bboxY, 0f, 0f));
                mat.SetVector(_IdCanvasSize, new Vector4(canvasW, canvasH, 0f, 0f));

                RenderTexture previousActive = RenderTexture.active;
                Texture2D baseTex = includeBase ? GetBaseTexture(basePixels, canvasW, canvasH) : null;
                if (baseTex != null)
                {
                    Graphics.Blit(baseTex, rtA, mat, 0);
                }
                else
                {
                    RenderTexture.active = rtA;
                    GL.Clear(true, true, new Color(0f, 0f, 0f, 0f));
                }
                RenderTexture.active = previousActive;

                RenderTexture current = rtA;
                RenderTexture next = rtB;
                float opacityScale = Mathf.Clamp01(layerOpacityScale);
                for (int i = 0; i < layers.Count; i++)
                {
                    MaskGpuLayer l = layers[i];
                    Texture2D ltex = GetLayerTexture(l);
                    mat.SetTexture(_IdBackdrop, current);
                    mat.SetVector(_IdLayerOrigin, new Vector4(l.x, l.y, 0f, 0f));
                    mat.SetVector(_IdLayerSize, new Vector4(l.w, l.h, 0f, 0f));
                mat.SetFloat(_IdOpacity, Mathf.Clamp01(l.opacity / 255f) * Mathf.Clamp01(l.fill / 255f) * opacityScale);
                    mat.SetFloat(_IdBlend, blendIds[i]);
                    mat.SetFloat(_IdUseTransform, l.useTransform ? 1f : 0f);
                    if (l.useTransform)
                    {
                        mat.SetVector(_IdTfCenter, new Vector4(l.tfCenterX, l.tfCenterY, 0f, 0f));
                        mat.SetVector(_IdTfSize, new Vector4(l.tfW, l.tfH, 0f, 0f));
                        mat.SetFloat(_IdTfAngle, l.tfAngle * Mathf.Deg2Rad);
                        mat.SetVector(_IdSrcSize, new Vector4(l.w, l.h, 0f, 0f));
                    }
                    Graphics.Blit(ltex, next, mat, 1);
                    RenderTexture tmp = current;
                    current = next;
                    next = tmp;
                }

                // 读回（线性 RT → 线性 Texture2D；行 0=底部，与宿主/图层像素一致）。
                Graphics.Blit(current, rtFinal, mat, 2);
                var readTex = new Texture2D(outW, outH, TextureFormat.RGBA32, false, true);
                readTex.hideFlags = HideFlags.HideAndDontSave;
                try
                {
                    previousActive = RenderTexture.active;
                    RenderTexture.active = rtFinal;
                    readTex.ReadPixels(new Rect(0, 0, outW, outH), 0, 0, false);
                    readTex.Apply(false, false);
                    RenderTexture.active = previousActive;
                    result = readTex.GetPixels32();
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(readTex);
                }
                _failCount = 0;
                LastError = "";
                LastLayerCount = layers.Count;
                LastOutWidth = outW;
                LastOutHeight = outH;
                LastStatus = "GPU 合成 " + layers.Count + " 层 → " + outW + "×" + outH + "（bbox " + bboxX + "," + bboxY + " " + bboxW + "×" + bboxH + (includeBase ? "，含底图" : "，仅图层") + "）";
                return result != null && result.Length == outW * outH;
            }
            catch (Exception ex)
            {
                _failCount++;
                LastError = ex.Message;
                error = "GPU 合成异常：" + ex.Message;
                result = null;
                return false;
            }
            finally
            {
                if (rtA != null) RenderTexture.ReleaseTemporary(rtA);
                if (rtB != null) RenderTexture.ReleaseTemporary(rtB);
                if (rtFinal != null) RenderTexture.ReleaseTemporary(rtFinal);
            }
        }
    }
}
