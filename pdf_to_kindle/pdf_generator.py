import os
import shutil
import subprocess
from pathlib import Path
from typing import Callable, List, Optional

try:
    import pymupdf as fitz
except ImportError:
    import fitz  # PyMuPDF
from PIL import Image

from . import i18n, image_tools
from .analyzer import esc
from .models import BookBlock, BookDocument, ConvertOptions

# Kindle 3:4 page dimensions in PDF points: 105mm x 140mm
KINDLE_W_PT = 297.64
KINDLE_H_PT = 396.85


def find_chromium_browser() -> Optional[str]:
    """Find Chromium/Chrome/Brave/Edge across Linux, macOS, and Windows."""
    names = [
        "chromium",
        "chromium-browser",
        "google-chrome",
        "google-chrome-stable",
        "brave-browser",
        "microsoft-edge",
        "microsoft-edge-stable",
        "msedge",
    ]
    for name in names:
        found = shutil.which(name)
        if found:
            return found

    extra_paths = [
        "/usr/bin/chromium",
        "/usr/bin/chromium-browser",
        "/usr/bin/google-chrome",
        "/usr/bin/brave-browser",
        "/usr/bin/microsoft-edge",
        "/snap/bin/chromium",
        "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome",
        "/Applications/Brave Browser.app/Contents/MacOS/Brave Browser",
        "/Applications/Microsoft Edge.app/Contents/MacOS/Microsoft Edge",
        r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
        r"C:\Program Files\Microsoft\Edge\Application\msedge.exe",
        r"C:\Program Files\Google\Chrome\Application\chrome.exe",
        r"C:\Program Files\BraveSoftware\Brave-Browser\Application\brave.exe",
    ]
    for p in extra_paths:
        if os.path.isfile(p):
            return p
    return None


def _build_kindle_html(doc: BookDocument, opt: ConvertOptions, opt_img_dir: str, html_path: str) -> str:
    fs = max(8.0, min(15.0, float(opt.pdf_font_size_pt)))
    lang = i18n.normalize_lang(doc.language)
    has_cover = bool(doc.cover_pdf_path and os.path.isfile(doc.cover_pdf_path))
    first_page_css = "@page :first { size: 105mm 140mm; margin: 0; @bottom-center { content: none; } }" if has_cover else ""

    parts: List[str] = [
        f'<!DOCTYPE html><html lang="{doc.language}"><head><meta charset="UTF-8">',
        f"<title>{esc(doc.title)}</title>",
        "<style>",
        f"""
  @page {{
    size: 105mm 140mm;
    margin: 7.5mm 7mm 8.5mm 7mm;
    @bottom-center {{
      content: counter(page);
      font-family: Georgia, "Liberation Serif", "DejaVu Serif", serif;
      font-size: 7.5pt;
      color: #666666;
    }}
  }}
  {first_page_css}
  * {{ box-sizing: border-box; }}
  html, body {{
    margin: 0; padding: 0;
    font-family: Georgia, "Liberation Serif", "DejaVu Serif", "Times New Roman", serif;
    font-size: {fs:.1f}pt;
    line-height: 1.44;
    color: #111111; background: #ffffff;
    text-align: justify;
    hyphens: auto; -webkit-hyphens: auto;
  }}
  .cover-page {{
    width: 105mm; height: 140mm; margin: 0; padding: 0;
    overflow: hidden; background: #14100d;
    break-after: page; page-break-after: always;
  }}
  .cover-page img {{ width: 105mm; height: 140mm; object-fit: contain; display: block; }}
  .section {{ break-before: page; page-break-before: always; }}
  h1 {{
    font-size: {fs + 3.6:.1f}pt; font-weight: bold; text-align: left; line-height: 1.2;
    margin: 0 0 2mm 0; padding-bottom: 1.5mm; border-bottom: 0.6pt solid #444444;
    page-break-after: avoid; break-after: avoid; hyphens: none;
  }}
  h2 {{
    font-size: {fs + 1.0:.1f}pt; font-weight: bold; text-align: left;
    margin: 4mm 0 1.5mm 0; page-break-after: avoid; break-after: avoid; hyphens: none;
  }}
  p.subtitle {{
    font-size: 9pt; font-style: italic; text-align: left; text-indent: 0;
    color: #444444; margin: 0 0 3.5mm 0; page-break-after: avoid; break-after: avoid;
  }}
  p {{ margin: 0 0 1.6mm 0; text-indent: 4.5mm; orphans: 2; widows: 2; }}
  h1 + p, h2 + p, p.subtitle + p {{ text-indent: 0; }}
  blockquote.epigraph {{ margin: 6mm 3mm 1.5mm 3mm; font-style: italic; text-align: center; text-indent: 0; }}
  p.epigraph-author {{ text-align: right; font-style: italic; text-indent: 0; margin: 0 3mm 2mm 3mm; }}
  .toc-page {{ break-before: page; page-break-before: always; }}
  .toc-list {{ list-style: none; padding: 0; margin: 2mm 0 0 0; }}
  .toc-list li {{ font-size: 8.8pt; line-height: 1.38; margin: 0 0 0.9mm 0; text-align: left; hyphens: none; }}
  .toc-list a {{ color: #111111; text-decoration: none; }}
  aside.footnote {{ margin-top: 4mm; padding-top: 2mm; border-top: 0.5pt solid #888888; font-size: 8.4pt; line-height: 1.35; }}
  aside.footnote p {{ text-indent: 0; margin: 0; }}
  .illus-page {{
    break-before: page; page-break-before: always;
    break-after: page; page-break-after: always;
    break-inside: avoid; page-break-inside: avoid;
    margin: 0; padding: 0; height: 121mm; overflow: hidden;
    display: flex; flex-direction: column; justify-content: center; align-items: center; text-align: center;
  }}
  .illus-page img {{ max-width: 90mm; max-height: 100mm; width: auto; height: auto; object-fit: contain; display: block; margin: 0 auto; }}
  .illus-page.no-caption img {{ max-height: 118mm; }}
  .illus-page figcaption {{ font-size: 8.3pt; font-style: italic; text-align: left; line-height: 1.32; margin-top: 2mm; color: #222222; width: 100%; }}
  .illus-page.diagram img {{ max-width: 90mm; max-height: 112mm; }}
  .illus-page.diagram .tl-note {{ font-size: 7.4pt; font-style: italic; color: #555555; margin-top: 1.5mm; text-align: center; text-indent: 0; }}
""",
        "</style></head><body>",
    ]

    if has_cover:
        parts.append(f'<div class="cover-page"><img src="opt_images/{os.path.basename(doc.cover_pdf_path)}" alt="Cover"/></div>')

    if len(doc.sections) > 2:
        parts.append(f'<div class="toc-page" id="sumario"><h1>{esc(i18n.t(lang, "book_toc"))}</h1><ul class="toc-list">')
        for s in doc.sections:
            parts.append(f'  <li><a href="#{s.sec_id}">{esc(s.toc_title)}</a></li>')
        parts.append("</ul></div>")

    for s in doc.sections:
        if s.blocks or s.title:
            parts.append(f'<div class="section" id="{s.sec_id}">')
            if s.title:
                parts.append(f"  <h1>{esc(s.title)}</h1>")
            if s.subtitle:
                parts.append(f'  <p class="subtitle">{esc(s.subtitle)}</p>')

            footnotes: List[BookBlock] = []
            for b in s.blocks:
                if b.block_type == "footnote":
                    footnotes.append(b)
                elif b.block_type == "h2":
                    parts.append(f"  <h2>{b.html}</h2>")
                elif b.block_type == "quote":
                    parts.append(f'  <blockquote class="epigraph">{b.html}</blockquote>')
                elif b.block_type == "quote_author":
                    parts.append(f'  <p class="epigraph-author">{b.html}</p>')
                else:
                    parts.append(f"  <p>{b.html}</p>")

            for fn in footnotes:
                parts.append(f'  <aside class="footnote"><p>{fn.html}</p></aside>')
            parts.append("</div>")

        for ill in s.illustrations:
            img_rel = f"opt_images/{ill.image_file}"
            if ill.is_landscape_diagram and os.path.isfile(ill.full_path):
                rot_name = os.path.splitext(ill.image_file)[0] + "_rot.jpg"
                rot_full = os.path.join(opt_img_dir, rot_name)
                if not os.path.isfile(rot_full):
                    image_tools.rotate_90(ill.full_path, rot_full, opt.jpeg_quality)
                img_rel = f"opt_images/{rot_name}"

            has_cap = bool(ill.caption_html)
            icls = "illus-page diagram" if ill.is_landscape_diagram else ("illus-page" if has_cap else "illus-page no-caption")
            parts.append(f'<figure class="{icls}">')
            parts.append(f'  <img src="{img_rel}" alt="Illustration"/>')
            if has_cap:
                parts.append(f"  <figcaption>{ill.caption_html}</figcaption>")
            elif ill.is_landscape_diagram:
                parts.append(f'  <p class="tl-note">{esc(i18n.t(lang, "book_rotate_hint"))}</p>')
            parts.append("</figure>")

    parts.append("</body></html>")
    html_str = "\n".join(parts)
    with open(html_path, "w", encoding="utf-8") as f:
        f.write(html_str)
    return html_str


def _generate_native_image_pdf(doc: BookDocument, out_pdf_path: str) -> None:
    """Ultra-fast native PyMuPDF JPEG-to-Kindle-PDF writer (no browser needed)."""
    image_files: List[str] = []
    if doc.cover_pdf_path and os.path.isfile(doc.cover_pdf_path):
        image_files.append(doc.cover_pdf_path)
    for sec in doc.sections:
        for ill in sec.illustrations:
            if ill.full_path and os.path.isfile(ill.full_path):
                image_files.append(ill.full_path)

    if not image_files:
        raise RuntimeError("No pages available to build PDF.")

    out_pdf = fitz.open()
    try:
        for idx, img_path in enumerate(image_files):
            page = out_pdf.new_page(width=KINDLE_W_PT, height=KINDLE_H_PT)
            with Image.open(img_path) as im:
                pw, ph = im.size
            margin = 0.0 if (idx == 0 and doc.cover_pdf_path) else 4.0
            avail_w = KINDLE_W_PT - 2.0 * margin
            avail_h = KINDLE_H_PT - 2.0 * margin
            scale = min(avail_w / float(pw), avail_h / float(ph))
            dw, dh = pw * scale, ph * scale
            dx = (KINDLE_W_PT - dw) / 2.0
            dy = (KINDLE_H_PT - dh) / 2.0
            page.insert_image(fitz.Rect(dx, dy, dx + dw, dy + dh), filename=img_path)
        out_pdf.save(out_pdf_path, deflate=True, garbage=3)
    finally:
        out_pdf.close()


def _generate_story_pdf(doc: BookDocument, opt: ConvertOptions, temp_dir: str, out_pdf_path: str) -> None:
    """Pure-PyMuPDF fitz.Story HTML-to-Kindle-PDF engine (zero external browser needed!)."""
    fs = max(8.0, min(15.0, float(opt.pdf_font_size_pt)))
    lang = i18n.normalize_lang(doc.language)
    opt_img_dir = os.path.join(temp_dir, "opt_images")
    os.makedirs(opt_img_dir, exist_ok=True)

    body_parts: List[str] = []

    # Table of Contents
    if len(doc.sections) > 2:
        body_parts.append("<div>")
        body_parts.append(f'<h1>{esc(i18n.t(lang, "book_toc"))}</h1>')
        for s in doc.sections:
            body_parts.append(f'<p class="toc-item">{esc(s.toc_title)}</p>')
        body_parts.append("</div>")

    for s in doc.sections:
        if s.blocks or s.title:
            body_parts.append('<div style="page-break-before: always;">')
            if s.title:
                body_parts.append(f"<h1>{esc(s.title)}</h1>")
            if s.subtitle:
                body_parts.append(f'<p class="sub">{esc(s.subtitle)}</p>')
            footnotes = []
            for b in s.blocks:
                if b.block_type == "footnote":
                    footnotes.append(b)
                elif b.block_type == "h2":
                    body_parts.append(f"<h2>{b.html}</h2>")
                elif b.block_type == "quote":
                    body_parts.append(f"<blockquote>{b.html}</blockquote>")
                elif b.block_type == "quote_author":
                    body_parts.append(f'<p class="qa">{b.html}</p>')
                else:
                    body_parts.append(f"<p>{b.html}</p>")
            for fn in footnotes:
                body_parts.append(f'<p class="fn">{fn.html}</p>')
            body_parts.append("</div>")

        for ill in s.illustrations:
            img_name = ill.image_file
            img_path = ill.full_path
            if ill.is_landscape_diagram and os.path.isfile(ill.full_path):
                rot_name = os.path.splitext(ill.image_file)[0] + "_rot.jpg"
                rot_path = os.path.join(opt_img_dir, rot_name)
                if not os.path.isfile(rot_path):
                    image_tools.rotate_90(ill.full_path, rot_path, opt.jpeg_quality)
                img_name = rot_name
                img_path = rot_path
            if not os.path.isfile(img_path):
                continue

            # Compute safe fitted width/height in points inside Story printable box (255 x 285 pt)
            try:
                with Image.open(img_path) as im:
                    iw, ih = im.size
            except Exception:
                iw, ih = 600, 800
            max_w = 246.0
            max_h = 268.0 if ill.caption_html else 325.0
            sc = min(max_w / float(max(1, iw)), max_h / float(max(1, ih)))
            disp_w = int(round(iw * sc))
            disp_h = int(round(ih * sc))

            body_parts.append('<div style="page-break-before: always; text-align: center;">')
            body_parts.append(f'<p class="imgp"><img src="{esc(img_name)}" width="{disp_w}" height="{disp_h}"/></p>')
            if ill.caption_html:
                body_parts.append(f'<p class="cap">{ill.caption_html}</p>')
            elif ill.is_landscape_diagram:
                body_parts.append(f'<p class="cap" style="text-align:center;">{esc(i18n.t(lang, "book_rotate_hint"))}</p>')
            body_parts.append("</div>")

    css = f"""
    body {{ font-family: serif; font-size: {fs:.1f}pt; line-height: 1.42; color: #111111; }}
    h1 {{ font-size: {fs + 3.4:.1f}pt; font-weight: bold; margin-top: 0; margin-bottom: 6pt; border-bottom: 0.6pt solid #555555; padding-bottom: 3pt; }}
    h2 {{ font-size: {fs + 1.0:.1f}pt; font-weight: bold; margin-top: 10pt; margin-bottom: 4pt; }}
    p {{ margin-top: 0; margin-bottom: 4.5pt; text-align: justify; text-indent: 12pt; }}
    p.sub {{ font-style: italic; font-size: 9pt; color: #444444; text-indent: 0; margin-bottom: 8pt; }}
    p.toc-item {{ font-size: 8.8pt; text-indent: 0; text-align: left; margin-bottom: 2.5pt; }}
    p.imgp {{ text-indent: 0; text-align: center; margin-bottom: 4pt; }}
    p.cap {{ font-style: italic; font-size: 8.3pt; text-indent: 0; text-align: left; margin-top: 4pt; }}
    p.fn {{ font-size: 8.3pt; text-indent: 0; margin-top: 10pt; border-top: 0.5pt solid #888888; padding-top: 4pt; }}
    blockquote {{ font-style: italic; text-align: center; margin: 12pt 8pt 4pt 8pt; }}
    p.qa {{ font-style: italic; text-align: right; text-indent: 0; }}
    """
    html = f"<html><head><style>{css}</style></head><body>{''.join(body_parts)}</body></html>"

    story_pdf_path = os.path.join(temp_dir, "story_body.pdf")
    story = fitz.Story(html=html, archive=fitz.Archive(opt_img_dir))
    writer = fitz.DocumentWriter(story_pdf_path)
    mediabox = fitz.Rect(0, 0, KINDLE_W_PT, KINDLE_H_PT)
    where = fitz.Rect(20, 20, KINDLE_W_PT - 20, KINDLE_H_PT - 24)

    more = 1
    page_guard = 0
    while more and page_guard < 5000:
        page_guard += 1
        dev = writer.begin_page(mediabox)
        more, _ = story.place(where)
        story.draw(dev)
        writer.end_page()
    writer.close()

    # Combine full-bleed cover + Story PDF + subtle centered page numbers
    final_pdf = fitz.open()
    try:
        has_cover = bool(doc.cover_pdf_path and os.path.isfile(doc.cover_pdf_path))
        if has_cover:
            cp = final_pdf.new_page(width=KINDLE_W_PT, height=KINDLE_H_PT)
            cp.insert_image(fitz.Rect(0, 0, KINDLE_W_PT, KINDLE_H_PT), filename=doc.cover_pdf_path)
        body_pdf = fitz.open(story_pdf_path)
        final_pdf.insert_pdf(body_pdf)
        body_pdf.close()

        start_num = 1 if has_cover else 0
        for pno in range(start_num, len(final_pdf)):
            pg = final_pdf[pno]
            pg.insert_textbox(
                fitz.Rect(0, KINDLE_H_PT - 18, KINDLE_W_PT, KINDLE_H_PT - 4),
                str(pno + 1),
                fontsize=7.5,
                fontname="tiro",
                color=(0.4, 0.4, 0.4),
                align=fitz.TEXT_ALIGN_CENTER,
            )
        final_pdf.save(out_pdf_path, deflate=True, garbage=3)
    finally:
        final_pdf.close()


def _try_chromium_pdf(browser: str, html_path: str, temp_dir: str, out_pdf_path: str) -> bool:
    ascii_temp_pdf = os.path.join(temp_dir, "kindle_out.pdf")
    profile_dir = os.path.join(temp_dir, "browser_profile")
    os.makedirs(profile_dir, exist_ok=True)
    html_uri = Path(html_path).resolve().as_uri()

    # Try modern --headless=new first, then classic --headless; ALWAYS use DEVNULL to avoid pipe deadlocks!
    for headless_flag in ("--headless=new", "--headless"):
        if os.path.isfile(ascii_temp_pdf):
            os.remove(ascii_temp_pdf)
        cmd = [
            browser,
            headless_flag,
            "--disable-gpu",
            "--no-first-run",
            "--disable-extensions",
            "--disable-background-networking",
            f"--user-data-dir={profile_dir}",
            "--no-pdf-header-footer",
            f"--print-to-pdf={ascii_temp_pdf}",
            html_uri,
        ]
        try:
            subprocess.run(
                cmd,
                stdin=subprocess.DEVNULL,
                stdout=subprocess.DEVNULL,
                stderr=subprocess.DEVNULL,
                timeout=120,
                check=False,
            )
            if os.path.isfile(ascii_temp_pdf) and os.path.getsize(ascii_temp_pdf) > 1000:
                if os.path.isfile(out_pdf_path):
                    os.remove(out_pdf_path)
                shutil.move(ascii_temp_pdf, out_pdf_path)
                return True
        except Exception:
            continue
    return False


def generate_kindle_pdf(
    doc: BookDocument,
    opt: ConvertOptions,
    temp_dir: str,
    out_pdf_path: str,
    log: Optional[Callable[[str], None]] = None,
) -> None:
    if doc.is_visual_only:
        _generate_native_image_pdf(doc, out_pdf_path)
        return

    browser = find_chromium_browser()
    if browser:
        html_path = os.path.join(temp_dir, "kindle_print.html")
        opt_img_dir = os.path.join(temp_dir, "opt_images")
        _build_kindle_html(doc, opt, opt_img_dir, html_path)
        if log:
            log(f"PDF: trying headless {os.path.basename(browser)}...")
        if _try_chromium_pdf(browser, html_path, temp_dir, out_pdf_path):
            return
        if log:
            log(f"PDF: {os.path.basename(browser)} unavailable or blocked; falling back to native PyMuPDF Story engine...")
    elif log:
        log("PDF: using native PyMuPDF Story engine...")

    _generate_story_pdf(doc, opt, temp_dir, out_pdf_path)
