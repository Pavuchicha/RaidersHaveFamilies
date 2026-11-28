// R073: paid, real CE ammo and native assault equipment. Reflection only
// at the CE boundary; without CE this module uses normal RimWorld things.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace RaidersHaveFamilies
{
    internal static class NJRGroundKitR073
    {
        private static readonly Type AmmoType=AccessTools.TypeByName("CombatExtended.CompAmmoUser");
        private static readonly Type InventoryType=AccessTools.TypeByName("CombatExtended.CompInventory");
        private static readonly Dictionary<Type,Dictionary<string,MemberInfo>> Members=new Dictionary<Type,Dictionary<string,MemberInfo>>();
        private static object Read(object instance,string name)
        {
            if(instance==null)return null;
            try
            {
                Type t=instance.GetType();
                if(!Members.TryGetValue(t,out var cache)){cache=new Dictionary<string,MemberInfo>();Members.Add(t,cache);}
                if(!cache.TryGetValue(name,out MemberInfo m)){m=(MemberInfo)AccessTools.Property(t,name)??AccessTools.Field(t,name);cache[name]=m;}
                return m is PropertyInfo p?p.GetValue(instance):m is FieldInfo f?f.GetValue(instance):null;
            }
            catch{return null;}
        }
        private static int Integer(object o,int fallback=0){try{return o==null?fallback:Convert.ToInt32(o);}catch{return fallback;}}
        private static float Number(object o){try{return o==null?0f:Convert.ToSingle(o);}catch{return 0f;}}
        private static object Comp(ThingWithComps thing,Type t)
        {
            if(t==null || thing==null)return null;
            foreach(ThingComp c in thing.AllComps)if(t.IsInstanceOfType(c))return c;
            return null;
        }
        private static object Ammo(ThingWithComps w)=>Comp(w,AmmoType);
        internal static bool Ground(RHFStrikeParty p)=>p!=null && !p.Drop && !p.Siege;
        // Native CE HasAmmoOrMagazine distinguishes empty gun + reserve ammo
        // (reload) from truly dry weapon (alternate weapon / melee).
        internal static bool Dry(Pawn pawn)
        {
            if(pawn?.Spawned!=true)return false;
            object comp=Ammo(pawn?.equipment?.Primary);
            if(!(Read(comp,"UseAmmo") is bool use) || !use)return false;
            if(Read(comp,"HasAmmoOrMagazine") is bool available && available)return false;
            if(Integer(Read(comp,"CurMagCount"))>0)return false;
            if(pawn?.inventory?.innerContainer==null)return false;
            var accepted=AmmoDefs(comp);
            if(accepted.Count==0)return false; // unknown optional API: do not falsely disarm
            foreach(Thing t in pawn.inventory.innerContainer)if(t.stackCount>0 && accepted.Contains(t.def))return false;
            return true;
        }
        private static readonly ConditionalWeakTable<Pawn,SwitchState> Switches=new ConditionalWeakTable<Pawn,SwitchState>();
        private sealed class SwitchState {internal int Last=-999;}
        // Return a native CE equip job, never call CE's job-writer from a
        // ThinkTree. If no sidearm is available the normal melee job uses fists
        // or the weapon's real melee verbs. Reload jobs are not interrupted.
        internal static Job AlternateWeapon(Pawn pawn)
        {
            if(!Dry(pawn) || pawn.inventory?.innerContainer==null || RHFCombatPlannerV125.IsCombatEmergencyJob(pawn))return null;
            int now=Find.TickManager.TicksGame;var state=Switches.GetValue(pawn,_=>new SwitchState());
            if(now-state.Last<90)return null;
            state.Last=now;
            JobDef equip=DefDatabase<JobDef>.GetNamedSilentFail("EquipFromInventory")??DefDatabase<JobDef>.GetNamedSilentFail("CE_EquipFromInventory");
            if(equip==null)return null;
            ThingWithComps best=null;int score=-1;
            foreach(Thing item in pawn.inventory.innerContainer)
            {
                if(!(item is ThingWithComps weapon) || weapon==pawn.equipment.Primary || NJRAdaptiveLoadoutsS42.UtilityWeaponR066(weapon.def) || (!weapon.def.IsRangedWeapon && !weapon.def.IsMeleeWeapon))continue;
                if(!EquipmentUtility.CanEquip(weapon,pawn))continue;
                int rank=0;
                if(weapon.def.IsMeleeWeapon)rank=1;
                else
                {
                    object ammo=Ammo(weapon);
                    if(Read(ammo,"UseAmmo") is bool use && use)
                    {
                        bool loaded=Integer(Read(ammo,"CurMagCount"))>0;var types=AmmoDefs(ammo);
                        if(!loaded)foreach(Thing stack in pawn.inventory.innerContainer)if(types.Contains(stack.def) && stack.stackCount>0){loaded=true;break;}
                        if(!loaded)continue;
                    }
                    rank=2;
                }
                if(rank>score){best=weapon;score=rank;}
            }
            if(best==null)return null;
            Log.Message("[NJR][R073][Dry] "+pawn.LabelShortCap+" switching to "+best.def.defName);
            return JobMaker.MakeJob(equip,best);
        }
        private static List<ThingDef> AmmoDefs(object comp)
        {
            var result=new List<ThingDef>();
            if(Read(Read(comp,"CurAmmoSet"),"ammoTypes") is IEnumerable links)
                foreach(object link in links)if(Read(link,"ammo") is ThingDef def && !result.Contains(def))result.Add(def);
            return result;
        }
        private static bool Damaging(ThingDef projectile)
        {
            string damage=projectile?.projectile?.damageDef?.defName??"";
            return damage.Length>0 && damage!="Smoke" && damage!="Flare" && damage!="Extinguish" && damage!="Foam" && damage!="Firefoam" && damage!="EMP";
        }
        private static ThingDef SelectAmmo(object comp,bool heavy)
        {
            ThingDef current=Read(comp,"CurrentAmmo") as ThingDef??Read(comp,"SelectedAmmo") as ThingDef;
            ThingDef best=null;float bestScore=float.MinValue;
            if(Read(Read(comp,"CurAmmoSet"),"ammoTypes") is IEnumerable links)
                foreach(object link in links)
                {
                    ThingDef ammo=Read(link,"ammo") as ThingDef,projectile=Read(link,"projectile") as ThingDef;
                    if(ammo==null || ammo.BaseMarketValue<=0f || ammo.stackLimit<=0 || !Damaging(projectile))continue;
                    float score=heavy?Number(Read(projectile.projectile,"armorPenetrationSharp"))*2f+Number(Read(projectile.projectile,"armorPenetrationBlunt"))*.1f+Number(Read(projectile.projectile,"explosionRadius"))*10f:0f;
                    if(!heavy && ammo==current)score+=1000f;
                    if(score>bestScore){best=ammo;bestScore=score;}
                }
            return best;
        }
        private static void Refresh(Pawn p)
        {
            object inventory=Comp(p,InventoryType);
            if(inventory!=null)try{AccessTools.Method(inventory.GetType(),"UpdateInventory",Type.EmptyTypes)?.Invoke(inventory,null);}catch{}
        }
        private static float Available(RHFStrikeParty party)=>Math.Max(0f,party.LoadoutBudgetS42-party.LoadoutSpentS42);
        // Mandatory battlefield supplies take priority over UNspent profile
        // allocation, not over paid training or the faction's total budget.
        private static void Bill(RHFStrikeParty party,float cost)
        {
            party.LoadoutSpentS42+=cost;
            party.ProfileBudgetR070=Math.Max(party.ProfileSpentR070,Math.Min(party.ProfileBudgetR070,party.ProfileSpentR070+Available(party)));
        }
        private static int ReserveAmmo(Pawn pawn,RHFStrikeParty party,int target,int maxUnits)
        {
            object comp=Ammo(pawn.equipment?.Primary);
            if(!(Read(comp,"UseAmmo") is bool use) || !use || pawn.inventory?.innerContainer==null)return 0;
            ThingDef ammo=SelectAmmo(comp,false);if(ammo==null)return 0;
            var compatible=AmmoDefs(comp);int held=0;
            foreach(Thing stack in pawn.inventory.innerContainer)if(compatible.Contains(stack.def))held+=stack.stackCount;
            int mag=Math.Max(1,Integer(Read(comp,"MagSize"),1));
            int wanted=Math.Min(maxUnits,Math.Max(0,target-held));
            int bought=0;float cost=ammo.BaseMarketValue;
            if(cost<=0f)return 0;
            while(wanted>0)
            {
                int n=Math.Min(ammo.stackLimit,Math.Min(wanted,(int)Math.Floor(Available(party)/cost)));
                if(n<=0)break;
                Thing stack=ThingMaker.MakeThing(ammo);stack.stackCount=n;
                while(n>0 && MassUtility.WillBeOverEncumberedAfterPickingUp(pawn,stack,n)){n/=2;stack.stackCount=Math.Max(1,n);}
                if(n==0){stack.Destroy();break;}
                // TryAdd may merge/destroy the source stack. Charge the known
                // physical quantity only once and do not use its post-add count.
                float price=cost*n;
                if(!pawn.inventory.innerContainer.TryAdd(stack)){if(!stack.Destroyed)stack.Destroy();break;}
                Bill(party,price);bought+=n;wanted-=n;
            }
            if(bought>0){Refresh(pawn);Log.Message("[NJR][R073][Ammo] pawn="+pawn.LabelShortCap+" ammo="+ammo.defName+" added="+bought+" prior="+held+" target="+target+" magazine="+mag);}
            return bought;
        }
        private static int TryReserveAmmo(Pawn pawn,RHFStrikeParty party,int target,int maxUnits)
        {
            try{return ReserveAmmo(pawn,party,target,maxUnits);}
            catch(Exception ex){Log.Warning("[NJR][R073][Ammo] "+pawn.LabelShortCap+": "+ex.Message);return 0;}
        }
        private static int Magazine(Pawn p)=>Math.Max(1,Integer(Read(Ammo(p?.equipment?.Primary),"MagSize"),1));
        internal static bool Heavy(ThingDef def)
        {
            if(def?.IsRangedWeapon!=true || NJRAdaptiveLoadoutsS42.UtilityWeaponR066(def))return false;
            string n=def.defName.ToLowerInvariant();
            if(n.Contains("flare") || n.Contains("smoke") || n.Contains("firefoam"))return false;
            if(n.Contains("rocket") || n.Contains("doomsday") || n.Contains("rpg") || n.Contains("bazooka") || n.Contains("recoilless") || n.Contains("antitank") || n.Contains("anti_tank") || n.Contains("grenadelauncher") || n.Contains("grenade_launcher") || n.Contains("minigun") || n.Contains("chargelance") || n.Contains("m72law"))return true;
            if(def.weaponTags!=null)foreach(string tag in def.weaponTags)
                if(tag!=null && (tag.IndexOf("AntiTank",StringComparison.OrdinalIgnoreCase)>=0 || tag.IndexOf("RocketLauncher",StringComparison.OrdinalIgnoreCase)>=0))return true;
            return false;
        }
        private static List<ThingDef> heavyCandidates;
        private static List<ThingDef> HeavyDefs()
        {
            if(heavyCandidates!=null)return heavyCandidates;
            heavyCandidates=DefDatabase<ThingDef>.AllDefsListForReading.FindAll(d=>Heavy(d) && !d.MadeFromStuff && d.BaseMarketValue>0f);
            heavyCandidates.Sort((a,b)=>a.BaseMarketValue.CompareTo(b.BaseMarketValue));return heavyCandidates;
        }
        internal static bool ProtectedHeavy(RHFStrikeParty party,Pawn pawn)=>Ground(party) && !NJRForceCompositionS42.LowTech(party.Faction) && Heavy(pawn?.equipment?.Primary?.def);
        private static bool IssueHeavy(Pawn p,RHFStrikeParty party)
        {
            ThingWithComps old=p.equipment?.Primary;if(old?.def?.IsRangedWeapon!=true || RHFTactical.IsBreachAxe(p) || p.WorkTagIsDisabled(WorkTags.Violent))return false;
            foreach(ThingDef def in HeavyDefs())
            {
                if(def.techLevel>party.Faction.def.techLevel || def.BaseMarketValue-old.MarketValue>Available(party))continue;
                ThingWithComps weapon=null;Thing stack=null;float bill=0f;bool installed=false,added=false,committed=false;
                try
                {
                    weapon=ThingMaker.MakeThing(def) as ThingWithComps;
                    if(weapon==null || !EquipmentUtility.CanEquip(weapon,p))continue;
                    bill=Math.Max(0f,weapon.MarketValue-old.MarketValue);
                    object comp=Ammo(weapon);
                    if(AmmoType!=null && comp==null)continue; // no invented CE gun or unsupported weapon
                    if(Read(comp,"UseAmmo") is bool use && use)
                    {
                        ThingDef ammo=SelectAmmo(comp,true);int mag=Math.Max(1,Integer(Read(comp,"MagSize"),1));
                        if(ammo==null || p.inventory?.innerContainer==null)continue;
                        MethodInfo load=AccessTools.Method(comp.GetType(),"ResetAmmoCount",new[]{ammo.GetType()});
                        // AmmoDef may be a subclass; use the one-parameter method.
                        if(load==null)foreach(MethodInfo m in AccessTools.GetDeclaredMethods(comp.GetType()))if(m.Name=="ResetAmmoCount" && m.GetParameters().Length==1){load=m;break;}
                        if(load==null)continue;
                        int rounds=Math.Min(ammo.stackLimit,mag*3);stack=ThingMaker.MakeThing(ammo);stack.stackCount=rounds;
                        bill+=(rounds+mag)*ammo.BaseMarketValue;
                        if(bill>Available(party) || MassUtility.WillBeOverEncumberedAfterPickingUp(p,stack,rounds))continue;
                        // Use the native CE magazine initializer and paid reserve.
                        load.Invoke(comp,new object[]{ammo});
                        if(Integer(Read(comp,"CurMagCount"))<=0)continue;
                    }
                    if(comp!=null && Read(comp,"UseAmmo") is bool uses && !uses && Read(comp,"HasMagazine") is bool magazine && magazine && Integer(Read(comp,"CurMagCount"))==0)
                    {
                        MethodInfo reset=AccessTools.Method(comp.GetType(),"ResetAmmoCount");
                        if(reset==null || reset.GetParameters().Length!=1)continue;
                        reset.Invoke(comp,new object[]{null});
                    }
                    if(bill>Available(party))continue;
                    p.equipment.Remove(old);p.equipment.AddEquipment(weapon);installed=p.equipment.Primary==weapon;
                    if(!installed)continue;
                    if(stack!=null)
                    {
                        added=p.inventory.innerContainer.TryAdd(stack,false);
                        if(!added){installed=false;continue;}
                    }
                    Bill(party,bill);committed=true;party.HeavyGroundIssuedR073++;
                    try{old.Destroy();}catch(Exception cleanup){Log.Warning("[NJR][R073][Heavy] old weapon cleanup: "+cleanup.Message);}
                    Refresh(p);
                    Log.Message("[NJR][R073][Heavy] pawn="+p.LabelShortCap+" weapon="+def.defName+" paid="+bill.ToString("F1"));return true;
                }
                catch(Exception ex){Log.Warning("[NJR][R073][Heavy] "+def.defName+": "+ex.Message);}
                finally
                {
                    // Only a completed, billed installation may survive.
                    if(!committed)
                    {
                        if(p.equipment.Primary==weapon)p.equipment.Remove(weapon);
                        if(p.equipment.Primary==null && !old.Destroyed)p.equipment.AddEquipment(old);
                        if(weapon!=null && p.equipment.Primary!=weapon && !weapon.Destroyed)weapon.Destroy();
                        if(stack!=null && !stack.Destroyed)stack.Destroy();
                    }
                }
                if(committed)return true;
                if(old.Destroyed)return false;
            }
            return false;
        }
        internal static bool WearingShield(Pawn p)=>p?.apparel?.WornApparel.Any(a=>a.def.defName=="Apparel_ShieldBelt" || a.AllComps.Any(c=>c.GetType().Name=="CompShield"))==true;
        internal static void EnsureShieldAfterGear(Pawn p,RHFStrikeParty party)
        {
            if(p?.equipment?.Primary?.def?.IsMeleeWeapon!=true || party?.Faction==null || RHFMod.Settings?.RoleEquipment!=true)return;
            if(Ground(party) || p.thingIDNumber%4!=0)try{Shield(p,party);}catch(Exception e){Log.Warning("[NJR][R073][Shield] "+e.Message);}
        }
        private static bool Shield(Pawn p,RHFStrikeParty party)
        {
            if(p?.equipment?.Primary?.def?.IsMeleeWeapon!=true || p.apparel==null || NJRForceCompositionS42.LowTech(party.Faction))return false;
            ThingDef def=DefDatabase<ThingDef>.GetNamedSilentFail("Apparel_ShieldBelt");if(def==null)return false;
            foreach(Apparel worn in p.apparel.WornApparel)if(worn.def==def || worn.AllComps.Any(c=>c.GetType().Name=="CompShield"))return true;
            // Industrial factions may buy this existing manufactured item;
            // primitives do not get it. No forced removal of incompatible armor.
            if(def.BaseMarketValue>Available(party) || !NJRApparelCompatibilityS43.CanAdd(p,def))return false;
            Apparel item=ThingMaker.MakeThing(def) as Apparel;if(item==null)return false;
            float price=item.MarketValue;
            if(price>Available(party)){item.Destroy();return false;}
            try{p.apparel.Wear(item);}
            catch(Exception ex){Log.Warning("[NJR][R073][Shield] "+ex.Message);}
            if(p.apparel.WornApparel.Contains(item)){Bill(party,price);Log.Message("[NJR][R073][Shield] pawn="+p.LabelShortCap+" paid="+price.ToString("F1"));return true;}
            if(!item.Destroyed && item.ParentHolder==null)item.Destroy();return false;
        }
        internal static void Prepare(RHFStrikeParty party,List<Pawn> fresh)
        {
            if(party?.Faction==null || fresh==null || RHFMod.Settings?.RoleEquipment!=true)return;
            bool ground=Ground(party);bool advanced=!NJRForceCompositionS42.LowTech(party.Faction);
            if(ground && advanced)
            {
                int existing=fresh.FindAll(p=>Heavy(p.equipment?.Primary?.def)).Count;
                int target=Math.Max(1,(int)(party.Points/4000f));
                int count=Math.Max(existing,party.HeavyGroundIssuedR073);
                foreach(Pawn p in fresh)if(count<target && !Heavy(p.equipment?.Primary?.def) && IssueHeavy(p,party))count++;
                Log.Message("[NJR][R073][Heavy] actual="+count+" requested="+target+" remaining="+Available(party).ToString("F1"));
            }
            // One magazine top-up per shooter before the next priority.
            if(ground && AmmoType!=null)foreach(Pawn p in fresh)
                TryReserveAmmo(p,party,Math.Max(12,Magazine(p)*3),Math.Max(12,Magazine(p)*2));
            if(advanced)foreach(Pawn p in fresh)
                if(p.equipment?.Primary?.def?.IsMeleeWeapon==true && (ground || p.thingIDNumber%4!=0))
                    try{if(!Shield(p,party))Log.Message("[NJR][R073][Shield] unavailable for "+p.LabelShortCap);}catch(Exception ex){Log.Warning("[NJR][R073][Shield] "+ex.Message);}
            if(ground && AmmoType!=null)
                // Fair rounds of supply: one magazine per shooter per pass,
                // aim for eight carried magazines (or six heavy reloads).
                for(int pass=0;pass<8 && Available(party)>0f;pass++)
                    foreach(Pawn p in fresh)
                    {
                        int mag=Magazine(p);int goal=Heavy(p.equipment?.Primary?.def)?Math.Max(6,mag*6):Math.Max(120,mag*8);
                        TryReserveAmmo(p,party,goal,Math.Max(8,mag));
                    }
        }
    }
}
