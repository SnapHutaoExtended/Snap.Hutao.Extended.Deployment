import hashlib
import json
import tempfile
import threading
import unittest
from http.client import HTTPConnection
from pathlib import Path

from dev_assets import Mirror, debug_client, local, public_key


class LocalDownload(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        root = Path(folder.name)
        self.path = root / "static/zip/Avatar.zip"
        self.path.parent.mkdir(parents=True)
        self.path.write_bytes(b"0123456789")
        digest = hashlib.sha256(self.path.read_bytes()).hexdigest()
        self.tag = f'"{digest}"'
        (root / "catalog.json").write_text(json.dumps({"static/zip/Avatar.zip": digest}), encoding="utf-8")
        server = Mirror(("127.0.0.1", 0), root)
        self.addCleanup(server.server_close)
        thread = threading.Thread(target=server.serve_forever, args=(0.02,), daemon=True)
        thread.start()
        self.addCleanup(server.shutdown)
        self.client = HTTPConnection(*server.server_address, timeout=5)
        self.addCleanup(self.client.close)

    def get(self, status, method="GET", key="/static/zip/Avatar.zip", **headers):
        self.client.request(method, key, headers=headers)
        reply = self.client.getresponse()
        data = reply.read()
        self.assertEqual(reply.status, status)
        return reply, data

    def test_resume_and_file_changes(self):
        reply, data = self.get(200, "HEAD")
        self.assertEqual(data, b"")
        self.assertEqual(reply.getheader("Content-Type"), "application/zip")
        self.assertEqual(reply.getheader("ETag"), self.tag)
        self.assertEqual(reply.getheader("Content-Length"), "10")
        self.get(304, **{"If-None-Match": self.tag})
        reply, data = self.get(206, Range="bytes=3-", **{"If-Range": self.tag})
        self.assertEqual((data, reply.getheader("Content-Range")), (b"3456789", "bytes 3-9/10"))
        self.assertEqual(self.get(206, Range="bytes=-2")[1], b"89")
        self.assertEqual(self.get(206, Range="bytes=1-3")[1], b"123")
        self.assertEqual(self.get(200, Range="bytes=5-", **{"If-Range": '"old"'})[1], b"0123456789")
        for value in ("bytes=12-", "bytes=0-1,4-5", "bytes=4-2", "bytes=-0"):
            self.get(416, Range=value)
        self.path.write_bytes(b"unverified!")
        self.get(503)

    def test_local_opt_in_respects_existing_preferences(self):
        with tempfile.TemporaryDirectory() as appdata:
            marker = Path(appdata) / "Snap.Hutao.Extended.Dev" / "assets.origin"
            origin = "http://127.0.0.1:8080"
            with debug_client(origin, appdata):
                self.assertEqual(marker.read_text().strip(), origin)
                with self.assertRaises(FileExistsError):
                    with debug_client(origin, appdata):
                        self.fail("Overwrote existing setting")
            self.assertFalse(marker.exists())
            with debug_client(origin, appdata):
                marker.write_text("changed", encoding="ascii")
            self.assertEqual(marker.read_text(), "changed")

    def test_no_unlisted_paths(self):
        for key in ("/", "/catalog.json", "/static/zip/Avatar.zip?query", "/static/zip/other.zip", "/../catalog.json", "/%2e%2e/catalog.json"):
            self.get(404, key=key)
        for key in ("static/raw/a/../b.png", "_assets/.hidden.exe", "data/userdata.db", "static/raw/test.json"):
            self.assertFalse(public_key(key))
        for address in ("0.0.0.0", "172.32.0.1", "1.1.1.1", "169.254.169.254"):
            self.assertFalse(local(address))
        for address in ("127.0.0.1", "10.1.2.3", "192.168.50.42", "172.16.0.2"):
            self.assertTrue(local(address))


if __name__ == "__main__":
    unittest.main()
