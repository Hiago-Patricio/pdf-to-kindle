import html as html_mod
import os
import re
import unicodedata
from dataclasses import dataclass
from typing import Callable, Dict, List, Optional, Tuple

try:
    import pymupdf as fitz
except ImportError:
    import fitz  # PyMuPDF
from PIL import Image

from . import image_tools
from .models import (
    BookBlock,
    BookDocument,
    BookIllustration,
    BookSection,
    ConvertOptions,
)


@dataclass
class _LineObj:
    y: float       # top-to-bottom coordinate (PyMuPDF space)
    min_x: float
    max_fs: float
    any_bold: bool
    all_italic: bool
    plain: str
    html: str


def esc(s: str) -> str:
    return html_mod.escape(s or "", quote=True)


def slug(s: str) -> str:
    if not s:
        return "sec"
    norm = unicodedata.normalize("NFKD", s)
    out = []
    for ch in norm:
        if unicodedata.combining(ch):
            continue
        if ch.isalnum():
            out.append(ch.lower())
        elif out and out[-1] != "_":
            out.append("_")
    res = "".join(out).strip("_")
    if len(res) > 32:
        res = res[:32].strip("_")
    return res or "sec"


def _normalize_header_key(s: str) -> str:
    k = re.sub(r"\d+", "#", s.lower())
    k = re.sub(r"[^a-zà-ÿ#]+", " ", k).strip()
    return k


def _join_lines(lines: List[str]) -> str:
    if not lines:
        return ""
    parts = [lines[0]]
    for ln in lines[1:]:
        prev_plain = re.sub(r"<[^>]+>", "", parts[-1])
        if prev_plain.endswith("-"):
            parts.append(ln)
        else:
            parts.append(" " + ln)
    res = "".join(parts)
    res = res.replace("</em> <em>", " ").replace("</strong> <strong>", " ")
    res = res.replace("</em><em>", "").replace("</strong><strong>", "")
    return re.sub(r"\s+", " ", res).strip()


def should_use_visual_mode(pdf: fitz.Document) -> bool:
    if len(pdf) == 0:
        return True
    total_chars = 0
    text_pages = 0
    for page in pdf:
        txt = page.get_text("text").strip()
        n = len(txt)
        total_chars += n
        if n >= 60:
            text_pages += 1
    avg = total_chars / float(len(pdf))
    ratio = text_pages / float(len(pdf))
    return avg < 45.0 or ratio < 0.15


def _extract_page_lines(page: fitz.Page) -> List[_LineObj]:
    d = page.get_text("dict")
    raw_lines: List[Tuple[float, float, float, bool, bool, str, str]] = []

    for blk in d.get("blocks", []):
        if blk.get("type") != 0:
            continue
        for ln in blk.get("lines", []):
            spans = ln.get("spans", [])
            if not spans:
                continue
            y = float(ln["bbox"][1])
            min_x = float(ln["bbox"][0])
            max_fs = 0.0
            any_bold = False
            all_italic = True
            plain_parts: List[str] = []
            merged: List[Tuple[bool, bool, str]] = []

            for sp in spans:
                txt = sp.get("text", "")
                if not txt:
                    continue
                fs = float(sp.get("size", 12.0))
                flags = int(sp.get("flags", 0))
                font_low = (sp.get("font") or "").lower()
                is_bold = bool(flags & 16) or any(k in font_low for k in ("bold", "black", "heavy", "semibold", "demi"))
                is_italic = bool(flags & 2) or any(k in font_low for k in ("italic", "oblique"))

                if fs > max_fs:
                    max_fs = fs
                if is_bold:
                    any_bold = True
                if not is_italic and txt.strip():
                    all_italic = False
                plain_parts.append(txt)

                if merged and merged[-1][0] == is_bold and merged[-1][1] == is_italic:
                    b0, i0, t0 = merged[-1]
                    merged[-1] = (b0, i0, t0 + txt)
                else:
                    merged.append((is_bold, is_italic, txt))

            plain = re.sub(r"\s+", " ", "".join(plain_parts)).strip()
            if not plain:
                continue

            html_parts: List[str] = []
            for is_b, is_i, seg_t in merged:
                t_norm = re.sub(r"\s+", " ", seg_t)
                if not t_norm:
                    continue
                et = esc(t_norm)
                if is_b and is_i:
                    html_parts.append(f"<strong><em>{et}</em></strong>")
                elif is_b:
                    html_parts.append(f"<strong>{et}</strong>")
                elif is_i:
                    html_parts.append(f"<em>{et}</em>")
                else:
                    html_parts.append(et)

            html_str = "".join(html_parts)
            html_str = html_str.replace("</em> <em>", " ").replace("</strong> <strong>", " ")
            html_str = html_str.replace("</em><em>", "").replace("</strong><strong>", "")
            html_str = re.sub(r"\s+", " ", html_str).strip()

            raw_lines.append((y, min_x, max_fs, any_bold, all_italic, plain, html_str))

    # Sort top-to-bottom, left-to-right, and merge spans on the exact same baseline (within 3.5pt)
    raw_lines.sort(key=lambda item: (round(item[0] / 3.5), item[1]))
    grouped: List[_LineObj] = []
    for y, min_x, max_fs, any_bold, all_italic, plain, html_str in raw_lines:
        if grouped and abs(grouped[-1].y - y) <= 3.5:
            prev = grouped[-1]
            prev.min_x = min(prev.min_x, min_x)
            prev.max_fs = max(prev.max_fs, max_fs)
            prev.any_bold = prev.any_bold or any_bold
            prev.all_italic = prev.all_italic and all_italic
            prev.plain = re.sub(r"\s+", " ", prev.plain + " " + plain).strip()
            prev.html = re.sub(r"\s+", " ", prev.html + " " + html_str).strip()
        else:
            grouped.append(_LineObj(y, min_x, max_fs, any_bold, all_italic, plain, html_str))

    grouped.sort(key=lambda ln: ln.y)
    return grouped


def _extract_page_images(pdf: fitz.Document, page: fitz.Page, raw_img_dir: str, page_num: int) -> List[Tuple[str, int, int]]:
    """Extract unique content images from a page as PNG/JPG files. Returns list of (path, w, h)."""
    results: List[Tuple[str, int, int]] = []
    seen_xrefs = set()
    imgs = page.get_images(full=True)

    for idx, info in enumerate(imgs, start=1):
        xref = info[0]
        smask = info[1]
        if xref in seen_xrefs:
            continue
        seen_xrefs.add(xref)
        try:
            if smask > 0:
                pix_base = fitz.Pixmap(pdf, xref)
                pix_mask = fitz.Pixmap(pdf, smask)
                if pix_base.n - pix_base.alpha > 3:
                    pix_base = fitz.Pixmap(fitz.csRGB, pix_base)
                pix = fitz.Pixmap(pix_base, pix_mask)
                pw, ph = pix.width, pix.height
                if pw < 40 or ph < 40:
                    continue
                out_path = os.path.join(raw_img_dir, f"p{page_num:04d}_img{idx}.png")
                pix.save(out_path)
                results.append((out_path, pw, ph))
            else:
                extracted = pdf.extract_image(xref)
                if not extracted:
                    continue
                pw = int(extracted.get("width", 0))
                ph = int(extracted.get("height", 0))
                if pw < 40 or ph < 40:
                    continue
                ext = extracted.get("ext", "png").lower()
                if ext not in ("jpg", "jpeg", "png"):
                    pix = fitz.Pixmap(pdf, xref)
                    if pix.n > 3:
                        pix = fitz.Pixmap(fitz.csRGB, pix)
                    out_path = os.path.join(raw_img_dir, f"p{page_num:04d}_img{idx}.png")
                    pix.save(out_path)
                else:
                    out_path = os.path.join(raw_img_dir, f"p{page_num:04d}_img{idx}.{ext}")
                    with open(out_path, "wb") as f:
                        f.write(extracted["image"])
                results.append((out_path, pw, ph))
        except Exception:
            continue
    return results


def prepare_covers(
    doc: BookDocument,
    opt: ConvertOptions,
    out_dir: str,
    detected_cover_path: Optional[str],
    best_art_path: Optional[str],
) -> None:
    if opt.cover_mode == "none":
        return

    epub_cover = os.path.join(out_dir, "cover_epub.jpg")
    pdf_cover = os.path.join(out_dir, "cover_pdf.jpg")

    if opt.cover_mode == "custom" and opt.custom_cover_path and os.path.isfile(opt.custom_cover_path):
        image_tools.optimize_image(opt.custom_cover_path, epub_cover, 90, 2000, opt.grayscale_eink)
        image_tools.fit_cover_3x4(opt.custom_cover_path, pdf_cover, 90, opt.grayscale_eink)
        doc.cover_epub_path = epub_cover
        doc.cover_pdf_path = pdf_cover
        return

    if opt.cover_mode == "auto" and detected_cover_path and os.path.isfile(detected_cover_path):
        image_tools.optimize_image(detected_cover_path, epub_cover, 90, 2000, opt.grayscale_eink)
        image_tools.fit_cover_3x4(detected_cover_path, pdf_cover, 90, opt.grayscale_eink)
        doc.cover_epub_path = epub_cover
        doc.cover_pdf_path = pdf_cover
        return

    image_tools.create_styled_cover(best_art_path, doc.title, doc.author, epub_cover, 1600, 2560, opt.grayscale_eink)
    image_tools.create_styled_cover(best_art_path, doc.title, doc.author, pdf_cover, 1500, 2000, opt.grayscale_eink)
    doc.cover_epub_path = epub_cover
    doc.cover_pdf_path = pdf_cover


def analyze_text_book(
    pdf: fitz.Document,
    opt: ConvertOptions,
    raw_img_dir: str,
    opt_img_dir: str,
    progress: Optional[Callable[[int, int, str], None]] = None,
    log: Optional[Callable[[str], None]] = None,
) -> BookDocument:
    os.makedirs(raw_img_dir, exist_ok=True)
    os.makedirs(opt_img_dir, exist_ok=True)

    meta = pdf.metadata or {}
    file_base = os.path.splitext(os.path.basename(opt.input_pdf_path))[0]
    meta_title = (meta.get("title") or "").strip()
    meta_author = (meta.get("author") or "").strip()

    title = opt.override_title.strip() or (meta_title if len(meta_title) > 1 and not meta_title.startswith("Layer") else file_base)
    author = opt.override_author.strip() or meta_author
    doc = BookDocument(title=title, author=author, is_visual_only=False)

    page_count = len(pdf)
    all_lines: List[List[_LineObj]] = []
    all_images: List[List[Tuple[str, int, int]]] = []
    page_heights: List[float] = []

    for i in range(page_count):
        if progress and (i % 5 == 0 or i == page_count - 1):
            progress(i + 1, page_count, f"Lendo página {i + 1}/{page_count}...")
        page = pdf[i]
        page_heights.append(float(page.rect.height) or 842.0)
        all_lines.append(_extract_page_lines(page))
        all_images.append(_extract_page_images(pdf, page, raw_img_dir, i + 1))

    # 1. Auto-detect repeating running headers & footers
    header_counts: Dict[str, int] = {}
    footer_counts: Dict[str, int] = {}
    for i in range(page_count):
        ph = page_heights[i]
        for ln in all_lines[i]:
            if ln.y < ph * 0.11 and len(ln.plain) <= 90:
                k = _normalize_header_key(ln.plain)
                if k:
                    header_counts[k] = header_counts.get(k, 0) + 1
            if ln.y > ph * 0.91 and len(ln.plain) <= 90:
                k = _normalize_header_key(ln.plain)
                if k:
                    footer_counts[k] = footer_counts.get(k, 0) + 1

    repeat_thresh = max(3, page_count // 10)
    header_keys = {k for k, c in header_counts.items() if c >= repeat_thresh}
    footer_keys = {k for k, c in footer_counts.items() if c >= repeat_thresh}
    top_header_tokens = {w for k in header_keys for w in k.split() if len(w) >= 4}

    clean_pages: List[List[_LineObj]] = []
    body_fss: List[float] = []
    line_gaps: List[float] = []
    left_margins: List[float] = []

    for i in range(page_count):
        ph = page_heights[i]
        kept: List[_LineObj] = []
        for ln in all_lines[i]:
            if ln.y < ph * 0.11 and len(ln.plain) <= 90:
                k = _normalize_header_key(ln.plain)
                if k in header_keys or re.match(r"^\d+$", ln.plain):
                    continue
                if top_header_tokens and sum(1 for w in k.split() if w in top_header_tokens) >= 2:
                    continue
            if ln.y > ph * 0.91 and len(ln.plain) <= 90:
                k = _normalize_header_key(ln.plain)
                if k in footer_keys or re.match(r"^[-–—\s]*\d+[-–—\s]*$", ln.plain):
                    continue
            kept.append(ln)
        clean_pages.append(kept)

        for li, ln in enumerate(kept):
            if len(ln.plain) > 35:
                body_fss.append(round(ln.max_fs, 1))
                left_margins.append(round(ln.min_x, 0))
            if li > 0:
                dy = ln.y - kept[li - 1].y
                if 5.0 < dy < 40.0:
                    line_gaps.append(round(dy, 1))

    body_fss.sort()
    line_gaps.sort()
    left_margins.sort()
    median_fs = body_fss[len(body_fss) // 2] if body_fss else 12.0
    median_gap = line_gaps[len(line_gaps) // 2] if line_gaps else 14.5
    base_left_x = left_margins[len(left_margins) // 4] if left_margins else 72.0
    indent_thresh = base_left_x + 16.0

    if log:
        log(
            f"Tipografia detectada: fonte corpo={median_fs:.1f}pt, entrelinha={median_gap:.1f}pt, "
            f"margem esq={base_left_x:.0f}pt, cabeçalhos/rodapés removidos={len(header_keys) + len(footer_keys)}."
        )

    # 2. Detect if Page 1 is already a full-page cover image
    start_page_idx = 0
    detected_p1_cover: Optional[str] = None
    if page_count > 0 and opt.cover_mode == "auto":
        p0_chars = sum(len(l.plain) for l in clean_pages[0])
        if len(all_images[0]) == 1 and p0_chars < 80:
            im_path, pw, ph_px = all_images[0][0]
            if ph_px >= pw and pw >= 300:
                detected_p1_cover = im_path
                start_page_idx = 1
                if log:
                    log("Capa detectada automaticamente na página 1 do PDF.")

    # 3. Assemble sections & optimize images
    sec_num = 0
    current_sec: Optional[BookSection] = None
    best_cover_candidate: Optional[str] = None
    best_cover_score = -1.0

    def build_page_images(page_idx: int, cap_lines: List[_LineObj]) -> List[BookIllustration]:
        nonlocal best_cover_candidate, best_cover_score
        cap_plain = _join_lines([l.plain for l in cap_lines])
        cap_html = _join_lines([l.html for l in cap_lines])
        if cap_html.startswith("<em>") and cap_html.endswith("</em>") and cap_html.find("</em>") == len(cap_html) - 5:
            cap_html = cap_html[4:-5]

        out: List[BookIllustration] = []
        imgs = all_images[page_idx]
        for ii, (src_path, pw, ph_px) in enumerate(imgs):
            if not os.path.isfile(src_path):
                continue
            is_diagram = (pw > ph_px * 1.25 and pw >= 900)
            dst_name = f"img_{page_idx + 1:04d}_{ii + 1}.jpg"
            dst_path = os.path.join(opt_img_dir, dst_name)
            ow, oh = image_tools.optimize_image(
                src_path, dst_path, opt.jpeg_quality, 2000 if is_diagram else 1400, opt.grayscale_eink
            )

            if ph_px > pw and pw >= 350:
                score = float(pw * ph_px) * (1.35 if page_idx < 25 else 1.0)
                if score > best_cover_score:
                    best_cover_score = score
                    best_cover_candidate = src_path

            out.append(
                BookIllustration(
                    image_file=dst_name,
                    full_path=dst_path,
                    pixel_w=ow,
                    pixel_h=oh,
                    caption_html=cap_html if ii == len(imgs) - 1 else "",
                    caption_plain=cap_plain if ii == len(imgs) - 1 else "",
                    is_landscape_diagram=is_diagram,
                )
            )
        return out

    def append_body_lines(lines: List[_LineObj], sec: BookSection) -> None:
        if not lines:
            return
        local_gaps = [lines[k].y - lines[k - 1].y for k in range(1, len(lines)) if 5.0 < (lines[k].y - lines[k - 1].y) < 35.0]
        local_gaps.sort()
        local_med = local_gaps[len(local_gaps) // 2] if len(local_gaps) >= 3 else median_gap
        local_para_gap = max(local_med * 1.32, local_med + 4.5)

        cur_html: List[str] = []
        cur_plain: List[str] = []
        cur_type = "p"
        prev_y: Optional[float] = None

        def flush() -> None:
            if not cur_plain:
                return
            sec.blocks.append(BookBlock(block_type=cur_type, html=_join_lines(cur_html), plain=_join_lines(cur_plain)))
            cur_html.clear()
            cur_plain.clear()

        for ln in lines:
            dy = 0.0 if prev_y is None else (ln.y - prev_y)
            prev_y = ln.y

            if cur_plain and len(ln.plain) <= 70 and (
                ln.max_fs >= median_fs * 1.15 or (ln.any_bold and dy > local_para_gap * 1.2 and not ln.plain.endswith("."))
            ):
                flush()
                t_clean = ln.plain.rstrip(":")
                sec.blocks.append(BookBlock(block_type="h2", html=esc(t_clean), plain=t_clean))
                cur_type = "p"
                continue

            if re.match(r"^[¹²³]", ln.plain):
                flush()
                cur_type = "footnote"
                cur_html.append(ln.html)
                cur_plain.append(ln.plain)
                continue

            is_cont_punct = bool(re.match(r"^[.,;:!?)]", ln.plain)) and not ln.plain.startswith("...")
            is_lower_cont = bool(cur_plain) and bool(re.match(r"^[a-záàâãéêíóôõúç]", ln.plain)) and cur_type == "p"

            new_para = False
            if cur_plain and not is_cont_punct and not is_lower_cont:
                if cur_type == "footnote":
                    if dy > 20.0:
                        new_para = True
                else:
                    if dy >= local_para_gap:
                        new_para = True
                    elif ln.min_x >= indent_thresh and abs(ln.min_x - base_left_x) < 120.0:
                        new_para = True

            if new_para:
                flush()
                cur_type = "p"

            if is_cont_punct and cur_plain:
                cur_html[-1] += ln.html
                cur_plain[-1] += ln.plain
            else:
                cur_html.append(ln.html)
                cur_plain.append(ln.plain)
        flush()

    for pi in range(start_page_idx, page_count):
        lines = clean_pages[pi]
        imgs = all_images[pi]

        if opt.remove_blank_pages and not lines and not imgs:
            continue

        is_illus_page = bool(imgs) and (not lines or (len(lines) <= 8 and all(l.all_italic or len(l.plain) < 110 for l in lines)))
        if is_illus_page:
            ills = build_page_images(pi, lines)
            if ills:
                if current_sec is None:
                    sec_num += 1
                    current_sec = BookSection(
                        sec_id=f"sec_{sec_num:03d}",
                        file_name=f"sec_{sec_num:03d}_ilustracao.xhtml",
                        toc_title="Diagrama / Ilustração" if ills[0].is_landscape_diagram else "Ilustração",
                        title="Diagrama" if ills[0].is_landscape_diagram else "",
                        kind="chapter",
                    )
                    doc.sections.append(current_sec)
                current_sec.illustrations.extend(ills)
            continue

        starts_new = False
        heading_title = ""
        body_start_idx = 0

        if lines:
            first = lines[0]
            gap_after = (lines[1].y - first.y) if len(lines) > 1 else 30.0
            looks_heading = (
                len(first.plain) <= 80
                and not first.plain.endswith((".", ",", ";"))
                and (
                    first.max_fs >= median_fs * 1.12
                    or first.any_bold
                    or (gap_after >= median_gap * 1.45 and len(first.plain) <= 65)
                    or bool(
                        re.match(
                            r"^(Cap[ií]tulo|Chapter|Parte|Part|Pr[oó]logo|Ep[ií]logo|Pref[aá]cio|Introdu[çc][aã]o|Dedicat[oó]ria|Agradecimentos|Sum[aá]rio|Nota)",
                            first.plain,
                            re.IGNORECASE,
                        )
                    )
                )
            )

            # Skip redundant bare half-title page once content started
            if len(lines) <= 4 and sum(len(l.plain) for l in lines) < 120 and not imgs:
                if not doc.author and len(lines) >= 2 and len(lines[1].plain) < 50:
                    doc.author = lines[1].plain
                if current_sec is not None:
                    continue

            if looks_heading:
                starts_new = True
                heading_title = first.plain.rstrip(":").strip()
                body_start_idx = 1
            elif current_sec is None:
                starts_new = True
                heading_title = "Início" if pi <= 1 else f"Seção {sec_num + 1}"
                body_start_idx = 0
            elif current_sec.illustrations:
                starts_new = True
                if len(first.plain) <= 75 and not first.plain.endswith("."):
                    heading_title = first.plain.rstrip(":").strip()
                    body_start_idx = 1
                else:
                    heading_title = f"Seção {sec_num + 1}"
                    body_start_idx = 0

        if starts_new:
            sec_num += 1
            main_title = heading_title
            sub_title = ""
            pm = re.match(r"^(.+?)\s*\(([^)]+)\)$", heading_title)
            if pm:
                main_title = pm.group(1).strip()
                sub_title = pm.group(2).strip()
            toc_title = re.sub(r"[¹²³]", "", main_title).strip()
            if sub_title:
                toc_title = f"{toc_title} ({sub_title})"

            current_sec = BookSection(
                sec_id=f"sec_{sec_num:03d}",
                file_name=f"sec_{sec_num:03d}_{slug(main_title)}.xhtml",
                toc_title=toc_title,
                title=main_title,
                subtitle=sub_title,
                kind="chapter",
            )
            doc.sections.append(current_sec)

        if current_sec is not None:
            append_body_lines(lines[body_start_idx:], current_sec)
            if imgs:
                current_sec.illustrations.extend(build_page_images(pi, []))

    prepare_covers(doc, opt, opt_img_dir, detected_p1_cover, best_cover_candidate)
    return doc


def render_visual_book(
    pdf: fitz.Document,
    opt: ConvertOptions,
    opt_img_dir: str,
    progress: Optional[Callable[[int, int, str], None]] = None,
    log: Optional[Callable[[str], None]] = None,
) -> BookDocument:
    os.makedirs(opt_img_dir, exist_ok=True)
    meta = pdf.metadata or {}
    file_base = os.path.splitext(os.path.basename(opt.input_pdf_path))[0]
    meta_title = (meta.get("title") or "").strip()
    meta_author = (meta.get("author") or "").strip()

    doc = BookDocument(
        title=opt.override_title.strip() or (meta_title if meta_title and not meta_title.startswith("Layer") else file_base),
        author=opt.override_author.strip() or meta_author,
        is_visual_only=True,
    )

    page_count = len(pdf)
    if log:
        log(f"Modo Visual/Escaneado: renderizando {page_count} páginas em alta definição ({opt.render_dpi_width}px)...")

    first_page_path: Optional[str] = None
    kept = 0

    for i in range(page_count):
        pn = i + 1
        if progress:
            progress(pn, page_count, f"Renderizando e recortando página {pn}/{page_count}...")

        page = pdf[i]
        pw_pt = float(page.rect.width) or 595.0
        scale = max(1.0, float(max(800, opt.render_dpi_width)) / pw_pt)
        pix = page.get_pixmap(matrix=fitz.Matrix(scale, scale), alpha=False)
        img = Image.frombytes("RGB", (pix.width, pix.height), pix.samples)

        if opt.auto_crop_margins:
            cropped = image_tools.auto_crop_white_margins(img, allow_skip_blank=opt.remove_blank_pages)
            if cropped is None:
                continue
            img = cropped

        if opt.grayscale_eink:
            img = image_tools.apply_eink_grayscale_contrast(img, strong_paper_whiten=True)

        kept += 1
        img_name = f"page_{pn:04d}.jpg"
        img_path = os.path.join(opt_img_dir, img_name)
        image_tools.save_jpeg(img, img_path, opt.jpeg_quality)
        if first_page_path is None:
            first_page_path = img_path

        sec = BookSection(
            sec_id=f"vp_{pn:04d}",
            file_name=f"vp_{pn:04d}.xhtml",
            toc_title=f"Página {kept}",
            title="",
            kind="visualpage",
            illustrations=[
                BookIllustration(
                    image_file=img_name,
                    full_path=img_path,
                    pixel_w=img.width,
                    pixel_h=img.height,
                )
            ],
        )
        doc.sections.append(sec)

    if log:
        log(f"Renderização concluída: {kept} páginas otimizadas.")

    if opt.cover_mode == "auto" and first_page_path:
        prepare_covers(doc, opt, opt_img_dir, first_page_path, first_page_path)
    else:
        prepare_covers(doc, opt, opt_img_dir, None, first_page_path)

    return doc
