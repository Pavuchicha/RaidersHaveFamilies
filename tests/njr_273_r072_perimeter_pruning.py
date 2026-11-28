"""R071 failed deploy, reconstructed topology (not engine execution)."""
from pathlib import Path
from collections import deque
import json
root=Path(__file__).resolve().parents[1];src=root/'RaidersHaveFamilies/Source'
f=json.loads((root/'tests/fixtures/r071_runtime.json').read_text())
assert f['revision']=='R071' and f['deploy'] is False and f['deploy_tick']==51318
assert 'checked=206 valid=0' in f['site'] and 'budget=1752.4' in f['rejection'] and 'required=818.0' in f['rejection']
p=tuple(f['pod']);l=tuple(f['launcher']);walk=set(map(tuple,f['walk']));roof=set(map(tuple,f['roof']));doors=set(map(tuple,f['doors']));expected=set(map(tuple,f['prior_plan']))
def adj(c):return {(c[0]+x,c[1]+y) for x,y in ((1,0),(-1,0),(0,1),(0,-1))}
def flood(starts,allowed):
 seen=set(starts)&allowed;q=deque(seen)
 while q:
  for n in adj(q.popleft())&allowed-seen:seen.add(n);q.append(n)
 return seen
outside=flood({c for c in walk-roof-doors if max(abs(c[0]-p[0]),abs(c[1]-p[1]))==20},walk-roof-doors)
# Recorder exposes native walkability, not all Standable/GenAdj semantics.
# Check three footprint interpretations, including both vertical 1x2 alignments.
for extra in map(tuple,f['model_footprint_options']):
 gear={p,l,extra};seeds=set.union(*(adj(t) for t in gear))&walk-gear-doors-outside
 def gates(cut):
  inside=flood(seeds,walk-doors-outside-cut)
  return {n for c in inside for n in adj(c)&walk-cut if n in doors|outside},inside
 def structural(cut):
  g,pocket=gates(cut)
  return not g and gear<=pocket and seeds<=flood({min(seeds)},pocket)
 def work(cut):
  _,pocket=gates(cut);reachable=flood({min(seeds)},pocket-gear)
  return seeds<=reachable and all(adj(c)&reachable for c in cut)
 g,inside=gates(set());cut={n for c in g for n in adj(c)&inside};initial=set(cut)
 assert len(initial)==7 and initial-expected=={(114,150)} and structural(initial)
 assert not work(initial) # R071 false rejection
 for c in sorted(initial):
  if structural(cut-{c}):cut.remove(c)
 assert cut==expected and len(cut)==6 and structural(cut) and work(cut)
 assert all(not structural(cut-{c}) for c in cut) # still no open gate
 assert not cut&gear and not structural(set()) # machines aren't walls
geo=(src/'SealGeometryR049.cs').read_text();method=geo.split('internal bool TryFullPlanR069',1)[1].split('private bool WallWorkR071',1)[0]
assert method.count('WallWorkR071(pocket,cut)')==1
assert method.index('foreach(IntVec3 c in ordered)')<method.index('WallWorkR071(pocket,cut)')<method.index('plan.Add(c)')
assert method.count('GatesR069(cut,out pocket)')==2 and 'ConnectedWorkR070(pocket)' in method
access=(src/'NJRRescueAccessR040.cs').read_text();ops=(src/'RHFOperations.cs').read_text()
assert 'perimeterRejected="+noPerimeter' in access and 'fundingRejected="+noFunding' in access and 'sitePlanned="+sitePlanned' in ops
print('PASS R072: recorded 206/0 deploy; 7 raw walls -> 6 connected, workable walls; no weakened perimeter or budget (model/static only)')
