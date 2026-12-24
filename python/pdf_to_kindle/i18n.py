import os
from typing import Dict


def detect_default_lang() -> str:
    for env_key in ("LC_ALL", "LC_MESSAGES", "LANG", "LANGUAGE"):
        val = (os.environ.get(env_key) or "").lower()
        if val.startswith("pt"):
            return "pt"
        if val.startswith("en"):
            return "en"
    return "en"


def normalize_lang(lang: str) -> str:
    if not lang:
        return detect_default_lang()
    return "pt" if lang.strip().lower().startswith("pt") else "en"


STRINGS: Dict[str, Dict[str, str]] = {
    "en": {
        "log_opening": "Opening PDF: {name} ({mb:.2f} MB)",
        "prog_analyzing": "Analyzing PDF structure...",
        "log_scanned_detected": "Scanned / image-based PDF detected. Switching to Visual mode (auto margin crop).",
        "mode_visual": "Visual / Scanned (margin auto-crop)",
        "mode_smart": "Smart (reflowable text + illustrations)",
        "log_structure": 'Structure ready: {secs} sections, {imgs} images. Title: "{title}".',
        "prog_epub": "Building Kindle-optimized EPUB...",
        "log_epub_saved": "EPUB saved: {name} ({mb:.2f} MB)",
        "prog_pdf": "Building Kindle-sized PDF...",
        "log_pdf_saved": "PDF saved: {name} ({mb:.2f} MB)",
        "prog_done": "Done!",
        "book_toc": "Table of Contents",
        "book_cover": "Cover",
        "book_start": "Start",
        "book_zoom_hint": "Tip: double-tap the image on Kindle to zoom in.",
        "book_rotate_hint": "Rotate Kindle horizontally for a larger view",
        "saved_in": "Saved to: {dir}",
        "job_done": "Finished: {ok}/{total} file(s) converted. Output folder: {dir}",
        "cli_desc": "Convert and optimize PDFs for comfortable Kindle reading (EPUB + PDF).",
    },
    "pt": {
        "log_opening": "Abrindo PDF: {name} ({mb:.2f} MB)",
        "prog_analyzing": "Analisando estrutura do PDF...",
        "log_scanned_detected": "PDF detectado como escaneado / baseado em imagens. Alternando para Modo Visual (recorte automático de margens).",
        "mode_visual": "Visual / Escaneado (recorte de margens)",
        "mode_smart": "Inteligente (texto refluível + ilustrações)",
        "log_structure": 'Estrutura pronta: {secs} seções, {imgs} imagens. Título: "{title}".',
        "prog_epub": "Gerando EPUB otimizado para Kindle...",
        "log_epub_saved": "EPUB salvo: {name} ({mb:.2f} MB)",
        "prog_pdf": "Gerando PDF otimizado para tela do Kindle...",
        "log_pdf_saved": "PDF salvo: {name} ({mb:.2f} MB)",
        "prog_done": "Concluído!",
        "book_toc": "Sumário",
        "book_cover": "Capa",
        "book_start": "Início",
        "book_zoom_hint": "Dica: toque duas vezes na imagem no Kindle para ampliar.",
        "book_rotate_hint": "Gire o Kindle na horizontal para visualização ampliada",
        "saved_in": "Salvo em: {dir}",
        "job_done": "Finalizado: {ok}/{total} arquivo(s) convertido(s). Pasta: {dir}",
        "cli_desc": "Converte e otimiza PDFs para leitura confortável no Kindle (EPUB + PDF).",
    },
}


def t(lang: str, key: str, **kwargs) -> str:
    code = normalize_lang(lang)
    tmpl = STRINGS.get(code, STRINGS["en"]).get(key) or STRINGS["en"].get(key, key)
    return tmpl.format(**kwargs) if kwargs else tmpl
