using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PdfToKindle
{
    static class Program
    {
        [DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int dwProcessId);

        [STAThread]
        static int Main(string[] args)
        {
            // Determine CLI vs GUI mode:
            // - No args -> GUI
            // - Only PDF path(s) without flags (e.g. dragged onto .exe in Explorer) -> GUI preloaded with those PDFs
            // - Any flag (--cli, --format, --mode, --help, -h, etc.) -> CLI mode!
            bool hasFlags = false;
            var pdfArgs = new List<string>();
            foreach (var a in args)
            {
                if (a.StartsWith("-") || a.StartsWith("/?")) hasFlags = true;
                else if (a.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) pdfArgs.Add(a);
            }

            if (hasFlags)
            {
                AttachConsole(-1);
                return RunCli(args);
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm(pdfArgs.ToArray()));
            return 0;
        }

        private static int RunCli(string[] args)
        {
            var files = new List<string>();
            var baseOpt = new ConvertOptions();

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a == "-h" || a == "--help" || a == "/?")
                {
                    PrintHelp();
                    return 0;
                }
                else if (a == "--cli") continue;
                else if ((a == "--format" || a == "-f") && i + 1 < args.Length)
                {
                    string v = args[++i].ToLowerInvariant();
                    if (v == "epub") baseOpt.Format = OutputFormat.EpubOnly;
                    else if (v == "pdf") baseOpt.Format = OutputFormat.PdfOnly;
                    else baseOpt.Format = OutputFormat.Both;
                }
                else if ((a == "--mode" || a == "-m") && i + 1 < args.Length)
                {
                    string v = args[++i].ToLowerInvariant();
                    if (v == "text" || v == "smart") baseOpt.Mode = ConversionMode.SmartText;
                    else if (v == "visual" || v == "scan" || v == "crop") baseOpt.Mode = ConversionMode.VisualCrop;
                    else baseOpt.Mode = ConversionMode.Auto;
                }
                else if (a == "--cover" && i + 1 < args.Length)
                {
                    string v = args[++i];
                    if (v.Equals("auto", StringComparison.OrdinalIgnoreCase)) baseOpt.Cover = CoverMode.Auto;
                    else if (v.Equals("generate", StringComparison.OrdinalIgnoreCase)) baseOpt.Cover = CoverMode.Generate;
                    else if (v.Equals("none", StringComparison.OrdinalIgnoreCase)) baseOpt.Cover = CoverMode.None;
                    else { baseOpt.Cover = CoverMode.CustomFile; baseOpt.CustomCoverPath = v; }
                }
                else if (a == "--bw" || a == "--grayscale") baseOpt.GrayscaleEInk = true;
                else if (a == "--no-crop") baseOpt.AutoCropMargins = false;
                else if (a == "--keep-blank") baseOpt.RemoveBlankPages = false;
                else if ((a == "--quality" || a == "-q") && i + 1 < args.Length)
                    baseOpt.JpegQuality = int.Parse(args[++i]);
                else if ((a == "--font") && i + 1 < args.Length)
                    baseOpt.PdfFontSizePt = double.Parse(args[++i], CultureInfo.InvariantCulture);
                else if ((a == "--out" || a == "-o") && i + 1 < args.Length)
                    baseOpt.OutputDirectory = args[++i];
                else if (a == "--title" && i + 1 < args.Length)
                    baseOpt.OverrideTitle = args[++i];
                else if (a == "--author" && i + 1 < args.Length)
                    baseOpt.OverrideAuthor = args[++i];
                else if (!a.StartsWith("-"))
                    files.Add(a);
            }

            if (files.Count == 0)
            {
                Console.WriteLine("Erro: informe pelo menos um arquivo PDF. Use --help para ver as opções.");
                return 1;
            }

            int failed = 0;
            foreach (var f in files)
            {
                var opt = new ConvertOptions
                {
                    InputPdfPath = Path.GetFullPath(f),
                    OutputDirectory = baseOpt.OutputDirectory,
                    Format = baseOpt.Format,
                    Mode = baseOpt.Mode,
                    Cover = baseOpt.Cover,
                    CustomCoverPath = baseOpt.CustomCoverPath,
                    GrayscaleEInk = baseOpt.GrayscaleEInk,
                    JpegQuality = baseOpt.JpegQuality,
                    PdfFontSizePt = baseOpt.PdfFontSizePt,
                    OverrideTitle = files.Count == 1 ? baseOpt.OverrideTitle : null,
                    OverrideAuthor = files.Count == 1 ? baseOpt.OverrideAuthor : null,
                    RemoveBlankPages = baseOpt.RemoveBlankPages,
                    AutoCropMargins = baseOpt.AutoCropMargins,
                    RenderDpiWidth = baseOpt.RenderDpiWidth
                };

                var res = ConversionEngine.Convert(opt,
                    (pct, msg) => Console.WriteLine(string.Format("[{0,3}%] {1}", pct, msg)),
                    msg => Console.WriteLine("  " + msg));

                if (!res.Success)
                {
                    failed++;
                    Console.Error.WriteLine("FALHA em " + f + ": " + res.ErrorMessage);
                }
            }
            return failed == 0 ? 0 : 1;
        }

        private static void PrintHelp()
        {
            Console.WriteLine(@"PDF to Kindle — Converte e otimiza PDFs para Kindle (EPUB + PDF)

Uso:
  PdfToKindle.exe                        Abre a interface gráfica (GUI)
  PdfToKindle.exe arquivo.pdf --cli ...  Executa em modo linha de comando

Opções CLI:
  --cli                  Força execução no terminal sem abrir janela
  --format, -f <valor>   both (padrão) | epub | pdf
  --mode, -m <valor>     auto (padrão) | text | visual
  --cover <valor>        auto (padrão) | generate | none | <caminho-imagem.jpg>
  --bw                   Converte imagens para P&B com contraste otimizado para e-ink
  --quality, -q <55-96>  Qualidade JPEG das imagens (padrão: 86)
  --font <pt>            Tamanho da fonte no PDF Kindle (padrão: 10.2)
  --title <texto>        Define título manualmente
  --author <texto>       Define autor manualmente
  --out, -o <pasta>      Pasta de saída (padrão: mesma pasta do PDF)
  --no-crop              Desativa recorte automático de margens no modo visual
  --keep-blank           Mantém páginas em branco
");
        }
    }
}
