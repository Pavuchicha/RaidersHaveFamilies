"""Recorded R078 loadout failures + R079 budget/role models and source contracts. NOT engine execution."""
from pathlib import Path
import json
f=json.loads(Path('tests/fixtures/r079_runtime.json').read_text())
assert f['revision']=='R078' and len(f['actual'])==7
assert f['actual']['Cob']['primary']=='Weapon_GrenadeFrag'
assert f['actual']['Snuffler']['primary']=='CE_Weapon_GrenadeConcussion'
assert f['actual']['Gnugfur']['primary']=='MeleeWeapon_BreachAxe'
assert f['profiles']['Gnugfur']['shooting']==4 and f['profiles']['Gnugfur']['melee']==12
assert all(x['profile_spent']==0 for x in f['profiles'].values())
assert any('actual=2 requested=1 remaining=570.5' in x for x in f['records'])
assert any('paid=390.0' in x for x in f['records'])
assert any('profileReserve=0.0' in x for x in f['records'])
# Generic profiles, not names. Inputs below are illustrative; only the observed primary names above are runtime data.
def heavy(r,blast,damage,thrown=False,valid=True):return valid and not thrown and r>=18 and blast>=1 and damage>0
def primary(r,blast,damage,thrown=False,valid=True):return heavy(r,blast,damage,thrown,valid) or valid and not thrown and r>=12 and blast<1
assert not heavy(10,3,40,True) and not heavy(25,3,40,True)
assert not heavy(30,3,0,False,False) and heavy(32,3,40)
assert not primary(8,0,20) and primary(17,0,20) and primary(55,0,12)
# Mandatory purchases can use unused reserve, OPTIONAL ones cannot. Never add points.
def buy(total,spent,reserve,trained,cost,mandatory):
    free=max(0,total-spent-(max(0,reserve-trained) if not mandatory else 0))
    if cost>free:return spent,reserve
    spent+=cost;return spent,max(trained,min(reserve,trained+total-spent))
assert buy(570.5,390,100,0,100,False)==(390,100)
assert buy(570.5,390,100,0,100,True)==(490,80.5)
assert buy(570.5,490,80.5,0,90,True)==(490,80.5)
# Actual replacement is reversible and credits only the item removed, not a pile of abandoned gear.
def armor(old,new,old_price,new_price,required,shield,fits,budget):
    cost=max(0,new_price-old_price)
    return (new,cost) if new>old and not required and not shield and fits and cost<=budget else (old,0)
assert armor(.1,1,25,75,False,False,True,50)==(1,50)
for args in [(True,False,True,50),(False,True,True,50),(False,False,False,50),(False,False,True,49)]:
    assert armor(.1,1,25,75,*args)==(.1,0)
s=Path('RaidersHaveFamilies/Source');kit=(s/'NJRGroundKitR073.cs').read_text();armor=(s/'NJRAdaptiveLoadoutsS42.cs').read_text();gen=(s/'NJRCombatGenerationR070.cs').read_text();tactical=(s/'RHFTactical.cs').read_text();force=(s/'NJRForceStrengthR017.cs').read_text()
assert 'w.Valid && !w.Thrown && w.Range>=18f && w.Blast>=1f && w.Damage>0f' in kit
assert 'heavy && Number(Read(projectile.projectile,"explosionRadius"))<1f' in kit
assert 'FactionWeaponsR079' in kit and 'option.kind.weaponTags' in kit and 'DefDatabase<ThingDef>.AllDefsListForReading' in kit
assert 'if(!CombatPrimaryR079(primary,ground)' in kit and 'no affordable faction firearm' in kit
assert 'MandatoryAvailableR079(party):Available(party)' in kit and 'Available(RHFStrikeParty party)=>NJRCombatGenerationR070.GearRemaining(party)' in kit
assert 'PruneUnmatchedAmmoR079' in kit and 'ObsoleteAmmoR079' in kit and 'TryAdd(obsolete,false)' in kit
assert 'CanFitInInventory' in kit and 'CapacityR079(pawn,stack,n)' in kit and 'capacityBulk' in kit
assert 'PruneUtilityR079' in armor and 'RequiredR079(pawn,worn) || ShieldR079(worn)' in armor and 'FitsR079(pawn)' in armor
assert 'ArmorCandidatesR079' in armor and 'ArmorPotentialR079' in armor and 'actual>Math.Min(allowance,NJRCombatGenerationR070.GearRemaining(party))' in armor
assert 'points>=1700f' not in armor and 'bestRemoved' in armor and 'if(!committed)' in armor and 'pawn.apparel.Wear(old)' in armor
assert 'SetSkill(pawn,ranged?SkillDefOf.Melee:SkillDefOf.Shooting,1)' in gen and 'TraitProtected' in gen and 'TraitRetained' in gen
assert 'ReprofileSapperR079(candidate,party)' in tactical and 'PreparedR079(pawn)' in tactical
assert 'CombatPrimaryR079(candidate.equipment?.Primary?.def,!party.Drop)' in force
assert '[R079][RosterKit]' in kit and '[R079][FinalKit]' in gen
print('PASS R079: real R078 evidence, role/budget/capacity/armor models and source contracts; no engine execution')
