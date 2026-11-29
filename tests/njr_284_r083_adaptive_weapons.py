"""R082 observed generation and R083 isolated score/budget/coverage contracts. Not C# execution."""
from pathlib import Path
import json
f=json.loads(Path('tests/fixtures/r083_runtime.json').read_text())
assert [x['events'] for x in f]==[8695,2930] and all(x['revision']=='R082' for x in f)
log=f[0]['logs'];assert sum('weapon=CE_GrenadeLauncher ground=True heavy=True' in l for l in log)==2
assert any('gear=662.8' in l for l in log) and any('paid=245.4' in l for l in log)
assert any('Ammo_45ACP_HP:75' in l for l in log)
# Model same-category CE penetration and vanilla residual armor; deliberately synthetic game stats.
def effectiveness(samples,ce,pen):
    vals=[(1 if a<=.001 else max(.02,min(1,(pen-a)/max(.01,pen)))) if ce else 1-.75*max(0,min(1,a-pen)) for a,w in samples]
    return .75*sum(v*w for v,(_,w) in zip(vals,samples))/sum(w for _,w in samples)+.25*min(vals)
def score(d,p,c,s):return (d+25)*effectiveness(s,True,p)/(1+c*.035)
light=[(0,.8),(1,.2)];heavy=[(12,.8),(20,.2)]
assert score(30,3,1,light)>score(14,25,2,light)
assert score(14,25,2,heavy)>score(30,3,1,heavy)
assert effectiveness([(0,1)],True,0)==1
assert effectiveness([(.8,1)],False,.7)>effectiveness([(.8,1)],False,.1)
# A single expensive round cannot be selected when full promised reserves are unaffordable.
def affordable(remaining,price,mag,stack,heavy):return price*(mag+min(stack,mag*(3 if heavy else 2)))<=remaining
assert affordable(90,1,30,100,False) and not affordable(89,1,30,100,False)
assert not affordable(20,7,1,100,True)
def diversity(count,blast):return 1/(1+count*.65+blast*.70)
assert 90*diversity(0,0)>120*diversity(1,1)
s=Path('RaidersHaveFamilies/Source');kit=(s/'NJRGroundKitR073.cs').read_text();survey=(s/'NJRDefenseSurveyR083.cs').read_text();dispatch=(s/'RHFMissionIntegrityV130.cs').read_text();force=(s/'NJRForceStrengthR017.cs').read_text()
assert dispatch.index('NJRDefenseSurveyR083.Capture(map,')<dispatch.index('IncidentDefOf.RaidEnemy.Worker.TryExecute(parms)')
assert 'FreeColonistsSpawned' in survey and 'CoversBodyPart(part)' in survey and 'GetStatValue(StatDefOf.ArmorRating_Sharp)' in survey
assert 'GetNotMissingParts()' in survey and 'EffectCache' in survey and 'ConditionalWeakTable<RHFStrikeParty,Survey>' in survey
assert 'PairScoreR083(d,party,heavy' in kit and 'SelectAmmo(comp,heavy,party' in kit and 'armorPenetrationSharp' in kit and 'armorPenetrationBlunt' in kit
assert 'cur.SetValue(comp,best);sel.SetValue(comp,best);count.SetValue(comp,loaded)' in kit and 'count.SetValue(comp,oldCount)' in kit
assert 'if(stack.def==ammo)held+=stack.stackCount' in kit and 'Bill(party,cost);done=true' in kit
assert 'longOnly:true' in kit and 'WeaponRange(p)>=32f' in force and 'NJRDefenseSurveyR083.Variety' in kit
assert 'if(bill>limit)continue;' in kit and 'EquipmentUtility.CanEquip(weapon,p)' in kit and 'd.techLevel<=party.Faction.def.techLevel' in kit
assert '[R083][Kit]' in kit and '[R083][Survey]' in survey
print('PASS R083: two real R082 traces, armor-dependent ammo score, paired affordability, native coverage, budget rollback, role diversity (no engine execution)')
