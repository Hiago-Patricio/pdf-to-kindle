using System;
using System.Collections.Generic;
using System.Globalization;

namespace PdfToKindle
{
    public static class I18n
    {
        public static string CurrentLang { get; set; }

        static I18n()
        {
            string iso = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLowerInvariant();
            CurrentLang = (iso == "pt") ? "pt" : "en";
        }

        public static void SetLanguage(string lang)
        {
            if (string.IsNullOrWhiteSpace(lang)) return;
            string l = lang.Trim().ToLowerInvariant();
            CurrentLang = l.StartsWith("pt") ? "pt" : "en";
        }

        public static bool IsPt { get { return CurrentLang == "pt"; } }

        public static string T(string key)
        {
            Dictionary<string, string> dict = IsPt ? Pt : En;
            string val;
            if (dict.TryGetValue(key, out val)) return val;
            if (En.TryGetValue(key, out val)) return val;
            return key;
        }

        public static string TF(string key, params object[] args)
        {
            return string.Format(T(key), args);
        }

        private static readonly Dictionary<string, string> En = new Dictionary<string, string>
        {
            {"win_title", "PDF to Kindle — Convert & Optimize PDFs for Kindle"},
            {"app_sub", "Convert heavy A4 PDFs into reflowable EPUB and/or Kindle-sized 3:4 PDF — drag and drop files below."},
            {"lang_label", "Language:"},
            {"queue_label", "PDF files (drag and drop here or click Add):"},
            {"btn_add", "Add PDF..."},
            {"btn_remove", "Remove"},
            {"btn_clear", "Clear list"},
            {"lbl_format", "Output format:"},
            {"lbl_mode", "Reading mode:"},
            {"lbl_cover", "Book cover:"},
            {"lbl_font", "Font (Kindle PDF):"},
            {"lbl_cover_img", "Cover image:"},
            {"lbl_quality", "JPEG quality:"},
            {"lbl_quality_hint", "%  (86% = best size/sharpness balance)"},
            {"lbl_title", "Title (optional):"},
            {"lbl_author", "Author (optional):"},
            {"lbl_out", "Output folder:"},
            {"out_tip", "Leave blank to save next to each original PDF."},
            {"btn_browse", "Browse..."},
            {"cover_placeholder", "(only if Custom image is selected)"},
            {"chk_bw", "Convert images to B&W with e-ink contrast"},
            {"chk_blank", "Remove blank pages"},
            {"chk_crop", "Auto-crop white margins (visual mode)"},
            {"status_ready", "Ready. Add one or more PDF files to begin."},
            {"btn_open_out", "Open folder"},
            {"btn_convert", "Convert for Kindle"},
            {"fmt_both", "Both (EPUB + Kindle PDF)"},
            {"fmt_epub", "EPUB only (Send to Kindle)"},
            {"fmt_pdf", "Kindle PDF only (USB)"},
            {"mode_auto", "Auto (recommended)"},
            {"mode_text", "Text + Illustrations (reflowable)"},
            {"mode_visual", "Visual / Scanned (auto-crop)"},
            {"cov_auto", "Auto (page 1 or generate)"},
            {"cov_gen", "Always generate styled cover"},
            {"cov_custom", "Custom image..."},
            {"cov_none", "No cover"},
            {"font_sm", "Small (9.5 pt)"},
            {"font_md", "Kindle default (10.2 pt)"},
            {"font_lg", "Large (11.5 pt)"},
            {"font_xl", "Extra large (12.8 pt)"},
            {"dlg_select_pdfs", "Select PDF files"},
            {"dlg_pdf_filter", "PDF files (*.pdf)|*.pdf"},
            {"dlg_select_cover", "Select cover image"},
            {"dlg_img_filter", "Images (*.jpg;*.jpeg;*.png)|*.jpg;*.jpeg;*.png"},
            {"dlg_select_out", "Choose output folder for converted files"},
            {"msg_no_files", "Add at least one PDF file before converting."},
            {"status_done", "Finished: {0} of {1} file(s) converted successfully."},
            {"log_opening", "Opening PDF: {0} ({1:F2} MB)"},
            {"prog_analyzing", "Analyzing PDF structure..."},
            {"log_scanned_detected", "Scanned / image-based PDF detected. Switching to Visual mode (auto margin crop)."},
            {"mode_name_visual", "Visual / Scanned (margin auto-crop)"},
            {"mode_name_smart", "Smart (reflowable text + illustrations)"},
            {"prog_organizing", "Organizing chapters, paragraphs, and illustrations..."},
            {"log_structure", "Structure ready: {0} sections, {1} images. Title: \"{2}\"."},
            {"prog_epub", "Building Kindle-optimized EPUB..."},
            {"log_epub_saved", "EPUB saved: {0} ({1:F2} MB)"},
            {"prog_pdf", "Building Kindle-sized PDF..."},
            {"log_pdf_saved", "PDF saved: {0} ({1:F2} MB)"},
            {"prog_done", "Done!"},
            {"log_success", "SUCCESS ({0}) — Original: {1:F2} MB"},
            {"log_fail", "FAILED: {0}"},
            {"book_toc", "Table of Contents"},
            {"book_cover", "Cover"},
            {"book_start", "Start"},
            {"book_zoom_hint", "Tip: double-tap the image on Kindle to zoom in."},
            {"book_rotate_hint", "Rotate Kindle horizontally for a larger view"},
            {"cli_no_files", "Error: specify at least one PDF file. Use --help to see options."},
            {"cli_help", @"PDF to Kindle — Convert and optimize PDFs for Kindle (EPUB + PDF)

Usage:
  PdfToKindle.exe                        Open the desktop GUI
  PdfToKindle.exe book.pdf --cli ...     Run in command-line mode

CLI Options:
  --cli                  Force terminal execution without opening a window
  --lang <en|pt>         Interface & output language (default: auto from OS)
  --format, -f <value>   both (default) | epub | pdf
  --mode, -m <value>     auto (default) | text | visual
  --cover <value>        auto (default) | generate | none | <image-path.jpg>
  --bw                   Convert images to B&W with e-ink contrast boost
  --quality, -q <55-96>  JPEG image quality (default: 86)
  --font <pt>            Kindle PDF font size in pt (default: 10.2)
  --title <text>         Set book title manually
  --author <text>        Set book author manually
  --out, -o <folder>     Output folder (default: same folder as input PDF)
  --no-crop              Disable automatic margin cropping in visual mode
  --keep-blank           Keep blank pages
"}
        };

        private static readonly Dictionary<string, string> Pt = new Dictionary<string, string>
        {
            {"win_title", "PDF to Kindle — Conversor e Otimizador de PDFs para Kindle"},
            {"app_sub", "Converta PDFs pesados em EPUB refluível e/ou PDF sob medida para a tela do Kindle — arraste e solte abaixo."},
            {"lang_label", "Idioma:"},
            {"queue_label", "Arquivos PDF (arraste e solte aqui ou clique em Adicionar):"},
            {"btn_add", "Adicionar PDF..."},
            {"btn_remove", "Remover"},
            {"btn_clear", "Limpar lista"},
            {"lbl_format", "Formato de saída:"},
            {"lbl_mode", "Modo de leitura:"},
            {"lbl_cover", "Capa do livro:"},
            {"lbl_font", "Fonte (PDF Kindle):"},
            {"lbl_cover_img", "Imagem de capa:"},
            {"lbl_quality", "Qualidade JPEG:"},
            {"lbl_quality_hint", "%  (86% = ótimo equilíbrio tamanho/nitidez)"},
            {"lbl_title", "Título (opcional):"},
            {"lbl_author", "Autor (opcional):"},
            {"lbl_out", "Pasta de saída:"},
            {"out_tip", "Deixe em branco para salvar na mesma pasta de cada PDF original."},
            {"btn_browse", "Escolher..."},
            {"cover_placeholder", "(somente se escolher Imagem personalizada)"},
            {"chk_bw", "Converter imagens para P&B com contraste e-ink"},
            {"chk_blank", "Remover páginas em branco"},
            {"chk_crop", "Recortar margens brancas (modo visual)"},
            {"status_ready", "Pronto. Adicione um ou mais PDFs para começar."},
            {"btn_open_out", "Abrir pasta"},
            {"btn_convert", "Converter para Kindle"},
            {"fmt_both", "Ambos (EPUB + PDF Kindle)"},
            {"fmt_epub", "Somente EPUB (Send to Kindle)"},
            {"fmt_pdf", "Somente PDF Kindle (USB)"},
            {"mode_auto", "Automático (recomendado)"},
            {"mode_text", "Texto + Ilustrações (refluível)"},
            {"mode_visual", "Visual / Escaneado (recorte)"},
            {"cov_auto", "Automática (pág. 1 ou gerar)"},
            {"cov_gen", "Sempre gerar capa estilizada"},
            {"cov_custom", "Imagem personalizada..."},
            {"cov_none", "Sem capa"},
            {"font_sm", "Pequena (9.5 pt)"},
            {"font_md", "Padrão Kindle (10.2 pt)"},
            {"font_lg", "Grande (11.5 pt)"},
            {"font_xl", "Extra grande (12.8 pt)"},
            {"dlg_select_pdfs", "Selecione os arquivos PDF"},
            {"dlg_pdf_filter", "Arquivos PDF (*.pdf)|*.pdf"},
            {"dlg_select_cover", "Escolha a imagem de capa"},
            {"dlg_img_filter", "Imagens (*.jpg;*.jpeg;*.png)|*.jpg;*.jpeg;*.png"},
            {"dlg_select_out", "Escolha a pasta onde salvar os arquivos convertidos"},
            {"msg_no_files", "Adicione pelo menos um arquivo PDF antes de converter."},
            {"status_done", "Finalizado: {0} de {1} arquivo(s) convertido(s) com sucesso."},
            {"log_opening", "Abrindo PDF: {0} ({1:F2} MB)"},
            {"prog_analyzing", "Analisando estrutura do PDF..."},
            {"log_scanned_detected", "PDF detectado como escaneado / baseado em imagens. Alternando para Modo Visual (recorte automático de margens)."},
            {"mode_name_visual", "Visual / Escaneado (recorte de margens)"},
            {"mode_name_smart", "Inteligente (texto refluível + ilustrações)"},
            {"prog_organizing", "Organizando capítulos, parágrafos e ilustrações..."},
            {"log_structure", "Estrutura pronta: {0} seções, {1} imagens. Título: \"{2}\"."},
            {"prog_epub", "Gerando EPUB otimizado para Kindle..."},
            {"log_epub_saved", "EPUB salvo: {0} ({1:F2} MB)"},
            {"prog_pdf", "Gerando PDF otimizado para tela do Kindle..."},
            {"log_pdf_saved", "PDF salvo: {0} ({1:F2} MB)"},
            {"prog_done", "Concluído!"},
            {"log_success", "SUCESSO ({0}) — Original: {1:F2} MB"},
            {"log_fail", "FALHA: {0}"},
            {"book_toc", "Sumário"},
            {"book_cover", "Capa"},
            {"book_start", "Início"},
            {"book_zoom_hint", "Dica: toque duas vezes na imagem no Kindle para ampliar."},
            {"book_rotate_hint", "Gire o Kindle na horizontal para visualização ampliada"},
            {"cli_no_files", "Erro: informe pelo menos um arquivo PDF. Use --help para ver as opções."},
            {"cli_help", @"PDF to Kindle — Converte e otimiza PDFs para Kindle (EPUB + PDF)

Uso:
  PdfToKindle.exe                        Abre a interface gráfica (GUI)
  PdfToKindle.exe arquivo.pdf --cli ...  Executa em modo linha de comando

Opções CLI:
  --cli                  Força execução no terminal sem abrir janela
  --lang <pt|en>         Idioma da interface e saída (padrão: idioma do sistema)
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
"}
        };
    }
}
