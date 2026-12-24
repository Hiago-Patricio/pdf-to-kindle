import datetime
import os
import shutil
import uuid
import xml.etree.ElementTree as ET
import zipfile
from typing import List, Set

from PIL import Image

from . import i18n
from .analyzer import esc
from .models import BookBlock, BookDocument, BookSection

STYLE_CSS = """@charset "UTF-8";
body { margin: 0; padding: 0; line-height: 1.5; text-align: justify; -webkit-hyphens: auto; hyphens: auto; }
h1 { font-size: 1.5em; font-weight: bold; text-align: left; line-height: 1.25; margin: 1.2em 0 0.25em 0; padding-bottom: 0.25em; border-bottom: 1px solid #999999; page-break-after: avoid; break-after: avoid; }
h2 { font-size: 1.18em; font-weight: bold; text-align: left; margin: 1.3em 0 0.4em 0; page-break-after: avoid; break-after: avoid; }
p.subtitle { font-size: 0.94em; font-style: italic; text-align: left; text-indent: 0; margin: 0 0 1.2em 0; color: #555555; page-break-after: avoid; break-after: avoid; }
p { margin: 0 0 0.38em 0; text-indent: 1.35em; }
h1 + p, h2 + p, p.subtitle + p { text-indent: 0; }
blockquote.epigraph { margin: 1.8em 1.2em 0.5em 1.2em; font-style: italic; text-align: center; text-indent: 0; }
p.epigraph-author { text-align: right; font-style: italic; text-indent: 0; margin: 0 1.2em 1em 1.2em; }
figure.illus { margin: 1.2em 0 1.3em 0; padding: 0; text-align: center; page-break-inside: avoid; break-inside: avoid; }
figure.illus img { max-width: 100%; max-height: 84vh; width: auto; height: auto; display: block; margin: 0 auto; }
figcaption { font-size: 0.88em; font-style: italic; text-align: left; line-height: 1.38; margin: 0.55em 0.2em 0 0.2em; text-indent: 0; }
p.zoom-hint { font-size: 0.82em; font-style: italic; text-align: center; text-indent: 0; color: #666666; margin-top: 0.4em; }
aside.footnote { margin: 1.4em 0 0.5em 0; padding-top: 0.6em; border-top: 1px solid #aaaaaa; font-size: 0.86em; line-height: 1.4; }
aside.footnote p { text-indent: 0; margin: 0; }
.visual-page { margin: 0; padding: 0; text-align: center; }
.visual-page img { max-width: 100%; max-height: 98vh; width: auto; height: auto; display: block; margin: 0 auto; }
nav#toc ol { list-style-type: none; padding-left: 0; margin: 0.5em 0; }
nav#toc li { margin: 0.35em 0; line-height: 1.35; }
nav#toc a { text-decoration: none; }
"""


def _write_utf8(path: str, content: str) -> None:
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(content)


def generate_epub(doc: BookDocument, temp_work_dir: str, out_epub_path: str) -> None:
    if os.path.isdir(temp_work_dir):
        shutil.rmtree(temp_work_dir)

    meta_inf = os.path.join(temp_work_dir, "META-INF")
    oebps = os.path.join(temp_work_dir, "OEBPS")
    oebps_img = os.path.join(oebps, "images")
    os.makedirs(meta_inf, exist_ok=True)
    os.makedirs(oebps_img, exist_ok=True)

    lang = i18n.normalize_lang(doc.language)
    toc_label = i18n.t(lang, "book_toc")
    cover_label = i18n.t(lang, "book_cover")
    start_label = i18n.t(lang, "book_start")
    zoom_hint = i18n.t(lang, "book_zoom_hint")

    has_cover = bool(doc.cover_epub_path and os.path.isfile(doc.cover_epub_path))
    if has_cover:
        shutil.copy2(doc.cover_epub_path, os.path.join(oebps_img, "cover.jpg"))

    added_imgs: Set[str] = set()
    for sec in doc.sections:
        for ill in sec.illustrations:
            if ill.full_path and os.path.isfile(ill.full_path) and ill.image_file not in added_imgs:
                added_imgs.add(ill.image_file)
                shutil.copy2(ill.full_path, os.path.join(oebps_img, ill.image_file))

    # container.xml
    _write_utf8(
        os.path.join(meta_inf, "container.xml"),
        '<?xml version="1.0" encoding="UTF-8"?>\n'
        '<container version="1.0" xmlns="urn:oasis:names:tc:opendocument:xmlns:container">\n'
        '  <rootfiles>\n'
        '    <rootfile full-path="OEBPS/content.opf" media-type="application/oebps-package+xml"/>\n'
        '  </rootfiles>\n'
        '</container>\n',
    )

    _write_utf8(os.path.join(oebps, "style.css"), STYLE_CSS)

    # cover.xhtml
    if has_cover:
        cw, ch = 1600, 2560
        try:
            with Image.open(doc.cover_epub_path) as cim:
                cw, ch = cim.size
        except Exception:
            pass
        _write_utf8(
            os.path.join(oebps, "cover.xhtml"),
            f'<?xml version="1.0" encoding="UTF-8"?>\n'
            f'<!DOCTYPE html>\n'
            f'<html xmlns="http://www.w3.org/1999/xhtml" xmlns:epub="http://www.idpf.org/2007/ops" xml:lang="{doc.language}" lang="{doc.language}">\n'
            f'<head>\n'
            f'  <meta charset="UTF-8"/>\n'
            f'  <title>Capa — {esc(doc.title)}</title>\n'
            f'  <style type="text/css">html, body, div {{ margin: 0; padding: 0; height: 100%; width: 100%; text-align: center; }} svg {{ width: 100%; height: 100%; }}</style>\n'
            f'</head>\n'
            f'<body epub:type="cover">\n'
            f'  <div>\n'
            f'    <svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" version="1.1" width="100%" height="100%" viewBox="0 0 {cw} {ch}" preserveAspectRatio="xMidYMid meet">\n'
            f'      <image width="{cw}" height="{ch}" xlink:href="images/cover.jpg"/>\n'
            f'    </svg>\n'
            f'  </div>\n'
            f'</body>\n'
            f'</html>\n',
        )

    # Sections XHTML
    for sec in doc.sections:
        lines: List[str] = [
            '<?xml version="1.0" encoding="UTF-8"?>',
            '<!DOCTYPE html>',
            f'<html xmlns="http://www.w3.org/1999/xhtml" xmlns:epub="http://www.idpf.org/2007/ops" xml:lang="{doc.language}" lang="{doc.language}">',
            '<head>',
            '  <meta charset="UTF-8"/>',
            f'  <title>{esc(sec.toc_title)}</title>',
            '  <link rel="stylesheet" type="text/css" href="style.css"/>',
            '</head>',
        ]

        if sec.kind == "visualpage":
            lines.append('<body class="visual-page">')
            for ill in sec.illustrations:
                lines.append(f'  <div class="visual-page"><img src="images/{ill.image_file}" alt="{esc(sec.toc_title)}"/></div>')
            lines.append('</body></html>')
        else:
            lines.append('<body>')
            lines.append('  <section>')
            if sec.title:
                lines.append(f'    <h1>{esc(sec.title)}</h1>')
            if sec.subtitle:
                lines.append(f'    <p class="subtitle">{esc(sec.subtitle)}</p>')

            footnotes: List[BookBlock] = []
            for b in sec.blocks:
                if b.block_type == "footnote":
                    footnotes.append(b)
                elif b.block_type == "h2":
                    lines.append(f'    <h2>{b.html}</h2>')
                elif b.block_type == "quote":
                    lines.append(f'    <blockquote class="epigraph">{b.html}</blockquote>')
                elif b.block_type == "quote_author":
                    lines.append(f'    <p class="epigraph-author">{b.html}</p>')
                else:
                    lines.append(f'    <p>{b.html}</p>')

            for fn in footnotes:
                lines.append(f'    <aside class="footnote" epub:type="footnote"><p>{fn.html}</p></aside>')

            for ill in sec.illustrations:
                alt = ill.caption_plain or f"Ilustração — {sec.title}"
                lines.append('    <figure class="illus">')
                lines.append(f'      <img src="images/{ill.image_file}" alt="{esc(alt)}"/>')
                if ill.caption_html:
                    lines.append(f'      <figcaption>{ill.caption_html}</figcaption>')
                if ill.is_landscape_diagram:
                    lines.append(f'      <p class="zoom-hint">{esc(zoom_hint)}</p>')
                lines.append('    </figure>')

            lines.append('  </section>')
            lines.append('</body></html>')

        xml_text = "\n".join(lines) + "\n"
        # Strict XML validation
        ET.fromstring(xml_text.replace("<!DOCTYPE html>", ""))
        _write_utf8(os.path.join(oebps, sec.file_name), xml_text)

    # TOC entries
    toc_sections: List[BookSection] = []
    if doc.is_visual_only and len(doc.sections) > 30:
        for idx, s in enumerate(doc.sections):
            if idx == 0 or (idx + 1) % 10 == 0 or idx == len(doc.sections) - 1:
                toc_sections.append(s)
    else:
        toc_sections = list(doc.sections)

    # nav.xhtml
    nav_lines = [
        '<?xml version="1.0" encoding="UTF-8"?>',
        '<!DOCTYPE html>',
        f'<html xmlns="http://www.w3.org/1999/xhtml" xmlns:epub="http://www.idpf.org/2007/ops" xml:lang="{doc.language}" lang="{doc.language}">',
        f'<head><meta charset="UTF-8"/><title>{esc(toc_label)}</title><link rel="stylesheet" type="text/css" href="style.css"/></head>',
        f'<body><nav epub:type="toc" id="toc"><h1>{esc(toc_label)}</h1><ol>',
    ]
    for s in toc_sections:
        nav_lines.append(f'  <li><a href="{s.file_name}">{esc(s.toc_title)}</a></li>')
    nav_lines.append('</ol></nav>')
    nav_lines.append('<nav epub:type="landmarks" hidden="hidden"><ol>')
    if has_cover:
        nav_lines.append(f'  <li><a epub:type="cover" href="cover.xhtml">{esc(cover_label)}</a></li>')
    nav_lines.append(f'  <li><a epub:type="toc" href="nav.xhtml">{esc(toc_label)}</a></li>')
    if doc.sections:
        nav_lines.append(f'  <li><a epub:type="bodymatter" href="{doc.sections[0].file_name}">{esc(start_label)}</a></li>')
    nav_lines.append('</ol></nav></body></html>')
    _write_utf8(os.path.join(oebps, "nav.xhtml"), "\n".join(nav_lines) + "\n")

    # toc.ncx
    book_uuid = f"urn:uuid:{uuid.uuid4()}"
    ncx_lines = [
        '<?xml version="1.0" encoding="UTF-8"?>',
        '<ncx xmlns="http://www.daisy.org/z3986/2005/ncx/" version="2005-1">',
        f'  <head><meta name="dtb:uid" content="{book_uuid}"/><meta name="dtb:depth" content="1"/><meta name="dtb:totalPageCount" content="0"/><meta name="dtb:maxPageNumber" content="0"/></head>',
        f'  <docTitle><text>{esc(doc.title)}</text></docTitle>',
    ]
    if doc.author:
        ncx_lines.append(f'  <docAuthor><text>{esc(doc.author)}</text></docAuthor>')
    ncx_lines.append('  <navMap>')
    for po, s in enumerate(toc_sections, start=1):
        ncx_lines.append(
            f'    <navPoint id="np_{po}" playOrder="{po}"><navLabel><text>{esc(s.toc_title)}</text></navLabel><content src="{s.file_name}"/></navPoint>'
        )
    ncx_lines.append('  </navMap></ncx>')
    _write_utf8(os.path.join(oebps, "toc.ncx"), "\n".join(ncx_lines) + "\n")

    # content.opf
    modified = datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
    opf_lines = [
        '<?xml version="1.0" encoding="UTF-8"?>',
        f'<package xmlns="http://www.idpf.org/2007/opf" version="3.0" unique-identifier="bookid" xml:lang="{doc.language}">',
        '  <metadata xmlns:dc="http://purl.org/dc/elements/1.1/">',
        f'    <dc:identifier id="bookid">{book_uuid}</dc:identifier>',
        f'    <dc:title>{esc(doc.title)}</dc:title>',
    ]
    if doc.author:
        opf_lines.append(f'    <dc:creator>{esc(doc.author)}</dc:creator>')
    opf_lines.append(f'    <dc:language>{doc.language}</dc:language>')
    opf_lines.append(f'    <meta property="dcterms:modified">{modified}</meta>')
    if has_cover:
        opf_lines.append('    <meta name="cover" content="cover-img"/>')
    opf_lines.append('  </metadata>')
    opf_lines.append('  <manifest>')
    opf_lines.append('    <item id="style" href="style.css" media-type="text/css"/>')
    opf_lines.append('    <item id="ncx" href="toc.ncx" media-type="application/x-dtbncx+xml"/>')
    opf_lines.append('    <item id="nav" href="nav.xhtml" media-type="application/xhtml+xml" properties="nav"/>')
    if has_cover:
        opf_lines.append('    <item id="cover" href="cover.xhtml" media-type="application/xhtml+xml" properties="svg"/>')
        opf_lines.append('    <item id="cover-img" href="images/cover.jpg" media-type="image/jpeg" properties="cover-image"/>')
    for s in doc.sections:
        opf_lines.append(f'    <item id="{s.sec_id}" href="{s.file_name}" media-type="application/xhtml+xml"/>')
    for img_name in sorted(added_imgs):
        iid = "i_" + os.path.splitext(img_name)[0]
        opf_lines.append(f'    <item id="{iid}" href="images/{img_name}" media-type="image/jpeg"/>')
    opf_lines.append('  </manifest>')
    opf_lines.append('  <spine toc="ncx">')
    if has_cover:
        opf_lines.append('    <itemref idref="cover" linear="no"/>')
    if not doc.is_visual_only:
        opf_lines.append('    <itemref idref="nav"/>')
    for s in doc.sections:
        opf_lines.append(f'    <itemref idref="{s.sec_id}"/>')
    opf_lines.append('  </spine>')
    opf_lines.append('  <guide>')
    if has_cover:
        opf_lines.append('    <reference type="cover" title="Capa" href="cover.xhtml"/>')
    opf_lines.append('    <reference type="toc" title="Sumário" href="nav.xhtml"/>')
    if doc.sections:
        opf_lines.append(f'    <reference type="text" title="Início" href="{doc.sections[0].file_name}"/>')
    opf_lines.append('  </guide>')
    opf_lines.append('</package>')
    _write_utf8(os.path.join(oebps, "content.opf"), "\n".join(opf_lines) + "\n")

    # Pack spec-compliant EPUB ZIP: entry #0 MUST be uncompressed STORE 'mimetype'
    if os.path.isfile(out_epub_path):
        os.remove(out_epub_path)

    with zipfile.ZipFile(out_epub_path, "w") as zf:
        zf.writestr("mimetype", b"application/epub+zip", compress_type=zipfile.ZIP_STORED)
        all_files: List[str] = []
        for root, _, files in os.walk(temp_work_dir):
            for fn in files:
                all_files.append(os.path.join(root, fn))
        all_files.sort()
        for full_path in all_files:
            rel = os.path.relpath(full_path, temp_work_dir).replace(os.sep, "/")
            if rel == "mimetype":
                continue
            ctype = zipfile.ZIP_STORED if rel.lower().endswith((".jpg", ".jpeg")) else zipfile.ZIP_DEFLATED
            zf.write(full_path, arcname=rel, compress_type=ctype)
