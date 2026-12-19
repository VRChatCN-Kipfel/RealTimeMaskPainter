using System;

namespace Yuwanovo.MaskPainter
{
    public enum MaskExportFormat
    {
        Project = 0,
        Psd = 1,
        Png = 2,
        Jpeg = 3
    }

    public enum MaskPngContent
    {
        BlackWhiteMask = 0,
        ColorLayers = 1,
        VisibleComposite = 2,
        CurrentLayer = 3
    }

    public enum MaskJpegContent
    {
        VisibleComposite = 0,
        ColorLayersWhite = 1,
        ColorLayersBlack = 2,
        BlackWhiteMask = 3
    }

    /// <summary>导出/另存请求（由导出小弹窗/保存另存逻辑构造）。</summary>
    public sealed class MaskExportRequest
    {
        public MaskExportFormat Format = MaskExportFormat.Png;
        public MaskPngContent PngContent = MaskPngContent.BlackWhiteMask;
        public MaskJpegContent JpegContent = MaskJpegContent.VisibleComposite;
        public int JpegQuality = 90;
        public bool IncludeBase = true;
        public bool IncludeHiddenLayers = true;
        public bool PngEmbedBase = true;
        public bool PsdEmbedBase = true;
        public bool PsdKeepHiddenAndGroups = true;
        /// <summary>目标路径（绝对路径或项目相对路径）。".mpmask"/".psd"/".png"/".jpg"。</summary>
        public string Path = "";
        /// <summary>另存为模式下，.mpmask/.psd 成为当前文件；导出/PNG/JPEG 不改当前文件。</summary>
        public bool AsSaveAs = false;
        /// <summary>导出到电脑：系统保存面板已确认，不再弹覆盖确认。</summary>
        public bool SkipOverwriteConfirm = false;
    }

    public enum MaskExportResult
    {
        Cancelled = 0,
        Success = 1,
        Failed = 2
    }

    internal static class MaskExportNames
    {
        public static readonly string[] FormatNames = { "工程 .mpmask", "PSD", "PNG", "JPEG" };
        public static readonly string[] PngContentNames =
        {
            "黑白蒙版（不透明灰度）",
            "彩色图层（RGBA）",
            "可见合成（含底图）",
            "当前图层"
        };
        public static readonly string[] JpegContentNames =
        {
            "可见合成（含底图，白底）",
            "彩色图层（白底）",
            "彩色图层（黑底）",
            "黑白蒙版"
        };
    }
}
