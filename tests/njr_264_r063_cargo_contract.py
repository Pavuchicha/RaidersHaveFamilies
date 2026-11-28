"""Source contract + abstract retry model, NOT RimWorld execution or compilation."""
from pathlib import Path
import json
r=Path(__file__).resolve().parents[1]; s=r/'RaidersHaveFamilies/Source'
record=json.loads((r/'tests/fixtures/r062_cargo_loop.json').read_text())
assert record['count']>=59000 and record['first']<record['last']
c=(s/'JobDriver_RHFPodCargoS41.cs').read_text();g=(s/'RHFRescueRoleJobGiverS41.cs').read_text();v=(s/'RHFVipEvacS311.cs').read_text();p=(s/'RHFPodPlannerS41.cs').read_text()
assert 'internal static bool Unload(' in c
assert 'if(delivered<=0 || removed<=0)return false;' in c
assert 'if(pawn.Position==job.targetA.Cell && RHFPodSupplyS41.Unload(op,pawn))return;' in c
assert 'EndJobWith(JobCondition.Incompletable)' in c
assert 'state.RetryAt=now+90' in c and 'state.BadCellUntil=now+300' in c
assert 'pawn.Reserve(job.GetTarget(TargetIndex.A),job,1,-1,null,errorOnFailed)' in c
assert 'CargoForCellR063(op,pawn,c)==null' in c and 'ground.CanStackWith(item)' in c
assert g.count('RHFPodSupplyS41.UnloadJobR063(')==2
assert 'RHFPodSupplyS41.Unload(op,p)' not in v
assert 'if(wallWorker==null)wallWorker=engineer;' in v
assert 'deliverySlotsR063.Add(unload)' in p and 'new HashSet<IntVec3>(deliverySlotsR063)' in p
# The proposed retry state must bound failed attempts, reject a stale cell,
# and not count no-op as success. Abstract model only; no game/API assumptions.
class Carrier:
    def __init__(self): self.next=0; self.bad=None; self.bad_until=0; self.qty=20
    def attempt(self,t,cell,physical):
        if t<self.next or cell==self.bad and t<self.bad_until: return 'blocked'
        before=self.qty; self.qty-=min(physical,self.qty)
        if self.qty<before:return 'success'
        self.next=t+90;self.bad=cell;self.bad_until=t+300;return 'failure'
x=Carrier();assert x.attempt(0,'A',0)=='failure'
assert all(x.attempt(t,'A',0)=='blocked' for t in range(1,300))
assert x.attempt(90,'B',20)=='success' and x.qty==0
ys=[Carrier() for _ in range(5)];n=0
for t in range(12000):
    for y in ys:n+=y.attempt(t,str(t%7),0)=='failure'
assert n<=5*(12000//90+1)
print('PASS R063 source contracts and abstract retry model; recorded R062 no-op storm:',record['count'],'events. C# / game NOT run.')
