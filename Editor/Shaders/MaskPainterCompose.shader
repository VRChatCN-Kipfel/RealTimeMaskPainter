// v0.12.2 RealTimeMaskPainter GPU 合成（Editor-only hidden shader；Built-in 管线，线性 RT 原始字节运算以对齐 CPU 参考实现）。
// v0.12.2：BASE/LAYER/TRANSFORM 的输出像素→画布像素映射改为整数精确公式（与 CPU 一致），修复 2048→768 预览约 8 万像素采样偏 1 格。
// v0.12.12：bbox 原点可能为负（图层超出画布/粘贴板）；(int)(负整数 + 0.5) 向零截断会偏 +1 像素 → 改用 floor(... + 0.5)，与 CPU 的整数 bbox 原点一致。
// Pass 0：把底图画布（RGBA，linear 上传）按「输出区域 = bbox 画布坐标」放入输出 RT；区域外透明。
// Pass 1：把一层图层（straight RGBA，linear）按 bounds 叠到 backdrop 上，支持分离型混合模式 + 不透明度（与 CPU MaskBlend 同公式）。
//         变换中（_UseTransform=1）：按统一变换的层目标中心/尺寸/角度逆采样源层 4-tap 预乘双线性，实现画布/场景实时预览。
Shader "Hidden/MaskPainterCompose"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Backdrop ("Backdrop", 2D) = "black" {}
        _OutSize ("Out Size (canvas px)", Vector) = (1,1,0,0)
        _OutRes ("Out Resolution (px)", Vector) = (1,1,0,0)
        _BBoxOrigin ("BBox Origin (canvas px)", Vector) = (0,0,0,0)
        _CanvasSize ("Canvas Size", Vector) = (1,1,0,0)
        _LayerOrigin ("Layer Origin", Vector) = (0,0,0,0)
        _LayerSize ("Layer Size", Vector) = (1,1,0,0)
        _Opacity ("Opacity", Float) = 1
        _Blend ("Blend Mode", Float) = 0
        _UseTransform ("Use Transform", Float) = 0
        _TfCenter ("Transform Center (canvas px)", Vector) = (0,0,0,0)
        _TfSize ("Transform Size (px)", Vector) = (1,1,0,0)
        _TfAngle ("Transform Angle (rad)", Float) = 0
        _SrcSize ("Source Size (px)", Vector) = (1,1,0,0)
    }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            Name "BASE"
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _OutSize;
            float4 _OutRes;
            float4 _BBoxOrigin;
            float4 _CanvasSize;
            // v0.12.2：整数精确输出像素→画布像素映射（等价 CPU: min + (2*px+1)*bw/(2*tw)），
            // 避免浮点除法在整数边界少 1 像素（旧版在 2048→768 预览时约 8 万像素采样偏 1 格）。
            float2 CanvasPixelCenter(float2 uv)
            {
                int2 oi = int2(floor(uv * _OutRes.xy + 0.0001));
                oi = clamp(oi, int2(0, 0), int2((int)_OutRes.x - 1, (int)_OutRes.y - 1));
                int bw = (int)(_OutSize.x + 0.5), bh = (int)(_OutSize.y + 0.5);
                int ow = (int)(_OutRes.x + 0.5), oh = (int)(_OutRes.y + 0.5);
                int cx = (int)floor(_BBoxOrigin.x + 0.5) + ((2 * oi.x + 1) * bw) / (2 * ow);
                int cy = (int)floor(_BBoxOrigin.y + 0.5) + ((2 * oi.y + 1) * bh) / (2 * oh);
                return float2(cx, cy) + 0.5;
            }
            float4 frag(v2f_img i) : SV_Target
            {
                float2 px = CanvasPixelCenter(i.uv);
                float2 cuv = px / max(_CanvasSize.xy, float2(1.0, 1.0));
                if (cuv.x < 0.0 || cuv.x >= 1.0 || cuv.y < 0.0 || cuv.y >= 1.0) return float4(0, 0, 0, 0);
                return tex2D(_MainTex, cuv);
            }
            ENDCG
        }
        Pass
        {
            Name "LAYER"
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            sampler2D _Backdrop;
            float4 _OutSize;
            float4 _OutRes;
            float4 _BBoxOrigin;
            float4 _LayerOrigin;
            float4 _LayerSize;
            float _Opacity;
            float _Blend;
            float _UseTransform;
            float4 _TfCenter;
            float4 _TfSize;
            float4 _SrcSize;
            float _TfAngle;
            float2 CanvasPixelCenter(float2 uv)
            {
                int2 oi = int2(floor(uv * _OutRes.xy + 0.0001));
                oi = clamp(oi, int2(0, 0), int2((int)_OutRes.x - 1, (int)_OutRes.y - 1));
                int bw = (int)(_OutSize.x + 0.5), bh = (int)(_OutSize.y + 0.5);
                int ow = (int)(_OutRes.x + 0.5), oh = (int)(_OutRes.y + 0.5);
                int cx = (int)floor(_BBoxOrigin.x + 0.5) + ((2 * oi.x + 1) * bw) / (2 * ow);
                int cy = (int)floor(_BBoxOrigin.y + 0.5) + ((2 * oi.y + 1) * bh) / (2 * oh);
                return float2(cx, cy) + 0.5;
            }

            float3 blendCh(float cb, float cs, int id)
            {
                cb = saturate(cb); cs = saturate(cs);
                if (id == 1) return cb * cs;                              // mul
                if (id == 2) return cb + cs - cb * cs;                    // scrn
                if (id == 3) return cb <= 0.5 ? 2.0 * cb * cs : 1.0 - 2.0 * (1.0 - cb) * (1.0 - cs); // over
                if (id == 4) return min(cb, cs);                          // dark
                if (id == 5) return max(cb, cs);                          // lite
                if (id == 6) { if (cb <= 0.0) return 0.0; if (cs >= 1.0) return 1.0; return min(1.0, cb / (1.0 - cs)); } // div (dodge)
                if (id == 7) { if (cb >= 1.0) return 1.0; if (cs <= 0.0) return 0.0; return 1.0 - min(1.0, (1.0 - cb) / cs); } // idiv (burn)
                if (id == 8) return cs <= 0.5 ? 2.0 * cb * cs : 1.0 - 2.0 * (1.0 - cb) * (1.0 - cs); // hLit
                if (id == 9)
                { // sLit
                    if (cs <= 0.5) return cb - (1.0 - 2.0 * cs) * cb * (1.0 - cb);
                    float d2 = cb <= 0.25 ? ((16.0 * cb - 12.0) * cb + 4.0) * cb : sqrt(cb);
                    return cb + (2.0 * cs - 1.0) * (d2 - cb);
                }
                if (id == 10) return abs(cb - cs);                        // diff
                if (id == 11) return cb + cs - 2.0 * cb * cs;             // smud (excl)
                if (id == 12) return min(1.0, cb + cs);                   // lddg
                if (id == 13) return max(0.0, cb + cs - 1.0);             // lbrn
                if (id == 14) return saturate(cb + 2.0 * cs - 1.0);       // lLit
                if (id == 15)
                { // vLit
                    if (cs <= 0.0) return 0.0;
                    if (cs >= 1.0) return 1.0;
                    if (cs < 0.5) return 1.0 - min(1.0, (1.0 - cb) / (2.0 * cs));
                    return min(1.0, cb / (2.0 * (1.0 - cs)));
                }
                if (id == 16) return cs < 0.5 ? min(cb, 2.0 * cs) : max(cb, 2.0 * cs - 1.0); // pLit
                if (id == 17) return (cb + cs >= 1.0) ? 1.0 : 0.0;        // hMix
                if (id == 18) return max(0.0, cb - cs);                   // fsub
                if (id == 19) { if (cs <= 0.0) return cb <= 0.0 ? 0.0 : 1.0; return saturate(cb / cs); } // fdiv
                return cs;                                                // norm
            }

            float4 frag(v2f_img i) : SV_Target
            {
                float4 dst = tex2D(_Backdrop, i.uv);
                float2 px = CanvasPixelCenter(i.uv);
                float4 src = float4(0, 0, 0, 0);
                if (_UseTransform > 0.5)
                {
                    float2 d = px - _TfCenter.xy;
                    float a = -_TfAngle;
                    float c = cos(a), s = sin(a);
                    float2 local = float2(d.x * c - d.y * s, d.x * s + d.y * c);
                    float u = local.x / max(_TfSize.x, 0.001) + 0.5;
                    float v = local.y / max(_TfSize.y, 0.001) + 0.5;
                    if (u >= -0.002 && u <= 1.002 && v >= -0.002 && v <= 1.002)
                    {
                        float sw = max(_SrcSize.x, 1.0), sh = max(_SrcSize.y, 1.0);
                        float2 f = float2(u * sw - 0.5, v * sh - 0.5);
                        float2 f0 = floor(f);
                        float2 t = f - f0;
                        float3 accRGB = float3(0, 0, 0);
                        float accA = 0.0;
                        for (int j = 0; j < 2; j++)
                        {
                            float yy = clamp(f0.y + j, 0.0, sh - 1.0);
                            float wy = (j == 0) ? (1.0 - t.y) : t.y;
                            for (int k = 0; k < 2; k++)
                            {
                                float xx = clamp(f0.x + k, 0.0, sw - 1.0);
                                float wx = (k == 0) ? (1.0 - t.x) : t.x;
                                float wgt = wx * wy;
                                if (wgt <= 0.0) continue;
                                float4 cc = tex2D(_MainTex, float2((xx + 0.5) / sw, (yy + 0.5) / sh));
                                accRGB += cc.rgb * cc.a * wgt;
                                accA += cc.a * wgt;
                            }
                        }
                        if (accA > 1e-5) src = float4(saturate(accRGB / accA), saturate(accA));
                    }
                }
                else
                {
                    float2 luv = (px - _LayerOrigin.xy) / max(_LayerSize.xy, float2(1.0, 1.0));
                    if (luv.x >= 0.0 && luv.x < 1.0 && luv.y >= 0.0 && luv.y < 1.0) src = tex2D(_MainTex, luv);
                }
                float sa = src.a * _Opacity;
                if (sa <= 0.0) return dst;
                float da = dst.a;
                float3 cs = src.rgb;
                float3 cb = da > 1e-6 ? dst.rgb : float3(0, 0, 0);
                int id = (int)round(_Blend);
                float3 B;
                B.r = blendCh(cb.r, cs.r, id);
                B.g = blendCh(cb.g, cs.g, id);
                B.b = blendCh(cb.b, cs.b, id);
                // W3C：Cs' = (1 - αb) * Cs + αb * B(Cb, Cs)；Co = sa*Cs' + da*Cb*(1-sa)；αo = sa + da*(1-sa)。
                float3 csr = (1.0 - da) * cs + da * B;
                float outA = sa + da * (1.0 - sa);
                float3 premul = csr * sa + dst.rgb * da * (1.0 - sa);
                float3 outRGB = outA > 1e-6 ? premul / outA : float3(0, 0, 0);
                return float4(saturate(outRGB), saturate(outA));
            }
            ENDCG
        }
        Pass
        {
            Name "COPY"
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 frag(v2f_img i) : SV_Target
            {
                return tex2D(_MainTex, i.uv);
            }
            ENDCG
        }
        Pass
        {
            Name "TRANSFORM"
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _OutSize;
            float4 _OutRes;
            float4 _BBoxOrigin;
            float4 _SrcSize;
            float4 _TfCenter;
            float4 _TfSize;
            float _TfAngle;
            float2 CanvasPixelCenter(float2 uv)
            {
                int2 oi = int2(floor(uv * _OutRes.xy + 0.0001));
                oi = clamp(oi, int2(0, 0), int2((int)_OutRes.x - 1, (int)_OutRes.y - 1));
                int bw = (int)(_OutSize.x + 0.5), bh = (int)(_OutSize.y + 0.5);
                int ow = (int)(_OutRes.x + 0.5), oh = (int)(_OutRes.y + 0.5);
                int cx = (int)(_BBoxOrigin.x + 0.5) + ((2 * oi.x + 1) * bw) / (2 * ow);
                int cy = (int)(_BBoxOrigin.y + 0.5) + ((2 * oi.y + 1) * bh) / (2 * oh);
                return float2(cx, cy) + 0.5;
            }
            float4 frag(v2f_img i) : SV_Target
            {
                float2 p = CanvasPixelCenter(i.uv);
                float2 d = p - _TfCenter.xy;
                float a = -_TfAngle;
                float c = cos(a), s = sin(a);
                float2 local = float2(d.x * c - d.y * s, d.x * s + d.y * c);
                float u = local.x / max(_TfSize.x, 0.001) + 0.5;
                float v = local.y / max(_TfSize.y, 0.001) + 0.5;
                if (u < -0.002 || u > 1.002 || v < -0.002 || v > 1.002) return float4(0, 0, 0, 0);
                float sw = max(_SrcSize.x, 1.0), sh = max(_SrcSize.y, 1.0);
                float2 f = float2(u * sw - 0.5, v * sh - 0.5);
                float2 f0 = floor(f);
                float2 t = f - f0;
                float3 accRGB = float3(0, 0, 0);
                float accA = 0.0;
                for (int j = 0; j < 2; j++)
                {
                    float yy = clamp(f0.y + j, 0.0, sh - 1.0);
                    float wy = (j == 0) ? (1.0 - t.y) : t.y;
                    for (int k = 0; k < 2; k++)
                    {
                        float xx = clamp(f0.x + k, 0.0, sw - 1.0);
                        float wx = (k == 0) ? (1.0 - t.x) : t.x;
                        float wgt = wx * wy;
                        if (wgt <= 0.0) continue;
                        float4 c4 = tex2D(_MainTex, float2((xx + 0.5) / sw, (yy + 0.5) / sh));
                        accRGB += c4.rgb * c4.a * wgt;
                        accA += c4.a * wgt;
                    }
                }
                if (accA <= 1e-5) return float4(0, 0, 0, 0);
                return float4(saturate(accRGB / accA), saturate(accA));
            }
            ENDCG
        }
    }
    Fallback Off
}
