#!/usr/bin/env python3
"""Read-only search for the original AC03 Rome Tiber media and editable sources."""
import argparse
import hashlib
import json
import os
from pathlib import Path, PurePosixPath
import re
import tempfile
import zipfile

MEDIA = re.compile(r'^ac03-rome(?:-tiber)?(?:-v(?:10|11|12|13|14|16|17|18|19|20|21))?[-_.].*\.(?:webm|mp4|png|jpg|webp)$', re.I)
FOLDER = re.compile(r'^(?:opsis-)?ac03(?:-rome(?:-tiber)?)?(?:-v(?:10|11|12|13|14|16|17|18|19|20|21))?$', re.I)
MAX_MEMBER = 512 * 1024**2
MAX_ARCHIVE_BUDGET = 2 * 1024**3
MAX_ENTRIES = 100000


def candidate(name):
    p = PurePosixPath(str(name).replace('\\', '/'))
    if any(re.search(r'(?:^|[-_])v15(?:[-_.]|$)', part, re.I) for part in p.parts):
        return False
    if MEDIA.fullmatch(p.name):
        return True
    return any(FOLDER.fullmatch(re.sub(r'\.zip$', '', part, flags=re.I)) for part in p.parts[:-1]) and p.name.lower() in {
        'render.py', 'wheel3d.py', 'models.py', 'patch.py', 'qa-video.json', 'qa-contact.jpg', 'qa-v17-contact.jpg', 'qa-final-contact.jpg', 'qa-water-comparison.jpg', 'master.png', 'scene.blend', 'requirements.txt'}


def audit(roots):
    result = {'scope': 'filename candidates only, not owner approval or visual identity', 'matches': [], 'errors': [], 'filesSeen': 0, 'zipEntriesSeen': 0}
    seen = set()
    def record(label, size, stream):
        versions = re.findall(r'(?:^|[-_/!])v(10|11|12|13|14|16|17|18|19|20|21)(?=[-_.\/!]|$)', label.replace('\\', '/'), re.I)
        revision = 'V'+versions[-1] if versions else None
        disposition = {'V13': 'historical rejected', 'V14': 'historical rejected', 'V16': 'historical rejected', 'V17': 'historical rejected', 'V18': 'historical candidate', 'V19': 'historical candidate', 'V20': 'historical candidate', 'V21': 'approved revision; exact identity unverified'}.get(revision, 'historical candidate')
        result['matches'].append({'path': label, 'bytes': size, 'sha256': hashlib.file_digest(stream, 'sha256').hexdigest(), 'revision': revision, 'disposition': disposition})
    def archive(path):
        budget = 0
        entries = 0
        def scan(z, prefix, depth):
            nonlocal budget, entries
            for info in z.infolist():
                entries += 1
                result['zipEntriesSeen'] += 1
                if entries > MAX_ENTRIES:
                    raise ValueError('ZIP entry limit exceeded')
                if info.is_dir():
                    continue
                label = prefix + '!' + info.filename
                match = candidate(label.replace('!', '/'))
                nested = depth == 0 and info.filename.lower().endswith('.zip')
                if not (match or nested):
                    continue
                if info.file_size > MAX_MEMBER or budget + info.file_size > MAX_ARCHIVE_BUDGET:
                    result['errors'].append(label + ': size limit')
                    continue
                budget += info.file_size
                try:
                    with z.open(info) as s:
                        if match:
                            record(label, info.file_size, s)
                        elif nested:
                            with tempfile.SpooledTemporaryFile(max_size=8*1024**2) as tmp:
                                while chunk := s.read(1024**2):
                                    tmp.write(chunk)
                                tmp.seek(0)
                                with zipfile.ZipFile(tmp) as inner:
                                    scan(inner, label, 1)
                except (OSError, RuntimeError, ValueError, zipfile.BadZipFile, NotImplementedError) as e:
                    result['errors'].append(label + ': ' + str(e))
        with zipfile.ZipFile(path) as z:
            scan(z, str(path), 0)
    def visit(path):
        if path.is_symlink() or getattr(path, 'is_junction', lambda: False)() or not path.is_file():
            return
        path = path.resolve()
        if path in seen:
            return
        seen.add(path)
        result['filesSeen'] += 1
        try:
            if candidate(path):
                with path.open('rb') as s:
                    record(str(path), path.stat().st_size, s)
            elif path.suffix.lower() == '.zip':
                archive(path)
        except (OSError, RuntimeError, ValueError, zipfile.BadZipFile, NotImplementedError) as e:
            result['errors'].append(str(path) + ': ' + str(e))
    for root in roots:
        if not root.exists():
            result['errors'].append(str(root) + ': missing root')
        elif root.is_file():
            visit(root)
        elif not root.is_symlink() and not getattr(root, 'is_junction', lambda: False)():
            for folder, dirs, names in os.walk(root, followlinks=False, onerror=lambda e: result['errors'].append(str(e))):
                dirs[:] = [d for d in dirs if not (Path(folder)/d).is_symlink() and not getattr(Path(folder)/d, 'is_junction', lambda: False)()]
                for name in names:
                    visit(Path(folder)/name)
    return result


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('roots', type=Path, nargs='+')
    p.add_argument('--report', type=Path, required=True)
    a = p.parse_args()
    r = audit(a.roots)
    with a.report.open('x', encoding='utf-8') as s:
        json.dump(r, s, indent=2, ensure_ascii=False)
        s.write('\n')
    print(f"Candidates: {len(r['matches'])}; files: {r['filesSeen']}; ZIP entries: {r['zipEntriesSeen']}; errors: {len(r['errors'])}")
    return 2 if r['errors'] else 0


if __name__ == '__main__':
    raise SystemExit(main())
