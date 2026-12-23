#!/usr/bin/env python3
"""Read-only exact Weather recovery audit of ZIPs, including one nested ZIP level."""
import argparse
import hashlib
import json
from pathlib import Path
import tempfile
import zipfile

MAX_MEMBER = 512 * 1024**2
MAX_TOTAL = 2 * 1024**3
MAX_ENTRIES = 20000


def audit(archives, ledger):
    pins = ledger['items']
    if len(pins) != 10 or {r['id'] for r in pins} != {f'opsis-100-{i:03d}' for i in range(61, 71)}:
        raise ValueError('Unexpected Weather inventory')
    expected = {(r['bytes'], r['sha256']): r['id'] for r in pins}
    if len(expected) != 10 or any(r['ownerVisualApproval'] is not True or len(r['sha256']) != 64 for r in pins):
        raise ValueError('Invalid approval ledger')
    sizes = {k[0] for k in expected}
    matches, reports = {}, []
    for path in archives:
        report = {'archive': path.name, 'entries': 0, 'mediaEntries': 0, 'candidateHashes': 0, 'errors': []}
        budget = 0
        def scan(z, prefix, depth):
            nonlocal budget
            for info in z.infolist():
                report['entries'] += 1
                if report['entries'] > MAX_ENTRIES:
                    raise ValueError('ZIP entry limit exceeded')
                if info.is_dir():
                    continue
                label = prefix + info.filename
                suffix = Path(info.filename).suffix.lower()
                if suffix in ('.webm', '.mp4', '.mkv'):
                    report['mediaEntries'] += 1
                # Hash by size, not extension or filename, to find renamed originals.
                candidate = info.file_size in sizes
                nested = suffix == '.zip' and depth == 0
                if not (candidate or nested):
                    continue
                if info.file_size > MAX_MEMBER or budget + info.file_size > MAX_TOTAL:
                    report['errors'].append('Size limit: ' + label)
                    continue
                budget += info.file_size
                try:
                    if candidate:
                        with z.open(info) as s:
                            digest = hashlib.file_digest(s, 'sha256').hexdigest()
                        report['candidateHashes'] += 1
                        key = expected.get((info.file_size, digest))
                        if key:
                            matches.setdefault(key, []).append({'archive': path.name, 'member': label, 'sha256': digest, 'bytes': info.file_size})
                    if nested:
                        with tempfile.SpooledTemporaryFile(max_size=8*1024**2) as tmp, z.open(info) as s:
                            while chunk := s.read(1024**2):
                                tmp.write(chunk)
                            tmp.seek(0)
                            with zipfile.ZipFile(tmp) as inner:
                                scan(inner, label + '!', 1)
                except (OSError, RuntimeError, zipfile.BadZipFile, NotImplementedError) as exc:
                    report['errors'].append(label + ': ' + str(exc))
        try:
            with zipfile.ZipFile(path) as z:
                scan(z, '', 0)
        except (OSError, ValueError, zipfile.BadZipFile) as exc:
            report['errors'].append(str(exc))
        reports.append(report)
    return {'scope': 'exact byte identity only; not decode, rights or installer certification', 'expected': 10, 'matched': len(matches), 'missing': sorted(set(expected.values()) - set(matches)), 'matches': matches, 'archives': reports}


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--ledger', type=Path, required=True)
    p.add_argument('--report', type=Path, required=True)
    p.add_argument('archives', type=Path, nargs='+')
    a = p.parse_args()
    result = audit(a.archives, json.loads(a.ledger.read_text(encoding='utf-8-sig')))
    with a.report.open('x', encoding='utf-8') as stream:
        json.dump(result, stream, indent=2)
        stream.write('\n')
    print(json.dumps(result, indent=2))
    if any(r['errors'] for r in result['archives']):
        raise SystemExit(2)


if __name__ == '__main__':
    main()
