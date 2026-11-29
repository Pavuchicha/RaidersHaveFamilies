"""R079 observed failures, R080 policy models and source contracts. Not engine execution."""
from pathlib import Path
import json
f=json.loads(Path('tests/fixtures/r080_runtime.json').read_text())
assert f['revision']=='R079' and f['count']==51057
assert len([x for x in f['records'] if '[BreachSlot]' in x['msg']])==41
assert any('Молап' in x['msg'] and 'Apparel_SmokepopBelt' in x['msg'] for x in f['records'])
assert any('unavailable for Молап' in x['msg'] for x in f['records'])
assert sum(x['role']=='Hold' for x in f['initial']['orders'])==4
assert f['jobs']['Молап']['Wait']==307 and f['jobs']['Лаов']['Wait']==323
last=f['positions'][-1]['pawns'];assert last['Молап']['pos']==[132,201] and last['Моппхряк']['pos']==[123,166]
assert sorted(x['role'] for x in f['final']['orders'])==['Hold','Hold','Screen','Screen']
# One authorized barrier: choose a real local slot over a distant specialist.
def choose(actors):
    return next((n for n,d,ready,slot in sorted(actors,key=lambda a:a[1]) if d<=144 and ready and slot),None)
assert choose([('axe',1544,True,False),('rifle',10,True,True)])=='rifle'
assert choose([('axe',1544,True,False),('rifle',10,False,True)]) is None
assert choose([('axe',8,True,False),('rifle',10,True,True)])=='rifle'
# Replacement consumes only budget, actual gear is restored on failure.
def replace(old,new,available,required,fits):
    cost=max(0,new-old)
    return (True,cost) if not required and fits and cost<=available else (False,0)
assert replace(100,390,300,False,True)==(True,290)
assert replace(100,390,289,False,True)==(False,0)
assert replace(100,390,300,True,True)==(False,0)
assert replace(100,390,300,False,False)==(False,0)
# With observed cycle ~2340-4150t, longer exclusions avoid the original A/B loop.
reject={};cycle=[(62939,'A'),(63659,'B'),(64379,'C'),(65369,'A')]
for t,k in cycle:
    if k in reject:assert t<reject[k]
    else:reject[k]=t+7200
s=Path('RaidersHaveFamilies/Source');kit=(s/'NJRGroundKitR073.cs').read_text();p=(s/'RHFRescuePlannerS41.cs').read_text();role=(s/'RHFRescueRoleJobGiverS41.cs').read_text();route=(s/'RHFObjectiveRouteV128.cs').read_text()
assert 'Apparel_SmokepopBelt' in kit and 'RequiredR079(p,w)' in kit and 'if(!committed)' in kit
assert kit.index('// Fund protected melee')<kit.index('int existing=fresh.FindAll')
assert 'Bill(party,price);committed=true' in kit and 'ShieldUnavailable' in kit
assert 'route.Valid || (!op.TryPod && route.SearchPending) ? IntVec3.Invalid' in p
assert 'if(!op.TryPod && breachSlots.Count==0)' in p and '[LocalBreach]' in p
assert 'board.Breacher=p;breachSlots.Add(p,cell);allocated.Add(cell)' in p
assert 'state.Field.ExpandFor(laggards)' in p and 'state.Field.Waypoint(soldier,allocated)' in p
assert 'screened<Math.Max(1,op.Squad.Count/4)' in p and 'breachSlots.Count>0' in p
assert 'newMove=waiting' in p and 'ActiveShieldR076(pawn)' in role
assert 'holder.UnworkableBarriers[barrier]=now+(op.TryPod?1800:7200);' in route
assert 'baseRevision="R082"' in (s/'Diagnostics/NJRTestRecorderR030.cs').read_text()
print('PASS R080: actual R079 evidence, budget and local operator models, source guard contracts; no engine execution')
