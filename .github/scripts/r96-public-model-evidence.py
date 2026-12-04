"""Read-only public dependency inventory in a disposable CI VM. Never execute/extract model archives."""
import hashlib
import json
from pathlib import Path, PurePosixPath
import re
import stat
import tempfile
import time
from urllib.parse import urlparse
from urllib.request import Request, urlopen
import zipfile

# Pin full source revision and exact official asset ID, separately per platform.
MODELS = [
    ('rife-linux','nihui/rife-ncnn-vulkan','20221029','a7532fc3f9f8f008cd6eecd6f2ffe2a9698e0cf7','rife-ncnn-vulkan-20221029-ubuntu.zip',82696402),
    ('rife-windows','nihui/rife-ncnn-vulkan','20221029','a7532fc3f9f8f008cd6eecd6f2ffe2a9698e0cf7','rife-ncnn-vulkan-20221029-windows.zip',82696426),
    ('realesrgan-linux','xinntao/Real-ESRGAN','v0.2.5.0','685d429c81888252bdb10f56c7754baededc3823','realesrgan-ncnn-vulkan-20220424-ubuntu.zip',63494485),
    ('realesrgan-windows','xinntao/Real-ESRGAN','v0.2.5.0','685d429c81888252bdb10f56c7754baededc3823','realesrgan-ncnn-vulkan-20220424-windows.zip',63494469),
]
MAX_ARCHIVE=768*1024**2
MAX_EXPANDED=2*1024**3
HEADERS={'User-Agent':'OPSIS-public-dependency-review','Accept':'application/json'}

def fetch_json(url):
    with urlopen(Request(url,headers=HEADERS),timeout=30) as r:
        if urlparse(r.url).scheme!='https':raise ValueError('insecure redirect')
        raw=r.read(8*1024**2+1)
    if len(raw)>8*1024**2:raise ValueError('metadata budget')
    return json.loads(raw)

def download(url,dest,expected):
    h=hashlib.sha256();n=0;end=time.monotonic()+180
    with urlopen(Request(url,headers={'User-Agent':HEADERS['User-Agent']}),timeout=30) as r,dest.open('xb') as f:
        if urlparse(r.url).scheme!='https':raise ValueError('insecure redirect')
        while True:
            if time.monotonic()>end:raise TimeoutError('download deadline')
            data=r.read(1024**2)
            if not data:break
            n+=len(data)
            if n>expected or n>MAX_ARCHIVE:raise ValueError('download budget')
            h.update(data);f.write(data)
    if n!=expected:raise ValueError('download size mismatch')
    return h.hexdigest()

def inventory(path):
    files=[];seen=set();total=0
    with zipfile.ZipFile(path) as z:
        if not 0<len(z.infolist())<=4000:raise ValueError('archive entry count')
        for entry in z.infolist():
            name=entry.filename;parts=PurePosixPath(name).parts
            if (not name or name.startswith('/') or '\\' in name or ':' in name or '..' in parts
                    or any(ord(c)<32 for c in name) or name.rstrip('/').casefold() in seen):
                raise ValueError('unsafe archive inventory path')
            seen.add(name.rstrip('/').casefold())
            mode=(entry.external_attr>>16)&0xffff
            if stat.S_ISLNK(mode) or entry.external_attr&0x400 or entry.flag_bits&1:raise ValueError('linked/encrypted archive entry')
            if entry.is_dir():continue
            total+=entry.file_size
            if total>MAX_EXPANDED:raise ValueError('expanded archive budget')
            h=hashlib.sha256();n=0
            with z.open(entry) as f:
                while data:=f.read(1024**2):
                    n+=len(data)
                    if n>entry.file_size:raise ValueError('entry size mismatch')
                    h.update(data)
            if n!=entry.file_size:raise ValueError('entry size mismatch')
            files.append({'path':name,'bytes':n,'sha256':h.hexdigest()})
    return files

def inspect(root,spec):
    kind,repo,tag,revision,asset_name,asset_id=spec
    api='https://api.github.com/repos/'+repo
    rel=fetch_json(api+'/releases/tags/'+tag)
    commit=fetch_json(api+'/commits/'+tag)['sha']
    if rel['tag_name']!=tag or not re.fullmatch('[a-f0-9]{40}',commit) or commit!=revision:
        raise ValueError('release identity mismatch')
    assets=[a for a in rel['assets'] if a['name']==asset_name]
    if len(assets)!=1 or assets[0]['id']!=asset_id:raise ValueError('expected unique official release archive')
    asset=assets[0];url=asset['browser_download_url'];size=asset['size']
    if url!='https://github.com/'+repo+'/releases/download/'+tag+'/'+asset_name or type(size) is not int or not 0<size<=MAX_ARCHIVE:
        raise ValueError('official asset identity or size mismatch')
    with tempfile.TemporaryDirectory(dir=root) as tmp:
        path=Path(tmp)/asset_name;sha=download(url,path,size)
        published=asset.get('digest')
        if published and published!='sha256:'+sha:raise ValueError('published digest mismatch')
        files=inventory(path)
    model_files=[x for x in files if x['path'].lower().endswith(('.param','.bin'))]
    if not any(x['path'].lower().endswith('.param') for x in model_files) or not any(x['path'].lower().endswith('.bin') for x in model_files):
        raise ValueError('missing model files')
    return {'kind':kind,'repository':repo,'tag':tag,'sourceCommit':commit,'assetId':asset['id'],'url':url,'archiveBytes':size,'archiveSHA256':sha,'publishedDigest':published,'independentPublishedDigestMatched':bool(published),'fileCount':len(files),'modelFileCount':len(model_files),'licenseCandidates':[x for x in files if 'license' in x['path'].lower() or 'copying' in x['path'].lower()],'files':files,'licenseReviewed':False,'executed':False,'redistributionApproved':False}

def main():
    root=Path.cwd()
    report={'scope':'public upstream archive byte inventory only; no model execution, no installer rights approval','reports':[],'errors':[]}
    for spec in MODELS:
        try:
            d=inspect(root,spec);report['reports'].append(d)
            print(json.dumps({k:v for k,v in d.items() if k!='files'}),flush=True)
        except Exception as e:
            report['errors'].append({'kind':spec[0],'error':str(e)})
            print(spec[0],str(e),flush=True)
    try:
        d=fetch_json('https://huggingface.co/api/models/Lightricks/LTX-Video-0.9.5?blobs=true')
        report['ltxRemoteMetadata']={'id':d.get('id'),'revision':d.get('sha'),'files':[{'path':x.get('rfilename'),'bytes':x.get('size'),'lfsSHA256':(x.get('lfs') or {}).get('sha256')} for x in d.get('siblings',[])],'actualSnapshotDownloaded':False,'licenseReviewed':False,'inferenceCertified':False}
        print('LTX metadata revision',d.get('sha'),flush=True)
    except Exception as e:report['errors'].append({'kind':'ltx-metadata','error':str(e)})
    with (root/'r96-public-model-evidence.json').open('x',encoding='utf-8') as f:json.dump(report,f,indent=2);f.write('\n')
    return 1 if report['errors'] else 0

if __name__=='__main__':raise SystemExit(main())
