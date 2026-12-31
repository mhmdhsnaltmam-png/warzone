"""python Tools/controls/review_trace.py path/island-...csv (main frame file)."""
import csv, json, math, sys
from collections import Counter
from pathlib import Path

def metrics(times, traces):
    if not times or len(times)!=len(traces):
        raise ValueError('partial or missing trace')
    def quantile(a,p):
        return sorted(a)[math.ceil(len(a)*p)-1] if a else None
    def series(field):
        a=[float(row[field]) for row in traces if float(row.get(field,-1))>=0]
        return dict(samples=len(a),p95=quantile(a,.95),maximum=max(a,default=None))
    total=sum(times)
    n=len(times)
    worst=sorted(times,reverse=True)[:math.ceil(n*.01)]
    budgets=[1000/int(r['cap']) for r in traces]
    over=[i for i,t in enumerate(times) if t>budgets[i]]
    return dict(seconds=total/1000,frames=n,average_fps=1000*n/total,
                low1_fps=1000*len(worst)/sum(worst),
                frame_ms={str(p):quantile(times,p/100) for p in [50,95,99,100]},
                over_budget=len(over),over_two_budgets=sum(t>2*b for t,b in zip(times,budgets)),
                worst_frames=[(traces[i]['unity_frame'],times[i]) for i in sorted(over,key=times.__getitem__,reverse=True)[:10]],
                caps=Counter(r['cap'] for r in traces),
                requested_effective=Counter((r['requested']+'/'+r['effective']) for r in traces),
                gc0=int(traces[-1]['gc0']),thermal_samples=Counter(r.get('thermal_status','-1') for r in traces),
                pressure_frames=sum(r.get('memory_warning')=='True' for r in traces),
                latest_cpu_ms=series('latest_cpu_ms'),latest_gpu_ms=series('latest_gpu_ms'),
                unity_bytes=series('unity_bytes'))

def read(path):
    with path.open(encoding='utf-8-sig') as f:
        rows=list(csv.DictReader(f))
    if any(int(r['sample'])!=i for i,r in enumerate(rows)):
        raise ValueError('sample gaps')
    return rows

def run(path):
    rows=read(path)
    trace=read(path.with_name(path.stem+'-trace.csv'))
    times=[float(row['frame_ms']) for row in rows]
    if not all(math.isfinite(t) and t>0 for t in times):
        raise ValueError('invalid frame interval')
    if any(int(b['unity_frame'])!=int(a['unity_frame'])+1 for a,b in zip(trace,trace[1:])):
        raise ValueError('Unity frame discontinuity')
    result=metrics(times,trace)
    result['continuous_10min']=result['seconds']>=600 and 'partial' not in path.stem
    print(json.dumps(result,indent=2,allow_nan=False))

if __name__=='__main__':
    if sys.argv[1]=='--self-test':
        rows=[dict(cap='30',requested='3',effective='2',gc0='1',unity_frame=i) for i in range(100)]
        rows[-1]['cap']='60'
        m=metrics([32]*99+[50],rows)
        assert m['over_budget']==m['over_two_budgets']==1
        assert m['low1_fps']==20 and m['frame_ms']['99']==32 and m['latest_gpu_ms']['p95'] is None
        assert m['gc0']==1 and m['unity_bytes']['maximum'] is None
        try: metrics([30],rows)
        except ValueError: pass
        else: raise AssertionError('accepted truncated data')
        print('Synthetic trace checks passed. No phone measurements.')
    else: run(Path(sys.argv[1]))
