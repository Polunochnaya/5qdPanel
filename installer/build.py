"""Pack a Windows x64 application without network access (Python 3.8+)."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import stat
import struct
import tempfile
import uuid
import zipfile

ROOT = Path(__file__).resolve().parent
RESERVED = re.compile(r"^(CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³])([.]|$)", re.I)


def relative(name):
    if not isinstance(name, str) or not name or len(name) > 220:
        raise ValueError(f"Invalid relative path: {name!r}")
    for part in name.split("/"):
        if (not part or part in (".", "..") or part.endswith((".", " "))
                or RESERVED.match(part) or any(c in '<>:"\\|?*' or ord(c) < 32 for c in part)):
            raise ValueError(f"Invalid Windows filename: {name!r}")
    return name


def check_exe(path):
    with path.open("rb") as stream:
        if stream.read(2) != b"MZ":
            raise ValueError(f"Not a Windows executable: {path}")
        stream.seek(60)
        stream.seek(struct.unpack("<I", stream.read(4))[0])
        if stream.read(6) != b"PE\0\0\x64\x86":
            raise ValueError(f"Not Windows x64: {path}")


def manifest(meta):
    data = json.loads(meta.read_text(encoding="utf-8-sig"))
    info = {k: data[k] for k in ("id", "name", "version", "entry")}
    info["series"] = data.get("series", 0)
    if type(info["series"]) is not int or not 0 <= info["series"] <= 2147483647:
        raise ValueError("Invalid release series")
    uid = uuid.UUID(info["id"])
    if uid.int == 0 or str(uid) != info["id"].lower():
        raise ValueError("Expected a stable, nonzero product GUID in D format")
    if "/" in relative(info["name"]) or len(info["name"]) > 80:
        raise ValueError("Invalid product name")
    if (not re.fullmatch(r"[0-9]+(?:\.[0-9]+){1,3}", info["version"])
            or any(int(part) > 2147483647 for part in info["version"].split("."))):
        raise ValueError("Use a numeric version, e.g. 1.0.0")
    if not relative(info["entry"]).lower().endswith(".exe"):
        raise ValueError("The entry point must be an .exe")
    return info


def build_package(folder, meta, dest):
    info = manifest(meta)
    if not folder.is_dir():
        raise ValueError(f"Publish folder missing: {folder}")
    check_exe(folder / info["entry"])
    info["files"] = []
    known = set()
    with zipfile.ZipFile(dest, "w", zipfile.ZIP_DEFLATED, allowZip64=True) as archive:
        for path in sorted(folder.rglob("*")):
            attrs = path.lstat()
            if path.is_symlink() or getattr(attrs, "st_file_attributes", 0) & 0x400:
                raise ValueError(f"Links cannot be packaged: {path}")
            name = relative(path.relative_to(folder).as_posix())
            if name.casefold() in known:
                raise ValueError(f"Case-insensitive name collision: {name}")
            known.add(name.casefold())
            if stat.S_ISDIR(attrs.st_mode):
                continue
            if not stat.S_ISREG(attrs.st_mode) or len(info["files"]) >= 100000:
                raise ValueError(f"Unsupported publish tree: {path}")
            digest = hashlib.sha256()
            size = 0
            member=zipfile.ZipInfo("app/"+name)
            member.compress_type=zipfile.ZIP_DEFLATED
            with path.open("rb") as src, archive.open(member, "w", force_zip64=True) as out:
                for chunk in iter(lambda: src.read(1048576), b""):
                    out.write(chunk)
                    digest.update(chunk)
                    size += len(chunk)
            info["files"].append(dict(path=name, size=size, sha256=digest.hexdigest()))
        raw = json.dumps(info, ensure_ascii=False, separators=(",", ":")).encode()
        if len(raw) > 16000000:
            raise ValueError("Manifest exceeds the installer's limit")
        archive.writestr(zipfile.ZipInfo("product.json"), raw, compress_type=zipfile.ZIP_DEFLATED)



if __name__ == "__main__":
    parser = argparse.ArgumentParser(description="Create an internal package of compiled application files.")
    parser.add_argument("--publish", type=Path, required=True)
    parser.add_argument("--product", type=Path, required=True)
    parser.add_argument("--package", type=Path, required=True)
    args = parser.parse_args()
    folder = args.publish.resolve()
    target = args.package.resolve()
    if folder in (target, *target.parents):
        parser.error("Output must be outside the publish directory")
    target.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=target.parent) as temp:
        staged = Path(temp) / "application.zip"
        build_package(folder, args.product, staged)
        os.replace(staged, target)
