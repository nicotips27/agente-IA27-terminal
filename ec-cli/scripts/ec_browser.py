#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""EC CLI - Driver de navegador controlado para la herramienta browser.

Lee un archivo JSON con la accion y la ejecuta sobre una sola sesion de
navegador (Brave por defecto, con fallback a Edge/Chrome/Chromium) mediante
Playwright. La sesion se mantiene viva entre llamadas gracias a un daemon
local en 127.0.0.1, asi navigate -> content -> click comparten pagina.
"""

import argparse
import hmac
import json
import os
import socket
import subprocess
import sys
import time
import uuid
from pathlib import Path

try:
    sys.stdout.reconfigure(encoding="utf-8")
    sys.stderr.reconfigure(encoding="utf-8")
except Exception:
    pass

PROTOCOL_VERSION = 2
DEFAULT_TIMEOUT_SEC = 30
CONNECT_TIMEOUT_SEC = 3
DAEMON_START_TIMEOUT_SEC = 20
MAX_CONTENT_CHARS = 20000
MAX_RESPONSE_BYTES = 2 * 1024 * 1024
VALID_ACTIONS = ("navigate", "back", "forward", "reload", "title", "content", "click", "type", "close")

ROOT = Path(__file__).resolve().parent.parent
STATE_DIR = ROOT / "data" / "browser"
STATE_PATH = STATE_DIR / "session.json"
LOCK_PATH = STATE_DIR / "daemon.lock"
LOG_PATH = STATE_DIR / "daemon.log"


def emit(payload):
    print(json.dumps(payload, ensure_ascii=False), flush=True)


def fail(action, message, code=1):
    emit({"status": "error", "action": action, "message": message})
    sys.exit(code)


def page_text(page):
    try:
        text = page.inner_text("body") or ""
    except Exception:
        text = ""
    text = str(text).strip()
    if len(text) > MAX_CONTENT_CHARS:
        text = text[:MAX_CONTENT_CHARS] + "\n...[CONTENIDO TRUNCADO]"
    return text


def find_browser_executable():
    """Devuelve el exe a usar. Brave tiene prioridad; '' usa Chromium de Playwright."""
    override = os.environ.get("EC_BROWSER_EXECUTABLE", "").strip()
    if override:
        path = Path(override).expanduser()
        if not path.is_file():
            raise RuntimeError("EC_BROWSER_EXECUTABLE no apunta a un archivo: %s" % override)
        return str(path)

    program_files = os.environ.get("ProgramFiles", r"C:\Program Files")
    program_files_x86 = os.environ.get("ProgramFiles(x86)", r"C:\Program Files (x86)")
    local_app_data = os.environ.get("LOCALAPPDATA", "")

    brave = "BraveSoftware\\Brave-Browser\\Application\\brave.exe"
    edge = "Microsoft\\Edge\\Application\\msedge.exe"
    chrome = "Google\\Chrome\\Application\\chrome.exe"

    candidates = [
        Path(program_files) / brave,
        Path(program_files_x86) / brave,
        (Path(local_app_data) / brave) if local_app_data else None,
        Path(program_files) / edge,
        Path(program_files_x86) / edge,
        (Path(local_app_data) / edge) if local_app_data else None,
        Path(program_files) / chrome,
        Path(program_files_x86) / chrome,
        (Path(local_app_data) / chrome) if local_app_data else None,
    ]
    for candidate in candidates:
        if candidate and candidate.is_file():
            return str(candidate)
    return ""


def read_state():
    try:
        data = json.loads(STATE_PATH.read_text(encoding="utf-8"))
        if int(data.get("version") or 0) != PROTOCOL_VERSION:
            return None
        port = int(data["port"])
        token = str(data["token"])
        if port <= 0 or not token:
            return None
        return (port, token)
    except Exception:
        return None


def recv_json_line(sock, timeout_sec=CONNECT_TIMEOUT_SEC):
    sock.settimeout(timeout_sec)
    buffer = b""
    while b"\n" not in buffer:
        chunk = sock.recv(65536)
        if not chunk:
            break
        buffer += chunk
        if len(buffer) > MAX_RESPONSE_BYTES:
            raise RuntimeError("La respuesta del navegador es demasiado grande.")
    line = buffer.split(b"\n", 1)[0]
    if not line.strip():
        raise RuntimeError("El daemon del navegador respondio vacio.")
    return json.loads(line.decode("utf-8"))


def ping(port, token):
    try:
        with socket.create_connection(("127.0.0.1", port), CONNECT_TIMEOUT_SEC) as sock:
            sock.sendall((json.dumps({"token": token, "action": "_ping"}) + "\n").encode("utf-8"))
            answer = recv_json_line(sock)
            return answer.get("status") == "pong"
    except Exception:
        return False


def spawn_daemon(headless):
    STATE_DIR.mkdir(parents=True, exist_ok=True)
    flags = getattr(subprocess, "DETACHED_PROCESS", 0) | getattr(subprocess, "CREATE_NEW_PROCESS_GROUP", 0)
    log = open(LOG_PATH, "a", encoding="utf-8")
    try:
        subprocess.Popen(
            [sys.executable, str(Path(__file__).resolve()), "--daemon",
             "--headless", "true" if headless else "false"],
            stdin=subprocess.DEVNULL,
            stdout=log,
            stderr=subprocess.STDOUT,
            creationflags=flags,
            close_fds=True,
        )
    finally:
        log.close()


def ensure_daemon(headless):
    state = read_state()
    if state and ping(*state):
        return state

    spawn_daemon(headless)
    deadline = time.monotonic() + DAEMON_START_TIMEOUT_SEC
    while time.monotonic() < deadline:
        state = read_state()
        if state and ping(*state):
            return state
        time.sleep(0.2)

    detail = ""
    try:
        detail = LOG_PATH.read_text(encoding="utf-8")[-1200:]
    except Exception:
        pass
    raise RuntimeError(("No se pudo iniciar el daemon del navegador. %s" % detail).strip())


def send_request(state, request):
    port, _ = state
    with socket.create_connection(("127.0.0.1", port), CONNECT_TIMEOUT_SEC) as sock:
        sock.settimeout(max(CONNECT_TIMEOUT_SEC, int(request.get("timeoutSec") or DEFAULT_TIMEOUT_SEC) + 5))
        sock.sendall((json.dumps(request, ensure_ascii=False) + "\n").encode("utf-8"))
        return recv_json_line(sock, max(CONNECT_TIMEOUT_SEC, int(request.get("timeoutSec") or DEFAULT_TIMEOUT_SEC) + 5))


class BrowserSession:
    """Mantiene un unico Playwright/browser/page para toda la sesion del daemon."""

    def __init__(self, executable, headless):
        self.executable = executable
        self.headless = headless
        self.pw = None
        self.browser = None
        self.context = None
        self.page = None

    def ensure_page(self):
        if self.page is not None and not self.page.is_closed():
            return self.page
        self.close_browser()

        from playwright.sync_api import sync_playwright

        self.pw = sync_playwright().start()
        options = {
            "headless": self.headless,
            "args": ["--no-first-run", "--no-default-browser-check"],
        }
        if self.executable:
            options["executable_path"] = self.executable
        self.browser = self.pw.chromium.launch(**options)
        self.context = self.browser.new_context()
        self.page = self.context.new_page()
        return self.page

    def close_browser(self):
        for resource in (self.page, self.context, self.browser):
            try:
                if resource is not None:
                    resource.close()
            except Exception:
                pass
        if self.pw is not None:
            try:
                self.pw.stop()
            except Exception:
                pass
        self.pw = None
        self.browser = None
        self.context = None
        self.page = None

    def execute(self, request):
        action = str(request.get("action") or "").strip().lower()
        if action == "_ping":
            return {"status": "pong"}
        if action == "close":
            self.close_browser()
            return {"status": "ok", "action": "close", "message": "Navegador cerrado."}

        timeout_ms = int(request.get("timeoutSec") or DEFAULT_TIMEOUT_SEC) * 1000
        page = self.ensure_page()

        if action == "navigate":
            url = str(request.get("url") or "").strip()
            if not url:
                return {"status": "error", "action": action, "message": "Navegar requiere la URL."}
            page.goto(url, timeout=timeout_ms, wait_until="domcontentloaded")
            return {"status": "ok", "action": action, "url": page.url,
                    "title": page.title(), "content": page_text(page)}

        if action == "back":
            page.go_back(wait_until="domcontentloaded", timeout=timeout_ms)
            return {"status": "ok", "action": action, "url": page.url, "title": page.title()}

        if action == "forward":
            page.go_forward(wait_until="domcontentloaded", timeout=timeout_ms)
            return {"status": "ok", "action": action, "url": page.url, "title": page.title()}

        if action == "reload":
            page.reload(wait_until="domcontentloaded", timeout=timeout_ms)
            return {"status": "ok", "action": action, "url": page.url, "title": page.title()}

        if action == "title":
            return {"status": "ok", "action": action, "url": page.url, "title": page.title()}

        if action == "content":
            text = page_text(page)
            return {"status": "ok", "action": action, "url": page.url,
                    "title": page.title(), "content": text, "chars": len(text)}

        if action == "click":
            selector = str(request.get("selector") or "").strip()
            if not selector:
                return {"status": "error", "action": action, "message": "Clickear requiere el selector."}
            page.click(selector, timeout=timeout_ms)
            return {"status": "ok", "action": action, "url": page.url, "title": page.title()}

        if action == "type":
            selector = str(request.get("selector") or "").strip()
            value = str(request.get("text") or "")
            if not selector:
                return {"status": "error", "action": action, "message": "Escribir requiere el selector."}
            page.fill(selector, value, timeout=timeout_ms)
            return {"status": "ok", "action": action, "url": page.url, "title": page.title()}

        return {"status": "error", "action": action, "message": "Accion sin implementacion: %s" % action}


def write_state(port, token):
    STATE_DIR.mkdir(parents=True, exist_ok=True)
    tmp = STATE_PATH.with_name(STATE_PATH.name + ".tmp")
    tmp.write_text(json.dumps({"version": PROTOCOL_VERSION, "port": port,
                               "token": token, "pid": os.getpid()}), encoding="utf-8")
    os.replace(str(tmp), str(STATE_PATH))


def acquire_lock():
    STATE_DIR.mkdir(parents=True, exist_ok=True)
    try:
        return os.open(str(LOCK_PATH), os.O_CREAT | os.O_EXCL | os.O_WRONLY)
    except FileExistsError:
        state = read_state()
        if state and ping(*state):
            return None
        try:
            os.unlink(str(LOCK_PATH))
        except OSError:
            return None
        try:
            return os.open(str(LOCK_PATH), os.O_CREAT | os.O_EXCL | os.O_WRONLY)
        except FileExistsError:
            return None


def run_daemon(headless):
    lock_fd = acquire_lock()
    if lock_fd is None:
        return 0
    os.write(lock_fd, str(os.getpid()).encode("ascii"))

    server = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
    server.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
    server.bind(("127.0.0.1", 0))
    server.listen(8)
    port = server.getsockname()[1]
    token = uuid.uuid4().hex
    write_state(port, token)

    session = BrowserSession(find_browser_executable(), headless)
    try:
        while True:
            conn, _ = server.accept()
            action = ""
            shutdown = False
            try:
                request = recv_json_line(conn, CONNECT_TIMEOUT_SEC)
                action = str(request.get("action") or "")
                if not hmac.compare_digest(str(request.get("token") or ""), token):
                    answer = {"status": "error", "action": action, "message": "Token del daemon invalido."}
                elif action == "_ping":
                    answer = {"status": "pong"}
                elif action == "_shutdown":
                    answer = {"status": "ok", "action": "_shutdown"}
                    shutdown = True
                else:
                    answer = session.execute(request)
            except Exception as exc:
                answer = {"status": "error", "action": action, "message": str(exc)}
            try:
                conn.sendall((json.dumps(answer, ensure_ascii=False) + "\n").encode("utf-8"))
            except Exception:
                pass
            finally:
                conn.close()
            if shutdown:
                break
    finally:
        try:
            server.close()
        except Exception:
            pass
        session.close_browser()
        state = read_state()
        if state and state[1] == token:
            try:
                STATE_PATH.unlink()
            except OSError:
                pass
        try:
            os.close(lock_fd)
        except OSError:
            pass
        try:
            os.unlink(str(LOCK_PATH))
        except OSError:
            pass
    return 0


def validate_request(payload, action):
    if action == "navigate" and not str(payload.get("url") or "").strip():
        fail(action, "Navegar requiere la URL.")
    if action in ("click", "type") and not str(payload.get("selector") or "").strip():
        fail(action, "Se requiere el selector para %s." % action)
    if action == "type" and not str(payload.get("text") or ""):
        fail(action, "Escribir requiere el texto.")


def main(argv=None):
    parser = argparse.ArgumentParser(description="Driver de navegador para EC CLI")
    parser.add_argument("--file", help="Ruta al JSON con la accion")
    parser.add_argument("--headless", default="false")
    parser.add_argument("--daemon", action="store_true", help=argparse.SUPPRESS)
    parser.add_argument("--stop", action="store_true", help="Detiene el daemon del navegador")
    ns = parser.parse_args(argv)
    headless = str(ns.headless).strip().lower() in ("1", "true", "yes")

    if ns.daemon:
        return run_daemon(headless)

    if ns.stop:
        state = read_state()
        answer = {"status": "ok", "action": "_stop", "message": "Daemon detenido."}
        if state:
            try:
                reply = send_request(state, {"token": state[1], "action": "_shutdown", "timeoutSec": 5})
                answer["daemon"] = reply.get("status")
                if reply.get("status") != "ok":
                    answer = {"status": "error", "action": "_stop", "message": str(reply.get("message"))}
            except Exception as exc:
                answer = {"status": "error", "action": "_stop", "message": str(exc)}
        emit(answer)
        return 0 if answer.get("status") == "ok" else 1

    if not ns.file:
        fail("", "Falta el parametro --file.")

    try:
        payload = json.loads(Path(ns.file).read_text(encoding="utf-8-sig"))
    except Exception as exc:
        fail("", "No se pudo leer el archivo de argumentos: %s" % exc)

    action = str(payload.get("action") or "").strip().lower()
    if action not in VALID_ACTIONS:
        fail(action, "Accion no permitida: %s" % action)
    validate_request(payload, action)

    try:
        timeout_sec = int(payload.get("timeoutSec") or DEFAULT_TIMEOUT_SEC)
    except (TypeError, ValueError):
        timeout_sec = DEFAULT_TIMEOUT_SEC
    timeout_sec = max(1, min(timeout_sec, 300))

    request = {
        "token": "",
        "action": action,
        "url": str(payload.get("url") or ""),
        "selector": str(payload.get("selector") or ""),
        "text": str(payload.get("text") or ""),
        "timeoutSec": timeout_sec,
    }
    try:
        state = ensure_daemon(headless)
        request["token"] = state[1]
        answer = send_request(state, request)
    except Exception as exc:
        fail(action, "Fallo en el navegador: %s" % exc)

    emit(answer)
    return 0 if answer.get("status") == "ok" else 1


if __name__ == "__main__":
    sys.exit(main())
