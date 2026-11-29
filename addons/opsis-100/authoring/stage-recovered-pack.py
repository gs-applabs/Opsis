#!/usr/bin/env python3
"""Stage a recovery-only data pack from the exact published 1.3.0 extraction.
No execution of recovered scripts. Original extraction remains untouched.
Fail closed if published content is incomplete or has a different layout.
"""
import argparse
import hashlib
import json
import re
import shutil
import tempfile
from pathlib import Path

COLLECTION = "opsis 100 3d wallpapers"
PACK_SUFFIX = ("wallpapers", "packs", "opsis-100")
SAFE_ID = re.compile(r"[a-z0-9][a-z0-9_-]{0,79}", re.I)
ALLOWED = {".html", ".js", ".css", ".json", ".png", ".jpg", ".jpeg", ".webp", ".svg", ".gif",
           ".mp4", ".webm", ".ogg", ".opus", ".wav", ".mp3", ".woff", ".woff2", ".ttf", ".txt", ".md"}
RESERVED = {"con", "prn", "aux", "nul", *(f"com{i}" for i in range(1,10)), *(f"lpt{i}" for i in range(1,10))}

def digest(p):
    with p.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()

def validate_segment(s):
    if (not s or s in {".", ".."} or s[-1] in ". " or s.split(".")[0].lower() in RESERVED
            or any(ord(c)<32 or c in '<>:"/\\|?*' for c in s)):
        raise ValueError(f"Unsafe Windows path component: {s!r}")

def discover(source):
    candidates = []
    for p in source.rglob("opsis-100"):
        if p.is_dir() and tuple(x.lower() for x in p.parts[-3:]) == PACK_SUFFIX:
            candidates.append(p)
    if len(candidates) != 1:
        raise ValueError(f"Expected one original pack root; found {len(candidates)}. Review extraction.")
    return candidates[0]

def stage(source, dest, expected=112, min_videos=2):
    if dest.exists():
        raise ValueError("Destination must not exist")
    source = source.resolve(strict=True)
    pack = discover(source)
    if any(p.is_symlink() for p in [pack, *pack.parents]):
        raise ValueError("Linked pack path")
    files, seen, themes, ids, videos, excluded_temp = [], set(), [], set(), [], []
    for p in sorted(pack.rglob("*")):
        if p.is_symlink() or p.is_junction():
            raise ValueError(f"Linked payload path: {p}")
        rel = p.relative_to(pack)
        for part in rel.parts:
            validate_segment(part)
        key = rel.as_posix().casefold()
        if key in seen:
            raise ValueError(f"Case-insensitive path collision: {rel}")
        seen.add(key)
        if p.is_dir():
            continue
        # Native recovery hardlinked Inno's extraction scratch files too. Preserve
        # them in the original artifact, but never install them in the gallery.
        if p.is_file() and re.fullmatch(r"is-[A-Za-z0-9]+\.tmp", p.name, re.I):
            excluded_temp.append({"path": rel.as_posix(), "bytes": p.stat().st_size, "sha256": digest(p)})
            continue
        if not p.is_file() or p.suffix.lower() not in ALLOWED or p.stat().st_size <= 0:
            raise ValueError(f"Unexpected or empty payload file: {rel}")
        files.append({"path": rel.as_posix(), "bytes": p.stat().st_size, "sha256": digest(p)})
        if p.suffix.lower() in {".mp4", ".webm"}:
            videos.append(rel.as_posix())
    for directory in sorted(pack.iterdir()):
        if not directory.is_dir():
            continue
        manifest = directory / "opsis-wallpaper.json"
        index = directory / "index.html"
        if not manifest.is_file() or not index.is_file():
            raise ValueError(f"Incomplete or unrecognized theme directory: {directory.name}")
        if manifest.stat().st_size > 256*1024 or index.stat().st_size > 512*1024:
            raise ValueError(f"Theme exceeds host manifest/index limits: {directory.name}")
        m = {k.lower(): v for k,v in json.loads(manifest.read_text(encoding="utf-8-sig")).items()}
        ident = m.get("wallpaperid")
        if not isinstance(ident,str) or not SAFE_ID.fullmatch(ident):
            raise ValueError(f"Invalid theme ID: {directory.name}")
        key = ident.lower()
        if key in ids or key.replace("-","").replace("_","") in {"athens","ancientathens","ancientathenscore"}:
            raise ValueError(f"Duplicate or core-owned Athens ID: {ident}")
        if str(m.get("collection","")).lower() != COLLECTION:
            raise ValueError(f"Collection not recognized by host: {ident}")
        if not any((directory/name).is_file() and 0 < (directory/name).stat().st_size <= 16*1024*1024
                   for name in ("poster.png","poster.jpg","poster.webp")):
            raise ValueError(f"Missing recognized poster: {ident}")
        ids.add(key)
        themes.append({"id":ident,"folder":directory.name})
    if len(themes) != expected or len(videos) < min_videos:
        raise ValueError(f"Recovery incomplete or incompatible: {len(themes)}/{expected} IDs, {len(videos)}/{min_videos} videos. Preserve originals for review.")
    dest.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=dest.parent, prefix=".stage-") as tmp:
        target = Path(tmp)/"candidate"
        payload = target/"payload"
        for f in files:
            p = payload/f["path"]
            p.parent.mkdir(parents=True,exist_ok=True)
            shutil.copyfile(pack/f["path"],p)
            if digest(p) != f["sha256"]:
                raise ValueError(f"Copy mismatch: {f['path']}")
        (target/"inventory.json").write_text(json.dumps({"source":"published 1.3.0 extraction","themes":themes,"videos":videos,"files":files,"excludedInnoScratch":excluded_temp},indent=2),encoding="utf-8")
        target.rename(dest)
    return len(themes), len(files), len(videos)

def main():
    parser=argparse.ArgumentParser()
    parser.add_argument("--source",type=Path,required=True)
    parser.add_argument("--dest",type=Path,required=True)
    args=parser.parse_args()
    print("Validated recovery candidate:",stage(args.source,args.dest))
if __name__=="__main__":
    main()
