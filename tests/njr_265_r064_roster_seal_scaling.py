"""R064: model + source contract; no C#/engine execution.
Recorded audit inputs are labeled R062; material stats below are synthetic."""
from pathlib import Path
from math import floor, ceil
s=Path(__file__).resolve().parents[1]/'RaidersHaveFamilies/Source'
force=(s/'NJRForceStrengthR017.cs').read_text(); seals=(s/'NJRSealBudgetR052.cs').read_text()
ops=(s/'RHFOperations.cs').read_text(); comp=(s/'NJRForceCompositionS42.cs').read_text()
threat=(s/'NJRThreatBudgetS41.cs').read_text()
# Recorded R062 final VIP: already 5 pawns; 97.2 points unaccounted for.
# No claim that a native 50-point kind actually exists in that faction.
def complete(budget,spent,count,cost):
    added=max(0,floor((budget-spent)/cost+1e-9));return count+added,spent+added*cost
assert complete(427.2,330,5,50)==(6,380)
assert complete(286.8,275,5,50)==(5,275)
assert complete(427.2,330,5,100)==(5,330)
for budget in (200,350,1000,6000,50000):
 for cost in (35,50,70,120,400):
    if budget<cost:continue
    n,spent=complete(budget,cost,1,cost)
    assert spent<=budget+1e-7 and budget-spent<cost+1e-7
# Distinguish a native overspend from a valid fill: no free supplemental pawn.
assert complete(100,110,2,35)==(2,110)
# Optional budget comes from the post-kit balance, not gross.
def roster(gross,kit,core):
    remain=gross-kit
    if remain<core:return None
    supply=min(300,.12*remain,remain-core)
    gear=min(.23*remain,3600,max(0,remain-supply-max(350,core))) if gross>=650 else 0
    return remain-supply-gear
assert roster(924.13,625.5,250)<roster(1083.72,625.5,250)
for gross in (900,1100,1500,3000,6000,12000,50000):
    b=roster(gross,625.5,250)
    if b is not None:assert 250-1e-7<=b<=gross-625.5+1e-7
# New forecast and funding model. Multiple materials are evaluated once;
# declared higher-tech recipe excluded. Native capacity remains runtime check.
def options(gross,kit,ordinary,materials,tech=4):
    available=max(0,gross-kit-5*ordinary)
    allowance=min(gross*.1,available)
    crew=max(5,floor(max(0,gross-kit-allowance)/ordinary))
    desired=max(2,(crew+1)//2);mass_limit=3*crew
    result=[]
    for name,unit_cost,unit_mass,hp,work,level in materials:
        if level>tech:continue
        count=min(desired,floor(min(allowance/unit_cost,mass_limit/unit_mass)))
        if count<2:continue
        score=hp/(max(1,work)**.35*max(1,unit_cost)**.25*max(1,unit_mass)**.15)
        result.append((count,score,name,count*unit_cost,count*unit_mass))
    if not result:return desired,[]
    max_count=max(x[0] for x in result)
    comparable=[(n,score*n/max_count,name,cost,mass) for n,score,name,cost,mass in result if n>=max(2,ceil(max_count*.8))]
    best=max(x[1] for x in comparable)
    eligible=[x for x in comparable if x[1]>=best*.65]
    for n,score,name,cost,mass in eligible:
        assert n<=desired and cost<=allowance+1e-7 and mass<=mass_limit+1e-7
    return desired,eligible
materials=[('steel',10,2,300,100,3),('mod_light',12,1.5,320,100,4),('hightech',1,.1,1000,10,5),('dense',10,100,1000,100,3)]
assert options(400,618,50,materials)[1]==[]
results=[options(g,618,50,materials) for g in (924.13,1083.72,1500,3000,6000,12000,50000)]
counts=[max(x[0] for x in choices) for desired,choices in results]
assert counts==sorted(counts) and counts[-1]>8 and counts[1]>counts[0],counts
assert {x[2] for x in results[-1][1]}=={'steel','mod_light'}
# Independent actual C# integration anchors, not a fake compiler.
assert force.count('SpendRosterR064(party,pawns);')==2
assert 'while(budget-spent>=cheapest)' in force and 'cost>budget-spent' in force
assert 'pawns.Add(soldier);spent+=cost;added++;' in force
assert 'if(spent>budget+0.01f)' in force
assert 'party.Points+=' not in force+ops
assert 'DesiredCount(int projectedCrew)' in seals and 'maxMass=3f*projectedCrew' in seals
assert 'Mathf.Clamp(2+Mathf.FloorToInt(points/1500f),2,8)' not in seals
assert 'stuff.techLevel>party.Faction.def.techLevel' in seals and 'item.thingDef.techLevel>party.Faction.def.techLevel' in seals
assert 'Rand.Value*total' in seals and 'm.Score>=best*0.65f' in seals
assert 'NJRSealBudgetR052.Plan(op,party,cost,' in ops and 'party.PodCostR060=cost' in ops
assert 'party.LoadoutBudgetS42=fieldRemainder*share;' in comp and 'LowTech(party.Faction)?0.23f:' in comp and '(party.Points-party.PodCostR060) * 0.12f' in ops
assert 'map.mapPawns.FreeColonistsSpawned' in threat and 'vanillaThreat=' in threat
print('PASS R064: recorded residual example, synthetic paid roster and wall scaling',counts,'; C#/game UNVERIFIED')
