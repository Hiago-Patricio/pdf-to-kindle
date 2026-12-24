import argparse
import os
import sys
from typing import List, Optional

from . import i18n
from .engine import convert_pdf
from .models import ConvertOptions
from .web_ui import run_web_ui


def build_parser(lang: str) -> argparse.ArgumentParser:
    is_pt = lang == "pt"
    p = argparse.ArgumentParser(
        prog="pdf-to-kindle",
        description=i18n.t(lang, "cli_desc"),
    )
    p.add_argument(
        "files",
        nargs="*",
        help="Arquivos PDF para converter (vazio = abre GUI no navegador)"
        if is_pt
        else "PDF files to convert (empty = opens local Web GUI in browser)",
    )
    p.add_argument("--gui", action="store_true", help="Abre a interface gráfica local" if is_pt else "Open local Web GUI")
    p.add_argument("--port", type=int, default=0, help="Porta da GUI local (padrão: automática)" if is_pt else "Local GUI port (default: auto)")
    p.add_argument("--lang", choices=["en", "pt"], default="", help="Idioma: en ou pt (padrão: sistema)" if is_pt else "Language: en or pt (default: system)")
    p.add_argument("-f", "--format", dest="output_format", choices=["both", "epub", "pdf"], default="both",
                   help="Formato: both (padrão), epub ou pdf" if is_pt else "Output format: both (default), epub, or pdf")
    p.add_argument("-m", "--mode", choices=["auto", "text", "visual"], default="auto",
                   help="Modo: auto (padrão), text ou visual" if is_pt else "Mode: auto (default), text, or visual")
    p.add_argument("--cover", default="auto",
                   help="Capa: auto (padrão), generate, none ou imagem JPG/PNG" if is_pt else "Cover: auto (default), generate, none, or JPG/PNG path")
    p.add_argument("--bw", "--grayscale", dest="grayscale", action="store_true",
                   help="Converte imagens para P&B com contraste e-ink" if is_pt else "Convert images to B&W with e-ink contrast boost")
    p.add_argument("-q", "--quality", type=int, default=86, help="Qualidade JPEG 55-96 (padrão: 86)" if is_pt else "JPEG quality 55-96 (default: 86)")
    p.add_argument("--font", type=float, default=10.2, help="Tamanho da fonte no PDF Kindle em pt (padrão: 10.2)" if is_pt else "Kindle PDF font size in pt (default: 10.2)")
    p.add_argument("--title", default="", help="Título manual (para 1 arquivo)" if is_pt else "Override title (single file)")
    p.add_argument("--author", default="", help="Autor manual (para 1 arquivo)" if is_pt else "Override author (single file)")
    p.add_argument("-o", "--out", dest="output_dir", default="", help="Pasta de saída (padrão: mesma pasta do PDF)" if is_pt else "Output folder (default: same folder as PDF)")
    p.add_argument("--no-crop", action="store_true", help="Desativa recorte de margens no modo visual" if is_pt else "Disable margin auto-crop in visual mode")
    p.add_argument("--keep-blank", action="store_true", help="Mantém páginas em branco" if is_pt else "Keep blank pages")
    return p


def _preparse_lang(argv: List[str]) -> str:
    for i, tok in enumerate(argv):
        if tok == "--lang" and i + 1 < len(argv):
            return i18n.normalize_lang(argv[i + 1])
        if tok.startswith("--lang="):
            return i18n.normalize_lang(tok.split("=", 1)[1])
    return i18n.detect_default_lang()


def main(argv: Optional[List[str]] = None) -> int:
    raw_argv = list(sys.argv[1:] if argv is None else argv)
    lang = _preparse_lang(raw_argv)
    parser = build_parser(lang)
    args = parser.parse_args(raw_argv)
    if args.lang:
        lang = i18n.normalize_lang(args.lang)

    if args.gui or not args.files:
        run_web_ui(port=args.port, open_browser=True)
        return 0

    cover_mode = args.cover.lower()
    custom_cover = ""
    if cover_mode not in ("auto", "generate", "none"):
        cover_mode = "custom"
        custom_cover = os.path.abspath(args.cover)

    single = len(args.files) == 1
    failed = 0

    for f in args.files:
        opt = ConvertOptions(
            input_pdf_path=os.path.abspath(f),
            output_dir=os.path.abspath(args.output_dir) if args.output_dir else "",
            output_format=args.output_format,
            mode=args.mode,
            cover_mode=cover_mode,
            custom_cover_path=custom_cover,
            grayscale_eink=args.grayscale,
            jpeg_quality=max(55, min(96, args.quality)),
            pdf_font_size_pt=args.font,
            override_title=args.title if single else "",
            override_author=args.author if single else "",
            remove_blank_pages=not args.keep_blank,
            auto_crop_margins=not args.no_crop,
            ui_lang=lang,
        )
        res = convert_pdf(
            opt,
            on_progress=lambda pct, msg: print(f"[{pct:3d}%] {msg}"),
            on_log=lambda msg: print(f"  {msg}"),
        )
        if not res.success:
            failed += 1
            print(f"ERROR ({f}): {res.error_message}", file=sys.stderr)

    return 0 if failed == 0 else 1


if __name__ == "__main__":
    sys.exit(main())
