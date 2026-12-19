using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace Yuwanovo.MaskPainter
{
    /// <summary>
    /// v0.12.0 图片解码（PNG/JPG 用 Unity ImageConversion；TGA/BMP 纯 C#；PSD 由 PSD 模块处理）。
    /// 输出统一为 RGBA32、画布/图片坐标「左下原点、行 0=底部」，与图层像素布局一致。
    /// </summary>
    public static class MaskImageIo
    {
        public static string Sha256Hex(byte[] bytes)
        {
            try
            {
                using (var sha = SHA256.Create())
                {
                    byte[] h = sha.ComputeHash(bytes ?? new byte[0]);
                    var sb = new StringBuilder(h.Length * 2);
                    for (int i = 0; i < h.Length; i++) sb.Append(h[i].ToString("x2"));
                    return sb.ToString();
                }
            }
            catch
            {
                return "";
            }
        }

        public static string ExtensionOf(string path)
        {
            try { return (Path.GetExtension(path) ?? "").ToLowerInvariant(); } catch { return ""; }
        }

        public static bool IsPsdPath(string path)
        {
            return ExtensionOf(path) == ".psd" || ExtensionOf(path) == ".psb";
        }

        public static bool IsSupportedImageExtension(string path)
        {
            string ext = ExtensionOf(path);
            return ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".tga" || ext == ".bmp";
        }

        public static bool LooksLikePsd(byte[] data)
        {
            return data != null && data.Length >= 4 && data[0] == (byte)'8' && data[1] == (byte)'B' && data[2] == (byte)'P' && data[3] == (byte)'S';
        }

        /// <summary>解码图片字节；失败返回 false 并给出中文原因。</summary>
        public static bool TryDecode(byte[] data, string pathOrName, out Color32[] pixels, out int width, out int height, out string error)
        {
            pixels = null;
            width = 0;
            height = 0;
            error = "";
            if (data == null || data.Length < 8)
            {
                error = "文件为空或过小";
                return false;
            }
            try
            {
                string ext = ExtensionOf(pathOrName);
                if (LooksLikePsd(data))
                {
                    error = "PSD 文件请使用 PSD 导入（分层导入）";
                    return false;
                }
                bool isPng = data.Length > 8 && data[0] == 0x89 && data[1] == 0x50 && data[2] == 0x4E && data[3] == 0x47;
                bool isJpg = data[0] == 0xFF && data[1] == 0xD8;
                bool isBmp = data[0] == (byte)'B' && data[1] == (byte)'M';
                if (isPng || isJpg)
                {
                    return DecodeWithUnity(data, out pixels, out width, out height, out error);
                }
                if (isBmp || ext == ".bmp")
                {
                    return DecodeBmp(data, out pixels, out width, out height, out error);
                }
                if (ext == ".tga" || ext == ".targa")
                {
                    return DecodeTga(data, out pixels, out width, out height, out error);
                }
                if (ext == ".psd" || ext == ".psb")
                {
                    error = "PSD 文件请使用 PSD 导入（分层导入）";
                    return false;
                }
                error = "不支持的图片格式（支持 PNG / JPG / TGA / BMP / PSD）";
                return false;
            }
            catch (Exception ex)
            {
                error = "解码异常：" + ex.Message;
                return false;
            }
        }

        private static bool DecodeWithUnity(byte[] data, out Color32[] pixels, out int width, out int height, out string error)
        {
            pixels = null;
            width = 0;
            height = 0;
            error = "";
            Texture2D tex = null;
            try
            {
                tex = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
                if (!tex.LoadImage(data, false))
                {
                    error = "PNG/JPG 解码失败（文件可能损坏）";
                    return false;
                }
                width = tex.width;
                height = tex.height;
                if (width <= 0 || height <= 0 || (long)width * height > 160000000L)
                {
                    error = "图片尺寸异常或过大（" + width + "×" + height + "）";
                    return false;
                }
                pixels = tex.GetPixels32();
                if (pixels == null || pixels.Length != width * height)
                {
                    error = "读取图片像素失败";
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                error = "PNG/JPG 解码异常：" + ex.Message;
                return false;
            }
            finally
            {
                if (tex != null) UnityEngine.Object.DestroyImmediate(tex);
            }
        }

        private static ushort ReadU16(byte[] b, int o)
        {
            return (ushort)(b[o] | (b[o + 1] << 8));
        }

        private static int ReadI32(byte[] b, int o)
        {
            return b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24);
        }

        private static bool DecodeTga(byte[] b, out Color32[] pixels, out int width, out int height, out string error)
        {
            pixels = null; width = 0; height = 0; error = "";
            if (b.Length < 18) { error = "TGA 文件过短"; return false; }
            int idLen = b[0];
            int cmapType = b[1];
            int imgType = b[2];
            int cmapLen = ReadU16(b, 5);
            int cmapEntry = b[7];
            int w = ReadU16(b, 12);
            int h = ReadU16(b, 14);
            int bpp = b[16];
            int desc = b[17];
            if (w <= 0 || h <= 0 || (long)w * h > 160000000L) { error = "TGA 尺寸异常"; return false; }
            if (cmapType != 0 && cmapLen > 0) { error = "TGA 颜色表类型暂不支持"; return false; }
            bool rle = imgType == 10 || imgType == 11;
            bool gray = imgType == 3 || imgType == 11;
            if (!(imgType == 2 || imgType == 3 || imgType == 10 || imgType == 11))
            {
                error = "TGA 图像类型不支持（仅支持真彩/灰度、未压缩/RLE）";
                return false;
            }
            if (!gray && bpp != 24 && bpp != 32) { error = "TGA 位深不支持（" + bpp + "bpp）"; return false; }
            if (gray && bpp != 8) { error = "TGA 灰度位深不支持（" + bpp + "bpp）"; return false; }
            int bytePerPx = bpp / 8;
            int pos = 18 + idLen;
            int total = w * h;
            var rawTopDown = new Color32[total];
            int outIdx = 0;
            try
            {
                if (!rle)
                {
                    for (int i = 0; i < total; i++)
                    {
                        rawTopDown[i] = ReadTgaPixel(b, pos, gray, bpp, bytePerPx);
                        pos += bytePerPx;
                    }
                    outIdx = total;
                }
                else
                {
                    while (outIdx < total)
                    {
                        if (pos >= b.Length) break;
                        int packet = b[pos++];
                        int count = (packet & 0x7F) + 1;
                        if ((packet & 0x80) != 0)
                        {
                            Color32 c = ReadTgaPixel(b, pos, gray, bpp, bytePerPx);
                            pos += bytePerPx;
                            for (int k = 0; k < count && outIdx < total; k++) rawTopDown[outIdx++] = c;
                        }
                        else
                        {
                            for (int k = 0; k < count && outIdx < total; k++)
                            {
                                rawTopDown[outIdx++] = ReadTgaPixel(b, pos, gray, bpp, bytePerPx);
                                pos += bytePerPx;
                            }
                        }
                    }
                }
            }
            catch
            {
                error = "TGA 数据不完整";
                return false;
            }
            if (outIdx != total) { error = "TGA 像素数量不完整"; return false; }
            bool topOrigin = (desc & 0x20) != 0;
            pixels = new Color32[total];
            // 内部布局：行 0=底部；TGA 默认行 0=顶部（除非 topOrigin 标记为从上到下）。
            for (int y = 0; y < h; y++)
            {
                int srcRow = topOrigin ? y : (h - 1 - y);
                Array.Copy(rawTopDown, srcRow * w, pixels, y * w, w);
            }
            width = w; height = h;
            return true;
        }

        private static Color32 ReadTgaPixel(byte[] b, int pos, bool gray, int bpp, int bytePerPx)
        {
            if (gray) return new Color32(b[pos], b[pos], b[pos], 255);
            byte bl = b[pos], g = b[pos + 1], r = b[pos + 2];
            byte a = bytePerPx == 4 ? b[pos + 3] : (byte)255;
            return new Color32(r, g, bl, a);
        }

        private static bool DecodeBmp(byte[] b, out Color32[] pixels, out int width, out int height, out string error)
        {
            pixels = null; width = 0; height = 0; error = "";
            if (b.Length < 54) { error = "BMP 文件过短"; return false; }
            int dataOffset = ReadI32(b, 10);
            int dibSize = ReadI32(b, 14);
            int w = ReadI32(b, 18);
            int hRaw = ReadI32(b, 22);
            int planes = ReadU16(b, 26);
            int bpp = ReadU16(b, 28);
            int compression = ReadI32(b, 30);
            if (dibSize < 40) { error = "BMP 头类型不支持"; return false; }
            if (w <= 0 || hRaw == 0 || (long)w * Math.Abs(hRaw) > 160000000L) { error = "BMP 尺寸异常"; return false; }
            if (compression != 0) { error = "BMP 压缩类型不支持（仅未压缩 BI_RGB）"; return false; }
            if (bpp != 24 && bpp != 32) { error = "BMP 位深不支持（" + bpp + "bpp；仅 24/32）"; return false; }
            bool topDown = hRaw < 0;
            int h = Math.Abs(hRaw);
            int bytesPerPx = bpp / 8;
            int stride = ((w * bytesPerPx + 3) / 4) * 4;
            if (dataOffset < 0 || dataOffset + (long)stride * h > b.Length)
            {
                error = "BMP 数据不完整";
                return false;
            }
            pixels = new Color32[w * h];
            bool anyAlpha = false;
            if (bpp == 32)
            {
                for (int y = 0; y < h && !anyAlpha; y++)
                {
                    int row = dataOffset + y * stride;
                    for (int x = 0; x < w; x++) if (b[row + x * 4 + 3] != 0) { anyAlpha = true; break; }
                }
            }
            for (int y = 0; y < h; y++)
            {
                int srcRow = topDown ? y : (h - 1 - y);
                int row = dataOffset + srcRow * stride;
                for (int x = 0; x < w; x++)
                {
                    int o = row + x * bytesPerPx;
                    byte bl = b[o], g = b[o + 1], r = b[o + 2];
                    byte a = bpp == 32 ? (anyAlpha ? b[o + 3] : (byte)255) : (byte)255;
                    pixels[y * w + x] = new Color32(r, g, bl, a);
                }
            }
            width = w; height = h;
            return true;
        }
    }
}
