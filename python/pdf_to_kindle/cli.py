import argparse
import os
import sys
from typing import List, Optional

from .engine import convert_pdf
from .models import ConvertOptions
from .web_ui import run_web_ui


def build_parser() -> argparse.ArgumentParser:
    p = argparse.ArgumentParser(
        prog="pdf-to-kindle",
        description="Converte e otimiza PDFs para leitura confortável no Kindle (EPUB + PDF).",
    )
    p.add_argument("files", nargs="*", help="Arquivos PDF para converter (se vazio, abre a interface gráfica no navegador)")
    p.add_argument("--gui", action="store_true", help="Abre a interface gráfica local no navegador")
    p.add_argument("--port", type=int, default=0, help="Porta do servidor local da GUI (padrão: automática)")
    p.add_argument("-f", "--format", dest="output_format", choices=["both", "epub", "pdf"], default="both",
                   help="Formato de saída: both (padrão), epub ou pdf")
    p.add_argument("-m", "--mode", choices=["auto", "text", "visual"], default="auto",
                   help="Modo: auto (padrão), text (refluível) ou visual (escaneado/recorte)")
    p.add_argument("--cover", default="auto",
                   help="Capa: auto (padrão), generate, none ou caminho para uma imagem JPG/PNG")
    p.add_argument("--bw", "--grayscale", dest="grayscale", action="store_true",
                   help="Converte imagens para P&B com contraste otimizado para e-ink")
    p.add_argument("-q", "--quality", type=int, default=86, help="Qualidade JPEG 55-96 (padrão: 86)")
    p.add_argument("--font", type=float, default=10.2, help="Tamanho da fonte no PDF Kindle em pt (padrão: 10.2)")
    p.add_argument("--title", default="", help="Define o título manualmente (para 1 arquivo)")
    p.add_argument("--author", default="", help="Define o autor manualmente (para 1 arquivo)")
    p.add_argument("-o", "--out", dest="output_dir", default="", help="Pasta de saída (padrão: mesma pasta do PDF)")
    p.add_argument("--no-crop", action="store_true", help="Desativa recorte automático de margens no modo visual")
    p.add_argument("--keep-blank", action="store_true", help="Mantém páginas em branco")
    return p


def main(argv: Optional[List[str]] = None) -> int:
    parser = build_parser()
    args = parser.parse_args(argv)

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
        )
        res = convert_pdf(
            opt,
            on_progress=lambda pct, msg: print(f"[{pct:3d}%] {msg}"),
            on_log=lambda msg: print(f"  {msg}"),
        )
        if not res.success:
            failed += 1
            print(f"FALHA em {f}: {res.error_message}", file=sys.stderr)

    return 0 if failed == 0 else 1


if __name__ == "__main__":
    sys.exit(main())
