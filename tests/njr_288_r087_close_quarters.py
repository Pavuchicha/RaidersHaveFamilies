"""R086 trace + R087 pure procurement model, not C# or game runtime."""
from pathlib import Path
import json
f=json.loads(Path('tests/fixtures/r087_runtime.json').read_text()); logs=f['logs']
assert f['revision']=='R086' and f['events']==1641
for before,after in [('Gun_HeavySMG','Gun_Revolver'),('Gun_Revolver','Gun_BoltActionRifle'),('Gun_ChainShotgun','Gun_AssaultRifle'),('Gun_Autopistol','Gun_Revolver')]:
    assert any('old='+before+' weapon='+after+' ground=False' in x for x in logs)
assert any('sharpMax=49.00 bluntMax=105.00' in x for x in logs)
assert any('weapon=Gun_BoltActionRifle range=55' in x and 'sharp=23' in x for x in logs)
assert any('weapon=Gun_AssaultRifle range=55' in x and 'sharp=21' in x for x in logs)
assert f['unique_generation_errors']>0
# Synthetic handling parameters; actual R086 trace does not report all stats.
def handling(w):
    r,burst,warm,cool,mass,bulk,minimum,acc,mag=w
    c=min(8,max(1,burst))/(.65+warm+cool)
    return max(.12,min(1.35,(.65+.35*min(1.5,c))/(1+.30*max(0,warm-.7)+.18*max(0,mass-3)+.045*max(0,bulk-5)+.8*minimum)/(1+max(0,r-32)/30)*(.85+.15*min(1,max(0,acc)))))
def close(w):
    r,b,warm,c,m,bulk,minimum,a,mag=w
    return 6<=r<=42 and minimum<=2 and warm<=1.8 and m<=7 and bulk<=12
def repeating(w):return w[1]>=2 or w[8]>=12 and w[2]+w[3]<=1.9
def upgrade(old,new,of,nf,os,ns):
    if ns<=0:return False
    if os<=0:return True
    if close(old) and not close(new):return False
    om=max(0,of)*handling(old); nm=max(0,nf)*handling(new)
    if repeating(old) and not repeating(new) and (nf<of+.15 or ns<os*1.10):return False
    if not close(old) and close(new) and nm>=om and ns>=os*.90:return True
    return nm>om+.035 and ns>=os*.90 or nm>=om-.015 and ns>os*1.10
smg=(30,4,.5,1,3,5,0,.9,30); shotgun=(24,3,.8,1,4,6,0,.9,12)
rifle=(55,1,2,1.5,5,9,0,.9,5); assault=(55,3,1,1,4,8,0,.9,30); revolver=(12,1,.5,1,1,1,0,.9,6)
compact_ap=(33,4,.5,1,4,6,0,.9,25); short_ap=(10,3,.5,.8,2,3,0,.9,15)
assert not upgrade(smg,rifle,.12,.40,15,40)
assert not upgrade(shotgun,assault,.10,.38,10,40)
assert not upgrade(smg,revolver,.12,.207,15,30)
assert upgrade(smg,compact_ap,.12,.65,15,40)
assert upgrade(rifle,compact_ap,.40,.38,20,25)
assert upgrade(smg,short_ap,.12,.60,15,40)
assert upgrade(smg,rifle,0,.4,-1,10) # legal fallback for unusable old weapon
s=Path('RaidersHaveFamilies/Source'); k=(s/'NJRGroundKitR073.cs').read_text()
assert 'bool closeDoctrine=party.Drop && !heavy' in k and 'closeDoctrine?DropUpgradeR087(' in k
assert 'if(oldClose && !newClose)return false' in k and 'fit<oldFit+.15f' in k
assert 'CloseHandlingR087(x.Def)' in k and 'x.Fit>=currentFit-.02f' in k
assert 'RegularProcurementR087(d)' in k and '"CompUniqueWeapon"' in k
assert '"AccuracyShort","AccuracyMedium","RangedWeapon_Cooldown","Mass","Bulk"' in k
assert '[R087][CloseCatalog]' in k and '[R087][CloseFinal]' in k
assert 'BetterAmmoR084(score,fit,bestScore,bestFit' in k
assert 'party.Drop?0:Math.Max(0,shooters/4)' in k and 'EquipmentCostFactor=0.7f' in (s/'NJRProcurementR085.cs').read_text()
print('PASS R087: recorded four downgrades, synthetic close-role/penetration tradeoffs, preserved ground and ammo policy')
