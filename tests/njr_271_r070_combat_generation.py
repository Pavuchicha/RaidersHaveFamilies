"""Behavioral models + integration contracts, not compiled C# or in-game acceptance."""
from pathlib import Path
from collections import deque
import math,json
root=Path(__file__).resolve().parents[1]
s=root/'RaidersHaveFamilies/Source'
fixture=json.loads((root/'tests/fixtures/r069_runtime.json').read_text())
assert fixture['ground']['initial']==63926 and fixture['ground']['freed']==0 and fixture['ground']['last_phase']==4
assert fixture['ground']['failed_contact_ticks']==7200
# A launch machine occupying the only ingress is not a valid wall.
# A two-cell-wide entrance is genuinely closed only by two actual walls.
walk={(x,z) for x in range(7) for z in (0,1)};gear={(2,0),(2,1)};hostile={(0,0),(0,1)};work={(4,0),(4,1),(5,0),(5,1)}
def flood(allowed,starts):
 seen=set(starts)&allowed;q=deque(seen)
 while q:
  x,z=q.popleft()
  for c in ((x+1,z),(x-1,z),(x,z+1),(x,z-1)):
   if c in allowed and c not in seen:seen.add(c);q.append(c)
 return seen
def proof(cut):return not flood(walk-cut,hostile)&(work|gear) and not cut&gear and work<=flood(walk-cut-gear,{(4,0)})
assert not (flood(walk-gear,hostile)&work) # OLD false positive
assert not proof(set()) and not proof({(1,0)}) and proof({(1,0),(1,1)}) and not proof(gear)
# Budget shares follow the faction technology; separate subset for training.
def quote(points,tech,kit=0,supply=0,core=350):
 r=points-kit;factor=max(0,min(1,(points-1500)/8500));share=.23 if tech<4 else .23+((.65 if tech>=5 else .55)-.23)*factor
 gear=min(r*share,max(0,r-supply-core));profile=gear*.35 if tech>=4 else 0
 return r-supply-gear,gear-profile,profile
for points in (1753,5000,10000,50000):
 primitive=quote(points,2);industrial=quote(points,4);spacer=quote(points,5)
 assert math.isclose(sum(industrial),points) and math.isclose(sum(spacer),points)
 assert primitive[2]==0 and primitive[0]>=industrial[0]>=spacer[0]
 assert industrial[2]>0 and spacer[2]>=industrial[2]
 print(points, 'primitive/industrial/spacer', [tuple(round(x) for x in y) for y in (primitive,industrial,spacer)])
# All upgrades cost points; the minimum assault count is never traded away.
def concentrate(costs,elite,budget,floor=5):
 costs=list(costs);spent=sum(costs);i=0
 while len(costs)>floor and i+1<len(costs):
  a,b=costs[i:i+2]
  if elite<=a+b+budget-spent and elite>=.8*(a+b) and elite>1.3*max(a,b):
   costs[i:i+2]=[elite];spent+=elite-a-b;i+=1
  else:i+=2
 return costs
c=concentrate([50]*20,100,1000);assert len(c)==10 and sum(c)==1000
assert len(concentrate([50]*5,100,250))==5
# Real gun positions may be outside the old 18-cell radius. A leg can reduce
# distance without needing LOS from the destination, and no same-cell job.
def approach(start,target,walkable,unsafe):
 return sorted((c for c in walkable if c!=start and 4<=sum((x-y)**2 for x,y in zip(c,start))<=100 and sum((x-y)**2 for x,y in zip(c,target))<sum((x-y)**2 for x,y in zip(start,target)) and c not in unsafe),key=lambda c:sum((x-y)**2 for x,y in zip(c,target)))
assert approach((0,0),(40,0),{(0,0),(5,0),(10,0)},{(10,0)})==[(5,0)]
profile=(s/'NJRCombatGenerationR070.cs').read_text();gear=(s/'NJRAdaptiveLoadoutsS42.cs').read_text();force=(s/'NJRForceStrengthR017.cs').read_text();geo=(s/'SealGeometryR049.cs').read_text();access=(s/'NJRRescueAccessR040.cs').read_text();fire=(s/'NJRRescueFirebreakR034.cs').read_text();ops=(s/'RHFOperations.cs').read_text();comp=(s/'NJRForceCompositionS42.cs').read_text();tactical=(s/'RHFTactical.cs').read_text()
assert 'proveWithoutEquipment:true' in access and 'equipmentR070.IsSubsetOf(pocket)' in geo and 'ConnectedWorkR070(pocket)' in geo
assert 'equipmentR070.Contains(c)' in geo and 'walk.ExceptWith(equipmentR070)' in geo
assert 'ApproachGunR070' in fire and 'p.CanReach(candidates[i],PathEndMode.OnCell,Danger.Deadly)' in fire
assert 'now-e.Progress>=7200' in fire and 'fighters.Count*2<=e.InitialCount || guns==0' not in fire
assert 'ConcentrateRosterR070(op,party,pawns)' in force and 'humans>floor' in force and 'elite.combatPower>old+budget-spent' in force
assert 'ProfileBudgetR070=party.LoadoutBudgetS42*0.35f' in comp and 'party.ProfileSpentR070+=price;party.LoadoutSpentS42+=price' in profile
assert 'GearRemaining(party)' in gear and 'party.LoadoutSpentS42+=item.BaseMarketValue' in profile
assert 'Fresh(pawn,party)' in profile and '!p.IsWorldPawn()' in profile and 'plan.Applied=true' in profile
assert 'SetSkill(pawn,def,Rand.RangeInclusive(1,5))' in profile and 'r.Level=allowed' in profile and 'return r.Level' in profile
assert 'DefDatabase<TraitDef>.AllDefsListForReading' in profile and 'ProtectedTrait(pawn,t)' in profile and 'Conflict(c.Def,old.def)' in profile
assert 'endlessgrowth' in profile and 'insaneskills' in profile and 'Harmony.GetPatchInfo(m)' in profile
assert 'QualityCategory.Excellent' in profile and 'delta>GearRemaining(party)' in profile and 'Weapons are selected once in NJRGroundKitR073.Prepare before skills' in gear
assert 'RecipeDef recipe' in profile and 'fixedParts.Contains(part.def)' in profile and 'item.techLevel>party.Faction.def.techLevel' in profile
assert 'NJRAdaptiveLoadoutsS42.Equip(op,party,member);\n            NJRGroundKitR073.EnsureShieldAfterGear(pawn,party);\n            NJRCombatGenerationR070.ApplyAfterGear' in tactical
assert 'LowTech(party.Faction)?PawnsArrivalModeDefOf.EdgeWalkIn:null' in ops
print('PASS R070: independent perimeter/short approach/budget models; source contracts; runtime and build UNVERIFIED')
