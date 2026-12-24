import datetime
import json
import os
import shutil
import tempfile
import threading
import urllib.parse
import uuid
import webbrowser
from email.parser import BytesParser
from email.policy import default as email_default_policy
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from typing import Any, Dict, List, Tuple

from .engine import convert_pdf
from .models import ConvertOptions

HTML_PAGE = r"""<!DOCTYPE html>
<html lang="pt-BR">
<head>
<meta charset="UTF-8"/>
<meta name="viewport" content="width=device-width, initial-scale=1.0"/>
<title>PDF to Kindle</title>
<style>
  :root {
    --bg: #181b20; --card: #22262e; --input: #2d323c;
    --text: #eef0f4; --muted: #a4acb8; --accent: #e49b3e;
    --accent-hover: #f0ac52; --border: #3e4452; --ok: #46c37b; --err: #e06c75;
  }
  * { box-sizing: border-box; }
  body {
    margin: 0; padding: 24px 16px 40px;
    background: var(--bg); color: var(--text);
    font-family: -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, Ubuntu, sans-serif;
    line-height: 1.45;
  }
  .wrap { max-width: 880px; margin: 0 auto; }
  header { margin-bottom: 18px; display: flex; justify-content: space-between; align-items: baseline; flex-wrap: wrap; gap: 8px; }
  h1 { margin: 0; font-size: 1.55rem; font-weight: 600; }
  .sub { color: var(--muted); font-size: 0.9rem; margin-top: 4px; }
  .badge { font-size: 0.78rem; color: var(--accent); border: 1px solid rgba(228,155,62,0.4); padding: 3px 10px; border-radius: 99px; }
  .card {
    background: var(--card); border: 1px solid var(--border);
    border-radius: 10px; padding: 16px; margin-bottom: 14px;
  }
  .dropzone {
    border: 2px dashed var(--border); border-radius: 8px;
    padding: 24px 16px; text-align: center; cursor: pointer;
    transition: border-color .15s, background .15s;
    background: rgba(255,255,255,0.015);
  }
  .dropzone.over { border-color: var(--accent); background: rgba(228,155,62,0.08); }
  .dropzone strong { color: var(--accent); }
  .file-list { margin-top: 10px; display: flex; flex-direction: column; gap: 6px; }
  .file-item {
    display: flex; justify-content: space-between; align-items: center;
    background: var(--input); padding: 7px 10px; border-radius: 6px; font-size: 0.88rem;
  }
  .file-item button {
    background: none; border: none; color: var(--muted); cursor: pointer; font-size: 1rem; padding: 0 4px;
  }
  .file-item button:hover { color: var(--err); }
  .grid { display: grid; grid-template-columns: repeat(2, 1fr); gap: 12px 16px; }
  @media (max-width: 680px) { .grid { grid-template-columns: 1fr; } }
  label.field { display: flex; flex-direction: column; gap: 5px; font-size: 0.86rem; color: var(--muted); }
  select, input[type="text"], input[type="number"], input[type="file"] {
    background: var(--input); color: var(--text);
    border: 1px solid var(--border); border-radius: 6px;
    padding: 8px 10px; font-size: 0.9rem; width: 100%;
  }
  .checks { display: flex; flex-wrap: wrap; gap: 14px 22px; margin-top: 14px; font-size: 0.9rem; }
  .checks label { display: flex; align-items: center; gap: 7px; cursor: pointer; }
  .actions { display: flex; gap: 12px; align-items: center; flex-wrap: wrap; }
  button.primary {
    background: var(--accent); color: #161412; font-weight: 600;
    border: none; border-radius: 7px; padding: 10px 22px; font-size: 0.96rem;
    cursor: pointer; transition: background .15s;
  }
  button.primary:hover:not(:disabled) { background: var(--accent-hover); }
  button.primary:disabled { opacity: 0.55; cursor: not-allowed; }
  button.ghost {
    background: var(--input); color: var(--text); border: 1px solid var(--border);
    border-radius: 7px; padding: 9px 14px; font-size: 0.88rem; cursor: pointer;
  }
  .progress-wrap { flex: 1; min-width: 220px; }
  .progress-bar { height: 10px; background: var(--input); border-radius: 99px; overflow: hidden; margin-top: 5px; }
  .progress-fill { height: 100%; width: 0%; background: var(--accent); transition: width .2s; }
  .status { font-size: 0.86rem; color: var(--muted); }
  .downloads { display: flex; flex-wrap: wrap; gap: 8px; margin-top: 12px; }
  .dl-btn {
    display: inline-block; text-decoration: none;
    background: rgba(70,195,123,0.16); color: var(--ok);
    border: 1px solid rgba(70,195,123,0.45);
    padding: 7px 14px; border-radius: 6px; font-size: 0.88rem; font-weight: 500;
  }
  .dl-btn:hover { background: rgba(70,195,123,0.26); }
  pre.log {
    background: #121418; border: 1px solid var(--border); border-radius: 8px;
    padding: 12px; margin: 12px 0 0; max-height: 240px; overflow: auto;
    font-family: ui-monospace, SFMono-Regular, Menlo, Consolas, monospace;
    font-size: 0.82rem; color: #c8d2e0; white-space: pre-wrap;
  }
</style>
</head>
<body>
<div class="wrap">
  <header>
    <div>
      <h1>PDF to Kindle</h1>
      <div class="sub">Converta PDFs pesados em EPUB refluível e/ou PDF sob medida para a tela do Kindle</div>
    </div>
    <span class="badge">Linux / Windows / macOS</span>
  </header>

  <div class="card">
    <div id="dropzone" class="dropzone">
      <div>Arraste e solte um ou mais arquivos <strong>.PDF</strong> aqui, ou clique para selecionar</div>
      <input id="pdfInput" type="file" accept=".pdf,application/pdf" multiple style="display:none"/>
    </div>
    <div id="fileList" class="file-list"></div>
  </div>

  <div class="card">
    <div class="grid">
      <label class="field">Formato de saída
        <select id="format">
          <option value="both" selected>Ambos (EPUB + PDF Kindle)</option>
          <option value="epub">Somente EPUB (Send to Kindle)</option>
          <option value="pdf">Somente PDF Kindle (USB)</option>
        </select>
      </label>
      <label class="field">Modo de leitura
        <select id="mode">
          <option value="auto" selected>Automático (detecta texto ou escaneado)</option>
          <option value="text">Texto + Ilustrações (refluível)</option>
          <option value="visual">Visual / Escaneado (recorte de margens)</option>
        </select>
      </label>
      <label class="field">Capa do livro
        <select id="coverMode">
          <option value="auto" selected>Automática (pág. 1 ou gerar capa)</option>
          <option value="generate">Sempre gerar capa estilizada</option>
          <option value="custom">Imagem personalizada...</option>
          <option value="none">Sem capa</option>
        </select>
      </label>
      <label class="field">Tamanho da fonte (PDF Kindle)
        <select id="fontSize">
          <option value="9.5">Pequena (9.5 pt)</option>
          <option value="10.2" selected>Padrão Kindle (10.2 pt)</option>
          <option value="11.5">Grande (11.5 pt)</option>
          <option value="12.8">Extra grande (12.8 pt)</option>
        </select>
      </label>
      <label class="field" id="customCoverWrap" style="display:none">Arquivo de capa (JPG/PNG)
        <input id="customCover" type="file" accept=".jpg,.jpeg,.png,image/*"/>
      </label>
      <label class="field">Qualidade JPEG (55–96%)
        <input id="quality" type="number" min="55" max="96" value="86"/>
      </label>
      <label class="field">Título (opcional — apenas para 1 arquivo)
        <input id="title" type="text" placeholder="Detectar automaticamente"/>
      </label>
      <label class="field">Autor (opcional — apenas para 1 arquivo)
        <input id="author" type="text" placeholder="Detectar automaticamente"/>
      </label>
      <label class="field" style="grid-column: 1 / -1">Pasta de saída no computador (opcional — padrão: ~/Downloads/PDF to Kindle)
        <input id="outputDir" type="text" placeholder="Deixe vazio para salvar em Downloads/PDF to Kindle e baixar pelo navegador"/>
      </label>
    </div>

    <div class="checks">
      <label><input id="grayscale" type="checkbox"/> Converter imagens para P&amp;B com contraste e-ink</label>
      <label><input id="removeBlank" type="checkbox" checked/> Remover páginas em branco</label>
      <label><input id="autoCrop" type="checkbox" checked/> Recortar margens brancas (modo visual)</label>
    </div>
  </div>

  <div class="card">
    <div class="actions">
      <button id="convertBtn" class="primary">Converter para Kindle</button>
      <button id="clearBtn" class="ghost">Limpar lista</button>
      <div class="progress-wrap">
        <div id="statusText" class="status">Pronto. Adicione um ou mais PDFs acima.</div>
        <div class="progress-bar"><div id="progressFill" class="progress-fill"></div></div>
      </div>
    </div>
    <div id="downloads" class="downloads"></div>
    <pre id="logBox" class="log"></pre>
  </div>
</div>

<script>
const files = [];
const dz = document.getElementById('dropzone');
const pdfInput = document.getElementById('pdfInput');
const fileList = document.getElementById('fileList');
const coverMode = document.getElementById('coverMode');
const customCoverWrap = document.getElementById('customCoverWrap');
const convertBtn = document.getElementById('convertBtn');
const clearBtn = document.getElementById('clearBtn');
const statusText = document.getElementById('statusText');
const progressFill = document.getElementById('progressFill');
const logBox = document.getElementById('logBox');
const downloads = document.getElementById('downloads');

coverMode.addEventListener('change', () => {
  customCoverWrap.style.display = coverMode.value === 'custom' ? 'flex' : 'none';
});

dz.addEventListener('click', () => pdfInput.click());
dz.addEventListener('dragover', e => { e.preventDefault(); dz.classList.add('over'); });
dz.addEventListener('dragleave', () => dz.classList.remove('over'));
dz.addEventListener('drop', e => {
  e.preventDefault(); dz.classList.remove('over');
  addFiles(e.dataTransfer.files);
});
pdfInput.addEventListener('change', () => { addFiles(pdfInput.files); pdfInput.value = ''; });

function addFiles(list) {
  for (const f of list) {
    if (f.name.toLowerCase().endsWith('.pdf') && !files.some(x => x.name === f.name && x.size === f.size)) {
      files.push(f);
    }
  }
  renderFiles();
}
function renderFiles() {
  fileList.innerHTML = '';
  files.forEach((f, idx) => {
    const row = document.createElement('div');
    row.className = 'file-item';
    row.innerHTML = `<span>${f.name} <small style="color:#a4acb8">(${(f.size/1048576).toFixed(2)} MB)</small></span>`;
    const btn = document.createElement('button');
    btn.textContent = '×';
    btn.title = 'Remover';
    btn.onclick = () => { files.splice(idx, 1); renderFiles(); };
    row.appendChild(btn);
    fileList.appendChild(row);
  });
}

clearBtn.onclick = () => { files.length = 0; renderFiles(); downloads.innerHTML = ''; };

convertBtn.onclick = async () => {
  if (!files.length) { alert('Adicione pelo menos um arquivo PDF.'); return; }
  convertBtn.disabled = true;
  downloads.innerHTML = '';
  logBox.textContent = 'Enviando arquivos para processamento local...\n';
  progressFill.style.width = '3%';
  statusText.textContent = 'Iniciando...';

  const fd = new FormData();
  files.forEach(f => fd.append('pdfs', f, f.name));
  fd.append('format', document.getElementById('format').value);
  fd.append('mode', document.getElementById('mode').value);
  fd.append('coverMode', coverMode.value);
  fd.append('fontSize', document.getElementById('fontSize').value);
  fd.append('quality', document.getElementById('quality').value);
  fd.append('title', document.getElementById('title').value);
  fd.append('author', document.getElementById('author').value);
  fd.append('outputDir', document.getElementById('outputDir').value);
  fd.append('grayscale', document.getElementById('grayscale').checked ? '1' : '0');
  fd.append('removeBlank', document.getElementById('removeBlank').checked ? '1' : '0');
  fd.append('autoCrop', document.getElementById('autoCrop').checked ? '1' : '0');
  const cc = document.getElementById('customCover').files[0];
  if (coverMode.value === 'custom' && cc) fd.append('customCover', cc, cc.name);

  try {
    const resp = await fetch('/api/convert', { method: 'POST', body: fd });
    const data = await resp.json();
    if (!resp.ok) throw new Error(data.error || 'Erro ao iniciar conversão');
    pollJob(data.jobId);
  } catch (err) {
    statusText.textContent = 'Erro: ' + err.message;
    logBox.textContent += 'ERRO: ' + err.message + '\n';
    convertBtn.disabled = false;
  }
};

async function pollJob(jobId) {
  try {
    const resp = await fetch('/api/job/' + jobId);
    const job = await resp.json();
    progressFill.style.width = (job.progress || 0) + '%';
    statusText.textContent = job.status || '';
    logBox.textContent = (job.logs || []).join('\n');
    logBox.scrollTop = logBox.scrollHeight;

    if (job.done) {
      convertBtn.disabled = false;
      downloads.innerHTML = '';
      (job.outputs || []).forEach(out => {
        const a = document.createElement('a');
        a.className = 'dl-btn';
        a.href = '/api/download/' + jobId + '/' + encodeURIComponent(out.name);
        a.download = out.name;
        a.textContent = `Baixar ${out.name} (${(out.bytes/1048576).toFixed(2)} MB)`;
        downloads.appendChild(a);
      });
    } else {
      setTimeout(() => pollJob(jobId), 350);
    }
  } catch (err) {
    statusText.textContent = 'Erro de conexão com o servidor local.';
    convertBtn.disabled = false;
  }
}
</script>
</body>
</html>
"""

_JOBS: Dict[str, Dict[str, Any]] = {}
_JOBS_LOCK = threading.Lock()


def _parse_multipart(content_type: str, body: bytes) -> Tuple[Dict[str, str], List[Tuple[str, str, bytes]]]:
    """Stdlib multipart/form-data parser compatible with Python 3.8 through 3.13+."""
    header = f"Content-Type: {content_type}\r\nMIME-Version: 1.0\r\n\r\n".encode("latin1")
    msg = BytesParser(policy=email_default_policy).parsebytes(header + body)
    fields: Dict[str, str] = {}
    files: List[Tuple[str, str, bytes]] = []

    if msg.is_multipart():
        for part in msg.iter_parts():
            cd = part.get("Content-Disposition", "")
            if not cd:
                continue
            name = part.get_param("name", header="content-disposition")
            filename = part.get_filename()
            payload = part.get_payload(decode=True) or b""
            if filename:
                files.append((name or "file", os.path.basename(filename), payload))
            elif name:
                fields[name] = payload.decode("utf-8", errors="replace")
    return fields, files


def _run_job(job_id: str, pdf_paths: List[str], fields: Dict[str, str], custom_cover_path: str, out_dir: str, work_dir: str) -> None:
    def add_log(msg: str) -> None:
        ts = datetime.datetime.now().strftime("%H:%M:%S")
        with _JOBS_LOCK:
            _JOBS[job_id]["logs"].append(f"[{ts}] {msg}")

    def set_progress(pct: int, status: str) -> None:
        with _JOBS_LOCK:
            _JOBS[job_id]["progress"] = pct
            _JOBS[job_id]["status"] = status

    outputs: List[Dict[str, Any]] = []
    ok_count = 0
    single = len(pdf_paths) == 1

    try:
        for idx, pdf_path in enumerate(pdf_paths):
            add_log(f"=== [{idx + 1}/{len(pdf_paths)}] {os.path.basename(pdf_path)} ===")
            opt = ConvertOptions(
                input_pdf_path=pdf_path,
                output_dir=out_dir,
                output_format=fields.get("format", "both"),
                mode=fields.get("mode", "auto"),
                cover_mode=fields.get("coverMode", "auto"),
                custom_cover_path=custom_cover_path,
                grayscale_eink=fields.get("grayscale") == "1",
                jpeg_quality=int(fields.get("quality", "86") or "86"),
                pdf_font_size_pt=float(fields.get("fontSize", "10.2") or "10.2"),
                override_title=fields.get("title", "").strip() if single else "",
                override_author=fields.get("author", "").strip() if single else "",
                remove_blank_pages=fields.get("removeBlank", "1") == "1",
                auto_crop_margins=fields.get("autoCrop", "1") == "1",
            )
            res = convert_pdf(
                opt,
                on_progress=lambda p, m, i=idx: set_progress(
                    int((i * 100 + p) / len(pdf_paths)),
                    f"[{i + 1}/{len(pdf_paths)}] {m}",
                ),
                on_log=add_log,
            )
            if res.success:
                ok_count += 1
                if res.epub_path and os.path.isfile(res.epub_path):
                    outputs.append({"name": os.path.basename(res.epub_path), "path": res.epub_path, "bytes": res.epub_bytes})
                if res.pdf_path and os.path.isfile(res.pdf_path):
                    outputs.append({"name": os.path.basename(res.pdf_path), "path": res.pdf_path, "bytes": res.pdf_bytes})
                add_log(f"Salvo em: {out_dir}")
            else:
                add_log(f"FALHA: {res.error_message}")
    finally:
        shutil.rmtree(work_dir, ignore_errors=True)
        with _JOBS_LOCK:
            _JOBS[job_id]["outputs"] = outputs
            _JOBS[job_id]["progress"] = 100
            _JOBS[job_id]["status"] = f"Finalizado: {ok_count}/{len(pdf_paths)} arquivo(s) convertido(s). Pasta: {out_dir}"
            _JOBS[job_id]["done"] = True


class _Handler(BaseHTTPRequestHandler):
    def log_message(self, fmt: str, *args: Any) -> None:
        return  # Keep terminal output clean

    def _send_json(self, code: int, data: Any) -> None:
        raw = json.dumps(data).encode("utf-8")
        self.send_response(code)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(raw)))
        self.end_headers()
        self.wfile.write(raw)

    def do_GET(self) -> None:
        parsed = urllib.parse.urlparse(self.path)
        if parsed.path in ("/", "/index.html"):
            raw = HTML_PAGE.encode("utf-8")
            self.send_response(200)
            self.send_header("Content-Type", "text/html; charset=utf-8")
            self.send_header("Content-Length", str(len(raw)))
            self.end_headers()
            self.wfile.write(raw)
            return

        if parsed.path.startswith("/api/job/"):
            job_id = parsed.path[len("/api/job/"):]
            with _JOBS_LOCK:
                job = _JOBS.get(job_id)
                if not job:
                    self._send_json(404, {"error": "Job não encontrado"})
                    return
                safe = {
                    "progress": job["progress"],
                    "status": job["status"],
                    "logs": list(job["logs"]),
                    "done": job["done"],
                    "outputs": [{"name": o["name"], "bytes": o["bytes"]} for o in job["outputs"]],
                }
            self._send_json(200, safe)
            return

        if parsed.path.startswith("/api/download/"):
            rest = parsed.path[len("/api/download/"):]
            parts = rest.split("/", 1)
            if len(parts) != 2:
                self.send_error(404)
                return
            job_id, fname = parts[0], urllib.parse.unquote(parts[1])
            target_path = None
            with _JOBS_LOCK:
                job = _JOBS.get(job_id)
                if job:
                    for o in job["outputs"]:
                        if o["name"] == fname:
                            target_path = o["path"]
                            break
            if not target_path or not os.path.isfile(target_path):
                self.send_error(404)
                return
            with open(target_path, "rb") as f:
                data = f.read()
            ctype = "application/epub+zip" if fname.lower().endswith(".epub") else "application/pdf"
            self.send_response(200)
            self.send_header("Content-Type", ctype)
            self.send_header("Content-Disposition", f"attachment; filename*=UTF-8''{urllib.parse.quote(fname)}")
            self.send_header("Content-Length", str(len(data)))
            self.end_headers()
            self.wfile.write(data)
            return

        self.send_error(404)

    def do_POST(self) -> None:
        if self.path != "/api/convert":
            self.send_error(404)
            return

        length = int(self.headers.get("Content-Length", "0") or "0")
        ctype = self.headers.get("Content-Type", "")
        body = self.rfile.read(length)
        fields, files = _parse_multipart(ctype, body)

        work_dir = tempfile.mkdtemp(prefix="pdf_to_kindle_ui_")
        pdf_paths: List[str] = []
        custom_cover_path = ""

        for field_name, fname, data in files:
            safe_name = os.path.basename(fname) or "arquivo.pdf"
            dest = os.path.join(work_dir, safe_name)
            with open(dest, "wb") as f:
                f.write(data)
            if field_name == "customCover":
                custom_cover_path = dest
            elif safe_name.lower().endswith(".pdf"):
                pdf_paths.append(dest)

        if not pdf_paths:
            shutil.rmtree(work_dir, ignore_errors=True)
            self._send_json(400, {"error": "Nenhum arquivo PDF recebido."})
            return

        out_dir = fields.get("outputDir", "").strip()
        if not out_dir:
            out_dir = os.path.join(os.path.expanduser("~"), "Downloads", "PDF to Kindle")
        out_dir = os.path.expanduser(out_dir)
        os.makedirs(out_dir, exist_ok=True)

        job_id = uuid.uuid4().hex[:12]
        with _JOBS_LOCK:
            _JOBS[job_id] = {"progress": 0, "status": "Iniciando...", "logs": [], "done": False, "outputs": []}

        t = threading.Thread(target=_run_job, args=(job_id, pdf_paths, fields, custom_cover_path, out_dir, work_dir), daemon=True)
        t.start()
        self._send_json(200, {"jobId": job_id})


def run_web_ui(host: str = "127.0.0.1", port: int = 0, open_browser: bool = True) -> None:
    server = ThreadingHTTPServer((host, port), _Handler)
    actual_port = server.server_address[1]
    url = f"http://{host}:{actual_port}/"
    print(f"PDF to Kindle rodando em: {url}")
    print("Pressione Ctrl+C para encerrar.")
    if open_browser:
        threading.Timer(0.4, lambda: webbrowser.open(url)).start()
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        print("\nEncerrando servidor...")
    finally:
        server.server_close()
