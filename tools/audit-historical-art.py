"""Verify historical artwork bytes, never certify historical visual fidelity."""
import argparse
import collections
import hashlib
import json
from pathlib import Path, PurePosixPath
import struct
import zipfile
import zlib

ERAS = ('XP', 'Vista', '7', '8', '10', '11')
SIZES = (16, 24, 32, 48, 96, 256)
ROLES = ('documents', 'pictures', 'music', 'downloads', 'recent', 'computer', 'network', 'control', 'devices', 'defaults', 'settings', 'search', 'run', 'opsis', 'folder', 'folder-open', 'drive', 'recycle-empty', 'recycle-full', 'desktop', 'back', 'forward', 'up', 'refresh', 'new-folder', 'rename', 'copy', 'paste', 'move', 'file', 'file-image', 'file-audio', 'file-video', 'file-archive', 'file-app', 'file-text', 'file-link')


def require(condition, message):
    if not condition:
        raise ValueError(message)


def png_size(data):
    require(data[:8] == b'\x89PNG\r\n\x1a\n', 'Invalid PNG signature')
    offset = 8
    size = None
    idat = False
    while offset + 12 <= len(data):
        length, kind = struct.unpack_from('>I4s', data, offset)
        end = offset + length + 12
        require(end <= len(data), 'Truncated PNG chunk')
        body = data[offset+8:end-4]
        checksum = struct.unpack_from('>I', data, end-4)[0]
        require(zlib.crc32(kind + body) & 0xffffffff == checksum, 'PNG CRC mismatch')
        if offset == 8:
            require(kind == b'IHDR' and length == 13, 'Missing PNG header')
            size = struct.unpack_from('>II', body)
            require(all(0 < n <= 8192 for n in size), 'Invalid PNG dimensions')
        if kind == b'IDAT':
            idat = True
        if kind == b'IEND':
            require(length == 0 and end == len(data) and idat, 'Incomplete PNG or trailing bytes')
            return size
        offset = end
    raise ValueError('Missing IEND')


def audit(read, names, expected_commit):
    require(len(names) == len(set(names)), 'Duplicate artifact paths')
    manifest = json.loads(read('manifest.json'))
    require(manifest.get('schema') in (2, 3), 'Expected schema 2 or 3')
    require(manifest.get('sourceCommit') == expected_commit, 'Wrong source commit')
    require(manifest.get('visualAcceptance') == 'Not reviewed', 'Unexpected visual certification claim')
    require(tuple(manifest['eras']) == ERAS and tuple(manifest['sizes']) == SIZES and tuple(manifest['roles']) == ROLES, 'Unexpected icon catalog')
    expected = {(e, r, s): f'icons/{e}/{s}/{r}.png' for e in ERAS for r in ROLES for s in SIZES}
    samples = manifest['samples']
    require(manifest['count'] == len(expected) == len(samples), 'Wrong sample count')
    seen = set()
    hashes = collections.defaultdict(list)
    for sample in samples:
        key = (sample['Era'], sample['Role'], sample['Size'])
        require(key in expected and key not in seen and expected[key] == sample['Path'], 'Invalid or duplicate sample identity')
        seen.add(key)
        data = read(expected[key])
        digest = hashlib.sha256(data).hexdigest()
        require(digest == sample['Sha256'], 'Hash mismatch: ' + expected[key])
        require(png_size(data) == (key[2], key[2]), 'Dimension mismatch: ' + expected[key])
        hashes[key[1], key[2], digest].append(key[0])
    def canonical(group):
        return (group['role'], group['size'], group['sha256'], tuple(sorted(group['eras'])))
    shared = {(role, side, digest, tuple(sorted(eras))) for (role, side, digest), eras in hashes.items() if len(eras) > 1}
    recorded = [canonical(g) for g in manifest['sameArt']]
    require(set(recorded) == shared and len(recorded) == len(shared), 'Shared-art report mismatch')
    roles = {f'compare/{role}.png' for role in ROLES}
    controls = {f'controls-{era}.png' for era in ERAS}
    require(set(manifest['roleSheets']) == roles and len(manifest['roleSheets']) == len(roles), 'Role sheet inventory mismatch')
    require(set(manifest['controlSheets']) == controls and len(manifest['controlSheets']) == len(controls), 'Control sheet inventory mismatch')
    sheets = roles | controls | {f'icons-{era}-{side}.png' for era in ERAS for side in SIZES} | {'aero-reflection-swatches.png'}
    if manifest['schema'] == 3:
        extra = {'win8-win10-ribbon-tabs.png': (360, 108), 'win11-command-glyphs.png': (810, 80)}
        require(manifest.get('commandSheets') == sorted(extra), 'Command sheet inventory mismatch')
        for sheet, dimensions in extra.items():
            require(png_size(read(sheet)) == dimensions, 'Command sheet dimensions: ' + sheet)
        sheets |= set(extra)
    for sheet in sorted(sheets):
        png_size(read(sheet))
    pngs = {name for name in names if name.lower().endswith('.png')}
    require(pngs == set(expected.values()) | sheets, 'Unexpected or missing PNG paths')
    return {'sourceCommit': expected_commit, 'icons': len(expected), 'roleSheets': len(roles), 'eraSizeSheets': len(ERAS)*len(SIZES), 'controlSheets': len(controls), 'sharedArtGroups': len(shared), 'integrity': 'PASS', 'historicalFidelity': 'NOT_REVIEWED'}


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('source', type=Path)
    p.add_argument('--commit', required=True)
    p.add_argument('--output', type=Path)
    args = p.parse_args()
    if args.source.is_dir():
        root = args.source.resolve()
        names = [x.relative_to(root).as_posix() for x in root.rglob('*') if x.is_file()]
        def read(name):
            path = (root / PurePosixPath(name)).resolve()
            require(path.is_relative_to(root) and path.is_file(), 'Invalid artifact file: ' + name)
            return path.read_bytes()
        result = audit(read, names, args.commit)
    else:
        with zipfile.ZipFile(args.source) as archive:
            names = [entry.filename for entry in archive.infolist() if not entry.is_dir()]
            result = audit(archive.read, names, args.commit)
    rendered = json.dumps(result, indent=2)
    if args.output:
        args.output.write_text(rendered+'\n', encoding='utf-8')
    print(rendered)


if __name__ == '__main__':
    main()
