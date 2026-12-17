#!/usr/bin/env python3
"""Verify and import the local cumulative Spectrum R5 backup without overwrites."""
import argparse
import hashlib
import io
import json
from pathlib import Path, PurePosixPath
from zipfile import ZipFile

BACKUP_SHA = "4f2d09af3736a19e71421c34880c9948c55346a7d0b837eceaca202a5a733bde"
R5 = "Spectrum-V2-Footer-R5-all-apps.zip"
R4 = "Spectrum-V2-Footer-R4-all-apps.zip"
R5_SHA = "df01641cde1c29052fbcb4dd91c568725794b602119c4ef69e49c62b32693502"
APPS = {"chronikologio", "crawler", "enfiapro", "gearwin", "hellenika", "kombos", "literature", "media", "opsis"}

def digest(data):
    return hashlib.sha256(data).hexdigest()

def safe_name(name):
    p = PurePosixPath(name)
    if p.is_absolute() or ".." in p.parts or "\\" in name or ":" in name or not p.parts:
        raise ValueError(f"Unsafe archive member: {name}")
    return p

def read_zip(z):
    if z.testzip() is not None:
        raise ValueError("ZIP CRC validation failed")
    out = {}
    for entry in z.infolist():
        if entry.is_dir():
            continue
        name = str(safe_name(entry.filename))
        if name in out:
            raise ValueError(f"Duplicate member: {name}")
        out[name] = z.read(entry)
    return out

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("backup", type=Path)
    parser.add_argument("--root", type=Path, default=Path.cwd())
    parser.add_argument("--verify-only", action="store_true")
    args = parser.parse_args()
    root = args.root.resolve()
    raw = args.backup.read_bytes()
    if digest(raw) != BACKUP_SHA:
        raise ValueError("Unexpected cumulative backup SHA256")
    with ZipFile(io.BytesIO(raw)) as z:
        files = read_zip(z)
    manifest = json.loads(files["MANIFEST.json"])
    if set(files) != set(manifest) | {"README.txt", "MANIFEST.json"}:
        raise ValueError("Archive and manifest disagree")
    for name, info in manifest.items():
        data = files[name]
        if len(data) != info["bytes"] or digest(data) != info["sha256"]:
            raise ValueError(f"Manifest mismatch: {name}")
    r5 = files["archives/" + R5]
    if digest(r5) != R5_SHA:
        raise ValueError("Unexpected R5 SHA256")
    with ZipFile(io.BytesIO(r5)) as z:
        current = read_zip(z)
    expected = {"Spectrum-V2-Footer-R5-" + app + ".webm" for app in APPS}
    actual = {name for name in current if name.endswith(".webm")}
    if actual != expected:
        raise ValueError("Unexpected R5 video set")
    checks = {}
    for line in current["SHA256SUMS.txt"].decode().splitlines():
        if line.strip():
            value, name = line.split(maxsplit=1)
            if name in checks:
                raise ValueError(f"Duplicate checksum: {name}")
            checks[name] = value
    if set(checks) != expected:
        raise ValueError("Checksum manifest lacks exact expected video set")
    for name, value in checks.items():
        if digest(current[name]) != value:
            raise ValueError(f"Video checksum mismatch: {name}")
    base = root / "branding" / "spectrum-universe"
    writes = {base / "active" / "R5" / safe_name(name): data for name, data in current.items()}
    for name, data in files.items():
        if name == "archives/" + R5:
            continue  # Do not keep a second copy of active video bytes in Git.
        writes[base / "history" / "R4-to-R5" / safe_name(name)] = data
    for target, data in writes.items():
        target = target.resolve()
        if not target.is_relative_to(root):
            raise ValueError("Target escapes repository root")
        if target.exists() and (not target.is_file() or digest(target.read_bytes()) != digest(data)):
            raise FileExistsError(f"Refusing to overwrite {target}")
    print(f"Verified backup, {len(expected)} videos, {len(writes)} import targets.")
    if args.verify_only:
        return
    for target, data in writes.items():
        target.parent.mkdir(parents=True, exist_ok=True)
        if not target.exists():
            target.write_bytes(data)
        if digest(target.read_bytes()) != digest(data):
            raise IOError(f"Post-write verification failed: {target}")
    print("Imported; review Git status and installer references before committing. No old remote assets were deleted.")

if __name__ == "__main__":
    main()
