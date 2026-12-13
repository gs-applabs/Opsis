#!/usr/bin/env python3
"""Development 3750 consistency audit, not a physical or semantic certification."""
import argparse
import collections
import json
import pathlib
import re
import subprocess
import sys
import xml.etree.ElementTree as ET

ROOT = pathlib.Path(__file__).resolve().parents[1]
MINIMUM = 26100
TEXT = {".cs", ".csproj", ".props", ".targets", ".iss", ".ps1", ".bat", ".cmd",
        ".json", ".yml", ".yaml", ".md", ".xml", ".manifest", ".js", ".cjs", ".ts",
        ".html", ".cpp", ".h", ".py", ".txt", ".css", ".xaml", ".ini"}
PATTERNS = {
    "legacy_build_or_os": re.compile(r"\b(?:19041|22000|22621|22631)\b|Windows\s+10\b|Windows\s+11\s+2[123]H2\b", re.I),
    "explicit_platform_gate": re.compile(r"IsWindowsVersionAtLeast|Supports(?:Product)?Build|MinimumBuild|MinVersion|SupportedOSPlatform"),
    "version_literal": re.compile(r"\b(?:2|3)\.\d+\.\d+\.\d+\b"),
    "unfinished_marker": re.compile(r"\b(?:TODO|FIXME|NotImplementedException)\b|\(planned\)", re.I),
    "silent_exception": re.compile(r"\bcatch\s*\{\s*\}"),
}
ACTIVE_LEGACY_GATE = re.compile(
    r"IsWindowsVersionAtLeast\s*\(\s*10\s*,\s*0\s*,\s*(?:19041|22000|22621|22631)\b"
    r"|SupportsBuild\s*\([^;\n]*,\s*(?:19041|22000|22621|22631)\s*\)"
    r"|WindowsBuild\s*[<>=!]+\s*(?:19041|22000|22621|22631)\b")
parser = argparse.ArgumentParser()
parser.add_argument("--report", type=pathlib.Path, required=True)
args = parser.parse_args()
errors = []
counts = collections.Counter()
findings = []
skipped = []
files = subprocess.check_output(["git", "ls-files", "-z"], cwd=ROOT).decode("utf-8").split("\0")
files = [p for p in files if p]
source = {}
for path in files:
    full = ROOT / path
    if full.suffix.lower() not in TEXT:
        counts["nontext"] += 1
        continue
    try:
        # Never follow repository symlinks or read unbounded binary assets.
        if full.is_symlink() or full.stat().st_size > 16 * 1024 * 1024:
            raise ValueError("linked or oversized file")
        text = full.read_text(encoding="utf-8-sig")
    except (OSError, UnicodeError, ValueError) as exc:
        skipped.append({"path": path, "reason": str(exc)})
        if path.startswith("src/") and path.endswith(".cs"):
            errors.append("Unreadable active source: " + path)
        continue
    counts["text_scanned"] += 1
    active = path.startswith("src/") and path.endswith(".cs")
    if active:
        counts["active_csharp"] += 1
        source[path] = text
    for line_no, line in enumerate(text.splitlines(), 1):
        for kind, pattern in PATTERNS.items():
            if pattern.search(line):
                counts[kind] += 1
                findings.append({"kind": kind, "path": path, "line": line_no, "text": line.strip()[:300]})
        if active and not line.lstrip().startswith(("//", "*")) and ACTIVE_LEGACY_GATE.search(line):
            errors.append(f"{path}:{line_no}: stale active platform gate")

def require(ok, message):
    if not ok:
        errors.append(message)

def read(path):
    return (ROOT / path).read_text(encoding="utf-8-sig")

platform = read("src/Services/WindowsPlatformCapabilities.cs")
require(bool(re.search(r"MinimumProductBuild\s*=\s*26100\s*;", platform)), "Product platform floor must be 26100")
require("SupportsProductBuild(CurrentBuild)" in platform and "Architecture.X64" in platform, "Host admission must enforce build and x64")
require("WindowsPlatformCapabilities.IsSupportedHost" in read("src/Program.cs"), "Normal startup guard missing")
installer = read("installer.iss")
require(bool(re.search(r"(?m)^MinVersion=10\.0\.26100\s*$", installer)), "Installer minimum build mismatch")
require("#define MyAppVersion GetFileVersion(" in installer and "AppVersion={#MyAppVersion}" in installer, "Installer release identity must come from published executable")
version = ET.fromstring(read("Version.props")).findtext(".//OpsisAppVersion")
require(bool(version and re.fullmatch(r"\d+\.\d+\.\d+\.\d+", version)), "Invalid canonical application version")
require(json.loads(read("suite/ecosystem-lock.json"))["host"] == version, "Ecosystem host version differs from canonical app version")
require(json.loads(read("suite/plugin-compatibility.json"))["releaseTarget"] == version, "Plugin target version differs from canonical app version")
project = read("Opsis.csproj")
require('Import Project="Version.props"' in project, "Application does not import canonical release identity")
registry = read("src/Services/OpsisModCore.cs")
ids = re.findall(r'new ModuleDefinition\("([^"]+)"', registry)
require(len(ids) == 48 and len(set(ids)) == 48, "Module catalog count/identity mismatch")
require("int MinimumBuild = WindowsPlatformCapabilities.MinimumProductBuild" in registry, "Module admission must share product floor")
preview_ids = re.findall(r'\["([^"]+)"\]\s*=', read("src/Services/OpsisModulePreview.cs"))
require(len(preview_ids) == len(set(preview_ids)) and set(preview_ids) == set(ids),
        "Module preview coverage differs from canonical module identities")
switcher = read("src/Services/OpsisFeatureSwitcher.cs")
switch_ids = re.findall(r'"([a-z][a-z.-]+)"', switcher.split("Switchable { get; }", 1)[1].split("};", 1)[0])
require(len(switch_ids) == len(set(switch_ids)) and set(switch_ids) <= set(ids),
        "Feature adapter ids diverge from canonical catalog")
require("OpsisFeatureSwitcher.InspectCompatibility()" in read("src/UI/MainWindow.ModulePreview.cs"),
        "Module compatibility UI bypasses effective adapter state")
require("TryParseStableReleaseTag(tag" in read("src/Services/UpdateCheckService.cs"),
        "Stable updater must not normalize prerelease tags into stable releases")
require("VersionedSetupName" in read("src/Services/UpdateCheckService.cs") and
        "ResolveSetupAssetName" in read("src/Services/UpdateInstallerService.cs"), "Installer filename and updater admission diverge")
apps = json.loads(read("suite/apps.json"))
opsis = next(a for a in apps["apps"] if a["id"] == "opsis")
require(bool(version and re.fullmatch(opsis["installerAsset"], "OpsisSetup-" + version + ".exe")),
        "Ecosystem catalog does not recognize current installer output")
for path in (".github/workflows/3750-core-foundation.yml", ".github/workflows/3750-installer-upgrade.yml"):
    require("os: [windows-2025]" in read(path), f"{path}: unsupported hosted installer/test matrix")
for path in ("README.md", "README-EL.md"):
    require("26100" in read(path) and "24H2" in read(path), f"{path}: current development support notice missing")
report = {"scope": "tracked textual files; active C# platform gates and release invariants; review-only markers are not defects by themselves",
          "tracked_files": len(files), "counts": dict(counts), "skipped_text": skipped,
          "errors": errors, "review_findings": findings, "version": version,
          "minimum_product_build": MINIMUM, "physical_qa": "not performed"}
args.report.parent.mkdir(parents=True, exist_ok=True)
args.report.write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
print(json.dumps({k: report[k] for k in ("tracked_files", "counts", "errors", "version", "minimum_product_build")}, ensure_ascii=True))
sys.exit(1 if errors else 0)
