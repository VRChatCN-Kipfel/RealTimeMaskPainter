// Public entry points: PsdCodec.Import / PsdCodec.Export (plus file helpers).
// Namespace: Yuwanovo.MaskPainter.Psd. Pure C#; only System.*; C# 9 / .NET Standard 2.1 compatible.
using System;
using System.Collections.Generic;
using System.IO;

namespace Yuwanovo.MaskPainter.Psd
{
    public static class PsdCodec
    {
        /// <summary>Version string of this codec (informational).</summary>
        public const string Version = "0.12.0";

        /// <summary>Image Resource id used for the RealTimeMaskPainter base marker ("MP" = 0x4D50).</summary>
        public const int BaseMarkerResourceId = 0x4D50;

        /// <summary>
        /// Import a PSD byte buffer into the baked layer model.
        /// The caller keeps ownership of <paramref name="data"/>; the codec does not modify it.
        /// Supports 8/16/32-bit RGB/Grayscale PSD; 16/32-bit channels are quantized to 8-bit RGBA and reported in Warnings.
        /// Throws <see cref="PsdException"/> for malformed/unsupported files (e.g. PSB, CMYK, unsupported depths)
        /// and <see cref="OperationCanceledException"/> when options.Cancel returns true.
        /// </summary>
        public static PsdImportResult Import(byte[] data, PsdImportOptions options = null)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            options = options ?? new PsdImportOptions();
            var warnings = new List<string>();
            PsdCheck.Progress(options.Progress, 0.01f, "解析 PSD 结构");
            RawDocument doc = PsdReader.Parse(data, warnings);
            string sourceName = null;
            if (!string.IsNullOrEmpty(options.SourcePath))
            {
                try { sourceName = Path.GetFileName(options.SourcePath); } catch { sourceName = options.SourcePath; }
            }
            return PsdRasterizer.Run(doc, options, sourceName);
        }

        /// <summary>Convenience: read a PSD file from disk and import it.</summary>
        public static PsdImportResult ImportFile(string path, PsdImportOptions options = null)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentNullException(nameof(path));
            options = options ?? new PsdImportOptions();
            if (string.IsNullOrEmpty(options.SourcePath)) options.SourcePath = path;
            byte[] data = File.ReadAllBytes(path);
            return Import(data, options);
        }

        /// <summary>
        /// Export the layer model to an 8-bit RGB/RGBA PSD.
        /// The PSD is readable by Photoshop and by <see cref="Import"/>; the base layer is marked with
        /// Image Resource 0x4D50 when IncludeBase is true.
        /// </summary>
        public static byte[] Export(PsdExportRequest req)
        {
            if (req == null) throw new ArgumentNullException(nameof(req));
            return PsdWriter.Write(req);
        }

        /// <summary>Convenience: export to a file (writes directly; caller may write to a temp file and replace).</summary>
        public static void ExportFile(string path, PsdExportRequest req)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentNullException(nameof(path));
            byte[] data = Export(req);
            File.WriteAllBytes(path, data);
        }

        /// <summary>Read one Image Resource payload from a PSD buffer (e.g. 0x040C thumbnail, 0x040F ICC profile, custom 0x4D50). Returns null if absent.</summary>
        public static byte[] ReadImageResource(byte[] data, int resourceId)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            var r = new ByteReader(data);
            if (r.ReadAscii(4) != "8BPS") throw new PsdException("Not a PSD file.");
            r.Skip(2 + 6 + 2 + 4 + 4 + 2 + 2);
            uint cm = r.ReadU32();
            r.Skip(cm);
            uint resLen = r.ReadU32();
            if (resLen > r.Remaining) resLen = (uint)r.Remaining;
            var res = r.Slice((int)resLen);
            while (res.Remaining >= 12)
            {
                string sig = res.ReadAscii(4);
                if (sig != "8BIM" && sig != "8B64") break;
                int id = res.ReadU16();
                res.ReadPascalBytes(2);
                uint len = res.ReadU32();
                if (len > res.Remaining) len = (uint)res.Remaining;
                byte[] payload = res.ReadBytes((int)len);
                if ((len & 1) != 0 && res.Remaining > 0) res.Skip(1);
                if (id == resourceId) return payload;
            }
            return null;
        }
    }
}
