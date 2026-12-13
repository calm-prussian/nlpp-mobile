"""Serve previewable ROMFS assets locally and reveal them in macOS Finder."""

import argparse
import json
import subprocess
import sys
from http import HTTPStatus
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from threading import BoundedSemaphore
from urllib.parse import unquote, urlsplit

from romfs_audio import SOUND, VOICE_BANK, WAVE_SUFFIXES, decode_audio

ROOT = Path(__file__).resolve().parents[2]
CATALOG = "tools/original-ui-resources"
ROMFS_TREE = "extracted/partition0/romfs"
ROMFS_ROOT = (ROOT / ROMFS_TREE).resolve()
CATALOG_FILES = {
    "index.html", "README.md", "summary.json",
    "layout-material-texture.csv", "layout-texture-tables.json",
    "model-preview.js", "vendor/three/LICENSE", "vendor/three/three.module.min.js",
    "vendor/three/addons/loaders/ColladaLoader.js", "vendor/three/addons/loaders/TGALoader.js",
    "vendor/three/addons/controls/OrbitControls.js",
}
ASSET_SUFFIXES = {".png", ".jpg", ".jpeg", ".bclim", ".texi", ".dae"}
AUDIO_SLOTS = BoundedSemaphore(2)


def asset_file(relative, *, reveal=False):
    path = Path(relative)
    suffixes = ASSET_SUFFIXES
    if reveal and (path == VOICE_BANK or path.is_relative_to(SOUND)):
        suffixes = ASSET_SUFFIXES | WAVE_SUFFIXES | ({".spp"} if path == VOICE_BANK else set())
    if path.is_absolute() or ".." in path.parts or path.suffix.lower() not in suffixes:
        raise ValueError("Expected a relative asset path")
    resolved = (ROMFS_ROOT / path).resolve(strict=True)
    resolved.relative_to(ROMFS_ROOT)
    if not resolved.is_file() or resolved.suffix.lower() not in suffixes:
        raise ValueError("Expected a ROMFS asset")
    return resolved


class CatalogHandler(SimpleHTTPRequestHandler):
    def __init__(self, *args, **kwargs):
        super().__init__(*args, directory=str(ROOT), **kwargs)

    @property
    def host(self):
        return f"127.0.0.1:{self.server.server_port}"

    def send_head(self):
        if self.headers.get("Host") != self.host:
            self.send_error(HTTPStatus.FORBIDDEN)
            return None
        path = unquote(urlsplit(self.path).path)
        if path in {f"/{CATALOG}/{name}" for name in CATALOG_FILES}:
            return super().send_head()
        prefix = f"/{ROMFS_TREE}/"
        if path.startswith(prefix):
            try:
                asset_file(path.removeprefix(prefix))
            except (OSError, ValueError, RuntimeError):
                pass
            else:
                return super().send_head()
        self.send_error(HTTPStatus.NOT_FOUND)
        return None

    def do_POST(self):
        if self.path not in {"/api/reveal", "/api/audio"}:
            self.send_error(HTTPStatus.NOT_FOUND)
            return
        if self.headers.get("Host") != self.host or self.headers.get("Origin") != f"http://{self.host}":
            self.send_error(HTTPStatus.FORBIDDEN)
            return
        if self.headers.get_content_type() != "application/json":
            self.send_error(HTTPStatus.UNSUPPORTED_MEDIA_TYPE)
            return
        try:
            size = int(self.headers.get("Content-Length", "0"))
            if not 0 < size <= 4096:
                raise ValueError("Invalid request size")
            body = json.loads(self.rfile.read(size))
            if not isinstance(body, dict) or not isinstance(body.get("path"), str):
                raise ValueError("Expected an asset path")
            if self.path == "/api/audio":
                self.send_audio(body)
                return
            asset = asset_file(body["path"], reveal=True)
        except FileNotFoundError:
            self.send_error(HTTPStatus.NOT_FOUND)
            return
        except (OSError, ValueError, RuntimeError):
            self.send_error(HTTPStatus.BAD_REQUEST)
            return
        if sys.platform != "darwin":
            self.send_error(HTTPStatus.NOT_IMPLEMENTED)
            return
        try:
            subprocess.run(["/usr/bin/open", "-R", str(asset)], check=True, timeout=5, capture_output=True)
        except (OSError, subprocess.SubprocessError):
            self.send_error(HTTPStatus.INTERNAL_SERVER_ERROR)
            return
        self.send_response(HTTPStatus.NO_CONTENT)
        self.end_headers()

    def send_audio(self, body):
        if not AUDIO_SLOTS.acquire(timeout=3):
            self.send_error(HTTPStatus.SERVICE_UNAVAILABLE)
            return
        try:
            wav = decode_audio(ROMFS_ROOT, body["path"], body.get("voice"))
        except (RuntimeError, subprocess.SubprocessError) as error:
            self.log_error("ROMFS audio decode failed: %s", error)
            self.send_error(HTTPStatus.UNPROCESSABLE_ENTITY)
            return
        finally:
            AUDIO_SLOTS.release()
        self.send_response(HTTPStatus.OK)
        self.send_header("Content-Type", "audio/wav")
        self.send_header("Content-Length", str(len(wav)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        try:
            self.wfile.write(wav)
        except (BrokenPipeError, ConnectionResetError):
            pass


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--no-open", action="store_true", help="Print the URL without opening a browser")
    args = parser.parse_args()
    with ThreadingHTTPServer(("127.0.0.1", 0), CatalogHandler) as server:
        url = f"http://127.0.0.1:{server.server_port}/{CATALOG}/index.html"
        print(url, flush=True)
        if not args.no_open and sys.platform == "darwin":
            subprocess.run(["/usr/bin/open", url], check=True)
        try:
            server.serve_forever()
        except KeyboardInterrupt:
            pass


if __name__ == "__main__":
    main()
