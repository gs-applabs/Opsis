"""Generate shared dependency constants; --check rejects installer/runtime drift."""
import argparse
import json
from pathlib import Path
import re
import xml.etree.ElementTree as ET
root = Path(__file__).resolve().parents[1]
data = json.loads((root / "suite/dependencies.json").read_text(encoding="utf-8"))
assert data["schema"] == 1
by_id = {item["id"]: item for item in data["external"]}
assert len(by_id) == len(data["external"]) == 3
d, w, f = (by_id[k] for k in ("dotnet-desktop", "webview2", "ffmpeg"))
assert d["kind"] == "required-runtime" and d["architecture"] == "x64"
assert w["kind"] == f["kind"] == "optional-runtime"
assert isinstance(d["major"], int) and d["major"] > 0
project = ET.parse(root / "Opsis.csproj").getroot()
assert project.find(".//TargetFramework").text.startswith(f"net{d['major']}.0-windows")
assert project.find(".//RuntimeIdentifier").text == "win-" + d["architecture"]
assert {item["file"]: item["pinSource"] for item in data["bundled"]} == {
    "Opsis.UI.dll": "Opsis.csproj:OpsisCertifiedUiSha256",
    "OpsisNewsCrawler.Plugin.Abstractions.dll": "lib/contract.sha256"
}
assert len(data["bundled"]) == 2 and all(item["kind"] == "required-bundled" for item in data["bundled"])
assert project.find(".//OpsisCertifiedUiSha256") is not None
assert (root / "lib/contract.sha256").is_file()
assert all(re.fullmatch(r"[A-Za-z0-9._{}:/?=+\-]+", value) for item in (d,w,f) for value in item.values() if isinstance(value,str))
pairs = [("DesktopRuntimeArchitecture", d["architecture"]), ("WebView2Id", w["id"]),
         ("WebView2Capability", w["capability"]), ("WebView2Winget", w["winget"]),
         ("WebView2Guid", w["registryGuid"]), ("FfmpegId", f["id"]),
         ("FfmpegCapability", f["capability"]), ("FfmpegWinget", f["winget"])]
cs = "// Generated from suite/dependencies.json. Do not edit by hand.\nnamespace MotionDesk.Services;\ninternal static class DependencyManifest\n{\n"
cs += f'    internal const int DesktopRuntimeMajor = {d["major"]};\n'
cs += "".join(f'    internal const string {key} = "{value}";\n' for key,value in pairs) + "}\n"
block = "\n".join(["  // BEGIN GENERATED DEPENDENCIES", f"  DotNetUrl = '{d['download']}';",
                   f"  DesktopRuntimeMajor = '{d['major']}';", f"  WebView2Url = '{w['download']}';",
                   f"  WebView2Guid = '{w['registryGuid']}';", "  // END GENERATED DEPENDENCIES"])
parser = argparse.ArgumentParser()
parser.add_argument("--check", action="store_true")
args = parser.parse_args()
cpath = root / "src/Services/DependencyManifest.g.cs"
ipath = root / "installer/dependencies.iss"
iss = ipath.read_text(encoding="utf-8-sig")
pattern = r"  // BEGIN GENERATED DEPENDENCIES.*?  // END GENERATED DEPENDENCIES"
new_iss, count = re.subn(pattern, lambda _: block, iss, flags=re.S)
if count != 1:
    raise SystemExit("Missing or repeated installer manifest block")
if args.check:
    if cpath.read_text(encoding="utf-8") != cs or new_iss != iss:
        raise SystemExit("Dependency manifest projection drift")
    print("Dependency manifest: installer and runtime projections match")
else:
    cpath.write_text(cs, encoding="utf-8")
    ipath.write_text(new_iss, encoding="utf-8-sig")
