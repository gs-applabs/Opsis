"""Read-only export of exact Git source snapshots; never run historical code."""
import argparse
import hashlib
import io
import json
from pathlib import Path, PurePosixPath
import subprocess
import zipfile

SPECS = [
    ('opsis-r2', 'opsis', '194be61215aa558602e3a8db88c56e8031652400', 'addons/opsis-100/authoring/cinematic-engine-r2', '169f4d3588463a916bd26258d607fc85d17f94da', 15, 93503),
    ('opsis-r9', 'opsis', '194be61215aa558602e3a8db88c56e8031652400', 'addons/opsis-100/authoring/cinematic-engine-r9', '35d9180416ccc043f342ba3281179134353b1caa', 65, 431786),
    ('shared-canonical', 'shared', 'ec1377dd58874c9fd7746adc90274d555b3c5e42', 'tools/cinematic-engine', 'aaa3219530f1d9afc36e528f7c6c3bd66fcc1c4a', 333, 1378406),
]

def git(repo, *args):
    return subprocess.check_output(['git', '-C', str(repo), *args], timeout=30)


def export(repos, output, specs=SPECS):
    if output.exists() or output.is_symlink():
        raise ValueError('Choose a new source archive path')
    report = {'scope': 'Exact historical and canonical production source snapshots; review only, no execution, installation, new approval or rights clearance', 'snapshots': []}
    data = io.BytesIO()
    with zipfile.ZipFile(data, 'w', compression=zipfile.ZIP_DEFLATED) as z:
        names = set()
        for label, owner, ref, prefix, tree, count, size in specs:
            repo = repos[owner]
            if git(repo, 'rev-parse', ref + ':' + prefix).decode().strip() != tree:
                raise ValueError('Pinned source tree mismatch: ' + label)
            rows = []
            for record in git(repo, 'ls-tree', '-r', '-z', tree).split(b'\0'):
                if not record:
                    continue
                meta, name = record.split(b'\t', 1)
                mode, kind, oid = meta.decode('ascii').split()
                rel = name.decode('utf-8')
                path = PurePosixPath(rel)
                dest = label + '/' + rel
                if kind != 'blob' or mode not in ('100644', '100755') or path.is_absolute() or '..' in path.parts or '\\' in rel or dest.casefold() in names:
                    raise ValueError('Unsafe source path: ' + dest)
                names.add(dest.casefold())
                raw = git(repo, 'cat-file', 'blob', oid)
                if hashlib.sha1(('blob %d\0' % len(raw)).encode() + raw).hexdigest() != oid:
                    raise ValueError('Git blob mismatch: ' + dest)
                z.writestr(dest, raw)
                rows.append(dict(path=rel, gitBlob=oid, sha256=hashlib.sha256(raw).hexdigest(), bytes=len(raw), mode=mode))
            if len(rows) != count or sum(r['bytes'] for r in rows) != size:
                raise ValueError('Pinned source membership or size mismatch: ' + label)
            report['snapshots'].append(dict(label=label, repository=owner, commit=ref, prefix=prefix, tree=tree, files=rows))
        z.writestr('inventory.json', json.dumps(report, indent=2) + '\n')
    with zipfile.ZipFile(data) as z:
        if z.testzip() is not None:
            raise ValueError('ZIP CRC failure')
        for snap in report['snapshots']:
            for row in snap['files']:
                raw = z.read(snap['label'] + '/' + row['path'])
                if hashlib.sha256(raw).hexdigest() != row['sha256']:
                    raise ValueError('Archive readback mismatch')
    output.parent.mkdir(parents=True, exist_ok=True)
    with output.open('xb') as f:
        f.write(data.getvalue())
    return report


if __name__ == '__main__':
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--opsis', type=Path, required=True)
    p.add_argument('--shared', type=Path, required=True)
    p.add_argument('--output', type=Path, required=True)
    a = p.parse_args()
    result = export({'opsis': a.opsis, 'shared': a.shared}, a.output)
    print(json.dumps({s['label']: len(s['files']) for s in result['snapshots']}))
