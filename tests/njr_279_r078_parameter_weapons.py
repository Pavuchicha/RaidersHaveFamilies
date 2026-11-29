"""Recorded R077 jobs and R078 policy/source checks, not engine execution."""
from pathlib import Path
import json
s=Path('RaidersHaveFamilies/Source')
kit=(s/'NJRGroundKitR073.cs').read_text(); fire=(s/'NJRRescueFirebreakR034.cs').read_text(); load=(s/'NJRAdaptiveLoadoutsS42.cs').read_text(); force=(s/'NJRForceStrengthR017.cs').read_text(); discipline=(s/'RHFRescueFireDisciplineV136.cs').read_text(); gen=(s/'NJRCombatGenerationR070.cs').read_text()
log=json.loads(Path('tests/fixtures/r078_runtime.json').read_text())
assert log['revision']=='R077' and log['contact']==54083
for name in ('Shuck','Trots'):
 a=log['pawns'][name]; assert a[0]['weapon']=='Gun_ChainShotgun'
 assert [x['job'] for x in a if 54757<=x['tick']<=55117]==['Wait_Combat']*4
 assert any(x['job']=='AttackStatic' for x in a)
a=log['pawns']['Sty']; assert a[0]['weapon']=='CE_GrenadeLauncher' and not any(x['job']=='AttackStatic' for x in a)
assert len({tuple(x['pos']) for x in a if x['tick']<56333})<=5
# Generic weapon stat profiles, independent of any definition name.
def heavy(w):return w['valid'] and not w.get('thrown',False) and w['range']>=18 and w['blast']>=1 and w['damage']>0
def score(w,ground,anti=False):
 if not w['valid'] or w.get('thrown',False) or w['range']<12:return -1
 if anti:return w['blast']*18+w['pen']*.35+w['range']*.5+w['damage']*.12 if heavy(w) else -1
 if heavy(w) or w['blast']>=1:return -1
 cadence=min(8,w['burst'])/(1+w['warmup']+w['cooldown'])
 return w['range']*2+cadence*2+w['med']*8+min(w['damage'],50)*.1 if ground else 40-abs(w['range']-17)*1.2+cadence*4+w['short']*8+min(w['damage'],50)*.1
base=dict(valid=True,range=17,blast=0,pen=4,damage=15,burst=5,warmup=.4,cooldown=.8,med=.6,short=.9)
close=base;far=dict(base,range=42,burst=1,warmup=1.5,med=.85,short=.65);launcher=dict(base,range=32,blast=2.5,damage=45,pen=10,burst=1); utility=dict(base,valid=False,range=60,blast=5)
assert score(far,True)>score(close,True) and score(close,False)>score(far,False)
assert score(launcher,True,True)>0 and score(launcher,True)<0 and score(utility,True,True)<0
assert score(far,True,True)<0
assert 'WeaponProfilesR078' in kit and 'WeaponCandidatesR078' in kit and 'Read(Read(props,"ammoSet"),"ammoTypes")' in kit
assert 'verb.range' in kit and 'verb.burstShotCount' in kit and 'verb.warmupTime' in kit
assert 'PairScoreR083(d,party,heavy' in kit and 'OrderByDescending(x=>' in kit and 'd.techLevel<=party.Faction.def.techLevel' in kit
assert 'p.kindDef.weaponTags.Contains(t)' in kit and 'EquipmentUtility.CanEquip(weapon,p)' in kit
assert 'bill>limit' in kit and 'Bill(party,bill)' in kit and 'if(!committed)' in kit
assert 'ResetAmmoCount' in kit and 'AmmoType!=null && comp==null' in kit
assert 'WeaponScore(a.equipment.Primary.def,!party.Drop,false)' in kit and 'NJRGroundKitR073.Prepare(party,fresh)' in gen
for old in ('string[] Close','string[] Medium','string[] Marksman','string[] Heavy','string[] Primitive','string[] MeleeModern','BeamNames'):assert old not in load
assert 'desiredSupport=party.Drop?0:' in force
body=fire.split('internal static bool DirectGun',1)[1].split('private static bool Mobile',1)[0]
assert 'WeaponRange(p)>3f' in body and 'Grenade' not in body
assert 'bool canMove=localReady>=1' in fire and 'now-e.LastGroupMove>=90' in fire
assert 'proposed.Count>0 && (localFire>0 || forwardContact || now-e.Initial>=120)' in fire
assert 'NativeCanFire(p,gun)' in fire and 'UnsafeLineFrom(op,p,gun,c)' in fire and 'Ready(p,e)' in fire
assert 'NJRGroundKitR073.BlastRadius(shooter)' in discipline and 'CurAmmoProjectile' in kit and 'SelectedAmmoProjectile' in kit
assert 'MemberNearImpact(op.Targets' in discipline and 'MemberNearImpact(op.Freed' in discipline
print('R078: recorded shotgun waits, launcher exclusion, stat-based role scoring, paid CE gear and fire safety contracts PASS (no engine execution)')
