"""Serve only a pre-verified public asset catalog to Debug clients on a trusted LAN."""
import argparse
import hashlib
import ipaddress
import json
import os
import re
from contextlib import contextmanager
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path

NETWORKS = tuple(map(ipaddress.ip_network, ("127.0.0.0/8", "10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16")))
TYPES = {
    "": "application/json",
    ".json": "application/json",
    ".png": "image/png",
    ".zip": "application/zip",
    ".hutaobin": "application/octet-stream",
    ".appinstaller": "application/appinstaller",
    ".appx": "application/appx",
    ".msix": "application/msix",
    ".exe": "application/octet-stream",
}
FIXED = {"patch/hutao.json", "patch/installer.json", "git-repository/all.json", "static/size", "static/size.json"}


def local(address):
    return any(ipaddress.ip_address(address) in network for network in NETWORKS)


def public_key(key):
    if key in FIXED:
        return True
    if not re.fullmatch(r"[A-Za-z0-9_./-]+", key) or any(
        not part or part.startswith(".") or part.endswith(".") for part in key.split("/")
    ):
        return False
    return (
        key.startswith("static/raw/") and key.endswith(".png")
        or key.startswith("static/zip/") and key.endswith(".zip")
        or key.startswith("static/metadata/") and key.endswith((".hutaobin", ".json"))
        or key.startswith("_assets/") and key.count("/") == 1 and key.endswith((".msix", ".exe", ".appx", ".appinstaller"))
    )


def byte_range(value, size):
    match = re.fullmatch(r"bytes=(\d{0,20})-(\d{0,20})", value)
    if not match or not any(match.groups()):
        raise ValueError
    left, right = match.groups()
    first = int(left) if left else max(size - int(right), 0)
    last = min(int(right), size - 1) if left and right else size - 1
    if first > last:
        raise ValueError
    return first, last


class Mirror(ThreadingHTTPServer):
    request_queue_size = 64

    def __init__(self, address, root):
        if not local(address[0]):
            raise ValueError("Bind to a private or loopback IPv4 address.")
        self.root = Path(root).resolve(strict=True)
        self.catalog = json.loads((self.root / "catalog.json").read_bytes())
        if not isinstance(self.catalog, dict) or not self.catalog or not all(
            public_key(key) and re.fullmatch("[a-fA-F0-9]{64}", sha) for key, sha in self.catalog.items()
        ):
            raise ValueError("Expected public keys and SHA-256 digests in catalog.json")
        self.verified = {}
        super().__init__(address, Asset)

    def verify_request(self, request, client_address):
        return local(client_address[0])

    def open_asset(self, key):
        path = self.root / key
        if path.resolve(strict=True) != path or not path.is_file():
            raise FileNotFoundError
        stream = path.open("rb")
        try:
            info = os.fstat(stream.fileno())
            stamp = (info.st_ino, info.st_size, info.st_mtime_ns)
            if self.verified.get(key) != stamp:
                if hashlib.file_digest(stream, "sha256").hexdigest() != self.catalog[key].lower():
                    raise ValueError("Unverified asset")
                self.verified[key] = stamp
                stream.seek(0)
            return stream, info.st_size
        except BaseException:
            stream.close()
            raise


class Asset(BaseHTTPRequestHandler):
    protocol_version = "HTTP/1.1"
    timeout = 20

    def log_message(self, *args):
        # No request headers, query strings or addresses in the log.
        pass

    def do_GET(self):
        self.serve_asset(True)

    def do_HEAD(self):
        self.serve_asset(False)

    def serve_asset(self, send_body):
        key = self.path[1:]
        if not self.path.startswith("/") or key not in self.server.catalog:
            self.send_error(404)
            return
        try:
            stream, size = self.server.open_asset(key)
        except OSError:
            self.send_error(404)
            return
        except ValueError:
            self.send_error(503)
            return

        with stream:
            etag = '"' + self.server.catalog[key].lower() + '"'
            if self.headers.get("If-None-Match") in (etag, "*"):
                self.send_response(304)
                self.send_header("ETag", etag)
                self.end_headers()
                return
            first, last, status = 0, size - 1, 200
            if send_body and "Range" in self.headers and self.headers.get("If-Range", etag) == etag:
                try:
                    first, last = byte_range(self.headers["Range"], size)
                except ValueError:
                    self.send_response(416)
                    self.send_header("Content-Range", f"bytes */{size}")
                    self.send_header("Content-Length", "0")
                    self.end_headers()
                    return
                status = 206
            count = last - first + 1
            self.send_response(status)
            if status == 206:
                self.send_header("Content-Range", f"bytes {first}-{last}/{size}")
            self.send_header("Content-Type", TYPES[Path(key).suffix])
            self.send_header("Content-Length", str(count))
            self.send_header("ETag", etag)
            self.send_header("Accept-Ranges", "bytes")
            self.send_header("Cache-Control", "no-cache")
            self.end_headers()
            print(f"{self.command} {status} {key} {count if send_body else 0}", flush=True)
            if send_body:
                stream.seek(first)
                try:
                    while count:
                        block = stream.read(min(count, 256 * 1024))
                        if not block:
                            self.close_connection = True
                            break
                        self.wfile.write(block)
                        count -= len(block)
                except ConnectionError:
                    self.close_connection = True


@contextmanager
def debug_client(origin, appdata=None):
    """Opt in on this machine for the lifetime of this process only."""
    if appdata is None:
        yield
        return
    folder = Path(appdata) / "Snap.Hutao.Extended.Dev"
    folder.mkdir(parents=True, exist_ok=True)
    if folder.is_symlink() or getattr(folder, "is_junction", lambda: False)():
        raise ValueError("Unexpected Debug preferences folder")
    marker = folder / "assets.origin"
    data = (origin + "\n").encode("ascii")
    with marker.open("xb") as stream:
        stream.write(data)
    created = marker.stat().st_ino
    try:
        yield
    finally:
        if marker.is_file() and not marker.is_symlink() and marker.stat().st_ino == created and marker.read_bytes() == data:
            marker.unlink()


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", type=Path, required=True)
    parser.add_argument("--bind", default="127.0.0.1")
    parser.add_argument("--port", type=int, default=8080)
    parser.add_argument("--configure-client", action="store_true", help="Temporarily opt local Debug apps into this mirror")
    args = parser.parse_args()
    with Mirror((args.bind, args.port), args.root) as server:
        origin = f"http://{args.bind}:{server.server_port}"
        with debug_client(origin, os.environ["LOCALAPPDATA"] if args.configure_client else None):
            print(f"HUTAO_DEV_ASSET_ORIGIN={origin} ({len(server.catalog)} files)", flush=True)
            try:
                server.serve_forever()
            except KeyboardInterrupt:
                pass
