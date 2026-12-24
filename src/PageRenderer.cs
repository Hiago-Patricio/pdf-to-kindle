using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;

namespace PdfToKindle
{
    public static class PageRenderer
    {
        private static readonly MethodInfo AsTaskGeneric;
        private static readonly MethodInfo AsTaskAction;
        private static readonly MethodInfo AsRandomAccessStreamMethod;
        private static readonly Type PdfDocumentType;
        private static readonly Type PdfRenderOptsType;
        private static readonly Type InMemStreamType;
        private static readonly Type DataReaderType;

        static PageRenderer()
        {
            var winRtExt = typeof(System.WindowsRuntimeSystemExtensions);
            AsTaskGeneric = winRtExt.GetMethods(BindingFlags.Public | BindingFlags.Static)
                .First(m => m.Name == "AsTask" && m.IsGenericMethodDefinition && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType.Name == "IAsyncOperation`1");
            AsTaskAction = winRtExt.GetMethods(BindingFlags.Public | BindingFlags.Static)
                .First(m => m.Name == "AsTask" && !m.IsGenericMethodDefinition && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType.Name == "IAsyncAction");
            AsRandomAccessStreamMethod = typeof(WindowsRuntimeStreamExtensions).GetMethod("AsRandomAccessStream", new[] { typeof(Stream) });

            PdfDocumentType = Type.GetType("Windows.Data.Pdf.PdfDocument, Windows.Data.Pdf, ContentType=WindowsRuntime", true);
            PdfRenderOptsType = Type.GetType("Windows.Data.Pdf.PdfPageRenderOptions, Windows.Data.Pdf, ContentType=WindowsRuntime", true);
            InMemStreamType = Type.GetType("Windows.Storage.Streams.InMemoryRandomAccessStream, Windows.Storage.Streams, ContentType=WindowsRuntime", true);
            DataReaderType = Type.GetType("Windows.Storage.Streams.DataReader, Windows.Storage.Streams, ContentType=WindowsRuntime", true);
        }

        private static object AwaitOp(object winRtAsyncOp, Type resultType)
        {
            var mi = AsTaskGeneric.MakeGenericMethod(resultType);
            var task = (Task)mi.Invoke(null, new[] { winRtAsyncOp });
            task.Wait();
            return task.GetType().GetProperty("Result").GetValue(task, null);
        }

        private static void AwaitAction(object winRtAction)
        {
            var task = (Task)AsTaskAction.Invoke(null, new[] { winRtAction });
            task.Wait();
        }

        // Uses Windows 10/11 built-in WinRT PDF engine to render scanned/comic/complex pages,
        // auto-crop white margins, enhance contrast for e-ink, and build a BookDocument.
        public static BookDocument RenderVisualBook(ConvertOptions opt, string optImgDir, string metaTitle, string metaAuthor, Action<int, int, string> progress = null, Action<string> log = null)
        {
            Directory.CreateDirectory(optImgDir);
            var doc = new BookDocument
            {
                IsVisualOnly = true,
                Title = !string.IsNullOrWhiteSpace(opt.OverrideTitle)
                    ? opt.OverrideTitle.Trim()
                    : (!string.IsNullOrWhiteSpace(metaTitle) && !metaTitle.StartsWith("Layer") ? metaTitle.Trim() : Path.GetFileNameWithoutExtension(opt.InputPdfPath)),
                Author = !string.IsNullOrWhiteSpace(opt.OverrideAuthor)
                    ? opt.OverrideAuthor.Trim()
                    : (metaAuthor ?? "").Trim()
            };

            string firstPagePath = null;
            int keptPages = 0;

            using (var fs = File.OpenRead(opt.InputPdfPath))
            {
                object ras = AsRandomAccessStreamMethod.Invoke(null, new object[] { fs });
                var loadMethod = PdfDocumentType.GetMethods(BindingFlags.Public | BindingFlags.Static)
                    .First(m => m.Name == "LoadFromStreamAsync" && m.GetParameters().Length == 1);
                object pdf = AwaitOp(loadMethod.Invoke(null, new[] { ras }), PdfDocumentType);

                uint pageCount = (uint)PdfDocumentType.GetProperty("PageCount").GetValue(pdf, null);
                var getPageMethod = PdfDocumentType.GetMethod("GetPage", new[] { typeof(uint) });

                if (log != null) log(string.Format("Modo Visual/Escaneado: renderizando {0} páginas em alta definição ({1}px)...", pageCount, opt.RenderDpiWidth));

                for (uint i = 0; i < pageCount; i++)
                {
                    int pn = (int)i + 1;
                    if (progress != null)
                        progress(pn, (int)pageCount, string.Format("Renderizando e recortando página {0}/{1}...", pn, pageCount));

                    object page = getPageMethod.Invoke(pdf, new object[] { i });
                    object mem = Activator.CreateInstance(InMemStreamType);
                    object renderOpts = Activator.CreateInstance(PdfRenderOptsType);
                    PdfRenderOptsType.GetProperty("DestinationWidth").SetValue(renderOpts, (uint)Math.Max(800, opt.RenderDpiWidth), null);

                    try
                    {
                        var renderMethod = page.GetType().GetMethods()
                            .First(m => m.Name == "RenderToStreamAsync" && m.GetParameters().Length == 2);
                        AwaitAction(renderMethod.Invoke(page, new[] { mem, renderOpts }));

                        ulong size = (ulong)InMemStreamType.GetProperty("Size").GetValue(mem, null);
                        InMemStreamType.GetMethod("Seek").Invoke(mem, new object[] { 0UL });

                        object reader = Activator.CreateInstance(DataReaderType, new[] { mem });
                        try
                        {
                            var loadAsync = DataReaderType.GetMethod("LoadAsync");
                            AwaitOp(loadAsync.Invoke(reader, new object[] { (uint)size }), typeof(uint));
                            byte[] pngBytes = new byte[size];
                            DataReaderType.GetMethod("ReadBytes").Invoke(reader, new object[] { pngBytes });

                            using (var ms = new MemoryStream(pngBytes))
                            using (var rawBmp = new Bitmap(ms))
                            using (var rgbBmp = new Bitmap(rawBmp.Width, rawBmp.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb))
                            {
                                using (var g = Graphics.FromImage(rgbBmp))
                                {
                                    g.Clear(Color.White);
                                    g.DrawImage(rawBmp, 0, 0, rawBmp.Width, rawBmp.Height);
                                }

                                Bitmap finalBmp = rgbBmp;
                                bool disposeFinal = false;

                                if (opt.AutoCropMargins)
                                {
                                    var cropped = ImageTools.AutoCropWhiteMargins(rgbBmp, opt.RemoveBlankPages);
                                    if (cropped == null) continue; // Blank page skipped!
                                    finalBmp = cropped;
                                    disposeFinal = true;
                                }

                                try
                                {
                                    if (opt.GrayscaleEInk)
                                        ImageTools.ApplyEInkGrayscaleContrast(finalBmp, true);

                                    keptPages++;
                                    string imgName = string.Format("page_{0:D4}.jpg", pn);
                                    string imgPath = Path.Combine(optImgDir, imgName);
                                    ImageTools.SaveJpeg(finalBmp, imgPath, opt.JpegQuality);

                                    if (firstPagePath == null) firstPagePath = imgPath;

                                    var sec = new BookSection
                                    {
                                        Id = string.Format("vp_{0:D4}", pn),
                                        FileName = string.Format("vp_{0:D4}.xhtml", pn),
                                        TocTitle = string.Format("Página {0}", keptPages),
                                        Title = "",
                                        Kind = "visualpage"
                                    };
                                    sec.Illustrations.Add(new BookIllustration
                                    {
                                        ImageFile = imgName,
                                        FullPath = imgPath,
                                        PixelW = finalBmp.Width,
                                        PixelH = finalBmp.Height
                                    });
                                    doc.Sections.Add(sec);
                                }
                                finally
                                {
                                    if (disposeFinal) finalBmp.Dispose();
                                }
                            }
                        }
                        finally
                        {
                            var disp = reader as IDisposable;
                            if (disp != null) disp.Dispose();
                        }
                    }
                    finally
                    {
                        var dispMem = mem as IDisposable; if (dispMem != null) dispMem.Dispose();
                        var dispPage = page as IDisposable; if (dispPage != null) dispPage.Dispose();
                    }
                }
            }

            if (log != null) log(string.Format("Renderização concluída: {0} páginas otimizadas.", keptPages));

            if (opt.Cover == CoverMode.Auto && firstPagePath != null)
                BookAnalyzer.PrepareCovers(doc, opt, optImgDir, firstPagePath, firstPagePath);
            else
                BookAnalyzer.PrepareCovers(doc, opt, optImgDir, null, firstPagePath);

            return doc;
        }
    }
}
