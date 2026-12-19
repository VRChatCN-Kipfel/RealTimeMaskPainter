using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Yuwanovo.MaskPainter
{
    /// <summary>
    /// 不改任何资产的轻量自检：白色/彩色笔刷、图层操作、黑白/彩色 PNG 另存、魔棒、多边形选区、选区填色。
    /// v0.9.0 追加：选区裁剪画笔/反相/清空、快速选择（连续 BFS + 抗锯齿外缘）、套索光栅化（AA + 羽化）、渐变数学（5 类型/4 预设/反向/透明度/选区裁剪）。
    /// v0.10.0 追加：橡皮擦（软边/选区裁剪/半透明/默认 erase=false 兼容）、矩形/椭圆选框（AA/非 AA/反向 UV/越界/退化半径）、全选/反选。
    /// 菜单：实时蒙版绘制/自检（不改材质）
    /// </summary>
    public static class MaskPainterSelfTest
    {
        [MenuItem("实时蒙版绘制/自检（不改材质）", false, 2)]
        public static void Run()
        {
            var sb = new StringBuilder();
            bool ok = true;
            string grayPath = null;
            string colorPath = null;
            string colorPath2 = null;

            // 自检前后对比：不得遗留 Assets/MaskPainter/Masks 文件，也不得写 audit.log。
            string masksDir = Path.Combine(Application.dataPath, "MaskPainter/Masks");
            string auditPath = Path.Combine(Application.dataPath, "MaskPainter/audit.log");
            var masksBefore = new HashSet<string>(Directory.Exists(masksDir) ? Directory.GetFiles(masksDir) : new string[0]);
            bool auditBefore = File.Exists(auditPath);
            DateTime auditTimeBefore = auditBefore ? File.GetLastWriteTimeUtc(auditPath) : DateTime.MinValue;

            try
            {
                // 1) 白色画笔：中心纯白且不透明（RGB=255，A=255），透明角 0/0
                const int brushSize = 256;
                var whitePixels = new Color32[brushSize * brushSize];
                var whiteSettings = new MaskBrushSettings
                {
                    radiusPixels = 24f,
                    strength = 1f,
                    hardness = 1f,
                    color = new Color32(255, 255, 255, 255)
                };
                MaskPainterBrush.PaintUV(whitePixels, brushSize, brushSize, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), false, whiteSettings);
                Color32 whiteCenter = whitePixels[128 * brushSize + 128];
                Color32 whiteCorner = whitePixels[0];
                bool brushWhiteOk = whiteCenter.r == 255 && whiteCenter.g == 255 && whiteCenter.b == 255 && whiteCenter.a == 255 &&
                                    whiteCorner.r == 0 && whiteCorner.g == 0 && whiteCorner.b == 0 && whiteCorner.a == 0;
                sb.AppendLine("Brush: " + (brushWhiteOk ? "PASS" : "FAIL") + " center=(" + whiteCenter.r + "," + whiteCenter.g + "," + whiteCenter.b + ",a=" + whiteCenter.a + ") corner=" + whiteCorner.r + "/a=" + whiteCorner.a);
                ok &= brushWhiteOk;

                // 1b) 彩色画笔：红色中心 (255,0,0,a≈255)，透明角 0/0
                var redPixels = new Color32[brushSize * brushSize];
                var redSettings = new MaskBrushSettings
                {
                    radiusPixels = 24f,
                    strength = 1f,
                    hardness = 1f,
                    color = new Color32(255, 0, 0, 255)
                };
                MaskPainterBrush.PaintUV(redPixels, brushSize, brushSize, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), false, redSettings);
                Color32 redCenter = redPixels[128 * brushSize + 128];
                Color32 redCorner = redPixels[brushSize - 1];
                bool brushColorOk = redCenter.r == 255 && redCenter.g == 0 && redCenter.b == 0 && redCenter.a >= 250 &&
                                    redCorner.r == 0 && redCorner.g == 0 && redCorner.b == 0 && redCorner.a == 0;
                sb.AppendLine("BrushColor: " + (brushColorOk ? "PASS" : "FAIL") + " center=(" + redCenter.r + "," + redCenter.g + "," + redCenter.b + ",a=" + redCenter.a + ") corner=" + redCorner.r + "/a=" + redCorner.a);
                ok &= brushColorOk;

                // 1c) 拖拽插值：从 (0.25,0.5) 画到 (0.75,0.5) 的蓝色笔迹，中点不透明、远处透明
                const int segSize = 64;
                var segPixels = new Color32[segSize * segSize];
                var segSettings = new MaskBrushSettings
                {
                    radiusPixels = 8f,
                    strength = 1f,
                    hardness = 1f,
                    color = new Color32(0, 0, 255, 255)
                };
                MaskPainterBrush.PaintUV(segPixels, segSize, segSize, new Vector2(0.25f, 0.5f), new Vector2(0.75f, 0.5f), true, segSettings);
                Color32 segMid = segPixels[32 * segSize + 32];
                Color32 segFar = segPixels[10 * segSize + 32];
                bool brushSegmentOk = segMid.r == 0 && segMid.g == 0 && segMid.b == 255 && segMid.a == 255 &&
                                      segFar.r == 0 && segFar.g == 0 && segFar.b == 0 && segFar.a == 0;
                sb.AppendLine("BrushSegment: " + (brushSegmentOk ? "PASS" : "FAIL") + " mid=(" + segMid.r + "," + segMid.g + "," + segMid.b + ",a=" + segMid.a + ") far=" + segFar.r + "/a=" + segFar.a);
                ok &= brushSegmentOk;

                // 1d) 整层 Fill / Invert / Clear（新 API 无 Texture2D 参数）
                var opPixels = new Color32[4];
                MaskPainterBrush.Fill(opPixels, new Color32(10, 20, 30, 0));
                bool layerFillOk = true;
                for (int i = 0; i < opPixels.Length; i++)
                {
                    layerFillOk &= opPixels[i].r == 10 && opPixels[i].g == 20 && opPixels[i].b == 30 && opPixels[i].a == 255;
                }
                MaskPainterBrush.Invert(opPixels);
                bool layerInvertOk = true;
                for (int i = 0; i < opPixels.Length; i++)
                {
                    layerInvertOk &= opPixels[i].r == 245 && opPixels[i].g == 235 && opPixels[i].b == 225 && opPixels[i].a == 255;
                }
                var invPixels = new Color32[] { new Color32(10, 20, 30, 0), new Color32(10, 20, 30, 128) };
                MaskPainterBrush.Invert(invPixels);
                layerInvertOk &= invPixels[0].a == 0 && invPixels[1].r == 245 && invPixels[1].g == 235 && invPixels[1].b == 225 && invPixels[1].a == 128;
                MaskPainterBrush.Clear(opPixels);
                bool layerClearOk = true;
                for (int i = 0; i < opPixels.Length; i++)
                {
                    layerClearOk &= opPixels[i].r == 0 && opPixels[i].g == 0 && opPixels[i].b == 0 && opPixels[i].a == 0;
                }
                bool layerOpsOk = layerFillOk && layerInvertOk && layerClearOk;
                sb.AppendLine("LayerOps: " + (layerOpsOk ? "PASS" : "FAIL") + " fill=" + layerFillOk + " invert=" + layerInvertOk + " clear=" + layerClearOk);
                ok &= layerOpsOk;

                // 2) 灰度蒙版另存：mask_ 前缀、文件存在、sRGB=false、PNG 不透明（强制 alpha=255）
                const int saveW = 16;
                const int saveH = 16;
                var grayInput = new Color32[saveW * saveH];
                for (int i = 0; i < grayInput.Length; i++)
                {
                    byte v = (byte)(i & 0xFF);
                    grayInput[i] = new Color32(v, v, v, 255);
                }
                grayInput[0] = new Color32(0, 0, 0, 0);        // 输入 alpha=0，保存后必须为 255
                grayInput[1] = new Color32(200, 200, 200, 77); // 输入半透明，保存后必须为 255
                Texture2D graySaved = null;
                try
                {
                    grayPath = MaskPainterStorage.SaveNewGrayscaleMask(grayInput, saveW, saveH, "SelfTest", out graySaved);
                    bool grayPathOk = !string.IsNullOrEmpty(grayPath) &&
                                      grayPath.StartsWith(MaskPainterStorage.Masks + "/mask_", StringComparison.Ordinal) &&
                                      grayPath.EndsWith(".png", StringComparison.Ordinal);
                    bool grayFileOk = grayPathOk && File.Exists(grayPath);
                    bool graySavedOk = graySaved != null && graySaved.width == saveW && graySaved.height == saveH;
                    TextureImporter grayImporter = grayPathOk ? AssetImporter.GetAtPath(grayPath) as TextureImporter : null;
                    bool grayImportOk = grayImporter != null &&
                                        grayImporter.textureType == TextureImporterType.Default &&
                                        !grayImporter.sRGBTexture &&
                                        grayImporter.alphaSource == TextureImporterAlphaSource.FromInput &&
                                        !grayImporter.alphaIsTransparency &&
                                        !grayImporter.mipmapEnabled &&
                                        grayImporter.wrapMode == TextureWrapMode.Clamp &&
                                        grayImporter.filterMode == FilterMode.Bilinear &&
                                        grayImporter.textureCompression == TextureImporterCompression.Uncompressed;
                    Color32[] grayDecoded = DecodePng(grayPath);
                    bool grayPixelsOk = grayDecoded != null && grayDecoded.Length == saveW * saveH;
                    if (grayPixelsOk)
                    {
                        for (int i = 0; i < grayDecoded.Length; i++)
                        {
                            if (grayDecoded[i].a != 255) { grayPixelsOk = false; break; }
                        }
                        grayPixelsOk &= grayDecoded[0].r == 0 && grayDecoded[0].g == 0 && grayDecoded[0].b == 0 &&
                                        grayDecoded[1].r == 200 && grayDecoded[1].g == 200 && grayDecoded[1].b == 200 &&
                                        grayDecoded[255].r == 255 && grayDecoded[255].g == 255 && grayDecoded[255].b == 255;
                    }
                    bool grayInputIntact = grayInput[0].a == 0 && grayInput[1].a == 77;
                    bool grayOk = grayPathOk && grayFileOk && graySavedOk && grayImportOk && grayPixelsOk && grayInputIntact;
                    sb.AppendLine("SaveGrayscaleMask: " + (grayOk ? "PASS" : "FAIL") + " path=" + grayPath +
                                  " sRGB=" + (grayImporter != null ? grayImporter.sRGBTexture.ToString() : "?") +
                                  " opaque=" + grayPixelsOk + " inputIntact=" + grayInputIntact);
                    ok &= grayOk;
                }
                finally
                {
                    DeleteAssetIfExists(grayPath);
                }

                // 3) 彩色图层另存：color_ 前缀、sRGB=true、alphaIsTransparency=true、保留透明；同一秒再存一次验证不覆盖
                var colorInput = new Color32[saveW * saveH];
                for (int i = 0; i < colorInput.Length; i++) colorInput[i] = new Color32(0, 0, 0, 0);
                colorInput[0] = new Color32(0, 0, 0, 0);        // 透明角
                colorInput[1] = new Color32(255, 64, 32, 255);  // 不透明
                colorInput[2] = new Color32(0, 128, 255, 128);  // 半透明
                colorInput[3] = new Color32(10, 20, 30, 200);   // 半透明
                Texture2D colorSaved = null;
                Texture2D colorSaved2 = null;
                try
                {
                    colorPath = MaskPainterStorage.SaveNewColorLayer(colorInput, saveW, saveH, "SelfTest", out colorSaved);
                    bool colorPathOk = !string.IsNullOrEmpty(colorPath) &&
                                       colorPath.StartsWith(MaskPainterStorage.Masks + "/color_", StringComparison.Ordinal) &&
                                       colorPath.EndsWith(".png", StringComparison.Ordinal);
                    bool colorFileOk = colorPathOk && File.Exists(colorPath);
                    bool colorSavedOk = colorSaved != null && colorSaved.width == saveW && colorSaved.height == saveH;
                    TextureImporter colorImporter = colorPathOk ? AssetImporter.GetAtPath(colorPath) as TextureImporter : null;
                    bool colorImportOk = colorImporter != null &&
                                         colorImporter.textureType == TextureImporterType.Default &&
                                         colorImporter.sRGBTexture &&
                                         colorImporter.alphaSource == TextureImporterAlphaSource.FromInput &&
                                         colorImporter.alphaIsTransparency &&
                                         !colorImporter.mipmapEnabled &&
                                         colorImporter.wrapMode == TextureWrapMode.Clamp &&
                                         colorImporter.filterMode == FilterMode.Bilinear &&
                                         colorImporter.textureCompression == TextureImporterCompression.Uncompressed;
                    Color32[] colorDecoded = DecodePng(colorPath);
                    bool colorPixelsOk = colorDecoded != null && colorDecoded.Length == saveW * saveH;
                    if (colorPixelsOk)
                    {
                        Color32 c0 = colorDecoded[0];
                        Color32 c1 = colorDecoded[1];
                        Color32 c2 = colorDecoded[2];
                        Color32 c3 = colorDecoded[3];
                        colorPixelsOk = c0.r == 0 && c0.g == 0 && c0.b == 0 && c0.a == 0 &&
                                        c1.r == 255 && c1.g == 64 && c1.b == 32 && c1.a == 255 &&
                                        c2.r == 0 && c2.g == 128 && c2.b == 255 && c2.a == 128 &&
                                        c3.r == 10 && c3.g == 20 && c3.b == 30 && c3.a == 200;
                    }
                    colorPath2 = MaskPainterStorage.SaveNewColorLayer(colorInput, saveW, saveH, "SelfTest", out colorSaved2);
                    bool colorUniqueOk = !string.IsNullOrEmpty(colorPath2) && colorPath2 != colorPath &&
                                         File.Exists(colorPath2) && colorSaved2 != null;
                    bool colorOk = colorPathOk && colorFileOk && colorSavedOk && colorImportOk && colorPixelsOk && colorUniqueOk;
                    sb.AppendLine("SaveColorLayer: " + (colorOk ? "PASS" : "FAIL") + " path=" + colorPath +
                                  " sRGB=" + (colorImporter != null ? colorImporter.sRGBTexture.ToString() : "?") +
                                  " alphaIsTransparency=" + (colorImporter != null ? colorImporter.alphaIsTransparency.ToString() : "?") +
                                  " transparent=" + colorPixelsOk + " unique=" + colorUniqueOk);
                    ok &= colorOk;
                }
                finally
                {
                    DeleteAssetIfExists(colorPath);
                    DeleteAssetIfExists(colorPath2);
                }

                // 4) 魔棒：16x16 左半边红右半边蓝，点 (0,0) 连续容差 0 应只选左半边 128 像素
                var img = new Color32[16 * 16];
                for (int y = 0; y < 16; y++)
                {
                    for (int x = 0; x < 16; x++)
                    {
                        img[y * 16 + x] = x < 8 ? new Color32(255, 0, 0, 255) : new Color32(0, 0, 255, 255);
                    }
                }
                int wandCount;
                byte[] wandSel = MaskSelection.MagicWand(img, 16, 16, 0, 0, 0, true, false, out wandCount);
                bool wandOk = wandSel != null && wandCount == 128 && wandSel[0] == 255 && wandSel[15] == 0;
                sb.AppendLine("MagicWand: " + (wandOk ? "PASS" : "FAIL") + " count=" + wandCount);
                ok &= wandOk;

                // 4b) 魔棒抗锯齿：边界外缘应出现部分覆盖度，且选区面积略增
                var softImg = new Color32[16 * 16];
                for (int y = 0; y < 16; y++)
                {
                    for (int x = 0; x < 16; x++)
                    {
                        softImg[y * 16 + x] = x < 8 ? new Color32(100, 100, 100, 255) : new Color32(120, 120, 120, 255);
                    }
                }
                int aaCount;
                byte[] aaSel = MaskSelection.MagicWand(softImg, 16, 16, 0, 0, 10, true, true, out aaCount);
                bool hasPartial = false;
                if (aaSel != null)
                {
                    for (int i = 0; i < aaSel.Length; i++)
                    {
                        if (aaSel[i] > 0 && aaSel[i] < 255) { hasPartial = true; break; }
                    }
                }
                bool aaOk = aaSel != null && hasPartial && aaCount > 128;
                sb.AppendLine("MagicWandAA: " + (aaOk ? "PASS" : "FAIL") + " count=" + aaCount + " hasPartial=" + hasPartial);
                ok &= aaOk;

                // 4c) 魔棒加选 / 减选
                int rightCount;
                byte[] rightSel = MaskSelection.MagicWand(img, 16, 16, 15, 0, 0, true, false, out rightCount);
                byte[] unionSel = MaskSelection.CombineUnion(wandSel != null ? (byte[])wandSel.Clone() : null, rightSel);
                int unionCount = MaskSelection.CountSelected(unionSel);
                byte[] subtractSel = MaskSelection.CombineSubtract(unionSel != null ? (byte[])unionSel.Clone() : null, rightSel);
                int subtractCount = MaskSelection.CountSelected(subtractSel);
                bool combineOk = unionCount == 256 && subtractCount == 128;
                sb.AppendLine("SelectionCombine: " + (combineOk ? "PASS" : "FAIL") + " union=" + unionCount + " subtract=" + subtractCount);
                ok &= combineOk;

                // 5) 钢笔多边形（扫描线）：16x16 中 0.25~0.75 的矩形 = 8x8 = 64 像素
                var polySel = new byte[16 * 16];
                var polygon = new List<Vector2>
                {
                    new Vector2(0.25f, 0.25f),
                    new Vector2(0.75f, 0.25f),
                    new Vector2(0.75f, 0.75f),
                    new Vector2(0.25f, 0.75f)
                };
                MaskSelection.FillPolygon(polySel, 16, 16, polygon);
                int polyCount = MaskSelection.CountSelected(polySel);
                bool polyOk = polySel[8 * 16 + 8] == 255 && polySel[0] == 0 && polyCount == 64;
                sb.AppendLine("PenPolygon: " + (polyOk ? "PASS" : "FAIL") + " count=" + polyCount);
                ok &= polyOk;

                // 6) 选区填充（白）：内部变白(A=255)，外部保持透明(0/0)
                var fillPixels = new Color32[16 * 16];
                MaskSelection.FillLayerSelection(fillPixels, wandSel, new Color32(255, 255, 255, 255));
                bool fillOk = fillPixels[0].r == 255 && fillPixels[0].g == 255 && fillPixels[0].b == 255 && fillPixels[0].a == 255 &&
                              fillPixels[15].r == 0 && fillPixels[15].g == 0 && fillPixels[15].b == 0 && fillPixels[15].a == 0;
                sb.AppendLine("SelectionFill: " + (fillOk ? "PASS" : "FAIL"));
                ok &= fillOk;

                // 6b) 选区填充（黑）：内部为不透明黑(0,0,0,255)，外部仍透明(0,0,0,0)
                var blackPixels = new Color32[16 * 16];
                MaskSelection.FillLayerSelection(blackPixels, wandSel, new Color32(0, 0, 0, 255));
                bool fillBlackOk = blackPixels[0].r == 0 && blackPixels[0].g == 0 && blackPixels[0].b == 0 && blackPixels[0].a == 255 &&
                                   blackPixels[15].r == 0 && blackPixels[15].g == 0 && blackPixels[15].b == 0 && blackPixels[15].a == 0;
                sb.AppendLine("SelectionFillBlack: " + (fillBlackOk ? "PASS" : "FAIL"));
                ok &= fillBlackOk;

                // 6c) 抗锯齿选区填充：内部 RGB=color/A=255；AA 边缘 RGB=color/A=cov；外部 0/0
                var aaFillPixels = new Color32[16 * 16];
                MaskSelection.FillLayerSelection(aaFillPixels, aaSel, new Color32(255, 64, 0, 255));
                int partialIndex = -1;
                if (aaSel != null)
                {
                    for (int i = 0; i < aaSel.Length; i++)
                    {
                        if (aaSel[i] > 0 && aaSel[i] < 255) { partialIndex = i; break; }
                    }
                }
                bool aaFillOk = partialIndex >= 0 && aaSel[0] == 255 && aaSel[15] == 0;
                if (aaFillOk)
                {
                    Color32 inside = aaFillPixels[0];
                    Color32 edge = aaFillPixels[partialIndex];
                    Color32 outside = aaFillPixels[15];
                    int cov = aaSel[partialIndex];
                    aaFillOk = inside.r == 255 && inside.g == 64 && inside.b == 0 && inside.a == 255 &&
                               edge.r == 255 && edge.g == 64 && edge.b == 0 && Mathf.Abs(edge.a - cov) <= 1 &&
                               outside.r == 0 && outside.g == 0 && outside.b == 0 && outside.a == 0;
                }
                sb.AppendLine("SelectionFillAA: " + (aaFillOk ? "PASS" : "FAIL") + (partialIndex >= 0 ? " cov=" + aaSel[partialIndex] + " pixel=" + aaFillPixels[partialIndex].r + "," + aaFillPixels[partialIndex].g + "," + aaFillPixels[partialIndex].b + "/a=" + aaFillPixels[partialIndex].a : ""));
                ok &= aaFillOk;

                // 6d) source-over 叠加在旧颜色上：不透明蓝底 + 红色填充，满覆盖=红，半覆盖按 a=128/255 混合
                var overPixels = new Color32[16 * 16];
                for (int i = 0; i < overPixels.Length; i++) overPixels[i] = new Color32(0, 0, 255, 255);
                var overSel = new byte[16 * 16];
                overSel[0] = 255;
                overSel[1] = 128;
                overSel[2] = 0;
                MaskSelection.FillLayerSelection(overPixels, overSel, new Color32(255, 0, 0, 255));
                Color32 overFull = overPixels[0];
                Color32 overHalf = overPixels[1];
                Color32 overNone = overPixels[2];
                bool overOk = overFull.r == 255 && overFull.g == 0 && overFull.b == 0 && overFull.a == 255 &&
                              Mathf.Abs(overHalf.r - 128) <= 1 && overHalf.g == 0 && Mathf.Abs(overHalf.b - 127) <= 1 && overHalf.a == 255 &&
                              overNone.r == 0 && overNone.g == 0 && overNone.b == 255 && overNone.a == 255;
                sb.AppendLine("SelectionFillOver: " + (overOk ? "PASS" : "FAIL") + " full=(" + overFull.r + "," + overFull.g + "," + overFull.b + ",a=" + overFull.a + ") half=(" + overHalf.r + "," + overHalf.g + "," + overHalf.b + ",a=" + overHalf.a + ")");
                ok &= overOk;

                // 6e) v0.9.0 新增算法：选区裁剪画笔/反相/清空、快速选择、套索光栅化（AA + 羽化）、渐变数学
                ok &= TestBrushSelectionClip(sb);
                ok &= TestLayerOpsWithSelection(sb);
                ok &= TestQuickSelect(sb);
                ok &= TestLassoRasterize(sb);
                ok &= TestGradient(sb);
                ok &= TestEraser(sb);
                ok &= TestMarqueeSelect(sb);
                ok &= TestSelectionInvertAll(sb);

                // 7) 清理校验：自检不得遗留 Assets/MaskPainter/Masks 文件，也不得写 audit.log
                bool grayGone = string.IsNullOrEmpty(grayPath) || (!File.Exists(grayPath) && !File.Exists(grayPath + ".meta"));
                bool colorGone = string.IsNullOrEmpty(colorPath) || (!File.Exists(colorPath) && !File.Exists(colorPath + ".meta"));
                bool color2Gone = string.IsNullOrEmpty(colorPath2) || (!File.Exists(colorPath2) && !File.Exists(colorPath2 + ".meta"));
                var leftovers = new List<string>();
                if (Directory.Exists(masksDir))
                {
                    foreach (string file in Directory.GetFiles(masksDir))
                    {
                        if (!masksBefore.Contains(file)) leftovers.Add(Path.GetFileName(file));
                    }
                }
                bool auditUnchanged = File.Exists(auditPath) == auditBefore &&
                                      (!auditBefore || File.GetLastWriteTimeUtc(auditPath) == auditTimeBefore);
                bool cleanupOk = grayGone && colorGone && color2Gone && leftovers.Count == 0 && auditUnchanged;
                sb.AppendLine("Cleanup: " + (cleanupOk ? "PASS" : "FAIL") + " leftovers=" + leftovers.Count + " audit=" + (auditUnchanged ? "untouched" : "changed"));
                ok &= cleanupOk;
            }
            catch (Exception ex)
            {
                ok = false;
                sb.AppendLine("Exception: " + ex.GetType().Name + ": " + ex.Message);
            }
            finally
            {
                DeleteAssetIfExists(grayPath);
                DeleteAssetIfExists(colorPath);
                DeleteAssetIfExists(colorPath2);
                Debug.Log("[MaskPainter] SelfTest " + (ok ? "PASS" : "FAIL") + "\n" + sb);
            }
        }

        private static void DeleteAssetIfExists(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            if (File.Exists(path)) AssetDatabase.DeleteAsset(path);
        }

        // ------------------------------------------------------------
        // v0.9.0 新增算法自检（纯 CPU，不触碰资产/文件）
        // ------------------------------------------------------------

        private static Vector2 PixelCenterUv(float px, float py, int size)
        {
            return new Vector2(px / size, py / size);
        }

        private static int CountNonZeroAlpha(Color32[] pixels)
        {
            if (pixels == null) return 0;
            int count = 0;
            for (int i = 0; i < pixels.Length; i++)
            {
                if (pixels[i].a != 0) count++;
            }
            return count;
        }

        private static int CountPartialCoverage(byte[] selection)
        {
            if (selection == null) return 0;
            int count = 0;
            for (int i = 0; i < selection.Length; i++)
            {
                if (selection[i] > 0 && selection[i] < 255) count++;
            }
            return count;
        }

        private static bool AllZero(Color32[] pixels)
        {
            if (pixels == null) return false;
            for (int i = 0; i < pixels.Length; i++)
            {
                if (pixels[i].r != 0 || pixels[i].g != 0 || pixels[i].b != 0 || pixels[i].a != 0) return false;
            }
            return true;
        }

        private static bool ColorNear(Color32 a, Color32 b, int tolerance)
        {
            return Mathf.Abs(a.r - b.r) <= tolerance && Mathf.Abs(a.g - b.g) <= tolerance &&
                   Mathf.Abs(a.b - b.b) <= tolerance && Mathf.Abs(a.a - b.a) <= tolerance;
        }

        private static bool SameBytes(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i]) return false;
            }
            return true;
        }

        /// <summary>
        /// 画笔选区裁剪：selectionMask 左半区 255、x=16 列 128、右半区 0。
        /// 验证选区外（即使被笔刷覆盖且预填了颜色）不变、选区内正常着色、边界 alpha 按 128/255 减弱；选区长度不符时回退旧行为（不裁剪）。
        /// </summary>
        private static bool TestBrushSelectionClip(StringBuilder sb)
        {
            const int size = 32;
            var clip = new byte[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    clip[y * size + x] = x < 16 ? (byte)255 : (x == 16 ? (byte)128 : (byte)0);
                }
            }
            var settings = new MaskBrushSettings
            {
                radiusPixels = 5f,
                strength = 1f,
                hardness = 1f,
                color = new Color32(255, 0, 0, 255),
                selectionMask = clip
            };

            // 1) 选区外：整笔落在右半区（x 19..29 覆盖度均为 0），预填像素也不能被改动
            var outsidePixels = new Color32[size * size];
            outsidePixels[16 * size + 24] = new Color32(10, 20, 30, 200);
            MaskPainterBrush.PaintUV(outsidePixels, size, size, PixelCenterUv(24.5f, 16.5f, size), PixelCenterUv(24.5f, 16.5f, size), false, settings);
            Color32 outsideKeep = outsidePixels[16 * size + 24];
            bool outsideOk = outsideKeep.r == 10 && outsideKeep.g == 20 && outsideKeep.b == 30 && outsideKeep.a == 200 &&
                             CountNonZeroAlpha(outsidePixels) == 1;

            // 2) 选区边界：笔刷中心压在 x=16（覆盖度 128）列上
            //    选区内 x=15 满覆盖 -> (255,0,0,a=255)；边界 x=16 -> alpha=1*(128/255) -> a=128；选区外 x=17 跳过 -> 0
            //    x=18 / x=20 虽被笔刷覆盖（位于选区外）且预填了颜色，必须保持原样
            var edgePixels = new Color32[size * size];
            edgePixels[16 * size + 18] = new Color32(10, 20, 30, 200);
            edgePixels[16 * size + 20] = new Color32(10, 20, 30, 200);
            MaskPainterBrush.PaintUV(edgePixels, size, size, PixelCenterUv(16.5f, 16.5f, size), PixelCenterUv(16.5f, 16.5f, size), false, settings);
            Color32 edgeInside = edgePixels[16 * size + 15];
            Color32 edgeBoundary = edgePixels[16 * size + 16];
            Color32 edgeOutside = edgePixels[16 * size + 17];
            Color32 edgePrefillA = edgePixels[16 * size + 18];
            Color32 edgePrefillB = edgePixels[16 * size + 20];
            bool edgeOk = edgeInside.r == 255 && edgeInside.g == 0 && edgeInside.b == 0 && edgeInside.a == 255 &&
                          edgeBoundary.r == 255 && edgeBoundary.g == 0 && edgeBoundary.b == 0 && edgeBoundary.a == 128 &&
                          edgeOutside.r == 0 && edgeOutside.g == 0 && edgeOutside.b == 0 && edgeOutside.a == 0 &&
                          edgePrefillA.r == 10 && edgePrefillA.g == 20 && edgePrefillA.b == 30 && edgePrefillA.a == 200 &&
                          edgePrefillB.r == 10 && edgePrefillB.g == 20 && edgePrefillB.b == 30 && edgePrefillB.a == 200;

            // 3) 选区内：笔刷完全落在左半区，中心满覆盖且向右不泄漏
            var insidePixels = new Color32[size * size];
            MaskPainterBrush.PaintUV(insidePixels, size, size, PixelCenterUv(8.5f, 16.5f, size), PixelCenterUv(8.5f, 16.5f, size), false, settings);
            Color32 insideCenter = insidePixels[16 * size + 8];
            bool insideLeak = false;
            for (int y = 0; y < size && !insideLeak; y++)
            {
                for (int x = 14; x < size; x++)
                {
                    if (insidePixels[y * size + x].a != 0)
                    {
                        insideLeak = true;
                        break;
                    }
                }
            }
            bool insideOk = insideCenter.r == 255 && insideCenter.g == 0 && insideCenter.b == 0 && insideCenter.a == 255 && !insideLeak;

            // 4) 选区长度不匹配：视作没有选区（回退旧行为，不裁剪）
            var mismatch = new MaskBrushSettings
            {
                radiusPixels = 3f,
                strength = 1f,
                hardness = 1f,
                color = new Color32(0, 255, 0, 255),
                selectionMask = new byte[3]
            };
            var mismatchPixels = new Color32[16 * 16];
            MaskPainterBrush.PaintUV(mismatchPixels, 16, 16, PixelCenterUv(14.5f, 8.5f, 16), PixelCenterUv(14.5f, 8.5f, 16), false, mismatch);
            Color32 mismatchCenter = mismatchPixels[8 * 16 + 14];
            bool mismatchOk = mismatchCenter.r == 0 && mismatchCenter.g == 255 && mismatchCenter.b == 0 && mismatchCenter.a == 255;

            bool ok = outsideOk && edgeOk && insideOk && mismatchOk;
            sb.AppendLine("BrushSelectionClip: " + (ok ? "PASS" : "FAIL") +
                          " outside=" + outsideOk +
                          " edge=" + edgeOk + " (inside a=" + edgeInside.a + ", boundary a=" + edgeBoundary.a + ", outside a=" + edgeOutside.a + ")" +
                          " inside=" + insideOk +
                          " mismatchFallback=" + mismatchOk);
            return ok;
        }

        /// <summary>
        /// 选区裁剪的 Invert / Clear：选区外不变、选区内变化；Invert 半覆盖 lerp(old, 255-old, cov) 且保持 alpha、透明像素保持透明；
        /// Clear 半覆盖按 alpha*(1-cov) 衰减、归零时 RGB 一并清零；选区长度不符回退整层旧行为。
        /// </summary>
        private static bool TestLayerOpsWithSelection(StringBuilder sb)
        {
            const int size = 16;
            var sel = new byte[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    sel[y * size + x] = x < 8 ? (byte)255 : (x == 8 ? (byte)128 : (byte)0);
                }
            }

            // Invert：预填 (10,20,30,a=200)；x<8 满反相 -> (245,235,225,200)；x=8 半覆盖 -> (128,128,128,200)；x=10 预填 (40,50,60,200) 不变
            var invertPixels = new Color32[size * size];
            for (int i = 0; i < invertPixels.Length; i++) invertPixels[i] = new Color32(10, 20, 30, 200);
            invertPixels[0 * size + 0] = new Color32(10, 20, 30, 0);
            invertPixels[0 * size + 10] = new Color32(40, 50, 60, 200);
            MaskPainterBrush.Invert(invertPixels, sel);
            Color32 invInside = invertPixels[5 * size + 3];
            Color32 invEdge = invertPixels[5 * size + 8];
            Color32 invOutside = invertPixels[0 * size + 10];
            Color32 invTransparent = invertPixels[0 * size + 0];
            bool invertOk = invInside.r == 245 && invInside.g == 235 && invInside.b == 225 && invInside.a == 200 &&
                            invEdge.r == 128 && invEdge.g == 128 && invEdge.b == 128 && invEdge.a == 200 &&
                            invOutside.r == 40 && invOutside.g == 50 && invOutside.b == 60 && invOutside.a == 200 &&
                            invTransparent.r == 10 && invTransparent.g == 20 && invTransparent.b == 30 && invTransparent.a == 0;
            for (int y = 0; y < size && invertOk; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    if (x == 0 && y == 0) continue;
                    if (x == 10 && y == 0) continue;
                    Color32 c = invertPixels[y * size + x];
                    if (x < 8) invertOk &= c.r == 245 && c.g == 235 && c.b == 225 && c.a == 200;
                    else if (x == 8) invertOk &= c.r == 128 && c.g == 128 && c.b == 128 && c.a == 200;
                    else invertOk &= c.r == 10 && c.g == 20 && c.b == 30 && c.a == 200;
                }
            }
            var invertFallback = new Color32[] { new Color32(10, 20, 30, 0), new Color32(10, 20, 30, 128), new Color32(10, 20, 30, 255) };
            MaskPainterBrush.Invert(invertFallback, new byte[2]);
            bool invertFallbackOk = invertFallback[0].a == 0 && invertFallback[0].r == 10 &&
                                    invertFallback[1].r == 245 && invertFallback[1].g == 235 && invertFallback[1].b == 225 && invertFallback[1].a == 128 &&
                                    invertFallback[2].r == 245 && invertFallback[2].g == 235 && invertFallback[2].b == 225 && invertFallback[2].a == 255;

            // Clear：预填 (100,150,200,a=200)；x<8 清为 (0,0,0,0)；x=8 半覆盖 -> 200*127/255≈100、
            // y=2 处 a=255 -> 127、y=0 处 a=1 -> 0 且 RGB 归零；x>8 保持不变
            var clearPixels = new Color32[size * size];
            for (int i = 0; i < clearPixels.Length; i++) clearPixels[i] = new Color32(100, 150, 200, 200);
            clearPixels[0 * size + 8] = new Color32(100, 150, 200, 1);
            clearPixels[2 * size + 8] = new Color32(100, 150, 200, 255);
            MaskPainterBrush.Clear(clearPixels, sel);
            bool clearOk = true;
            for (int y = 0; y < size && clearOk; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Color32 c = clearPixels[y * size + x];
                    if (x < 8) clearOk &= c.r == 0 && c.g == 0 && c.b == 0 && c.a == 0;
                    else if (x == 8)
                    {
                        if (y == 0) clearOk &= c.r == 0 && c.g == 0 && c.b == 0 && c.a == 0;
                        else if (y == 2) clearOk &= c.r == 100 && c.g == 150 && c.b == 200 && c.a == 127;
                        else clearOk &= c.r == 100 && c.g == 150 && c.b == 200 && c.a == 100;
                    }
                    else clearOk &= c.r == 100 && c.g == 150 && c.b == 200 && c.a == 200;
                }
            }
            var clearFallback = new Color32[] { new Color32(1, 2, 3, 4), new Color32(5, 6, 7, 8) };
            MaskPainterBrush.Clear(clearFallback, new byte[1]);
            bool clearFallbackOk = clearFallback[0].r == 0 && clearFallback[0].g == 0 && clearFallback[0].b == 0 && clearFallback[0].a == 0 &&
                                   clearFallback[1].r == 0 && clearFallback[1].g == 0 && clearFallback[1].b == 0 && clearFallback[1].a == 0;

            bool ok = invertOk && invertFallbackOk && clearOk && clearFallbackOk;
            sb.AppendLine("LayerOpsWithSelection: " + (ok ? "PASS" : "FAIL") +
                          " invert=" + invertOk + " (inside r=" + invInside.r + ", edge r=" + invEdge.r + ", outside r=" + invOutside.r + ", transparent a=" + invTransparent.a + ")" +
                          " clear=" + clearOk + " (x8 y1 a=" + clearPixels[1 * size + 8].a + ", x8 y2 a=" + clearPixels[2 * size + 8].a + ", x10 a=" + clearPixels[5 * size + 10].a + ")" +
                          " fallback=" + (invertFallbackOk && clearFallbackOk));
            return ok;
        }

        /// <summary>
        /// 快速选择：16x16 左红右蓝、种子在左侧；容差 0/32 只选左侧连续区域且不外溢蓝色；
        /// 软边缘自动增强外缘（x=8 得 74，蓝色区 0）；蓝墙阻断验证真实连续 BFS；多代表色（两区各播种）选全图；
        /// 无种子/种子覆盖度均 &lt;128/参数无效返回 null。
        /// </summary>
        private static bool TestQuickSelect(StringBuilder sb)
        {
            const int size = 16;
            var img = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    img[y * size + x] = x < 8 ? new Color32(255, 0, 0, 255) : new Color32(0, 0, 255, 255);
                }
            }
            var seeds = new byte[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < 8; x++) seeds[y * size + x] = 128; // 覆盖度 128 也视为种子（>=128）
            }

            int count0, count32, countAA;
            byte[] sel0 = MaskSelection.QuickSelect(img, size, size, seeds, 0, false, out count0);
            byte[] sel32 = MaskSelection.QuickSelect(img, size, size, seeds, 32, false, out count32);
            byte[] selAA = MaskSelection.QuickSelect(img, size, size, seeds, 32, true, out countAA);
            bool hardOk = sel0 != null && sel32 != null && selAA != null && count0 == 128 && count32 == 128 && countAA == 128;
            if (hardOk)
            {
                for (int y = 0; y < size && hardOk; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        int i = y * size + x;
                        if (x < 8) hardOk &= sel0[i] == 255 && sel32[i] == 255 && selAA[i] == 255;
                        else hardOk &= sel0[i] == 0 && sel32[i] == 0 && selAA[i] == 0;
                    }
                }
            }

            // 软边缘：x=8 为 (255,40,40)，与红 (255,0,0) 距离²=3200 > 32²=1024 不入选；
            // autoEnhance fringe=64（4096）：cov=round((1-(3200-1024)/(4096-1024))*254)=74；
            // x>=9 蓝色距红 130050 >= 4096 不加边缘，也不会因 x=8 未入选而向外扩散 -> 蓝色区保持 0。
            var softImg = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    softImg[y * size + x] = x < 8 ? new Color32(255, 0, 0, 255) : (x == 8 ? new Color32(255, 40, 40, 255) : new Color32(0, 0, 255, 255));
                }
            }
            int softCount, softStrictCount;
            byte[] softSel = MaskSelection.QuickSelect(softImg, size, size, seeds, 32, true, out softCount);
            byte[] softStrict = MaskSelection.QuickSelect(softImg, size, size, seeds, 32, false, out softStrictCount);
            bool softOk = softSel != null && softStrict != null && softCount == 133 && softStrictCount == 128;
            if (softOk)
            {
                for (int y = 0; y < size && softOk; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        int i = y * size + x;
                        if (x < 8) softOk &= softSel[i] == 255;
                        else if (x == 8) softOk &= softSel[i] == 74 && softStrict[i] == 0;
                        else softOk &= softSel[i] == 0 && softStrict[i] == 0;
                    }
                }
            }

            // 连续性：红(0..5) | 蓝(6..7) | 红(8..15)，只从左侧红播种；容差 0 只能选到左侧 6 列（96 像素），不能越过蓝墙选到右侧红
            var wallImg = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    wallImg[y * size + x] = x < 6 ? new Color32(255, 0, 0, 255) : (x < 8 ? new Color32(0, 0, 255, 255) : new Color32(255, 0, 0, 255));
                }
            }
            var wallSeeds = new byte[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < 6; x++) wallSeeds[y * size + x] = 255;
            }
            int wallCount;
            byte[] wallSel = MaskSelection.QuickSelect(wallImg, size, size, wallSeeds, 0, false, out wallCount);
            bool wallOk = wallSel != null && wallCount == 96 && wallSel[0] == 255 && wallSel[9 * size + 10] == 0;

            // 多代表色聚类：在左红/右蓝两区各播种（x=0 与 x=15 两列），容差 0 应选全图 256（红、蓝各一个代表色）
            var edgeSeeds = new byte[size * size];
            for (int y = 0; y < size; y++)
            {
                edgeSeeds[y * size + 0] = 255;
                edgeSeeds[y * size + 15] = 255;
            }
            int bothCount;
            byte[] bothSel = MaskSelection.QuickSelect(img, size, size, edgeSeeds, 0, false, out bothCount);
            bool bothOk = bothSel != null && bothCount == 256 && bothSel[9 * size + 3] == 255 && bothSel[9 * size + 12] == 255;

            // 无效输入：无种子 / 种子覆盖度均 <128 / 空数组 / 长度不符
            int invalidCount = 7;
            var lowSeeds = new byte[size * size];
            for (int i = 0; i < lowSeeds.Length; i++) lowSeeds[i] = 127;
            bool invalidOk = MaskSelection.QuickSelect(img, size, size, new byte[size * size], 32, true, out invalidCount) == null && invalidCount == 0;
            invalidCount = 7;
            invalidOk &= MaskSelection.QuickSelect(img, size, size, lowSeeds, 32, true, out invalidCount) == null && invalidCount == 0;
            invalidCount = 7;
            invalidOk &= MaskSelection.QuickSelect(null, size, size, seeds, 32, true, out invalidCount) == null && invalidCount == 0;
            invalidCount = 7;
            invalidOk &= MaskSelection.QuickSelect(img, size, size, new byte[10], 32, true, out invalidCount) == null && invalidCount == 0;

            bool ok = hardOk && softOk && wallOk && bothOk && invalidOk;
            sb.AppendLine("QuickSelect: " + (ok ? "PASS" : "FAIL") +
                          " hard(0/32/AA)=" + count0 + "/" + count32 + "/" + countAA + "=" + hardOk +
                          " soft=" + softCount + " fringe=" + (softSel != null ? softSel[8 * size + 8] : -1) + " strict=" + softStrictCount + "=" + softOk +
                          " continuity=" + wallCount + "=" + wallOk +
                          " twoColorSeeds=" + bothCount + "=" + bothOk +
                          " invalid=" + invalidOk);
            return ok;
        }

        /// <summary>
        /// 套索光栅化：16x16 矩形 0.25..0.75（AA/二进制内部 255、计数 64，对齐像素边界时无部分值）；
        /// 偏移 0.5px 的矩形验证 AA 部分覆盖（边界 128、角点 64、内部 255、部分值 32 个）与二进制无部分值；
        /// 羽化 2px 后外部出现部分覆盖且总覆盖度守恒；菱形/凹 L/越界裁剪/无效输入。
        /// </summary>
        private static bool TestLassoRasterize(StringBuilder sb)
        {
            const int size = 16;
            var rect = new List<Vector2>
            {
                new Vector2(0.25f, 0.25f),
                new Vector2(0.75f, 0.25f),
                new Vector2(0.75f, 0.75f),
                new Vector2(0.25f, 0.75f)
            };
            int aaCount, binCount;
            byte[] aaSel = MaskSelection.RasterizePolygon(rect, size, size, true, 0f, out aaCount);
            byte[] binSel = MaskSelection.RasterizePolygon(rect, size, size, false, 0f, out binCount);
            bool alignedOk = aaSel != null && binSel != null && aaCount == 64 && binCount == 64 &&
                             CountPartialCoverage(aaSel) == 0 && CountPartialCoverage(binSel) == 0;
            if (alignedOk)
            {
                for (int y = 0; y < size && alignedOk; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        byte expected = (x >= 4 && x < 12 && y >= 4 && y < 12) ? (byte)255 : (byte)0;
                        alignedOk &= aaSel[y * size + x] == expected && binSel[y * size + x] == expected;
                    }
                }
            }

            // 0.25..0.75 在 16x16 上恰好落在像素边界（4 与 12）上：正确的面积覆盖 AA 不会产生部分值
            // （边界像素要么全内要么全外）。这里再测整体偏移 0.5px 的矩形：内部(5..11) 255、边界(4/12) 128、
            // 四角(4,4) 64、外部 0；AA 计数 64，二进制按像素中心（半开区间）得 72 且无部分值。
            float shift = 0.5f / size;
            var shiftedRect = new List<Vector2>
            {
                new Vector2(0.25f + shift, 0.25f + shift),
                new Vector2(0.75f + shift, 0.25f + shift),
                new Vector2(0.75f + shift, 0.75f + shift),
                new Vector2(0.25f + shift, 0.75f + shift)
            };
            int shiftedAACount, shiftedBinCount;
            byte[] shiftedAASel = MaskSelection.RasterizePolygon(shiftedRect, size, size, true, 0f, out shiftedAACount);
            byte[] shiftedBinSel = MaskSelection.RasterizePolygon(shiftedRect, size, size, false, 0f, out shiftedBinCount);
            int partialAACount = CountPartialCoverage(shiftedAASel);
            bool shiftedAAOk = shiftedAASel != null && shiftedAASel.Length == size * size && shiftedAACount == 64 && partialAACount == 32;
            if (shiftedAAOk)
            {
                for (int y = 0; y < size && shiftedAAOk; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float xw = (x == 4 || x == 12) ? 0.5f : ((x > 4 && x < 12) ? 1f : 0f);
                        float yw = (y == 4 || y == 12) ? 0.5f : ((y > 4 && y < 12) ? 1f : 0f);
                        byte expected = (byte)Mathf.Clamp(Mathf.RoundToInt(255f * xw * yw), 0, 255);
                        shiftedAAOk &= shiftedAASel[y * size + x] == expected;
                    }
                }
            }
            bool shiftedBinOk = shiftedBinSel != null && shiftedBinCount == 72 && CountPartialCoverage(shiftedBinSel) == 0;

            // 羽化 2px（对齐矩形 64 像素为基底）：内部 255；向内/向外平滑衰减；外部 row2=51、row3=102 出现部分覆盖；总覆盖度守恒 -> Count≈64
            int featherCount;
            byte[] featherSel = MaskSelection.RasterizePolygon(rect, size, size, true, 2f, out featherCount);
            bool featherOk = featherSel != null && featherSel.Length == size * size && featherCount == 64 &&
                             featherSel[8 * size + 8] == 255 && featherSel[8 * size + 6] == 255 &&
                             featherSel[8 * size + 5] == 204 && featherSel[8 * size + 4] == 153 &&
                             featherSel[8 * size + 3] == 102 && featherSel[8 * size + 2] == 51 &&
                             featherSel[8 * size + 1] == 0 &&
                             featherSel[3 * size + 8] == 102 && featherSel[2 * size + 8] == 51 &&
                             featherSel[0] == 0 && featherSel[size * size - 1] == 0;

            // 负羽化等价于不羽化
            int negativeFeatherCount;
            byte[] negativeFeatherSel = MaskSelection.RasterizePolygon(rect, size, size, true, -3f, out negativeFeatherCount);
            bool negativeFeatherOk = negativeFeatherSel != null && aaSel != null && negativeFeatherCount == 64;
            if (negativeFeatherOk)
            {
                for (int i = 0; i < aaSel.Length && negativeFeatherOk; i++) negativeFeatherOk &= negativeFeatherSel[i] == aaSel[i];
            }

            // 菱形（AA）：理论面积 (0.8*16)^2/2 = 81.92 -> Count≈82；中心 255、外部 0、存在部分值
            var diamondPoly = new List<Vector2>
            {
                new Vector2(0.5f, 0.1f),
                new Vector2(0.9f, 0.5f),
                new Vector2(0.5f, 0.9f),
                new Vector2(0.1f, 0.5f)
            };
            int diamondCount;
            byte[] diamondSel = MaskSelection.RasterizePolygon(diamondPoly, size, size, true, 0f, out diamondCount);
            bool diamondOk = diamondSel != null && diamondCount >= 80 && diamondCount <= 84 &&
                             diamondSel[8 * size + 8] == 255 && diamondSel[0] == 0 && diamondSel[15 * size + 15] == 0 &&
                             CountPartialCoverage(diamondSel) > 0;

            // 凹多边形（L 形）：面积 108 像素；缺口处不得被填充
            var concavePoly = new List<Vector2>
            {
                new Vector2(2f / size, 2f / size),
                new Vector2(8f / size, 2f / size),
                new Vector2(8f / size, 8f / size),
                new Vector2(14f / size, 8f / size),
                new Vector2(14f / size, 14f / size),
                new Vector2(2f / size, 14f / size)
            };
            int concaveCount;
            byte[] concaveSel = MaskSelection.RasterizePolygon(concavePoly, size, size, true, 0f, out concaveCount);
            bool concaveOk = concaveSel != null && concaveCount == 108 &&
                             concaveSel[10 * size + 4] == 255 && concaveSel[10 * size + 10] == 255 &&
                             concaveSel[4 * size + 10] == 0 && concaveSel[0] == 0;

            // 越界多边形：左半在画布外（-0.25..0.25 -> x=-4..4），只填充 x=0..3 的 4 列、8 行 = 32 像素
            var offLeftPoly = new List<Vector2>
            {
                new Vector2(-0.25f, 0.25f),
                new Vector2(0.25f, 0.25f),
                new Vector2(0.25f, 0.75f),
                new Vector2(-0.25f, 0.75f)
            };
            int offLeftAACount, offLeftBinCount;
            byte[] offLeftAASel = MaskSelection.RasterizePolygon(offLeftPoly, size, size, true, 0f, out offLeftAACount);
            byte[] offLeftBinSel = MaskSelection.RasterizePolygon(offLeftPoly, size, size, false, 0f, out offLeftBinCount);
            bool offLeftOk = offLeftAASel != null && offLeftBinSel != null && offLeftAACount == 32 && offLeftBinCount == 32 &&
                             offLeftAASel[8 * size + 0] == 255 && offLeftAASel[8 * size + 3] == 255 && offLeftAASel[8 * size + 4] == 0 &&
                             offLeftBinSel[8 * size + 0] == 255 && offLeftBinSel[8 * size + 4] == 0;

            // 无效输入：null / 少于 3 点 / 宽高 <=0 / NaN
            int invalidCount = 7;
            bool invalidOk = MaskSelection.RasterizePolygon(null, size, size, true, 0f, out invalidCount) == null && invalidCount == 0;
            invalidCount = 7;
            var twoPoints = new List<Vector2> { new Vector2(0.2f, 0.2f), new Vector2(0.8f, 0.8f) };
            invalidOk &= MaskSelection.RasterizePolygon(twoPoints, size, size, true, 0f, out invalidCount) == null && invalidCount == 0;
            invalidCount = 7;
            invalidOk &= MaskSelection.RasterizePolygon(rect, 0, size, true, 0f, out invalidCount) == null && invalidCount == 0;
            invalidCount = 7;
            var nanPoly = new List<Vector2> { new Vector2(float.NaN, 0.2f), new Vector2(0.8f, 0.2f), new Vector2(0.8f, 0.8f) };
            invalidOk &= MaskSelection.RasterizePolygon(nanPoly, size, size, true, 0f, out invalidCount) == null && invalidCount == 0;

            bool ok = alignedOk && shiftedAAOk && shiftedBinOk && featherOk && negativeFeatherOk &&
                      diamondOk && concaveOk && offLeftOk && invalidOk;
            sb.AppendLine("LassoRasterize: " + (ok ? "PASS" : "FAIL") +
                          " aligned(AA/bin)=" + aaCount + "/" + binCount + "=" + alignedOk +
                          " shiftedAA=" + shiftedAACount + " partial=" + partialAACount + "=" + shiftedAAOk +
                          " shiftedBin=" + shiftedBinCount + "=" + shiftedBinOk +
                          " feather2=" + featherCount + " (row2=" + (featherSel != null ? featherSel[2 * size + 8] : -1) + ", row3=" + (featherSel != null ? featherSel[3 * size + 8] : -1) + ", row4=" + (featherSel != null ? featherSel[4 * size + 8] : -1) + ")=" + featherOk +
                          " negativeFeather=" + negativeFeatherOk +
                          " diamond=" + diamondCount + "=" + diamondOk +
                          " concaveL=" + concaveCount + "=" + concaveOk +
                          " clipped=" + offLeftAACount + "/" + offLeftBinCount + "=" + offLeftOk +
                          " invalid=" + invalidOk);
            return ok;
        }

        /// <summary>
        /// 渐变数学：16x16 线性 FG→BG 端色/中点、黑→白、FG→透明（末端 alpha 0）、BG→透明、反向、不透明度、
        /// 径向/角度/反射/菱形关键点、零长度回退、FG→BG 两端强制不透明、选区裁剪（选区外 alpha=0、nonZeroCount 合理、半覆盖 alpha 取整）、长度不符回退不裁剪。
        /// </summary>
        private static bool TestGradient(StringBuilder sb)
        {
            const int size = 16;
            var red = new Color32(255, 0, 0, 255);
            var blue = new Color32(0, 0, 255, 255);
            var linear = new MaskGradient.GradientSettings
            {
                type = MaskGradient.TypeLinear,
                preset = MaskGradient.PresetForegroundToBackground,
                reverse = false,
                opacity = 1f,
                foreground = red,
                background = blue
            };
            Vector2 start = new Vector2(0f, 0f);
            Vector2 end = new Vector2(10f, 0f);

            // 1) 线性 FG→BG：Evaluate 端点/中点/越界钳制/离轴不变
            Color32 linStart = MaskGradient.Evaluate(0f, 0f, start, end, linear);
            Color32 linMid = MaskGradient.Evaluate(5f, 0f, start, end, linear);
            Color32 linEnd = MaskGradient.Evaluate(10f, 0f, start, end, linear);
            Color32 linBefore = MaskGradient.Evaluate(-5f, 0f, start, end, linear);
            Color32 linAfter = MaskGradient.Evaluate(15f, 0f, start, end, linear);
            Color32 linOffAxis = MaskGradient.Evaluate(5f, 7f, start, end, linear);
            bool linearEvalOk = ColorNear(linStart, red, 0) && ColorNear(linEnd, blue, 0) &&
                                ColorNear(linMid, new Color32(128, 0, 128, 255), 0) &&
                                ColorNear(linBefore, red, 0) && ColorNear(linAfter, blue, 0) &&
                                ColorNear(linOffAxis, linMid, 0);

            // 起点/终点落在首末像素中心：16x16 线性渐变首像素=FG、末像素=BG；x=7/8 关于中点对称；
            // 中点可精确验证：Evaluate(start→end 中点) 得 (128,0,128)；像素 7/8 得 (136,0,119)/(119,0,136)。
            Vector2 startUv = new Vector2(0.5f / size, 0.5f);
            Vector2 endUv = new Vector2(15.5f / size, 0.5f);
            int linearCount;
            Color32[] linearPixels = MaskGradient.BuildLayerPixels(size, size, startUv, endUv, linear, null, out linearCount);
            bool linearBuildOk = linearPixels != null && linearPixels.Length == size * size && linearCount == 256;
            if (linearBuildOk)
            {
                linearBuildOk = ColorNear(linearPixels[8 * size + 0], red, 0) &&
                                ColorNear(linearPixels[8 * size + 15], blue, 0) &&
                                ColorNear(linearPixels[8 * size + 7], new Color32(136, 0, 119, 255), 1) &&
                                ColorNear(linearPixels[8 * size + 8], new Color32(119, 0, 136, 255), 1) &&
                                ColorNear(linearPixels[0], linearPixels[15 * size], 0);
            }

            // 2) 黑→白预设（忽略前景/背景）：中点 128 灰阶；首 0、末 255
            var blackWhite = linear;
            blackWhite.preset = MaskGradient.PresetBlackToWhite;
            blackWhite.foreground = new Color32(1, 2, 3, 4);
            blackWhite.background = new Color32(5, 6, 7, 8);
            Color32 bwMid = MaskGradient.Evaluate(5f, 0f, start, end, blackWhite);
            int bwCount;
            Color32[] bwPixels = MaskGradient.BuildLayerPixels(size, size, startUv, endUv, blackWhite, null, out bwCount);
            bool blackWhiteOk = ColorNear(bwMid, new Color32(128, 128, 128, 255), 1) && bwCount == 256 &&
                                bwPixels != null && bwPixels.Length == size * size;
            if (blackWhiteOk)
            {
                blackWhiteOk = ColorNear(bwPixels[8 * size + 0], new Color32(0, 0, 0, 255), 1) &&
                               ColorNear(bwPixels[8 * size + 15], new Color32(255, 255, 255, 255), 1) &&
                               ColorNear(bwPixels[8 * size + 7], new Color32(119, 119, 119, 255), 1) &&
                               ColorNear(bwPixels[8 * size + 8], new Color32(136, 136, 136, 255), 1);
            }

            // 3) FG→透明：起点强制不透明（即使 FG.a=100）、中点 alpha=128、末端 alpha=0；末端像素输出全 0 且不计 nonZeroCount
            var fade = linear;
            fade.preset = MaskGradient.PresetForegroundToTransparent;
            fade.foreground = new Color32(255, 0, 0, 100);
            Color32 fadeStart = MaskGradient.Evaluate(0f, 0f, start, end, fade);
            Color32 fadeMid = MaskGradient.Evaluate(5f, 0f, start, end, fade);
            Color32 fadeEnd = MaskGradient.Evaluate(10f, 0f, start, end, fade);
            int fadeCount;
            Color32[] fadePixels = MaskGradient.BuildLayerPixels(size, size, startUv, endUv, fade, null, out fadeCount);
            bool fadeOk = fadeStart.a == 255 && fadeStart.r == 255 && fadeStart.g == 0 && fadeStart.b == 0 &&
                          fadeMid.a == 128 && fadeMid.r == 255 && fadeMid.g == 0 && fadeMid.b == 0 &&
                          fadeEnd.a == 0 && fadeEnd.r == 0 && fadePixels != null && fadePixels.Length == size * size &&
                          fadeCount == 15 * size;
            if (fadeOk)
            {
                fadeOk = ColorNear(fadePixels[8 * size + 0], new Color32(255, 0, 0, 255), 0) &&
                         ColorNear(fadePixels[8 * size + 14], new Color32(255, 0, 0, 17), 0) &&
                         fadePixels[8 * size + 15].a == 0 && fadePixels[8 * size + 15].r == 0;
            }

            // 4) BG→透明（起点强制 BG 不透明，忽略 FG）
            var bgFade = linear;
            bgFade.preset = MaskGradient.PresetBackgroundToTransparent;
            bgFade.foreground = red;
            bgFade.background = new Color32(0, 255, 0, 77);
            Color32 bgFadeStart = MaskGradient.Evaluate(0f, 0f, start, end, bgFade);
            Color32 bgFadeMid = MaskGradient.Evaluate(5f, 0f, start, end, bgFade);
            Color32 bgFadeEnd = MaskGradient.Evaluate(10f, 0f, start, end, bgFade);
            bool bgFadeOk = bgFadeStart.r == 0 && bgFadeStart.g == 255 && bgFadeStart.b == 0 && bgFadeStart.a == 255 &&
                            bgFadeMid.r == 0 && bgFadeMid.g == 255 && bgFadeMid.b == 0 && bgFadeMid.a == 128 &&
                            bgFadeEnd.a == 0;

            // 5) 反向：交换两端颜色；FG→透明反向则起点透明、终点不透明
            var reverse = linear;
            reverse.reverse = true;
            Color32 revStart = MaskGradient.Evaluate(0f, 0f, start, end, reverse);
            Color32 revMid = MaskGradient.Evaluate(5f, 0f, start, end, reverse);
            Color32 revEnd = MaskGradient.Evaluate(10f, 0f, start, end, reverse);
            var fadeReverse = fade;
            fadeReverse.reverse = true;
            Color32 fadeRevStart = MaskGradient.Evaluate(0f, 0f, start, end, fadeReverse);
            Color32 fadeRevEnd = MaskGradient.Evaluate(10f, 0f, start, end, fadeReverse);
            int reverseCount;
            Color32[] reversePixels = MaskGradient.BuildLayerPixels(size, size, startUv, endUv, reverse, null, out reverseCount);
            bool reverseOk = ColorNear(revStart, blue, 0) && ColorNear(revEnd, red, 0) &&
                             ColorNear(revMid, new Color32(128, 0, 128, 255), 0) &&
                             fadeRevStart.a == 0 && fadeRevEnd.a == 255 &&
                             reverseCount == 256 && reversePixels != null && reversePixels.Length == size * size;
            if (reverseOk)
            {
                reverseOk = ColorNear(reversePixels[8 * size + 0], blue, 0) && ColorNear(reversePixels[8 * size + 15], red, 0);
            }

            // 6) 不透明度：0.5 时 alpha=128（四舍五入），RGB 不变；>1 钳制为 1；0 时全透明零数组
            var half = blackWhite;
            half.opacity = 0.5f;
            Color32 halfStart = MaskGradient.Evaluate(0f, 0f, start, end, half);
            Color32 halfMid = MaskGradient.Evaluate(5f, 0f, start, end, half);
            Color32 halfEnd = MaskGradient.Evaluate(10f, 0f, start, end, half);
            var overOpacity = blackWhite;
            overOpacity.opacity = 2f;
            Color32 overStart = MaskGradient.Evaluate(0f, 0f, start, end, overOpacity);
            var zeroOpacity = linear;
            zeroOpacity.opacity = 0f;
            int zeroCount;
            Color32[] zeroPixels = MaskGradient.BuildLayerPixels(size, size, startUv, endUv, zeroOpacity, null, out zeroCount);
            bool opacityOk = halfStart.a == 128 && halfMid.a == 128 && halfEnd.a == 128 &&
                             halfStart.r == 0 && halfEnd.r == 255 &&
                             ColorNear(halfMid, new Color32(128, 128, 128, 128), 1) &&
                             overStart.a == 255 &&
                             zeroPixels != null && zeroPixels.Length == size * size && zeroCount == 0 && AllZero(zeroPixels);

            // 7) 径向：start=(8,8), end=(12,8)，半径 4
            var radial = blackWhite;
            radial.type = MaskGradient.TypeRadial;
            Vector2 center = new Vector2(8f, 8f);
            Vector2 handle = new Vector2(12f, 8f);
            Color32 radialStart = MaskGradient.Evaluate(8f, 8f, center, handle, radial);
            Color32 radialMid = MaskGradient.Evaluate(10f, 8f, center, handle, radial);
            Color32 radialEnd = MaskGradient.Evaluate(12f, 8f, center, handle, radial);
            Color32 radialDown = MaskGradient.Evaluate(8f, 12f, center, handle, radial);
            Color32 radialUp = MaskGradient.Evaluate(8f, 4f, center, handle, radial);
            Color32 radialFar = MaskGradient.Evaluate(20f, 8f, center, handle, radial);
            Color32 radialDiag = MaskGradient.Evaluate(10f, 10f, center, handle, radial);
            bool radialOk = radialStart.r == 0 && radialMid.r == 128 && radialEnd.r == 255 &&
                            radialDown.r == 255 && radialUp.r == 255 && radialFar.r == 255 &&
                            Mathf.Abs(radialDiag.r - 180) <= 1;

            // 8) 角度：从 start→end（向右）开始逆时针扫一圈；右=0、下(y+)=1/4、左=1/2、上(y-)=3/4、右下=1/8
            var angular = blackWhite;
            angular.type = MaskGradient.TypeAngular;
            Color32 angular0 = MaskGradient.Evaluate(12f, 8f, center, handle, angular);
            Color32 angularQuarter = MaskGradient.Evaluate(8f, 12f, center, handle, angular);
            Color32 angularHalf = MaskGradient.Evaluate(4f, 8f, center, handle, angular);
            Color32 angularThreeQuarter = MaskGradient.Evaluate(8f, 4f, center, handle, angular);
            Color32 angularEighth = MaskGradient.Evaluate(10f, 10f, center, handle, angular);
            bool angularOk = angular0.r == 0 &&
                             Mathf.Abs(angularQuarter.r - 64) <= 1 &&
                             angularHalf.r == 128 &&
                             Mathf.Abs(angularThreeQuarter.r - 191) <= 1 &&
                             Mathf.Abs(angularEighth.r - 32) <= 1;

            // 9) 反射：起点两侧镜像；右 1、左 1、起点 0；垂直方向 0
            var reflected = blackWhite;
            reflected.type = MaskGradient.TypeReflected;
            Color32 reRight = MaskGradient.Evaluate(12f, 8f, center, handle, reflected);
            Color32 reLeft = MaskGradient.Evaluate(4f, 8f, center, handle, reflected);
            Color32 reStart = MaskGradient.Evaluate(8f, 8f, center, handle, reflected);
            Color32 reMidRight = MaskGradient.Evaluate(10f, 8f, center, handle, reflected);
            Color32 reMidLeft = MaskGradient.Evaluate(6f, 8f, center, handle, reflected);
            Color32 reDown = MaskGradient.Evaluate(8f, 12f, center, handle, reflected);
            Color32 reUp = MaskGradient.Evaluate(8f, 4f, center, handle, reflected);
            bool reflectedOk = reRight.r == 255 && reLeft.r == 255 && reStart.r == 0 &&
                               reMidRight.r == 128 && reMidLeft.r == 128 &&
                               reDown.r == 0 && reUp.r == 0;

            // 10) 菱形：|dx|+|dy| 归一化；沿轴与垂直方向等距
            var diamond = blackWhite;
            diamond.type = MaskGradient.TypeDiamond;
            Color32 diRight = MaskGradient.Evaluate(12f, 8f, center, handle, diamond);
            Color32 diStart = MaskGradient.Evaluate(8f, 8f, center, handle, diamond);
            Color32 diMid = MaskGradient.Evaluate(10f, 8f, center, handle, diamond);
            Color32 diDown = MaskGradient.Evaluate(8f, 12f, center, handle, diamond);
            Color32 diCorner = MaskGradient.Evaluate(10f, 10f, center, handle, diamond);
            Color32 di75 = MaskGradient.Evaluate(10f, 9f, center, handle, diamond);
            Color32 diHalfDown = MaskGradient.Evaluate(8f, 10f, center, handle, diamond);
            bool diamondOk = diRight.r == 255 && diStart.r == 0 && diMid.r == 128 && diDown.r == 255 &&
                             diCorner.r == 255 && Mathf.Abs(di75.r - 191) <= 1 && diHalfDown.r == 128;

            // 11) 渐变长度为 0：所有类型回退 t=0（reverse 时取 c1）
            bool tinyOk = true;
            for (int type = MaskGradient.TypeLinear; type <= MaskGradient.TypeDiamond; type++)
            {
                var tinySettings = linear;
                tinySettings.type = type;
                tinyOk &= ColorNear(MaskGradient.Evaluate(12f, 8f, center, center, tinySettings), red, 0);
            }
            var tinyReverse = linear;
            tinyReverse.type = MaskGradient.TypeRadial;
            tinyReverse.reverse = true;
            tinyOk &= ColorNear(MaskGradient.Evaluate(12f, 8f, center, center, tinyReverse), blue, 0);

            // 12) FG→BG 两端强制 alpha=255（忽略前景/背景自身 alpha）
            var opaquePreset = linear;
            opaquePreset.foreground = new Color32(255, 0, 0, 0);
            opaquePreset.background = new Color32(0, 0, 255, 0);
            Color32 opaqueStart = MaskGradient.Evaluate(0f, 0f, start, end, opaquePreset);
            Color32 opaqueEnd = MaskGradient.Evaluate(10f, 0f, start, end, opaquePreset);
            bool presetAlphaOk = opaqueStart.a == 255 && opaqueEnd.a == 255 && opaqueStart.r == 255 && opaqueEnd.b == 255;

            // 13) 选区裁剪：左半 255、x=8 半覆盖 128、右侧 0；选区外 alpha=0 且不计入 nonZeroCount
            var selection = new byte[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    selection[y * size + x] = x < 8 ? (byte)255 : (x == 8 ? (byte)128 : (byte)0);
                }
            }
            int clipCount;
            Color32[] clipPixels = MaskGradient.BuildLayerPixels(size, size, startUv, endUv, linear, selection, out clipCount);
            bool clipOk = clipPixels != null && clipPixels.Length == size * size && clipCount == 9 * size;
            if (clipOk)
            {
                clipOk = ColorNear(clipPixels[8 * size + 0], red, 0) &&
                         ColorNear(clipPixels[8 * size + 7], new Color32(136, 0, 119, 255), 1) &&
                         clipPixels[8 * size + 8].a == 128 && clipPixels[8 * size + 8].r == 119 && clipPixels[8 * size + 8].b == 136 &&
                         clipPixels[8 * size + 9].a == 0 && clipPixels[8 * size + 9].r == 0 && clipPixels[8 * size + 9].g == 0 && clipPixels[8 * size + 9].b == 0;
            }

            // 选区半覆盖 alpha 乘覆盖度后再取整：FG→透明在 x=8 处 a=119 -> 119*128/255=59.73 -> 60
            int fadeClipCount;
            Color32[] fadeClipPixels = MaskGradient.BuildLayerPixels(size, size, startUv, endUv, fade, selection, out fadeClipCount);
            bool fadeClipOk = fadeClipPixels != null && fadeClipPixels.Length == size * size && fadeClipCount == 9 * size &&
                              fadeClipPixels[8 * size + 8].a == 60 && fadeClipPixels[8 * size + 8].r == 255 &&
                              fadeClipPixels[8 * size + 9].a == 0;

            // 选区长度不符：视作没有选区（不裁剪）
            int mismatchCount;
            Color32[] mismatchPixels = MaskGradient.BuildLayerPixels(size, size, startUv, endUv, linear, new byte[3], out mismatchCount);
            bool mismatchOk = mismatchPixels != null && mismatchPixels.Length == size * size && mismatchCount == 256 &&
                              mismatchPixels[8 * size + 9].a == 255 && mismatchPixels[8 * size + 9].r == 102 && mismatchPixels[8 * size + 9].b == 153;

            bool ok = linearEvalOk && linearBuildOk && blackWhiteOk && fadeOk && bgFadeOk && reverseOk && opacityOk &&
                      radialOk && angularOk && reflectedOk && diamondOk && tinyOk && presetAlphaOk &&
                      clipOk && fadeClipOk && mismatchOk;
            sb.AppendLine("GradientTests: " + (ok ? "PASS" : "FAIL") +
                          " linear=" + (linearEvalOk && linearBuildOk) +
                          " blackWhite=" + blackWhiteOk +
                          " fade=" + fadeOk + " (endA=" + fadeEnd.a + ", count=" + fadeCount + ")" +
                          " bgFade=" + bgFadeOk +
                          " reverse=" + reverseOk +
                          " opacity=" + opacityOk +
                          " radial=" + radialOk + " angular=" + angularOk + " reflected=" + reflectedOk + " diamond=" + diamondOk +
                          " tiny=" + tinyOk +
                          " presetAlpha=" + presetAlphaOk +
                          " selection=" + clipOk + " (count=" + clipCount + ", edge a=" + (clipPixels != null ? clipPixels[8 * size + 8].a : -1) + ")" +
                          " fadeSelection=" + fadeClipOk +
                          " mismatchFallback=" + mismatchOk);
            return ok;
        }

        /// <summary>
        /// 橡皮擦（v0.10.0）：与画笔共用软边/强度/硬度/插值/选区裁剪，只把混合改为 alpha 擦除：
        /// newA = round(oldA*(1-alpha))；newA&lt;=0 置 (0,0,0,0)，否则保留旧 RGB 只改 alpha；颜色不参与。
        /// 1) 红/蓝底 + 软笔刷（r=6, hardness=0.5）无选区：中心 alpha 归零、环带 d=4 由 255 衰减到 71 且保留旧 RGB、
        ///    透明像素擦后为 (0,0,0,0)、半透明 oldA=128 按公式变 96、远角/笔刷外逐像素不变、全图不出现画笔绿色。
        /// 2) 带 selectionMask（x&lt;16 满覆盖、x=16 为 128、x&gt;16 为 0）：选区外逐像素不变（含笔刷覆盖到的 x=17/20），
        ///    选区内满覆盖擦除、128 边界按比例衰减（d=0 -> 127，d=4 -> 162），选区长度不符回退不裁剪。
        /// 3) erase=false（显式）与默认（不赋 erase）逐像素一致，仍为旧 source-over 上色（不降低不透明度）。
        /// </summary>
        private static bool TestEraser(StringBuilder sb)
        {
            const int size = 32;
            Vector2 centerUv = PixelCenterUv(16.5f, 16.5f, size);

            // 1) 无选区：左红右蓝的不透明底，另预填一个透明像素与一个半透明像素（都在笔刷范围内）
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    pixels[y * size + x] = x < 16 ? new Color32(255, 0, 0, 255) : new Color32(0, 0, 255, 255);
                }
            }
            pixels[15 * size + 16] = new Color32(123, 45, 67, 0);   // 透明像素（d=1，被笔刷完全覆盖）
            pixels[21 * size + 16] = new Color32(50, 60, 70, 128); // 半透明像素（d=5，alpha≈0.2506 -> newA=96）
            var before = (Color32[])pixels.Clone();
            var eraseSettings = new MaskBrushSettings
            {
                radiusPixels = 6f,
                strength = 1f,
                hardness = 0.5f,
                color = new Color32(0, 255, 0, 255), // 橡皮擦不使用颜色；全图不应出现绿色
                erase = true
            };
            MaskPainterBrush.PaintUV(pixels, size, size, centerUv, centerUv, false, eraseSettings);

            Color32 center = pixels[16 * size + 16];      // 蓝，d=0 -> alpha=1 -> newA=0 -> (0,0,0,0)
            Color32 ringBlue = pixels[20 * size + 16];    // 蓝，d=4 -> alpha≈0.7231 -> newA=71，RGB 保留
            Color32 ringRed = pixels[16 * size + 12];     // 红，d=4 -> newA=71，RGB 保留
            Color32 farRed = pixels[0];                   // 远角未触及
            Color32 farBlue = pixels[size - 1];           // 远角未触及
            Color32 transparent = pixels[15 * size + 16]; // 透明像素 -> (0,0,0,0)
            Color32 semi = pixels[21 * size + 16];        // oldA=128, d=5 -> newA=96，RGB 保留
            bool centerOk = center.r == 0 && center.g == 0 && center.b == 0 && center.a == 0;
            bool ringOk = ringBlue.r == 0 && ringBlue.g == 0 && ringBlue.b == 255 && ringBlue.a == 71 &&
                          ringRed.r == 255 && ringRed.g == 0 && ringRed.b == 0 && ringRed.a == 71;
            bool farOk = farRed.r == 255 && farRed.g == 0 && farRed.b == 0 && farRed.a == 255 &&
                         farBlue.r == 0 && farBlue.g == 0 && farBlue.b == 255 && farBlue.a == 255;
            bool transparentOk = transparent.r == 0 && transparent.g == 0 && transparent.b == 0 && transparent.a == 0;
            bool semiOk = semi.r == 50 && semi.g == 60 && semi.b == 70 && semi.a == 96;
            bool noGreen = true;
            long alphaBefore = 0;
            long alphaAfter = 0;
            for (int i = 0; i < pixels.Length; i++)
            {
                if (pixels[i].r == 0 && pixels[i].g == 255 && pixels[i].b == 0) { noGreen = false; break; }
                alphaBefore += before[i].a;
                alphaAfter += pixels[i].a;
            }
            bool noGreenOk = noGreen;
            bool alphaDownOk = alphaAfter < alphaBefore;
            // 笔刷半径外（d > r）的像素必须逐像素不变
            bool untouchedOk = true;
            for (int y = 0; y < size && untouchedOk; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) - 16.5f;
                    float dy = (y + 0.5f) - 16.5f;
                    if (dx * dx + dy * dy <= 6f * 6f) continue;
                    int idx = y * size + x;
                    if (pixels[idx].r != before[idx].r || pixels[idx].g != before[idx].g ||
                        pixels[idx].b != before[idx].b || pixels[idx].a != before[idx].a)
                    {
                        untouchedOk = false;
                        break;
                    }
                }
            }
            bool unclippedOk = centerOk && ringOk && farOk && transparentOk && semiOk && noGreenOk && alphaDownOk && untouchedOk;

            // 2) 带选区：x<16 满覆盖、x=16 为 128、x>16 为 0；同样左红右蓝底
            var clip = new byte[size * size];
            var clipPixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    clip[y * size + x] = x < 16 ? (byte)255 : (x == 16 ? (byte)128 : (byte)0);
                    clipPixels[y * size + x] = x < 16 ? new Color32(255, 0, 0, 255) : new Color32(0, 0, 255, 255);
                }
            }
            clipPixels[5 * size + 5] = new Color32(10, 20, 30, 200); // 选区内但笔刷外：必须不变
            var clipBefore = (Color32[])clipPixels.Clone();
            var clipSettings = new MaskBrushSettings
            {
                radiusPixels = 6f,
                strength = 1f,
                hardness = 0.5f,
                color = new Color32(0, 255, 0, 255),
                selectionMask = clip,
                erase = true
            };
            MaskPainterBrush.PaintUV(clipPixels, size, size, centerUv, centerUv, false, clipSettings);
            Color32 clipInside = clipPixels[16 * size + 15];    // 红，cov=255，d=1 -> alpha=1 -> newA=0
            Color32 clipEdge = clipPixels[16 * size + 16];      // 蓝，cov=128，d=0 -> alpha=128/255 -> newA=127
            Color32 clipEdgeRing = clipPixels[20 * size + 16];  // 蓝，cov=128，d=4 -> newA=162
            Color32 clipRingRed = clipPixels[16 * size + 12];   // 红，cov=255，d=4 -> newA=71
            Color32 clipOutside = clipPixels[16 * size + 17];   // 蓝，cov=0，d=1 -> 不变 255
            Color32 clipOutside2 = clipPixels[16 * size + 20];  // 蓝，cov=0，d=4 -> 不变 255
            Color32 clipFar = clipPixels[5 * size + 5];         // 选区内笔刷外 -> 不变
            bool clipCoreOk = clipInside.r == 0 && clipInside.g == 0 && clipInside.b == 0 && clipInside.a == 0 &&
                              clipEdge.r == 0 && clipEdge.g == 0 && clipEdge.b == 255 && clipEdge.a == 127 &&
                              clipEdgeRing.r == 0 && clipEdgeRing.g == 0 && clipEdgeRing.b == 255 && clipEdgeRing.a == 162 &&
                              clipRingRed.r == 255 && clipRingRed.g == 0 && clipRingRed.b == 0 && clipRingRed.a == 71 &&
                              clipOutside.r == 0 && clipOutside.g == 0 && clipOutside.b == 255 && clipOutside.a == 255 &&
                              clipOutside2.r == 0 && clipOutside2.g == 0 && clipOutside2.b == 255 && clipOutside2.a == 255 &&
                              clipFar.r == 10 && clipFar.g == 20 && clipFar.b == 30 && clipFar.a == 200;
            // 选区外（x>16）整列逐像素不变；选区内但笔刷外（如 (0,0)）也不变
            bool clipOutsideAllOk = true;
            for (int y = 0; y < size && clipOutsideAllOk; y++)
            {
                for (int x = 17; x < size; x++)
                {
                    int idx = y * size + x;
                    Color32 c = clipPixels[idx];
                    Color32 b = clipBefore[idx];
                    if (c.r != b.r || c.g != b.g || c.b != b.b || c.a != b.a) { clipOutsideAllOk = false; break; }
                }
            }
            bool clipFarCornerOk = clipPixels[0].r == 255 && clipPixels[0].a == 255 &&
                                   clipPixels[size - 1].r == 0 && clipPixels[size - 1].b == 255 && clipPixels[size - 1].a == 255;

            // 选区长度不符：回退为不裁剪（与画笔/Invert/Clear 同一规则）
            var mismatchPixels = new Color32[16 * 16];
            for (int i = 0; i < mismatchPixels.Length; i++) mismatchPixels[i] = new Color32(0, 0, 255, 255);
            var mismatchSettings = new MaskBrushSettings
            {
                radiusPixels = 4f,
                strength = 1f,
                hardness = 1f,
                erase = true,
                selectionMask = new byte[3]
            };
            MaskPainterBrush.PaintUV(mismatchPixels, 16, 16, PixelCenterUv(8.5f, 8.5f, 16), PixelCenterUv(8.5f, 8.5f, 16), false, mismatchSettings);
            bool mismatchOk = mismatchPixels[8 * 16 + 8].a == 0 && mismatchPixels[0].a == 255;

            // 3) erase=false / 默认（不赋 erase）仍为旧 source-over 上色：红画在蓝底上，中心不透明红、环带半透明混合、alpha 不下降
            var explicitPixels = new Color32[size * size];
            var defaultPixels = new Color32[size * size];
            for (int i = 0; i < explicitPixels.Length; i++)
            {
                explicitPixels[i] = new Color32(0, 0, 255, 255);
                defaultPixels[i] = new Color32(0, 0, 255, 255);
            }
            var explicitSettings = new MaskBrushSettings
            {
                radiusPixels = 6f,
                strength = 1f,
                hardness = 0.5f,
                color = new Color32(255, 0, 0, 255),
                erase = false
            };
            var defaultSettings = new MaskBrushSettings
            {
                radiusPixels = 6f,
                strength = 1f,
                hardness = 0.5f,
                color = new Color32(255, 0, 0, 255)
            };
            MaskPainterBrush.PaintUV(explicitPixels, size, size, centerUv, centerUv, false, explicitSettings);
            MaskPainterBrush.PaintUV(defaultPixels, size, size, centerUv, centerUv, false, defaultSettings);
            bool defaultFalseOk = true;
            bool opaqueKept = true;
            for (int i = 0; i < explicitPixels.Length; i++)
            {
                Color32 e = explicitPixels[i];
                Color32 d = defaultPixels[i];
                if (e.r != d.r || e.g != d.g || e.b != d.b || e.a != d.a) { defaultFalseOk = false; break; }
                if (e.a != 255) opaqueKept = false;
            }
            Color32 paintCenter = explicitPixels[16 * size + 16];
            Color32 paintRing = explicitPixels[20 * size + 16]; // d=4, alpha≈0.7231：红*0.723 + 蓝*0.277 -> r≈184, b≈71
            bool repaintOk = paintCenter.r == 255 && paintCenter.g == 0 && paintCenter.b == 0 && paintCenter.a == 255 &&
                             paintRing.a == 255 && Mathf.Abs(paintRing.r - 184) <= 1 && paintRing.g == 0 && Mathf.Abs(paintRing.b - 71) <= 1;

            bool ok = unclippedOk && clipCoreOk && clipOutsideAllOk && clipFarCornerOk && mismatchOk &&
                      defaultFalseOk && opaqueKept && repaintOk;
            sb.AppendLine("Eraser: " + (ok ? "PASS" : "FAIL") +
                          " unclipped(centerA=" + center.a + ", ringA=" + ringBlue.a + "/" + ringRed.a +
                          ", semiA=" + semi.a + ", transparent=" + transparentOk + ", cornerA=" + farRed.a + "/" + farBlue.a +
                          ", noGreen=" + noGreenOk + ", alphaDown=" + alphaDownOk + ", untouched=" + untouchedOk + ")=" + unclippedOk +
                          " clip(inside=" + clipInside.a + ", edge=" + clipEdge.a + ", edgeRing=" + clipEdgeRing.a +
                          ", ring=" + clipRingRed.a + ", outside=" + clipOutside.a + "/" + clipOutside2.a +
                          ", outsideAll=" + clipOutsideAllOk + ", farCorner=" + clipFarCornerOk + ")=" + (clipCoreOk && clipOutsideAllOk && clipFarCornerOk) +
                          " mismatchFallback=" + mismatchOk +
                          " eraseFalse(default=" + defaultFalseOk + ", opaque=" + opaqueKept +
                          ", ring=" + paintRing.r + "," + paintRing.b + "/a=" + paintRing.a + ")=" + (defaultFalseOk && opaqueKept && repaintOk));
            return ok;
        }

        /// <summary>
        /// 矩形/椭圆选框（v0.10.0）：
        /// 1) 32x32 对齐矩形 0.25..0.75（8..24 = 16x16=256）：AA/非 AA 都 256、无部分覆盖、内部 255、外部 0；
        /// 2) 偏移 0.5px 矩形：AA 解析面积 256、部分覆盖 64（角 64/边 128/内部 255）、外部 0；非 AA 按半开区间中心判定 256 且只有 0/255；
        /// 3) 椭圆（包围盒 8..24）：AA 中心 255、四角/外部 0、边界有部分覆盖、count 接近 πab=201.06（±15%）；非 AA 只有 0/255；
        /// 4) 退化 1px 椭圆：AA 单像素 207、非 AA 单像素 255，不越界不崩溃；
        /// 5) 反向 UV 等价；越界裁剪（-0.25..0.25 -> 128 像素）；零宽/零高/无效尺寸/NaN 返回 null。
        /// </summary>
        private static bool TestMarqueeSelect(StringBuilder sb)
        {
            const int size = 32;
            Vector2 a = new Vector2(0.25f, 0.25f);
            Vector2 b = new Vector2(0.75f, 0.75f);

            // 1) 对齐矩形 0.25..0.75 -> [8,24) x [8,24) = 256 像素
            int rectAACount, rectBinCount;
            byte[] rectAA = MaskSelection.RasterizeMarquee(a, b, size, size, false, true, out rectAACount);
            byte[] rectBin = MaskSelection.RasterizeMarquee(a, b, size, size, false, false, out rectBinCount);
            bool alignedOk = rectAA != null && rectBin != null && rectAA.Length == size * size && rectBin.Length == size * size &&
                             rectAACount == 256 && rectBinCount == 256 &&
                             rectAACount == MaskSelection.CountSelected(rectAA) && rectBinCount == MaskSelection.CountSelected(rectBin) &&
                             CountPartialCoverage(rectAA) == 0 && CountPartialCoverage(rectBin) == 0 &&
                             rectAA[16 * size + 16] == 255 && rectAA[8 * size + 8] == 255 && rectAA[23 * size + 23] == 255 &&
                             rectAA[7 * size + 16] == 0 && rectAA[16 * size + 24] == 0 &&
                             rectBin[16 * size + 16] == 255 && rectBin[8 * size + 8] == 255 && rectBin[23 * size + 23] == 255 &&
                             rectBin[7 * size + 16] == 0 && rectBin[16 * size + 24] == 0;
            if (alignedOk)
            {
                for (int y = 0; y < size && alignedOk; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        byte expected = (x >= 8 && x < 24 && y >= 8 && y < 24) ? (byte)255 : (byte)0;
                        int idx = y * size + x;
                        alignedOk &= rectAA[idx] == expected && rectBin[idx] == expected;
                    }
                }
            }

            // 2) 偏移 0.5px：x0=8.5,x1=24.5,y0=8.5,y1=24.5
            float shift = 0.5f / size;
            Vector2 aShift = new Vector2(0.25f + shift, 0.25f + shift);
            Vector2 bShift = new Vector2(0.75f + shift, 0.75f + shift);
            int shiftAACount, shiftBinCount;
            byte[] shiftAA = MaskSelection.RasterizeMarquee(aShift, bShift, size, size, false, true, out shiftAACount);
            byte[] shiftBin = MaskSelection.RasterizeMarquee(aShift, bShift, size, size, false, false, out shiftBinCount);
            int shiftPartial = CountPartialCoverage(shiftAA);
            bool shiftedAAOk = shiftAA != null && shiftAA.Length == size * size && shiftAACount == 256 && shiftPartial == 64 &&
                               shiftAA[8 * size + 8] == 64 && shiftAA[24 * size + 24] == 64 &&
                               shiftAA[8 * size + 16] == 128 && shiftAA[24 * size + 16] == 128 && shiftAA[16 * size + 8] == 128 &&
                               shiftAA[16 * size + 16] == 255 && shiftAA[16 * size + 7] == 0 && shiftAA[16 * size + 25] == 0 &&
                               shiftAA[7 * size + 16] == 0 && shiftAA[25 * size + 16] == 0;
            // 非 AA 半开区间：中心 8.5 在内、24.5 不在内 -> 8..23 共 16 列/行 = 256，只有 0/255
            bool shiftedBinOk = shiftBin != null && shiftBin.Length == size * size && shiftBinCount == 256 &&
                                CountPartialCoverage(shiftBin) == 0 &&
                                shiftBin[8 * size + 8] == 255 && shiftBin[23 * size + 23] == 255 &&
                                shiftBin[24 * size + 24] == 0 && shiftBin[24 * size + 16] == 0 &&
                                shiftBin[16 * size + 24] == 0 && shiftBin[16 * size + 16] == 255 &&
                                shiftBin[7 * size + 16] == 0 && shiftBin[16 * size + 25] == 0;

            // 3) 椭圆：包围盒 8..24，中心 (16,16)，rx=ry=8，πab=π*64≈201.06
            int ellAACount, ellBinCount;
            byte[] ellAA = MaskSelection.RasterizeMarquee(a, b, size, size, true, true, out ellAACount);
            byte[] ellBin = MaskSelection.RasterizeMarquee(a, b, size, size, true, false, out ellBinCount);
            float ellArea = Mathf.PI * 8f * 8f;
            float ellTolerance = ellArea * 0.15f;
            bool ellAAOk = ellAA != null && ellAA.Length == size * size &&
                           ellAA[16 * size + 16] == 255 &&
                           ellAA[8 * size + 8] == 0 && ellAA[23 * size + 23] == 0 &&
                           ellAA[24 * size + 16] == 0 && ellAA[16 * size + 24] == 0 &&
                           ellAA[8 * size + 16] == 255 && ellAA[16 * size + 8] == 255 &&
                           CountPartialCoverage(ellAA) > 0 &&
                           Mathf.Abs(ellAACount - ellArea) <= ellTolerance &&
                           ellAACount == MaskSelection.CountSelected(ellAA);
            bool ellBinOk = ellBin != null && ellBin.Length == size * size &&
                            CountPartialCoverage(ellBin) == 0 &&
                            ellBin[16 * size + 16] == 255 &&
                            ellBin[8 * size + 8] == 0 && ellBin[23 * size + 23] == 0 &&
                            ellBin[24 * size + 16] == 0 && ellBin[16 * size + 24] == 0 &&
                            ellBin[8 * size + 16] == 255 && ellBin[16 * size + 8] == 255 &&
                            Mathf.Abs(ellBinCount - ellArea) <= ellTolerance;

            // 4) 退化半径：1x1 像素包围盒的椭圆（rx=ry=0.5），中心像素 AA 约 207、非 AA 恰好 255，其余 0
            Vector2 tinyA = new Vector2(0.5f, 0.5f);
            Vector2 tinyB = new Vector2(0.5f + 1f / size, 0.5f + 1f / size);
            int tinyAACount, tinyBinCount;
            byte[] tinyAA = MaskSelection.RasterizeMarquee(tinyA, tinyB, size, size, true, true, out tinyAACount);
            byte[] tinyBin = MaskSelection.RasterizeMarquee(tinyA, tinyB, size, size, true, false, out tinyBinCount);
            bool tinyOk = tinyAA != null && tinyBin != null &&
                          tinyAACount == 1 && tinyBinCount == 1 &&
                          tinyAA[16 * size + 16] == 207 &&
                          tinyAA[15 * size + 16] == 0 && tinyAA[16 * size + 15] == 0 && tinyAA[17 * size + 16] == 0 &&
                          tinyBin[16 * size + 16] == 255 && tinyBin[15 * size + 16] == 0 && tinyBin[17 * size + 16] == 0;

            // 5) 反向起终点 UV 等价
            int revRectCount, revEllAACount, revEllBinCount;
            byte[] revRectAA = MaskSelection.RasterizeMarquee(b, a, size, size, false, true, out revRectCount);
            byte[] revEllAA = MaskSelection.RasterizeMarquee(b, a, size, size, true, true, out revEllAACount);
            byte[] revEllBin = MaskSelection.RasterizeMarquee(b, a, size, size, true, false, out revEllBinCount);
            bool reverseOk = SameBytes(rectAA, revRectAA) && revRectCount == rectAACount &&
                             SameBytes(ellAA, revEllAA) && revEllAACount == ellAACount &&
                             SameBytes(ellBin, revEllBin) && revEllBinCount == ellBinCount;

            // 6) 越界裁剪：-0.25..0.25, 0.25..0.75 -> x=-8..8，仅 x=0..7、y=8..23 = 128 像素
            Vector2 clipA = new Vector2(-0.25f, 0.25f);
            Vector2 clipB = new Vector2(0.25f, 0.75f);
            int clipAACount, clipBinCount;
            byte[] clipAA = MaskSelection.RasterizeMarquee(clipA, clipB, size, size, false, true, out clipAACount);
            byte[] clipBin = MaskSelection.RasterizeMarquee(clipA, clipB, size, size, false, false, out clipBinCount);
            bool clippedOk = clipAA != null && clipBin != null &&
                             clipAACount == 128 && clipBinCount == 128 &&
                             CountPartialCoverage(clipAA) == 0 && CountPartialCoverage(clipBin) == 0 &&
                             clipAA[8 * size + 0] == 255 && clipAA[23 * size + 7] == 255 && clipAA[8 * size + 8] == 0 &&
                             clipBin[8 * size + 0] == 255 && clipBin[23 * size + 7] == 255 && clipBin[8 * size + 8] == 0;

            // 7) 无效输入：零宽/零高/无效尺寸/NaN/Infinity 返回 null 且 selectedCount=0
            int invalidCount = 7;
            bool invalidOk = MaskSelection.RasterizeMarquee(new Vector2(0.5f, 0.25f), new Vector2(0.5f, 0.75f), size, size, false, true, out invalidCount) == null && invalidCount == 0;
            invalidCount = 7;
            invalidOk &= MaskSelection.RasterizeMarquee(new Vector2(0.25f, 0.5f), new Vector2(0.75f, 0.5f), size, size, true, false, out invalidCount) == null && invalidCount == 0;
            invalidCount = 7;
            invalidOk &= MaskSelection.RasterizeMarquee(a, b, 0, size, false, true, out invalidCount) == null && invalidCount == 0;
            invalidCount = 7;
            invalidOk &= MaskSelection.RasterizeMarquee(a, b, size, -1, true, true, out invalidCount) == null && invalidCount == 0;
            invalidCount = 7;
            invalidOk &= MaskSelection.RasterizeMarquee(new Vector2(float.NaN, 0.25f), b, size, size, false, true, out invalidCount) == null && invalidCount == 0;
            invalidCount = 7;
            invalidOk &= MaskSelection.RasterizeMarquee(new Vector2(float.PositiveInfinity, 0.25f), b, size, size, true, true, out invalidCount) == null && invalidCount == 0;

            bool ok = alignedOk && shiftedAAOk && shiftedBinOk && ellAAOk && ellBinOk && tinyOk &&
                      reverseOk && clippedOk && invalidOk;
            sb.AppendLine("MarqueeSelect: " + (ok ? "PASS" : "FAIL") +
                          " rect(AA/bin)=" + rectAACount + "/" + rectBinCount + "=" + alignedOk +
                          " shiftedAA=" + shiftAACount + " partial=" + shiftPartial + "=" + shiftedAAOk +
                          " shiftedBin=" + shiftBinCount + "=" + shiftedBinOk +
                          " ellipseAA=" + ellAACount + " partial=" + CountPartialCoverage(ellAA) + " area=" + ellArea.ToString("F1") + "=" + ellAAOk +
                          " ellipseBin=" + ellBinCount + "=" + ellBinOk +
                          " tinyAA/bin=" + tinyAA[16 * size + 16] + "/" + tinyBin[16 * size + 16] + "=" + tinyOk +
                          " reverseUV=" + reverseOk +
                          " clipped=" + clipAACount + "/" + clipBinCount + "=" + clippedOk +
                          " invalid=" + invalidOk);
            return ok;
        }

        /// <summary>
        /// 全选 / 反选（v0.10.0）：SelectAll 全 255、CountSelected=w*h；InvertSelection(SelectAll) 全 0 且不改原数组；
        /// 含 0/128/255 的数组反选精确得 255/127/0（255-cov）、长度保持、原数组不变、二次反选还原；null/空数组/无效尺寸安全。
        /// </summary>
        private static bool TestSelectionInvertAll(StringBuilder sb)
        {
            const int size = 16;
            byte[] all = MaskSelection.SelectAll(size, size);
            bool allOk = all != null && all.Length == size * size && MaskSelection.CountSelected(all) == size * size;
            if (allOk)
            {
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i] != 255) { allOk = false; break; }
                }
            }
            byte[] none = MaskSelection.InvertSelection(all);
            bool noneOk = none != null && none.Length == size * size && !ReferenceEquals(none, all) && MaskSelection.CountSelected(none) == 0;
            if (noneOk)
            {
                for (int i = 0; i < none.Length; i++)
                {
                    if (none[i] != 0) { noneOk = false; break; }
                }
            }
            bool allUnchanged = all != null && all.Length > 0 && all[0] == 255 && all[all.Length - 1] == 255;

            var custom = new byte[] { 0, 128, 255, 64, 1, 254 };
            var customBefore = (byte[])custom.Clone();
            byte[] inverted = MaskSelection.InvertSelection(custom);
            bool customOk = inverted != null && inverted.Length == custom.Length &&
                            inverted[0] == 255 && inverted[1] == 127 && inverted[2] == 0 &&
                            inverted[3] == 191 && inverted[4] == 254 && inverted[5] == 1;
            bool customUnchanged = inverted != null && inverted.Length == custom.Length;
            for (int i = 0; i < custom.Length && customUnchanged; i++) customUnchanged &= custom[i] == customBefore[i];

            byte[] roundTrip = MaskSelection.InvertSelection(inverted);
            bool roundTripOk = roundTrip != null && roundTrip.Length == custom.Length;
            for (int i = 0; i < custom.Length && roundTripOk; i++) roundTripOk &= roundTrip[i] == custom[i];

            // null 安全 / 空数组保持长度 / 无效尺寸返回 null
            byte[] empty = MaskSelection.InvertSelection(new byte[0]);
            bool emptyOk = empty != null && empty.Length == 0;
            byte[] single = MaskSelection.SelectAll(1, 1);
            bool singleOk = single != null && single.Length == 1 && single[0] == 255;
            bool invalidOk = MaskSelection.InvertSelection(null) == null &&
                             MaskSelection.SelectAll(0, 16) == null &&
                             MaskSelection.SelectAll(16, 0) == null &&
                             MaskSelection.SelectAll(-2, 8) == null;

            bool ok = allOk && noneOk && allUnchanged && customOk && customUnchanged && roundTripOk && emptyOk && singleOk && invalidOk;
            sb.AppendLine("SelectionInvertAll: " + (ok ? "PASS" : "FAIL") +
                          " all=" + (all != null ? MaskSelection.CountSelected(all) : -1) +
                          " inverted=" + (none != null ? MaskSelection.CountSelected(none) : -1) +
                          " values(255/127/0)=" + customOk +
                          " unchanged=" + (allUnchanged && customUnchanged) +
                          " roundTrip=" + roundTripOk +
                          " nullSafe=" + invalidOk + " empty=" + emptyOk + " single=" + singleOk);
            return ok;
        }

        /// <summary>直接从磁盘 PNG 字节解码像素（不依赖导入贴图是否 isReadable），用于校验另存结果。</summary>
        private static Color32[] DecodePng(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath) || !File.Exists(assetPath)) return null;
            Texture2D probe = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
            probe.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                if (!probe.LoadImage(File.ReadAllBytes(assetPath))) return null;
                return probe.GetPixels32();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(probe);
            }
        }
    }
}
