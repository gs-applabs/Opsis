#!/usr/bin/env python3
"""Read-only binary audit; pixel dimensions are not original artwork provenance."""
import argparse, hashlib, json, struct
from pathlib import Path
ROOT = Path(__file__).resolve().parents[1]

def git_blob(data):
    return hashlib.sha1(f"blob {len(data)}\0".encode() + data).hexdigest()

def webp_size(data):
    if data[:4] != b"RIFF" or data[8:12] != b"WEBP":
        raise ValueError("not WebP")
    pos = 12
    while pos + 8 <= len(data):
        kind, size = struct.unpack_from("<4sI", data, pos)
        pos += 8
        if pos + size > len(data):
            raise ValueError("truncated WebP")
        chunk = data[pos:pos+size]
        if kind == b"VP8X" and len(chunk) >= 10:
            return 1+int.from_bytes(chunk[4:7],"little"), 1+int.from_bytes(chunk[7:10],"little")
        if kind == b"VP8L" and len(chunk) >= 5 and chunk[0] == 47:
            bits = int.from_bytes(chunk[1:5],"little")
            return 1+(bits&16383),1+((bits>>14)&16383)
        if kind == b"VP8 " and len(chunk) >= 10 and chunk[3:6] == b"\x9d\x01\x2a":
            w,h = struct.unpack_from("<HH",chunk,6)
            return w&16383,h&16383
        pos += size + (size&1)
    raise ValueError("missing WebP dimensions")

# Source identities of the approved U147 art; never accept arbitrary UHD replacements.
ATHENS_ORIGINAL = {
    "day": "f6d839c1c2448f47ed9906be74bf0302a4b598fb",
    "golden": "71641afe172b42b20fdede7c932d4ae5b24302f5",
    "blue": "9499361bd2bca7c87f3e11326d4d8198c58dedbd",
    "night": "b43cb208eeb54a8080da78f1168d46fea2f9d96f",
}
ATHENS_DERIVATIVE = {
    "day": "9a1ff8a8e5c0963d0c7dc112442938dc59c4b5b9",
    "golden": "93f6260eed26da49b8eda4228bbcb52064f61d34",
    "blue": "19a83b666907e43755da56b5f26bdedc099ac281",
    "night": "687b3e5d511aee2819f19ebfcfaae03b9a92e370",
}

def check_athens_provenance(manifest, rows):
    if manifest.get("sourceCommit") != "d8e8536c1b14c836396d9dec8f0ba853076fcdab":
        raise ValueError("Unexpected approved Athens source commit")
    images = manifest.get("images", [])
    if not isinstance(images, list) or len(images) != 4 or len(rows) != 4:
        raise ValueError("Expected exactly four Athens provenance records")
    indexed = {entry["asset"]: entry for entry in images}
    if len(indexed) != 4:
        raise ValueError("Duplicate Athens provenance")
    for name, row in zip(ATHENS_ORIGINAL, rows):
        path = f"src/Widgets/wallpaper/ancient-athens/{name}-4k.webp"
        entry = indexed[path]
        if (row["source"].replace(chr(92), "/") != path or
            entry.get("originalGitBlob") != ATHENS_ORIGINAL[name] or
            entry.get("derivativeGitBlob") != ATHENS_DERIVATIVE[name] or
            row.get("gitBlob") != ATHENS_DERIVATIVE[name] or
            row.get("sha256") != entry.get("derivativeSHA256") or
            entry.get("originalSize") != [3840,2143] or
            entry.get("derivativeSize") != [3840,2160] or
            [row.get("width"),row.get("height")] != [3840,2160] or
            entry.get("originalPixelOffset") != [0,8] or entry.get("edgeRows") != [8,9] or
            entry.get("originalPixelsExact") is not True or row.get("publishedExact") is not True):
            raise ValueError("Athens approved derivative mismatch: "+name)
        row["verifiedDerivativeProvenance"] = True

def main():
    p=argparse.ArgumentParser()
    p.add_argument("--publish",type=Path,required=True)
    p.add_argument("--output",type=Path,required=True)
    a=p.parse_args()
    report={"athens":[], "familyIcons":[], "rome":"authoring manifest only; no approved original imagery verified", "errors":[]}
    def inspect(source, dest, kind, expected=None):
        row={"source":str(source.relative_to(ROOT)), "published":str(dest)}
        try:
            data=source.read_bytes()
            row["gitBlob"]=git_blob(data)
            row["sha256"]=hashlib.sha256(data).hexdigest()
            row["publishedExact"]=dest.read_bytes()==data
            if not row["publishedExact"]:
                raise ValueError("published bytes differ")
            if expected and row["gitBlob"]!=expected:
                raise ValueError("original icon Git blob mismatch")
            if kind=="webp":
                row["width"],row["height"]=webp_size(data)
                row["atLeastUHD"]=row["width"]>=3840 and row["height"]>=2160
                if not row["atLeastUHD"]:
                    raise ValueError("4K-named file below UHD pixel dimensions")
            else:
                if len(data)<6 or data[:4]!=b"\x00\x00\x01\x00" or int.from_bytes(data[4:6],"little")<1:
                    raise ValueError("invalid ICO header")
        except (OSError,ValueError,struct.error) as exc:
            row["error"]=str(exc)
            report["errors"].append(row["source"]+": "+str(exc))
        return row
    for name in ("day","golden","blue","night"):
        relative=Path("widgets/wallpaper/ancient-athens")/(name+"-4k.webp")
        report["athens"].append(inspect(ROOT/"src"/"Widgets"/"wallpaper"/"ancient-athens"/(name+"-4k.webp"),a.publish/relative,"webp"))
    try:
        manifest=json.loads((ROOT/"docs/U148-ATHENS-UHD-PROVENANCE.json").read_text(encoding="utf-8"))
        check_athens_provenance(manifest, report["athens"])
        report["athensApprovedDerivativesExact"]=True
    except (OSError,ValueError,TypeError,KeyError) as exc:
        report["athensApprovedDerivativesExact"]=False
        report["errors"].append("Athens provenance: "+str(exc))
    provenance=json.loads((ROOT/"suite/icons/SOURCES.json").read_text(encoding="utf-8"))
    for entry in provenance["icons"]:
        relative=Path(entry["destination"])
        report["familyIcons"].append(inspect(ROOT/relative,a.publish/relative,"ico",entry["blob"]))
    a.output.parent.mkdir(parents=True,exist_ok=True)
    a.output.write_text(json.dumps(report,indent=2)+"\n",encoding="utf-8")
    print(json.dumps(report,indent=2))
    return int(bool(report["errors"]))
if __name__=="__main__":
    raise SystemExit(main())
