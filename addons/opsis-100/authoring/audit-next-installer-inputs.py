#!/usr/bin/env python3
"""Read-only input recovery audit. Never author, install, extract or modify assets."""
import argparse
import hashlib
import json
import os
import re
from pathlib import Path

HERE = Path(__file__).resolve().parent

def digest(path):
    with path.open("rb") as f:
        return hashlib.file_digest(f, "sha256").hexdigest()

def audit(inventory, roots):
    known = {}
    for entry in inventory["requiredRecovery"] + inventory["archives"]:
        expected = entry.get("mediaSha256") or entry.get("sha256")
        if expected and re.fullmatch(r"[a-f0-9]{64}", expected):
            known.setdefault(expected, []).append(entry["name"])
    names = {x["name"].casefold() for x in inventory["archives"]}
    names.update(x["file"].casefold() for x in inventory["requiredRecovery"] if x.get("file"))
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
                if p.is_symlink() or p.suffix.lower() not in {".webm", ".zip"}:
                    continue
                try:
                    if not p.is_file():
                        continue
                    h = digest(p)
                    if h in known or name.casefold() in names:
                        matches.append({"path":str(p), "sha256":h, "bytes":p.stat().st_size,
                                        "verifiedAgainstRecordedHash":known.get(h, [])})
                except OSError as err:
                    errors.append(str(err))
    verified = {n for x in matches for n in x["verifiedAgainstRecordedHash"]}
    return {"matches":matches,"errors":errors,
            "requiredWithoutVerifiedMedia":[e["name"] for e in inventory["requiredRecovery"] if e["name"] not in verified],
            "buildAllowed":False,
            "reason":"Read-only recovery audit; complete source provenance, staging and installer tests still required."}

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("roots",nargs="+",type=Path)
    args = parser.parse_args()
    inventory = json.loads((HERE/"NEXT-INSTALLER-INVENTORY.json").read_text(encoding="utf-8"))
    report = audit(inventory,args.roots)
    print(json.dumps(report,indent=2,ensure_ascii=True))
    return 2 if report["requiredWithoutVerifiedMedia"] or report["errors"] else 0

if __name__ == "__main__":
    raise SystemExit(main())
