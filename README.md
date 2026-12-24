# PDF to Kindle

**English** | [Português (Brasil)](README.pt-BR.md)

Convert and optimize heavy or A4-formatted PDF files for comfortable reading on **Kindle** — generating **reflowable EPUB 3** (ready for *Send to Kindle*) and/or a **custom 3:4 Kindle-sized PDF** (`105 × 140 mm`).

Works natively on **Windows** (single zero-dependency executable) and **Linux / macOS** (Python package with local browser Web UI and CLI). Both apps include a built-in **English / Português** language switcher.

---

## Features

- **Smart Text Mode (Books with text & illustrations):**
  - Extracts real text while preserving **bold**, *italics*, footnotes, and captions, fixing stray line breaks and hyphenation.
  - Automatically detects and strips repeating running headers, footers, old page numbers, and blank pages.
  - Builds a **clickable Table of Contents** and generates spec-compliant **EPUB 3 + NCX** validated for Amazon *Send to Kindle* (adjustable fonts, margins, dark mode, highlights, and dictionary).
  - Generates a **3:4 Kindle-proportioned PDF** with crisp serif typography readable without zooming, plus auto-rotated wide diagrams.
- **Visual / Scanned Mode (Scanned PDFs, comics & manga):**
  - Detected **automatically** when a PDF has no selectable text (or selectable manually).
  - Renders pages in high definition (`1264 px`), **auto-crops excess white margins**, skips blank pages, compresses images, and offers optional **B&W e-ink contrast enhancement**.
- **Automatic Cover:** keeps Page 1 if it's already a cover, generates a styled cover using the book's own artwork (or an editorial typographic cover), or uses a custom image.
- **Batch Conversion & Bilingual UI (EN / PT-BR):** drag and drop multiple PDFs at once or convert via CLI.

---

## Windows (Zero Installation)

Simply double-click **`PdfToKindle.exe`** — runs natively using Windows' built-in .NET Framework (no Python, Calibre, or extra tools required).

- **Desktop GUI:** drag and drop one or more PDFs into the window, choose your options (and switch between English / Português in the top-right corner), and click **Convert for Kindle**.
- **Command Line (CLI):**
  ```powershell
  .\PdfToKindle.exe "C:\Downloads\MyBook.pdf" --cli
  .\PdfToKindle.exe "C:\Downloads\MyBook.pdf" --format epub --bw --lang en
  .\PdfToKindle.exe "C:\Downloads\Manga.pdf" --mode visual --bw --format pdf
  .\PdfToKindle.exe --help
  ```
- **Build from source (`src/`):**
  ```powershell
  powershell -ExecutionPolicy Bypass -File .\build.ps1
  ```

---

## Linux (and macOS / Windows with Python)

The cross-platform version lives in [`python/`](python/) and uses **PyMuPDF + Pillow** (works even on Linux systems without Chromium installed, thanks to PyMuPDF's built-in `Story` PDF layout engine).

### Quick Linux Install
```bash
git clone https://github.com/Hiago-Patricio/pdf-to-kindle.git
cd pdf-to-kindle/python
./install_linux.sh
```
The installer creates an isolated virtual environment (`.venv`), installs dependencies without touching your system Python, registers the `pdf-to-kindle` command in `~/.local/bin`, and adds a **PDF to Kindle** shortcut to your Linux application menu.

### Portable Run (Without Installing)
```bash
cd python
./run_linux.sh                      # Opens the local Web UI in your browser
./run_linux.sh "/path/to/book.pdf"  # Converts from the terminal
```

### CLI Examples (Linux / macOS)
```bash
# Open the local Web GUI in your browser (supports EN / PT-BR toggle)
pdf-to-kindle

# Convert to EPUB + Kindle PDF (auto-detects text vs. scanned)
pdf-to-kindle ~/Downloads/book.pdf

# EPUB only with e-ink B&W contrast optimization
pdf-to-kindle ~/Downloads/book.pdf --format epub --bw

# Scanned PDF or manga (margin auto-crop + e-ink B&W)
pdf-to-kindle ~/Downloads/manga.pdf --mode visual --bw --format both

# Force language (en or pt) and show all options
pdf-to-kindle --lang en --help
```

---

## Project Structure

```text
pdf-to-kindle/
├── PdfToKindle.exe           # Native Windows app (GUI + CLI, EN/PT)
├── build.ps1                 # Windows build script (.NET Framework)
├── src/                      # C# source code (Windows)
├── python/                   # Cross-platform version (Linux / macOS / Windows)
│   ├── install_linux.sh      # Linux installer (venv + CLI + desktop shortcut)
│   ├── run_linux.sh          # Portable Linux launcher
│   ├── pyproject.toml
│   ├── requirements.txt
│   └── pdf_to_kindle/        # Python package (PyMuPDF + Pillow + Web UI + CLI)
├── LICENSE
├── README.md                 # English documentation
└── README.pt-BR.md           # Portuguese documentation
```

## License

Distributed under the [MIT License](LICENSE).
