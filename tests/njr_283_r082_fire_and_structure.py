"""R081 observed failures and R082 source/policy checks; not a game test."""
from pathlib import Path
import json,math
first,second=json.loads(Path('tests/fixtures/r082_runtime.json').read_text())
assert first['revision']==second['revision']=='R081'
assert (first['count'],second['count'])==(17441,4662)
assert first['pawns']['Chonk']['samples']['AttackMelee']==2
assert 'CE_FlareGun' in first['pawns']['Flebe']['weapons']
assert any('actual=1 requested=1' in l for l in first['records'])
assert second['pawns']['Мойап']['jobs']['AttackMelee']==353
assert second['pawns']['Gnugfur']['samples']=={'Wait':20}
assert second['pawns']['Porky']['samples']=={'Wait':18}
# Illustrative, not actual CE definitions: same projectile supplies all properties.
def impact(dmg,factor,blast,pen):return dmg*factor*(1+min(3,blast)*.2)*(1+min(20,pen)*.025)
def throughput(impact,burst,warm,cool):return impact*min(8,max(1,burst))/(1+warm+cool)
def support(r,blast,i,t):return r>=24 and i>0 and (blast>=1 or i>=38 or (r>=34 and t>=25))
assert support(42,0,impact(25,1,0,8),throughput(impact(25,1,0,8),6,.5,1))
assert not support(12,0,impact(25,1,0,8),100)
assert not support(42,4,impact(25,0,4,8),0)
assert impact(50,1.5,2,8)>impact(25,1,2,8)
assert math.ceil((5-1)*.5)==2
s=Path('RaidersHaveFamilies/Source');kit=(s/'NJRGroundKitR073.cs').read_text();fire=(s/'NJRRescueFirebreakR034.cs').read_text();pod=(s/'NJRPodContactR073.cs').read_text();range_ai=(s/'NJRRangedContactR081.cs').read_text();discipline=(s/'RHFRescueFireDisciplineV136.cs').read_text()
assert 'StructureImpactR082(projectile)' in kit and 'buildingDamageFactor' in kit and 'StructureThroughputR082(w)' in kit
assert 'Math.Ceiling(Math.Max(1,combatants-1)*.50f)' in kit and 'if(bill>limit)continue;' in kit
assert 'UtilityWeaponR066(held.def)' in kit and 'def.defName=="CE_FlareGun"' in kit
assert 'if(AmmoType!=null)foreach(Pawn p in fresh)' in kit
assert 'now-state.LastCombatWake>=60' in pod and 'IsCombatEmergencyJob(p)' in pod and 'j.def==JobDefOf.Wait || j.def==JobDefOf.Wait_Combat' in pod
assert 'if(CanFire(p,op,e.Gun))return e.Gun' in fire and 'CloseMeleeR082' in fire
assert 'now-e.FirstFireReadyR082>=90' in fire and 'immediateContact || readyGuns==0' in fire
assert 'HoldTurretFireR082' in discipline
assert 'route?.FirstBarrier' in fire and 'PermitsAssaultBreach(p,order.Objective)' in fire and 'StagingExposedToTurret(map,cell)' in fire
assert 'NativeSuppression(p)==false' in fire and 'now-e.LastGroupMove>=90' in fire
assert 'CanFireFrom(p,options[i],gun)' in fire and 'CanFireFrom(p,cell,target) && p.CanReach' in range_ai
assert 'MemberNearImpact(op.Targets' in discipline and 'hostage ? cross*cross>4L*len' in discipline
print('PASS R082: real logs, support profile, bounded idle wake, focus fire and authorised parallel breach contracts; not engine execution')
