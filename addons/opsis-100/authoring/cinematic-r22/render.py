import importlib.util,json,sys
from pathlib import Path
ROOT=Path(__file__).parent
spec=importlib.util.spec_from_file_location('r16',ROOT.parent/'cinematic-r16-weather'/'render.py')
r=importlib.util.module_from_spec(spec);spec.loader.exec_module(r)
r.CFG=json.loads((ROOT/'sources.json').read_text())
i=int(sys.argv[1]);assert i in (61,63,64,70)
out=Path(sys.argv[2]);r.adapt(i,out)
v=json.loads((out/'verification.json').read_text())
assert v['id']==f'opsis-100-{i:03d}' and not v['productionAdmission']
v['revision']='R22';v['supersedesRejectedRevision']=True
(out/'verification.json').write_text(json.dumps(v,indent=2))
