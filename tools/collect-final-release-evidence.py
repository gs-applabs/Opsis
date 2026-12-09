#!/usr/bin/env python3
"""Read-only, exact-source final evidence collector. Never publishes a release."""
import hashlib
import json
import os
from pathlib import Path, PurePosixPath
import re
import subprocess
import sys
import tempfile
import time
from urllib.parse import urlencode
import zipfile

EXPECTED = (
    "Opsis 3.0.0.3620 pre-release full integration validation",
    "Opsis 3.0 RC exhaustive Windows VM audit",
    "Opsis 3.0 RC installer Windows VM E2E",
    "3600 native Containers recovery gate",
    "Opsis RC plugin compatibility",
    "SDK2 worker and Windows VM certification candidate",
    "Opsis 2.8 versus 3.0 RC resource comparison",
)
INSTALLER = EXPECTED[2]
OS = ("windows-2022", "windows-2025")
EXE = "OpsisSetup-3.0.0.3620.exe"
UPGRADE = ("upgradeFrom2802511", "upgradeFrom3003200", "upgradeFrom3003600", "failedUpgradeRollback")
MAX_ARCHIVE = 250 * 1024 * 1024
MAX_EXE = 150 * 1024 * 1024

def require(condition, message):
    if not condition:
        raise ValueError(message)

def sha(stream):
    h = hashlib.sha256()
    for block in iter(lambda: stream.read(1024 * 1024), b""):
        h.update(block)
    return h.hexdigest()

def validate_installer(archive, source, runner):
    with zipfile.ZipFile(archive) as z:
        entries = [p for p in z.infolist() if not p.is_dir()]
        expected = {EXE, EXE + ".sha256", "rc-installer-build.json"}
        names = {PurePosixPath(p.filename).name: p for p in entries}
        require(len(entries) == 3 and set(names) == expected, "Unexpected RC artifact members")
        require(0 < names[EXE].file_size <= MAX_EXE, "RC EXE quota")
        require(0 < names[EXE + ".sha256"].file_size <= 4096, "Checksum quota")
        require(0 < names["rc-installer-build.json"].file_size <= 16384, "Manifest quota")
        for p in entries:
            require(not PurePosixPath(p.filename).is_absolute() and ".." not in PurePosixPath(p.filename).parts
                    and "\\" not in p.filename, "Invalid archive member path")
        row = json.loads(z.read(names["rc-installer-build.json"]).decode("utf-8-sig"))
        require(row.get("commit") == source and row.get("sourceHead") == source, "Manifest source differs")
        require(row.get("runner") == runner and row.get("version") == "3.0.0.3620"
                and row.get("channel") == "RC3620", "Manifest identity differs")
        require(all(row.get(k) == "pass" for k in ("install", "reinstall", "uninstall")), "Incomplete installer tests")
        require(row.get("file") == EXE and row.get("bytes") == names[EXE].file_size, "Manifest length differs")
        require(all(row.get(k) == "pass" for k in UPGRADE), "Incomplete upgrade/rollback tests")
        with z.open(names[EXE]) as f:
            actual = sha(f)
        require(row.get("sha256") == actual, "Installer SHA256 differs")
        fields = z.read(names[EXE + ".sha256"]).decode("ascii").strip().split()
        require(fields == [actual, EXE], "Checksum sidecar differs")
        return {"sha256": actual, "bytes": row["bytes"], "runner": runner,
                "install": "pass", "reinstall": "pass", "uninstall": "pass",
                **{k: "pass" for k in UPGRADE}}

def choose_runs(rows, source):
    selected = {}
    for row in rows:
        name = row.get("name")
        if name not in EXPECTED or row.get("head_sha") != source or row.get("event") != "push":
            continue
        if name not in selected or row["id"] > selected[name]["id"]:
            selected[name] = {k: row.get(k) for k in
                              ("id", "name", "head_sha", "status", "conclusion", "html_url", "run_attempt")}
    return selected

def api(path):
    result = subprocess.run(["gh", "api", path], check=True, capture_output=True, timeout=60)
    return json.loads(result.stdout)

def snapshot(report, output):
    output.parent.mkdir(parents=True, exist_ok=True)
    stage = output.with_suffix(".tmp")
    stage.write_text(json.dumps(report, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    stage.replace(output)

def collect():
    repo = os.environ["GITHUB_REPOSITORY"]
    source = os.environ["GITHUB_SHA"]
    require(repo == "gs-applabs/Opsis" and re.fullmatch(r"[a-f0-9]{40}", source), "Unexpected repository or commit")
    output = Path("final-evidence/FINAL-RELEASE-STATUS.json")
    road = json.loads(Path("docs/SOURCE-CONSOLIDATION.json").read_text(encoding="utf-8-sig"))
    # Retain U142 historical evidence; use the current explicit blocker ledger
    # when the consolidated source contains U149.
    ledger = road.get("u149", road["u142"])
    holds = ledger["releaseBlockers"]
    require(isinstance(holds, list) and holds, "Explicit release blocker list missing")
    report = {"schema": 1, "source": source, "repository": repo, "version": "3.0.0.3620",
              "status": "INCOMPLETE", "releaseAuthorized": False, "finalCertification": False,
              "blockers": holds, "expectedWorkflows": list(EXPECTED), "workflows": {},
              "installerArtifacts": [], "errors": []}
    snapshot(report, output)
    try:
        # Bounded collection; all CI work runs on GitHub, no user-side BAT.
        deadline = time.monotonic() + 180 * 60
        while True:
            query = urlencode({"head_sha": source, "event": "push", "per_page": 100})
            try:
                rows = api(f"repos/{repo}/actions/runs?{query}")["workflow_runs"]
                report["workflows"] = choose_runs(rows, source)
            except (subprocess.SubprocessError, OSError, ValueError, KeyError) as exc:
                print("Transient Actions query failure:", type(exc).__name__, flush=True)
            selected = report["workflows"]
            print("Exact-source gates:", {n: (r["status"], r["conclusion"]) for n,r in selected.items()}, flush=True)
            snapshot(report, output)
            if set(selected) == set(EXPECTED) and all(r["status"] == "completed" for r in selected.values()):
                break
            if time.monotonic() >= deadline:
                report["errors"].append("Timed out collecting all seven exact-source terminal workflow results")
                break
            time.sleep(60)

        install = report["workflows"].get(INSTALLER, {})
        if install.get("conclusion") == "success":
            artifacts = api(f"repos/{repo}/actions/runs/{install['id']}/artifacts?per_page=100")["artifacts"]
            for runner in OS:
                name = "Opsis-3.0.0.3620-RC3620-Installer-" + runner
                try:
                    matches = [a for a in artifacts if a.get("name") == name and not a.get("expired")]
                    require(len(matches) == 1, "Expected one unexpired RC installer artifact")
                    a = matches[0]
                    digest = a.get("digest") or ""
                    require(re.fullmatch(r"sha256:[a-f0-9]{64}", digest), "Artifact digest absent or invalid")
                    require(0 < a["size_in_bytes"] <= MAX_ARCHIVE, "Artifact archive quota")
                    with tempfile.TemporaryDirectory() as td:
                        archive = Path(td) / "installer.zip"
                        with archive.open("wb") as f:
                            subprocess.run(["gh","api",f"repos/{repo}/actions/artifacts/{a['id']}/zip"],
                                           stdout=f, check=True, timeout=240)
                        require(archive.stat().st_size == a["size_in_bytes"], "Artifact archive length differs")
                        with archive.open("rb") as f:
                            require("sha256:" + sha(f) == digest, "Artifact archive digest differs")
                        row = validate_installer(archive, source, runner)
                    row.update({"artifact": a["id"], "run": install["id"], "artifactSha256": digest,
                                "url": f"https://github.com/{repo}/actions/runs/{install['id']}/artifacts/{a['id']}"})
                    report["installerArtifacts"].append(row)
                except (ValueError, KeyError, OSError, subprocess.SubprocessError, zipfile.BadZipFile) as exc:
                    report["errors"].append(f"{runner} installer evidence: {type(exc).__name__}: {exc}")
        else:
            report["errors"].append("Exact-source installer workflow has not passed")
        report["allSevenCiPassed"] = (set(report["workflows"]) == set(EXPECTED) and
             all(r["status"] == "completed" and r["conclusion"] == "success" for r in report["workflows"].values()))
        report["bothRcInstallersVerified"] = len(report["installerArtifacts"]) == 2
        report["automatedEvidenceComplete"] = report["allSevenCiPassed"] and report["bothRcInstallersVerified"]
        # Explicit source-resolution records are not a substitute for exact-head
        # integration and asset publishing. Resolve only these conditional holds
        # when the corresponding exact-source workflow passed.
        for hold in report["blockers"]:
            if hold.get("status") != "PENDING_EXACT_CI":
                continue
            gate = hold.get("requiredWorkflow")
            if gate in EXPECTED and report["workflows"].get(gate, {}).get("conclusion") == "success":
                hold["status"] = "RESOLVED_SCOPED"
        report["openBlockerIds"] = [h["id"] for h in report["blockers"] if h.get("status") != "RESOLVED_SCOPED"]
        # RC integrity is not full product approval. Keep explicit holds even
        # when every feasible automated check succeeds; no automatic release.
        report["status"] = "BLOCKED" if not report["errors"] else "INCOMPLETE"
    except Exception as exc:
        report["errors"].append(f"Collector failed: {type(exc).__name__}: {exc}")
        report["status"] = "INCOMPLETE"
    finally:
        snapshot(report, output)
        print(json.dumps(report, indent=2, ensure_ascii=False), flush=True)
    return 1

def self_test():
    source = "a" * 40
    with tempfile.TemporaryDirectory() as td:
        p = Path(td) / "fixture.zip"
        payload = b"synthetic test only"
        digest = hashlib.sha256(payload).hexdigest()
        row = {"commit": source, "sourceHead": source, "runner": OS[0], "version": "3.0.0.3620",
               "channel": "RC3620", "install": "pass", "reinstall": "pass", "uninstall": "pass",
               "file": EXE, "bytes": len(payload), "sha256": digest, **{k: "pass" for k in UPGRADE}}
        def write():
            with zipfile.ZipFile(p, "w") as z:
                z.writestr(EXE, payload)
                z.writestr(EXE + ".sha256", digest + "  " + EXE)
                z.writestr("rc-installer-build.json", json.dumps(row))
        write()
        require(validate_installer(p, source, OS[0])["sha256"] == digest, "Valid fixture refused")
        for key, wrong in (("commit","b"*40), ("sourceHead","b"*40), ("runner",OS[1]),
                           ("sha256","0"*64), ("uninstall","fail"), ("bytes",0),
                           *((k, None) for k in UPGRADE)):
            previous = row[key]; row[key] = wrong; write()
            try:
                validate_installer(p, source, OS[0])
            except ValueError:
                pass
            else:
                raise AssertionError("Invalid fixture admitted: " + key)
            row[key] = previous
    name = EXPECTED[0]
    rows = [{"name":name,"id":1,"head_sha":source,"event":"push"},
            {"name":name,"id":2,"head_sha":"b"*40,"event":"push"},
            {"name":name,"id":3,"head_sha":source,"event":"pull_request"},
            {"name":name,"id":4,"head_sha":source,"event":"push"}]
    require(choose_runs(rows, source)[name]["id"] == 4, "Source/event selection failed")
    print("PASS final evidence collector positive, nine negative and exact-source fixtures")
    return 0

if __name__ == "__main__":
    sys.exit(self_test() if "--self-test" in sys.argv else collect())
