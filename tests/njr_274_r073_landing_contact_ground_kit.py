"""R073 source contracts and isolated policy model; not a RimWorld integration test."""
from pathlib import Path
s=Path('RaidersHaveFamilies/Source')
read=lambda n:(s/n).read_text()
contact=read('NJRPodContactR073.cs'); ops=read('RHFOperations.cs'); role=read('RHFRescueRoleJobGiverS41.cs'); kit=read('NJRGroundKitR073.cs'); fort=read('RHFVipEvacS311.cs'); ui=read('RHFRankUI.cs')
assert 'now-state.LastScan<5' in contact and 'now-state.LastPlan<15' in contact
assert 'state.Rooms.Contains(room)' in contact and 'Faction.OfPlayer' in contact
assert 'state.Fighting=fighting' in contact and 'EndCurrentJob(JobCondition.InterruptForced,false)' in contact
assert ops.index('NJRPodContactR073.Pulse(op,map,now)') < ops.index('NativeIssueCargoOnArrivalS311(op, now)',ops.index('NJRPodContactR073.Pulse(op,map,now)'))
assert 'PendingDropR073' in ops and 'njrPendingDropR073' in ops
assert role.index('NJRPodContactR073.Fighting(op)') < role.index('case RHFRoleS41.Engineer')
assert 'DispatchPaidSealsR073' in fort and 'foreach(IntVec3 cell in op.SealTargetsR069)' in fort
assert 'nameof(Pawn.GetGizmos)' in ui and 'RHFCharacterTabSize.SetExpanded' not in ui
assert 'HasAmmoOrMagazine' in kit and 'CurMagCount' in kit and 'AmmoDefs(comp)' in kit
assert 'TryReserveAmmo' in kit and 'Bill(party,price)' in kit and 'WillBeOverEncumberedAfterPickingUp' in kit
assert 'Apparel_ShieldBelt' in kit and 'ResetAmmoCount' in kit and 'HeavyGroundIssuedR073' in kit
assert 'NJRGroundKitR073.Dry(pawn)' in read('RHFCombatPlannerV125.cs')
assert 'NJRGroundKitR073.Dry(pawn)' in role and 'AttackMelee,turret' in role
roles=['builder','supplier','breacher','guard']
def decisions(contact, ready):
    if contact:return ['attack']*len(roles)
    return ['build:'+str(i) for i,ok in enumerate(ready) if ok]
assert decisions(True,[True]*4)==['attack']*4
assert decisions(False,[False,True,True])==['build:1','build:2']
def gun(mag,reserve,sidearm):
    return 'fire' if mag else 'reload' if reserve else 'switch' if sidearm else 'melee'
assert [gun(*x) for x in [(1,0,False),(0,5,False),(0,0,True),(0,0,False)]]==['fire','reload','switch','melee']
print('R073 landing contact, paid seals, CE logistics and UI contracts OK')
