"""Recorded R068 geometry + independent conservative enclosure model and source contracts.
Footprint orientation is a replay assumption, not engine execution."""
from pathlib import Path
from collections import deque
import json
r=Path(__file__).resolve().parents[1];s=r/'RaidersHaveFamilies/Source'
a=json.loads((r/'tests/fixtures/r068_preplan_runtime.json').read_text())
assert a['walls_completed']==[51647,51827,53717] and a['launch']==55574
p=tuple(a['pod']);foot=set(map(tuple,a['footprint_assumed']));doors=set(map(tuple,a['doors']));roof=set(map(tuple,a['roofed']));walk=set(map(tuple,a['walkable']));debris=set(map(tuple,a['debris']))
valid=(walk|doors|debris)-foot
D=((1,0),(-1,0),(0,1),(0,-1))
def adj(c):return {(c[0]+x,c[1]+y) for x,y in D}
def flood(starts,allowed):
 seen=set(starts)&allowed;q=deque(seen)
 while q:
  for n in adj(q.popleft())&allowed-seen:seen.add(n);q.append(n)
 return seen
unroof=valid-roof-doors
outside=flood({c for c in unroof if max(abs(c[0]-p[0]),abs(c[1]-p[1]))==20},unroof)
seeds=adj(p)&walk&valid-doors
for t in foot-{p}:seeds|=adj(t)&walk&valid-doors-outside
outside-=seeds
def gates(cut):
 inside=flood(seeds,valid-doors-outside-cut)
 return {n for c in inside for n in adj(c)&valid-cut if n in doors|outside},inside
g,inside=gates(set());cut={n for c in g for n in adj(c)&inside}
assert len(g)==8 and len(cut)==7 and not (cut&seeds)
def closed(cut):
 g,pocket=gates(cut)
 return not g and seeds<=flood({next(iter(seeds))},pocket)
assert closed(cut)
for c in sorted(cut):
 if closed(cut-{c}):cut.remove(c)
assert closed(cut) and cut.isdisjoint(foot) and len(cut)>3
assert all(not closed(cut-{c}) for c in cut)
# Exact procurement cannot silently reduce a seven-wall plan to three.
def quote(n,cost,mass,available,capacity):return n*cost<=available and n*mass<=capacity
assert quote(7,5,1,35,7) and not quote(7,5,1,34,7) and not quote(7,5,1,35,6)
ops=(s/'RHFOperations.cs').read_text();access=(s/'NJRRescueAccessR040.cs').read_text();v=(s/'RHFVipEvacS311.cs').read_text();b=(s/'NJRSealBudgetR052.cs').read_text();g=(s/'SealGeometryR049.cs').read_text();t=(s/'RHFTactical.cs').read_text()
assert ops.index('TryPreplanR069(op,map,op.Vip')<ops.index('bool sealFunded=')
assert 'Scribe_Collections.Look(ref SealTargetsR069' in ops and 'op.PreplannedSealsR069 ? op.PlannedDropR069' in ops
assert 'TryFullPlanR069(op,map,out perimeter)' in access and 'quotesR069[perimeter.Count]' in access and 'if(!affordable){noFunding++;continue;}' in access
assert 'GatesR069(cut,out var pocket).Count!=0' in g and '!ConnectedR069(pocket)' in g
assert 'if(count<(exact?desired:2))' in b and 'if(previewR069)return true;' in b and 'weight>candidateMass' in b
assert 'op.PreplannedSealsR069 && !op.ReservedSealR069(cell)' in v and 'op.PodLaunchCompleted || op.PodConstructionStage>=4' in v
assert 'p==board.Breacher' in v and 'sapper && !previous' in v and 'RHFTactical.EnsureBreachTeam(op,map);' in v
assert 'members<2 || axes>=desired' in t and 'replacement.MarketValue' in t and 'party.SupplySpent+price>party.SupplyBudget' in t
assert 'op.ReservedSealR069(c)' in (s/'JobDriver_RHFPodCargoS41.cs').read_text()
assert 'op.ReservedSealR069(cell)' in (s/'NJRVipDebrisR045.cs').read_text()
print('R069 model: %d irreducible seal cells, all 8 ingress cells cut; exact-budget, role and save contracts PASS (not engine execution)'%len(cut))
