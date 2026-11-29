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
using RimWorld.Planet;
using Verse;
using Verse.AI;

namespace RaidersHaveFamilies
{
    internal static partial class NJRGroundKitR073
    {
        private static readonly Type AmmoType=AccessTools.TypeByName("CombatExtended.CompAmmoUser");
        private static readonly Type AmmoDefTypeR079=AccessTools.TypeByName("CombatExtended.AmmoDef");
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
                if(!EquipmentUtility.CanEquip(weapon,pawn) || weapon.def.IsRangedWeapon && (!HasDamagingProfile(weapon.def) || LauncherR085(weapon.def)))continue;
                int rank=0;
                if(weapon.def.IsMeleeWeapon)rank=1;
                else
                {
                    object ammo=Ammo(weapon);
                    if(ProjectileBlastR085(Read(ammo,"CurAmmoProjectile") as ThingDef)>0f || ProjectileBlastR085(Read(ammo,"SelectedAmmoProjectile") as ThingDef)>0f)continue;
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
            return !(Read(projectile?.projectile?.damageDef,"harmsHealth") is bool harms && !harms) && damage.Length>0 && damage!="Smoke" && damage!="Flare" && damage!="Extinguish" && damage!="Foam" && damage!="Firefoam" && damage!="EMP";
        }
        // CE HEDP can have projectile.explosionRadius == 0 while a separate
        // ExplosiveCE component detonates and launches fragments. Inspect the
        // resolved projectile definition, not the weapon/munition label.
        private static readonly Dictionary<ThingDef,float> BlastCacheR085=new Dictionary<ThingDef,float>();
        internal static float ProjectileBlastR085(ThingDef projectile)
        {
            if(projectile?.projectile==null)return 0f;
            if(BlastCacheR085.TryGetValue(projectile,out float cached))return cached;
            float radius=Math.Max(0f,Number(Read(projectile.projectile,"explosionRadius")));
            if(projectile.comps!=null)foreach(CompProperties props in projectile.comps)
            {
                if(props==null)continue;
                string kind=props.GetType().Name;
                if(kind.IndexOf("Explosive",StringComparison.OrdinalIgnoreCase)>=0)
                    radius=Math.Max(radius,Math.Max(1f,Math.Max(Number(Read(props,"explosiveRadius")),Number(Read(props,"explosionRadius")))));
                if(kind.IndexOf("Fragments",StringComparison.OrdinalIgnoreCase)>=0)
                    radius=Math.Max(radius,Math.Max(3f,Number(Read(props,"fragRange"))));
            }
            return BlastCacheR085[projectile]=radius;
        }
        // Read real damage definition and projectile together, never combine the
        // strongest shell's penetration with another shell's blast/damage.
        private static float StructureImpactR082(ThingDef projectile)
        {
            if(!Damaging(projectile))return 0f;
            var prop=projectile.projectile;
            float damage=Number(Read(prop,"damageAmountBase"));
            if(damage<=0f)damage=Number(Read(prop.damageDef,"defaultDamage"));
            float factor=Number(Read(prop.damageDef,"buildingDamageFactor"),1f);
            if(factor<=0f || damage<=0f)return 0f;
            float pen=Math.Max(Number(Read(prop,"armorPenetrationSharp")),Number(Read(prop,"armorPenetrationBase")));
            float blast=ProjectileBlastR085(projectile);
            return damage*factor*(1f+Math.Min(3f,blast)*.20f)*(1f+Math.Min(20f,pen)*.025f);
        }
        private static float Number(object o,float fallback){return o==null?fallback:Number(o);}
        private static ThingDef SelectAmmo(object comp,bool heavy,RHFStrikeParty party=null,float funds=float.MaxValue,int mag=1,bool allowExplosive=true)
        {
            ThingDef current=Read(comp,"CurrentAmmo") as ThingDef??Read(comp,"SelectedAmmo") as ThingDef;
            ThingDef best=null;float bestScore=float.MinValue,bestFit=-1f;
            if(Read(Read(comp,"CurAmmoSet"),"ammoTypes") is IEnumerable links)
                foreach(object link in links)
                {
                    ThingDef ammo=Read(link,"ammo") as ThingDef,projectile=Read(link,"projectile") as ThingDef;
                    if(ammo==null || ammo.BaseMarketValue<=0f || ammo.stackLimit<=0 || !Damaging(projectile))continue;
                    if(heavy && StructureImpactR082(projectile)<=0f)continue;
                    if((!heavy || !allowExplosive) && ProjectileBlastR085(projectile)>0f)continue;
                    if(NJRProcurementR085.Price(ammo.BaseMarketValue)*(mag+ReserveRoundsR084(ammo,mag,heavy))>funds)continue;
                    if(ProjectileScoreR083(projectile,party,heavy)<=0f)continue;
                    float score=AmmoScoreR084(projectile,party,heavy,ammo);
                    if(ammo==current)score+=.0001f;
                    float fit=PenFitR084(projectile,party);
                    if(BetterAmmoR084(score,fit,bestScore,bestFit,!heavy || !allowExplosive)){best=ammo;bestScore=score;bestFit=fit;}
                }
            return best;
        }
        private static void Refresh(Pawn p)
        {
            object inventory=Comp(p,InventoryType);
            if(inventory!=null)try{AccessTools.Method(inventory.GetType(),"UpdateInventory",Type.EmptyTypes)?.Invoke(inventory,null);}catch{}
        }
        private static float Available(RHFStrikeParty party)=>NJRCombatGenerationR070.GearRemaining(party);
        private static float MandatoryAvailableR079(RHFStrikeParty party)=>Math.Max(0f,party.LoadoutBudgetS42-party.LoadoutSpentS42);
        // Only minimum mission equipment may consume unspent training reserve. Optional ammo and upgrades may not.
        private static void Bill(RHFStrikeParty party,float cost)
        {
            party.LoadoutSpentS42+=cost;
            party.ProfileBudgetR070=Math.Max(party.ProfileSpentR070,Math.Min(party.ProfileBudgetR070,party.ProfileSpentR070+MandatoryAvailableR079(party)));
        }
        private static int ReserveAmmo(Pawn pawn,RHFStrikeParty party,int target,int maxUnits,bool minimum=false)
        {
            if(Ground(party) && !CombatPrimaryR079(pawn.equipment?.Primary?.def,true))return 0;
            object comp=Ammo(pawn.equipment?.Primary);
            if(!(Read(comp,"UseAmmo") is bool use) || !use || pawn.inventory?.innerContainer==null)return 0;
            ThingDef ammo=Read(comp,"SelectedAmmo") as ThingDef??Read(comp,"CurrentAmmo") as ThingDef;if(ammo==null || !AmmoDefs(comp).Contains(ammo))return 0;
            if(!Ground(party) && ProjectileBlastR085(AmmoProjectileR084(comp,ammo))>0f)return 0;
            int held=0;
            foreach(Thing stack in pawn.inventory.innerContainer)if(stack.def==ammo)held+=stack.stackCount;
            int mag=Math.Max(1,Integer(Read(comp,"MagSize"),1));
            int wanted=Math.Min(maxUnits,Math.Max(0,target-held));
            int bought=0;float cost=NJRProcurementR085.Price(ammo.BaseMarketValue);
            if(cost<=0f)return 0;
            while(wanted>0)
            {
                int n=Math.Min(ammo.stackLimit,Math.Min(wanted,(int)Math.Floor((minimum?MandatoryAvailableR079(party):Available(party))/cost)));
                if(n<=0)break;
                Thing stack=ThingMaker.MakeThing(ammo);stack.stackCount=n;
                n=CapacityR079(pawn,stack,n);stack.stackCount=Math.Max(1,n);
                while(n>0 && MassUtility.WillBeOverEncumberedAfterPickingUp(pawn,stack,n)){n/=2;stack.stackCount=Math.Max(1,n);}
                if(n==0){stack.Destroy();break;}
                // TryAdd may merge/destroy the source stack. Charge the known
                // physical quantity only once and do not use its post-add count.
                float price=cost*n;
                if(!pawn.inventory.innerContainer.TryAdd(stack)){if(!stack.Destroyed)stack.Destroy();break;}
                Bill(party,price);bought+=n;wanted-=n;Refresh(pawn);
            }
            if(bought>0){Refresh(pawn);Log.Message("[NJR][R073][Ammo] pawn="+pawn.LabelShortCap+" ammo="+ammo.defName+" added="+bought+" prior="+held+" target="+target+" magazine="+mag);}
            return bought;
        }
        private static int TryReserveAmmo(Pawn pawn,RHFStrikeParty party,int target,int maxUnits,bool minimum=false)
        {
            try{return ReserveAmmo(pawn,party,target,maxUnits,minimum);}
            catch(Exception ex){Log.Warning("[NJR][R073][Ammo] "+pawn.LabelShortCap+": "+ex.Message);return 0;}
        }
        private static void AdaptLoadedAmmoR083(Pawn p,RHFStrikeParty party,float allowance,bool forceDirect=false)
        {
            if(p?.equipment?.Primary==null || p.Spawned || p.IsWorldPawn() || p.inventory?.innerContainer==null)return;
            object comp=Ammo(p.equipment.Primary);
            if(!(Read(comp,"UseAmmo") is bool use) || !use)return;
            ThingDef old=Read(comp,"CurrentAmmo") as ThingDef,selected=Read(comp,"SelectedAmmo") as ThingDef;
            if(old==null)return;
            int mag=Magazine(p),oldCount=Integer(Read(comp,"CurMagCount"));
            bool heavy=!forceDirect && Ground(party) && Heavy(p.equipment.Primary.def) && BlastRadius(p)>0f;
            float funds=Math.Min(allowance,MandatoryAvailableR079(party));
            int loaded=Read(comp,"HasMagazine") is bool has && has?mag:0;
            ThingDef oldProjectile=Read(comp,"CurAmmoProjectile") as ThingDef;
            ThingDef best=old;float bestScore=forceDirect?-1f:AmmoScoreR084(oldProjectile,party,heavy,old),bestFit=forceDirect?-1f:PenFitR084(oldProjectile,party);
            foreach(ThingDef candidate in AmmoDefs(comp))
            {
                ThingDef proj=AmmoProjectileR084(comp,candidate);
                if(candidate==old || candidate.BaseMarketValue<=0f || candidate.stackLimit<=0 || !Damaging(proj) ||
                   !heavy && ProjectileBlastR085(proj)>0f)continue;
                int held=p.inventory.innerContainer.Where(x=>x.def==candidate).Sum(x=>x.stackCount);
                int required=loaded+Math.Min(candidate.stackLimit,mag);
                float cost=Math.Max(0,required-held)*NJRProcurementR085.Price(candidate.BaseMarketValue);
                float score=AmmoScoreR084(proj,party,heavy,candidate);
                float fit=PenFitR084(proj,party);
                if(cost<=funds && BetterAmmoR084(score,fit,bestScore,bestFit,!heavy)){best=candidate;bestScore=score;bestFit=fit;}
            }
            if(best==old)return;
            var type=comp.GetType();
            var cur=AccessTools.Property(type,"CurrentAmmo");var sel=AccessTools.Property(type,"SelectedAmmo");var count=AccessTools.Property(type,"CurMagCount");
            if(cur?.CanWrite!=true || sel?.CanWrite!=true || count?.CanWrite!=true)return;
            Thing stack=null;bool done=false;
            try
            {
                int reserve=Math.Min(best.stackLimit,mag);
                var owned=p.inventory.innerContainer.Where(x=>x.def==best).ToList();
                int ownedRoundCount=owned.Sum(x=>x.stackCount),consume=Math.Min(ownedRoundCount,loaded);
                int missingReserve=Math.Max(0,reserve-(ownedRoundCount-consume));
                float cost=(loaded-consume+missingReserve)*NJRProcurementR085.Price(best.BaseMarketValue);
                if(cost>funds)return;
                if(missingReserve>0){stack=ThingMaker.MakeThing(best);stack.stackCount=missingReserve;}
                cur.SetValue(comp,best);sel.SetValue(comp,best);count.SetValue(comp,loaded);Refresh(p);
                if(stack!=null && (CapacityR079(p,stack,missingReserve)<missingReserve || MassUtility.WillBeOverEncumberedAfterPickingUp(p,stack,missingReserve) || !FitsR079(p)))return;
                if(stack!=null && !p.inventory.innerContainer.TryAdd(stack,false))return;
                Bill(party,cost);done=true;
                // Move the physically held rounds into the initialized magazine.
                foreach(Thing existing in owned)
                {
                    if(consume<=0)break;
                    int used=Math.Min(consume,existing.stackCount);consume-=used;
                    if(used==existing.stackCount){p.inventory.innerContainer.Remove(existing);existing.Destroy();}
                    else existing.stackCount-=used;
                }
                // Retain sidearm-compatible ammo, but do not let CE reload the
                // rejected primary cartridges ahead of the selected new type.
                var sidearmAmmo=new HashSet<ThingDef>();
                foreach(Thing held in p.inventory.innerContainer)
                    if(held is ThingWithComps w && w.def.IsRangedWeapon)
                        foreach(ThingDef d in AmmoDefs(Ammo(w)))sidearmAmmo.Add(d);
                var primaryAmmo=AmmoDefs(comp);
                foreach(Thing held in p.inventory.innerContainer.ToList())
                    if(held.def!=best && primaryAmmo.Contains(held.def) && !sidearmAmmo.Contains(held.def))
                    {p.inventory.innerContainer.Remove(held);held.Destroy();}
                Refresh(p);
                Log.Message("[NJR][R083][AmmoAdapt] pawn="+p.LabelShortCap+" old="+old.defName+" ammo="+best.defName+" paid="+cost.ToString("F1"));
            }
            catch(Exception e){Log.Warning("[NJR][R083][AmmoAdapt] "+e.Message);}
            finally
            {
                if(!done)
                {
                    if(stack!=null && !stack.Destroyed)stack.Destroy();
                    cur.SetValue(comp,old);sel.SetValue(comp,selected??old);count.SetValue(comp,oldCount);Refresh(p);
                }
            }
        }
        private static int Magazine(Pawn p)=>Math.Max(1,Integer(Read(Ammo(p?.equipment?.Primary),"MagSize"),1));
        // Discover weapons from loaded definitions, including CE ammo links.
        // No weapon-name catalogue; cache immutable properties, never pawn state.
        private sealed class WeaponProfile
        {internal float Range, Burst, Warmup, Cooldown, Blast, Pen, Damage, Accuracy, MediumAccuracy, StructureImpact, MinRange, Mass, Bulk; internal int Magazine; internal bool Valid,Thrown,Direct,Launcher;}
        private static readonly Dictionary<ThingDef,WeaponProfile> WeaponProfilesR078=new Dictionary<ThingDef,WeaponProfile>();
        private static WeaponProfile Profile(ThingDef def)
        {
            if(def==null)return new WeaponProfile();
            if(WeaponProfilesR078.TryGetValue(def,out var cached))return cached;
            var result=new WeaponProfile();WeaponProfilesR078[def]=result;
            if(!def.IsRangedWeapon || def.Verbs==null || def.defName=="CE_FlareGun" || def.defName=="Gun_SmokeLauncher")return result;
            var projectiles=new List<ThingDef>();
            foreach(VerbProperties verb in def.Verbs)
            {
                if(verb==null || verb.IsMeleeAttack || verb.range<=0f)continue;
                if(verb.verbClass?.Name.IndexOf("Throw",StringComparison.OrdinalIgnoreCase)>=0)result.Thrown=true;
                result.Range=Math.Max(result.Range,verb.range);
                result.MinRange=Math.Max(result.MinRange,Number(Read(verb,"minRange")));
                result.Burst=Math.Max(result.Burst,Math.Max(1,verb.burstShotCount));
                result.Warmup=Math.Max(result.Warmup,verb.warmupTime);
                if(verb.defaultProjectile!=null)projectiles.Add(verb.defaultProjectile);
            }
            if(def.comps!=null)foreach(CompProperties props in def.comps)
            {
                object set=Read(props,"ammoSet");
                if(set!=null)result.Magazine=Math.Max(result.Magazine,Integer(Read(props,"magazineSize"),1));
                // CE's actual grenade ammo family (including derivatives), not
                // a weapon-name heuristic. Mixed rifle ammunition remains legal.
                var visited=new HashSet<object>();
                for(object family=set;family!=null && visited.Add(family);family=Read(family,"similarTo"))
                    if(family is Def familyDef && familyDef.defName=="AmmoSet_LauncherGrenade")result.Launcher=true;
                if(Read(set,"ammoTypes") is IEnumerable links)
                    foreach(object link in links)if(Read(link,"projectile") is ThingDef projectile)projectiles.Add(projectile);
            }
            foreach(ThingDef projectile in projectiles)
            {
                if(!Damaging(projectile))continue;
                result.Valid=true;
                if(ProjectileBlastR085(projectile)<=0f)result.Direct=true;
                var prop=projectile.projectile;
                result.Blast=Math.Max(result.Blast,ProjectileBlastR085(projectile));
                result.Pen=Math.Max(result.Pen,Math.Max(Number(Read(prop,"armorPenetrationSharp")),Number(Read(prop,"armorPenetrationBase"))));
                float damage=Number(Read(prop,"damageAmountBase"));
                if(damage<=0f)damage=Number(Read(prop.damageDef,"defaultDamage"));
                result.Damage=Math.Max(result.Damage,damage);
                result.StructureImpact=Math.Max(result.StructureImpact,StructureImpactR082(projectile));
            }
            if(result.Valid && !result.Direct && result.Blast>0f)result.Launcher=true;
            try
            {
                foreach(string stat in new[]{"AccuracyShort","AccuracyMedium","RangedWeapon_Cooldown","Mass","Bulk"})
                {
                    StatDef sd=DefDatabase<StatDef>.GetNamedSilentFail(stat);if(sd==null)continue;
                    float value=def.GetStatValueAbstract(sd);
                    if(stat=="AccuracyShort")result.Accuracy=value;
                    else if(stat=="AccuracyMedium")result.MediumAccuracy=value;
                    else if(stat=="Mass")result.Mass=Math.Max(0f,value);
                    else if(stat=="Bulk")result.Bulk=Math.Max(0f,value);
                    else result.Cooldown=Math.Max(0f,value);
                }
            }catch{}
            return result;
        }
        internal static bool HasDamagingProfile(ThingDef def)=>Profile(def).Valid;
        internal static bool LauncherR085(ThingDef def)=>Profile(def).Launcher;
        private static bool ExplosiveR085(Pawn p)=>LauncherR085(p?.equipment?.Primary?.def) || BlastRadius(p)>0f;
        private static int ExplosiveLimitR085(RHFStrikeParty party,int shooters)=>party.Drop?0:Math.Max(0,shooters/4);
        internal static bool Heavy(ThingDef def)
        {
            var w=Profile(def);return w.Valid && !w.Thrown && w.Range>=24f && w.StructureImpact>0f &&
                (w.Blast>=1f || w.StructureImpact>=38f || (w.Range>=34f && StructureThroughputR082(w)>=25f));
        }
        internal static float BlastRadius(Pawn p)
        {
            object comp=Ammo(p?.equipment?.Primary);
            if(Read(comp,"UseAmmo") is bool use && use)
            {
                var projectile=Read(comp,"CurAmmoProjectile") as ThingDef;
                var selected=Read(comp,"SelectedAmmoProjectile") as ThingDef;
                if(projectile?.projectile!=null)return Math.Max(ProjectileBlastR085(projectile),ProjectileBlastR085(selected));
            }
            return Profile(p?.equipment?.Primary?.def).Blast;
        }
        private static float StructureThroughputR082(WeaponProfile w)=>w.StructureImpact*Math.Min(8f,Math.Max(1f,w.Burst))/(1f+w.Warmup+w.Cooldown);
        // R087: procurement doctrine, not a modification of native hit chance.
        // CE range is often larger than vanilla range, so combine it with
        // actual handling/aiming time and sustained fire, never a weapon label.
        private static bool CloseSuitableR087(ThingDef def)
        {
            var w=Profile(def);
            return w.Valid && w.Direct && !w.Launcher && !w.Thrown &&
                w.Range>=6f && w.Range<=42f && w.MinRange<=2f &&
                w.Warmup<=1.8f && w.Mass<=7f && (w.Bulk<=12f || w.Bulk==0f);
        }
        private static float CloseHandlingR087(ThingDef def)
        {
            var w=Profile(def);
            if(!w.Valid || !w.Direct || w.Launcher || w.Thrown)return 0f;
            float cadence=Math.Min(8f,Math.Max(1f,w.Burst))/(.65f+w.Warmup+w.Cooldown);
            float range=1f/(1f+Math.Max(0f,w.Range-32f)/30f);
            float handling=(.65f+.35f*Math.Min(1.5f,cadence)) /
                (1f+.30f*Math.Max(0f,w.Warmup-.7f)+.18f*Math.Max(0f,w.Mass-3f)+
                .045f*Math.Max(0f,w.Bulk-5f)+.8f*w.MinRange);
            return Math.Max(.12f,Math.Min(1.35f,handling*range*(.85f+.15f*Math.Min(1f,Math.Max(0f,w.Accuracy)))));
        }
        private static bool RepeatingR087(ThingDef def)
        {
            var w=Profile(def);
            return w.Burst>=2f || w.Magazine>=12 && w.Warmup+w.Cooldown<=1.9f;
        }
        private static bool DropUpgradeR087(ThingDef oldDef,ThingDef candidate,float oldFit,float fit,float oldScore,float score)
        {
            if(score<=0f)return false;
            if(oldScore<=0f)return true; // legal replacement rather than disarm
            bool oldClose=CloseSuitableR087(oldDef),newClose=CloseSuitableR087(candidate);
            if(oldClose && !newClose)return false;
            float oldMerit=Math.Max(0f,oldFit)*CloseHandlingR087(oldDef);
            float merit=Math.Max(0f,fit)*CloseHandlingR087(candidate);
            // Do not trade a useful automatic gun for a slow single-shot gun
            // merely for a marginal gain in armor fit. A large gain is allowed
            // only if actual CQB effectiveness also improves.
            if(RepeatingR087(oldDef) && !RepeatingR087(candidate) &&
                (fit<oldFit+.15f || score<oldScore*1.10f))return false;
            // A close weapon can replace a long one even with slightly lower
            // raw penetration, but only if the handling-adjusted fit improves.
            if(!oldClose && newClose && merit>=oldMerit && score>=oldScore*.90f)return true;
            return merit>oldMerit+.035f && score>=oldScore*.90f ||
                merit>=oldMerit-.015f && score>oldScore*1.10f;
        }
        private static bool RegularProcurementR087(ThingDef d)
        {
            // The runtime log showed repeated grammar exceptions creating
            // unique-weapon reward variants. Leave existing unique items alone.
            return d!=null && (d.comps==null || !d.comps.Any(c=>c?.compClass?.Name=="CompUniqueWeapon"));
        }
        private static float WeaponScore(ThingDef def,bool ground,bool heavy)
        {
            var w=Profile(def);
            if(!w.Valid || w.Thrown || w.Range<(ground || heavy?12f:6f))return -1f;
            if(heavy)return Heavy(def)?w.StructureImpact*.65f+StructureThroughputR082(w)*.75f+w.Range*.9f+w.MediumAccuracy*8f:-1f;
            if(!w.Direct || w.Launcher)return -1f;
            float cadence=Math.Min(8f,w.Burst)/(1f+w.Warmup+w.Cooldown);
            return ground?w.Range*2.5f+cadence*2f+w.MediumAccuracy*8f+Math.Min(70f,StructureThroughputR082(w))*.35f:
                Math.Max(5f,40f-Math.Abs(w.Range-17f)*1.2f)+cadence*4f+w.Accuracy*8f+Math.Min(w.Damage,50f)*.10f;
        }
        private static float ProjectileScoreR083(ThingDef projectile,RHFStrikeParty party,bool heavy)
        {
            if(!Damaging(projectile))return 0f;
            var prop=projectile.projectile;
            float damage=Number(Read(prop,"damageAmountBase"));
            if(damage<=0f)damage=Number(Read(prop.damageDef,"defaultDamage"));
            if(damage<=0f)return 0f;
            float sharp=Number(Read(prop,"armorPenetrationSharp"),Number(Read(prop,"armorPenetrationBase")));
            float blunt=Number(Read(prop,"armorPenetrationBlunt"));
            bool ce=Read(prop,"armorPenetrationSharp")!=null;
            string category=prop.damageDef?.armorCategory?.defName??"";
            bool bluntDamage=prop.damageDef?.armorCategory?.armorRatingStat==StatDefOf.ArmorRating_Blunt || category.IndexOf("Blunt",StringComparison.OrdinalIgnoreCase)>=0;
            float effectiveness=NJRDefenseSurveyR083.Effectiveness(party,ce,bluntDamage,sharp,blunt);
            float personnel=(Math.Max(0f,damage)+10f)*effectiveness;
            float blast=ProjectileBlastR085(projectile);
            if(!heavy && blast>0f)return 0f;
            // Anti-structure and anti-personnel roles have different priorities.
            // Never mix the penetration of AP with the damage of HE.
            return heavy?(blast>0f?StructureImpactR082(projectile):StructureImpactR082(projectile)*.55f+personnel*2f):personnel;
        }
        private static float PenFitR084(ThingDef projectile,RHFStrikeParty party)
        {
            var prop=projectile?.projectile;if(prop==null)return 0f;
            return NJRDefenseSurveyR083.PenetrationFitR084(party,Read(prop,"armorPenetrationSharp")!=null,
                prop.damageDef?.armorCategory?.armorRatingStat==StatDefOf.ArmorRating_Blunt,
                Number(Read(prop,"armorPenetrationSharp"),Number(Read(prop,"armorPenetrationBase"))),Number(Read(prop,"armorPenetrationBlunt")));
        }
        private static float AmmoScoreR084(ThingDef projectile,RHFStrikeParty party,bool heavy,ThingDef ammo)
        {
            float score=ProjectileScoreR083(projectile,party,heavy);
            // CE protected-zone fit dominates price/damage differences for
            // personnel ammunition; structural explosives use building damage.
            if(ProjectileBlastR085(projectile)<=0f)
                score*=.15f+.85f*PenFitR084(projectile,party);
            return score/(1f+NJRProcurementR085.Price(ammo?.BaseMarketValue??0f)*.008f);
        }
        private static bool BetterAmmoR084(float score,float fit,float oldScore,float oldFit,bool preferFit)
        {
            if(score<=0f)return false;
            if(preferFit && Math.Abs(fit-oldFit)>.02f)return fit>oldFit;
            return score>oldScore;
        }
        private static ThingDef AmmoProjectileR084(object comp,ThingDef ammo)
        {
            if(Read(Read(comp,"CurAmmoSet"),"ammoTypes") is IEnumerable links)
                foreach(object link in links)if(Read(link,"ammo")==ammo)return Read(link,"projectile") as ThingDef;
            return null;
        }
        private static int ReserveRoundsR084(ThingDef ammo,int mag,bool heavy)=>Math.Min(ammo.stackLimit,mag);
        private static float PairScoreR083(ThingDef def,RHFStrikeParty party,bool heavy,float ammoFunds=float.MaxValue,ThingDef fixedProjectile=null,bool allowExplosive=true)
        {
            if(def==null || ((!allowExplosive || !Ground(party)) && LauncherR085(def)))return -1f;
            float basic=WeaponScore(def,Ground(party),heavy);if(basic<=0f)return -1f;
            var w=Profile(def);float best=0f,bestFit=-1f;bool linked=false;
            if(fixedProjectile!=null){linked=true;best=(!allowExplosive && ProjectileBlastR085(fixedProjectile)>0f)?0f:AmmoScoreR084(fixedProjectile,party,heavy,null);}
            else if(def.comps!=null)foreach(CompProperties props in def.comps)
                if(Read(Read(props,"ammoSet"),"ammoTypes") is IEnumerable links)
                {
                    linked=true;
                    int mag=Math.Max(1,Integer(Read(props,"magazineSize"),1));
                    foreach(object link in links)
                    {
                        ThingDef ammo=Read(link,"ammo") as ThingDef,projectile=Read(link,"projectile") as ThingDef;
                        if(ammo==null || ammo.BaseMarketValue<=0f || ammo.stackLimit<=0 || NJRProcurementR085.Price(ammo.BaseMarketValue)*(mag+ReserveRoundsR084(ammo,mag,heavy))>ammoFunds)continue;
                        if(!allowExplosive && ProjectileBlastR085(projectile)>0f)continue;
                        float score=AmmoScoreR084(projectile,party,heavy,ammo),fit=PenFitR084(projectile,party);
                        if(BetterAmmoR084(score,fit,best,bestFit,!heavy || !allowExplosive)){best=score;bestFit=fit;}
                    }
                }
            if(!linked && def.Verbs!=null)foreach(VerbProperties v in def.Verbs)
                if(v!=null && !v.IsMeleeAttack && (allowExplosive || ProjectileBlastR085(v.defaultProjectile)<=0f))
                    best=Math.Max(best,AmmoScoreR084(v.defaultProjectile,party,heavy,null));
            if(best<=0f)return -1f;
            float cadence=Math.Min(8f,Math.Max(1f,w.Burst))/(1f+w.Warmup+w.Cooldown);
            float role=heavy?w.Range*1.6f:Ground(party)?w.Range*2.8f+(w.Range>=32f?15f:0f):basic*.55f;
            // Range and cadence are multipliers, not additive scores capable
            // of compensating for rounds which cannot penetrate armor at all.
            return best*(.70f+cadence*.35f+role*.012f+w.MediumAccuracy*.25f)*
                (party.Drop && !heavy?CloseHandlingR087(def):1f);
        }
        private static readonly Dictionary<PawnKindDef,List<ThingDef>> WeaponCandidatesR078=new Dictionary<PawnKindDef,List<ThingDef>>();
        private static List<ThingDef> heavyDefsR078;
        private static List<ThingDef> HeavyDefsR078()
        {
            if(heavyDefsR078==null)heavyDefsR078=DefDatabase<ThingDef>.AllDefsListForReading.FindAll(d=>
                d.IsRangedWeapon && !d.MadeFromStuff && d.BaseMarketValue>0f && Heavy(d));
            return heavyDefsR078;
        }
        private static List<ThingDef> directGunsR084;
        private static List<ThingDef> DirectGunsR084()=>directGunsR084??(directGunsR084=DefDatabase<ThingDef>.AllDefsListForReading.FindAll(d=>
            d.IsRangedWeapon && !d.MadeFromStuff && d.BaseMarketValue>0f && Profile(d).Valid && Profile(d).Direct && !Profile(d).Launcher && !Profile(d).Thrown && Profile(d).Range>=6f));
        private static List<ThingDef> longGunsR083;
        private static List<ThingDef> LongGunsR083()=>longGunsR083??(longGunsR083=DefDatabase<ThingDef>.AllDefsListForReading.FindAll(d=>
            d.IsRangedWeapon && !d.MadeFromStuff && d.BaseMarketValue>0f && Profile(d).Range>=32f && WeaponScore(d,true,false)>0f));
        private static List<ThingDef> WeaponDefs(Pawn p)
        {
            if(p.kindDef==null)return new List<ThingDef>();
            if(WeaponCandidatesR078.TryGetValue(p.kindDef,out var cached))return cached;
            var defs=DefDatabase<ThingDef>.AllDefsListForReading.FindAll(d=>d.IsRangedWeapon && !d.MadeFromStuff && d.BaseMarketValue>0f && Profile(d).Valid &&
                p.kindDef.weaponTags!=null && d.weaponTags!=null && d.weaponTags.Any(t=>p.kindDef.weaponTags.Contains(t)));
            WeaponCandidatesR078[p.kindDef]=defs;return defs;
        }
        private static List<ThingDef> FactionWeaponsR079(Pawn p,RHFStrikeParty party,List<ThingDef> tagged)
        {
            var tags=new HashSet<string>(p.kindDef?.weaponTags??new List<string>());
            if(party.Faction.def.pawnGroupMakers!=null)
                foreach(PawnGroupMaker maker in party.Faction.def.pawnGroupMakers)
                    if(maker?.options!=null)foreach(PawnGenOption option in maker.options)
                        if(option?.kind?.weaponTags!=null)foreach(string tag in option.kind.weaponTags)tags.Add(tag);
            var result=new List<ThingDef>(tagged);
            foreach(ThingDef d in DefDatabase<ThingDef>.AllDefsListForReading)
                if(d.IsRangedWeapon && !d.MadeFromStuff && d.BaseMarketValue>0f && d.weaponTags!=null &&
                   d.weaponTags.Any(tags.Contains) && !result.Contains(d) && WeaponScore(d,!party.Drop,false)>0f)result.Add(d);
            return result;
        }
        internal static bool CombatPrimaryR079(ThingDef d,bool ground)=>WeaponScore(d,ground,false)>0f || (ground && Heavy(d));
        internal static void RefreshR079(Pawn p)=>Refresh(p);
        // Actual CE capacity, not just vanilla weight. If API is absent use vanilla check.
        internal static bool FitsR079(Pawn p)
        {
            object inv=Comp(p,InventoryType);
            if(inv==null)return true;
            object cap=Read(inv,"capacityBulk"),used=Read(inv,"currentBulk");
            object weight=Read(inv,"currentWeight"),limit=Read(inv,"capacityWeight");
            return (cap==null || used==null || Number(used)<=Number(cap)+0.01f) &&
                (weight==null || limit==null || Number(weight)<=Number(limit)+0.01f);
        }
        private static int CapacityR079(Pawn p,Thing stack,int requested)
        {
            object inv=Comp(p,InventoryType);if(inv==null)return requested;
            try
            {
                MethodInfo m=AccessTools.Method(inv.GetType(),"CanFitInInventory",new[]{typeof(Thing),typeof(int).MakeByRefType(),typeof(bool),typeof(bool)});
                if(m==null)return requested;
                object[] args={stack,0,false,false};m.Invoke(inv,args);
                return Math.Min(requested,Math.Max(0,Integer(args[1])));
            }catch{return 0;}
        }
        private static List<Thing> ObsoleteAmmoR079(Pawn p,object old,object current)
        {
            var former=AmmoDefs(old);var keep=AmmoDefs(current);var result=new List<Thing>();
            if(p.inventory?.innerContainer==null)return result;
            foreach(Thing t in p.inventory.innerContainer)
                if(t is ThingWithComps w && w.def.IsRangedWeapon)foreach(ThingDef d in AmmoDefs(Ammo(w)))if(!keep.Contains(d))keep.Add(d);
            foreach(Thing t in p.inventory.innerContainer)
                if(former.Contains(t.def) && !keep.Contains(t.def))result.Add(t);
            return result;
        }
        private static void PruneUnmatchedAmmoR079(Pawn p)
        {
            if(AmmoDefTypeR079==null || p.inventory?.innerContainer==null)return;
            if(p.equipment?.Primary?.def?.IsRangedWeapon==true && Ammo(p.equipment.Primary)==null)return;
            foreach(Thing held in p.inventory.innerContainer)
                if(held is ThingWithComps ranged && ranged.def.IsRangedWeapon && Ammo(ranged)==null)return;
            var keep=AmmoDefs(Ammo(p.equipment?.Primary));
            foreach(Thing t in p.inventory.innerContainer)
                if(t is ThingWithComps w && w.def.IsRangedWeapon)
                    foreach(ThingDef d in AmmoDefs(Ammo(w)))if(!keep.Contains(d))keep.Add(d);
            foreach(Thing t in p.inventory.innerContainer.ToList())
                if(AmmoDefTypeR079.IsInstanceOfType(t.def) && !keep.Contains(t.def))
                {p.inventory.innerContainer.Remove(t);t.Destroy();}
            Refresh(p);
        }
        internal static bool ProtectedHeavy(RHFStrikeParty party,Pawn pawn)=>Ground(party) && !NJRForceCompositionS42.LowTech(party.Faction) && Heavy(pawn?.equipment?.Primary?.def);
        internal static bool PhysicalShieldR086(Type type)
        {
            for(Type t=type;t!=null;t=t.BaseType)
                if(t.FullName=="CombatExtended.Apparel_Shield")return true;
            return false;
        }
        internal static void RemoveBlockingApparelR086(Pawn p,bool beforeProcurement=false)
        {
            if(p?.apparel==null || p.Spawned || p.IsWorldPawn() || p.equipment?.Primary?.def?.IsRangedWeapon!=true)return;
            Verb verb=p.equipment.Primary.GetComp<CompEquippable>()?.PrimaryVerb;
            foreach(Apparel a in p.apparel.WornApparel.ToList())
            {
                bool blocked=beforeProcurement && PhysicalShieldR086(a.GetType());
                if(verb!=null)try{blocked|=!a.AllowVerbCast(verb);}catch(Exception ex)
                {Log.Warning("[NJR][R086][ApparelProbe] "+a.def.defName+" "+ex.Message);}
                if(!blocked)continue;
                if(NJRAdaptiveLoadoutsS42.RequiredR079(p,a))
                {Log.Warning("[NJR][R086][RequiredBlocksFire] pawn="+p.LabelShortCap+" apparel="+a.def.defName);continue;}
                p.apparel.Remove(a);
                if(!p.apparel.WornApparel.Contains(a))
                {
                    Log.Message("[NJR][R086][RemoveBlockingApparel] pawn="+p.LabelShortCap+" apparel="+a.def.defName+" weapon="+p.equipment.Primary.def.defName);
                    if(!a.Destroyed)a.Destroy();
                }
            }
            Refresh(p);
        }
        // Permit paid specialist imports one tech tier above Industrial only
        // against observed heavy armor; never waive the cost or primitive policy.
        private static bool TechAllowedR086(ThingDef d,RHFStrikeParty party,bool heavy)
        {
            if(d.techLevel<=party.Faction.def.techLevel)return true;
            return !heavy && !NJRForceCompositionS42.LowTech(party.Faction) && party.Faction.def.techLevel==TechLevel.Industrial &&
                d.techLevel==TechLevel.Spacer && party.Role==(int)RHFStrikeRole.Rescue && NJRDefenseSurveyR083.HardArmorR086(party);
        }
        private static float AffordableFitR086(ThingDef def,RHFStrikeParty party,float ammoFunds,bool allowExplosive)
        {
            if(def==null)return -1f;
            float best=-1f;bool linked=false;
            if(def.comps!=null)foreach(CompProperties props in def.comps)
                if(Read(Read(props,"ammoSet"),"ammoTypes") is IEnumerable links)
                {
                    linked=true;int mag=Math.Max(1,Integer(Read(props,"magazineSize"),1));
                    foreach(object link in links)
                    {
                        ThingDef ammo=Read(link,"ammo") as ThingDef,proj=Read(link,"projectile") as ThingDef;
                        if(ammo==null || ammo.BaseMarketValue<=0f || ammo.stackLimit<=0 || !Damaging(proj) ||
                            !allowExplosive && ProjectileBlastR085(proj)>0f ||
                            NJRProcurementR085.Price(ammo.BaseMarketValue)*(mag+ReserveRoundsR084(ammo,mag,false))>ammoFunds)continue;
                        best=Math.Max(best,PenFitR084(proj,party));
                    }
                }
            if(!linked && def.Verbs!=null)foreach(VerbProperties v in def.Verbs)
                if(v!=null && !v.IsMeleeAttack && Damaging(v.defaultProjectile) && (allowExplosive || ProjectileBlastR085(v.defaultProjectile)<=0f))
                    best=Math.Max(best,PenFitR084(v.defaultProjectile,party));
            return best;
        }
        private static bool IssueWeapon(Pawn p,RHFStrikeParty party,bool heavy,float allowance,bool repair=false,bool longOnly=false,bool allowExplosive=false,bool economical=false)
        {
            ThingWithComps old=p.equipment?.Primary;if(p?.equipment==null || RHFTactical.IsBreachAxe(p) || p.WorkTagIsDisabled(WorkTags.Violent) || (!repair && old?.def?.IsRangedWeapon!=true))return false;
            bool ground=Ground(party);
            allowExplosive=heavy && ground && allowExplosive;
            float limit=Math.Min(allowance,heavy||repair?MandatoryAvailableR079(party):Available(party));
            ThingDef currentProjectile=Read(Ammo(old),"CurAmmoProjectile") as ThingDef;
            float currentScore=PairScoreR083(old?.def,party,heavy,fixedProjectile:currentProjectile,allowExplosive:allowExplosive);
            // Compare against the best affordable compatible ammunition too;
            // replacing a serviceable rifle is not mandatory if AP suffices.
            if(!heavy && currentScore>0f && (allowExplosive || !ExplosiveR085(p)))
                currentScore=Math.Max(currentScore,PairScoreR083(old?.def,party,false,limit,allowExplosive:false));
            // Preserve faction-specific PawnKind weapon tags; never use a name list.
            var tagged=WeaponDefs(p);
            // As in R073, advanced factions may procure a heavy support gun
            // outside the ordinary soldier's weapon tags; prefer native tags.
            var pool=heavy?HeavyDefsR078():repair || !NJRForceCompositionS42.LowTech(party.Faction)?FactionWeaponsR079(p,party,tagged):tagged;
            if(!heavy && !NJRForceCompositionS42.LowTech(party.Faction))
                pool=pool.Concat(DirectGunsR084()).Concat(ground && longOnly?LongGunsR083():Enumerable.Empty<ThingDef>()).Distinct().ToList();
            if(!allowExplosive && ExplosiveR085(p))currentScore=-1f;
            bool prioritizeFit=!heavy && NJRDefenseSurveyR083.HardArmorR086(party);
            float currentFit=Math.Max(PenFitR084(currentProjectile,party),AffordableFitR086(old?.def,party,limit,false));
            bool closeDoctrine=party.Drop && !heavy;
            var candidates=pool.Where(d=>RegularProcurementR087(d) && (allowExplosive || !LauncherR085(d)) && d!=old?.def && TechAllowedR086(d,party,heavy) && NJRProcurementR085.Price(d.BaseMarketValue-(old?.MarketValue??0f))<=limit)
                .Select(d=>new {Def=d,Score=PairScoreR083(d,party,heavy,Math.Max(0f,limit-NJRProcurementR085.Price(d.BaseMarketValue-(old?.MarketValue??0f))),allowExplosive:allowExplosive),Fit=AffordableFitR086(d,party,Math.Max(0f,limit-NJRProcurementR085.Price(d.BaseMarketValue-(old?.MarketValue??0f))),allowExplosive)})
                .Where(x=>(!longOnly || Profile(x.Def).Range>=32f) && x.Score>0f &&
                    (closeDoctrine?DropUpgradeR087(old?.def,x.Def,currentFit,x.Fit,currentScore,x.Score):
                    ((!prioritizeFit || currentScore<0f || x.Fit>=currentFit-.02f) &&
                    (prioritizeFit && x.Fit>currentFit+.02f || x.Score>Math.Max(0f,currentScore)*1.03f || ground && !heavy && Profile(old?.def).Range<32f && Profile(x.Def).Range>=32f && x.Score>=Math.Max(0f,currentScore)*.85f))))
                .OrderByDescending(x=>closeDoctrine && CloseSuitableR087(x.Def)?1:0)
                .ThenByDescending(x=>prioritizeFit?(int)Math.Floor(x.Fit*(closeDoctrine?CloseHandlingR087(x.Def):1f)*50f):0).ThenByDescending(x=> x.Score*(tagged.Contains(x.Def)?1.02f:1f)*(ground && !heavy && Profile(x.Def).Range>=32f?1.25f:1f) * NJRDefenseSurveyR083.Variety(party,x.Def,heavy,Profile(x.Def).Blast>=1f) /
                    (1f+(float)Math.Sqrt(NJRProcurementR085.Price(x.Def.BaseMarketValue-(old?.MarketValue??0f)))*.006f)).Select(x=>x.Def).ToList();
            if(economical)candidates=candidates.OrderByDescending(d=>closeDoctrine && CloseSuitableR087(d)?1:0)
                .ThenBy(d=>NJRProcurementR085.Price(d.BaseMarketValue-(old?.MarketValue??0f))).ToList();
            if(closeDoctrine)Log.Message("[NJR][R087][CloseCatalog] pawn="+p.LabelShortCap+" old="+(old?.def?.defName??"none")+
                " oldFit="+currentFit.ToString("F3")+" oldHandling="+CloseHandlingR087(old?.def).ToString("F3")+
                " funds="+limit.ToString("F1")+" candidates="+string.Join(",",candidates.Take(12).Select(d=>d.defName+
                    ":range="+Profile(d).Range+":handling="+CloseHandlingR087(d).ToString("F3")+":close="+CloseSuitableR087(d)+
                    ":fit="+AffordableFitR086(d,party,Math.Max(0f,limit-NJRProcurementR085.Price(d.BaseMarketValue-(old?.MarketValue??0f))),false).ToString("F3"))));
            Log.Message("[NJR][R084][Candidates] pawn="+p.LabelShortCap+" heavy="+heavy+" long="+longOnly+" explosives="+allowExplosive+
                " funds="+limit.ToString("F1")+" pool="+pool.Count+" tech="+pool.Count(d=>d.techLevel<=party.Faction.def.techLevel)+
                " ranked="+candidates.Count+" top="+string.Join(",",candidates.Take(5).Select(d=>d.defName+":"+d.BaseMarketValue.ToString("F0"))));
            if(heavy && allowExplosive)
                Log.Message("[NJR][R084][SupportCatalog] "+string.Join(",",pool.Select(d=>new{Def=d,Score=PairScoreR083(d,party,true)})
                    .Where(x=>x.Score>0f).OrderByDescending(x=>x.Score).Take(12).Select(x=>x.Def.defName+":"+x.Def.techLevel+":"+
                        x.Def.BaseMarketValue.ToString("F0")+":"+x.Score.ToString("F1"))));
            if(prioritizeFit && !closeDoctrine)Log.Message("[NJR][R086][PenetrationCatalog] pawn="+p.LabelShortCap+" currentFit="+currentFit.ToString("F3")+
                " candidates="+string.Join(",",pool.Where(d=>TechAllowedR086(d,party,heavy) && !LauncherR085(d)).Select(d=>new{Def=d,Fit=AffordableFitR086(d,party,float.MaxValue,false)})
                    .OrderByDescending(x=>x.Fit).Take(8).Select(x=>x.Def.defName+":"+x.Fit.ToString("F3")+":"+x.Def.BaseMarketValue.ToString("F0"))));
            foreach(ThingDef def in candidates)
            {
                if(!TechAllowedR086(def,party,heavy) || NJRProcurementR085.Price(def.BaseMarketValue-(old?.MarketValue??0f))>limit)continue;
                ThingWithComps weapon=null;Thing stack=null;float bill=0f;bool installed=false,added=false,committed=false;
                var removedAmmo=new List<Thing>();
                try
                {
                    weapon=ThingMaker.MakeThing(def) as ThingWithComps;
                    if(weapon==null || !EquipmentUtility.CanEquip(weapon,p))continue;
                    if(!allowExplosive && LauncherR085(def))continue;
                    if(MassUtility.WillBeOverEncumberedAfterPickingUp(p,weapon,1) &&
                        weapon.GetStatValue(StatDefOf.Mass)>(old?.GetStatValue(StatDefOf.Mass)??0f))continue;
                    bill=NJRProcurementR085.Price(weapon.MarketValue-(old?.MarketValue??0f));
                    object comp=Ammo(weapon);
                    if(AmmoType!=null && comp==null)continue; // no invented CE gun or unsupported weapon
                    if(Read(comp,"UseAmmo") is bool use && use)
                    {
                        int mag=Math.Max(1,Integer(Read(comp,"MagSize"),1));
                        ThingDef ammo=SelectAmmo(comp,heavy,party,Math.Max(0f,limit-bill),mag,allowExplosive);
                        if(ammo==null || p.inventory?.innerContainer==null)continue;
                        MethodInfo load=AccessTools.Method(comp.GetType(),"ResetAmmoCount",new[]{ammo.GetType()});
                        // AmmoDef may be a subclass; use the one-parameter method.
                        if(load==null)foreach(MethodInfo m in AccessTools.GetDeclaredMethods(comp.GetType()))if(m.Name=="ResetAmmoCount" && m.GetParameters().Length==1){load=m;break;}
                        if(load==null)continue;
                        int rounds=ReserveRoundsR084(ammo,mag,heavy);
                        if((rounds+mag)*NJRProcurementR085.Price(ammo.BaseMarketValue)>limit-bill)rounds=Math.Min(rounds,mag);
                        stack=ThingMaker.MakeThing(ammo);stack.stackCount=rounds;
                        bill+=(rounds+mag)*NJRProcurementR085.Price(ammo.BaseMarketValue);
                        if(bill>limit)continue;
                        // Use the native CE magazine initializer and paid reserve.
                        load.Invoke(comp,new object[]{ammo});
                        if(Read(comp,"HasMagazine") is bool hasMag && hasMag && Integer(Read(comp,"CurMagCount"))<=0)continue;
                    }
                    if(comp!=null && Read(comp,"UseAmmo") is bool uses && !uses && Read(comp,"HasMagazine") is bool magazine && magazine && Integer(Read(comp,"CurMagCount"))==0)
                    {
                        MethodInfo reset=AccessTools.Method(comp.GetType(),"ResetAmmoCount");
                        if(reset==null || reset.GetParameters().Length!=1)continue;
                        reset.Invoke(comp,new object[]{null});
                    }
                    if((!heavy || !allowExplosive) && !(Read(comp,"UseAmmo") is bool usesAmmo && usesAmmo) && Profile(def).Blast>0f)continue;
                    if(bill>limit)continue;
                    if(old!=null)p.equipment.Remove(old);p.equipment.AddEquipment(weapon);installed=p.equipment.Primary==weapon;
                    if(!installed)continue;
                    foreach(Thing obsolete in ObsoleteAmmoR079(p,Ammo(old),comp))
                    {p.inventory.innerContainer.Remove(obsolete);removedAmmo.Add(obsolete);}
                    if(stack!=null)
                    {
                        Refresh(p);
                        if(CapacityR079(p,stack,stack.stackCount)<stack.stackCount || MassUtility.WillBeOverEncumberedAfterPickingUp(p,stack,stack.stackCount))continue;
                        added=p.inventory.innerContainer.TryAdd(stack,false);
                        if(!added){installed=false;continue;}
                    }
                    Bill(party,bill);committed=true;if(heavy && !Heavy(old?.def))party.HeavyGroundIssuedR073++;
                    NJRDefenseSurveyR083.Record(party,def,heavy,ExplosiveR085(p));
                    foreach(Thing obsolete in removedAmmo)if(!obsolete.Destroyed)obsolete.Destroy();
                    try{if(old!=null)old.Destroy();}catch(Exception cleanup){Log.Warning("[NJR][R073][Heavy] old weapon cleanup: "+cleanup.Message);}
                    Refresh(p);
                    Log.Message("[NJR][R078][Weapon] pawn="+p.LabelShortCap+" old="+(old?.def?.defName??"none")+" weapon="+def.defName+" ground="+ground+" heavy="+heavy+" range="+Profile(def).Range+" paid="+bill.ToString("F1"));return true;
                }
                catch(Exception ex){Log.Warning("[NJR][R073][Heavy] "+def.defName+": "+ex.Message);}
                finally
                {
                    // Only a completed, billed installation may survive.
                    if(!committed)
                    {
                        if(weapon!=null && p.equipment.Primary==weapon)p.equipment.Remove(weapon);
                        if(p.equipment.Primary==null && old!=null && !old.Destroyed)p.equipment.AddEquipment(old);
                        if(weapon!=null && p.equipment.Primary!=weapon && !weapon.Destroyed)weapon.Destroy();
                        if(stack!=null && !stack.Destroyed)stack.Destroy();
                        foreach(Thing obsolete in removedAmmo)if(!obsolete.Destroyed && obsolete.ParentHolder==null)p.inventory.innerContainer.TryAdd(obsolete,false);
                        Refresh(p);
                    }
                }
                if(committed)return true;
                if(old?.Destroyed==true)return false;
            }
            return false;
        }
        private static bool TryOwnedDirectR085(Pawn p)
        {
            if(p?.equipment==null || p.inventory?.innerContainer==null || p.Spawned || p.IsWorldPawn() || p.WorkTagIsDisabled(WorkTags.Violent))return false;
            foreach(ThingWithComps spare in p.inventory.innerContainer.OfType<ThingWithComps>().ToList())
            {
                if(!spare.def.IsRangedWeapon || LauncherR085(spare.def) || !HasDamagingProfile(spare.def) || !EquipmentUtility.CanEquip(spare,p))continue;
                object comp=Ammo(spare);
                if(Read(comp,"UseAmmo") is bool use && use)
                {
                    if(ProjectileBlastR085(Read(comp,"CurAmmoProjectile") as ThingDef)>0f || ProjectileBlastR085(Read(comp,"SelectedAmmoProjectile") as ThingDef)>0f)continue;
                    if(Integer(Read(comp,"CurMagCount"))<=0 && !p.inventory.innerContainer.Any(x=>AmmoDefs(comp).Contains(x.def) && x.stackCount>0 && ProjectileBlastR085(AmmoProjectileR084(comp,x.def))<=0f))continue;
                }
                else if(Profile(spare.def).Blast>0f)continue;
                ThingWithComps old=p.equipment.Primary;
                p.inventory.innerContainer.Remove(spare);
                try
                {
                    if(old!=null)p.equipment.Remove(old);
                    p.equipment.AddEquipment(spare);
                    if(p.equipment.Primary==spare)
                    {if(old!=null)old.Destroy();PruneUnmatchedAmmoR079(p);Refresh(p);return true;}
                }
                catch(Exception ex){Log.Warning("[NJR][R085][OwnedDirect] "+ex.Message);}
                if(p.equipment.Primary==spare)p.equipment.Remove(spare);
                if(p.equipment.Primary==null && old!=null && !old.Destroyed)p.equipment.AddEquipment(old);
                if(!spare.Destroyed && spare.ParentHolder==null)p.inventory.innerContainer.TryAdd(spare,false);
                Refresh(p);
            }
            return false;
        }
        internal static bool ShieldCompR080(Type t)
        {
            for(;t!=null;t=t.BaseType)if(t.Name=="CompShield")return true;
            return false;
        }
        internal static bool WearingShield(Pawn p)=>p?.apparel?.WornApparel.Any(a=>a.AllComps.Any(c=>ShieldCompR080(c.GetType())))==true;
        internal static void EnsureShieldAfterGear(Pawn p,RHFStrikeParty party)
        {
            if(p?.equipment?.Primary?.def?.IsMeleeWeapon!=true || party?.Faction==null || RHFMod.Settings?.RoleEquipment!=true)return;
            if(NJRCombatGenerationR070.PreparedR079(p))return;
            if(Ground(party) || p.thingIDNumber%4!=0)try{Shield(p,party);}catch(Exception e){Log.Warning("[NJR][R073][Shield] "+e.Message);}
        }
        private static bool Shield(Pawn p,RHFStrikeParty party)
        {
            if(p?.equipment?.Primary?.def?.IsMeleeWeapon!=true || p.apparel==null || NJRForceCompositionS42.LowTech(party.Faction))return false;
            if(WearingShield(p))return true;
            float funds=Ground(party)?MandatoryAvailableR079(party):Available(party);
            // Retain R073 industrial procurement policy; require a real installed shield comp.
            var defs=DefDatabase<ThingDef>.AllDefsListForReading.Where(d=>d.apparel!=null && d.comps!=null &&
                d.comps.Any(c=>ShieldCompR080(c.compClass)) && (d.MadeFromStuff || d.BaseMarketValue>0f) &&
                (d.defName=="Apparel_ShieldBelt" || d.techLevel<=party.Faction.def.techLevel))
                .OrderBy(d=>d.BaseMarketValue).ToList();
            foreach(ThingDef def in defs)
            {
                Apparel item=null;bool committed=false;
                var removed=new List<Apparel>();
                try
                {
                    var hasParts=AccessTools.Method(typeof(ApparelUtility),"HasPartsToWear",new[]{typeof(Pawn),typeof(ThingDef)});
                    if(hasParts!=null && hasParts.Invoke(null,new object[]{p,def}) is bool has && !has)continue;
                    var conflicts=p.apparel.WornApparel.Where(w=>!ApparelUtility.CanWearTogether(w.def,def,p.RaceProps.body)).ToList();
                    // Only replace an optional utility belt at generation, not mandatory gear or armor.
                    if(conflicts.Count>0 && (p.Spawned || p.IsWorldPawn() || conflicts.Any(w=>
                        NJRAdaptiveLoadoutsS42.RequiredR079(p,w) ||
                        (w.def.defName!="Apparel_SmokepopBelt" && w.def.defName!="Apparel_FirefoamPopperBelt" && w.def.defName!="Apparel_FirefoampopPack"))))continue;
                    float credit=conflicts.Sum(w=>w.MarketValue);
                    if(NJRProcurementR085.Price(def.BaseMarketValue-credit)>funds)continue;
                    ThingDef stuff=def.MadeFromStuff?GenStuff.DefaultStuffFor(def):null;
                    if(def.MadeFromStuff && stuff==null)continue;
                    item=ThingMaker.MakeThing(def,stuff) as Apparel;
                    if(item==null)continue;
                    float price=NJRProcurementR085.Price(item.MarketValue-credit);
                    if(price>funds)continue;
                    foreach(Apparel w in conflicts){p.apparel.Remove(w);if(!p.apparel.WornApparel.Contains(w))removed.Add(w);}
                    if(!NJRApparelCompatibilityS43.CanAdd(p,def))continue;
                    p.apparel.Wear(item);Refresh(p);
                    if(!p.apparel.WornApparel.Contains(item) || !FitsR079(p))
                    {Log.Message("[NJR][R082][ShieldFit] pawn="+p.LabelShortCap+" def="+def.defName+" worn="+p.apparel.WornApparel.Contains(item)+" bulk="+Read(Comp(p,InventoryType),"currentBulk"));continue;}
                    Bill(party,price);committed=true;
                    foreach(Apparel old in removed)old.Destroy();
                    Log.Message("[NJR][R080][Shield] pawn="+p.LabelShortCap+" def="+def.defName+" paid="+price.ToString("F1")+" replaced="+removed.Count);
                    return true;
                }
                catch(Exception ex){Log.Warning("[NJR][R080][Shield] "+def.defName+" "+ex.Message);}
                finally
                {
                    if(!committed)
                    {
                        if(item!=null && !item.Destroyed)
                        {
                            if(p.apparel.WornApparel.Contains(item))p.apparel.Remove(item);
                            if(item.ParentHolder==null)item.Destroy();
                        }
                        foreach(Apparel old in removed)if(!old.Destroyed && !p.apparel.WornApparel.Contains(old))p.apparel.Wear(old);
                        Refresh(p);
                    }
                }
            }
            Log.Message("[NJR][R080][ShieldUnavailable] pawn="+p.LabelShortCap+" funds="+funds.ToString("F1")+
                " candidates="+string.Join(",",defs.Select(d=>d.defName+":"+d.BaseMarketValue.ToString("F0")+
                    (NJRApparelCompatibilityS43.CanAdd(p,d)?":compatible":":conflict"))));
            return false;
        }
        internal static void Prepare(RHFStrikeParty party,List<Pawn> fresh)
        {
            if(party?.Faction==null || fresh==null || RHFMod.Settings?.RoleEquipment!=true)return;
            bool ground=Ground(party);bool advanced=!NJRForceCompositionS42.LowTech(party.Faction);
            foreach(Pawn p in fresh)
            {
                try
                {
                    if(!p.Spawned && !p.IsWorldPawn() && p.inventory?.innerContainer!=null)
                        foreach(Thing held in p.inventory.innerContainer.ToList())
                            if(held.def.IsRangedWeapon && (NJRAdaptiveLoadoutsS42.UtilityWeaponR066(held.def) || LauncherR085(held.def)) ||
                               RHFTactical.IsBreachAxe(p) && (held.def.IsMeleeWeapon || held.def.IsRangedWeapon &&
                                   (Profile(held.def).Thrown || Profile(held.def).Range<12f && Profile(held.def).Blast>0f)))
                            {
                                Log.Message("[NJR][R082][PruneRoleCargo] pawn="+p.LabelShortCap+" item="+held.def.defName+" count="+held.stackCount);
                                p.inventory.innerContainer.Remove(held);held.Destroy();
                            }
                    PruneUnmatchedAmmoR079(p);NJRAdaptiveLoadoutsS42.PruneUtilityR079(p);RemoveBlockingApparelR086(p,true);Refresh(p);
                }
                catch(Exception e){Log.Warning("[NJR][R079][Prune] "+e.Message);}
            }
            // Fund protected melee before optional heavy or armor upgrades.
            if(ground && advanced)foreach(Pawn p in fresh)
                if(RHFTactical.IsBreachAxe(p))
                    try{Shield(p,party);}catch(Exception ex){Log.Warning("[NJR][R080][Shield] "+ex.Message);}
            int wingShooters=Math.Max(fresh.Count(p=>!RHFTactical.IsBreachAxe(p)),Math.Max(0,party.Members-party.BreachKits));
            int remainingExplosiveSlots=Math.Max(0,ExplosiveLimitR085(party,wingShooters)-party.ExplosiveIssuedR085);
            // Preserve at most the allowed native support slots, repair excess
            // before upgrades. If the faction cannot afford a legal replacement,
            // remove the prohibited launcher rather than silently break doctrine.
            var replacements=new List<Pawn>();
            foreach(Pawn p in fresh.Where(p=>!p.Spawned && !p.IsWorldPawn() && ExplosiveR085(p)).ToList())
            {
                if(remainingExplosiveSlots>0 && LauncherR085(p.equipment.Primary.def) && HasDamagingProfile(p.equipment.Primary.def))
                {remainingExplosiveSlots--;continue;}
                replacements.Add(p);
            }
            // Keep the old item as exchange credit until a real replacement is
            // installed. Do not spend the entire repair budget on one shooter.
            for(int i=0;i<replacements.Count;i++)
            {
                Pawn p=replacements[i];
                float share=MandatoryAvailableR079(party)/Math.Max(1,replacements.Count-i);
                if(!LauncherR085(p.equipment.Primary.def))
                {
                    try{AdaptLoadedAmmoR083(p,party,share,forceDirect:true);}catch(Exception e){Log.Warning("[NJR][R085][DirectAmmo] "+e.Message);}
                    if(!ExplosiveR085(p))continue;
                }
                if(TryOwnedDirectR085(p))continue;
                IssueWeapon(p,party,false,share,repair:true,allowExplosive:false);
            }
            foreach(Pawn p in replacements.Where(ExplosiveR085))
            {
                // Cheapest legal exchange first if the fair share was insufficient.
                if(IssueWeapon(p,party,false,MandatoryAvailableR079(party),repair:true,allowExplosive:false,economical:true))continue;
                if(!p.Spawned && !p.IsWorldPawn() && ExplosiveR085(p))
                {
                    ThingWithComps prohibited=p.equipment.Primary;
                    string prohibitedDef=prohibited.def.defName;
                    p.equipment.Remove(prohibited);prohibited.Destroy();PruneUnmatchedAmmoR079(p);Refresh(p);
                    Log.Warning("[NJR][R085][NoAffordableDirect] pawn="+p.LabelShortCap+" removed="+prohibitedDef+" drop="+party.Drop);
                }
            }
            if(advanced)
            {
                // Only designated axe users retain melee in an advanced ground rescue.
                // Hand grenades and non-damaging ranged items do not count as guns.
                var invalid=fresh.Where(p=>!RHFTactical.IsBreachAxe(p) && !CombatPrimaryR079(p.equipment?.Primary?.def,ground) &&
                    (ground || p.equipment?.Primary?.def?.IsRangedWeapon==true || p.equipment?.Primary==null)).ToList();
                for(int i=0;i<invalid.Count;i++)
                {
                    Pawn p=invalid[i];ThingDef primary=p.equipment?.Primary?.def;
                    if(!IssueWeapon(p,party,false,MandatoryAvailableR079(party)/Math.Max(1,invalid.Count-i),repair:true))
                        Log.Warning("[NJR][R079][InvalidPrimary] "+p.LabelShortCap+" "+(primary?.defName??"none")+" no affordable faction firearm");
                }
            }
            if(advanced && !NJRDefenseSurveyR083.HardArmorR086(party))foreach(Pawn p in fresh)
                if(p.equipment?.Primary?.def?.IsMeleeWeapon==true && (ground || p.thingIDNumber%4!=0))
                    try{if(!Shield(p,party))Log.Message("[NJR][R073][Shield] unavailable for "+p.LabelShortCap);}catch(Exception ex){Log.Warning("[NJR][R073][Shield] "+ex.Message);}
            if(advanced)
            {
                var direct=fresh.Where(p=>!RHFTactical.IsBreachAxe(p) && p.equipment?.Primary?.def?.IsRangedWeapon==true && BlastRadius(p)<=0f).ToList();
                direct.Sort((a,b)=>PenFitR084(Read(Ammo(a.equipment.Primary),"CurAmmoProjectile") as ThingDef,party).CompareTo(
                    PenFitR084(Read(Ammo(b.equipment.Primary),"CurAmmoProjectile") as ThingDef,party)));
                // Spend on usable long / armor-capable guns before buying
                // large reserves for a gun that is about to be replaced.
                var upgraded=new HashSet<Pawn>();
                for(int i=0;i<direct.Count;i++)
                {
                    Pawn p=direct[i];float funds=MandatoryAvailableR079(party);
                    float allowance=funds/Math.Max(1,direct.Count-i);
                    bool changed=ground && Profile(p.equipment.Primary.def).Range<32f &&
                        IssueWeapon(p,party,false,allowance,repair:true,longOnly:true,allowExplosive:false);
                    if(!changed)changed=IssueWeapon(p,party,false,allowance,repair:true,allowExplosive:false);
                    if(changed)upgraded.Add(p);
                }
                // Second chance: unused shares are available to the worst
                // equipped survivor, rather than locked in the training pool.
                foreach(Pawn p in direct.OrderBy(p=>PenFitR084(Read(Ammo(p.equipment.Primary),"CurAmmoProjectile") as ThingDef,party)))
                {
                    if(MandatoryAvailableR079(party)<=0f)break;
                    if(upgraded.Contains(p))continue;
                    ThingDef proj=Read(Ammo(p.equipment.Primary),"CurAmmoProjectile") as ThingDef;
                    if(proj!=null && PenFitR084(proj,party)<.75f || ground && Profile(p.equipment.Primary.def).Range<32f)
                    {
                        float funds=MandatoryAvailableR079(party);
                        if(!IssueWeapon(p,party,false,funds,repair:true,longOnly:ground && Profile(p.equipment.Primary.def).Range<32f,allowExplosive:false))
                            IssueWeapon(p,party,false,funds,repair:true,allowExplosive:false);
                    }
                }
            }
            // Secure the direct-fire core ammunition before optional support.
            if(advanced && AmmoType!=null)
            {
                var eligible=fresh.Where(p=>p.equipment?.Primary?.def?.IsRangedWeapon==true && !RHFTactical.IsBreachAxe(p) && BlastRadius(p)<=0f).ToList();
                eligible.Sort((a,b)=>PenFitR084(Read(Ammo(a.equipment.Primary),"CurAmmoProjectile") as ThingDef,party).CompareTo(
                    PenFitR084(Read(Ammo(b.equipment.Primary),"CurAmmoProjectile") as ThingDef,party)));
                for(int i=0;i<eligible.Count;i++)
                    try{AdaptLoadedAmmoR083(eligible[i],party,MandatoryAvailableR079(party)/Math.Max(1,eligible.Count-i));}catch(Exception e){Log.Warning("[NJR][R083][AmmoAdapt] "+e.Message);}
            }
            if(advanced && AmmoType!=null)foreach(Pawn p in fresh)
                if(p.equipment?.Primary?.def?.IsRangedWeapon==true && BlastRadius(p)<=0f)
                    TryReserveAmmo(p,party,Magazine(p),Magazine(p),minimum:true);
            if(ground && advanced)
            {
                int combatants=Math.Max(fresh.Count,party.Members);
                int target=Math.Max(1,(int)Math.Ceiling(Math.Max(1,combatants-1)*.50f));
                int ranged=fresh.Count(p=>p.equipment?.Primary?.def?.IsRangedWeapon==true);
                int explosiveLimit=Math.Max(0,ExplosiveLimitR085(party,wingShooters)-party.ExplosiveIssuedR085);
                int explosives=fresh.Count(p=>p.equipment?.Primary?.def?.IsRangedWeapon==true && ExplosiveR085(p));
                // Repair surplus native launchers first. Do not deliberately
                // create two identical HE-only weapons in a four-shooter wing.
                foreach(Pawn p in fresh.Where(p=>p.equipment?.Primary?.def?.IsRangedWeapon==true && ExplosiveR085(p)).ToList())
                    if(explosives>explosiveLimit && IssueWeapon(p,party,false,MandatoryAvailableR079(party),repair:true,allowExplosive:false))explosives--;
                int count=fresh.Count(p=>Heavy(p.equipment?.Primary?.def));
                foreach(Pawn member in fresh.Where(p=>Heavy(p.equipment?.Primary?.def)))
                    NJRDefenseSurveyR083.Record(party,member.equipment.Primary.def,true,BlastRadius(member)>0f);
                foreach(Pawn p in fresh.Where(p=>p.equipment?.Primary?.def?.IsRangedWeapon==true && !Heavy(p.equipment.Primary.def))
                    .OrderBy(p=>PenFitR084(Read(Ammo(p.equipment.Primary),"CurAmmoProjectile") as ThingDef,party)).ThenBy(p=>Profile(p.equipment.Primary.def).Range).ToList())
                {
                    if(count>=target)break;
                    bool allowExplosive=explosives<explosiveLimit && (ranged-explosives)>Math.Max(1,(ranged*3+3)/4-1);
                    // A support slot must never consume the last budget for
                    // the direct-fire core. Direct structural guns first.
                    float funds=MandatoryAvailableR079(party)*.50f;
                    bool issued=IssueWeapon(p,party,true,funds,repair:true,allowExplosive:false);
                    if(!issued && allowExplosive && PenFitR084(Read(Ammo(p.equipment.Primary),"CurAmmoProjectile") as ThingDef,party)<.75f)
                        issued=IssueWeapon(p,party,true,funds,repair:true,allowExplosive:true);
                    if(issued){count++;if(ExplosiveR085(p))explosives++;}
                }
                // Keep the remaining budget for the direct-fire core and ammunition.
                // Do not buy a different launcher merely to fill an already occupied slot.
                explosives=fresh.Count(p=>p.equipment?.Primary?.def?.IsRangedWeapon==true && ExplosiveR085(p));
                count=fresh.Count(p=>Heavy(p.equipment?.Primary?.def));
                party.HeavyGroundIssuedR073=Math.Max(party.HeavyGroundIssuedR073,count);
                Log.Message("[NJR][R073][Heavy] actual="+count+" requested="+target+" remaining="+MandatoryAvailableR079(party).ToString("F1")+
                    " explosive="+explosives+" limit="+explosiveLimit);
            }
            // Adapt ammunition for final guns, not the discarded loadout.
            if(advanced && AmmoType!=null)
            {
                var eligible=fresh.Where(p=>p.equipment?.Primary?.def?.IsRangedWeapon==true && !RHFTactical.IsBreachAxe(p)).ToList();
                eligible.Sort((a,b)=>PenFitR084(Read(Ammo(a.equipment.Primary),"CurAmmoProjectile") as ThingDef,party).CompareTo(
                    PenFitR084(Read(Ammo(b.equipment.Primary),"CurAmmoProjectile") as ThingDef,party)));
                for(int i=0;i<eligible.Count;i++)
                    try{AdaptLoadedAmmoR083(eligible[i],party,MandatoryAvailableR079(party)/Math.Max(1,eligible.Count-i));}catch(Exception e){Log.Warning("[NJR][R083][AmmoAdapt] "+e.Message);}
            }
            if(AmmoType!=null)foreach(Pawn p in fresh)
                if(p.equipment?.Primary?.def?.IsRangedWeapon==true && HasDamagingProfile(p.equipment.Primary.def))
                    TryReserveAmmo(p,party,Math.Max(12,Magazine(p)*3),Math.Max(12,Magazine(p)*2),minimum:true);
            if(advanced && NJRDefenseSurveyR083.HardArmorR086(party))foreach(Pawn p in fresh)
                if(p.equipment?.Primary?.def?.IsMeleeWeapon==true && (ground || p.thingIDNumber%4!=0))
                    try{Shield(p,party);}catch(Exception ex){Log.Warning("[NJR][R086][Shield] "+ex.Message);}
            if(advanced)
            {
                float armorPool=Available(party)*0.65f;
                foreach(Pawn p in fresh.OrderBy(p=>NJRAdaptiveLoadoutsS42.ProtectionTotalR079(p)))
                {
                    float before=party.LoadoutSpentS42;
                    NJRAdaptiveLoadoutsS42.PrepareArmorR079(p,party,armorPool);
                    armorPool=Math.Max(0f,armorPool-(party.LoadoutSpentS42-before));
                }
            }
            // Only optional upgrades after minimum battle equipment and protection.
            var shooters=fresh.FindAll(p=>p.equipment?.Primary?.def?.IsRangedWeapon==true && !Heavy(p.equipment.Primary.def));
            float weaponPool=Available(party)*0.45f;
            shooters.Sort((a,b)=>WeaponScore(a.equipment.Primary.def,!party.Drop,false).CompareTo(WeaponScore(b.equipment.Primary.def,!party.Drop,false)));
            for(int i=0;!advanced && i<shooters.Count;i++)
            {
                Pawn p=shooters[i];float before=party.LoadoutSpentS42;
                float allowance=Math.Min(weaponPool,Math.Max(weaponPool/(shooters.Count-i),weaponPool*.5f));
                if(!IssueWeapon(p,party,false,allowance))
                    Log.Message("[NJR][R078][Weapon] retained="+p.LabelShortCap+" "+p.equipment.Primary.def.defName+" range="+Profile(p.equipment.Primary.def).Range+" allowance="+allowance.ToString("F1"));
                weaponPool=Math.Max(0f,weaponPool-(party.LoadoutSpentS42-before));
            }
            if(advanced)
            {
                float qualityPool=Available(party)*0.30f;
                foreach(Pawn p in fresh)
                {
                    float before=party.LoadoutSpentS42;
                    try{NJRCombatGenerationR070.ImproveGearR070(p,party,qualityPool);}catch(Exception e){Log.Warning("[NJR][R079][Quality] "+e.Message);}
                    qualityPool=Math.Max(0f,qualityPool-(party.LoadoutSpentS42-before));
                }
            }
            if(ground && AmmoType!=null)
            {
                float ammoStop=party.LoadoutSpentS42+Available(party)*(party.Points>=4500f?.70f:1f);
                // Fair rounds of supply: one magazine per shooter per pass,
                // aim for eight carried magazines (or six heavy reloads).
                for(int pass=0;pass<8 && Available(party)>0f && party.LoadoutSpentS42<ammoStop;pass++)
                    foreach(Pawn p in fresh)
                    {
                        if(party.LoadoutSpentS42>=ammoStop)break;
                        int mag=Magazine(p);int goal=Heavy(p.equipment?.Primary?.def)?Math.Max(12,mag*8):Math.Max(120,mag*8);
                        TryReserveAmmo(p,party,goal,Math.Max(8,mag));
                    }
            }
            foreach(Pawn p in fresh)
            {
                // CE may auto-select compatible reserve ammunition. Never let
                // an ordinary rifle become explosive support through its inventory.
                if(!ExplosiveR085(p) && p.inventory?.innerContainer!=null && !p.Spawned && !p.IsWorldPawn())
                {
                    object main=Ammo(p.equipment?.Primary);
                    foreach(Thing stack in p.inventory.innerContainer.ToList())
                        if(AmmoDefs(main).Contains(stack.def) && ProjectileBlastR085(AmmoProjectileR084(main,stack.def))>0f)
                        {p.inventory.innerContainer.Remove(stack);stack.Destroy();}
                    Refresh(p);
                }
                RemoveBlockingApparelR086(p);
                ThingDef def=p.equipment?.Primary?.def;object comp=Ammo(p.equipment?.Primary);
                ThingDef ammo=Read(comp,"CurrentAmmo") as ThingDef;ThingDef projectile=Read(comp,"CurAmmoProjectile") as ThingDef;
                if(def?.IsRangedWeapon!=true)continue;
                Log.Message("[NJR][R083][Kit] pawn="+p.LabelShortCap+" weapon="+def.defName+" range="+Profile(def).Range+
                    " ammo="+(ammo?.defName??"none")+" sharp="+Number(Read(projectile?.projectile,"armorPenetrationSharp"))+" blunt="+Number(Read(projectile?.projectile,"armorPenetrationBlunt"))+
                    " fit="+PenFitR084(projectile,party).ToString("F3")+" blast="+BlastRadius(p).ToString("F1"));
                if(party.Drop)Log.Message("[NJR][R087][CloseFinal] pawn="+p.LabelShortCap+" weapon="+def.defName+
                    " close="+CloseSuitableR087(def)+" handling="+CloseHandlingR087(def).ToString("F3")+
                    " fit="+PenFitR084(projectile,party).ToString("F3")+" burst="+Profile(def).Burst+
                    " warmup="+Profile(def).Warmup+" cooldown="+Profile(def).Cooldown+" mass="+Profile(def).Mass+" bulk="+Profile(def).Bulk);
                if(projectile!=null && BlastRadius(p)<=0f && PenFitR084(projectile,party)<.75f)
                    Log.Message("[NJR][R084][PenetrationShortfall] pawn="+p.LabelShortCap+" funds="+MandatoryAvailableR079(party).ToString("F1")+" alternatives="+
                        string.Join(",",AmmoDefs(comp).Select(d=>d.defName+":"+PenFitR084(AmmoProjectileR084(comp,d),party).ToString("F3"))));
            }
            int finalExplosives=fresh.Count(ExplosiveR085);
            party.ExplosiveIssuedR085+=finalExplosives;
            Log.Message("[NJR][R085][Doctrine] drop="+party.Drop+" direct="+fresh.Count(p=>p.equipment?.Primary?.def?.IsRangedWeapon==true && !ExplosiveR085(p))+" explosives="+party.ExplosiveIssuedR085+" limit="+ExplosiveLimitR085(party,wingShooters)+" factor="+NJRProcurementR085.EquipmentCostFactor.ToString("F2"));
            int actualHeavy=fresh.Count(p=>Heavy(p.equipment?.Primary?.def));
            int primaryGuns=fresh.Count(p=>CombatPrimaryR079(p.equipment?.Primary?.def,ground));
            int axes=fresh.Count(RHFTactical.IsBreachAxe);
            int shields=fresh.Count(WearingShield);
            Log.Message("[NJR][R079][RosterKit] total="+fresh.Count+" guns="+primaryGuns+" axes="+axes+" heavy="+actualHeavy+" shields="+shields+" gearLeft="+Available(party).ToString("F1")+" trainingReserve="+party.ProfileBudgetR070.ToString("F1"));
        }
    }
}
