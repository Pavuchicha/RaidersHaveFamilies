"""R070 runtime regression facts + independent models; not a game simulation."""
from pathlib import Path
import json, math
root=Path(__file__).resolve().parents[1];src=root/'RaidersHaveFamilies/Source'
f=json.loads((root/'tests/fixtures/r070_runtime.json').read_text())
assert f['preplanned_seals']==6 and f['built']==0 and len(f['rejected_ticks'])==26
assert f['launch_sample_tick']>f['rejected_ticks'][-1]
assert f['members']==12 and f['profile_spent']==0 and f['loadout_spent']==0
assert f['profile_budget']/f['members']<8<f['profile_budget']
# Whole paid training steps, with no point creation and no fractional dead zone.
def quotas(pool,n):
    steps=int(pool//8);base,extra=divmod(steps,n)
    return [8*(base+(i<extra)) for i in range(n)]
q=quotas(f['profile_budget'],f['members']);assert q==[8]*10+[0]*2 and sum(q)<=f['profile_budget']
for b in (0,7,8,80.05423,200,1800):
 for n in (1,5,12,42):
  q=quotas(b,n);assert sum(q)<=b and b-sum(q)<8 and max(q)-min(q)<=8
# Recorded access obstructions: the old pod-only anchors can be unavailable.
pod=tuple(f['pod']);launcher=tuple(f['launcher']);obs=set(map(tuple,f['access_debris_observed']))
assert obs=={(120,154),(121,153),(121,155)}
adj=lambda c:{(c[0]+dx,c[1]+dz) for dx,dz in [(0,1),(0,-1),(1,0),(-1,0)]}
assert not adj(pod)-obs-{launcher}
assert adj(launcher)-obs-{pod}
# Illustrative physical sequence: remove a chunk before using its actual work position.
cleared=obs-{(121,155)};assert (121,155) in adj(pod)-cleared-{launcher}
# Native quality upgrade should accept only steps fitting the balance.
def improve(values,budget):
 i=0
 while i+1<len(values) and values[i+1]-values[i]<=budget:
  budget-=values[i+1]-values[i];i+=1
 return i,budget
assert improve([100,125,180],35)==(1,10) and improve([100,125,180],90)==(2,10)
# Supplement chooses a faction-native more expensive combat kind if affordable.
assert max(c for c in (40,50,100,180) if c<=160)==100
v=(src/'RHFVipEvacS311.cs').read_text();d=(src/'NJRVipDebrisR045.cs').read_text();g=(src/'SealGeometryR049.cs').read_text();cargo=(src/'JobDriver_RHFPodCargoS41.cs').read_text();profile=(src/'NJRCombatGenerationR070.cs').read_text();force=(src/'NJRForceStrengthR017.cs').read_text()
assert 'op.PreplannedSealsR069 || (op.Phase==3 && VipBoardSideSafeR051' in v and 'if(!boardSide)continue;' in v
assert v.count('NJRVipDebrisR045.AccessDebrisR071(op,map)')==2 and 'unavailable:used' in v
assert 'ServiceAccessR071(op,thing.Position)' in d and 'ServiceAccessR071(op,cell)' in d and 'yield return chunk' in d
assert 'WallWorkR071(pocket,cut)' in g and 'walk.ExceptWith(equipmentR070)' in g and 'equipmentR070.IsSubsetOf(pocket)' in g
assert 'steps/fresh.Count' in profile and 'steps%fresh.Count' in profile and 'Quota=quota' in profile
assert 'quality.Quality!=desired || delta>GearRemaining(party)' in profile and 'float target=remaining;' in force
assert 'EnsureMinLevelWithMargin(required)' not in v
assert 'op.PodConstructionStage>=4 || (op.PodConstructionStage>=3 && !op.PreplannedSealsR069)' in v
print('PASS R071: recorded R070 noPocket + paid training regressions (model/static only)')
