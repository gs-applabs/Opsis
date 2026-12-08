"""Compare actual UiResourceAudit output; evidence completeness is not leak certification."""
import argparse, json, math, statistics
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
    localization={}
    for name,(_,raw) in data.items():
        growth[name]={field:raw["trend"]["soakLast"][field]-raw["trend"]["soakFirst"][field] for field in fields}
        # Separate fixed baseline from subsequent growth, compare first/last cycle,
        # and retain per-widget handle changes. These are associations, not causes.
        samples=raw["samples"]
        counters=("Handles","GdiObjects","UserObjects","PrivateBytes","ManagedBytes")
        first=samples[0]
        settled=[s for s in samples if s["Phase"].endswith("/settled")]
        soak=[s for s in samples if s["Phase"]=="tray-soak"]
        before={s["Phase"]:s for s in samples if s["Phase"].endswith("/before")}
        widget={}
        for s in samples:
            if "/widget/" not in s["Phase"] or not s["Phase"].endswith("/closed"): continue
            prior=before.get(s["Phase"].replace("/closed","/before"))
            if prior is None: raise ValueError(f"{name}: missing before sample")
            kind=s["Phase"].split("/")[2]
            widget.setdefault(kind,[]).append({k:s[k]-prior[k] for k in counters})
        elapsed=(soak[-1]["ElapsedMs"]-soak[0]["ElapsedMs"])/60000
        localization[name]={"baseline":{k:first[k] for k in counters},
            "settledSequence":[{k:s[k] for k in counters} for s in settled],
            "widgetDeltas":widget,
            "soakSampleSpanMinutes":elapsed,
            "soakSlopePerMinute":{k:round(sum((s["ElapsedMs"]/60000-statistics.mean(t["ElapsedMs"]/60000 for t in soak))*(s[k]-statistics.mean(t[k] for t in soak)) for s in soak)/
                max(1e-12,sum((s["ElapsedMs"]/60000-statistics.mean(t["ElapsedMs"]/60000 for t in soak))**2 for s in soak)),3) for k in counters}}
        inventory_path=root/name/"window-inventory.json"
        if inventory_path.exists():
            inventory=read(inventory_path)["samples"]
            if not inventory: raise ValueError(f"{name}: no actual HWND inventory")
            tail=inventory[-min(12,len(inventory)):]
            kinds={f'{c["kind"]}:{c["className"]}:{c["visible"]}' for s in tail for c in s["classes"]}
            localization[name]["windowInventorySamples"]=len(inventory)
            localization[name]["lastWindowClassMedians"]={k:statistics.median(sum(c["count"] for c in s["classes"] if f'{c["kind"]}:{c["className"]}:{c["visible"]}'==k) for s in tail) for k in sorted(kinds)}
    return {"protocol":protocol,"execution":{name:entry[0] for name,entry in data.items()},
            "comparison":comparison,"withinSoakGrowth":growth,"localization":localization,
            "scope":"paired UI workload, host plus tracked WebView2; not complete process tree or physical GPU; HWND counts do not equal USER objects",
            "leakCertification":False,"uiAuditPassed":all(entry[0]["exitCode"]==0 for entry in data.values())}
if __name__=="__main__":
    p=argparse.ArgumentParser();p.add_argument("root",type=Path);p.add_argument("--output",type=Path,required=True);a=p.parse_args()
    result=compare(a.root)
    a.output.write_text(json.dumps(result,indent=2),encoding="utf-8")
    print("OPSIS_PAIRED_COMPARISON "+json.dumps(result,separators=(",",":")))
    if not result["uiAuditPassed"]: raise SystemExit("One or both UI audits returned nonzero; measurements retained, gate not passed")
