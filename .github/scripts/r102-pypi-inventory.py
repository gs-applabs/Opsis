"""Official public PyPI release inventory; no packages executed or installed."""
import json
from urllib.request import urlopen,Request
from pathlib import Path
import re
PACKAGES={'numpy':'2.5.5','scipy':'1.18.1','Pillow':'13.0.0','opencv-python':'5.1.0.95','trimesh':'5.2.2','torch':'2.15.0','diffusers':'0.43.0','transformers':'4.57.6','accelerate':'1.16.0','safetensors':'0.8.0','sentencepiece':'0.2.3','wgpu':'0.33.0'}
def candidate(filename,platform):
    if not filename.endswith('.whl'):return False
    _,python,abi,tag=filename[:-4].rsplit('-',3)
    if platform=='windows':platform_ok=tag=='any' or 'win_amd64' in tag.split('.')
    else:platform_ok=tag=='any' or any('manylinux' in x and x.endswith('_x86_64') for x in tag.split('.'))
    python_ok=any(p in ('py3','py315','cp315') or (abi=='abi3' and re.fullmatch(r'cp3\d+',p) and int(p[3:])<=15) for p in python.split('.'))
    return platform_ok and python_ok and not abi.endswith('t')
def main():
    report={'scope':'candidate wheel filenames and registry metadata only; not resolver or runtime certification','packages':[]}
    for name,version in PACKAGES.items():
        row={'name':name,'version':version}
        try:
            with urlopen(Request(f'https://pypi.org/pypi/{name}/{version}/json',headers={'User-Agent':'OPSIS-R102-dependency-inventory'}),timeout=25) as r:
                raw=r.read(8*1024*1024+1)
            if len(raw)>8*1024*1024:raise ValueError('metadata too large')
            j=json.loads(raw)
            if j['info']['version']!=version:raise ValueError('version mismatch')
            row['requiresPython']=j['info'].get('requires_python')
            row['requiresDist']=j['info'].get('requires_dist')
            for platform in ('windows','linux'):
                row[platform]=[{'filename':x['filename'],'sha256':x['digests']['sha256']} for x in j['urls'] if not x.get('yanked') and candidate(x['filename'],platform)]
            row['status']='metadata-read'
        except Exception as e:row['status']='error';row['error']=str(e)
        report['packages'].append(row)
        print(name,version,row['status'],len(row.get('windows',[])),len(row.get('linux',[])),flush=True)
    Path('r102-pypi-inventory.json').write_text(json.dumps(report,indent=2),encoding='utf-8')
    return int(any(x['status']=='error' or not x.get('windows') or not x.get('linux') for x in report['packages']))
if __name__=='__main__':raise SystemExit(main())
