import os
import shutil
import tempfile
from typing import Callable, Optional

import fitz  # PyMuPDF

from . import analyzer, epub_generator, pdf_generator
from .models import ConvertOptions, ConvertResult


def convert_pdf(
    opt: ConvertOptions,
    on_progress: Optional[Callable[[int, str], None]] = None,
    on_log: Optional[Callable[[str], None]] = None,
) -> ConvertResult:
    res = ConvertResult()
    temp_root = tempfile.mkdtemp(prefix="pdf_to_kindle_")

    def report(pct: int, msg: str) -> None:
        if on_progress:
            on_progress(max(0, min(100, pct)), msg)

    def log(msg: str) -> None:
        if on_log:
            on_log(msg)

    try:
        if not opt.input_pdf_path or not os.path.isfile(opt.input_pdf_path):
            raise FileNotFoundError(f"Arquivo PDF não encontrado: {opt.input_pdf_path}")

        res.original_bytes = os.path.getsize(opt.input_pdf_path)
        out_dir = opt.output_dir.strip() if opt.output_dir else os.path.dirname(os.path.abspath(opt.input_pdf_path))
        os.makedirs(out_dir, exist_ok=True)

        base_name = os.path.splitext(os.path.basename(opt.input_pdf_path))[0]
        raw_img_dir = os.path.join(temp_root, "raw_images")
        opt_img_dir = os.path.join(temp_root, "opt_images")

        log(f"Abrindo PDF: {os.path.basename(opt.input_pdf_path)} ({res.original_bytes / (1024 * 1024):.2f} MB)")
        report(5, "Analisando estrutura do PDF...")

        pdf = fitz.open(opt.input_pdf_path)
        try:
            res.original_pages = len(pdf)
            use_visual = opt.mode == "visual"
            if opt.mode == "auto" and analyzer.should_use_visual_mode(pdf):
                log("PDF detectado como escaneado / baseado em imagens. Alternando para Modo Visual (recorte automático de margens).")
                use_visual = True

            if use_visual:
                res.mode_used = "Visual / Escaneado (recorte de margens)"
                doc = analyzer.render_visual_book(
                    pdf,
                    opt,
                    opt_img_dir,
                    progress=lambda c, t, m: report(10 + int(55 * c / max(1, t)), m),
                    log=log,
                )
            else:
                res.mode_used = "Inteligente (texto refluível + ilustrações)"
                doc = analyzer.analyze_text_book(
                    pdf,
                    opt,
                    raw_img_dir,
                    opt_img_dir,
                    progress=lambda c, t, m: report(5 + int(45 * c / max(1, t)), m),
                    log=log,
                )
        finally:
            pdf.close()

        res.sections_count = len(doc.sections)
        res.images_count = sum(len(s.illustrations) for s in doc.sections)
        log(f'Estrutura pronta: {res.sections_count} seções, {res.images_count} imagens. Título: "{doc.title}".')

        if opt.output_format in ("both", "epub"):
            report(70, "Gerando EPUB otimizado para Kindle...")
            epub_out = os.path.join(out_dir, f"{base_name} (Kindle).epub")
            epub_generator.generate_epub(doc, os.path.join(temp_root, "epub_build"), epub_out)
            res.epub_path = epub_out
            res.epub_bytes = os.path.getsize(epub_out)
            log(f"EPUB salvo: {os.path.basename(epub_out)} ({res.epub_bytes / (1024 * 1024):.2f} MB)")

        if opt.output_format in ("both", "pdf"):
            report(85, "Gerando PDF otimizado para tela do Kindle...")
            pdf_out = os.path.join(out_dir, f"{base_name} (Kindle).pdf")
            pdf_generator.generate_kindle_pdf(doc, opt, temp_root, pdf_out, log=log)
            res.pdf_path = pdf_out
            res.pdf_bytes = os.path.getsize(pdf_out)
            log(f"PDF salvo: {os.path.basename(pdf_out)} ({res.pdf_bytes / (1024 * 1024):.2f} MB)")

        report(100, "Concluído!")
        res.success = True
    except Exception as exc:
        res.success = False
        res.error_message = str(exc)
        log(f"ERRO: {exc}")
    finally:
        shutil.rmtree(temp_root, ignore_errors=True)

    return res
