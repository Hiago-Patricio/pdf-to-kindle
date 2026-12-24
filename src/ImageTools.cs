using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;

namespace PdfToKindle
{
    public static class ImageTools
    {
        private static readonly ImageCodecInfo JpegCodec =
            ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);

        public static void SaveJpeg(Bitmap bmp, string outPath, long quality)
        {
            using (var ep = new EncoderParameters(1))
            {
                ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, Math.Max(40L, Math.Min(98L, quality)));
                bmp.Save(outPath, JpegCodec, ep);
            }
        }

        public static void OptimizeImage(string srcPath, string dstPath, long quality, int maxDim, bool grayscaleEInk)
        {
            using (var src = new Bitmap(srcPath))
            {
                int w = src.Width, h = src.Height;
                if (maxDim > 0 && (w > maxDim || h > maxDim))
                {
                    double s = Math.Min((double)maxDim / w, (double)maxDim / h);
                    w = Math.Max(1, (int)Math.Round(w * s));
                    h = Math.Max(1, (int)Math.Round(h * s));
                }
                using (var bmp = new Bitmap(w, h, PixelFormat.Format24bppRgb))
                {
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.Clear(Color.White);
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.SmoothingMode = SmoothingMode.HighQuality;
                        g.DrawImage(src, 0, 0, w, h);
                    }
                    if (grayscaleEInk) ApplyEInkGrayscaleContrast(bmp, false);
                    SaveJpeg(bmp, dstPath, quality);
                }
            }
        }

        public static void Rotate90(string srcPath, string dstPath, long quality)
        {
            using (var bmp = new Bitmap(srcPath))
            {
                bmp.RotateFlip(RotateFlipType.Rotate90FlipNone);
                SaveJpeg(bmp, dstPath, quality);
            }
        }

        public static void FitCoverTo3x4(string srcPath, string dstPath, long quality, bool grayscale)
        {
            int W = 1500, H = 2000;
            using (var src = new Bitmap(srcPath))
            using (var bmp = new Bitmap(W, H, PixelFormat.Format24bppRgb))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.Clear(Color.FromArgb(20, 18, 16));
                    float scale = Math.Min((float)W / src.Width, (float)H / src.Height);
                    int dw = (int)Math.Round(src.Width * scale);
                    int dh = (int)Math.Round(src.Height * scale);
                    g.DrawImage(src, (W - dw) / 2, (H - dh) / 2, dw, dh);
                }
                if (grayscale) ApplyEInkGrayscaleContrast(bmp, false);
                SaveJpeg(bmp, dstPath, quality);
            }
        }

        // Convert to crisp 24bpp grayscale + optional aggressive paper whitening for scanned pages
        public static void ApplyEInkGrayscaleContrast(Bitmap bmp, bool strongPaperWhiten)
        {
            var rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
            var bd = bmp.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format24bppRgb);
            int totalBytes = bd.Stride * bmp.Height;
            byte[] buf = new byte[totalBytes];
            Marshal.Copy(bd.Scan0, buf, 0, totalBytes);

            int[] hist = new int[256];
            int w = bmp.Width, h = bmp.Height;

            for (int y = 0; y < h; y++)
            {
                int row = y * bd.Stride;
                for (int x = 0; x < w; x++)
                {
                    int i = row + x * 3;
                    int lum = (buf[i + 2] * 299 + buf[i + 1] * 587 + buf[i] * 114) / 1000;
                    hist[lum]++;
                    buf[i] = buf[i + 1] = buf[i + 2] = (byte)lum;
                }
            }

            // Compute contrast stretch bounds (percentile clip)
            int totalPx = w * h;
            int lowTarget = (int)(totalPx * (strongPaperWhiten ? 0.015 : 0.01));
            int highTarget = (int)(totalPx * (strongPaperWhiten ? 0.90 : 0.985));
            int acc = 0, lo = 0, hi = 255;
            for (int v = 0; v < 256; v++) { acc += hist[v]; if (acc >= lowTarget) { lo = v; break; } }
            acc = 0;
            for (int v = 0; v < 256; v++) { acc += hist[v]; if (acc >= highTarget) { hi = v; break; } }
            if (hi <= lo + 25) { lo = 0; hi = 255; }

            byte[] lut = new byte[256];
            double span = hi - lo;
            double gamma = strongPaperWhiten ? 1.15 : 1.05; // slightly darken text for crisp e-ink
            for (int v = 0; v < 256; v++)
            {
                double n = (v - lo) / span;
                if (n < 0) n = 0; else if (n > 1) n = 1;
                n = Math.Pow(n, gamma);
                lut[v] = (byte)Math.Round(n * 255.0);
            }

            for (int y = 0; y < h; y++)
            {
                int row = y * bd.Stride;
                for (int x = 0; x < w; x++)
                {
                    int i = row + x * 3;
                    byte v = lut[buf[i]];
                    buf[i] = buf[i + 1] = buf[i + 2] = v;
                }
            }

            Marshal.Copy(buf, 0, bd.Scan0, totalBytes);
            bmp.UnlockBits(bd);
        }

        // Returns null if the page is completely blank!
        public static Bitmap AutoCropWhiteMargins(Bitmap src, bool allowSkipBlank, double padPercent = 0.025)
        {
            int w = src.Width, h = src.Height;
            var rect = new Rectangle(0, 0, w, h);
            var bd = src.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            byte[] buf = new byte[bd.Stride * h];
            Marshal.Copy(bd.Scan0, buf, 0, buf.Length);
            src.UnlockBits(bd);

            int[] rowInk = new int[h];
            int[] colInk = new int[w];
            int totalInk = 0;
            const int whiteThresh = 240;

            for (int y = 0; y < h; y++)
            {
                int row = y * bd.Stride;
                for (int x = 0; x < w; x++)
                {
                    int i = row + x * 3;
                    if (buf[i] < whiteThresh || buf[i + 1] < whiteThresh || buf[i + 2] < whiteThresh)
                    {
                        rowInk[y]++;
                        colInk[x]++;
                        totalInk++;
                    }
                }
            }

            if (allowSkipBlank && totalInk < (w * h) * 0.0008)
                return null; // Blank page

            int minRowPx = Math.Max(2, (int)(w * 0.002));
            int minColPx = Math.Max(2, (int)(h * 0.002));

            int top = 0, bot = h - 1, left = 0, right = w - 1;
            while (top < h && rowInk[top] < minRowPx) top++;
            while (bot > top && rowInk[bot] < minRowPx) bot--;
            while (left < w && colInk[left] < minColPx) left++;
            while (right > left && colInk[right] < minColPx) right--;

            if (right - left < w * 0.15 || bot - top < h * 0.08)
            {
                // Very sparse page (like chapter title or dedication): keep safe bounds
                top = Math.Max(0, top - (int)(h * 0.05));
                bot = Math.Min(h - 1, bot + (int)(h * 0.05));
                left = Math.Max(0, left - (int)(w * 0.05));
                right = Math.Min(w - 1, right + (int)(w * 0.05));
            }
            else
            {
                int padX = (int)(w * padPercent);
                int padY = (int)(h * padPercent);
                top = Math.Max(0, top - padY);
                bot = Math.Min(h - 1, bot + padY);
                left = Math.Max(0, left - padX);
                right = Math.Min(w - 1, right + padX);
            }

            int cw = Math.Max(1, right - left + 1);
            int ch = Math.Max(1, bot - top + 1);
            var cropped = new Bitmap(cw, ch, PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(cropped))
            {
                g.DrawImage(src, new Rectangle(0, 0, cw, ch), new Rectangle(left, top, cw, ch), GraphicsUnit.Pixel);
            }
            return cropped;
        }

        // Elegant collector-edition cover generator (supports book artwork OR pure typographic cover)
        public static void CreateStyledCover(string artPath, string title, string author, string outPath, int W, int H, bool grayscale)
        {
            if (string.IsNullOrWhiteSpace(title)) title = "Livro";
            using (var bmp = new Bitmap(W, H, PixelFormat.Format24bppRgb))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                    float scaleY = (float)H / 2560f;
                    float scaleX = (float)W / 1600f;
                    float s = Math.Min(scaleX, scaleY);

                    bool hasArt = !string.IsNullOrEmpty(artPath) && System.IO.File.Exists(artPath);
                    if (hasArt)
                    {
                        using (var art = new Bitmap(artPath))
                        {
                            g.Clear(Color.FromArgb(24, 19, 16));
                            // Soft dimmed full background fill
                            g.DrawImage(art, new Rectangle(0, 0, W, H), new Rectangle(0, 0, art.Width, art.Height), GraphicsUnit.Pixel);
                            using (var dim = new SolidBrush(Color.FromArgb(145, 20, 15, 12)))
                                g.FillRectangle(dim, 0, 0, W, H);

                            // Crisp centered artwork
                            float artScale = (W == 1500 && H == 2000)
                                ? (float)(H - 220) / art.Height
                                : (float)W / art.Width;
                            int dw = (int)Math.Round(art.Width * artScale);
                            int dh = (int)Math.Round(art.Height * artScale);
                            int dx = (W - dw) / 2;
                            int dy = (W == 1500 && H == 2000) ? 140 : 230;
                            g.DrawImage(art, new Rectangle(dx, dy, dw, dh));
                        }

                        // Top & bottom vignettes for high-contrast typography
                        int topGradH = (int)Math.Round(680 * scaleY);
                        using (var topGrad = new LinearGradientBrush(new Rectangle(0, 0, W, topGradH), Color.FromArgb(245, 14, 11, 9), Color.FromArgb(0, 14, 11, 9), LinearGradientMode.Vertical))
                        {
                            topGrad.InterpolationColors = new ColorBlend {
                                Colors = new[] { Color.FromArgb(245, 14, 11, 9), Color.FromArgb(228, 14, 11, 9), Color.FromArgb(130, 14, 11, 9), Color.FromArgb(0, 14, 11, 9) },
                                Positions = new[] { 0.0f, 0.48f, 0.78f, 1.0f }
                            };
                            g.FillRectangle(topGrad, 0, 0, W, topGradH);
                        }

                        int botGradH = (int)Math.Round(460 * scaleY);
                        using (var botGrad = new LinearGradientBrush(new Rectangle(0, H - botGradH, W, botGradH), Color.FromArgb(0, 14, 11, 9), Color.FromArgb(248, 14, 11, 9), LinearGradientMode.Vertical))
                        {
                            botGrad.InterpolationColors = new ColorBlend {
                                Colors = new[] { Color.FromArgb(0, 14, 11, 9), Color.FromArgb(150, 14, 11, 9), Color.FromArgb(235, 14, 11, 9), Color.FromArgb(248, 14, 11, 9) },
                                Positions = new[] { 0.0f, 0.35f, 0.65f, 1.0f }
                            };
                            g.FillRectangle(botGrad, 0, H - botGradH, W, botGradH);
                        }
                    }
                    else
                    {
                        // Classic deep editorial navy/slate typographic cover
                        using (var bg = new LinearGradientBrush(new Rectangle(0, 0, W, H), Color.FromArgb(26, 33, 44), Color.FromArgb(14, 17, 23), LinearGradientMode.Vertical))
                            g.FillRectangle(bg, 0, 0, W, H);
                        int pad2 = (int)Math.Round(72 * s);
                        using (var innerPen = new Pen(Color.FromArgb(55, 226, 206, 174), 1.5f * s))
                            g.DrawRectangle(innerPen, pad2, pad2, W - 2 * pad2, H - 2 * pad2);
                    }

                    // Outer decorative hairline border
                    int pad = (int)Math.Round(42 * s);
                    using (var pen = new Pen(Color.FromArgb(95, 226, 206, 174), 2.4f * s))
                        g.DrawRectangle(pen, pad, pad, W - 2 * pad, H - 2 * pad);

                    // Wrap title nicely to fit width
                    string titleUpper = title.ToUpperInvariant();
                    float maxTextW = W - 220 * s;
                    float titlePx = (titleUpper.Length <= 18) ? 106f * s : (titleUpper.Length <= 32 ? 84f * s : 68f * s);
                    var sfCenter = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Near };

                    using (var shadow = new SolidBrush(Color.FromArgb(185, 0, 0, 0)))
                    using (var ivory = new SolidBrush(Color.FromArgb(252, 245, 232)))
                    using (var warmGold = new SolidBrush(Color.FromArgb(224, 204, 170)))
                    using (var rulePen = new Pen(Color.FromArgb(150, 214, 192, 156), 2.0f * s))
                    using (var fTitle = new Font("Georgia", titlePx, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (var fAuthor = new Font("Georgia", 56f * s, FontStyle.Regular, GraphicsUnit.Pixel))
                    {
                        float titleY = hasArt ? (160f * scaleY) : (H * 0.34f);
                        var titleRect = new RectangleF((W - maxTextW) / 2f, titleY, maxTextW, 420f * scaleY);
                        var shadowRect = new RectangleF(titleRect.X + 3 * s, titleRect.Y + 4 * s, titleRect.Width, titleRect.Height);

                        g.DrawLine(rulePen, W / 2f - 210 * s, titleY - 34 * scaleY, W / 2f + 210 * s, titleY - 34 * scaleY);
                        g.DrawString(titleUpper, fTitle, shadow, shadowRect, sfCenter);
                        g.DrawString(titleUpper, fTitle, ivory, titleRect, sfCenter);

                        if (!string.IsNullOrWhiteSpace(author))
                        {
                            float authY = H - 245f * scaleY;
                            g.DrawLine(rulePen, W / 2f - 240 * s, authY - 36 * scaleY, W / 2f + 240 * s, authY - 36 * scaleY);
                            var authRect = new RectangleF((W - maxTextW) / 2f, authY, maxTextW, 180f * scaleY);
                            var authShadow = new RectangleF(authRect.X + 2 * s, authRect.Y + 3 * s, authRect.Width, authRect.Height);
                            g.DrawString(author.ToUpperInvariant(), fAuthor, shadow, authShadow, sfCenter);
                            g.DrawString(author.ToUpperInvariant(), fAuthor, warmGold, authRect, sfCenter);
                        }
                    }
                }
                if (grayscale) ApplyEInkGrayscaleContrast(bmp, false);
                SaveJpeg(bmp, outPath, 92L);
            }
        }
    }
}
