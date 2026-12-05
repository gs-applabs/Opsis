#!/usr/bin/env python3
"""One-shot exact-source lossless canvas completion, not a new artwork source."""
import hashlib
import io
import json
from pathlib import Path
from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
FOLDER = ROOT / "src/Widgets/wallpaper/ancient-athens"
SOURCE = {
    "day": "f6d839c1c2448f47ed9906be74bf0302a4b598fb",
    "golden": "71641afe172b42b20fdede7c932d4ae5b24302f5",
    "blue": "9499361bd2bca7c87f3e11326d4d8198c58dedbd",
    "night": "b43cb208eeb54a8080da78f1168d46fea2f9d96f",
}
def blob(data):
    return hashlib.sha1(f"blob {len(data)}\0".encode()+data).hexdigest()

def normalize(data):
    with Image.open(io.BytesIO(data)) as original:
        if original.format != "WEBP" or original.size != (3840,2143) or getattr(original,"n_frames",1)!=1:
            raise ValueError("Unexpected original dimensions or format")
        original.load()
        source=original.convert("RGBA")
        result=Image.new("RGBA",(3840,2160))
        result.paste(source,(0,8))
        result.paste(source.crop((0,0,3840,1)).resize((3840,8),Image.Resampling.NEAREST),(0,0))
        result.paste(source.crop((0,2142,3840,2143)).resize((3840,9),Image.Resampling.NEAREST),(0,2151))
        meta={k:original.info[k] for k in ("icc_profile","exif","xmp") if original.info.get(k)}
        out=io.BytesIO()
        result.save(out,format="WEBP",lossless=True,quality=100,method=6,exact=True,**meta)
        encoded=out.getvalue()
        with Image.open(io.BytesIO(encoded)) as verified:
            actual=verified.convert("RGBA")
            if actual.size!=(3840,2160) or actual.tobytes()!=result.tobytes() or actual.crop((0,8,3840,2151)).tobytes()!=source.tobytes():
                raise ValueError("Pixel preservation verification failed")
            for key,value in meta.items():
                if verified.info.get(key)!=value:
                    raise ValueError("Metadata preservation verification failed: "+key)
        return encoded, hashlib.sha256(source.tobytes()).hexdigest()

def main():
    report=[]
    staged=[]
    for name,expected in SOURCE.items():
        path=FOLDER/(name+"-4k.webp")
        data=path.read_bytes()
        if blob(data)!=expected:
            raise ValueError("Unexpected approved source Git blob: "+name)
        encoded,pixels=normalize(data)
        staged.append((path,encoded))
        report.append({"asset":str(path.relative_to(ROOT)),"originalGitBlob":expected,
                       "originalSHA256":hashlib.sha256(data).hexdigest(),"originalDecodedRGBA_SHA256":pixels,
                       "derivativeGitBlob":blob(encoded),"derivativeSHA256":hashlib.sha256(encoded).hexdigest(),
                       "originalSize":[3840,2143],"derivativeSize":[3840,2160],
                       "originalPixelOffset":[0,8],"edgeRows":[8,9],"originalPixelsExact":True})
    for path,encoded in staged:
        path.write_bytes(encoded)
    evidence=ROOT/"docs/U148-ATHENS-UHD-PROVENANCE.json"
    evidence.write_text(json.dumps({"method":"lossless edge-row extension; no resampling of original","sourceCommit":"d8e8536c1b14c836396d9dec8f0ba853076fcdab","images":report},indent=2)+"\n",encoding="utf-8")
    print(json.dumps(report,indent=2))
if __name__=="__main__":
    main()
