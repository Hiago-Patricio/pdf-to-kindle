import os
import struct
import tempfile
import unittest
import zipfile
from unittest import mock

try:
    import pymupdf as fitz
except ImportError:
    import fitz
from PIL import Image, ImageDraw

from pdf_to_kindle import cli, pdf_generator
from pdf_to_kindle.engine import convert_pdf
from pdf_to_kindle.models import ConvertOptions


def _make_sample_text_pdf(pdf_path: str, img_path: str) -> None:
    """Create a realistic A4 text + illustration PDF with headers, footers, and a blank page."""
    im = Image.new("RGB", (500, 700), (195, 165, 140))
    d = ImageDraw.Draw(im)
    d.ellipse([100, 150, 400, 500], fill=(80, 55, 40), outline=(240, 225, 200), width=6)
    im.save(img_path, "JPEG", quality=90)

    doc = fitz.open()
    for ch in range(1, 5):
        p = doc.new_page(width=595, height=842)
        p.insert_text((200, 36), "MY SAMPLE BOOK - AUTHOR", fontsize=9.5)
        p.insert_text((72, 95), f"Chapter {ch}: Distant Worlds", fontsize=15)
        body = (
            "Lorem ipsum dolor sit amet, consectetur adipiscing elit. "
            "Humanity expanded across the stars, adapting to myriad alien environments "
            "over millions of years of evolutionary transformation.\n\n"
            "In this chapter we examine how civilisations rose, flourished, and left "
            "enduring marks upon the galaxy — including accents like coração, amanhã, ação."
        )
        p.insert_textbox(fitz.Rect(72, 125, 520, 720), body, fontsize=11.5)
        p.insert_text((510, 810), str(ch * 2 - 1), fontsize=10)

        if ch == 2:
            # Blank page to ensure blank-page removal works
            doc.new_page(width=595, height=842)

        # Illustration page with caption
        ip = doc.new_page(width=595, height=842)
        ip.insert_text((200, 36), "MY SAMPLE BOOK - AUTHOR", fontsize=9.5)
        ip.insert_image(fitz.Rect(100, 80, 495, 630), filename=img_path)
        ip.insert_textbox(fitz.Rect(72, 650, 520, 730), f"Illustration for chapter {ch}.", fontsize=11)
        ip.insert_text((510, 810), str(ch * 2), fontsize=10)

    doc.save(pdf_path)
    doc.close()


def _make_sample_scanned_pdf(pdf_path: str, tmp_dir: str) -> None:
    """Create a 3-page image-only (scanned) PDF with wide white margins + 1 blank page."""
    doc = fitz.open()
    for idx in range(3):
        im = Image.new("RGB", (600, 850), (255, 255, 255))
        if idx != 1:  # page 2 is blank
            d = ImageDraw.Draw(im)
            d.rectangle([120, 140, 480, 700], fill=(235, 235, 235), outline=(40, 40, 40), width=4)
            d.line([(150, 220), (450, 220)], fill=(20, 20, 20), width=6)
            d.line([(150, 280), (450, 280)], fill=(20, 20, 20), width=6)
        p_img = os.path.join(tmp_dir, f"scan_{idx}.jpg")
        im.save(p_img, "JPEG", quality=85)
        page = doc.new_page(width=595, height=842)
        page.insert_image(fitz.Rect(0, 0, 595, 842), filename=p_img)
    doc.save(pdf_path)
    doc.close()


class TestPdfToKindle(unittest.TestCase):
    def _assert_valid_epub(self, path: str) -> None:
        self.assertTrue(os.path.isfile(path))
        self.assertGreater(os.path.getsize(path), 2000)
        with open(path, "rb") as f:
            hdr = f.read(60)
        # Compression method at offset 8 must be 0 (STORE) and mimetype at offset 30
        method = struct.unpack_from("<H", hdr, 8)[0]
        self.assertEqual(method, 0)
        self.assertEqual(hdr[30:58], b"mimetypeapplication/epub+zip")
        with zipfile.ZipFile(path, "r") as zf:
            names = zf.namelist()
            self.assertEqual(names[0], "mimetype")
            self.assertIn("OEBPS/content.opf", names)
            self.assertIn("OEBPS/nav.xhtml", names)
            self.assertIn("OEBPS/toc.ncx", names)

    def _assert_valid_kindle_pdf(self, path: str, min_pages: int = 2) -> None:
        self.assertTrue(os.path.isfile(path))
        self.assertGreater(os.path.getsize(path), 2000)
        doc = fitz.open(path)
        try:
            self.assertGreaterEqual(len(doc), min_pages)
            rect = doc[0].rect
            # Exact 3:4 Kindle dimensions (~297.6 x 396.8 pt)
            self.assertAlmostEqual(rect.width, 297.64, delta=3.0)
            self.assertAlmostEqual(rect.height, 396.85, delta=3.0)
        finally:
            doc.close()

    def test_smart_text_both_outputs(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            src_pdf = os.path.join(tmp, "SampleBook.pdf")
            img_path = os.path.join(tmp, "art.jpg")
            out_dir = os.path.join(tmp, "out")
            _make_sample_text_pdf(src_pdf, img_path)

            opt = ConvertOptions(input_pdf_path=src_pdf, output_dir=out_dir, output_format="both", mode="auto", ui_lang="en")
            res = convert_pdf(opt)
            self.assertTrue(res.success, res.error_message)
            self.assertGreaterEqual(res.sections_count, 4)
            self.assertGreaterEqual(res.images_count, 4)
            self._assert_valid_epub(res.epub_path)
            self._assert_valid_kindle_pdf(res.pdf_path, min_pages=5)

    def test_story_pdf_fallback_without_browser(self) -> None:
        """Guarantees Kindle PDF generation succeeds even with zero browsers installed."""
        with tempfile.TemporaryDirectory() as tmp:
            src_pdf = os.path.join(tmp, "NoBrowserBook.pdf")
            img_path = os.path.join(tmp, "art.jpg")
            out_dir = os.path.join(tmp, "out")
            _make_sample_text_pdf(src_pdf, img_path)

            with mock.patch.object(pdf_generator, "find_chromium_browser", return_value=None):
                opt = ConvertOptions(input_pdf_path=src_pdf, output_dir=out_dir, output_format="pdf", mode="text", ui_lang="pt")
                res = convert_pdf(opt)
                self.assertTrue(res.success, res.error_message)
                self._assert_valid_kindle_pdf(res.pdf_path, min_pages=5)

    def test_scanned_visual_auto_crop_and_bw(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            src_pdf = os.path.join(tmp, "ScannedManga.pdf")
            out_dir = os.path.join(tmp, "out")
            _make_sample_scanned_pdf(src_pdf, tmp)

            opt = ConvertOptions(
                input_pdf_path=src_pdf,
                output_dir=out_dir,
                output_format="both",
                mode="auto",
                grayscale_eink=True,
                ui_lang="en",
            )
            res = convert_pdf(opt)
            self.assertTrue(res.success, res.error_message)
            # Blank page 2 skipped -> 2 visual pages kept
            self.assertEqual(res.sections_count, 2)
            self._assert_valid_epub(res.epub_path)
            self._assert_valid_kindle_pdf(res.pdf_path, min_pages=2)

    def test_cli_en_and_pt(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            src_pdf = os.path.join(tmp, "CliBook.pdf")
            img_path = os.path.join(tmp, "art.jpg")
            out_dir = os.path.join(tmp, "out")
            _make_sample_text_pdf(src_pdf, img_path)

            rc = cli.main([src_pdf, "--lang", "pt", "--format", "both", "--out", out_dir])
            self.assertEqual(rc, 0)
            self._assert_valid_epub(os.path.join(out_dir, "CliBook (Kindle).epub"))
            self._assert_valid_kindle_pdf(os.path.join(out_dir, "CliBook (Kindle).pdf"))


if __name__ == "__main__":
    unittest.main()
