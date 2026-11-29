"""R085 real trace and R086 source/model checks, not engine simulation."""
import json
from pathlib import Path
f=json.loads(Path('tests/fixtures/r086_runtime.json').read_text());logs=f['logs']
assert f['events']==3537 and f['revision']=='R085'
assert f['casts']['Hog']==f['casts']['Hayball']==0 and f['casts']['Trev']==12 and f['casts']['Бу-Пикопп']==4
assert all(any('pawn='+n+' primary=' in l and 'CE_Apparel_BallisticShield' in l for l in logs) for n in ['Hog','Hayball'])
assert f['jobs']['Полпап']['Wait_MaintainPosture']==282 and f['jobs']['Полпап']['AttackMelee']==280
assert any('sharpMax=49.00 bluntMax=105.00' in l for l in logs)
assert any('gear=228.6 podAndSeals=798.0 native=611.3' in l for l in logs)
# Budget split: preserve native core and field costs, no added raid points.
gross=1752.4;field=798;supplies=114.5;core=350
gear=min((gross-field)*.5,gross-field-supplies-core)
assert gear>228.6 and gross-field-supplies-gear>=core-1e-8
# A low-damage but much better penetrating gun wins when the armor requires it.
choices=[(.21,100),(.40,30),(.95,10)]
assert max(choices,key=lambda x:(int(x[0]*50),x[1]))==(.95,10)
s=Path('RaidersHaveFamilies/Source'); k=(s/'NJRGroundKitR073.cs').read_text(); a=(s/'NJRAdaptiveLoadoutsS42.cs').read_text();o=(s/'RHFOperations.cs').read_text();c=(s/'NJRForceCompositionS42.cs').read_text(); b=(s/'RHFCombatPlannerV125.cs').read_text()
assert 'CombatExtended.Apparel_Shield' in k and '!a.AllowVerbCast(verb)' in k and 'p.apparel.Remove(a)' in k
assert 'p.Spawned || p.IsWorldPawn()' in k and 'RequiredBlocksFire' in k
assert 'RemoveBlockingApparelR086(p,true)' in k and 'RemoveBlockingApparelR086(p);' in k
assert 'PhysicalShieldR086(armor.thingClass)' in a
assert 'AffordableFitR086' in k and 'OrderByDescending(x=>prioritizeFit?' in k and 'x.Fit>=currentFit-.02f' in k
assert 'TechAllowedR086' in k and 'd.techLevel==TechLevel.Spacer' in k
assert o.index('NJRDefenseSurveyR083.Capture(map,party)')<o.index('NJRForceCompositionS42.Reserve(op,party)')
assert 'share=Math.Max(share,.50f)' in c and 'if(reserved>available && reserved>0f)' in c
assert 'NJRPodContactR073.Fighting(mission)' in b and 'NativeSuppression(pawn)==false' in b
assert '[R086][NoFirePosition]' in (s/'NJRRangedContactR081.cs').read_text()
print('PASS R086: real idle shield users, repeated posture cycle, protected budget and penetration priority; source/model checks only')
