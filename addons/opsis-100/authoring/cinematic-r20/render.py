import importlib.util,json,sys
from pathlib import Path
ROOT=Path(__file__).parent
spec=importlib.util.spec_from_file_location('r16',ROOT.parent/'cinematic-r16-weather'/'render.py')
r=importlib.util.module_from_spec(spec);spec.loader.exec_module(r)
r.CFG=json.loads((ROOT/'sources.json').read_text())
i=int(sys.argv[1]);out=Path(sys.argv[2])
if i==14:
    import forest
    forest.render(r,out)
else:
    r.adapt(i,out)
