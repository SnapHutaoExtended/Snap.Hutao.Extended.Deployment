"""Build only public release metadata. Upload versioned binaries first, mutable manifests last."""
import argparse
import hashlib
import json
import re
import xml.etree.ElementTree as ET
from datetime import datetime, timezone
from pathlib import Path

STATIC = "https://static-hutao.dakang233.com"
ASSET = STATIC + "/_assets/"
GIT = "https://github.com/SnapHutaoExtended/Snap.Metadata"
PUBLISHER = "CN=SnapHutaoExtended, OU=SnapHutaoExtended Windows, O=Dakang233"
DEPENDENCY = "Microsoft.VCLibs.x64.14.00.Desktop.appx"


def write_response(folder, key, data):
    target = folder / key
    target.parent.mkdir(parents=True, exist_ok=True)
    response = dict(data=data, retcode=0, code=0, message="OK")
    target.write_text(json.dumps(response, ensure_ascii=False, separators=(",", ":")) + "\n", encoding="utf-8")


def publish_feed(folder, binary, version, label, filename):
    with binary.open("rb") as file:
        checksum = hashlib.file_digest(file, "sha256").hexdigest().upper()
    url = ASSET + binary.name
    created = datetime.fromtimestamp(binary.stat().st_mtime, timezone.utc).isoformat()
    data = dict(version=version, validation=checksum, sha256=checksum, cache_time=created,
                file_name=binary.name, urls=[url], mirrors=[dict(url=url, mirror_type="direct", mirror_name=label)])
    write_response(folder, "patch/" + filename + ".json", data)


def first_run_sizes(guide, archives):
    """This deployment has one recovered archive per category for every quality option."""
    source = guide.read_text(encoding="utf-8-sig")
    section = source.partition("LatestResourceVersionMap = new()")[2].partition("};")[0]
    entries = re.findall(r'\{ "([A-Za-z]+)", ([1-9]\d*) \}', section)
    names = {key for key, _ in entries}
    if not names or len(entries) != len(names):
        raise ValueError("No unambiguous active first-run categories")
    sizes = [(archives / f"{name}.zip").stat().st_size for name in names]
    if not all(sizes):
        raise ValueError("Empty archive")
    total = sum(sizes)
    return dict.fromkeys(("original_full", "original_minimum", "tiny_full", "tiny_minimum"), total)


def prepare(args):
    release = args.release
    out = args.output
    descriptor = release / "Snap.Hutao.Extended.appinstaller"
    root = ET.parse(descriptor).getroot()
    packages = root.findall("{*}MainPackage")
    dependencies = root.findall("{*}Dependencies/{*}Package")
    if len(packages) != 1 or len(dependencies) != 1:
        raise ValueError("Expected one application and one VCLibs dependency")
    version = root.attrib["Version"]
    msix = release / f"Snap.Hutao.Extended_{version}_x64.msix"
    package = packages[0]
    if (not re.fullmatch(r"\d+\.\d+\.\d+\.\d+", version)
            or package.attrib.get("Name") != "Snap.Hutao.Extended"
            or package.attrib.get("Version") != version
            or package.attrib.get("ProcessorArchitecture") != "x64"
            or package.attrib.get("Publisher") != PUBLISHER
            or root.attrib["Uri"] != ASSET + descriptor.name
            or package.attrib["Uri"] != ASSET + msix.name
            or dependencies[0].attrib["Uri"] != ASSET + DEPENDENCY):
        raise ValueError("Unexpected package identity, version or download host")
    installer, = release.glob("Snap.Hutao.Extended.Deployment_*_x64.exe")
    match = re.fullmatch(r"Snap\.Hutao\.Extended\.Deployment_(\d+\.\d+\.\d+)_x64\.exe", installer.name)
    if match is None:
        raise ValueError(installer.name)
    publish_feed(out, installer, match[1], "SnapHutaoExtended", "installer")
    publish_feed(out, msix, version, "SnapHutaoExtended", "hutao")
    assets = out / "_assets"
    assets.mkdir(exist_ok=True)
    (assets / descriptor.name).write_bytes(descriptor.read_bytes())

    if args.legacy:
        old = args.legacy
        descriptor = old / "Snap.Furina.Client.appinstaller"
        (assets / descriptor.name).write_bytes(descriptor.read_bytes().replace(
            b"https://hutao.dakang233.com/_assets/", ASSET.encode()))
        publish_feed(out, old / "published/Snap.Furina.Client_2.1.0.0_x64.msix", "2.1.0.0", "FurinaChronicle", "furina")
        publish_feed(out, old / "published/Snap.Furina.Deployment_1.0.2_x64.exe", "1.0.2", "FurinaChronicle", "furina-installer")

    if args.guide or args.archives:
        if not args.guide or not args.archives:
            raise ValueError("Specify both --guide and --archives")
        sizes = first_run_sizes(args.guide, args.archives)
        write_response(out, "static/size", sizes)
        (out / "static/size.json").write_text(json.dumps(sizes), encoding="utf-8")

    write_response(out, "git-repository/all.json", [
        dict(Id=1, name="Snap.Metadata", friendly_name="Snap.Hutao.Extended",
             https_url=GIT + ".git", web_url=GIT, type="Public")
    ])


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--release", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--legacy", type=Path)
    parser.add_argument("--guide", type=Path)
    parser.add_argument("--archives", type=Path)
    prepare(parser.parse_args())
