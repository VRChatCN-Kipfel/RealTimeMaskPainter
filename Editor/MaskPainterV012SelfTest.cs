using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using RealTimeMaskPainter.Hardware;
using UnityEditor;
using UnityEngine;
using Yuwanovo.MaskPainter.Psd;

namespace Yuwanovo.MaskPainter
{
    /// <summary>
    /// v0.12.0 可随插件交付的核心自检（只读/临时文件，不改工程与材质）：
    /// PSD 往返（底图标记/隐藏层/混合/透明度）、GPU 合成与 CPU 参考 ±1~2、GPU 变换重采样、混合模式公式、HUD 采样、默认参数。
    /// 旧画笔/选区/自检仍在「实时蒙版绘制/自检（不改材质）」。
    /// </summary>
    public static class MaskPainterV012SelfTest
    {
        private static Color32[] Pattern(int w, int h, int seed, byte alpha)
        {
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    px[(h - 1 - y) * w + x] = new Color32((byte)((x * 7 + seed * 13) & 255), (byte)((y * 9 + seed * 17) & 255), (byte)((x + y * 3 + seed * 29) & 255), alpha);
            return px;
        }

        [MenuItem("实时蒙版绘制/自检 v0.12（PSD/GPU/HUD/混合）", false, 3)]
        public static void Run()
        {
            var sb = new StringBuilder();
            bool ok = true;
            Action<string, bool, string> check = (name, pass, detail) =>
            {
                if (!pass) ok = false;
                sb.AppendLine((pass ? "PASS " : "FAIL ") + name + (string.IsNullOrEmpty(detail) ? "" : " :: " + detail));
            };
            string tmp = Path.Combine(Application.temporaryCachePath, "MaskPainterSelfTest_v012.psd");
            try
            {
                // 1) 默认参数（只读常量，不改设置）
                check("defaults(100步/512MB/10分钟)", MaskPainterSettings.DefaultUndoSteps == 100 && MaskPainterSettings.DefaultUndoMemoryMB == 512 && MaskPainterSettings.DefaultAutoSaveMinutes == 10,
                    "steps=" + MaskPainterSettings.DefaultUndoSteps + " mem=" + MaskPainterSettings.DefaultUndoMemoryMB + " auto=" + MaskPainterSettings.DefaultAutoSaveMinutes);

                // 2) 混合公式（分离 + 非分离键；边界点）
                bool blendOk = true;
                float mul = MaskBlend.BlendChannel(0.5f, 0.5f, "mul ");
                float scr = MaskBlend.BlendChannel(0.5f, 0.5f, "scrn");
                float ovl = MaskBlend.BlendChannel(0.25f, 0.5f, "over");
                float ddg = MaskBlend.BlendChannel(0.5f, 0.5f, "div ");
                float brn = MaskBlend.BlendChannel(0.5f, 0.5f, "idiv");
                float slt = MaskBlend.BlendChannel(0.5f, 0.5f, "sLit");
                blendOk &= Math.Abs(mul - 0.25f) < 0.002f && Math.Abs(scr - 0.75f) < 0.002f && Math.Abs(ovl - 0.25f) < 0.002f && Math.Abs(ddg - 1.0f) < 0.002f && Math.Abs(brn - 0.0f) < 0.002f && Math.Abs(slt - 0.5f) < 0.002f;
                string[] allBlends = { "norm", "mul ", "scrn", "over", "dark", "lite", "div ", "idiv", "hLit", "sLit", "diff", "smud", "lddg", "lbrn", "lLit", "vLit", "pLit", "hMix", "fsub", "fdiv", "hue ", "sat ", "colr", "lum ", "dkCl", "lgCl" };
                int supported = 0, gpuSupported = 0, gpuExpected = 0;
                foreach (string k in allBlends)
                {
                    if (MaskBlend.IsSupported(k)) supported++;
                    if (MaskGpuCompositor.BlendId(k) >= 0) gpuSupported++;
                    int id = MaskGpuCompositor.BlendId(k);
                    if (id >= 0 && id <= 19) gpuExpected++;
                }
                // 非分离混合（色相/饱和度/颜色/明度/较暗/较亮）走 BlendNonSeparable；GPU 不支持时回退 CPU。
                float npr = 0.6f, npg = 0.2f, npb = 0.2f, npa = 1f;
                MaskBlend.CompositePremul(ref npr, ref npg, ref npb, ref npa, 0.2f, 0.8f, 0.2f, 1f, 1f, "hue ");
                bool nonSepOk = !float.IsNaN(npr) && !float.IsNaN(npg) && !float.IsNaN(npb) && Math.Abs(npr - 0.6f) > 0.001f;
                blendOk &= supported == 20 && gpuSupported == 20 && nonSepOk;
                check("blend(20 sep+6 nonsep, GPU sep=20)", blendOk, "sepSupported=" + supported + " gpu=" + gpuSupported + " nonSep=" + nonSepOk + " mul=" + mul.ToString("0.###") + " scr=" + scr.ToString("0.###") + " ovl=" + ovl.ToString("0.###") + " dodge=" + ddg.ToString("0.###") + " burn=" + brn.ToString("0.###") + " soft=" + slt.ToString("0.###"));

                // 3) PSD 往返：底图标记 + 隐藏层 + 混合/不透明度 + 中文名 + 负坐标层
                int W = 64, H = 48;
                byte[] baseRgba = new byte[W * H * 4];
                for (int i = 0; i < W * H; i++) { baseRgba[i * 4] = (byte)((i * 3) & 255); baseRgba[i * 4 + 1] = (byte)((i * 5 + 40) & 255); baseRgba[i * 4 + 2] = (byte)((i * 7 + 90) & 255); baseRgba[i * 4 + 3] = 255; }
                byte[] l1Rgba = new byte[16 * 12 * 4];
                for (int i = 0; i < 16 * 12; i++) { l1Rgba[i * 4] = 255; l1Rgba[i * 4 + 1] = (byte)(i * 5); l1Rgba[i * 4 + 2] = 20; l1Rgba[i * 4 + 3] = (byte)(40 + (i * 11) % 200); }
                byte[] l2Rgba = new byte[20 * 16 * 4];
                for (int i = 0; i < 20 * 16; i++) { l2Rgba[i * 4] = 30; l2Rgba[i * 4 + 1] = 200; l2Rgba[i * 4 + 2] = (byte)(i * 3); l2Rgba[i * 4 + 3] = 150; }
                var baseLayer = new PsdLayer { Name = "底图", Left = 0, Top = 0, Right = W, Bottom = H, Rgba = baseRgba, Visible = true, Opacity = 255, BlendModeKey = "norm", LayerId = 1, IsBaseCandidate = true };
                var layer1 = new PsdLayer { Name = "图层一", Left = -3, Top = 5, Right = 13, Bottom = 17, Rgba = l1Rgba, Visible = true, Opacity = 180, BlendModeKey = "mul ", LayerId = 2 };
                var layer2 = new PsdLayer { Name = "隐藏层", Left = 10, Top = 20, Right = 30, Bottom = 36, Rgba = l2Rgba, Visible = false, Opacity = 255, BlendModeKey = "norm", LayerId = 3 };
                var req = new PsdExportRequest
                {
                    Width = W, Height = H,
                    Roots = new List<PsdLayer> { layer2, layer1 }, // top-to-bottom
                    Base = baseLayer, IncludeBase = true, IncludeHidden = true,
                    BaseLayerId = 1, MetadataJson = "{\"selftest\":\"v012\"}", UseRle = true,
                    MergedCompositeRgba = baseRgba, MergedHasAlpha = true
                };
                byte[] psd = PsdCodec.Export(req);
                bool hdr = psd != null && psd.Length > 64 && psd[0] == (byte)'8' && psd[1] == (byte)'B' && psd[2] == (byte)'P' && psd[3] == (byte)'S';
                string err = "";
                PsdImportResult res = null;
                try { res = PsdCodec.Import(psd, new PsdImportOptions { ExistingDocumentHasBase = false, SourcePath = "selftest.psd" }); }
                catch (Exception ex) { err = ex.Message; }
                bool psdOk = hdr && res != null && res.Width == W && res.Height == H && res.HadBaseMarker && res.Base != null && res.Base.Name == "底图"
                    && res.Roots != null && res.Roots.Count == 2;
                bool pxOk = false, layerMetaOk = false;
                if (psdOk)
                {
                    PsdLayer r1 = res.Roots[1]; // layer1 (bottom)
                    PsdLayer r2 = res.Roots[0]; // layer2 (top)
                    pxOk = r1.Left == -3 && r1.Top == 5 && r1.Right == 13 && r1.Bottom == 17 && r1.Rgba != null && r1.Rgba.Length == l1Rgba.Length;
                    if (pxOk) { int diff = 0; for (int i = 0; i < l1Rgba.Length; i++) diff += Math.Abs(r1.Rgba[i] - l1Rgba[i]); pxOk = diff == 0; }
                    layerMetaOk = r1.Name == "图层一" && r1.Opacity == 180 && MaskBlend.NormalizeKey(r1.BlendModeKey) == MaskBlend.Multiply
                        && r2.Name == "隐藏层" && r2.Visible == false && res.Base.Rgba != null && res.Base.Rgba.Length == W * H * 4;
                }
                check("psd roundtrip(marker/base/layers/px/meta)", psdOk && pxOk && layerMetaOk, "bytes=" + (psd != null ? psd.Length : 0) + " marker=" + (res != null && res.HadBaseMarker) + " roots=" + (res != null && res.Roots != null ? res.Roots.Count : -1) + " px=" + pxOk + " meta=" + layerMetaOk + (err.Length > 0 ? " err=" + err : ""));

                // 4) GPU 合成 vs CPU 参考（不可用则明确跳过；不改变设置/优先级）
                bool gpuAvail = MaskGpuCompositor.IsAvailable;
                if (gpuAvail)
                {
                    int gw = 96, gh = 64;
                    var gbase = Pattern(gw, gh, 1, 255);
                    var glayers = new List<MaskGpuLayer>
                    {
                        new MaskGpuLayer { id = 8801, pixels = Pattern(48, 40, 2, 170), x = -8, y = 3, w = 48, h = 40, opacity = 200, blend = "mul ", version = 1 },
                        new MaskGpuLayer { id = 8802, pixels = Pattern(52, 44, 3, 220), x = 20, y = 12, w = 52, h = 44, opacity = 255, blend = "over", version = 1 }
                    };
                    // CPU 参考（与窗口 CPU 路径同公式：预乘 float 累加，最后取 straight 8-bit）
                    var cpu = new Color32[gw * gh];
                    for (int y = 0; y < gh; y++)
                    {
                        for (int x = 0; x < gw; x++)
                        {
                            Color32 bc = gbase[y * gw + x];
                            float pa = bc.a / 255f, pr = bc.r / 255f * pa, pg = bc.g / 255f * pa, pb = bc.b / 255f * pa;
                            foreach (var l in glayers)
                            {
                                int lx = x - l.x, ly = y - l.y;
                                if (lx < 0 || ly < 0 || lx >= l.w || ly >= l.h) continue;
                                Color32 c = l.pixels[ly * l.w + lx];
                                if (c.a == 0) continue;
                                MaskBlend.CompositePremul(ref pr, ref pg, ref pb, ref pa, c.r / 255f, c.g / 255f, c.b / 255f, c.a / 255f, l.opacity / 255f, l.blend);
                            }
                            byte r, g, b, a;
                            MaskBlend.ToStraightBytes(pr, pg, pb, pa, out r, out g, out b, out a);
                            cpu[y * gw + x] = new Color32(r, g, b, a);
                        }
                    }
                    Color32[] gpu; string gerr;
                    bool gok = MaskGpuCompositor.Compose(gbase, glayers, gw, gh, 0, 0, gw, gh, gw, gh, true, 1f, out gpu, out gerr);
                    int max = 0; long sum = 0; long n = 0;
                    if (gok && gpu != null && gpu.Length == cpu.Length)
                    {
                        for (int i = 0; i < cpu.Length; i++)
                        {
                            int d = Math.Max(Math.Max(Math.Abs(cpu[i].r - gpu[i].r), Math.Abs(cpu[i].g - gpu[i].g)), Math.Max(Math.Abs(cpu[i].b - gpu[i].b), Math.Abs(cpu[i].a - gpu[i].a)));
                            if (d > max) max = d;
                            sum += Math.Abs(cpu[i].r - gpu[i].r) + Math.Abs(cpu[i].g - gpu[i].g) + Math.Abs(cpu[i].b - gpu[i].b) + Math.Abs(cpu[i].a - gpu[i].a); n += 4;
                        }
                        check("gpu composite vs cpu (±2)", max <= 2, "max=" + max + " mean=" + ((double)sum / Math.Max(1L, n)).ToString("0.000") + " " + MaskGpuCompositor.LastStatus);
                    }
                    else check("gpu composite vs cpu (±2)", false, "compose failed: " + gerr);
                }
                else
                {
                    check("gpu composite vs cpu (±2) [SKIP: GPU 不可用，已回退 CPU]", true, "reason=" + MaskGpuCompositor.UnavailableReason);
                }

                // 5) GPU 变换重采样（与 CPU 双线性参考对照）
                if (gpuAvail)
                {
                    int ow = 40, oh = 32;
                    var src = Pattern(ow, oh, 5, 200);
                    float ang = 23f, cx = 50.5f, cy = 40.25f, tw = 36f, th = 28f;
                    int nx = 20, ny = 12, nw = 64, nh = 56;
                    Color32[] gpuT; string terr;
                    bool tok = MaskGpuCompositor.ResampleTransform(src, ow, oh, nx, ny, nw, nh, cx, cy, tw, th, ang, out gpuT, out terr);
                    // CPU 参考
                    var cpuT = new Color32[nw * nh];
                    float ca = Mathf.Cos(-ang * Mathf.Deg2Rad), sa = Mathf.Sin(-ang * Mathf.Deg2Rad);
                    for (int y = 0; y < nh; y++)
                    {
                        for (int x = 0; x < nw; x++)
                        {
                            float px = nx + x + 0.5f - cx, py = ny + y + 0.5f - cy;
                            float lx = px * ca - py * sa, ly = px * sa + py * ca;
                            float u = lx / tw + 0.5f, v = ly / th + 0.5f;
                            if (u < -0.002f || u > 1.002f || v < -0.002f || v > 1.002f) { cpuT[y * nw + x] = new Color32(0, 0, 0, 0); continue; }
                            float fx = u * ow - 0.5f, fy = v * oh - 0.5f;
                            int x0 = Mathf.FloorToInt(fx), y0 = Mathf.FloorToInt(fy); float tx = fx - x0, ty = fy - y0;
                            float sr = 0, sg = 0, sb2 = 0, sa2 = 0;
                            for (int j = 0; j < 2; j++)
                            {
                                int yy = Mathf.Clamp(y0 + j, 0, oh - 1); float wy = j == 0 ? 1f - ty : ty;
                                for (int i = 0; i < 2; i++)
                                {
                                    int xx = Mathf.Clamp(x0 + i, 0, ow - 1); float wx = i == 0 ? 1f - tx : tx; float w = wx * wy; if (w <= 0f) continue;
                                    Color32 c = src[yy * ow + xx]; float a = c.a / 255f;
                                    sa2 += a * w; sr += c.r / 255f * a * w; sg += c.g / 255f * a * w; sb2 += c.b / 255f * a * w;
                                }
                            }
                            if (sa2 <= 1e-5f) { cpuT[y * nw + x] = new Color32(0, 0, 0, 0); continue; }
                            cpuT[y * nw + x] = new Color32((byte)Mathf.Clamp(Mathf.RoundToInt(sr / sa2 * 255f), 0, 255), (byte)Mathf.Clamp(Mathf.RoundToInt(sg / sa2 * 255f), 0, 255), (byte)Mathf.Clamp(Mathf.RoundToInt(sb2 / sa2 * 255f), 0, 255), (byte)Mathf.Clamp(Mathf.RoundToInt(sa2 * 255f), 0, 255));
                        }
                    }
                    int max = 0;
                    if (tok && gpuT != null && gpuT.Length == cpuT.Length)
                    {
                        for (int i = 0; i < cpuT.Length; i++)
                        {
                            int d = Math.Max(Math.Max(Math.Abs(cpuT[i].r - gpuT[i].r), Math.Abs(cpuT[i].g - gpuT[i].g)), Math.Max(Math.Abs(cpuT[i].b - gpuT[i].b), Math.Abs(cpuT[i].a - gpuT[i].a)));
                            if (d > max) max = d;
                        }
                        check("gpu transform vs cpu (±2)", max <= 2, "max=" + max + " size=" + nw + "x" + nh + " " + MaskGpuCompositor.LastStatus);
                    }
                    else check("gpu transform vs cpu (±2)", false, "resample failed: " + terr);
                }
                else check("gpu transform vs cpu (±2) [SKIP: GPU 不可用，已回退 CPU]", true, "reason=" + MaskGpuCompositor.UnavailableReason);

                // 6) HUD 采样器（第一拍建基线；约 1 秒后第二拍出真实值；不依赖 Unity 窗口）
                try
                {
                    using (var hw = new HardwareSampler())
                    {
                        hw.Sample();
                        System.Threading.Thread.Sleep(1100);
                        HardwareReading r = hw.Sample();
                        string line = HardwareHudFormatter.Format(r);
                        bool hudOk = !string.IsNullOrEmpty(line) && line.Contains("CPU") && line.Contains("内存") && r.ProcessWorkingSetBytes > 0;
                        check("hud sampler/formatter", hudOk, line + " | gpu=" + (r.GpuAvailable ? "available" : "N/A") + " mem=" + r.ProcessWorkingSetBytes);
                    }
                }
                catch (Exception ex) { check("hud sampler/formatter", false, ex.Message); }
            }
            catch (Exception ex)
            {
                ok = false;
                sb.AppendLine("EXC " + ex.GetType().Name + ": " + ex.Message + "\n" + ex.StackTrace);
            }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                Debug.Log("[MaskPainter] V012SelfTest " + (ok ? "PASS" : "FAIL") + "\n" + sb);
            }
        }
    }
}
