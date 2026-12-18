"""Structural design evidence gate. Human review remains mandatory."""
import json, re, subprocess, sys
from pathlib import Path
REGISTER="docs/design-reference-register.json"
def git(*args):
    return subprocess.check_output(["git",*args])
def candidate(path):
    p=path.lower()
    return (p.startswith(("src/ui/","src/widgets/","src/appearance/","assets/","resources/","themes/","wallpapers/","branding/","installer/"))
            or bool(re.search(r"(^|/)(assets|branding|themes|wallpapers|icons|visuals|design|splash|intro)(/|$)",p))
            or p.endswith((".xaml",".svg",".ico",".png",".jpg",".jpeg",".webp",".gif",".avif",".mp4",".webm",".css",".scss",".ttf",".otf"))
            or (p.startswith("src/") and bool(re.search(r"(shellpicker|startstudio|taskbar|wallpaper|theme|appearance|visual|brand|intro|splash|iconatlas)",p))))
def load_at(ref):
    try:
        return json.loads(git("show",f"{ref}:{REGISTER}"))
    except subprocess.CalledProcessError:
        return {"entries":[]}
def main():
    before, after=sys.argv[1:3]
    if not before or set(before)=={"0"}:
        before=git("rev-parse",after+"^").decode().strip()
    current=load_at(after)
    if current.get("schema")!=1:
        raise ValueError("Missing or invalid design register schema")
    previous={e["id"]:e for e in load_at(before).get("entries",[])}
    entries=current.get("entries",[])
    ids=[e["id"] for e in entries]
    if len(set(ids))!=len(ids):
        raise ValueError("Duplicate design reference entry")
    if any(not any(e==v for e in entries) for v in previous.values()):
        raise ValueError("Existing entries are append-only; add a correction entry")
    changed=git("diff","--name-only","--no-renames","-z",before,after).decode().split("\0")
    required={p for p in changed if p and candidate(p)}
    coverage=set()
    for e in entries:
        if e["id"] in previous: continue
        if not e.get("target") or not e.get("decisions") or not e.get("validation") or not e.get("limitations"):
            raise ValueError("Incomplete design evidence: "+e["id"])
        if e.get("kind")=="design":
            if not e.get("assetRights") or not e.get("sources") or not all(s.get("url","").startswith("https://") and s.get("type") and s.get("version") for s in e["sources"]):
                raise ValueError("Design references or provenance missing: "+e["id"])
        elif e.get("kind")!="nonvisual" or not e.get("reason"):
            raise ValueError("Invalid nonvisual exemption: "+e["id"])
        coverage.update(e.get("paths",[]))
    missing=required-coverage
    if missing:
        raise ValueError("New design reference entry required for: "+", ".join(sorted(missing)))
    print(f"Design evidence structure: PASS ({len(required)} candidate paths); visual fidelity not certified.")
if __name__=="__main__":
    main()
