"""R087 trace reproduction, independent budget auction model, active integration contracts.
Not execution of the compiled mod; real game catalog and timings need a runtime test.
"""
from pathlib import Path
import json,math
f=json.loads(Path('tests/fixtures/r088_runtime.json').read_text())
assert [x['events'] for x in f]==[2749,5981]
assert all(x['first']['data']['baseRevision']=='R087' for x in f)
assert any('allocated=1752.9' in x for x in f[0]['logs'])
assert any('allocated=4326.7' in x for x in f[1]['logs'])
assert any('trainingReserve=261.4' in x for x in f[1]['logs'])
assert sum('weapon=Gun_Revolver ' in x for x in f[0]['logs'] if '[R087][CloseFinal]' in x)==3
assert sum('weapon=Gun_Revolver ' in x for x in f[1]['logs'] if '[R087][CloseFinal]' in x)==11
# Independent model of priority, no presets or separate category wallets.
def price(x):return max(0,x)*.7
def run(budget,offers):
    used=set(); chosen=[]
    while True:
        options=[(key,kind,cost,gain) for key,kind,cost,gain in offers if key not in used and cost<=budget+1e-8 and gain>.012]
        if not options: break
        key,kind,cost,gain=max(options,key=lambda x:x[3]/(30+x[2])**.65)
        budget-=cost;used.add(key);chosen.append((key,kind,cost))
    return chosen,budget
items=[('weapon:a','weapon',price(300),3),('armor:a','armor',price(100),1),('skill:a','skill',12,.2),('ammo:a','ammo',price(40),.9),('trait:b','trait',35,.4)]
small,left=run(100,items);large,left2=run(500,items)
assert all(x[0]!='weapon:a' for x in small) and any(x[0]=='weapon:a' for x in large)
assert len({x[1] for x in large})==5
assert abs(sum(x[2] for x in large)+left2-500)<1e-6
assert math.isclose(price(400-200)+price(2)*max(0,60-30),182)
assert price(100-200)==0
def fire(damage,rate,fit):return damage*rate*(.035+.965*fit*fit)
assert fire(18,4,.8)>fire(24,5,.12)
s=Path('RaidersHaveFamilies/Source');k=(s/'NJRJointProcurementR088.cs').read_text();g=(s/'NJRCombatGenerationR070.cs').read_text();c=(s/'NJRForceCompositionS42.cs').read_text()
assert 'NJRGroundKitR073.JointPrepareR088(party,fresh,builders)' in g
assert 'Applied=true,Quota=0f' in g and g.index('JointPrepareR088(party,fresh,builders)')<g.index('NJRGroundKitR073.Prepare(party,fresh)')
assert 'ForecastGearR088(party' in c and 'party.ProfileBudgetR070=0f' in c
assert 'Enum.GetValues(typeof(QualityCategory))' in k and 'StuffsR088(d,stuffs,party)' in k
assert 'AmmoDefs(comp)' in k and 'AmmoProjectileR084(comp,ammo)' in k and 'reset.Invoke(comp,new object[]{v.AmmoDef})' in k
assert 'EquipmentUtility.CanEquip(weapon,p)' in k and '!a.AllowVerbCast(verb)' in k and 'FitsR079(p)' in k
assert 'offers.Values.Where(x=>x!=null).OrderByDescending(x=>x.Priority)' in k and 'TrainingOfferR088(p,party,engineers.Contains(p)' in k
assert 'party.ProfileBudgetR070=party.ProfileSpentR070' in k and 'party.LoadoutSpentS42+=price' in g
assert 'foreach(Thing stack in stacks)if(!stack.Destroyed)stack.Destroy()' in k and 'TryAdd(t,false)' in k
assert 'party.Drop&&(LauncherR085(v.Def)||ProjectileBlastR085(v.Projectile)>0f)' in k
assert '[R088][FinalInvalid]' in k and '[R088][Ledger]' in k and '[R088][Frontier]' in k
print('PASS R088: 2 real R087 logs, independent auction/price/penetration models and active integration contracts; no runtime claim')
