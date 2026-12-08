"""Inventory shipped DLLs and enforce existing authoritative pins; no new trust roots."""
import argparse
import hashlib
import json
from pathlib import Path
import xml.etree.ElementTree as ET

def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest().upper()

def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--publish", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    root = Path(__file__).resolve().parents[1]
    ui_pin = ET.parse(root / "Opsis.csproj").getroot().find(".//OpsisCertifiedUiSha256").text.strip().upper()
    contract_pin = (root / "lib/contract.sha256").read_text().split()[0].upper()
    pins = {"Opsis.UI.dll": ui_pin, "OpsisNewsCrawler.Plugin.Abstractions.dll": contract_pin}
    entries, failures = [], []
    for path in sorted((root / "lib").glob("*.dll")):
        published = args.publish / path.name
        source_hash = digest(path)
        published_hash = digest(published) if published.is_file() else None
        pin = pins.get(path.name)
        if pin and (source_hash != pin or published_hash != pin):
            failures.append(path.name)
        entries.append({"file": path.name, "source_sha256": source_hash,
                        "published_sha256": published_hash, "expected_sha256": pin,
                        "classification": "existing-pin" if pin else "inventory-only"})
    if not set(pins).issubset({entry["file"] for entry in entries}):
        failures.append("pinned source file missing")
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps({"schema": 1, "entries": entries, "failures": failures}, indent=2) + "\n")
    print(f"Inventoried {len(entries)} shipped DLLs; existing pins: {len(pins)}; failures: {failures}")
    if failures:
        raise SystemExit(1)

if __name__ == "__main__":
    main()
