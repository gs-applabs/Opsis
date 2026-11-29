#!/usr/bin/env python3
"""Find real replacement photographs for the five R26 missing/excluded cities.
Numeric mask screening is not geographical, licensing, or visual approval.
Keep every successfully downloaded original, even if its mask is unsuitable.
"""
import argparse, importlib.util, json, shutil
from pathlib import Path

HERE=Path(__file__).resolve().parent
TARGETS={"eu-amsterdam","eu-prague","eu-dublin","eu-london","eu-podgorica"}
def module(name, filename):
    spec=importlib.util.spec_from_file_location(name,HERE/filename)
    mod=importlib.util.module_from_spec(spec)
    spec.loader.exec_module(mod)
    return mod
acquire=module("acquire","acquire-commons-candidates.py")
review=module("review","build-photo-review-r22.py")
acquire.VIEWS.update({
    "amsterdam":"Amsterdam skyline city centre panorama daytime",
    "prague":"Prague panorama from Letna daytime skyline",
    "dublin":"Dublin River Liffey skyline panorama daytime",
    "london":"London skyline Thames panorama daytime",
    "podgorica":"Podgorica city skyline panorama daytime",
})
def run(catalog, out, max_attempts):
    cities=[c for c in json.loads(catalog.read_text(encoding="utf-8"))["scenes"] if c["id"] in TARGETS]
    assert len(cities)==5
    out.mkdir(parents=True,exist_ok=False)
    report=[]
    original=acquire.candidates
    for city in cities:
        cid=city["id"]
        candidates=[]
        try:
            for n, candidate in enumerate(original(city)):
                if n>=max_attempts: break
                folder=out/"alternatives"/cid/f"{n+1:02d}"
                # Only one source at a time; keep its original, metadata and draft.
                acquire.candidates=lambda c, candidate=candidate: iter([candidate])
                try:
                    row=acquire.acquire(city,folder/"source")
                    if row["status"]!="candidate-only":
                        candidates.append(row); continue
                    src=folder/"source"/cid
                    dest=folder/"draft"/cid
                    result=review.build({"id":cid,"active_source":row["source_page"]},src,dest)
                    result.update(source=row["source_page"],attempt=n+1)
                    candidates.append(result)
                    print(json.dumps(result,ensure_ascii=False),flush=True)
                    if .08<=result["sky_fraction"]<=.70:
                        shutil.copytree(dest,out/"selected-review"/cid)
                        break
                except Exception as exc:
                    candidates.append({"attempt":n+1,"error":str(exc)})
                finally:
                    acquire.candidates=original
        except Exception as exc:
            candidates.append({"error":str(exc)})
        report.append({"id":cid,"status":"review-candidate" if (out/"selected-review"/cid/"review.json").is_file() else "missing-or-mask-failed","attempts":candidates})
        (out/"R27-REPORT.json").write_text(json.dumps(report,indent=2,ensure_ascii=False),encoding="utf-8")
    print(json.dumps(report,ensure_ascii=False),flush=True)
    return report
if __name__=="__main__":
    p=argparse.ArgumentParser()
    p.add_argument("--catalog",type=Path,required=True)
    p.add_argument("--out",type=Path,required=True)
    p.add_argument("--max-attempts",type=int,default=5,choices=range(1,9))
    a=p.parse_args()
    run(a.catalog,a.out,a.max_attempts)
