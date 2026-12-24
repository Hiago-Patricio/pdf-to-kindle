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

                log("Abrindo PDF: " + Path.GetFileName(opt.InputPdfPath) + string.Format(" ({0:F2} MB)", res.OriginalBytes / (1024.0 * 1024.0)));
                report(5, "Analisando estrutura do PDF...");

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
                        log("PDF detectado como escaneado / baseado em imagens. Alternando para Modo Visual (recorte automático de margens).");
                        useVisual = true;
                    }
                }

                if (useVisual)
                {
                    res.ModeUsed = "Visual / Escaneado (recorte de margens)";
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
                    res.ModeUsed = "Inteligente (texto refluível + ilustrações)";
                    report(45, "Organizando capítulos, parágrafos e ilustrações...");
                    doc = BookAnalyzer.AnalyzeTextBook(raw, opt, optImgDir, log);
                }

                res.SectionsCount = doc.Sections.Count;
                res.ImagesCount = doc.Sections.Sum(s => s.Illustrations.Count);
                log(string.Format("Estrutura pronta: {0} seções, {1} imagens. Título: \"{2}\".", res.SectionsCount, res.ImagesCount, doc.Title));

                // Generate EPUB
                if (opt.Format == OutputFormat.Both || opt.Format == OutputFormat.EpubOnly)
                {
                    report(70, "Gerando EPUB otimizado para Kindle...");
                    string epubOut = Path.Combine(outDir, baseName + " (Kindle).epub");
                    EpubGenerator.Generate(doc, Path.Combine(tempRoot, "epub_build"), epubOut);
                    res.EpubPath = epubOut;
                    res.EpubBytes = new FileInfo(epubOut).Length;
                    log(string.Format("EPUB salvo: {0} ({1:F2} MB)", Path.GetFileName(epubOut), res.EpubBytes / (1024.0 * 1024.0)));
                }

                // Generate Kindle PDF
                if (opt.Format == OutputFormat.Both || opt.Format == OutputFormat.PdfOnly)
                {
                    report(85, "Gerando PDF otimizado para tela do Kindle...");
                    string pdfOut = Path.Combine(outDir, baseName + " (Kindle).pdf");
                    KindlePdfGenerator.Generate(doc, opt, tempRoot, pdfOut, log);
                    res.PdfPath = pdfOut;
                    res.PdfBytes = new FileInfo(pdfOut).Length;
                    log(string.Format("PDF salvo: {0} ({1:F2} MB)", Path.GetFileName(pdfOut), res.PdfBytes / (1024.0 * 1024.0)));
                }

                report(100, "Concluído!");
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
