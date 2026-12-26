"""Run with python -m unittest discover -s deploy/cdn."""
import importlib.util
import json
import tempfile
import unittest
from pathlib import Path

module = importlib.util.spec_from_file_location("feeds", Path(__file__).with_name("prepare-feeds.py"))
feeds = importlib.util.module_from_spec(module)
module.loader.exec_module(feeds)


class ResourceManifestTests(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.folder = Path(temporary.name)
        self.guide = self.folder / "StaticResource.cs"
        self.guide.write_text('DefaultResourceVersionMap = new() { { "A", 0 } };\n'
                              'LatestResourceVersionMap = new() { { "A", 4 }, { "B", 0 }, { "C", 2 } };')
        (self.folder / "A.zip").write_bytes(b"123")
        (self.folder / "B.zip").write_bytes(b"not used")
        (self.folder / "C.zip").write_bytes(b"45678")
        (self.folder / "size.json").write_text('{"original_full": 1}')

    def test_actual_sizes_ignore_inactive_categories_and_stale_manifests(self):
        sizes = feeds.first_run_sizes(self.guide, self.folder)
        self.assertEqual(len(sizes), 4)
        self.assertEqual(set(sizes.values()), {8})
        feeds.write_response(self.folder, "static/size", sizes)
        body = json.loads((self.folder / "static/size").read_bytes())
        self.assertEqual(body["data"], sizes)
        self.assertEqual(body["retcode"], 0)

    def test_missing_or_empty_archive_is_not_published(self):
        archive = self.folder / "C.zip"
        archive.write_bytes(b"")
        with self.assertRaises(ValueError):
            feeds.first_run_sizes(self.guide, self.folder)
        archive.unlink()
        with self.assertRaises(FileNotFoundError):
            feeds.first_run_sizes(self.guide, self.folder)

    def test_unrecognized_guide_fails_closed(self):
        self.guide.write_text("unrelated source code")
        with self.assertRaises(ValueError):
            feeds.first_run_sizes(self.guide, self.folder)

    def test_release_mirror_and_hash_are_from_the_final_file(self):
        setup = self.folder / "Snap.Hutao.Extended.Deployment_1.0.5_x64.exe"
        setup.write_bytes(b"abc")
        feeds.publish_feed(self.folder, setup, "1.0.5", "SnapHutaoExtended", "installer")
        payload = json.loads((self.folder / "patch/installer.json").read_bytes())["data"]
        self.assertEqual(payload["urls"], [feeds.ASSET + setup.name])
        self.assertEqual(payload["mirrors"][0]["url"], payload["urls"][0])
        self.assertEqual(payload["sha256"], "BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD")
        self.assertEqual(payload["validation"], payload["sha256"])
