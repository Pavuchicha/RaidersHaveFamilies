"""R081 observed player-pawn melee jobs + policy models and source contracts. Not engine execution."""
from pathlib import Path
import json,math,collections
logs=json.loads(Path('tests/fixtures/r081_runtime.json').read_text());assert len(logs)==3
third=logs[2];assert third['targets']['202']=='Хозяин'
shots=[j for j in third['melee'] if j['target']==202 and j['weapon'].startswith('Gun_')]
assert len(shots)==18 and len(set(j['pawn'] for j in shots))==6
assert {j['issuer'] for j in shots}=={'RaidersHaveFamilies.RHFRescueRoleJobGiverS41','RimWorld.JobGiver_ReactToCloseMeleeThreat'}
assert collections.Counter(j['issuer'] for j in shots)=={'RaidersHaveFamilies.RHFRescueRoleJobGiverS41':8,'RimWorld.JobGiver_ReactToCloseMeleeThreat':10}
# CE reference formula, conservative adjacent-only exemption, never explosive/instant/unknown.
def shoulder(distance,target,ce,explosive=False,instant=False,known=True,moving=False,same=True,hostage=False):
    if explosive or not same or hostage:return False
    if not ce:return distance<=5
    if distance!=1 or instant or not known or moving:return False
    t=target-.25;minimum=min(1.5,t*.75) if t<=7.5 else t*.2
    return distance<minimum-.25
assert shoulder(1,5,True) and not shoulder(2,15,True)
assert not shoulder(1,5,True,instant=True) and not shoulder(1,5,True,moving=True)
assert not shoulder(1,5,True,explosive=True) and not shoulder(1,5,True,known=False)
assert shoulder(5,8,False) and not shoulder(5.1,8,False) and not shoulder(1,8,False,hostage=True)
# Ray model checks both sides of target; ally shoulder not a global exemption.
def blocked(source,target,ally,hostage=False):
    dx,dz=target[0]-source[0],target[1]-source[1];px,pz=ally[0]-source[0],ally[1]-source[1]
    length=dx*dx+dz*dz;dot=px*dx+pz*dz;cross=px*dz-pz*dx
    return dot>0 and (dot<length or (dot-length)**2<=4*length) and cross*cross<=(4 if hostage else 1)*length
assert blocked((0,0),(6,0),(3,0));assert blocked((0,0),(6,0),(7,0));assert not blocked((0,0),(6,0),(6,2));assert blocked((0,0),(6,0),(6,2),True)
s=Path('RaidersHaveFamilies/Source');r=(s/'NJRRangedContactR081.cs').read_text();contact=(s/'NJRCombatContactS44.cs').read_text();pod=(s/'NJRPodContactR073.cs').read_text();fire=(s/'RHFRescueFireDisciplineV136.cs').read_text();cast=(s/'NJRPrisonerCastGuardR050.cs').read_text()
assert 'NJRGroundKitR073.Dry(p))return NJRGroundKitR073.AlternateWeapon(p)' in r
assert 'NJRCombatContactS44.EngageTargetR073' in pod and '(!(t is Pawn) || NJRRangedContactR081.Melee(pawn))' in pod
assert 'NJRRangedContactR081.Shooter(soldier) && enemy is Pawn' in contact
assert 'JobGiver_ReactToCloseMeleeThreat' in r and 'h.Patch(m,postfix:' in r and 'RescueFor(p)??RHFOffenseDirectorS41.MissionFor(p)' in r
assert 'GetMinCollisionDistance' in r and 'alwaysFreeIntercept' in r and 'isInstant' in r and 'ally.pather?.Moving' in r
assert 'CanFireFrom(p,cell,target) && p.CanReach' in r and 'CanHitTargetFrom' in r
assert 'Cover(p.Map,target.Position,cell)' in r and 'score<baseline+18f' in r and 'now-state.Last<30' in r
assert 'if(i>=12)continue' in r and 'if(job?.def==JobDefOf.Goto && job.targetA.Cell==cell)return false' in r
assert 'NJRPodContactR073.Fighting(op)' in fire and 'UnsafeLine(op,pawn,target)' in cast
assert 'if(!hostage && dot<len && KnownBlastRadius(shooter)<=0f' in fire and 'MemberNearImpact(op.Targets' in fire
print('PASS R081: all 3 actual logs, 18 gunner melee requests, geometry/shoulder models and source contracts; NOT DLL/runtime')
