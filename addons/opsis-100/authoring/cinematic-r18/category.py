import hashlib,io,json,re,subprocess,sys,zipfile,shutil,html
from pathlib import Path
from urllib.parse import urlencode
from urllib.request import Request,urlopen
ROOT=Path(__file__).parent
P=ROOT.parent
OUT=Path('out')
def sha(b):return hashlib.sha256(b).hexdigest()
def get(a,d):
    b=subprocess.check_output(['gh','api','repos/gs-applabs/Opsis/actions/artifacts/'+str(a)+'/zip'])
    assert sha(b)==d.removeprefix('sha256:'),(a,'archive digest mismatch')
    return zipfile.ZipFile(io.BytesIO(b))
def obj(z,n):return json.loads(z.read(n).decode('utf-8-sig'))
def dump(p,v):p.parent.mkdir(parents=True,exist_ok=True);p.write_text(json.dumps(v,indent=2,ensure_ascii=False)+'\n')
def catalog():
    OUT.mkdir(exist_ok=True)
    with get(15345292444,'dd1f8d02f22487ceb0dfe032d64dede8439259f724efcf242eec3510626326d6') as z:
        inv=obj(z,'staged/inventory.json')
        result=[]
        for t in inv['themes']:
            if not re.fullmatch(r'opsis-100-\d{3}',t['id']):continue
            m=obj(z,'staged/payload/'+t['folder']+'/opsis-wallpaper.json')
            result.append({'id':t['id'],'name':m.get('Name',m.get('name')),'category':m.get('Category',m.get('category'))})
    assert len(result)==100 and len({t['id'] for t in result})==100
    groups={}
    for t in result:
        assert t['name'] and t['category'],t
        groups.setdefault(t['category'],[]).append(t)
    assert len(groups)==10 and all(len(v)==10 for v in groups.values()),groups
    dump(OUT/'catalog.json',groups)
    print(json.dumps({k:[t['id']+' '+t['name'] for t in v] for k,v in groups.items()},ensure_ascii=False))
def query(t):
    # Discovery only: titles and license metadata do not establish visual suitability.
    name=re.sub(r'[^\w -]',' ',t['name'])
    q=name+' filetype:video'
    params={'action':'query','generator':'search','gsrnamespace':'6','gsrsearch':q,'gsrlimit':'10','prop':'imageinfo','iiprop':'url|size|sha1|mime|extmetadata','format':'json','formatversion':'2'}
    req=Request('https://commons.wikimedia.org/w/api.php?'+urlencode(params),headers={'User-Agent':'OPSIS wallpaper research/1.0 (github.com/gs-applabs/Opsis)'})
    with urlopen(req,timeout=25) as f:data=json.load(f)
    results=[]
    for p in data.get('query',{}).get('pages',[]):
        a=p.get('imageinfo',[{}])[0];m=a.get('extmetadata',{})
        lic=m.get('LicenseShortName',{}).get('value','')
        if a.get('width',0)<1920 or a.get('height',0)<1080 or not a.get('mime','').startswith('video/'):continue
        if not (lic.startswith('CC BY') or lic.startswith('CC0') or lic=='Public domain'):continue
        results.append({'title':p['title'],'url':a.get('url'),'page':a.get('descriptionurl'),'sha1':a.get('sha1'),'width':a['width'],'height':a['height'],'license':lic,'creditRaw':m.get('Artist',{}).get('value'),'licenseUrl':m.get('LicenseUrl',{}).get('value'),'reviewRequired':True})
    return results
def pack(group):
    groups=json.loads((Path('catalog')/'catalog.json').read_text())
    # Select the actual baseline category containing the requested anchor ID.
    anchor={'nature':'opsis-100-019','space':'opsis-100-033','weather':'opsis-100-062'}[group]
    category,items=next((k,v) for k,v in groups.items() if any(t['id']==anchor for t in v))
    items=[t for t in items if t['id']!='opsis-100-039']
    approved={t['id']:t for t in json.loads((P/'cinematic-r16'/'owner-visual-decision.json').read_text())['approvedUnchanged']}
    pins=json.loads((ROOT/'pins.json').read_text())
    records=[]
    seen=set()
    for t in sorted(items,key=lambda t:t['id']):
        id=t['id'];i=int(id[-3:]);entry=dict(t,ownerApproved=id in approved,productionAdmission=False);records.append(entry)
        dest=OUT/id;dest.mkdir(parents=True,exist_ok=True)
        if group=='weather':
            entry['ownerApproved']=False
            entry['status']='OWNER_REJECTED_DESKTOP_QUALITY_REBUILD_REQUIRED'
            dump(dest/'entry.json',entry);continue
        try:
            # Search repository review copies first, and use only exact approved bytes if applicable.
            candidates=list(P.glob('cinematic-*/review-media/'+id+'/wallpaper.webm'))
            expected=approved.get(id,{}).get('sha256')
            for f in candidates:
                if expected and sha(f.read_bytes())==expected:
                    shutil.copytree(f.parent,dest,dirs_exist_ok=True);break
                if not expected and 'cinematic-r16' in str(f):
                    shutil.copytree(f.parent,dest,dirs_exist_ok=True);break
            else:
                pin=pins.get(str(i))
                if pin:
                    with get(pin['artifact'],pin['archive']) as z:
                        for n in z.namelist():
                            if Path(n).name!=n or z.getinfo(n).file_size>150_000_000:raise ValueError('unsafe member')
                            (dest/n).write_bytes(z.read(n))
            video=dest/'wallpaper.webm'
            if video.exists():
                h=sha(video.read_bytes());v=json.loads((dest/'verification.json').read_text())
                assert v['id']==id and h==v['outputSha256'] and not v['productionAdmission']
                if expected:assert h==expected,'approved bytes differ'
                assert h not in seen,'duplicate video';seen.add(h)
                subprocess.run(['ffmpeg','-v','error','-xerror','-i',str(video),'-f','null','-'],check=True)
                entry.update(status='APPROVED_BYTES' if expected else 'VIDEO_REVIEW',sha256=h)
            elif expected:
                entry.update(status='APPROVED_BYTES_RECOVERY_REQUIRED',sha256=expected)
            else:
                entry['status']='SOURCE_DISCOVERY_ONLY'
                entry['candidates']=query(t)
        except Exception as e:
            shutil.rmtree(dest);dest.mkdir()
            entry.update(status='BLOCKED',reason=str(e)[:800])
        dump(dest/'entry.json',entry)
    dump(OUT/'category-inventory.json',{'category':category,'count':len(items),'videoCount':sum(t['status'] in ('APPROVED_BYTES','VIDEO_REVIEW') for t in records),'productionAdmission':False,'items':records})
    print(json.dumps(records,ensure_ascii=False))
if __name__=='__main__':
    if sys.argv[1]=='catalog':catalog()
    else:pack(sys.argv[1])
