import pathlib,json,hashlib,subprocess,zipfile,tempfile,io
root=pathlib.Path("addons/opsis-100/authoring/cinematic-r11")
review=json.loads((root/"review-selection.json").read_text())
def sha(b):return hashlib.sha256(b).hexdigest()
for a in review["selected"]:
    b=subprocess.check_output(["gh","api","repos/gs-applabs/Opsis/actions/artifacts/"+str(a["artifact"])+"/zip"])
    assert sha(b)==a["archiveSha256"],"archive hash mismatch"
    z=zipfile.ZipFile(io.BytesIO(b))
    assert z.testzip() is None
    expected={"wallpaper.webm","poster.webp","contact-sheet.jpg","index.html","opsis-wallpaper.json","verification.json","ATTRIBUTION.txt"}
    assert set(z.namelist())==expected
    v=json.loads(z.read("verification.json"))
    assert not v["productionAdmission"] and v["status"]=="REVIEW_ONLY"
    assert sha(z.read("wallpaper.webm"))==a["videoSha256"]
    assert v["outputSha256"]==a["videoSha256"]
    assert v["id"]==f'opsis-100-{a["id"]:03d}'
    dest=root/"review-media"/v["id"]
    dest.mkdir(parents=True,exist_ok=True)
    for n in expected:
        data=z.read(n)
        assert len(data)<95*1024*1024
        (dest/n).write_bytes(data)
    print("verified",v["id"])
