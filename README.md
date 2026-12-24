# PDF to Kindle

**English** | [Português (Brasil)](README.pt-BR.md)

Convert and optimize heavy or A4-formatted PDF files for comfortable reading on **Kindle** — generating **reflowable EPUB 3** (ready for *Send to Kindle*) and/or a **custom 3:4 Kindle-sized PDF** (`105 × 140 mm`).

Single cross-platform **Python** codebase that runs identically on **Windows, Linux, and macOS** — featuring a sleek local Web GUI (drag & drop, zero DPI issues) and a full CLI, both with built-in **English / Português** support.

---

## Features

- **Smart Text Mode (Books with text & illustrations):**
  - Powered by **PyMuPDF**, reading PDF 1.0–2.0 cleanly while preserving **bold**, *italics*, footnotes, and captions, fixing stray line breaks and hyphenation.
  - Automatically detects and strips repeating running headers, footers, old page numbers, and blank pages.
  - Builds a **clickable Table of Contents** and generates spec-compliant **EPUB 3 + NCX** validated for Amazon *Send to Kindle* (adjustable fonts, margins, dark mode, highlights, and dictionary).
  - Generates a **3:4 Kindle-proportioned PDF** (`105 × 140 mm`) with crisp serif typography readable without zooming, plus auto-rotated wide diagrams — works with Chromium/Edge/Chrome/Brave **and** includes a built-in native **PyMuPDF Story** engine fallback (zero browser required!).
- **Visual / Scanned Mode (Scanned PDFs, comics & manga):**
  - Detected **automatically** when a PDF has no selectable text (or selectable manually).
  - Renders pages in high definition (`1264 px`), **auto-crops excess white margins**, skips blank pages, compresses images, and offers optional **B&W e-ink contrast enhancement**.
- **Automatic Cover:** keeps Page 1 if it's already a cover, generates a styled cover using the book's own artwork (or an editorial typographic cover), or uses a custom image.
- **Batch Conversion & Bilingual UI (EN / PT-BR):** drag and drop multiple PDFs at once or convert via CLI.

---

## Quick Start

Requires **Python 3.8+** (`PyMuPDF` and `Pillow` are installed automatically in an isolated `.venv`).

### Windows
Double-click **`run_windows.bat`**, or run from PowerShell / CMD:
```powershell
.\run_windows.bat                              # CMD or PowerShell (opens Web GUI)
.\run_windows.ps1                              # Native PowerShell launcher
.\run_windows.bat "C:\Downloads\MyBook.pdf"    # Converts via CLI
```
*(If you don't have Python installed on Windows yet, install it in one command with `winget install -e --id Python.Python.3.12`.)*

### Linux & macOS
Install globally with app menu shortcut (1 command):
```bash
git clone https://github.com/Hiago-Patricio/pdf-to-kindle.git
cd pdf-to-kindle
./install_linux.sh
```
Or run portably without installing globally:
```bash
./run_linux.sh                      # Opens the Web GUI in your browser
./run_linux.sh "/path/to/book.pdf"  # Converts via CLI
```

### Install via `pip` (any OS)
```bash
pip install .
pdf-to-kindle
```

---

## CLI Examples (Windows / Linux / macOS)

```bash
# Open the local Web GUI (supports instant EN / PT toggle)
pdf-to-kindle

# Convert to EPUB + Kindle PDF (auto-detects text vs. scanned)
pdf-to-kindle ~/Downloads/book.pdf

# EPUB only with e-ink B&W contrast optimization
pdf-to-kindle ~/Downloads/book.pdf --format epub --bw

# Scanned PDF or manga (margin auto-crop + e-ink B&W)
pdf-to-kindle ~/Downloads/manga.pdf --mode visual --bw --format both

# Choose language (en or pt) and view all options
pdf-to-kindle --lang en --help
```

---

## Project Structure

```text
pdf-to-kindle/
├── pdf_to_kindle/            # Cross-platform Python package
│   ├── analyzer.py           # PyMuPDF text/illustration & visual/scanned analyzer
│   ├── cli.py                # CLI entry point (EN / PT)
│   ├── engine.py             # Conversion orchestrator
│   ├── epub_generator.py     # Spec-compliant EPUB 3 + NCX builder
│   ├── i18n.py               # English & Portuguese translations
│   ├── image_tools.py        # Pillow optimizer, margin auto-crop, e-ink B&W & covers
│   ├── models.py             # Data models & options
│   ├── pdf_generator.py      # 3:4 Kindle PDF generator (Chromium + PyMuPDF Story)
│   └── web_ui.py             # Local Web GUI (EN / PT, drag-and-drop)
├── tests/                    # Automated end-to-end tests (Linux & Windows CI)
├── run_windows.bat           # Windows double-click launcher
├── install_linux.sh          # Linux installer (venv + CLI + desktop shortcut)
├── run_linux.sh              # Portable Linux / macOS launcher
├── pyproject.toml
├── requirements.txt
├── LICENSE
├── README.md                 # English documentation
└── README.pt-BR.md           # Portuguese documentation
```

## License

Distributed under the [MIT License](LICENSE).
