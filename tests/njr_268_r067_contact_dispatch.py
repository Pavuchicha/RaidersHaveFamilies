"""Reference models and source contracts, not engine tests."""
from pathlib import Path
s=Path(__file__).resolve().parents[1]/'RaidersHaveFamilies/Source'
read=lambda n:(s/n).read_text()
d=read('NJRPrisonerDefenseR047.cs'); c=read('NJRCombatContactS44.cs'); i=read('NJRContactIndexR067.cs'); p=read('RHFCombatPlannerV125.cs')
def allocate(contacts, guards, protected):
    assigned=set(); result={a:[] for a,v in contacts}
    for a,v in contacts:
        if v in guards and v not in assigned:
            result[a].append(v); assigned.add(v)
    for k in (0,1):
        for a,v in contacts:
            if len(result[a])!=k:continue
            candidate=next((g for g in guards if g not in assigned and g not in protected),None)
            if candidate is not None:
                result[a].append(candidate); assigned.add(candidate)
    return result
assert allocate([('A','VIP'),('B','V')],['V','G','E'],{'E'})=={'A':['G'],'B':['V']}
assert allocate([('A','V1'),('B','V2')],['V1','V2','G1','G2','E'],{'E'})=={'A':['V1','G1'],'B':['V2','G2']}
assert allocate([('A','VIP'),('B','VIP')],['G','E'],{'E'})=={'A':['G'],'B':[]}
def select(entries):return max(entries,key=lambda t:(t[1],t[2]))[0]
assert select([('near',False,100),('far',True,10)])=='far'
assert select([('a',False,100),('b',False,10)])=='a'
for r in range(1,40):
    old=[(x,z) for x in range(-r,r+1) for z in range(-r,r+1) if max(abs(x),abs(z))==r]
    new=[(x,z) for x in range(-r,r+1) for z in range(-r,r+1,1 if abs(x)==r else 2*r)]
    assert new==old and len(new)==8*r
assert 'List<Contact> Active' in d and 'HashSet<Pawn> Assigned' in d
assert 'state.Active.Find(x=>x.Attacker==attacker)' in d and 'state.Active.RemoveAll' in d
assert 'state.Assigned.Add(victim)' in d and 'assigned.Add(best)' in d
assert 'if(now-state.LastPulse<30)return' in d
assert 'for(int pass=0;pass<2;pass++)' in d and 'c.Responders.Count==pass' in d
assert 'CanReach' not in d.split('private static void Prefix',1)[1].split('private static void RefreshAll',1)[0]
assert 'NJRContactIndexR067.For(map)' in c and 'enemy.Faction!=Faction.OfPlayer' in c
assert 'ConditionalWeakTable<Map,Snapshot>' in i and 'now-snapshot.Tick<30' in i
assert 'weaponRange>0f' in c and 'weaponRange<=0f' in c
assert 'preferActionable && CanFireNow' in c and 'UnsafeLineFrom(op,soldier,enemy,cell)' in c
assert '(actionable && !bestActionable)' in p and 'accepted.targetA.Thing==target.Thing' in p
assert 'if(!GiveCombat(pawn,JobDefOf.Goto,point,state,now))' in p
assert 'score>=bestScore' in p and 'dz+=Math.Abs(dx)==radius?1:2*radius' in p
print('R067 reference models and source contracts PASS')

fire=read('RHFRescueFireDisciplineV136.cs'); roles=read('RHFRescueRoleJobGiverS41.cs')
for role in ('Engineer','PodSupply','Withdraw','Breach','BoardPod'):
    assert f'role==RHFRoleS41.{role}' in fire
assert 'if(pawn.carryTracker?.CarriedThing is Pawn)return null;' in fire
assert '!(pawn.carryTracker?.CarriedThing is Pawn)' in roles
