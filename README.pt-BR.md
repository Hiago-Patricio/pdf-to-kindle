# PDF to Kindle

[English](README.md) | **Português (Brasil)**

Converta e otimize arquivos PDF pesados ou em formato A4 para uma leitura confortável no **Kindle** — gerando **EPUB 3** (refluível, pronto para *Send to Kindle*) e/ou **PDF sob medida para a tela do Kindle** (`105 × 140 mm`, proporção 3:4).

Funciona nativamente no **Windows** (executável único sem dependências) e no **Linux / macOS** (pacote Python com interface gráfica no navegador e CLI). Ambas as versões contam com alternância integrada entre **Português e Inglês**.

---

## Recursos

- **Modo Inteligente (Livros com texto e ilustrações):**
  - Extrai texto real, preserva **negrito**, *itálico*, notas de rodapé e legendas, corrigindo quebras de linha soltas e hifenização.
  - Detecta e remove automaticamente cabeçalhos/rodapés repetidos, números de página antigos e páginas em branco.
  - Cria **sumário clicável** e gera **EPUB 3 + NCX** validado para *Send to Kindle* (com ajuste de fonte, margens, modo escuro e dicionário no Kindle).
  - Gera **PDF diagramado na proporção 3:4 do Kindle** com tipografia serifada legível sem zoom e diagramas horizontais rotacionados.
- **Modo Visual / Escaneado (PDFs escaneados, quadrinhos e mangás):**
  - Detectado **automaticamente** quando o PDF não possui texto selecionável (ou selecionável manualmente).
  - Renderiza em alta definição (`1264 px`), **recorta automaticamente as margens brancas**, pula páginas em branco, comprime imagens e oferece opção de **P&B com contraste otimizado para tela e-ink**.
- **Capa automática:** aproveita a página 1 se ela já for uma capa, gera uma capa estilizada usando arte do livro (ou tipográfica), ou aceita uma imagem personalizada.
- **Conversão em lote e interface bilíngue (PT-BR / EN):** arraste e solte vários PDFs de uma vez ou converta pela linha de comando.

---

## Windows (sem instalar nada)

Basta dar dois cliques em **`PdfToKindle.exe`** — roda direto com o .NET nativo do Windows (zero instalações externas).

- **Interface Gráfica (GUI):** arraste um ou vários PDFs para a janela, escolha as opções (e alterne entre Português / English no canto superior direito) e clique em **Converter para Kindle**.
- **Linha de Comando (CLI):**
  ```powershell
  .\PdfToKindle.exe "C:\Downloads\MeuLivro.pdf" --cli
  .\PdfToKindle.exe "C:\Downloads\MeuLivro.pdf" --format epub --bw --lang pt
  .\PdfToKindle.exe "C:\Downloads\Manga.pdf" --mode visual --bw --format pdf
  .\PdfToKindle.exe --help
  ```
- **Recompilar a partir do código-fonte (`src/`):**
  ```powershell
  powershell -ExecutionPolicy Bypass -File .\build.ps1
  ```

---

## Linux (e macOS / Windows com Python)

A versão multiplataforma fica na pasta [`python/`](python/) e usa **PyMuPDF + Pillow** (funciona inclusive em sistemas sem navegador Chromium instalado, graças ao motor nativo `PyMuPDF Story`).

### Instalação rápida no Linux
```bash
git clone https://github.com/Hiago-Patricio/pdf-to-kindle.git
cd pdf-to-kindle/python
./install_linux.sh
```
O instalador cria um ambiente virtual isolado (`.venv`), instala as dependências sem alterar o Python do sistema, adiciona o comando `pdf-to-kindle` em `~/.local/bin` e cria o atalho **PDF to Kindle** no menu de aplicativos.

### Executar sem instalar globalmente
```bash
cd python
./run_linux.sh                      # Abre a interface gráfica no navegador
./run_linux.sh "/caminho/livro.pdf" # Converte pelo terminal
```

### Exemplos de Linha de Comando (Linux / macOS)
```bash
# Abrir a interface gráfica local no navegador (com botão PT / EN)
pdf-to-kindle

# Converter para EPUB + PDF Kindle (modo automático)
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
├── PdfToKindle.exe           # Aplicativo nativo Windows (GUI + CLI, EN/PT)
├── build.ps1                 # Script de compilação Windows (.NET Framework)
├── src/                      # Código-fonte C# (Windows)
├── python/                   # Versão multiplataforma (Linux / macOS / Windows)
│   ├── install_linux.sh      # Instalador Linux (venv + CLI + atalho de menu)
│   ├── run_linux.sh          # Execução portátil no Linux
│   ├── pyproject.toml
│   ├── requirements.txt
│   └── pdf_to_kindle/        # Pacote Python (PyMuPDF + Pillow + Web UI + CLI)
├── LICENSE
├── README.md                 # Documentação em inglês
└── README.pt-BR.md           # Documentação em português
```

## Licença

Distribuído sob a licença [MIT](LICENSE).
