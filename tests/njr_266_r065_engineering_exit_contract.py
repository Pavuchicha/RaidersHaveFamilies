"""Regression model and source anchors; no game/C# execution."""
from pathlib import Path
import json
root=Path(__file__).resolve().parents[1]; s=root/'RaidersHaveFamilies/Source'
read=lambda name:(s/name).read_text()
pod=read('RHFPodPlannerS41.cs'); vip=read('RHFVipEvacS311.cs'); exit=read('RHFRescuePlannerS41.cs'); access=read('NJRRescueAccessR040.cs'); cargo=read('JobDriver_RHFPodCargoS41.cs'); launch=read('RHFEnemyPodLaunchS41.cs')
def leases(jobs, sites, unsafe):
    out={}; occupied=set()
    for p,kind,target in jobs:
        if kind in ('FinishFrame','HaulToContainer','Refuel') and target in sites and target not in unsafe and target not in occupied:
            out[p]=target;occupied.add(target)
    return out
jobs=[('a','FinishFrame','wall1'),('b','HaulToContainer','pad'),('c','FinishFrame','wall2'),('d','FinishFrame','colonistbed'),('e','FinishFrame','pad')]
assert leases(jobs,{'wall1','wall2','pad'},{'wall2'})=={'a':'wall1','b':'pad'}
assert leases(jobs,{'wall1','wall2','pad'},set())=={'a':'wall1','b':'pad','c':'wall2'}
def move_result(start,desired,actual,carried,ok):return ok and start!=desired and actual==desired and not carried
for ok in (False,True):
    assert not move_result(1,2,1,False,ok)
    assert not move_result(1,2,2,True,ok)
assert move_result(1,2,2,False,True)
def retry(now,failed_at,same_pair):return now>=failed_at+90 and (not same_pair or now>=failed_at+300)
assert not retry(89,0,False) and retry(90,0,False) and not retry(299,0,True) and retry(300,0,True)
def roles(edges,actors,targets,target):return {p:('repair' if p in actors and targets.get(p)==target else 'exit' if connected else 'hold') for p,connected in edges.items()}
assert roles({'a':False,'b':False,'c':True,'d':True},{'a','b'},{'a':'door','b':'different'},'door')=={'a':'repair','b':'hold','c':'exit','d':'exit'}
last=0;hp=100
for now,new in [(90,100),(180,90),(270,90),(1380,90)]:
    if new<hp:last=now
    hp=new
assert last==180 and now-last>=1200
fixture=json.loads((root/'tests/fixtures/r056_runtime.json').read_text());assert fixture['boards']['R054 post-launch: reachable=0 isolated=5 recovery=False']==159
assert json.loads((root/'tests/fixtures/r062_cargo_loop.json').read_text())['count']==59078
assert 'KeepActiveEngineeringR065(op,map,board,op.Squad,occupied,deliverySlotsR063,now,wallSafe)' in pod
assert pod.index('KeepActiveEngineeringR065(op,map,board,op.Squad')<pod.index('IntVec3 unload=RHFPodSupplyS41.UnloadCell')
assert 'job.targetC.Thing' in pod and 'wallSafe(p,site)' in pod and 'SiteClaimedR065' in vip
assert 'probe<(op.PreplannedSealsR069?8:2)' in vip and 'op.PlannedBarricadesR055.Count<=before' in vip
assert 'action.Actors.Contains(soldier)' in exit and 'now-action.LastProgress<1200' in exit
assert 'ChooseAlternateR065' in exit and 'RejectExitActionR065(op,action.Target,now)' in exit
assert 'RejectedExitR065' in access and 'navigator.CanReach(member.Position' in access
assert 'dropped.Position!=job.targetB.Cell' in cargo and 'MarkMoveFailedR065' in cargo and 'EndJobWith(JobCondition.Incompletable)' in cargo
assert 'RetryAt=now+90,Until=now+300' in cargo and 'ProjectJobNameR065(jobName)' in launch
print('R065: engineering and recovery contract model + integration anchors PASS (not engine execution)')
