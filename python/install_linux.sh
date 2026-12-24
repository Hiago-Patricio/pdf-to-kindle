#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
VENV_DIR="$SCRIPT_DIR/.venv"
BIN_DIR="$HOME/.local/bin"
APP_DIR="$HOME/.local/share/applications"

echo "=== PDF to Kindle — Instalador Linux ==="

if ! command -v python3 >/dev/null 2>&1; then
  echo "Erro: python3 não encontrado. Instale com: sudo apt install python3 python3-venv"
  exit 1
fi

echo "[1/3] Criando ambiente virtual isolado em $VENV_DIR..."
python3 -m venv "$VENV_DIR"

echo "[2/3] Instalando dependências (PyMuPDF e Pillow)..."
"$VENV_DIR/bin/pip" install --upgrade pip >/dev/null
"$VENV_DIR/bin/pip" install -r "$SCRIPT_DIR/requirements.txt"

echo "[3/3] Criando comando 'pdf-to-kindle' e atalho no menu de aplicativos..."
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
Comment=Converte e otimiza PDFs para Kindle (EPUB + PDF)
Exec=$BIN_DIR/pdf-to-kindle --gui
Icon=accessories-document-viewer
Terminal=false
Categories=Office;Utility;
EOF

echo ""
echo "Instalação concluída!"
echo "  • Interface gráfica: abra 'PDF to Kindle' no menu de aplicativos ou execute:"
echo "      pdf-to-kindle"
echo "  • Linha de comando:"
echo "      pdf-to-kindle \"livro.pdf\" --format both"
if [[ ":$PATH:" != *":$BIN_DIR:"* ]]; then
  echo ""
  echo "Dica: adicione ~/.local/bin ao seu PATH (ex.: no ~/.bashrc ou ~/.zshrc):"
  echo "  export PATH=\"\$HOME/.local/bin:\$PATH\""
fi
