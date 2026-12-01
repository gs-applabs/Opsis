#!/usr/bin/env python3
"""Stage the approved Christmas Spectrum V6 into the existing 1.4.5 payload.
Fail closed unless the exact approved video is supplied. No duplicate wallpaper ID.
The caller must supply the original compact validated payload, with 112 themes.
The existing stage script also preserves/adds the separate static Christmas.
"""
import argparse, hashlib, importlib.util, json, pathlib, subprocess, sys
HERE = pathlib.Path(__file__).resolve().parent
EXPECTED = "54b73c9d92d32ae441227f3d627e7a4104d37eda38a29de1ed411b893078ee4e"
def sha(p):
    with p.open("rb") as f: return hashlib.file_digest(f, "sha256").hexdigest()
def main():
    p = argparse.ArgumentParser()
    p.add_argument("--staged", required=True, type=pathlib.Path)
    p.add_argument("--corrected", required=True, type=pathlib.Path)
    a = p.parse_args()
    if sha(a.corrected) != EXPECTED: raise ValueError("Not the user-approved Christmas V6")
    info = json.loads(subprocess.check_output(["ffprobe","-v","error","-count_frames","-select_streams","v:0","-show_entries","stream=codec_name,width,height,r_frame_rate,nb_read_frames:format=duration","-of","json",str(a.corrected)]))
    s = info["streams"][0]
    if not (s["codec_name"]=="vp9" and s["width"]==1920 and s["height"]==1080 and s["r_frame_rate"]=="60/1" and int(s["nb_read_frames"])==3600 and abs(float(info["format"]["duration"])-60)<0.05):
        raise ValueError("Christmas V6 format mismatch")
    subprocess.run(["ffmpeg","-v","error","-xerror","-i",str(a.corrected),"-f","null","-"],check=True)
    spec = importlib.util.spec_from_file_location("stage_previous", HERE / "stage-christmas-update.py")
    mod = importlib.util.module_from_spec(spec); spec.loader.exec_module(mod)
    mod.EXPECTED = EXPECTED
    sys.argv = [sys.argv[0],"--staged",str(a.staged),"--corrected",str(a.corrected)]
    mod.main()
    root = a.staged/"payload"
    inv = a.staged/"inventory.json"
    d = json.loads(inv.read_text(encoding="utf-8-sig"))
    assert sha(root/"opsis-christmas-spectrum"/"wallpaper.webm") == EXPECTED
    ids = [t["id"].lower() for t in d["themes"]]
    assert len(ids)==len(set(ids))==113 and ids.count("opsis-christmas-spectrum")==1
    assert "opsis-christmas-spectrum-static" in ids
    d["christmasAnimated"]="approved-v6-exact"
    d["christmasAnimatedSHA256"]=EXPECTED
    inv.write_text(json.dumps(d,ensure_ascii=False,indent=2),encoding="utf-8")
    print("Approved V6 staged; existing stable wallpaper ID retained; separate static retained.")
if __name__ == "__main__": main()
