using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Yuwanovo.MaskPainter
{
    /// <summary>
    /// 蒙版/彩色图层输出：只新增文件，不覆盖已有资产。
    /// - 黑白蒙版：mask_&lt;clean&gt;_&lt;yyyyMMdd_HHmmss&gt;.png；RGB 灰度、Alpha 强制 255（不透明），sRGB=false。
    /// - 彩色图层：color_&lt;clean&gt;_&lt;yyyyMMdd_HHmmss&gt;.png；保留 RGBA 透明，sRGB=true。
    /// - 保存路径永远走 GenerateUniqueAssetPath；追加 audit.log 方便事后审计。
    /// </summary>
    public static class MaskPainterStorage
    {
        public const string Root = "Assets/MaskPainter";
        public const string Masks = Root + "/Masks";

        /// <summary>
        /// 保存不透明灰度蒙版 PNG（所有像素强制 alpha=255，不改调用方数组）。
        /// 返回资产路径；参数无效或编码失败返回 null。savedTexture 为导入后的资产贴图。
        /// </summary>
        public static string SaveNewGrayscaleMask(Color32[] grayPixels, int width, int height, string baseName, out Texture2D savedTexture)
        {
            savedTexture = null;
            if (grayPixels == null || width <= 0 || height <= 0) return null;
            if (grayPixels.Length != width * height) return null;

            string path = BuildUniquePath("mask_", baseName);
            var opaquePixels = new Color32[grayPixels.Length];
            for (int i = 0; i < opaquePixels.Length; i++)
            {
                Color32 c = grayPixels[i];
                c.a = 255;
                opaquePixels[i] = c;
            }

            byte[] bytes = EncodePng(opaquePixels, width, height, true);
            if (bytes == null || bytes.Length == 0) return null;
            savedTexture = WriteAndImport(path, bytes, false, false, width, height);
            return path;
        }

        /// <summary>
        /// 保存保留 Alpha 透明通道的彩色图层 PNG（RGBA 原样保存，不改调用方数组）。
        /// 返回资产路径；参数无效或编码失败返回 null。savedTexture 为导入后的资产贴图。
        /// </summary>
        public static string SaveNewColorLayer(Color32[] rgbaPixels, int width, int height, string baseName, out Texture2D savedTexture)
        {
            savedTexture = null;
            if (rgbaPixels == null || width <= 0 || height <= 0) return null;
            if (rgbaPixels.Length != width * height) return null;

            string path = BuildUniquePath("color_", baseName);
            byte[] bytes = EncodePng(rgbaPixels, width, height, false);
            if (bytes == null || bytes.Length == 0) return null;
            savedTexture = WriteAndImport(path, bytes, true, true, width, height);
            return path;
        }

        private static string BuildUniquePath(string prefix, string baseName)
        {
            EnsureFolder("Assets", "MaskPainter");
            EnsureFolder(Root, "Masks");

            string clean = Sanitize(string.IsNullOrEmpty(baseName) ? "texture" : baseName);
            string fileName = prefix + clean + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
            return AssetDatabase.GenerateUniqueAssetPath(Masks + "/" + fileName + ".png");
        }

        /// <summary>用临时 Texture2D 把像素编码成 PNG 字节并立刻销毁临时贴图；linear=true 用于数据贴图（灰度蒙版）。</summary>
        private static byte[] EncodePng(Color32[] pixels, int width, int height, bool linear)
        {
            Texture2D temp = new Texture2D(width, height, TextureFormat.RGBA32, false, linear);
            temp.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                temp.SetPixels32(pixels);
                temp.Apply(false);
                return temp.EncodeToPNG();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(temp);
            }
        }

        private static Texture2D WriteAndImport(string path, byte[] bytes, bool srgb, bool alphaIsTransparency, int width, int height)
        {
            File.WriteAllBytes(path, bytes);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);

            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = srgb;
                importer.alphaSource = TextureImporterAlphaSource.FromInput;
                importer.alphaIsTransparency = alphaIsTransparency;
                importer.mipmapEnabled = false;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.filterMode = FilterMode.Bilinear;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                // 额外保险：避免 2048+ 或非 2 次幂的蒙版在默认导入设置下被缩放（窗口支持到 4096）。
                importer.maxTextureSize = Mathf.Clamp(Mathf.NextPowerOfTwo(Mathf.Max(width, height)), 32, 16384);
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static void EnsureFolder(string parent, string child)
        {
            if (!AssetDatabase.IsValidFolder(parent + "/" + child))
            {
                AssetDatabase.CreateFolder(parent, child);
            }
        }

        public static string Sanitize(string name)
        {
            if (string.IsNullOrEmpty(name)) return "mask";
            char[] invalid = Path.GetInvalidFileNameChars();
            var sb = new StringBuilder();
            for (int i = 0; i < name.Length; i++)
            {
                char ch = name[i];
                if (Array.IndexOf(invalid, ch) >= 0 || ch == ' ' || ch == '/' || ch == '\\')
                    sb.Append('_');
                else
                    sb.Append(ch);
            }
            return sb.ToString();
        }

        public static void AppendAudit(string line)
        {
            try
            {
                EnsureFolder("Assets", "MaskPainter");
                string path = Path.Combine(Application.dataPath, "MaskPainter/audit.log");
                File.AppendAllText(path, "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + line + Environment.NewLine, Encoding.UTF8);
            }
            catch (Exception)
            {
                // 审计日志失败不能影响主流程
            }
        }
    }
}
