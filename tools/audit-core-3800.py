"""Check inventory, owner paths, preview coverage and QA routes. No physical acceptance."""
import argparse,json,re,pathlib
p=argparse.ArgumentParser();p.add_argument("--output",required=True);a=p.parse_args()
root=pathlib.Path(__file__).resolve().parents[1]
def read(path):return (root/path).read_text(encoding="utf-8-sig")
registry=read("src/Services/OpsisModCore.cs")
ids=re.findall(r'new ModuleDefinition\("([^"]+)"',registry)
native={m.group(1):"MinimumProductBuild, true" in m.group(0) for m in re.finditer(r'new ModuleDefinition\("([^"]+)"[^\n]+',registry)}
effects=read("src/Services/OpsisModulePreview.cs")
visual=read("src/UI/OpsisModuleVisualPreview.cs")
matrix=json.loads(read("tools/amd-final-qa/module-3800-matrix.json"))
gates={x["id"] for x in json.loads(read("tools/amd-final-qa/gate-matrix.json"))["cases"]}
rows=matrix["modules"]
errors=[]
if len(ids)!=48 or len(set(ids))!=48 or set(ids)!={x["id"] for x in rows} or len(rows)!=48:errors.append("Canonical coverage")
for row in rows:
    id=row["id"]
    if not (root/row["owner"]).is_file() or row["gate"] not in gates or row["native"]!=native.get(id):errors.append(id+" owner or route")
    if '["'+id+'"]' not in effects or '"'+id+'"' not in visual:errors.append(id+" preview")
    if row["status"]!="NOT_TESTED":errors.append(id+" unsupported acceptance")
out={"version":matrix["version"],"modules":len(ids),"native_declared":sum(native.values()),"partial_or_planned":[k for k,v in native.items() if not v],"physical_certified":0,"errors":errors,"rows":rows}
dest=pathlib.Path(a.output);dest.parent.mkdir(parents=True,exist_ok=True);dest.write_text(json.dumps(out,indent=2),encoding="utf-8")
print(json.dumps({k:v for k,v in out.items() if k!="rows"}))
raise SystemExit(bool(errors))
