"""R075 recorded oscillation; independent decision model and C# integration checks.
Does not execute native RimWorld jobs, shields or CE."""
import json
from pathlib import Path
r=Path(__file__).resolve().parents[1]
a=json.loads((r/'tests/fixtures/r076_runtime.json').read_text())
assert a['revision']=='R075' and a['pawn']=='Heft'
assert all(s['weapon']=='MeleeWeapon_BreachAxe' for s in a['samples'])
loop=[s for s in a['roles'] if 58458<=s['tick']<=60528]
assert len(loop)>=20 and len({tuple(x['cell']) for x in loop})==2
assert all(x['target'] is None and x['role']=='Advance' for x in loop)
assert not any(s['job']=='AttackMelee' for s in a['samples'])
# Eligibility and finite progress policy; shield state is NOT recorded in R075.
def eligible(p,now):
    return p['ready'] and p['melee'] and p['active_shield'] and p['reachable'] and now>=p['retry']
def select(ps,now):
    return min((p for p in ps if eligible(p,now)),key=lambda p:p['distance'],default=None)
def release_exposed(lead,elapsed):
    return lead is None or elapsed>=600 or lead['exposed'] or lead['distance']<=16
p=dict(ready=True,melee=True,active_shield=True,reachable=True,retry=0,distance=400,exposed=False)
q=dict(p,distance=10,melee=False)
assert select([q,p],0)==p
for key in ('ready','melee','active_shield','reachable'):
    assert select([dict(p,**{key:False})],0) is None
assert select([dict(p,retry=900)],899) is None
assert select([dict(p,retry=900)],900) is not None
assert not release_exposed(p,0) and release_exposed(p,600)
assert release_exposed(dict(p,exposed=True),90) and release_exposed(None,0)
s=(r/'RaidersHaveFamilies/Source/NJRRescueFirebreakR034.cs').read_text()
assert 'state?.ToString()=="Active"' in s and 'ActiveShieldR076(p)' in s
assert 'PlanVanguardR076(e,fighters,map,now);' in s
assert 'VanguardRetryR076[previous]=now+900' in s
assert 'board.Assign(p,RHFRoleS41.Advance,e.Gun,p.Position,now)' in s
assert 'return JobFor(JobDefOf.AttackMelee,e.Gun,600);' in s
assert s.index('if(e.Recovering.Contains(p) || NativeSuppression(p)==true)')<s.index('if(CloseMeleeR082(p,e,op) || p==e.VanguardR076 && (VanguardEligibleR076')
assert 'now-e.VanguardStartedR076<600' in s and 'StagingExposedToTurret(map,e.VanguardR076.Position)' in s
assert 'if(canMove && maneuver.Count>0)' in s
print('PASS R076: recorded Heft waypoint oscillation, active-shield eligibility, bounded vanguard selection and native job integration (not gameplay).')
