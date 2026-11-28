"""R074 runtime trace and R075 policy/source checks, not an engine test."""
from pathlib import Path
from collections import Counter
import json
r=Path(__file__).resolve().parents[1]; s=r/'RaidersHaveFamilies/Source'
f=json.loads((r/'tests/fixtures/r074_runtime.json').read_text())
assert f['revision']=='R074'
assert [t for t,_ in f['wall_blueprints']]==[51472]*5+[52212]
assert [t for t,_ in f['wall_finished']]==[52662,53157]
assert f['freed'][0]==51852 and f['fallback'][0]==56712
assert Counter(x[2] for x in f['haul_endings'])=={'InterruptForced':116,'Succeeded':4,'Incompletable':3}
o=f['last_operation']; assert o['phase']==2 and not o['launched'] and not o['try_pod'] and o['walls']==2
assert len(f['last_pawns'])==7 and all(p['job']=='Wait' for p in f['last_pawns'])
# Independent policy model: unsafe to close is not unsafe to deliver.
def interrupt(name,planned,safe,emergency=False):
    return emergency or (name=='FinishFrame' and planned and not safe)
for name in ['HaulToContainer','HaulToCell']:
    assert not interrupt(name,True,False) and interrupt(name,True,False,True)
assert interrupt('FinishFrame',True,False) and not interrupt('FinishFrame',True,True)
assert not interrupt('FinishFrame',False,False)
def recovery(phase,fortify,native,issued,attempt,launched):
    return phase==2 and fortify and (launched or (native and issued and not attempt and not launched))
assert recovery(2,True,True,True,False,False)
assert recovery(2,True,True,True,False,True)
assert not recovery(3,True,True,True,True,False)
assert not recovery(2,False,True,True,False,False)
assert not recovery(2,True,True,False,False,False)
p=(s/'RHFPodPlannerS41.cs').read_text(); v=(s/'RHFVipEvacS311.cs').read_text(); a=(s/'NJRRescueAccessR040.cs').read_text(); j=(s/'RHFRescueRoleJobGiverS41.cs').read_text(); c=(s/'JobDriver_RHFPodCargoS41.cs').read_text(); d=(s/'RHFRescuePlannerS41.cs').read_text()
assert 'name=="FinishFrame" && site!=null && op.PlannedBarricadesR055.Contains(site.Position)' in p
assert 'job.targetB.Thing,job.targetC.Thing,job.targetA.Thing' in p
assert 'now-prior.ChangedTick>=60' in p and 'WorkJob(p,site)==null' in p
assert 'controller?.SafeActiveWallR065(mission,pawn,site)!=true' in p and 'WallWorkCellR075' in p and 'WallWorkCellR075' in v
assert 'CancelUnfinishedSealsR058(op,faction,now)' in v and 'site.Destroy(DestroyMode.Cancel)' in v
assert '!stillCarrying && !executing && !available' in v
assert 'op.PodLaunchCompleted || AbortedFortifiedR075(op)' in a
assert 'innerContainer.Count==0' in a and 'structure.Faction!=Faction.OfPlayer' in a
assert 'if(AbortedFortifiedR075(op))return TryExitRepairR054' in a
assert all('FortifiedWithdrawalR075' in x for x in (a,j,c,d))
print('PASS R075: real R074 trace, delivery versus finish, aborted fortified exit; not gameplay')
