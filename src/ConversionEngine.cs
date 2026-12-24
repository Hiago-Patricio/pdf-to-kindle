using System;
using System.IO;
using System.Linq;

namespace PdfToKindle
{
    public static class ConversionEngine
    {
        public static ConvertResult Convert(ConvertOptions opt, Action<int, string> onProgress = null, Action<string> onLog = null)
        {
            var res = new ConvertResult();
            string tempRoot = Path.Combine(Path.GetTempPath(), "PdfToKindle_" + Guid.NewGuid().ToString("N").Substring(0, 10));

            try
            {
                if (string.IsNullOrWhiteSpace(opt.InputPdfPath) || !File.Exists(opt.InputPdfPath))
                    throw new FileNotFoundException("Arquivo PDF não encontrado.", opt.InputPdfPath);

                res.OriginalBytes = new FileInfo(opt.InputPdfPath).Length;
                string outDir = string.IsNullOrWhiteSpace(opt.OutputDirectory)
                    ? Path.GetDirectoryName(opt.InputPdfPath)
                    : opt.OutputDirectory;
                Directory.CreateDirectory(outDir);

                string baseName = Path.GetFileNameWithoutExtension(opt.InputPdfPath);
                string rawImgDir = Path.Combine(tempRoot, "raw_images");
                string optImgDir = Path.Combine(tempRoot, "opt_images");
                Directory.CreateDirectory(tempRoot);

                Action<int, string> report = (pct, msg) => { if (onProgress != null) onProgress(pct, msg); };
                Action<string> log = (msg) => { if (onLog != null) onLog(msg); };

                I18n.SetLanguage(opt.UiLanguage);
                log(I18n.TF("log_opening", Path.GetFileName(opt.InputPdfPath), res.OriginalBytes / (1024.0 * 1024.0)));
                report(5, I18n.T("prog_analyzing"));

                BookDocument doc = null;
                bool useVisual = (opt.Mode == ConversionMode.VisualCrop);
                RawPdfData raw = null;

                if (!useVisual)
                {
                    var parser = new PdfParser(opt.InputPdfPath);
                    raw = parser.ExtractAll(rawImgDir, true, (cur, tot, msg) =>
                    {
                        int pct = 5 + (int)(35.0 * cur / Math.Max(1, tot));
                        report(pct, msg);
                    });
                    res.OriginalPages = raw.PageCount;

                    if (opt.Mode == ConversionMode.Auto && BookAnalyzer.ShouldUseVisualMode(raw))
                    {
                        log(I18n.T("log_scanned_detected"));
                        useVisual = true;
                    }
                }

                if (useVisual)
                {
                    res.ModeUsed = I18n.T("mode_name_visual");
                    string mTitle = raw != null ? raw.MetaTitle : null;
                    string mAuthor = raw != null ? raw.MetaAuthor : null;
                    doc = PageRenderer.RenderVisualBook(opt, optImgDir, mTitle, mAuthor, (cur, tot, msg) =>
                    {
                        int pct = 15 + (int)(50.0 * cur / Math.Max(1, tot));
                        report(pct, msg);
                    }, log);
                    if (res.OriginalPages == 0) res.OriginalPages = doc.Sections.Count;
                }
                else
                {
                    res.ModeUsed = I18n.T("mode_name_smart");
                    report(45, I18n.T("prog_organizing"));
                    doc = BookAnalyzer.AnalyzeTextBook(raw, opt, optImgDir, log);
                }

                doc.Language = I18n.IsPt ? "pt-BR" : "en";
                res.SectionsCount = doc.Sections.Count;
                res.ImagesCount = doc.Sections.Sum(s => s.Illustrations.Count);
                log(I18n.TF("log_structure", res.SectionsCount, res.ImagesCount, doc.Title));

                // Generate EPUB
                if (opt.Format == OutputFormat.Both || opt.Format == OutputFormat.EpubOnly)
                {
                    report(70, I18n.T("prog_epub"));
                    string epubOut = Path.Combine(outDir, baseName + " (Kindle).epub");
                    EpubGenerator.Generate(doc, Path.Combine(tempRoot, "epub_build"), epubOut);
                    res.EpubPath = epubOut;
                    res.EpubBytes = new FileInfo(epubOut).Length;
                    log(I18n.TF("log_epub_saved", Path.GetFileName(epubOut), res.EpubBytes / (1024.0 * 1024.0)));
                }

                // Generate Kindle PDF
                if (opt.Format == OutputFormat.Both || opt.Format == OutputFormat.PdfOnly)
                {
                    report(85, I18n.T("prog_pdf"));
                    string pdfOut = Path.Combine(outDir, baseName + " (Kindle).pdf");
                    KindlePdfGenerator.Generate(doc, opt, tempRoot, pdfOut, log);
                    res.PdfPath = pdfOut;
                    res.PdfBytes = new FileInfo(pdfOut).Length;
                    log(I18n.TF("log_pdf_saved", Path.GetFileName(pdfOut), res.PdfBytes / (1024.0 * 1024.0)));
                }

                report(100, I18n.T("prog_done"));
                res.Success = true;
            }
            catch (Exception ex)
            {
                res.Success = false;
                res.ErrorMessage = ex.Message;
                if (onLog != null) onLog("ERRO: " + ex.Message);
            }
            finally
            {
                try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true); } catch { }
            }

            return res;
        }
    }
}
