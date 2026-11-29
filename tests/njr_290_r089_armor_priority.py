"""Recorded R088 regression and independent R089 policy model. No runtime/compile claim."""
from pathlib import Path
import json,re,math
f=json.loads(Path('tests/fixtures/r089_runtime.json').read_text()); logs=f['logs']
assert f['first']['data']['baseRevision']=='R088'
forecasts=[x for x in logs if '[R088][Forecast]' in x]
assert len(forecasts)==2 and all('reserve=39.8 oldReserve=477.2' in x for x in forecasts)
last=[x for x in logs if '[R088][Final]' in x][-7:]
assert sum('weapon=Gun_HeavySMG' in x for x in last)==6
assert sum('Ammo_45ACP_HP' in x for x in last)==4
assert any('Apparel_CrownStellic:Bioferrite' in x for x in last)
assert any('Gun_ChargeRifle' in x and 'fit=0.503' in x for x in logs if '[R088][Frontier]' in x)
buys=[x for x in logs if '[R088][Buy]' in x];second=logs[max(i for i,x in enumerate(logs) if '[R088][Forecast]' in x):];packs=[x for x in second if 'type=apparel key=CE_Apparel_Backpack' in x]
assert len(packs)==4 and abs(sum(float(re.search('paid=([0-9.]+)',x)[1]) for x in packs)-124.32)<.001
# Same model of reservation and tier ordering, using recorded numbers.
def reserve(av,core,prev,forecast,hard):return max(0,av-core) if hard else min(max(0,av-core),max(prev,forecast))
assert math.isclose(reserve(839.8,350,477.2,39.8,True),489.8)
assert reserve(500,350,400,10,True)==150
assert reserve(839.8,350,477.2,39.8,False)==477.2
# penetration upgrade cannot be displaced by even a free optional purchase
priority=lambda tier,fit,gain,cost: tier*10000+(fit*1000 if tier>0 else 0)+min(999,gain/(30+max(0,cost))**.65)
assert priority(2,.432,.05,148.6)>priority(0,0,100,0)
assert priority(2,.503,.05,327.8)>priority(2,.12,4,1)
s=Path('RaidersHaveFamilies/Source/NJRJointProcurementR088.cs').read_text()
assert 'MarketLegalR089(d)' in s and 'd.destroyable' in s and '"Crown"' in s and '"Apparel_VisageMask"' in s
assert 'if(name=="CarryBulk"||name=="CarryWeight")continue' in s
assert 'fit+.001f<currentFit' in s and 'PenetrationUpgradeR089' in s
assert 'cost>penetrationFunds+.001f' in s and 'fairPass=false' in s
assert 'float upgrade=package.Cost;' in s and 'ReserveR089(available,core,previous,bestGear' in s
assert 'catalogBestFit=' in s and 'cheapestBestUpgrade=' in s
print('PASS R089: actual R088 log evidence and independent policy regressions; live optimization not verified')
