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
def load_at(ref, allow_absent=False):
    # A missing ref or malformed object is an error, never a new register.
    git("rev-parse","--verify",ref+"^{commit}")
    paths=git("ls-tree","--name-only",ref,"--",REGISTER).decode().splitlines()
    if REGISTER not in paths:
        if allow_absent:
            return {"entries":[]}
        raise ValueError("Missing design register at "+ref)
    return json.loads(git("show",f"{ref}:{REGISTER}"))
# Narrow, append-only resolution of the known missing reason in PASS41B.
# Neither the original entry nor its evidence paths can be rewritten or replaced.
# Only this precise historical defect is eligible, and its correction is pinned.
KNOWN_REASON_CORRECTION=("R41-P41B-SIGNATURE-CONCURRENT-READERS","R41-P47C-41B-REASON-LINK")
def corrected_reason(entry, entries):
    original_id, correction_id = KNOWN_REASON_CORRECTION
    if entry.get("id") != original_id or entry.get("kind") != "nonvisual" or "reason" in entry:
        return None
    matching=[e for e in entries if e.get("id")==correction_id and e.get("correctionOf")==original_id]
    if len(matching)!=1:
        return None
    correction=matching[0]
    if (correction.get("kind")!="nonvisual" or correction.get("paths")!=entry.get("paths")
            or not all(correction.get(k) for k in ("reason","target","decisions","validation","limitations"))):
        return None
    return correction["reason"]

# Only these two recorded nonvisual entries omitted decisions. Retain the originals
# and require exact path equality and a complete linked correction.
KNOWN_DECISIONS_CORRECTIONS={
    "R5-OPS-RESPONSIVE-NATIVE-VISUAL-SMOKE-20261223":"R5-OPS-RESPONSIVE-SMOKE-DECISIONS-LINK-20261223",
    "R5-OPS-WEATHER-5MIN-20261223":"R5-OPS-WEATHER-5MIN-DECISIONS-LINK-20261223",
}
def corrected_decisions(entry, entries):
    correction_id=KNOWN_DECISIONS_CORRECTIONS.get(entry.get("id"))
    if correction_id is None or entry.get("kind")!="nonvisual" or "decisions" in entry:
        return None
    matches=[e for e in entries if e.get("id")==correction_id and e.get("correctionOf")==entry["id"]]
    if len(matches)!=1:
        return None
    c=matches[0]
    if (c.get("kind")!="nonvisual" or c.get("paths")!=entry.get("paths")
            or not all(c.get(k) for k in ("reason","target","decisions","validation","limitations"))):
        return None
    return c["decisions"]

def main():
    before, after=sys.argv[1:3]
    if not before or set(before)=={"0"}:
        before=git("rev-parse",after+"^").decode().strip()
    if len(sys.argv)>3 and sys.argv[3]=="--merge-base":
        before=git("merge-base",before,after).decode().strip()
    current=load_at(after)
    if current.get("schema")!=1:
        raise ValueError("Missing or invalid design register schema")
    previous={e["id"]:e for e in load_at(before,allow_absent=True).get("entries",[])}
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
        if not e.get("target") or not (e.get("decisions") or corrected_decisions(e,entries)) or not e.get("validation") or not e.get("limitations"):
            raise ValueError("Incomplete design evidence: "+e["id"])
        if e.get("kind")=="design":
            if not e.get("assetRights") or not e.get("sources") or not all(s.get("url","").startswith("https://") and s.get("type") and s.get("version") for s in e["sources"]):
                raise ValueError("Design references or provenance missing: "+e["id"])
        elif e.get("kind")!="nonvisual" or not (e.get("reason") or corrected_reason(e,entries)):
            raise ValueError("Invalid nonvisual exemption: "+e["id"])
        coverage.update(e.get("paths",[]))
    missing=required-coverage
    if missing:
        raise ValueError("New design reference entry required for: "+", ".join(sorted(missing)))
    print(f"Design evidence structure: PASS ({len(required)} candidate paths); visual fidelity not certified.")
if __name__=="__main__":
    main()
