#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
VENV_DIR="$SCRIPT_DIR/.venv"
BIN_DIR="$HOME/.local/bin"
APP_DIR="$HOME/.local/share/applications"

echo "=== PDF to Kindle — Linux Installer ==="

if ! command -v python3 >/dev/null 2>&1; then
  echo "Error: python3 not found. Install it with: sudo apt install python3 python3-venv"
  exit 1
fi

echo "[1/3] Creating isolated virtual environment in $VENV_DIR..."
python3 -m venv "$VENV_DIR"

echo "[2/3] Installing dependencies (PyMuPDF & Pillow)..."
"$VENV_DIR/bin/pip" install --upgrade pip >/dev/null
"$VENV_DIR/bin/pip" install -r "$SCRIPT_DIR/requirements.txt"

echo "[3/3] Creating 'pdf-to-kindle' command and desktop launcher..."
mkdir -p "$BIN_DIR" "$APP_DIR"

cat > "$BIN_DIR/pdf-to-kindle" <<EOF
#!/usr/bin/env bash
export PYTHONPATH="$SCRIPT_DIR\${PYTHONPATH:+:\$PYTHONPATH}"
exec "$VENV_DIR/bin/python" -m pdf_to_kindle "\$@"
EOF
chmod +x "$BIN_DIR/pdf-to-kindle"

cat > "$APP_DIR/pdf-to-kindle.desktop" <<EOF
[Desktop Entry]
Type=Application
Name=PDF to Kindle
Comment=Convert and optimize PDFs for Kindle (EPUB + PDF)
Comment[pt_BR]=Converte e otimiza PDFs para Kindle (EPUB + PDF)
Exec=$BIN_DIR/pdf-to-kindle --gui
Icon=accessories-document-viewer
Terminal=false
Categories=Office;Utility;
EOF

echo ""
echo "Installation complete! / Instalação concluída!"
echo "  • GUI: open 'PDF to Kindle' from your app menu or run: pdf-to-kindle"
echo "  • CLI: pdf-to-kindle \"book.pdf\" --format both"
if [[ ":$PATH:" != *":$BIN_DIR:"* ]]; then
  echo ""
  echo "Tip: add ~/.local/bin to your PATH (e.g. in ~/.bashrc or ~/.zshrc):"
  echo "  export PATH=\"\$HOME/.local/bin:\$PATH\""
fi
