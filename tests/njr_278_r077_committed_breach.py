"""R076 runtime evidence + independent policy checks, not native gameplay."""
import json
from pathlib import Path
R=Path(__file__).resolve().parents[1];S=R/'RaidersHaveFamilies/Source'
a=json.loads((R/'tests/fixtures/r077_runtime.json').read_text())
assert a['revision']=='R076'
assert any(x['tick']==53577 and x['method']=='EndCurrentJob' and x['args'][0]=='InterruptForced' for x in a['job_events'])
assert any(x['job']=='AttackMelee' and x['target']==32398 for x in a['vanguard'])
assert any(x['tick']==53608 and x['job']=='Wait_Combat' and x['pos']==[115,162] for x in a['vanguard'])
assert any(x['downed'] for x in a['vanguard'])
assert all(x['hp']==250 for x in a['console']) and len(a['console'])==2
assert any('operators=0' in x['msg'] for x in a['stall'])
assert {tuple(x['pos']) for x in a['door']}=={(122,163),(122,164)}
assert all(x['job']=='Wait' for x in a['door'])
assert any([122,162] in r['cells'] and r['barrier']['pos']==[121,159] for r in a['routes'])
# Close contact remains committed with a depleted shield; native emergency always wins.
def committed(shield,ready,melee,d2,same_target):
    return ready and melee and (shield or (d2<=64 and same_target))
assert committed(False,True,True,50,True)
assert not committed(False,False,True,50,True)
assert not committed(False,True,True,65,True)
assert not committed(False,True,True,50,False)
# No slot: oscillation is not progress, new actual best distance is progress.
best=25;start=0;failed=False
for tick,d in [(90,36),(180,25),(270,36),(360,25),(450,36),(540,25),(630,36)]:
    if d<best:best=d;start=tick
    if tick-start>=600:failed=True
assert failed
# A pass-through cell can be traversed, but not used as a strike position.
def native_leg(nodes,standable,closed,exposed,risk):
    return bool(nodes) and len(nodes)<=48 and nodes[-1] in standable and not any(c in closed or (not risk and c in exposed) for c in nodes[1:])
path=[(122,164),(122,163),(122,162),(122,161),(122,160),(121,160)]
assert native_leg(path,{(121,160)},set(),set(),False)
assert not native_leg(path,{(121,160)},{(122,162)},set(),False)
assert not native_leg(path,{(121,160)},set(),{(122,162)},False)
assert native_leg(path,{(121,160)},set(),{(122,162)},True)
f=(S/'NJRRescueFirebreakR034.cs').read_text();g=(S/'NJRRescueFormationR032.cs').read_text();p=(S/'RHFRescuePlannerS41.cs').read_text();r=(S/'RHFObjectiveRouteV128.cs').read_text();b=(S/'RHFCombatPlannerV125.cs').read_text()
assert 'fighters.Contains(previous) && VanguardContinueR077(previous,e)' in f
assert 'ActiveShieldR076(p) || (p==e.VanguardR076' in f and 'LengthHorizontalSquared<=64' in f
assert 'VanguardEligibleR076(p,e) || VanguardContinueR077(p,e)' in f
assert 'now-e.LastGroupMove>=180' in f and 'VanguardRelease' in f
assert '(p.Position-e.Gun.Position).LengthHorizontalSquared<=(e.Shelter-e.Gun.Position).LengthHorizontalSquared' in f
assert 'FindPathNow(pawn.Position,destination' in g and 'obstruction!=null' in g and 'foundStart && foundEnd' in g
assert 'StrikeCandidatesR077' in g and 'GenAdj.OccupiedRect' in g
assert 'GroundBreachSlotR077(actor,obstacle' in p and 'now-state.NoSlotSinceR077>=600' in p
assert 'distance<state.NoSlotDistanceR077' in p and 'RejectUnworkableBarrier(op,obstacle,now)' in p
assert 'if(name=="CommsConsole")return true;' in r and 'building.def?.passability!=Traversability.Impassable' in r
assert 'building.def.defName=="CommsConsole"?3000:0' in r and 'pawn.CanReach(barrier,PathEndMode.Touch,Danger.Deadly)' in b
print('PASS R077: recorded charge cancellation and zero-slot oscillation; native-path/commitment source guards and policy models (not gameplay).')
