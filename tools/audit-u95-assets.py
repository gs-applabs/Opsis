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
