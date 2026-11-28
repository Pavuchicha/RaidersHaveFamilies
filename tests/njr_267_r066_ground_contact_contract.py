"""R066 regression models and integration checks; NOT C# or RimWorld execution."""
from pathlib import Path
from collections import deque
R=Path(__file__).resolve().parents[1]; S=R/'RaidersHaveFamilies/Source'
read=lambda n:(S/n).read_text()
route=read('RHFObjectiveRouteV128.cs'); planner=read('RHFRescuePlannerS41.cs'); access=read('NJRRescueAccessR040.cs'); contact=read('NJRCombatContactS44.cs'); defense=read('NJRPrisonerDefenseR047.cs'); load=read('NJRAdaptiveLoadoutsS42.cs')
walk={(0,0),(1,0),(2,0),(3,0)}; stand=walk-{(3,0),(1,0)}
def reverse(goal,roots,cells):
 q=deque([goal]); seen={goal}; expanded=0
 while q:
  c=q.popleft(); expanded+=1
  if c not in cells:continue
  if c in roots:return c,expanded
  for dx,dz in [(1,0),(-1,0),(0,1),(0,-1)]:
   n=(c[0]+dx,c[1]+dz)
   if n in cells and n not in seen:seen.add(n);q.append(n)
 return None,expanded
assert reverse((3,0),{(0,0)},stand)==(None,1)
assert reverse((3,0),{(0,0)},walk)==((0,0),4)
assert reverse((3,0),{(1,0)},walk)==((1,0),3)
assert reverse((3,0),{(0,0)},walk-{(2,0)})[0] is None
def helpers(victim,near,primary,carrier,busy,verified):
 if not verified:return []
 result=[victim] if victim in near else []
 pool=[p for p in near if p not in result and p not in busy and p!=carrier]
 result+=pool[:2-len(result)]
 if len(result)<2:
  relief=next((p for p in near if p not in result and p not in (primary,carrier)),None)
  if relief:result.append(relief)
 return result
assert helpers('victim',['victim','guard','builder','carrier'],'builder','carrier',{'builder','carrier'},True)==['victim','guard']
assert helpers('VIP',['builder','secondary','carrier'],'builder','carrier',{'builder','secondary','carrier'},True)==['secondary']
assert not helpers('victim',['guard'],'builder','carrier',set(),False)
def relevant(on_course,direct,dist_sq,withdraw):return not withdraw or on_course or direct or dist_sq<=16
assert not relevant(False,False,225,True) and relevant(True,False,225,True) and relevant(False,True,225,True) and relevant(False,False,9,True)
assert 'if(!cell.Walkable(map))return -1' in route and 'liveRoots.Contains(cell)' in route
assert '!holder.PreferVipDoors && !fresh.Valid && !fresh.SearchPending' in route and 'NativeDoorProofR044(op,map,origins,captive' in route
assert 'SelectBreachOperator(op,map,barrier,reserved)' in planner and 'soldier==fallbackBreacher' in planner
assert '!op.FortifyPrison && !op.AssaultAfterObjective' in planner and 'TryExitAccess(op,map,isolated,now)' in planner
assert 'pair.Value>now)rejected.Add(pair.Key)' in access and 'excludedRepair.Contains(obstacle)' in access
assert 'op.Type==(int)RHFOperationType.Rescue' in defense and 'RefreshRespondersR067' in defense and 'c.Relief=best' in defense
assert 'pawn!=op.BoardS41?.PodEngineerS41' in defense and 'c.Responders.Count<2' in defense
assert 'withdrawing && !onCourse && !targetingUs && distance>16' in contact
assert 'CE_FlareGun' in load and 'UtilityCacheR066' in load and 'defaultProjectile?.projectile?.damageDef' in load
print('R066 ground route, contact, neutral-prisoner defence and loadout contracts PASS (model/source only)')
