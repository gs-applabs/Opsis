"""Compare actual UiResourceAudit output; evidence completeness is not leak certification."""
import argparse, json, math
from pathlib import Path

def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))

def compare(root):
    protocol=read(root/"protocol.json")
    data={}
    for name in ("baseline","candidate"):
        folder=root/name
        execution=read(folder/"execution.json")
        raw=read(folder/"ui-resources.json")
        if execution["sha"] != protocol[name] or execution["timedOut"]:
            raise ValueError(f"{name}: wrong SHA or timeout")
        if raw["cycles"] != protocol["cycles"] or set(raw["pages"]) != set(protocol["pages"].split(",")):
            raise ValueError(f"{name}: workload mismatch")
        if len([s for s in raw["samples"] if s["Phase"]=="tray-soak"]) < protocol["soakMinutes"]*2:
            raise ValueError(f"{name}: incomplete soak")
        data[name]=(execution,raw)
    b,c=(data[n][1] for n in ("baseline","candidate"))
    fields=("medianCpuCorePercent","medianPrivateBytes","medianManagedBytes","medianHandles","medianGdiObjects","medianUserObjects","medianWebViewCount")
    phases=("idleBefore","idleAfter","firstSettled","lastSettled","soakFirst","soakLast")
    comparison={}
    for phase in phases:
        a,z=b["trend"][phase],c["trend"][phase]
        if min(a["count"],z["count"])<1: raise ValueError(f"empty {phase}")
        comparison[phase]={}
        for field in fields:
            x,y=a[field],z[field]
            if not all(isinstance(v,(float,int)) and math.isfinite(v) and v>=0 for v in (x,y)):
                raise ValueError(f"invalid {phase}/{field}")
            comparison[phase][field]={"baseline":x,"candidate":y,"delta":y-x,"percent":round((y-x)/x*100,2) if x else None}
    growth={}
    for name,(_,raw) in data.items():
        growth[name]={field:raw["trend"]["soakLast"][field]-raw["trend"]["soakFirst"][field] for field in fields}
    return {"protocol":protocol,"execution":{name:entry[0] for name,entry in data.items()},
            "comparison":comparison,"withinSoakGrowth":growth,
            "scope":"short paired UI workload, host plus tracked WebView2; not complete process tree or physical GPU",
            "leakCertification":False,"uiAuditPassed":all(entry[0]["exitCode"]==0 for entry in data.values())}
if __name__=="__main__":
    p=argparse.ArgumentParser();p.add_argument("root",type=Path);p.add_argument("--output",type=Path,required=True);a=p.parse_args()
    result=compare(a.root)
    a.output.write_text(json.dumps(result,indent=2),encoding="utf-8")
    print("OPSIS_PAIRED_COMPARISON "+json.dumps(result,separators=(",",":")))
    if not result["uiAuditPassed"]: raise SystemExit("One or both UI audits returned nonzero; measurements retained, gate not passed")
