#!/usr/bin/env python3
"""Read-only input recovery audit. Never author, install, extract or modify assets."""
import argparse
import hashlib
import json
import os
import re
import stat
import zipfile
from pathlib import Path, PurePosixPath

MAX_ARCHIVE = 2 * 1024**3
MAX_MEMBERS = 10000
MAX_MEDIA = 512 * 1024**2
MAX_MEMBER_BYTES = 2 * 1024**3

def scan_zip(path, known_media, media_names):
    """Read media in a recognized ZIP without extraction; bound decompression."""
    matches = []
    if path.stat().st_size > MAX_ARCHIVE:
        raise ValueError("archive exceeds scan size")
    with zipfile.ZipFile(path) as archive:
        entries = archive.infolist()
        if len(entries) > MAX_MEMBERS:
            raise ValueError("archive exceeds member count")
        total = 0
        seen = set()
        for entry in entries:
            name = PurePosixPath(entry.filename)
            raw = entry.filename.rstrip("/") if entry.is_dir() else entry.filename
            parts = raw.split("/")
            if name.is_absolute() or "\\" in raw or ":" in raw or any(
                not p or p in {".", ".."} or p.endswith((".", " ")) or any(ord(c) < 32 for c in p)
                for p in parts):
                raise ValueError("unsafe archive member path")
            if stat.S_ISLNK(entry.external_attr >> 16) or entry.external_attr & 0x400:
                raise ValueError("linked archive member")
            key = raw.casefold()
            if key in seen:
                raise ValueError("duplicate archive member path")
            seen.add(key)
            if entry.is_dir():
                continue
            if name.suffix.lower() not in {".webm", ".webp"}:
                continue
            total += entry.file_size
            if entry.file_size > MAX_MEDIA or total > MAX_MEMBER_BYTES:
                raise ValueError("archive media exceeds scan quota")
            with archive.open(entry) as stream:
                h = hashlib.sha256()
                count = 0
                while chunk := stream.read(1024 * 1024):
                    count += len(chunk)
                    if count > entry.file_size or count > MAX_MEDIA:
                        raise ValueError("archive media exceeds declared size")
                    h.update(chunk)
                if count != entry.file_size:
                    raise ValueError("archive media size mismatch")
            digest_value = h.hexdigest()
            if digest_value in known_media or name.name.casefold() in media_names:
                matches.append({"path": str(path), "member": entry.filename, "sha256": digest_value,
                    "bytes": count, "verifiedAgainstRecordedHash": known_media.get(digest_value, [])})
    return matches

HERE = Path(__file__).resolve().parent

def digest(path):
    with path.open("rb") as f:
        return hashlib.file_digest(f, "sha256").hexdigest()

def audit(inventory, roots, scan_all_zips=False):
    known = {}
    for entry in inventory["archives"]:
        expected = entry.get("sha256")
        if expected and re.fullmatch(r"[a-f0-9]{64}", expected):
            known.setdefault(expected, []).append(entry["name"])
    archive_names = {x["name"].casefold() for x in inventory["archives"]}
    media_names = {x["file"].casefold() for x in inventory["requiredRecovery"] if x.get("file")}
    names = archive_names | media_names
    known_media = {}
    for entry in inventory["requiredRecovery"]:
        expected = entry.get("mediaSha256")
        if expected and re.fullmatch(r"[a-f0-9]{64}", expected):
            known_media.setdefault(expected, []).append(entry["name"])
    matches, errors = [], []
    for root in roots:
        if not root.is_dir() or root.is_symlink():
            errors.append(str(root))
            continue
        def onerror(err):
            errors.append(str(err))
        for folder, dirs, files in os.walk(root, followlinks=False, onerror=onerror):
            dirs[:] = [d for d in dirs if not Path(folder, d).is_symlink()]
            for name in files:
                p = Path(folder, name)
                if p.is_symlink() or p.suffix.lower() not in {".webm", ".webp", ".zip"}:
                    continue
                try:
                    if not p.is_file():
                        continue
                    is_zip = p.suffix.lower() == ".zip"
                    if p.stat().st_size > (MAX_ARCHIVE if is_zip else MAX_MEDIA):
                        errors.append(str(p) + ": exceeds input scan quota")
                        continue
                    h = digest(p)
                    verified_names = (known if is_zip else known_media).get(h, [])
                    if verified_names or name.casefold() in names:
                        matches.append({"path":str(p), "sha256":h, "bytes":p.stat().st_size,
                                        "verifiedAgainstRecordedHash":verified_names if not is_zip else [],
                                        "verifiedArchiveHash":verified_names if is_zip else []})
                    if is_zip and (scan_all_zips or verified_names or name.casefold() in archive_names):
                        matches.extend(scan_zip(p, known_media, media_names))
                except (OSError, ValueError, RuntimeError, NotImplementedError, zipfile.BadZipFile) as err:
                    errors.append(str(err))
    verified = {n for x in matches for n in x["verifiedAgainstRecordedHash"]}
    return {"matches":matches,"errors":errors,
            "requiredWithoutVerifiedMedia":[e["name"] for e in inventory["requiredRecovery"] if e["name"] not in verified],
            "buildAllowed":False,
            "reason":"Read-only recovery audit; complete source provenance, staging and installer tests still required."}

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("roots",nargs="+",type=Path)
    parser.add_argument("--scan-all-zips", action="store_true",
                        help="Also inspect renamed ZIPs in explicitly supplied roots; no extraction")
    args = parser.parse_args()
    inventory = json.loads((HERE/"NEXT-INSTALLER-INVENTORY.json").read_text(encoding="utf-8"))
    report = audit(inventory,args.roots,scan_all_zips=args.scan_all_zips)
    print(json.dumps(report,indent=2,ensure_ascii=True))
    return 2 if report["requiredWithoutVerifiedMedia"] or report["errors"] else 0

if __name__ == "__main__":
    raise SystemExit(main())
