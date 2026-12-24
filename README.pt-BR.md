# PDF to Kindle

[English](README.md) | **Português (Brasil)**

Converta e otimize arquivos PDF pesados ou em formato A4 para uma leitura confortável no **Kindle** — gerando **EPUB 3** (refluível, pronto para *Send to Kindle*) e/ou **PDF sob medida para a tela do Kindle** (`105 × 140 mm`, proporção 3:4).

Base única e multiplataforma em **Python** que roda da mesma forma no **Windows, Linux e macOS** — com interface gráfica moderna no navegador (arrastar e soltar, sem problemas de escala/DPI) e linha de comando completa, ambos com suporte nativo a **Português e Inglês**.

---

## Recursos

- **Modo Inteligente (Livros com texto e ilustrações):**
  - Baseado em **PyMuPDF**, lê PDFs 1.0–2.0 preservando **negrito**, *itálico*, notas de rodapé e legendas, corrigindo quebras de linha soltas e hifenização.
  - Detecta e remove automaticamente cabeçalhos/rodapés repetidos, números de página antigos e páginas em branco.
  - Cria **sumário clicável** e gera **EPUB 3 + NCX** validado para Amazon *Send to Kindle* (ajuste de fonte, margens, modo escuro, grifos e dicionário).
  - Gera **PDF diagramado na proporção 3:4 do Kindle** (`105 × 140 mm`) com tipografia serifada legível sem zoom e diagramas horizontais rotacionados — usa Chromium/Edge/Chrome/Brave **e** conta com motor nativo **PyMuPDF Story** como fallback automático (funciona mesmo sem navegador instalado!).
- **Modo Visual / Escaneado (PDFs escaneados, quadrinhos e mangás):**
  - Detectado **automaticamente** quando o PDF não possui texto selecionável (ou selecionável manualmente).
  - Renderiza páginas em alta definição (`1264 px`), **recorta automaticamente as margens brancas**, pula páginas em branco, comprime imagens e oferece opção de **P&B com contraste otimizado para tela e-ink**.
- **Capa automática:** aproveita a página 1 se ela já for uma capa, gera uma capa estilizada com arte do livro (ou tipográfica), ou aceita uma imagem personalizada.
- **Conversão em lote e interface bilíngue (PT-BR / EN):** arraste e solte vários PDFs de uma vez ou converta pelo terminal.

---

## Como começar

Requer **Python 3.8+** (`PyMuPDF` e `Pillow` são instalados automaticamente em um ambiente isolado `.venv`).

### Windows
Dê dois cliques em **`run_windows.bat`**, ou rode no PowerShell / CMD:
```powershell
.\run_windows.bat                               # CMD ou PowerShell (abre a GUI no navegador)
.\run_windows.ps1                               # Launcher nativo para PowerShell
.\run_windows.bat "C:\Downloads\MeuLivro.pdf"   # Converte pela linha de comando
```
*(Se ainda não tiver Python no Windows, instale em 1 comando: `winget install -e --id Python.Python.3.12`.)*

### Linux e macOS
Instalação rápida com atalho no menu de aplicativos (1 comando):
```bash
git clone https://github.com/Hiago-Patricio/pdf-to-kindle.git
cd pdf-to-kindle
./install_linux.sh
```
Ou rode de forma portátil sem instalar globalmente:
```bash
./run_linux.sh                      # Abre a interface gráfica no navegador
./run_linux.sh "/caminho/livro.pdf" # Converte pelo terminal
```

### Instalar via `pip` (qualquer sistema)
```bash
pip install .
pdf-to-kindle
```

---

## Exemplos de Linha de Comando (Windows / Linux / macOS)

```bash
# Abrir a interface gráfica local (com botão EN / PT instantâneo)
pdf-to-kindle

# Converter para EPUB + PDF Kindle (detecta texto vs. escaneado automaticamente)
pdf-to-kindle ~/Downloads/livro.pdf

# Apenas EPUB em preto e branco para e-ink
pdf-to-kindle ~/Downloads/livro.pdf --format epub --bw

# PDF escaneado ou mangá (recorte de margens + contraste e-ink)
pdf-to-kindle ~/Downloads/manga.pdf --mode visual --bw --format both

# Escolher idioma (pt ou en) e ver todas as opções
pdf-to-kindle --lang pt --help
```

---

## Estrutura do Projeto

```text
pdf-to-kindle/
├── pdf_to_kindle/            # Pacote Python multiplataforma
│   ├── analyzer.py           # Analisador PyMuPDF (texto + ilustrações e escaneado)
│   ├── cli.py                # Linha de comando (PT / EN)
│   ├── engine.py             # Orquestrador da conversão
│   ├── epub_generator.py     # Gerador EPUB 3 + NCX validado
│   ├── i18n.py               # Traduções Português e Inglês
│   ├── image_tools.py        # Pillow: otimização, recorte, contraste e-ink e capas
│   ├── models.py             # Modelos e opções
│   ├── pdf_generator.py      # Gerador PDF Kindle 3:4 (Chromium + PyMuPDF Story)
│   └── web_ui.py             # Interface Web local (PT / EN, arrastar e soltar)
├── tests/                    # Testes automatizados (CI Linux e Windows)
├── run_windows.bat           # Launcher com dois cliques para Windows
├── install_linux.sh          # Instalador Linux (venv + CLI + atalho de menu)
├── run_linux.sh              # Launcher portátil para Linux / macOS
├── pyproject.toml
├── requirements.txt
├── LICENSE
├── README.md                 # Documentação em inglês
└── README.pt-BR.md           # Documentação em português
```

## Licença

Distribuído sob a licença [MIT](LICENSE).
