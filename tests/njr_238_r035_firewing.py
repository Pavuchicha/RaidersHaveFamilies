"""Real R034 trace facts + revised source contracts, not gameplay tests."""
import json, math
from pathlib import Path
r=Path(__file__).resolve().parents[1];s=r/'RaidersHaveFamilies/Source'
a=json.loads((r/'tests/fixtures/r035_runtime_extract.json').read_text())
assert a['revision']=='R034' and a['events']==8709
assert len(a['roster'])==7 and sum(w.startswith('Gun_') for w in a['roster'].values())==3
assert sum(w=='MeleeWeapon_BreachAxe' for w in a['roster'].values())==2
assert len(a['casts'])==2
wave=[x for x in a['console'] if 'commit members=' in x['msg']]
regroup=next(x for x in a['console'] if 'regroup before second attempt' in x['msg'])
assert len(wave)==2 and wave[1]['tick']-regroup['tick']==90
assert sum(x['job']=='RunForCover' for x in a['jobs'])==9
force=(s/'NJRForceStrengthR017.cs').read_text();combat=(s/'NJRRescueFirebreakR034.cs').read_text();tactics=(s/'RHFTactical.cs').read_text();emergency=(s/'RHFCombatPlannerV125.cs').read_text()
early=force.split('if(humans>=minimum && (!requiresEngineer || hasEngineer))',1)[1].split('List<PawnKindDef> kinds=',1)[0]
assert early.index('SpendRosterR064(party,pawns);')<early.index('BalanceGroundRescue(op,party,pawns);')<early.index('PreparePodRosterR041(op,party,pawns);')<early.index('return;')
assert 'kind.combatPower<=cap+remaining' in force and 'remaining+cap-candidate.kindDef.combatPower' in force
assert 'using RimWorld.Planet;' in force
assert 'original.IsWorldPawn()' in force and 'PawnDiscardDecideMode.KeepForever' in force
assert 'if(!NJRGroundKitR073.CombatPrimaryR079(candidate.equipment?.Primary?.def,!party.Drop))' in force
assert 'party.Role!=(int)RHFStrikeRole.Rescue' in force
assert 'members>=12?2:1' in tactics
assert '!NJRRescueFirebreakR034.DirectGun(pawn)' in tactics
assert 'Position(p,map,op,e.Gun,e.Shelter,occupied,false,true,true)' in combat
assert 'regroup before second attempt' not in combat and 'e.Recovering.Contains(p)' in combat
assert 'bool canMove=localReady>=1' in combat and 'e.Recovering.Remove(p)' in combat
assert 'MaintainPosture' in emergency
# replay actual roster and native cover sequence under the policy; no automatic retry
shooters={int(p) for p,w in a['roster'].items() if w.startswith('Gun_')}
recovering=set(); broken=False
for job in a['jobs']:
 if job['tick']<wave[0]['tick'] or job['tick']>=wave[1]['tick']:continue
 if job['job']=='RunForCover':
  recovering.add(job['pawn']);broken |= len(recovering&shooters)*2>=len(shooters) or len(recovering)*2>=len(a['roster'])
assert broken
assert len(shooters)<math.ceil(len(a['roster'])*.75)==6
print('PASS R035: real roster, suppression and premature retry trace; source policy checks; no runtime proof')
