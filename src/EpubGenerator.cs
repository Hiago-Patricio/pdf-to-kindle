using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml;

namespace PdfToKindle
{
    public static class EpubGenerator
    {
        private static readonly uint[] CrcTable = MakeCrcTable();
        private static uint[] MakeCrcTable()
        {
            uint[] t = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                uint c = i;
                for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? (0xEDB88320u ^ (c >> 1)) : (c >> 1);
                t[i] = c;
            }
            return t;
        }
        private static uint Crc32(byte[] data)
        {
            uint c = 0xFFFFFFFFu;
            for (int i = 0; i < data.Length; i++) c = CrcTable[(c ^ data[i]) & 0xFF] ^ (c >> 8);
            return c ^ 0xFFFFFFFFu;
        }

        private class EntryMeta
        {
            public byte[] Name;
            public ushort Method;
            public uint Crc, CompSize, UncompSize, Offset;
        }

        public static void Generate(BookDocument doc, string tempWorkDir, string outEpubPath)
        {
            if (Directory.Exists(tempWorkDir)) Directory.Delete(tempWorkDir, true);
            string metaInf = Path.Combine(tempWorkDir, "META-INF");
            string oebps = Path.Combine(tempWorkDir, "OEBPS");
            string oebpsImg = Path.Combine(oebps, "images");
            Directory.CreateDirectory(metaInf);
            Directory.CreateDirectory(oebpsImg);

            var utf8 = new UTF8Encoding(false);
            bool hasCover = !string.IsNullOrEmpty(doc.CoverEpubPath) && File.Exists(doc.CoverEpubPath);
            if (hasCover) File.Copy(doc.CoverEpubPath, Path.Combine(oebpsImg, "cover.jpg"), true);

            var addedImgs = new HashSet<string>();
            foreach (var sec in doc.Sections)
            {
                foreach (var ill in sec.Illustrations)
                {
                    if (!string.IsNullOrEmpty(ill.FullPath) && File.Exists(ill.FullPath) && addedImgs.Add(ill.ImageFile))
                        File.Copy(ill.FullPath, Path.Combine(oebpsImg, ill.ImageFile), true);
                }
            }

            // container.xml
            File.WriteAllText(Path.Combine(metaInf, "container.xml"),
@"<?xml version=""1.0"" encoding=""UTF-8""?>
<container version=""1.0"" xmlns=""urn:oasis:names:tc:opendocument:xmlns:container"">
  <rootfiles>
    <rootfile full-path=""OEBPS/content.opf"" media-type=""application/oebps-package+xml""/>
  </rootfiles>
</container>", utf8);

            // style.css
            File.WriteAllText(Path.Combine(oebps, "style.css"),
@"@charset ""UTF-8"";
body { margin: 0; padding: 0; line-height: 1.5; text-align: justify; -webkit-hyphens: auto; hyphens: auto; }
h1 { font-size: 1.5em; font-weight: bold; text-align: left; line-height: 1.25; margin: 1.2em 0 0.25em 0; padding-bottom: 0.25em; border-bottom: 1px solid #999999; page-break-after: avoid; break-after: avoid; }
h2 { font-size: 1.18em; font-weight: bold; text-align: left; margin: 1.3em 0 0.4em 0; page-break-after: avoid; break-after: avoid; }
p.subtitle { font-size: 0.94em; font-style: italic; text-align: left; text-indent: 0; margin: 0 0 1.2em 0; color: #555555; page-break-after: avoid; break-after: avoid; }
p { margin: 0 0 0.38em 0; text-indent: 1.35em; }
h1 + p, h2 + p, p.subtitle + p { text-indent: 0; }
blockquote.epigraph { margin: 1.8em 1.2em 0.5em 1.2em; font-style: italic; text-align: center; text-indent: 0; }
p.epigraph-author { text-align: right; font-style: italic; text-indent: 0; margin: 0 1.2em 1em 1.2em; }
figure.illus { margin: 1.2em 0 1.3em 0; padding: 0; text-align: center; page-break-inside: avoid; break-inside: avoid; }
figure.illus img { max-width: 100%; max-height: 84vh; width: auto; height: auto; display: block; margin: 0 auto; }
figcaption { font-size: 0.88em; font-style: italic; text-align: left; line-height: 1.38; margin: 0.55em 0.2em 0 0.2em; text-indent: 0; }
p.zoom-hint { font-size: 0.82em; font-style: italic; text-align: center; text-indent: 0; color: #666666; margin-top: 0.4em; }
aside.footnote { margin: 1.4em 0 0.5em 0; padding-top: 0.6em; border-top: 1px solid #aaaaaa; font-size: 0.86em; line-height: 1.4; }
aside.footnote p { text-indent: 0; margin: 0; }
.visual-page { margin: 0; padding: 0; text-align: center; }
.visual-page img { max-width: 100%; max-height: 98vh; width: auto; height: auto; display: block; margin: 0 auto; }
nav#toc ol { list-style-type: none; padding-left: 0; margin: 0.5em 0; }
nav#toc li { margin: 0.35em 0; line-height: 1.35; }
nav#toc a { text-decoration: none; }
", utf8);

            // cover.xhtml
            if (hasCover)
            {
                int cw = 1600, ch = 2560;
                try { using (var cb = new System.Drawing.Bitmap(doc.CoverEpubPath)) { cw = cb.Width; ch = cb.Height; } } catch { }
                File.WriteAllText(Path.Combine(oebps, "cover.xhtml"),
                    string.Format(
@"<?xml version=""1.0"" encoding=""UTF-8""?>
<!DOCTYPE html>
<html xmlns=""http://www.w3.org/1999/xhtml"" xmlns:epub=""http://www.idpf.org/2007/ops"" xml:lang=""{0}"" lang=""{0}"">
<head>
  <meta charset=""UTF-8""/>
  <title>Capa — {1}</title>
  <style type=""text/css"">html, body, div {{ margin: 0; padding: 0; height: 100%; width: 100%; text-align: center; }} svg {{ width: 100%; height: 100%; }}</style>
</head>
<body epub:type=""cover"">
  <div>
    <svg xmlns=""http://www.w3.org/2000/svg"" xmlns:xlink=""http://www.w3.org/1999/xlink"" version=""1.1"" width=""100%"" height=""100%"" viewBox=""0 0 {2} {3}"" preserveAspectRatio=""xMidYMid meet"">
      <image width=""{2}"" height=""{3}"" xlink:href=""images/cover.jpg""/>
    </svg>
  </div>
</body>
</html>", doc.Language, BookAnalyzer.Esc(doc.Title), cw, ch), utf8);
            }

            // Write each section XHTML
            foreach (var sec in doc.Sections)
            {
                var x = new StringBuilder();
                x.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
                x.AppendLine("<!DOCTYPE html>");
                x.AppendLine("<html xmlns=\"http://www.w3.org/1999/xhtml\" xmlns:epub=\"http://www.idpf.org/2007/ops\" xml:lang=\"" + doc.Language + "\" lang=\"" + doc.Language + "\">");
                x.AppendLine("<head>");
                x.AppendLine("  <meta charset=\"UTF-8\"/>");
                x.AppendLine("  <title>" + BookAnalyzer.Esc(sec.TocTitle) + "</title>");
                x.AppendLine("  <link rel=\"stylesheet\" type=\"text/css\" href=\"style.css\"/>");
                x.AppendLine("</head>");

                if (sec.Kind == "visualpage")
                {
                    x.AppendLine("<body class=\"visual-page\">");
                    foreach (var ill in sec.Illustrations)
                        x.AppendLine("  <div class=\"visual-page\"><img src=\"images/" + ill.ImageFile + "\" alt=\"" + BookAnalyzer.Esc(sec.TocTitle) + "\"/></div>");
                    x.AppendLine("</body></html>");
                }
                else
                {
                    x.AppendLine("<body>");
                    x.AppendLine("  <section>");
                    if (!string.IsNullOrEmpty(sec.Title))
                        x.AppendLine("    <h1>" + BookAnalyzer.Esc(sec.Title) + "</h1>");
                    if (!string.IsNullOrEmpty(sec.Subtitle))
                        x.AppendLine("    <p class=\"subtitle\">" + BookAnalyzer.Esc(sec.Subtitle) + "</p>");

                    var footnotes = new List<BookBlock>();
                    foreach (var b in sec.Blocks)
                    {
                        if (b.Type == "footnote") { footnotes.Add(b); continue; }
                        if (b.Type == "h2") x.AppendLine("    <h2>" + b.Html + "</h2>");
                        else if (b.Type == "quote") x.AppendLine("    <blockquote class=\"epigraph\">" + b.Html + "</blockquote>");
                        else if (b.Type == "quote_author") x.AppendLine("    <p class=\"epigraph-author\">" + b.Html + "</p>");
                        else x.AppendLine("    <p>" + b.Html + "</p>");
                    }
                    foreach (var fn in footnotes)
                        x.AppendLine("    <aside class=\"footnote\" epub:type=\"footnote\"><p>" + fn.Html + "</p></aside>");

                    foreach (var ill in sec.Illustrations)
                    {
                        x.AppendLine("    <figure class=\"illus\">");
                        string alt = string.IsNullOrEmpty(ill.CaptionPlain) ? ("Ilustração — " + sec.Title) : ill.CaptionPlain;
                        x.AppendLine("      <img src=\"images/" + ill.ImageFile + "\" alt=\"" + BookAnalyzer.Esc(alt) + "\"/>");
                        if (!string.IsNullOrEmpty(ill.CaptionHtml))
                            x.AppendLine("      <figcaption>" + ill.CaptionHtml + "</figcaption>");
                        if (ill.IsLandscapeDiagram)
                            x.AppendLine("      <p class=\"zoom-hint\">" + BookAnalyzer.Esc(I18n.T("book_zoom_hint")) + "</p>");
                        x.AppendLine("    </figure>");
                    }
                    x.AppendLine("  </section>");
                    x.AppendLine("</body></html>");
                }

                string xmlText = x.ToString();
                // Validate XML before writing
                var xd = new XmlDocument { XmlResolver = null };
                xd.LoadXml(xmlText.Replace("<!DOCTYPE html>", ""));
                File.WriteAllText(Path.Combine(oebps, sec.FileName), xmlText, utf8);
            }

            // Build TOC entries (for visual-only books with many pages, index every 10 pages + page 1 so TOC stays clean)
            var tocSections = new List<BookSection>();
            if (doc.IsVisualOnly && doc.Sections.Count > 30)
            {
                for (int i = 0; i < doc.Sections.Count; i++)
                    if (i == 0 || (i + 1) % 10 == 0 || i == doc.Sections.Count - 1) tocSections.Add(doc.Sections[i]);
            }
            else tocSections.AddRange(doc.Sections);

            // nav.xhtml
            var nav = new StringBuilder();
            nav.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
            nav.AppendLine("<!DOCTYPE html>");
            nav.AppendLine("<html xmlns=\"http://www.w3.org/1999/xhtml\" xmlns:epub=\"http://www.idpf.org/2007/ops\" xml:lang=\"" + doc.Language + "\" lang=\"" + doc.Language + "\">");
            nav.AppendLine("<head><meta charset=\"UTF-8\"/><title>" + BookAnalyzer.Esc(I18n.T("book_toc")) + "</title><link rel=\"stylesheet\" type=\"text/css\" href=\"style.css\"/></head>");
            nav.AppendLine("<body><nav epub:type=\"toc\" id=\"toc\"><h1>" + BookAnalyzer.Esc(I18n.T("book_toc")) + "</h1><ol>");
            foreach (var sec in tocSections)
                nav.AppendLine("  <li><a href=\"" + sec.FileName + "\">" + BookAnalyzer.Esc(sec.TocTitle) + "</a></li>");
            nav.AppendLine("</ol></nav>");
            nav.AppendLine("<nav epub:type=\"landmarks\" hidden=\"hidden\"><ol>");
            if (hasCover) nav.AppendLine("  <li><a epub:type=\"cover\" href=\"cover.xhtml\">" + BookAnalyzer.Esc(I18n.T("book_cover")) + "</a></li>");
            nav.AppendLine("  <li><a epub:type=\"toc\" href=\"nav.xhtml\">" + BookAnalyzer.Esc(I18n.T("book_toc")) + "</a></li>");
            if (doc.Sections.Count > 0) nav.AppendLine("  <li><a epub:type=\"bodymatter\" href=\"" + doc.Sections[0].FileName + "\">" + BookAnalyzer.Esc(I18n.T("book_start")) + "</a></li>");
            nav.AppendLine("</ol></nav></body></html>");
            File.WriteAllText(Path.Combine(oebps, "nav.xhtml"), nav.ToString(), utf8);

            // toc.ncx
            string bookUuid = "urn:uuid:" + Guid.NewGuid().ToString();
            var ncx = new StringBuilder();
            ncx.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
            ncx.AppendLine("<ncx xmlns=\"http://www.daisy.org/z3986/2005/ncx/\" version=\"2005-1\">");
            ncx.AppendLine("  <head><meta name=\"dtb:uid\" content=\"" + bookUuid + "\"/><meta name=\"dtb:depth\" content=\"1\"/><meta name=\"dtb:totalPageCount\" content=\"0\"/><meta name=\"dtb:maxPageNumber\" content=\"0\"/></head>");
            ncx.AppendLine("  <docTitle><text>" + BookAnalyzer.Esc(doc.Title) + "</text></docTitle>");
            if (!string.IsNullOrWhiteSpace(doc.Author))
                ncx.AppendLine("  <docAuthor><text>" + BookAnalyzer.Esc(doc.Author) + "</text></docAuthor>");
            ncx.AppendLine("  <navMap>");
            int po = 1;
            foreach (var sec in tocSections)
            {
                ncx.AppendLine("    <navPoint id=\"np_" + po + "\" playOrder=\"" + po + "\"><navLabel><text>" + BookAnalyzer.Esc(sec.TocTitle) + "</text></navLabel><content src=\"" + sec.FileName + "\"/></navPoint>");
                po++;
            }
            ncx.AppendLine("  </navMap></ncx>");
            File.WriteAllText(Path.Combine(oebps, "toc.ncx"), ncx.ToString(), utf8);

            // content.opf
            string modified = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
            var opf = new StringBuilder();
            opf.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
            opf.AppendLine("<package xmlns=\"http://www.idpf.org/2007/opf\" version=\"3.0\" unique-identifier=\"bookid\" xml:lang=\"" + doc.Language + "\">");
            opf.AppendLine("  <metadata xmlns:dc=\"http://purl.org/dc/elements/1.1/\">");
            opf.AppendLine("    <dc:identifier id=\"bookid\">" + bookUuid + "</dc:identifier>");
            opf.AppendLine("    <dc:title>" + BookAnalyzer.Esc(doc.Title) + "</dc:title>");
            if (!string.IsNullOrWhiteSpace(doc.Author))
                opf.AppendLine("    <dc:creator>" + BookAnalyzer.Esc(doc.Author) + "</dc:creator>");
            opf.AppendLine("    <dc:language>" + doc.Language + "</dc:language>");
            opf.AppendLine("    <meta property=\"dcterms:modified\">" + modified + "</meta>");
            if (hasCover) opf.AppendLine("    <meta name=\"cover\" content=\"cover-img\"/>");
            opf.AppendLine("  </metadata>");
            opf.AppendLine("  <manifest>");
            opf.AppendLine("    <item id=\"style\" href=\"style.css\" media-type=\"text/css\"/>");
            opf.AppendLine("    <item id=\"ncx\" href=\"toc.ncx\" media-type=\"application/x-dtbncx+xml\"/>");
            opf.AppendLine("    <item id=\"nav\" href=\"nav.xhtml\" media-type=\"application/xhtml+xml\" properties=\"nav\"/>");
            if (hasCover)
            {
                opf.AppendLine("    <item id=\"cover\" href=\"cover.xhtml\" media-type=\"application/xhtml+xml\" properties=\"svg\"/>");
                opf.AppendLine("    <item id=\"cover-img\" href=\"images/cover.jpg\" media-type=\"image/jpeg\" properties=\"cover-image\"/>");
            }
            foreach (var sec in doc.Sections)
                opf.AppendLine("    <item id=\"" + sec.Id + "\" href=\"" + sec.FileName + "\" media-type=\"application/xhtml+xml\"/>");
            foreach (var img in addedImgs)
                opf.AppendLine("    <item id=\"i_" + Path.GetFileNameWithoutExtension(img) + "\" href=\"images/" + img + "\" media-type=\"image/jpeg\"/>");
            opf.AppendLine("  </manifest>");
            opf.AppendLine("  <spine toc=\"ncx\">");
            if (hasCover) opf.AppendLine("    <itemref idref=\"cover\" linear=\"no\"/>");
            if (!doc.IsVisualOnly) opf.AppendLine("    <itemref idref=\"nav\"/>");
            foreach (var sec in doc.Sections)
                opf.AppendLine("    <itemref idref=\"" + sec.Id + "\"/>");
            opf.AppendLine("  </spine>");
            opf.AppendLine("  <guide>");
            if (hasCover) opf.AppendLine("    <reference type=\"cover\" title=\"Capa\" href=\"cover.xhtml\"/>");
            opf.AppendLine("    <reference type=\"toc\" title=\"Sumário\" href=\"nav.xhtml\"/>");
            if (doc.Sections.Count > 0) opf.AppendLine("    <reference type=\"text\" title=\"Início\" href=\"" + doc.Sections[0].FileName + "\"/>");
            opf.AppendLine("  </guide>");
            opf.AppendLine("</package>");
            File.WriteAllText(Path.Combine(oebps, "content.opf"), opf.ToString(), utf8);

            // Pack spec-compliant EPUB ZIP (uncompressed STORE method 0 mimetype at offset 0!)
            PackEpubZip(tempWorkDir, outEpubPath);
        }

        private static void PackEpubZip(string sourceDir, string epubPath)
        {
            if (File.Exists(epubPath)) File.Delete(epubPath);
            var entries = new List<EntryMeta>();

            using (var fs = new FileStream(epubPath, FileMode.Create, FileAccess.Write))
            using (var bw = new BinaryWriter(fs))
            {
                Action<string, byte[], bool> addFile = (relName, raw, compress) =>
                {
                    byte[] nameBytes = Encoding.UTF8.GetBytes(relName.Replace('\\', '/'));
                    uint crc = Crc32(raw);
                    byte[] payload = raw;
                    ushort method = 0; // STORE
                    if (compress && raw.Length > 0)
                    {
                        using (var ms = new MemoryStream())
                        {
                            using (var ds = new DeflateStream(ms, CompressionLevel.Optimal, true))
                                ds.Write(raw, 0, raw.Length);
                            byte[] deflated = ms.ToArray();
                            if (deflated.Length < raw.Length) { payload = deflated; method = 8; }
                        }
                    }

                    uint offset = (uint)fs.Position;
                    bw.Write(0x04034B50u);
                    bw.Write((ushort)20);
                    bw.Write((ushort)0x0800);
                    bw.Write(method);
                    bw.Write((ushort)0);
                    bw.Write((ushort)0x5421);
                    bw.Write(crc);
                    bw.Write((uint)payload.Length);
                    bw.Write((uint)raw.Length);
                    bw.Write((ushort)nameBytes.Length);
                    bw.Write((ushort)0);
                    bw.Write(nameBytes);
                    bw.Write(payload);

                    entries.Add(new EntryMeta {
                        Name = nameBytes, Method = method, Crc = crc,
                        CompSize = (uint)payload.Length, UncompSize = (uint)raw.Length, Offset = offset
                    });
                };

                addFile("mimetype", Encoding.ASCII.GetBytes("application/epub+zip"), false);

                var allFiles = Directory.GetFiles(sourceDir, "*", SearchOption.AllDirectories);
                Array.Sort(allFiles, StringComparer.Ordinal);
                foreach (var f in allFiles)
                {
                    string rel = f.Substring(sourceDir.Length + 1).Replace('\\', '/');
                    if (rel == "mimetype") continue;
                    bool compress = !rel.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) && !rel.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase);
                    addFile(rel, File.ReadAllBytes(f), compress);
                }

                uint cdStart = (uint)fs.Position;
                foreach (var e in entries)
                {
                    bw.Write(0x02014B50u);
                    bw.Write((ushort)20);
                    bw.Write((ushort)20);
                    bw.Write((ushort)0x0800);
                    bw.Write(e.Method);
                    bw.Write((ushort)0);
                    bw.Write((ushort)0x5421);
                    bw.Write(e.Crc);
                    bw.Write(e.CompSize);
                    bw.Write(e.UncompSize);
                    bw.Write((ushort)e.Name.Length);
                    bw.Write((ushort)0);
                    bw.Write((ushort)0);
                    bw.Write((ushort)0);
                    bw.Write((ushort)0);
                    bw.Write(0u);
                    bw.Write(e.Offset);
                    bw.Write(e.Name);
                }
                uint cdSize = (uint)fs.Position - cdStart;

                bw.Write(0x06054B50u);
                bw.Write((ushort)0);
                bw.Write((ushort)0);
                bw.Write((ushort)entries.Count);
                bw.Write((ushort)entries.Count);
                bw.Write(cdSize);
                bw.Write(cdStart);
                bw.Write((ushort)0);
            }
        }
    }
}
