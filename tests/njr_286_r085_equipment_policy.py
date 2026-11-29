"""R084a diagnostic reproduction + R085 procurement source invariants. Not C# runtime."""
import json,math
from pathlib import Path
f=json.loads(Path('tests/fixtures/r085_runtime.json').read_text())
assert [x['events'] for x in f]==[19130,6083]
for x in f:
    assert x['first']['data']['baseRevision']=='R084'
    assert sum('weapon=CE_GrenadeLauncher range=44 ammo=Ammo_40x46mmGrenade_HEDP sharp=63' in l and 'blast=0.0' in l for l in x['logs'])>=4
assert any('total=5 guns=4 axes=1 heavy=4' in l for l in f[0]['logs'])
assert any('total=6 guns=5 axes=1 heavy=4' in l for l in f[1]['logs'])
# Model the observed HEDP shape: primary impact + independent explosion and fragments.
def radius(base,components):
    for name,rad in components:
        if 'Explosive' in name: base=max(base,1,rad)
        if 'Fragments' in name: base=max(base,3,rad)
    return base
assert radius(0,[('CompProperties_ExplosiveCE',.5),('CompProperties_Fragments',0)])>=3
assert radius(0,[])==0 and radius(1,[])==1
for drop,n,expected in [(True,4,0),(True,20,0),(False,3,0),(False,4,1),(False,5,1),(False,8,2)]:
    assert (0 if drop else n//4)==expected
# Positive net price only, for replacements and ammo; no refund or multiplier applied twice.
def price(v):return max(0,v)*.7
assert math.isclose(price(100),70) and price(-50)==0
assert math.isclose(price(400-200)+20*price(2),168)
assert price(100)<=80<100
s=Path('RaidersHaveFamilies/Source'); k=(s/'NJRGroundKitR073.cs').read_text(); p=(s/'NJRProcurementR085.cs').read_text()
assert 'EquipmentCostFactor=0.7f' in p and 'Math.Max(0f,marketValue)*EquipmentCostFactor' in p
assert 'ProjectileBlastR085(projectile)>0f' in k and 'Read(props,"explosiveRadius")' in k and '"Fragments"' in k
assert 'AmmoSet_LauncherGrenade' in k and 'if(!w.Direct || w.Launcher)return -1f' in k
assert 'allowExplosive=heavy && ground && allowExplosive' in k and 'party.Drop?0:Math.Max(0,shooters/4)' in k
assert 'if(!allowExplosive && ExplosiveR085(p))currentScore=-1f' in k
assert 'TryOwnedDirectR085(p)' in k and 'NoAffordableDirect' in k and 'economical:true' in k
assert 'MandatoryAvailableR079(party)/Math.Max(1,replacements.Count-i)' in k
assert 'party.ExplosiveIssuedR085+=finalExplosives' in k and 'njrExplosiveIssuedR085' in (s/'RHFOperations.cs').read_text()
assert 'NJRProcurementR085.Price(weapon.MarketValue-(old?.MarketValue??0f))' in k
assert 'NJRProcurementR085.Price(ammo.BaseMarketValue)' in k and 'NJRProcurementR085.Price(item.MarketValue-credit)' in k
assert 'party.LoadoutSpentS42+=cost' in k # caller computes discounted price once
assert 'NJRProcurementR085.Price(candidate.MarketValue-removed.Sum(a=>a.MarketValue))' in (s/'NJRAdaptiveLoadoutsS42.cs').read_text()
assert 'NJRProcurementR085.Price(item.MarketValue-previous)' in (s/'NJRCombatGenerationR070.cs').read_text()
assert 'NJRProcurementR085.Price(replacement.MarketValue-(previous?.MarketValue??0f))' in (s/'RHFTactical.cs').read_text()
assert 'NJRProcurementR085.Price(item.MarketValue)' in (s/'NJROrbitalSupportS42.cs').read_text()
assert 'NJRProcurementR085' not in (s/'NJRForceCompositionS42.cs').read_text()
assert 'NJRGroundKitR073.ProjectileBlastR085(projectile)>0f' in (s/'NJRRangedContactR081.cs').read_text()
print('PASS R085: both R084 traces, HEDP component regression, drop exclusion, ground cap, discounted gear ledger and fire safety (static/model only)')
