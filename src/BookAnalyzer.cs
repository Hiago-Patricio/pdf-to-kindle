using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace PdfToKindle
{
    public class BookAnalyzer
    {
        private class LineObj
        {
            public double Y, MinX, MaxFS;
            public bool AnyBold, AllItalic;
            public string Plain;
            public string Html;
        }

        public static string Esc(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
        }

        public static bool ShouldUseVisualMode(RawPdfData raw)
        {
            if (raw == null || raw.Pages.Count == 0) return true;
            int totalChars = 0;
            int textPages = 0;
            foreach (var p in raw.Pages)
            {
                int pageChars = 0;
                foreach (var r in p.Runs)
                    if (!string.IsNullOrWhiteSpace(r.Text)) pageChars += r.Text.Trim().Length;
                totalChars += pageChars;
                if (pageChars >= 60) textPages++;
            }
            double avg = (double)totalChars / raw.Pages.Count;
            double textRatio = (double)textPages / raw.Pages.Count;
            // If very little extractable text, treat as scanned/comic/visual PDF
            return avg < 45.0 || textRatio < 0.15;
        }

        private static List<LineObj> GroupPageLines(RawPage p)
        {
            var groups = new List<List<RawRun>>();
            var groupYs = new List<double>();

            foreach (var r in p.Runs)
            {
                int idx = -1;
                for (int g = 0; g < groups.Count; g++)
                {
                    if (Math.Abs(groupYs[g] - r.Y) <= 3.5) { idx = g; break; }
                }
                if (idx < 0)
                {
                    groups.Add(new List<RawRun> { r });
                    groupYs.Add(r.Y);
                }
                else groups[idx].Add(r);
            }

            var order = Enumerable.Range(0, groups.Count).OrderByDescending(i => groupYs[i]).ToList();
            var result = new List<LineObj>();

            foreach (int gi in order)
            {
                var runs = groups[gi];
                var plainSb = new StringBuilder();
                double minX = double.MaxValue, maxFs = 0;
                bool anyBold = false, allItalic = true;

                var merged = new List<Tuple<bool, bool, string>>();
                foreach (var r in runs)
                {
                    if (r.X < minX) minX = r.X;
                    if (r.FontSize > maxFs) maxFs = r.FontSize;
                    if (r.Bold) anyBold = true;
                    if (!r.Italic && !string.IsNullOrWhiteSpace(r.Text)) allItalic = false;
                    plainSb.Append(r.Text);

                    if (merged.Count > 0 && merged[merged.Count - 1].Item1 == r.Bold && merged[merged.Count - 1].Item2 == r.Italic)
                    {
                        var last = merged[merged.Count - 1];
                        merged[merged.Count - 1] = Tuple.Create(last.Item1, last.Item2, last.Item3 + r.Text);
                    }
                    else merged.Add(Tuple.Create(r.Bold, r.Italic, r.Text));
                }

                string plain = Regex.Replace(plainSb.ToString(), @"\s+", " ").Trim();
                if (string.IsNullOrEmpty(plain)) continue;

                var htmlSb = new StringBuilder();
                foreach (var seg in merged)
                {
                    string t = Regex.Replace(seg.Item3, @"\s+", " ");
                    if (string.IsNullOrEmpty(t)) continue;
                    string et = Esc(t);
                    if (seg.Item1 && seg.Item2) htmlSb.Append("<strong><em>" + et + "</em></strong>");
                    else if (seg.Item1) htmlSb.Append("<strong>" + et + "</strong>");
                    else if (seg.Item2) htmlSb.Append("<em>" + et + "</em>");
                    else htmlSb.Append(et);
                }
                string html = htmlSb.ToString().Replace("</em> <em>", " ").Replace("</strong> <strong>", " ")
                    .Replace("</em><em>", "").Replace("</strong><strong>", "");
                html = Regex.Replace(html, @"\s+", " ").Trim();

                result.Add(new LineObj {
                    Y = groupYs[gi], MinX = minX, MaxFS = maxFs,
                    AnyBold = anyBold, AllItalic = allItalic,
                    Plain = plain, Html = html
                });
            }
            return result;
        }

        private static string NormalizeHeaderKey(string s)
        {
            string k = Regex.Replace(s.ToLowerInvariant(), @"\d+", "#");
            k = Regex.Replace(k, @"[^a-zà-ÿ#]+", " ").Trim();
            return k;
        }

        private static string JoinLines(List<string> lines)
        {
            if (lines.Count == 0) return "";
            var sb = new StringBuilder(lines[0]);
            for (int i = 1; i < lines.Count; i++)
            {
                string prevPlain = Regex.Replace(sb.ToString(), "<[^>]+>", "");
                if (prevPlain.EndsWith("-"))
                    sb.Append(lines[i]);
                else
                    sb.Append(" ").Append(lines[i]);
            }
            string res = sb.ToString();
            res = res.Replace("</em> <em>", " ").Replace("</strong> <strong>", " ")
                .Replace("</em><em>", "").Replace("</strong><strong>", "");
            return Regex.Replace(res, @"\s+", " ").Trim();
        }

        public static string Slug(string s)
        {
            if (string.IsNullOrEmpty(s)) return "sec";
            string norm = s.Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder();
            foreach (char c in norm)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                {
                    if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
                    else if (sb.Length > 0 && sb[sb.Length - 1] != '_') sb.Append('_');
                }
            }
            string r = sb.ToString().Trim('_');
            if (r.Length > 32) r = r.Substring(0, 32).Trim('_');
            return string.IsNullOrEmpty(r) ? "sec" : r;
        }

        public static BookDocument AnalyzeTextBook(RawPdfData raw, ConvertOptions opt, string optImgDir, Action<string> log = null)
        {
            Directory.CreateDirectory(optImgDir);
            var doc = new BookDocument { IsVisualOnly = false };

            // Determine Title & Author
            string fileBase = Path.GetFileNameWithoutExtension(opt.InputPdfPath);
            doc.Title = !string.IsNullOrWhiteSpace(opt.OverrideTitle)
                ? opt.OverrideTitle.Trim()
                : (!string.IsNullOrWhiteSpace(raw.MetaTitle) && raw.MetaTitle.Length > 1 && !raw.MetaTitle.StartsWith("Layer"))
                    ? raw.MetaTitle.Trim()
                    : fileBase;
            doc.Author = !string.IsNullOrWhiteSpace(opt.OverrideAuthor)
                ? opt.OverrideAuthor.Trim()
                : (!string.IsNullOrWhiteSpace(raw.MetaAuthor) ? raw.MetaAuthor.Trim() : "");

            // 1. Group lines on every page
            var allPageLines = new List<List<LineObj>>();
            for (int i = 0; i < raw.Pages.Count; i++)
                allPageLines.Add(GroupPageLines(raw.Pages[i]));

            // 2. Detect repeating running headers & footers automatically across the whole PDF
            var headerCounts = new Dictionary<string, int>();
            var footerCounts = new Dictionary<string, int>();
            for (int i = 0; i < raw.Pages.Count; i++)
            {
                double ph = raw.Pages[i].Height > 0 ? raw.Pages[i].Height : 842.0;
                foreach (var ln in allPageLines[i])
                {
                    if (ln.Y > ph * 0.89 && ln.Plain.Length <= 90)
                    {
                        string k = NormalizeHeaderKey(ln.Plain);
                        if (!string.IsNullOrEmpty(k)) headerCounts[k] = headerCounts.ContainsKey(k) ? headerCounts[k] + 1 : 1;
                    }
                    if (ln.Y < ph * 0.09 && ln.Plain.Length <= 90)
                    {
                        string k = NormalizeHeaderKey(ln.Plain);
                        if (!string.IsNullOrEmpty(k)) footerCounts[k] = footerCounts.ContainsKey(k) ? footerCounts[k] + 1 : 1;
                    }
                }
            }

            int repeatThreshold = Math.Max(3, raw.Pages.Count / 10);
            var headerKeys = new HashSet<string>(headerCounts.Where(kv => kv.Value >= repeatThreshold).Select(kv => kv.Key));
            var footerKeys = new HashSet<string>(footerCounts.Where(kv => kv.Value >= repeatThreshold).Select(kv => kv.Key));
            // Also fuzzy-catch headers sharing major words with dominant header
            var topHeaderTokens = new HashSet<string>(headerKeys.SelectMany(k => k.Split(' ').Where(w => w.Length >= 4)));

            // Strip headers & footers and compute global typography stats (median body font size, line gap, left margin)
            var cleanPages = new List<List<LineObj>>();
            var bodyFontSizes = new List<double>();
            var lineGaps = new List<double>();
            var leftMargins = new List<double>();

            for (int i = 0; i < raw.Pages.Count; i++)
            {
                double ph = raw.Pages[i].Height > 0 ? raw.Pages[i].Height : 842.0;
                var kept = new List<LineObj>();
                foreach (var ln in allPageLines[i])
                {
                    if (ln.Y > ph * 0.89 && ln.Plain.Length <= 90)
                    {
                        string k = NormalizeHeaderKey(ln.Plain);
                        if (headerKeys.Contains(k) || Regex.IsMatch(ln.Plain, @"^\d+$")) continue;
                        if (topHeaderTokens.Count > 0 && k.Split(' ').Count(w => topHeaderTokens.Contains(w)) >= 2) continue;
                    }
                    if (ln.Y < ph * 0.09 && ln.Plain.Length <= 90)
                    {
                        string k = NormalizeHeaderKey(ln.Plain);
                        if (footerKeys.Contains(k) || Regex.IsMatch(ln.Plain, @"^[-–—\s]*\d+[-–—\s]*$")) continue;
                    }
                    kept.Add(ln);
                }
                cleanPages.Add(kept);

                for (int li = 0; li < kept.Count; li++)
                {
                    if (kept[li].Plain.Length > 35)
                    {
                        bodyFontSizes.Add(Math.Round(kept[li].MaxFS, 1));
                        leftMargins.Add(Math.Round(kept[li].MinX, 0));
                    }
                    if (li > 0)
                    {
                        double dy = kept[li - 1].Y - kept[li].Y;
                        if (dy > 5 && dy < 40) lineGaps.Add(Math.Round(dy, 1));
                    }
                }
            }

            double medianFs = bodyFontSizes.Count > 0 ? bodyFontSizes.OrderBy(v => v).ElementAt(bodyFontSizes.Count / 2) : 12.0;
            double medianGap = lineGaps.Count > 0 ? lineGaps.OrderBy(v => v).ElementAt(lineGaps.Count / 2) : 14.5;
            double baseLeftX = leftMargins.Count > 0 ? leftMargins.OrderBy(v => v).ElementAt(leftMargins.Count / 4) : 72.0;
            double indentThreshold = baseLeftX + 16.0;
            double paraGapThreshold = Math.Max(medianGap * 1.42, medianGap + 5.5);

            if (log != null)
                log(string.Format("Tipografia detectada: fonte corpo={0:F1}pt, entrelinha={1:F1}pt, margem esq={2:F0}pt, cabeçalhos removidos={3}.",
                    medianFs, medianGap, baseLeftX, headerKeys.Count + footerKeys.Count));

            // 3. Detect if Page 1 is already a full-page cover image
            int startPageIdx = 0;
            string detectedPage1Cover = null;
            if (raw.Pages.Count > 0 && opt.Cover == CoverMode.Auto)
            {
                var p0 = raw.Pages[0];
                int p0Chars = cleanPages[0].Sum(l => l.Plain.Length);
                if (p0.Images.Count == 1 && p0Chars < 80)
                {
                    var im = p0.Images[0];
                    if (im.PixelH >= im.PixelW && im.PixelW >= 300)
                    {
                        detectedPage1Cover = im.FilePath;
                        startPageIdx = 1;
                        if (log != null) log("Capa detectada automaticamente na página 1 do PDF.");
                    }
                }
            }

            // 4. Optimize images & assemble sections
            int secNum = 0;
            BookSection currentSec = null;
            string bestCoverCandidate = null;
            double bestCoverScore = -1;

            Func<RawPage, List<LineObj>, List<BookIllustration>> buildPageImages = (rp, lines) =>
            {
                var res = new List<BookIllustration>();
                string capPlain = JoinLines(lines.Select(l => l.Plain).ToList());
                string capHtml = JoinLines(lines.Select(l => l.Html).ToList());
                if (capHtml.StartsWith("<em>") && capHtml.EndsWith("</em>") && capHtml.IndexOf("</em>") == capHtml.Length - 5)
                    capHtml = capHtml.Substring(4, capHtml.Length - 9);

                for (int ii = 0; ii < rp.Images.Count; ii++)
                {
                    var im = rp.Images[ii];
                    if (string.IsNullOrEmpty(im.FilePath) || !File.Exists(im.FilePath)) continue;

                    bool isLandscapeDiagram = (im.PixelW > im.PixelH * 1.25 && im.PixelW >= 900);
                    string dstName = string.Format("img_{0:D4}_{1}.jpg", rp.PageNumber, ii + 1);
                    string dstPath = Path.Combine(optImgDir, dstName);
                    ImageTools.OptimizeImage(im.FilePath, dstPath, opt.JpegQuality, isLandscapeDiagram ? 2000 : 1400, opt.GrayscaleEInk);

                    // Track best portrait illustration for generated cover fallback
                    if (im.PixelH > im.PixelW && im.PixelW >= 350)
                    {
                        double score = im.PixelW * im.PixelH;
                        // Slightly prefer illustrations early-ish in the book (like classic iconic art)
                        if (rp.PageNumber <= 25) score *= 1.35;
                        if (score > bestCoverScore) { bestCoverScore = score; bestCoverCandidate = im.FilePath; }
                    }

                    res.Add(new BookIllustration {
                        ImageFile = dstName, FullPath = dstPath,
                        PixelW = im.PixelW, PixelH = im.PixelH,
                        CaptionHtml = (ii == rp.Images.Count - 1) ? capHtml : "",
                        CaptionPlain = (ii == rp.Images.Count - 1) ? capPlain : "",
                        IsLandscapeDiagram = isLandscapeDiagram
                    });
                }
                return res;
            };

            Action<List<LineObj>, BookSection> appendBodyLines = (lines, sec) =>
            {
                if (lines.Count == 0) return;
                // Compute local gap for pages that might use wider line spacing (e.g. front matter)
                var localGaps = new List<double>();
                for (int k = 1; k < lines.Count; k++)
                {
                    double d = lines[k - 1].Y - lines[k].Y;
                    if (d > 5 && d < 35) localGaps.Add(d);
                }
                double localMed = localGaps.Count >= 3 ? localGaps.OrderBy(v => v).ElementAt(localGaps.Count / 2) : medianGap;
                double localParaGap = Math.Max(localMed * 1.32, localMed + 4.5);

                var curHtml = new List<string>();
                var curPlain = new List<string>();
                string curType = "p";
                double prevY = double.NaN;

                Action flush = () =>
                {
                    if (curPlain.Count == 0) return;
                    sec.Blocks.Add(new BookBlock {
                        Type = curType,
                        Html = JoinLines(curHtml),
                        Plain = JoinLines(curPlain)
                    });
                    curHtml.Clear();
                    curPlain.Clear();
                };

                foreach (var ln in lines)
                {
                    double dy = double.IsNaN(prevY) ? 0 : (prevY - ln.Y);
                    prevY = ln.Y;

                    // Subheading inside page
                    if (curPlain.Count > 0 && ln.Plain.Length <= 70 && (ln.MaxFS >= medianFs * 1.15 || (ln.AnyBold && dy > localParaGap * 1.2 && !ln.Plain.EndsWith("."))))
                    {
                        flush();
                        sec.Blocks.Add(new BookBlock { Type = "h2", Plain = ln.Plain.TrimEnd(':'), Html = Esc(ln.Plain.TrimEnd(':')) });
                        curType = "p";
                        continue;
                    }

                    // Footnote start
                    if (Regex.IsMatch(ln.Plain, @"^[¹²³]"))
                    {
                        flush();
                        curType = "footnote";
                        curHtml.Add(ln.Html);
                        curPlain.Add(ln.Plain);
                        continue;
                    }

                    bool isContPunct = Regex.IsMatch(ln.Plain, @"^[.,;:!?)]") && !ln.Plain.StartsWith("...");
                    bool isLowerCont = curPlain.Count > 0 && Regex.IsMatch(ln.Plain, @"^[a-záàâãéêíóôõúç]") && curType == "p";

                    bool newPara = false;
                    if (curPlain.Count > 0 && !isContPunct && !isLowerCont)
                    {
                        if (curType == "footnote") { if (dy > 20) newPara = true; }
                        else
                        {
                            if (dy >= localParaGap) newPara = true;
                            else if (ln.MinX >= indentThreshold && Math.Abs(ln.MinX - baseLeftX) < 120) newPara = true;
                        }
                    }

                    if (newPara) { flush(); curType = "p"; }

                    if (isContPunct && curPlain.Count > 0)
                    {
                        curHtml[curHtml.Count - 1] += ln.Html;
                        curPlain[curPlain.Count - 1] += ln.Plain;
                    }
                    else
                    {
                        curHtml.Add(ln.Html);
                        curPlain.Add(ln.Plain);
                    }
                }
                flush();
            };

            for (int pi = startPageIdx; pi < raw.Pages.Count; pi++)
            {
                var rp = raw.Pages[pi];
                var lines = cleanPages[pi];

                // Skip blank pages
                if (opt.RemoveBlankPages && lines.Count == 0 && rp.Images.Count == 0) continue;

                // Pure illustration (or illustration + short italic caption) page
                bool isIllustrationPage = rp.Images.Count > 0 && (lines.Count == 0 || (lines.Count <= 8 && lines.All(l => l.AllItalic || l.Plain.Length < 110)));
                if (isIllustrationPage)
                {
                    var ills = buildPageImages(rp, lines);
                    if (ills.Count > 0)
                    {
                        if (currentSec == null)
                        {
                            secNum++;
                            currentSec = new BookSection {
                                Id = string.Format("sec_{0:D3}", secNum),
                                FileName = string.Format("sec_{0:D3}_ilustracao.xhtml", secNum),
                                TocTitle = ills[0].IsLandscapeDiagram ? "Diagrama / Ilustração" : "Ilustração",
                                Title = ills[0].IsLandscapeDiagram ? "Diagrama" : "",
                                Kind = "chapter"
                            };
                            doc.Sections.Add(currentSec);
                        }
                        currentSec.Illustrations.AddRange(ills);
                    }
                    continue;
                }

                // Decide if this text page starts a NEW chapter/section
                bool startsNewSection = false;
                string headingTitle = null;
                int bodyStartIdx = 0;

                if (lines.Count > 0)
                {
                    var first = lines[0];
                    double gapAfterFirst = (lines.Count > 1) ? (first.Y - lines[1].Y) : 30.0;
                    bool looksLikeHeading =
                        first.Plain.Length <= 80 &&
                        !first.Plain.EndsWith(".") &&
                        !first.Plain.EndsWith(",") &&
                        !first.Plain.EndsWith(";") &&
                        (first.MaxFS >= medianFs * 1.12 ||
                         first.AnyBold ||
                         (gapAfterFirst >= medianGap * 1.45 && first.Plain.Length <= 65) ||
                         Regex.IsMatch(first.Plain, @"^(Cap[ií]tulo|Chapter|Parte|Part|Pr[oó]logo|Ep[ií]logo|Pref[aá]cio|Introdu[çc][aã]o|Dedicat[oó]ria|Agradecimentos|Sum[aá]rio|Nota)", RegexOptions.IgnoreCase));

                    // Special case: short title-only page (e.g. Title + Author)
                    if (lines.Count <= 4 && lines.Sum(l => l.Plain.Length) < 120 && rp.Images.Count == 0)
                    {
                        if (string.IsNullOrWhiteSpace(doc.Author) && lines.Count >= 2 && lines[1].Plain.Length < 50)
                            doc.Author = lines[1].Plain;
                        if (currentSec != null) continue; // skip redundant bare half-title page
                    }

                    if (looksLikeHeading)
                    {
                        startsNewSection = true;
                        headingTitle = first.Plain.TrimEnd(':').Trim();
                        bodyStartIdx = 1;
                    }
                    else if (currentSec == null)
                    {
                        startsNewSection = true;
                        headingTitle = (pi <= 1) ? "Início" : string.Format("Seção {0}", secNum + 1);
                        bodyStartIdx = 0;
                    }
                    else if (currentSec.Illustrations.Count > 0)
                    {
                        // After an illustration page, start a clean new section even if heading wasn't bold
                        startsNewSection = true;
                        headingTitle = (first.Plain.Length <= 75 && !first.Plain.EndsWith(".")) ? first.Plain.TrimEnd(':').Trim() : string.Format("Seção {0}", secNum + 1);
                        bodyStartIdx = (first.Plain.Length <= 75 && !first.Plain.EndsWith(".")) ? 1 : 0;
                    }
                }

                if (startsNewSection)
                {
                    secNum++;
                    string mainTitle = headingTitle;
                    string subTitle = null;
                    var pm = Regex.Match(headingTitle ?? "", @"^(.+?)\s*\(([^)]+)\)$");
                    if (pm.Success)
                    {
                        mainTitle = pm.Groups[1].Value.Trim();
                        subTitle = pm.Groups[2].Value.Trim();
                    }
                    string tocTitle = Regex.Replace(mainTitle ?? "", @"[¹²³]", "").Trim();
                    if (!string.IsNullOrEmpty(subTitle)) tocTitle += " (" + subTitle + ")";

                    currentSec = new BookSection {
                        Id = string.Format("sec_{0:D3}", secNum),
                        FileName = string.Format("sec_{0:D3}_{1}.xhtml", secNum, Slug(mainTitle)),
                        TocTitle = tocTitle,
                        Title = mainTitle,
                        Subtitle = subTitle,
                        Kind = "chapter"
                    };
                    doc.Sections.Add(currentSec);
                }

                appendBodyLines(lines.Skip(bodyStartIdx).ToList(), currentSec);

                // If page had both body text AND inline images
                if (rp.Images.Count > 0)
                {
                    var ills = buildPageImages(rp, new List<LineObj>());
                    currentSec.Illustrations.AddRange(ills);
                }
            }

            // 5. Build Cover according to CoverMode
            PrepareCovers(doc, opt, optImgDir, detectedPage1Cover, bestCoverCandidate);
            return doc;
        }

        public static void PrepareCovers(BookDocument doc, ConvertOptions opt, string outDir, string detectedCoverPath, string bestArtPath)
        {
            if (opt.Cover == CoverMode.None) return;

            string epubCover = Path.Combine(outDir, "cover_epub.jpg");
            string pdfCover = Path.Combine(outDir, "cover_pdf.jpg");

            if (opt.Cover == CoverMode.CustomFile && !string.IsNullOrEmpty(opt.CustomCoverPath) && File.Exists(opt.CustomCoverPath))
            {
                ImageTools.OptimizeImage(opt.CustomCoverPath, epubCover, 90, 2000, opt.GrayscaleEInk);
                ImageTools.FitCoverTo3x4(opt.CustomCoverPath, pdfCover, 90, opt.GrayscaleEInk);
                doc.CoverEpubPath = epubCover;
                doc.CoverPdfPath = pdfCover;
                return;
            }

            if (opt.Cover == CoverMode.Auto && !string.IsNullOrEmpty(detectedCoverPath) && File.Exists(detectedCoverPath))
            {
                ImageTools.OptimizeImage(detectedCoverPath, epubCover, 90, 2000, opt.GrayscaleEInk);
                ImageTools.FitCoverTo3x4(detectedCoverPath, pdfCover, 90, opt.GrayscaleEInk);
                doc.CoverEpubPath = epubCover;
                doc.CoverPdfPath = pdfCover;
                return;
            }

            // Generate collector-style cover using best artwork (or elegant typographic dark cover if no art)
            ImageTools.CreateStyledCover(bestArtPath, doc.Title, doc.Author, epubCover, 1600, 2560, opt.GrayscaleEInk);
            ImageTools.CreateStyledCover(bestArtPath, doc.Title, doc.Author, pdfCover, 1500, 2000, opt.GrayscaleEInk);
            doc.CoverEpubPath = epubCover;
            doc.CoverPdfPath = pdfCover;
        }
    }
}
