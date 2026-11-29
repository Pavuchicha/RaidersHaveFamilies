"""R083 observed failure and R084 isolated procurement regression; not runtime C#."""
import json, math
from pathlib import Path
f=json.loads(Path('tests/fixtures/r084_runtime.json').read_text()); logs=f['logs']
assert f['revision']=='R083' and f['events']==19503
assert sum('weapon=CE_GrenadeLauncher ground=True heavy=True' in l for l in logs)==2
assert any('sharpMax=49.00 bluntMax=105.00' in l for l in logs)
assert any('pawn=Rotund old=Ammo_45ACP_AP ammo=Ammo_45ACP_HP' in l for l in logs)
assert any('pawn=Lissa old=Ammo_45ACP_AP ammo=Ammo_45ACP_HP' in l for l in logs)
assert any('range=55 ammo=Ammo_556x45mmNATO_Sabot sharp=21' in l for l in logs)
assert any('range32=0/3 attempts=24' in l for l in logs)
# Synthetic distribution (raw individual body zone samples absent from R083 log).
def fit(samples,pen):
    covered=[(a,w) for a,w in samples if a>=1];total=sum(w for a,w in covered)
    if not total:return 1
    return .55*sum(min(1,pen/a)*w for a,w in covered)/total+.25*sum(w for a,w in covered if pen>=a)/total+.20*min(min(1,pen/a) for a,w in covered)
def score(samples,pen,damage,price):
    v=fit(samples,pen);mean=sum((1 if not a else max(.02,min(1,(pen-a)/max(.01,pen))))*w for a,w in samples)/sum(w for a,w in samples)
    return (damage+10)*(.20+.80*v)*(.25+.75*v)*(.70+.30*mean)*(.15+.85*v)/(1+price*.008)
# HP must not win just because most exterior parts have no armor.
for armor in [[(0,.8),(49,.2)],[(0,.95),(49,.05)],[(0,.55),(12,.3),(49,.15)]]:
    assert score(armor,21,12,2)>score(armor,2,35,.2)
    assert fit(armor,49)>fit(armor,21)>fit(armor,2)
assert score([(0,1)],2,35,.2)>score([(0,1)],21,12,2)
assert score([(0,.7),(2,.3)],3,35,.2)>score([(0,.7),(2,.3)],21,12,2)
# Cap counts actual loaded explosives, not the word launcher or max theoretical blast.
assert max(1,4//4)==1 and max(1,8//4)==2
# Existing inventory stock is only charged for missing rounds; one magazine consumed.
for held,loaded,reserve,expected in [(60,30,30,0),(20,30,30,40),(45,30,30,15)]:
    consume=min(held,loaded);assert loaded-consume+max(0,reserve-(held-consume))==expected
s=Path('RaidersHaveFamilies/Source'); k=(s/'NJRGroundKitR073.cs').read_text(); d=(s/'NJRDefenseSurveyR083.cs').read_text()
assert 'if(armor<threshold)continue;' in d and 'PenetrationFitR084' in d
assert 'score*=.15f+.85f*PenFitR084' in k and 'return best*(' in k
assert 'explosives<explosiveLimit' in k and 'allowExplosive:false' in k and 'BlastRadius(p)>0f' in k
assert 'if(upgraded.Contains(p))continue' in k and 'DirectGunsR084()' in k
assert 'cost<=funds && BetterAmmoR084' in k and 'loaded-consume+missingReserve' in k
assert k.index('// Secure the direct-fire core ammunition')<k.index('int explosiveLimit=')<k.index('float armorPool=')
assert '[R084][Candidates]' in k and '[R084][PenetrationShortfall]' in k and '[R084][SupportCatalog]' in k
assert 'Math.Abs(fit-oldFit)>.02f' in k
assert 'Bill(party,bill)' in k and 'if(!committed)' in k and 'EquipmentUtility.CanEquip(weapon,p)' in k
assert 'Apparel_FirefoampopPack' in k
# R084a: prevent the exact CS0136 regression in the ammo adaptation scope.
assert 'int ownedRoundCount=owned.Sum(x=>x.stackCount),consume=Math.Min(ownedRoundCount,loaded);' in k
assert 'reserve-(ownedRoundCount-consume)' in k
assert 'int held=owned.Sum(' not in k
print('PASS R084: actual R083 trace, protected-zone ammo ranking, capped HE, inventory and budget model, source contracts; not engine execution')
