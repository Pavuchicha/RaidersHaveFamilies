"""R073 real-log regression and independent policy checks. Not a RimWorld runtime test."""
from pathlib import Path
from collections import deque
import json
r=Path(__file__).resolve().parents[1]; s=r/'RaidersHaveFamilies/Source'
f=json.loads((r/'tests/fixtures/r073_runtime.json').read_text())
assert f['revision']=='R073' and f['phase']==1 and not f['vip_freed'] and not f['launch']
assert len(f['squad'])==7 and f['final_stage']==3 and f['launcher_fueled']
assert len(f['watchdog'])==28 and all('actor=Burban replacement=Burban' in m for _,m in f['watchdog'])
assert len(f['attack_job_starts'])==29 and {hp for _,hp in f['door_hp_samples']}=={160}
assert len(f['walls'])==5 and f['missing']==[[120,150]] and f['reservation_failures']==4
assert len(f['missing_rejections'])==1192
# Model the prospective route once the door is opened. The sixth wall cuts
# the corridor to the pad; closing it early would isolate the captive.
walk=set(map(tuple,f['walk_local']))|{tuple(f['door'])}
def reachable(start,end,cells):
    q=deque([start]);seen={start}
    while q:
        x,z=q.popleft()
        for c in ((x+1,z),(x-1,z),(x,z+1),(x,z-1)):
            if c in cells-seen:seen.add(c);q.append(c)
    return end in seen
assert reachable(tuple(f['vip_pos']),tuple(f['assembly']),walk)
assert not reachable(tuple(f['vip_pos']),tuple(f['assembly']),walk-{tuple(f['missing'][0])})
# A failed single-person assault wing can borrow an eligible engineer. A
# real escort/emergency/cargo carrier is not an eligible replacement.
roster=[('Burban','assault',100,False),('Nostil','idle',0,False),('Tusk','building',0,False),('escort','idle',0,True)]
def select(roster,failed,now):
    valid=[p for p in roster if not p[3] and failed.get(p[0],-1)<=now]
    if not valid:return None
    return max(valid,key=lambda p:(p[1]!='building',p[2]))[0]
assert select(roster,{},0)=='Burban'
assert select(roster,{'Burban':3600},600)=='Nostil'
assert select(roster,{'Burban':3600,'Nostil':4200},1200)=='Tusk'
assert select(roster,{'Burban':3600,'Nostil':4200,'Tusk':4800},1800) is None
# The completion deadline cannot expire while the prisoner is still in jail.
assert 70040-53563>1800 and 70040-max(53563,70036)<1800
p=(s/'RHFRescuePlannerS41.cs').read_text(); w=(s/'NJREarlyWingR053.cs').read_text(); j=(s/'RHFRescueRoleJobGiverS41.cs').read_text(); c=(s/'JobDriver_RHFPodCargoS41.cs').read_text(); v=(s/'RHFVipEvacS311.cs').read_text(); b=(s/'RHFPodPlannerS41.cs').read_text()
assert 'board.Breacher=replacement??actor;' not in p and 'state.Failed[actor]=now+3600;' in p
assert 'BorrowReplacementR074(op,map,obstacle,reserved,actor,now)' in p
assert 'board.Assign(actor,RHFRoleS41.Hold,null,actor.Position,now)' in p
assert 'RejectUnworkableBarrier(op,obstacle,now)' in p and 'ExcludeFailedR074(op,obstacle,eligibleBreachR074,now)' in p and 'ExcludeFailedR074(op,obstacle,excludedBreach,now)' in p
assert 'state.Failures.TryGetValue(obstacle' in p and 'state.Failed.Clear();state.Target' not in p
assert 'state.Engineering.Remove(replacement);state.Assault.Add(replacement);reserved.Remove(replacement)' in w
assert w.count('BreachFailedR074')>=3 and 'idleOnly' in w
assert 'pawn.CanReserve(item) || !pawn.CanReserve(cell)' in c
assert 'now-Math.Max(op.PodStageStartedTickS311,op.PhaseStartTick)<1800' in v and 'op.PodConstructionStage<=3 && future!=null' in b
assert 'EarlySealSafeR051(op,vip,wall,stand)' in v and 'op.Targets?.Exists' in j
print('PASS R074: real stalled breach, 5/6 walls, replacement and bounded recovery model, post-release deadline (not gameplay)')
