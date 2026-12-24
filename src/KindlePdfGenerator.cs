using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;

namespace PdfToKindle
{
    public static class KindlePdfGenerator
    {
        public static string FindChromiumBrowser()
        {
            string[] candidates = {
                @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
                @"C:\Program Files\Microsoft\Edge\Application\msedge.exe",
                @"C:\Program Files\Google\Chrome\Application\chrome.exe",
                @"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe",
                @"C:\Program Files\BraveSoftware\Brave-Browser\Application\brave.exe"
            };
            foreach (var p in candidates)
                if (File.Exists(p)) return p;
            return null;
        }

        public static void Generate(BookDocument doc, ConvertOptions opt, string tempDir, string outPdfPath, Action<string> log = null)
        {
            if (doc.IsVisualOnly)
            {
                // Pure-C# ultra-fast native JPEG-to-Kindle-PDF writer (no browser needed!)
                GenerateNativeImagePdf(doc, outPdfPath);
                return;
            }

            string browser = FindChromiumBrowser();
            if (string.IsNullOrEmpty(browser))
                throw new Exception("Nenhum navegador Chromium (Edge, Chrome ou Brave) encontrado para gerar o PDF reformatado.");

            string htmlPath = Path.Combine(tempDir, "kindle_print.html");
            string optImgDir = Path.Combine(tempDir, "opt_images");
            BuildKindleHtml(doc, opt, optImgDir, htmlPath);

            // Use ASCII temp output path to prevent Chromium Win32 argv accent issues, then move to outPdfPath
            string asciiTempPdf = Path.Combine(tempDir, "kindle_out.pdf");
            if (File.Exists(asciiTempPdf)) File.Delete(asciiTempPdf);
            string profileDir = Path.Combine(tempDir, "browser_profile");
            Directory.CreateDirectory(profileDir);

            string htmlUri = "file:///" + htmlPath.Replace('\\', '/');
            string args = string.Format(
                "--headless --disable-gpu --no-first-run --user-data-dir=\"{0}\" --no-pdf-header-footer --print-to-pdf=\"{1}\" \"{2}\"",
                profileDir, asciiTempPdf, htmlUri);

            if (log != null) log("Renderizando PDF otimizado para tela Kindle via " + Path.GetFileName(browser) + "...");

            var psi = new ProcessStartInfo
            {
                FileName = browser,
                Arguments = args,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            using (var proc = Process.Start(psi))
            {
                proc.WaitForExit(180000);
            }

            if (!File.Exists(asciiTempPdf) || new FileInfo(asciiTempPdf).Length < 500)
                throw new Exception("Falha ao renderizar PDF via " + Path.GetFileName(browser));

            if (File.Exists(outPdfPath)) File.Delete(outPdfPath);
            File.Move(asciiTempPdf, outPdfPath);
        }

        private static void BuildKindleHtml(BookDocument doc, ConvertOptions opt, string optImgDir, string htmlPath)
        {
            double fs = Math.Max(8.0, Math.Min(15.0, opt.PdfFontSizePt));
            bool hasCover = !string.IsNullOrEmpty(doc.CoverPdfPath) && File.Exists(doc.CoverPdfPath);

            var sb = new StringBuilder();
            sb.AppendLine("<!DOCTYPE html><html lang=\"" + doc.Language + "\"><head><meta charset=\"UTF-8\">");
            sb.AppendLine("<title>" + BookAnalyzer.Esc(doc.Title) + "</title>");
            sb.AppendLine("<style>");
            sb.AppendFormat(CultureInfo.InvariantCulture, @"
  @page {{
    size: 105mm 140mm;
    margin: 7.5mm 7mm 8.5mm 7mm;
    @bottom-center {{
      content: counter(page);
      font-family: Georgia, ""Times New Roman"", serif;
      font-size: 7.5pt;
      color: #666666;
    }}
  }}
  {0}
  * {{ box-sizing: border-box; }}
  html, body {{
    margin: 0; padding: 0;
    font-family: Georgia, ""Palatino Linotype"", ""Book Antiqua"", serif;
    font-size: {1:F1}pt;
    line-height: 1.44;
    color: #111111; background: #ffffff;
    text-align: justify;
    hyphens: auto; -webkit-hyphens: auto;
  }}
  .cover-page {{
    width: 105mm; height: 140mm; margin: 0; padding: 0;
    overflow: hidden; background: #14100d;
    break-after: page; page-break-after: always;
  }}
  .cover-page img {{ width: 105mm; height: 140mm; object-fit: contain; display: block; }}
  .section {{ break-before: page; page-break-before: always; }}
  h1 {{
    font-size: {2:F1}pt; font-weight: bold; text-align: left; line-height: 1.2;
    margin: 0 0 2mm 0; padding-bottom: 1.5mm; border-bottom: 0.6pt solid #444444;
    page-break-after: avoid; break-after: avoid; hyphens: none;
  }}
  h2 {{
    font-size: {3:F1}pt; font-weight: bold; text-align: left;
    margin: 4mm 0 1.5mm 0; page-break-after: avoid; break-after: avoid; hyphens: none;
  }}
  p.subtitle {{
    font-size: 9pt; font-style: italic; text-align: left; text-indent: 0;
    color: #444444; margin: 0 0 3.5mm 0; page-break-after: avoid; break-after: avoid;
  }}
  p {{ margin: 0 0 1.6mm 0; text-indent: 4.5mm; orphans: 2; widows: 2; }}
  h1 + p, h2 + p, p.subtitle + p {{ text-indent: 0; }}
  blockquote.epigraph {{ margin: 6mm 3mm 1.5mm 3mm; font-style: italic; text-align: center; text-indent: 0; }}
  p.epigraph-author {{ text-align: right; font-style: italic; text-indent: 0; margin: 0 3mm 2mm 3mm; }}
  .toc-page {{ break-before: page; page-break-before: always; }}
  .toc-list {{ list-style: none; padding: 0; margin: 2mm 0 0 0; }}
  .toc-list li {{ font-size: 8.8pt; line-height: 1.38; margin: 0 0 0.9mm 0; text-align: left; hyphens: none; }}
  .toc-list a {{ color: #111111; text-decoration: none; }}
  aside.footnote {{ margin-top: 4mm; padding-top: 2mm; border-top: 0.5pt solid #888888; font-size: 8.4pt; line-height: 1.35; }}
  aside.footnote p {{ text-indent: 0; margin: 0; }}
  .illus-page {{
    break-before: page; page-break-before: always;
    break-after: page; page-break-after: always;
    break-inside: avoid; page-break-inside: avoid;
    margin: 0; padding: 0; height: 121mm; overflow: hidden;
    display: flex; flex-direction: column; justify-content: center; align-items: center; text-align: center;
  }}
  .illus-page img {{ max-width: 90mm; max-height: 100mm; width: auto; height: auto; object-fit: contain; display: block; margin: 0 auto; }}
  .illus-page.no-caption img {{ max-height: 118mm; }}
  .illus-page figcaption {{ font-size: 8.3pt; font-style: italic; text-align: left; line-height: 1.32; margin-top: 2mm; color: #222222; width: 100%; }}
  .illus-page.diagram img {{ max-width: 90mm; max-height: 112mm; }}
  .illus-page.diagram .tl-note {{ font-size: 7.4pt; font-style: italic; color: #555555; margin-top: 1.5mm; text-align: center; text-indent: 0; }}
",
                hasCover ? "@page :first { size: 105mm 140mm; margin: 0; @bottom-center { content: none; } }" : "",
                fs, fs + 3.6, fs + 1.0);
            sb.AppendLine("</style></head><body>");

            if (hasCover)
                sb.AppendLine("<div class=\"cover-page\"><img src=\"opt_images/" + Path.GetFileName(doc.CoverPdfPath) + "\" alt=\"Capa\"/></div>");

            // Clickable TOC if > 2 sections
            if (doc.Sections.Count > 2)
            {
                sb.AppendLine("<div class=\"toc-page\" id=\"sumario\"><h1>" + BookAnalyzer.Esc(I18n.T("book_toc")) + "</h1><ul class=\"toc-list\">");
                foreach (var s in doc.Sections)
                    sb.AppendLine("  <li><a href=\"#" + s.Id + "\">" + BookAnalyzer.Esc(s.TocTitle) + "</a></li>");
                sb.AppendLine("</ul></div>");
            }

            foreach (var s in doc.Sections)
            {
                if (s.Blocks.Count > 0 || !string.IsNullOrEmpty(s.Title))
                {
                    sb.AppendLine("<div class=\"section\" id=\"" + s.Id + "\">");
                    if (!string.IsNullOrEmpty(s.Title))
                        sb.AppendLine("  <h1>" + BookAnalyzer.Esc(s.Title) + "</h1>");
                    if (!string.IsNullOrEmpty(s.Subtitle))
                        sb.AppendLine("  <p class=\"subtitle\">" + BookAnalyzer.Esc(s.Subtitle) + "</p>");

                    var footnotes = new List<BookBlock>();
                    foreach (var b in s.Blocks)
                    {
                        if (b.Type == "footnote") { footnotes.Add(b); continue; }
                        if (b.Type == "h2") sb.AppendLine("  <h2>" + b.Html + "</h2>");
                        else if (b.Type == "quote") sb.AppendLine("  <blockquote class=\"epigraph\">" + b.Html + "</blockquote>");
                        else if (b.Type == "quote_author") sb.AppendLine("  <p class=\"epigraph-author\">" + b.Html + "</p>");
                        else sb.AppendLine("  <p>" + b.Html + "</p>");
                    }
                    foreach (var fn in footnotes)
                        sb.AppendLine("  <aside class=\"footnote\"><p>" + fn.Html + "</p></aside>");
                    sb.AppendLine("</div>");
                }

                foreach (var ill in s.Illustrations)
                {
                    string imgRel = "opt_images/" + ill.ImageFile;
                    if (ill.IsLandscapeDiagram && File.Exists(ill.FullPath))
                    {
                        string rotName = Path.GetFileNameWithoutExtension(ill.ImageFile) + "_rot.jpg";
                        string rotFull = Path.Combine(optImgDir, rotName);
                        ImageTools.Rotate90(ill.FullPath, rotFull, opt.JpegQuality);
                        imgRel = "opt_images/" + rotName;
                    }

                    bool hasCap = !string.IsNullOrEmpty(ill.CaptionHtml);
                    string icls = ill.IsLandscapeDiagram ? "illus-page diagram" : (hasCap ? "illus-page" : "illus-page no-caption");
                    sb.AppendLine("<figure class=\"" + icls + "\">");
                    sb.AppendLine("  <img src=\"" + imgRel + "\" alt=\"Ilustração\"/>");
                    if (hasCap) sb.AppendLine("  <figcaption>" + ill.CaptionHtml + "</figcaption>");
                    else if (ill.IsLandscapeDiagram) sb.AppendLine("  <p class=\"tl-note\">" + BookAnalyzer.Esc(I18n.T("book_rotate_hint")) + "</p>");
                    sb.AppendLine("</figure>");
                }
            }

            sb.AppendLine("</body></html>");
            File.WriteAllText(htmlPath, sb.ToString(), new UTF8Encoding(false));
        }

        // Pure-C# ultra-fast PDF 1.4 writer for Visual/Scanned mode (embeds JPEGs directly via /DCTDecode!)
        private static void GenerateNativeImagePdf(BookDocument doc, string outPdfPath)
        {
            var imageFiles = new List<string>();
            if (!string.IsNullOrEmpty(doc.CoverPdfPath) && File.Exists(doc.CoverPdfPath))
                imageFiles.Add(doc.CoverPdfPath);

            foreach (var sec in doc.Sections)
                foreach (var ill in sec.Illustrations)
                    if (!string.IsNullOrEmpty(ill.FullPath) && File.Exists(ill.FullPath))
                        imageFiles.Add(ill.FullPath);

            if (imageFiles.Count == 0) throw new Exception("Nenhuma página encontrada para gerar o PDF.");

            if (File.Exists(outPdfPath)) File.Delete(outPdfPath);

            // Kindle 3:4 page size in points: 105mm x 140mm = 297.64pt x 396.85pt
            const double kW = 297.64;
            const double kH = 396.85;

            var offsets = new List<long>();
            using (var fs = new FileStream(outPdfPath, FileMode.Create, FileAccess.Write))
            {
                Action<string> writeAscii = (s) => { byte[] b = Encoding.ASCII.GetBytes(s); fs.Write(b, 0, b.Length); };
                Func<int> startObj = () => { offsets.Add(fs.Position); int id = offsets.Count; writeAscii(id + " 0 obj\n"); return id; };

                writeAscii("%PDF-1.4\n%\xE2\xE3\xCF\xD3\n");

                int catalogId = startObj(); // 1
                writeAscii("<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");

                // Reserve obj 2 for /Pages (we'll patch Kids after or know IDs in advance)
                // Each page uses 3 objects: Image (base+0), Content (base+1), Page (base+2), starting at obj 3
                var pageIds = new List<int>();
                for (int i = 0; i < imageFiles.Count; i++) pageIds.Add(3 + i * 3 + 2);

                int pagesId = startObj(); // 2
                writeAscii("<< /Type /Pages /Count " + pageIds.Count + " /Kids [ " + string.Join(" ", pageIds.ConvertAll(id => id + " 0 R")) + " ] >>\nendobj\n");

                for (int i = 0; i < imageFiles.Count; i++)
                {
                    byte[] jpg = File.ReadAllBytes(imageFiles[i]);
                    int pw, ph;
                    using (var bmp = new Bitmap(imageFiles[i])) { pw = bmp.Width; ph = bmp.Height; }

                    // Fit image inside Kindle page (full-bleed for cover, tiny 4pt margin for content pages)
                    double margin = (i == 0 && !string.IsNullOrEmpty(doc.CoverPdfPath)) ? 0.0 : 4.0;
                    double availW = kW - 2 * margin;
                    double availH = kH - 2 * margin;
                    double scale = Math.Min(availW / pw, availH / ph);
                    double dw = pw * scale;
                    double dh = ph * scale;
                    double dx = (kW - dw) / 2.0;
                    double dy = (kH - dh) / 2.0;

                    int imgId = startObj();
                    writeAscii(string.Format(CultureInfo.InvariantCulture,
                        "<< /Type /XObject /Subtype /Image /Width {0} /Height {1} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length {2} >>\nstream\n",
                        pw, ph, jpg.Length));
                    fs.Write(jpg, 0, jpg.Length);
                    writeAscii("\nendstream\nendobj\n");

                    string contentStr = string.Format(CultureInfo.InvariantCulture,
                        "q {0:F2} 0 0 {1:F2} {2:F2} {3:F2} cm /Im0 Do Q\n", dw, dh, dx, dy);
                    int contId = startObj();
                    writeAscii("<< /Length " + contentStr.Length + " >>\nstream\n" + contentStr + "endstream\nendobj\n");

                    int pgId = startObj();
                    writeAscii(string.Format(CultureInfo.InvariantCulture,
                        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {0:F2} {1:F2}] /Resources << /XObject << /Im0 {2} 0 R >> >> /Contents {3} 0 R >>\nendobj\n",
                        kW, kH, imgId, contId));
                }

                long xrefPos = fs.Position;
                writeAscii("xref\n0 " + (offsets.Count + 1) + "\n0000000000 65535 f \n");
                foreach (long off in offsets)
                    writeAscii(off.ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");

                writeAscii("trailer\n<< /Size " + (offsets.Count + 1) + " /Root 1 0 R >>\nstartxref\n" + xrefPos + "\n%%EOF\n");
            }
        }
    }
}
