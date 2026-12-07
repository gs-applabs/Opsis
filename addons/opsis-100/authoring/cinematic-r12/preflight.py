import argparse,hashlib,json,math,subprocess,zipfile,io
from pathlib import Path
from urllib.parse import quote
from fractions import Fraction
import cv2,numpy as np
ROOT=Path(__file__).parent
CFG=json.loads((ROOT/'sources.json').read_text())
def run(a):return subprocess.check_output(a)
def digest(p,alg='sha256'):
    with open(p,'rb') as f:return hashlib.file_digest(f,alg).hexdigest()
def main(i,p,out):
    c=CFG[str(i)];out.mkdir(parents=True,exist_ok=True)
    p.parent.mkdir(parents=True,exist_ok=True)
    if c.get('artifact'):
        data=run(['gh','api','repos/gs-applabs/Opsis/actions/artifacts/'+str(c['artifact'])+'/zip'])
        assert hashlib.sha256(data).hexdigest()==c['archiveSha256']
        with zipfile.ZipFile(io.BytesIO(data)) as z:p.write_bytes(z.read('wallpaper.webm'))
        assert digest(p)==c['inputSha256']
    else:
        if c.get('file'):
            n=c['file'].replace(' ','_');h=hashlib.md5(n.encode()).hexdigest()
            url='https://upload.wikimedia.org/wikipedia/commons/'+h[0]+'/'+h[:2]+'/'+quote(n,safe='')
        else:url=c['url']
        subprocess.run(['curl','-fL','--retry','2','--connect-timeout','20','--max-time','420','--max-filesize','700000000','-A','OPSIS wallpaper review; source attribution preserved',url,'-o',str(p)],check=True)
    if c.get('sha1'):assert digest(p,'sha1')==c['sha1']
    d=json.loads(run(['ffprobe','-v','error','-show_streams','-show_format','-of','json',str(p)]))
    v=next(x for x in d['streams'] if x['codec_type']=='video');dur=float(d['format']['duration'])
    assert int(v['width'])>=1920 and int(v['height'])>=1080 and dur>=4
    frames=[];times=np.linspace(.05,dur-.2,12)
    for t in times:
        b=run(['ffmpeg','-v','error','-ss',str(t),'-i',str(p),'-frames:v','1','-vf','scale=480:270','-f','image2pipe','-vcodec','png','-threads','1','-'])
        f=cv2.imdecode(np.frombuffer(b,np.uint8),1);assert f is not None
        cv2.putText(f,f'{t:.2f}s',(8,23),cv2.FONT_HERSHEY_SIMPLEX,.6,(255,255,255),1,cv2.LINE_AA)
        frames.append(f)
    cv2.imwrite(str(out/'source-contact-sheet.jpg'),np.vstack([np.hstack(frames[k:k+3]) for k in range(0,12,3)]))
    (out/'source-check.json').write_text(json.dumps({'id':i,'source':c,'sourceSha256':digest(p),'duration':dur,'width':v['width'],'height':v['height'],'fps':v['avg_frame_rate'],'sourceSamples':times.tolist(),'status':'PREVIEW_ONLY','productionAdmission':False},indent=2))
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('id',type=int);a.add_argument('source',type=Path);a.add_argument('out',type=Path);x=a.parse_args();main(x.id,x.source,x.out)
