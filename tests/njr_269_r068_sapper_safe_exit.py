"""R067 runtime evidence + independent route/role model + C# integration anchors.
Not execution of C# or RimWorld."""
import heapq,json
from pathlib import Path
r=Path(__file__).resolve().parents[1];s=r/'RaidersHaveFamilies/Source'
a=json.loads((r/'tests/fixtures/r067_exit_runtime.json').read_text())
assert a['launch']==60042 and len(a['walls'])==3
assert a['breach'][0]==[55182,49809,[114,151]]
assert a['weapons']['49809'][1]=='Gun_Autopistol' and a['weapons']['49832'][1]=='MeleeWeapon_BreachAxe'
assert any('Turret_MiniTurret19300' in m for _,m in a['recoveries'])
assert {d[1] for d in a['deaths']}=={'Sleepy','Anarchist','Пойнкап'}
# Two full routes, a nearer door behind a turret and a costlier wall to safety.
# Edges carry actual travel/breach effort plus exposure, same weight as C#.
g={'start':[('door',400,0),('wall',4500,0)],'door':[('gun1',10,600)],'gun1':[('gun2',10,600)],'gun2':[('east',100,600)],'wall':[('west',1500,0)]}
def route(weight,blocked=()):
 q=[(0,'start',[])];best={}
 while q:
  cost,n,path=heapq.heappop(q)
  if n in best or n in blocked:continue
  best[n]=cost;path=path+[n]
  if n in ('east','west'):return cost,path
  for dest,work,risk in g.get(n,[]):heapq.heappush(q,(cost+work+weight*risk,dest,path))
assert route(1)[1]==['start','door','gun1','gun2','east']
assert route(32)[1]==['start','wall','west']
assert route(32,('wall',))[1][-1]=='east'  # do not deadlock if only dangerous exit exists
# Tool selection overrides wing membership, but excludes unavailable or protected actors.
def select(actors):
 feasible=[p for p in actors if p[2] and not p[3]]
 return max(feasible,key=lambda p:p[1])[0] if feasible else None
assert select([('gunner',0,True,False),('sapper',100,True,False)])=='sapper'
assert select([('gunner',0,True,False),('sapper',100,False,False)])=='gunner'
assert select([('gunner',0,True,False),('sapper',100,True,True)])=='gunner'
w=(s/'NJREarlyWingR053.cs').read_text();p=(s/'RHFRescuePlannerS41.cs').read_text();x=(s/'NJRRescueAccessR040.cs').read_text();e=(s/'NJRRescueExitS41.cs').read_text();j=(s/'RHFRescueRoleJobGiverS41.cs').read_text()
assert 'captive.IsPrisonerOfColony || captive.IsSlaveOfColony' in w
assert 'PromoteSapperR068(op,map,obstacle,escortedDuringAssault)' in p and 'reserved.Remove(sapper)' in w and 'reserved.Add(swap)' in w
assert 'sapper.carryTracker?.CarriedThing is Pawn' in w
assert 'Field corridor=Search(map,navigator,0,true,false,false,op,true,excluded)' in x and 'step+=toEdge?hazards[nid]*32:hazards[nid]' in x
assert 'openOnlyR068 && obstacle!=null' in x and 'FindOpenEdgeR068(map,op,navigator,allowedDanger,excluded)' in e
assert 'ExitWaypointR068(pawn.Map,op,pawn,order.Cell)' in j and 'i<=index+12' in x
print('R068 recorded evidence, role/route model and source integration checks PASS (not engine execution)')
