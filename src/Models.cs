using System;
using System.Collections.Generic;

namespace PdfToKindle
{
    public enum OutputFormat
    {
        Both,
        EpubOnly,
        PdfOnly
    }

    public enum ConversionMode
    {
        Auto,        // Detects text vs scanned automatically
        SmartText,   // Extract text + illustrations (reflowable EPUB + typeset Kindle PDF)
        VisualCrop   // Render pages, auto-crop white margins, optimize images (scanned/comics/complex layouts)
    }

    public enum CoverMode
    {
        Auto,        // Use page 1 if it's a cover image, otherwise generate one from best artwork/title
        Generate,    // Always generate a styled cover using artwork or typography
        CustomFile,  // Use a user-supplied image file
        None         // No cover page
    }

    public class ConvertOptions
    {
        public string InputPdfPath { get; set; }
        public string OutputDirectory { get; set; }
        public OutputFormat Format { get; set; }
        public ConversionMode Mode { get; set; }
        public CoverMode Cover { get; set; }
        public string CustomCoverPath { get; set; }
        public bool GrayscaleEInk { get; set; }
        public int JpegQuality { get; set; }
        public double PdfFontSizePt { get; set; }
        public string OverrideTitle { get; set; }
        public string OverrideAuthor { get; set; }
        public bool RemoveBlankPages { get; set; }
        public bool AutoCropMargins { get; set; }
        public int RenderDpiWidth { get; set; }
        public string UiLanguage { get; set; }

        public ConvertOptions()
        {
            Format = OutputFormat.Both;
            Mode = ConversionMode.Auto;
            Cover = CoverMode.Auto;
            GrayscaleEInk = false;
            JpegQuality = 86;
            PdfFontSizePt = 10.2;
            RemoveBlankPages = true;
            AutoCropMargins = true;
            RenderDpiWidth = 1264; // Kindle Paperwhite 11th/12th gen native width
            UiLanguage = I18n.CurrentLang;
        }
    }

    public class ConvertResult
    {
        public bool Success { get; set; }
        public string ModeUsed { get; set; }
        public string EpubPath { get; set; }
        public string PdfPath { get; set; }
        public long OriginalBytes { get; set; }
        public long EpubBytes { get; set; }
        public long PdfBytes { get; set; }
        public int OriginalPages { get; set; }
        public int SectionsCount { get; set; }
        public int ImagesCount { get; set; }
        public string ErrorMessage { get; set; }
    }

    // ---- Raw PDF Extraction Models ----
    public class RawRun
    {
        public double X, Y, FontSize;
        public bool Bold, Italic;
        public string Font;
        public string Text;
    }

    public class RawImage
    {
        public string FilePath;
        public string FileName;
        public double X, Y, W, H;
        public int PixelW, PixelH;
    }

    public class RawPage
    {
        public int PageNumber;
        public double Width;
        public double Height;
        public List<RawRun> Runs = new List<RawRun>();
        public List<RawImage> Images = new List<RawImage>();
    }

    public class RawPdfData
    {
        public string MetaTitle;
        public string MetaAuthor;
        public string MetaSubject;
        public int PageCount;
        public List<RawPage> Pages = new List<RawPage>();
        public List<string> Warnings = new List<string>();
    }

    // ---- Structured Book Models ----
    public class BookBlock
    {
        public string Type; // "h2", "p", "quote", "quote_author", "footnote"
        public string Html;
        public string Plain;
    }

    public class BookIllustration
    {
        public string ImageFile; // filename inside opt_images
        public string FullPath;
        public int PixelW, PixelH;
        public string CaptionHtml;
        public string CaptionPlain;
        public bool IsLandscapeDiagram;
    }

    public class BookSection
    {
        public string Id;
        public string FileName;
        public string TocTitle;
        public string Title;
        public string Subtitle;
        public string Kind; // "front", "titlepage", "chapter", "visualpage"
        public List<BookBlock> Blocks = new List<BookBlock>();
        public List<BookIllustration> Illustrations = new List<BookIllustration>();
    }

    public class BookDocument
    {
        public string Title;
        public string Author;
        public string Language = "pt-BR";
        public string CoverEpubPath;
        public string CoverPdfPath;
        public bool IsVisualOnly;
        public List<BookSection> Sections = new List<BookSection>();
    }
}
