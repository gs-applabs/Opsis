import hashlib, json, pathlib, shutil, subprocess, zipfile
ROOT=pathlib.Path("addons/opsis-100/authoring/seasonal-r7")
WORK=pathlib.Path("seasonal-r7-delivery")
WORK.mkdir(exist_ok=True)
PINS=json.loads("[{\"scene\":\"spring\",\"id\":15972997549,\"digest\":\"07c524f1d0c27027794a84e3e8f3103e6863b19d5d94db80e28e2219826ba29c\"},{\"scene\":\"carnival\",\"id\":15972917499,\"digest\":\"bf151d185273d0d46efad6bb79e93eb17254f8fcc381c56200ee629d44223d0b\"},{\"scene\":\"autumn\",\"id\":15972876750,\"digest\":\"9fe1fc8a287b10272f69a6010ac9a5794984a6d3c3d3ef004151d6fbbb56adbb\"},{\"scene\":\"easter\",\"id\":15972558497,\"digest\":\"04002ce312a12da98aab49563cfc370db2f7e31e4b187cd5a08f7eca69ff9661\"},{\"scene\":\"winter\",\"id\":15972329734,\"digest\":\"f3044e8f6b036cca685ea92ef7a631b8e48c0d1803ca73de295baf796ce41cc0\"},{\"scene\":\"summer\",\"id\":15972079517,\"digest\":\"1334ea22280db7f192b6edf7340d8df2caeecd3244d7c3e80319aa0a265e9e50\"}]")
def sha(p):
    with p.open("rb") as f: return hashlib.file_digest(f,"sha256").hexdigest()
for a in PINS:
    key=a["scene"]
    zip_path=WORK/(key+".zip")
    with zip_path.open("wb") as f:
        subprocess.run(["gh","api",f"repos/gs-applabs/Opsis/actions/artifacts/{a['id']}/zip"],stdout=f,check=True)
    assert sha(zip_path)==a["digest"], key+" archive checksum"
    dst=ROOT/"media"/key
    dst.mkdir(parents=True,exist_ok=False)
    video=f"OPSIS-{key.capitalize()}-Spectrum-R7-REVIEW.webm"
    files={video,"source.jpg","poster.webp","attribution.json","SHA256SUMS"}
    with zipfile.ZipFile(zip_path) as z:
        assert len(z.namelist())==len(files) and set(z.namelist())==files, key+" archive contents"
        for name in files:
            with z.open(name) as src,(dst/name).open("wb") as out: shutil.copyfileobj(src,out)
    m=json.loads((dst/"attribution.json").read_text())
    assert m["approval"]=="REVIEW_ONLY" and m["renderedFrames"]==3600
    assert sha(dst/video)==m["outputSha256"] and sha(dst/"source.jpg")==m["sourceSha256"]
    assert sha(pathlib.Path("tools/intro/icons/spectrum-blue.png"))==m["sphereSha256"]
    subprocess.run(["sha256sum","-c","SHA256SUMS"],cwd=dst,check=True)
    subprocess.run(["python",str(ROOT.parent/"recovery-r7/verify_render.py"),str(dst/video)],check=True)
    zip_path.unlink()
(ROOT/"media"/"RECOVERY-STATUS.json").write_text(json.dumps({"status":"REVIEW_ONLY","historicalOriginalsRecovered":False,"sourceRenderCommit":"f0665fc424f5819cc18368bc5ef1fee4202aef6d","sourceRun":47614606480,"artifacts":PINS},indent=2)+"\n")
bundle=WORK/"OPSIS-Seasonal-R7-Six-Wallpapers-REVIEW.zip"
with zipfile.ZipFile(bundle,"w",compression=zipfile.ZIP_STORED) as z:
    for p in ROOT.rglob("*"):
        if p.is_file(): z.write(p,"seasonal-r7/"+str(p.relative_to(ROOT)))
    for p in [pathlib.Path("tools/intro/icons/spectrum-blue.png"), ROOT.parent/"recovery-r7/verify_render.py",pathlib.Path(".github/workflows/opsis-seasonal-r7.yml")]:
        z.write(p,str(p))
print(bundle,sha(bundle))
