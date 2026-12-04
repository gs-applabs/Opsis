"""Reconstruct the approved intro, verifying its immutable digest."""
import hashlib
import pathlib
import sys
import tempfile
import os

root = pathlib.Path(__file__).resolve().parent
expected = "398e8564ff27401011067a1f29bffa9c7ce134e6d30caf4b62ff2fd5f970daa6"

def read_part(path, size):
    with path.open("rb") as stream:
        part = stream.read(size + 1)
    if len(part) != size:
        raise ValueError(f"Invalid part length: {path.name}")
    return part

def main():
    if len(sys.argv) != 2:
        raise SystemExit("Usage: python assemble_master.py output.webm")
    assemble(pathlib.Path(sys.argv[1]).resolve())

def assemble(output):
    data = bytearray()
    for i in range(10):
        data.extend(read_part(root / "master" / f"intro.{i:03}.part",
                              316840 if i == 9 else 375000))
    if hashlib.sha256(data).hexdigest() != expected:
        raise SystemExit("Invalid approved intro SHA-256")
    output.parent.mkdir(parents=True, exist_ok=True)
    temporary = None
    try:
        with tempfile.NamedTemporaryFile(dir=output.parent, delete=False) as file:
            temporary = pathlib.Path(file.name)
            file.write(data)
        os.replace(temporary, output)
    finally:
        if temporary is not None:
            temporary.unlink(missing_ok=True)
    print(expected, output)

if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError) as exc:
        raise SystemExit(str(exc))
