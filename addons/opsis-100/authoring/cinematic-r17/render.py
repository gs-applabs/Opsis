import importlib.util,json,hashlib,io,zipfile,subprocess,sys
from pathlib import Path
ROOT=Path(__file__).parent
spec=importlib.util.spec_from_file_location('r16',ROOT.parent/'cinematic-r16-weather'/'render.py')
r=importlib.util.module_from_spec(spec);spec.loader.exec_module(r)
r.CFG=json.loads((ROOT/'sources.json').read_text())
i=int(sys.argv[1]);out=Path(sys.argv[2])
if i==69:
    out.mkdir(parents=True,exist_ok=True)
    b=subprocess.check_output(['gh','api','repos/gs-applabs/Opsis/actions/artifacts/16036597185/zip'])
    assert hashlib.sha256(b).hexdigest()=='a4f34e1fe8dd874ccdde84967619bba7ac4ef66cddf2ca283426e89cf7b6c183'
    with zipfile.ZipFile(io.BytesIO(b)) as z:
        assert z.testzip() is None
        for n in z.namelist():
            assert Path(n).name==n and z.getinfo(n).file_size<95000000
            (out/n).write_bytes(z.read(n))
    v=json.loads((out/'verification.json').read_text())
    assert v['id']=='opsis-100-069' and not v['productionAdmission']
    assert r.sha(out/'wallpaper.webm')==v['outputSha256']
    r.validate(out/'wallpaper.webm')
else:
    r.adapt(i,out)
