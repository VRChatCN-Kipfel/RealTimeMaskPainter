using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace Yuwanovo.MaskPainter
{
    /// <summary>
    /// v0.12.0 图片解码（PNG/JPG 用 Unity ImageConversion；TGA/BMP 纯 C#；PSD 由 PSD 模块处理）。
    /// v0.12.10：新增 Windows WIC 解码（PNG/JPG/BMP/GIF/WEBP/TIFF/ICO/HEIC/AVIF/JXL 等，依赖系统 WIC 编解码器），
    /// PNG/JPG 优先 WIC（16-bit/调色板/APNG 首帧更稳）再回退 Unity；BMP 优先 WIC 再回退纯 C#；TGA 仍纯 C#。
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
            switch (ext)
            {
                case ".png":
                case ".apng":
                case ".jpg":
                case ".jpeg":
                case ".jpe":
                case ".jfif":
                case ".tga":
                case ".targa":
                case ".bmp":
                case ".gif":
                case ".webp":
                case ".tif":
                case ".tiff":
                case ".ico":
                case ".heic":
                case ".heif":
                case ".avif":
                case ".jxl":
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>可直接把原始字节复制进 Unity Assets（Unity TextureImporter 原生支持）的格式；其余格式解码后转存 PNG。</summary>
        public static bool IsDirectCopyImageExtension(string path)
        {
            string ext = ExtensionOf(path);
            return ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".jpe" || ext == ".jfif" || ext == ".tga" || ext == ".targa" || ext == ".bmp";
        }

        /// <summary>扩展名白名单，或按文件头魔数识别（重命名/无扩展名文件也尽量支持）。</summary>
        public static bool IsSupportedImageFile(string path)
        {
            if (IsPsdPath(path) || IsSupportedImageExtension(path)) return true;
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    byte[] head = new byte[32];
                    int n = fs.Read(head, 0, head.Length);
                    return n >= 12 && HasSupportedImageSignature(head, n);
                }
            }
            catch
            {
                return false;
            }
        }

        private static bool HasSupportedImageSignature(byte[] d, int n)
        {
            if (d == null || n < 12) return false;
            if (d[0] == 0x89 && d[1] == 0x50 && d[2] == 0x4E && d[3] == 0x47) return true; // PNG/APNG
            if (d[0] == 0xFF && d[1] == 0xD8) return true; // JPEG
            if (d[0] == (byte)'B' && d[1] == (byte)'M') return true; // BMP
            if (d[0] == (byte)'G' && d[1] == (byte)'I' && d[2] == (byte)'F' && d[3] == (byte)'8') return true; // GIF
            if (d[0] == (byte)'R' && d[1] == (byte)'I' && d[2] == (byte)'F' && d[3] == (byte)'F' &&
                d[8] == (byte)'W' && d[9] == (byte)'E' && d[10] == (byte)'B' && d[11] == (byte)'P') return true; // WEBP
            if ((d[0] == (byte)'I' && d[1] == (byte)'I' && ((d[2] == 42 && d[3] == 0) || (d[2] == 43 && d[3] == 0))) ||
                (d[0] == (byte)'M' && d[1] == (byte)'M' && ((d[2] == 0 && d[3] == 42) || (d[2] == 0 && d[3] == 43)))) return true; // TIFF/BigTIFF
            if (d[0] == 0 && d[1] == 0 && d[2] == 1 && d[3] == 0) return true; // ICO
            if (d[4] == (byte)'f' && d[5] == (byte)'t' && d[6] == (byte)'y' && d[7] == (byte)'p') return true; // HEIF/AVIF（具体品牌由 WIC 解码器判断）
            return false;
        }

        public static bool HasSupportedImageSignature(byte[] d)
        {
            return d != null && d.Length >= 12 && HasSupportedImageSignature(d, d.Length);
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
                bool isGif = data[0] == (byte)'G' && data[1] == (byte)'I' && data[2] == (byte)'F' && data[3] == (byte)'8';
                bool isWebp = data.Length > 12 && data[0] == (byte)'R' && data[1] == (byte)'I' && data[2] == (byte)'F' && data[3] == (byte)'F'
                    && data[8] == (byte)'W' && data[9] == (byte)'E' && data[10] == (byte)'B' && data[11] == (byte)'P';
                bool isTiff = (data[0] == (byte)'I' && data[1] == (byte)'I' && ((data[2] == 42 && data[3] == 0) || (data[2] == 43 && data[3] == 0)))
                    || (data[0] == (byte)'M' && data[1] == (byte)'M' && ((data[2] == 0 && data[3] == 42) || (data[2] == 0 && data[3] == 43)));
                bool isIco = data[0] == 0 && data[1] == 0 && data[2] == 1 && data[3] == 0;
                bool isHeif = data.Length > 12 && data[4] == (byte)'f' && data[5] == (byte)'t' && data[6] == (byte)'y' && data[7] == (byte)'p';
                bool tgaExt = ext == ".tga" || ext == ".targa";
                bool wicExt = IsSupportedImageExtension(pathOrName) && !tgaExt;
                bool wicCandidate = isPng || isJpg || isBmp || isGif || isWebp || isTiff || isIco || isHeif || wicExt;
                string wicErr = "";
                if (wicCandidate)
                {
                    if (TryDecodeWithWic(data, ext, out pixels, out width, out height, out wicErr))
                    {
                        return true;
                    }
                    pixels = null; width = 0; height = 0;
                }
                string fallbackErr = "";
                if (isPng || isJpg)
                {
                    if (DecodeWithUnity(data, out pixels, out width, out height, out fallbackErr)) return true;
                    pixels = null; width = 0; height = 0;
                }
                if (isBmp || ext == ".bmp")
                {
                    if (DecodeBmp(data, out pixels, out width, out height, out fallbackErr)) return true;
                    pixels = null; width = 0; height = 0;
                }
                if (tgaExt)
                {
                    if (DecodeTga(data, out pixels, out width, out height, out fallbackErr)) return true;
                    pixels = null; width = 0; height = 0;
                }
                if (wicCandidate)
                {
                    error = !string.IsNullOrEmpty(wicErr) ? wicErr : (!string.IsNullOrEmpty(fallbackErr) ? fallbackErr : "图片解码失败");
                    return false;
                }
                if (ext == ".psd" || ext == ".psb")
                {
                    error = "PSD 文件请使用 PSD 导入（分层导入）";
                    return false;
                }
                error = "不支持的图片格式" + (string.IsNullOrEmpty(ext) ? "" : "（" + ext + "）") +
                    "；支持 PNG / JPG / TGA / BMP / WEBP / TIFF / GIF / ICO / HEIC / AVIF / JXL / PSD（WEBP/HEIC/AVIF/JXL 依赖系统 WIC 解码器；当前平台 " + (IsWicSupportedPlatform() ? "支持 WIC" : "不支持 WIC") + "）";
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

        // ------------------------------------------------------------
        // v0.12.10：Windows Imaging Component（WIC）解码
        // 仅调用 Windows 系统自带 COM 接口（ole32/shlwapi + windowscodecs，由 CoCreateInstance 按 CLSID 创建）；
        // 不随包分发任何第三方二进制/源码；WEBP/HEIC/AVIF/JXL 等取决于系统已安装的 WIC 解码器。
        // 接口 IID/方法顺序/像素格式 GUID 依据 Microsoft Windows SDK wincodec.idl（公开规范）：
        //   IWICImagingFactory ec5ec8a9-c395-4314-9c77-54d7a935ff70 / CLSID cacaf262-9370-4615-a13b-9f5539da4c0a
        //   IWICBitmapDecoder 9edde9e7-8dee-47ea-99df-e6faf2ed44bf
        //   IWICBitmapSource   00000120-a8f2-4877-ba0a-fd2b6645fb94
        //   IWICFormatConverter 00000301-a8f2-4877-ba0a-fd2b6645fb94
        //   GUID_WICPixelFormat32bppBGRA 6fddc324-4e03-4bfe-b185-3d77768dc90f
        // ------------------------------------------------------------

        private static bool IsWicSupportedPlatform()
        {
#if UNITY_EDITOR_WIN
            return true;
#else
            return false;
#endif
        }

        private static string WicFormatLabel(string ext, byte[] data)
        {
            if (data != null && data.Length > 12)
            {
                if (data[0] == 0x89 && data[1] == 0x50 && data[2] == 0x4E && data[3] == 0x47) return "PNG";
                if (data[0] == 0xFF && data[1] == 0xD8) return "JPG";
                if (data[0] == (byte)'B' && data[1] == (byte)'M') return "BMP";
                if (data[0] == (byte)'G' && data[1] == (byte)'I' && data[2] == (byte)'F' && data[3] == (byte)'8') return "GIF";
                if (data[0] == (byte)'R' && data[1] == (byte)'I' && data[2] == (byte)'F' && data[3] == (byte)'F' &&
                    data[8] == (byte)'W' && data[9] == (byte)'E' && data[10] == (byte)'B' && data[11] == (byte)'P') return "WEBP";
                if ((data[0] == (byte)'I' && data[1] == (byte)'I' && ((data[2] == 42 && data[3] == 0) || (data[2] == 43 && data[3] == 0))) ||
                    (data[0] == (byte)'M' && data[1] == (byte)'M' && ((data[2] == 0 && data[3] == 42) || (data[2] == 0 && data[3] == 43)))) return "TIFF";
                if (data[0] == 0 && data[1] == 0 && data[2] == 1 && data[3] == 0) return "ICO";
                if (data[4] == (byte)'f' && data[5] == (byte)'t' && data[6] == (byte)'y' && data[7] == (byte)'p') return "HEIC/HEIF/AVIF";
            }
            switch (ext)
            {
                case ".webp": return "WEBP";
                case ".tif": case ".tiff": return "TIFF";
                case ".gif": return "GIF";
                case ".ico": return "ICO";
                case ".heic": case ".heif": return "HEIC/HEIF";
                case ".avif": return "AVIF";
                case ".jxl": return "JXL";
                case ".apng": return "APNG";
                default: return "图片";
            }
        }

        /// <summary>用 Windows WIC 解码任意已安装解码器的图片格式；失败时返回明确原因（缺解码器/损坏/平台不支持）。</summary>
        private static bool TryDecodeWithWic(byte[] data, string ext, out Color32[] pixels, out int width, out int height, out string error)
        {
            pixels = null; width = 0; height = 0; error = "";
            string label = WicFormatLabel(ext, data);
#if UNITY_EDITOR_WIN
            bool coInitialized = false;
            IntPtr stream = IntPtr.Zero;
            IntPtr buffer = IntPtr.Zero;
            IWICImagingFactory factory = null;
            IWICBitmapDecoder decoder = null;
            IWICBitmapSource frame = null;
            IWICFormatConverter converter = null;
            try
            {
                int coHr = CoInitializeEx(IntPtr.Zero, 0);
                coInitialized = coHr >= 0;
                stream = SHCreateMemStream(data, (uint)data.Length);
                if (stream == IntPtr.Zero)
                {
                    error = label + " 解码失败：无法创建内存流";
                    return false;
                }
                Guid clsid = new Guid("cacaf262-9370-4615-a13b-9f5539da4c0a");
                Guid iid = new Guid("ec5ec8a9-c395-4314-9c77-54d7a935ff70");
                int hr = CoCreateInstance(ref clsid, IntPtr.Zero, 1, ref iid, out factory);
                if (hr != 0 || factory == null)
                {
                    error = label + " 解码失败：无法创建 WIC 工厂（HRESULT 0x" + hr.ToString("X8") + "）";
                    return false;
                }
                hr = factory.CreateDecoderFromStream(stream, IntPtr.Zero, 0, out decoder);
                if (hr != 0 || decoder == null)
                {
                    error = label + " 解码失败：系统缺少该格式的 WIC 解码器或文件损坏（HRESULT 0x" + hr.ToString("X8") + "）；" +
                        "WEBP/HEIC/AVIF/JXL 依赖 Windows 对应“图像扩展/WIC 解码器”，可先另存为 PNG 再导入。";
                    return false;
                }
                hr = decoder.GetFrame(0, out frame);
                if (hr != 0 || frame == null)
                {
                    error = label + " 解码失败：无法读取图像帧（HRESULT 0x" + hr.ToString("X8") + "）";
                    return false;
                }
                hr = factory.CreateFormatConverter(out converter);
                if (hr != 0 || converter == null)
                {
                    error = label + " 解码失败：无法创建像素格式转换器（HRESULT 0x" + hr.ToString("X8") + "）";
                    return false;
                }
                Guid bgra = new Guid("6fddc324-4e03-4bfe-b185-3d77768dc90f");
                hr = converter.Initialize(frame, ref bgra, 0, IntPtr.Zero, 0.0, 0);
                if (hr != 0)
                {
                    error = label + " 解码失败：像素格式转换失败（HRESULT 0x" + hr.ToString("X8") + "）";
                    return false;
                }
                uint uw, uh;
                hr = converter.GetSize(out uw, out uh);
                if (hr != 0 || uw == 0 || uh == 0 || uw > int.MaxValue || uh > int.MaxValue)
                {
                    error = label + " 尺寸异常（" + uw + "×" + uh + "）";
                    return false;
                }
                int w = (int)uw, h = (int)uh;
                if ((long)w * h > 160000000L)
                {
                    error = label + " 尺寸过大（" + w + "×" + h + "）";
                    return false;
                }
                int stride = w * 4;
                int bytesLen = stride * h;
                buffer = Marshal.AllocHGlobal(bytesLen);
                hr = converter.CopyPixels(IntPtr.Zero, (uint)stride, (uint)bytesLen, buffer);
                if (hr != 0)
                {
                    error = label + " 解码失败：像素复制失败（HRESULT 0x" + hr.ToString("X8") + "）";
                    return false;
                }
                var bgraBytes = new byte[bytesLen];
                Marshal.Copy(buffer, bgraBytes, 0, bytesLen);
                var px = new Color32[w * h];
                for (int y = 0; y < h; y++)
                {
                    int srcRow = y * stride;
                    int dstRow = (h - 1 - y) * w; // WIC 行 0=顶部 → 内部行 0=底部
                    for (int x = 0; x < w; x++)
                    {
                        int o = srcRow + x * 4;
                        px[dstRow + x] = new Color32(bgraBytes[o + 2], bgraBytes[o + 1], bgraBytes[o], bgraBytes[o + 3]);
                    }
                }
                pixels = px;
                width = w;
                height = h;
                return true;
            }
            catch (Exception ex)
            {
                error = label + " 解码异常（WIC）：" + ex.Message;
                pixels = null; width = 0; height = 0;
                return false;
            }
            finally
            {
                if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer);
                ReleaseWic(converter);
                ReleaseWic(frame);
                ReleaseWic(decoder);
                ReleaseWic(factory);
                if (stream != IntPtr.Zero) { try { Marshal.Release(stream); } catch { } }
                if (coInitialized) { try { CoUninitialize(); } catch { } }
            }
#else
            error = label + " 解码失败：当前平台不支持 Windows WIC（仅 Windows 编辑器可解码该格式；请另存为 PNG 后导入）";
            return false;
#endif
        }

#if UNITY_EDITOR_WIN
        private static void ReleaseWic(object comObject)
        {
            if (comObject == null) return;
            try { Marshal.ReleaseComObject(comObject); } catch { }
        }

        [DllImport("ole32.dll", ExactSpelling = true)]
        private static extern int CoInitializeEx(IntPtr pvReserved, uint dwCoInit);

        [DllImport("ole32.dll", ExactSpelling = true)]
        private static extern void CoUninitialize();

        [DllImport("ole32.dll", ExactSpelling = true, PreserveSig = true)]
        private static extern int CoCreateInstance(ref Guid rclsid, IntPtr pUnkOuter, uint dwClsContext, ref Guid riid,
            [MarshalAs(UnmanagedType.Interface)] out IWICImagingFactory ppv);

        [DllImport("shlwapi.dll", ExactSpelling = true, CharSet = CharSet.Ansi)]
        private static extern IntPtr SHCreateMemStream(byte[] pInit, uint cbInit);

        [ComImport, Guid("ec5ec8a9-c395-4314-9c77-54d7a935ff70"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IWICImagingFactory
        {
            [PreserveSig] int CreateDecoderFromFilename([MarshalAs(UnmanagedType.LPWStr)] string wzFilename, IntPtr pguidVendor, uint dwDesiredAccess, uint metadataOptions, [MarshalAs(UnmanagedType.Interface)] out IWICBitmapDecoder ppIDecoder);
            [PreserveSig] int CreateDecoderFromStream(IntPtr pIStream, IntPtr pguidVendor, uint metadataOptions, [MarshalAs(UnmanagedType.Interface)] out IWICBitmapDecoder ppIDecoder);
            [PreserveSig] int CreateDecoderFromFileHandle(IntPtr hFile, IntPtr pguidVendor, uint metadataOptions, out IntPtr ppIDecoder);
            [PreserveSig] int CreateComponentInfo(ref Guid clsidComponent, out IntPtr ppIInfo);
            [PreserveSig] int CreateDecoder(IntPtr guidContainerFormat, IntPtr pguidVendor, out IntPtr ppIDecoder);
            [PreserveSig] int CreateEncoder(IntPtr guidContainerFormat, IntPtr pguidVendor, out IntPtr ppIEncoder);
            [PreserveSig] int CreatePalette(out IntPtr ppIPalette);
            [PreserveSig] int CreateFormatConverter([MarshalAs(UnmanagedType.Interface)] out IWICFormatConverter ppIFormatConverter);
        }

        [ComImport, Guid("9edde9e7-8dee-47ea-99df-e6faf2ed44bf"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IWICBitmapDecoder
        {
            [PreserveSig] int QueryCapability(IntPtr pIStream, out uint pdwCapability);
            [PreserveSig] int Initialize(IntPtr pIStream, uint cacheOptions);
            [PreserveSig] int GetContainerFormat(out Guid pguidContainerFormat);
            [PreserveSig] int GetDecoderInfo(out IntPtr ppIDecoderInfo);
            [PreserveSig] int CopyPalette(IntPtr pIPalette);
            [PreserveSig] int GetMetadataQueryReader(out IntPtr ppIMetadataQueryReader);
            [PreserveSig] int GetPreview(out IntPtr ppIBitmapSource);
            [PreserveSig] int GetColorContexts(uint cCount, IntPtr ppIColorContexts, out uint pcActualCount);
            [PreserveSig] int GetThumbnail(out IntPtr ppIThumbnail);
            [PreserveSig] int GetFrameCount(out uint pCount);
            [PreserveSig] int GetFrame(uint index, [MarshalAs(UnmanagedType.Interface)] out IWICBitmapSource ppIBitmapFrame);
        }

        [ComImport, Guid("00000120-a8f2-4877-ba0a-fd2b6645fb94"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IWICBitmapSource
        {
            [PreserveSig] int GetSize(out uint puiWidth, out uint puiHeight);
            [PreserveSig] int GetPixelFormat(out Guid pPixelFormat);
            [PreserveSig] int GetResolution(out double pDpiX, out double pDpiY);
            [PreserveSig] int CopyPalette(IntPtr pIPalette);
            [PreserveSig] int CopyPixels(IntPtr prc, uint cbStride, uint cbBufferSize, IntPtr pbBuffer);
        }

        [ComImport, Guid("00000301-a8f2-4877-ba0a-fd2b6645fb94"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IWICFormatConverter
        {
            // IWICBitmapSource（基接口）的 5 个槽位
            [PreserveSig] int GetSize(out uint puiWidth, out uint puiHeight);
            [PreserveSig] int GetPixelFormat(out Guid pPixelFormat);
            [PreserveSig] int GetResolution(out double pDpiX, out double pDpiY);
            [PreserveSig] int CopyPalette(IntPtr pIPalette);
            [PreserveSig] int CopyPixels(IntPtr prc, uint cbStride, uint cbBufferSize, IntPtr pbBuffer);
            // IWICFormatConverter
            [PreserveSig] int Initialize([MarshalAs(UnmanagedType.Interface)] IWICBitmapSource pISource, ref Guid dstFormat, uint dither, IntPtr pIPalette, double alphaThresholdPercent, uint paletteTranslate);
            [PreserveSig] int CanConvert(ref Guid srcPixelFormat, ref Guid dstPixelFormat, out int pfCanConvert);
        }
#endif
    }
}
