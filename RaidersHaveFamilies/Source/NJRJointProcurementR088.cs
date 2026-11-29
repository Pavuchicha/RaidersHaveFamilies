// R088: one procurement market for the entire newly generated NJR wing.
// Native roster, mission supplies and construction remain separately funded.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RaidersHaveFamilies
{
    internal static partial class NJRGroundKitR073
    {
        internal sealed class PurchaseR088
        {
            internal Pawn Pawn;
            internal string Key;
            internal float Cost, Gain;
            internal int Tier;
            internal float Fit;
            internal Func<bool> Apply;
            internal float Priority => Tier*10000f+(Tier>0?Fit*1000f:0f)+Math.Min(999f,NJRMarketMathR088.Priority(Gain,Cost));
        }
        private sealed class VariantR088
        {
            internal ThingDef Def, Stuff, AmmoDef, Projectile;
            internal QualityCategory Quality;
            internal bool HasQuality, Shield, PhysicalShield, Melee;
            internal float Value, Sharp, Blunt, Mass, Bulk, Accuracy, MediumAccuracy, Spread, Sway, Sights, Cooldown, Warmup, Range, Burst, Reload, MeleePower, Utility;
            internal int Magazine, Loaded, Reserve;
            internal string Key => Def.defName+":"+(Stuff?.defName??"-")+":"+(HasQuality?Quality.ToString():"-")+":"+(AmmoDef?.defName??"-");
        }
        private static bool FiniteR088(float x)=>!float.IsNaN(x)&&!float.IsInfinity(x);
        private static float StatR088(Thing t,string name,float fallback=0f)
        {
            try{var stat=DefDatabase<StatDef>.GetNamedSilentFail(name);return stat==null?fallback:t.GetStatValue(stat);}catch{return fallback;}
        }
        private static IEnumerable<ThingDef> StuffsR088(ThingDef def, List<ThingDef> stuffs, RHFStrikeParty party)
        {
            if(!def.MadeFromStuff){yield return null;yield break;}
            foreach(ThingDef stuff in stuffs)
                if(stuff.techLevel<=party.Faction.def.techLevel && stuff.stuffProps?.categories!=null && def.stuffCategories!=null &&
                   stuff.stuffProps.categories.Any(def.stuffCategories.Contains))yield return stuff;
        }
        private static ThingWithComps MakeR088(VariantR088 v)
        {
            ThingWithComps t=ThingMaker.MakeThing(v.Def,v.Stuff) as ThingWithComps;
            if(t!=null && v.HasQuality)t.GetComp<CompQuality>()?.SetQuality(v.Quality,ArtGenerationContext.Outsider);
            return t;
        }
        private static float MeleePowerR088(Thing t)
        {
            float best=0f;
            if(Read(t.def,"tools") is IEnumerable tools)foreach(object tool in tools)
            {
                float power=Number(Read(tool,"power")), cooldown=Number(Read(tool,"cooldownTime"),2f);
                best=Math.Max(best,power/Math.Max(.25f,cooldown));
            }
            return best*Math.Max(.05f,StatR088(t,"MeleeWeapon_DamageMultiplier",1f))/Math.Max(.1f,StatR088(t,"MeleeWeapon_CooldownMultiplier",1f));
        }
        private static float ApparelUtilityR088(ThingDef d)
        {
            float value=0f;
            if(d.equippedStatOffsets!=null)foreach(StatModifier offset in d.equippedStatOffsets)
            {
                string name=offset.stat?.defName??"";
                if(name=="CarryBulk"||name=="CarryWeight")continue; // capacity alone is not combat effectiveness
                else if(name=="MoveSpeed")value+=offset.value*.12f;
                else if(name=="ShootingAccuracyPawn"||name=="MeleeHitChance"||name=="MeleeDodgeChance")value+=offset.value*.20f;
            }
            return value;
        }
        private static VariantR088 DescribeR088(ThingWithComps t)
        {
            var d=t.def;var p=Profile(d);var q=t.GetComp<CompQuality>();
            return new VariantR088{Def=d,Stuff=t.Stuff,HasQuality=q!=null,Quality=q?.Quality??QualityCategory.Normal,
                Value=t.MarketValue,Sharp=StatR088(t,"ArmorRating_Sharp"),Blunt=StatR088(t,"ArmorRating_Blunt"),Mass=StatR088(t,"Mass"),Bulk=StatR088(t,"Bulk"),
                Accuracy=StatR088(t,"AccuracyShort",p.Accuracy),MediumAccuracy=StatR088(t,"AccuracyMedium",p.MediumAccuracy),Spread=StatR088(t,"ShotSpread"),Sway=StatR088(t,"SwayFactor"),Sights=StatR088(t,"SightsEfficiency",1f),Cooldown=StatR088(t,"RangedWeapon_Cooldown",p.Cooldown),Warmup=p.Warmup,Range=p.Range,Burst=p.Burst,
                Utility=d.apparel!=null?ApparelUtilityR088(d):0f,Melee=d.IsMeleeWeapon,MeleePower=d.IsMeleeWeapon?MeleePowerR088(t):0f,
                Shield=t is Apparel && t.AllComps.Any(c=>ShieldCompR080(c.GetType())),PhysicalShield=t is Apparel && PhysicalShieldR086(t.GetType())};
        }
        private static VariantR088 PairR088(VariantR088 v,ThingDef ammo,ThingDef projectile,int mag,int loaded,float reload)
        {
            return new VariantR088{Def=v.Def,Stuff=v.Stuff,Quality=v.Quality,HasQuality=v.HasQuality,Value=v.Value,Mass=v.Mass,Bulk=v.Bulk,
                Accuracy=v.Accuracy,MediumAccuracy=v.MediumAccuracy,Spread=v.Spread,Sway=v.Sway,Sights=v.Sights,Cooldown=v.Cooldown,Warmup=v.Warmup,Range=v.Range,Burst=v.Burst,Reload=reload,Magazine=mag,Loaded=loaded,
                Reserve=ammo==null?0:Math.Max(ProjectileBlastR085(projectile)>0f?4:12,Math.Max(1,mag)*2),AmmoDef=ammo,Projectile=projectile};
        }
        private sealed class MarketR088 { internal List<VariantR088> Items; internal float Limit; }
        private static readonly ConditionalWeakTable<RHFStrikeParty,MarketR088> MarketsR088=new ConditionalWeakTable<RHFStrikeParty,MarketR088>();
        private static List<VariantR088> MarketForR088(RHFStrikeParty party,float maxMarket)
        {
            var m=MarketsR088.GetValue(party,_=>new MarketR088());
            if(m.Items==null||m.Limit<maxMarket)
            {m.Items=CatalogR088(party,maxMarket);m.Limit=maxMarket;}
            return m.Items;
        }
        // Forecast roster/equipment trade-off from actual available packages rather than
        // a fixed percentage of points. Native combatPower includes baseline kit; price
        // of an upgrade is conservatively estimated from the cheapest viable gun.
        internal static float ForecastGearR088(RHFStrikeParty party,float available,float core,float previous)
        {
            if(available<=core||NJRForceCompositionS42.LowTech(party.Faction))return Math.Min(previous,Math.Max(0f,available-core));
            float unit=NJRForceStrengthR017.RegularCombatCost(party.Faction);
            var all=MarketForR088(party,available/NJRProcurementR085.EquipmentCostFactor);
            var packages=all.Where(v=>v.Projectile!=null&&!LauncherR085(v.Def)&&ProjectileBlastR085(v.Projectile)<=0f)
                .Select(v=>new{Cost=NJRProcurementR085.Price(v.Value+(v.AmmoDef?.BaseMarketValue??0f)*(v.Loaded+v.Reserve)),Utility=WeaponUtilityR088(v,party,v.Loaded+v.Reserve),Fit=PenFitR084(v.Projectile,party)})
                .Where(v=>v.Cost>0f&&v.Utility>0f).OrderBy(v=>v.Cost).ToList();
            if(packages.Count==0)return NJRMarketMathR088.ReserveR089(available,core,previous,0f,NJRDefenseSurveyR083.HardArmorR086(party));
            var frontier=packages.Where(v=>v.Cost<=available).ToList();
            if(frontier.Count==0)return NJRMarketMathR088.ReserveR089(available,core,previous,0f,NJRDefenseSurveyR083.HardArmorR086(party));
            float baseCost=frontier[0].Cost,baseUtility=frontier[0].Utility;
            // Pareto frontier: a more expensive but worse package is never a reason to reserve money.
            float bestUtility=0f;float bestValue=-1f,bestGear=0f;
            int minimum=Math.Max(1,(int)Math.Ceiling(core/unit));
            foreach(var package in frontier)
            {
                if(package.Utility<=bestUtility+.001f)continue;bestUtility=package.Utility;
                float upgrade=package.Cost; // no imaginary universal baseline sale credit
                // Include a modest armor/skill/supply allowance in the forecast,
                // not a hard reservation: the actual market may spend it elsewhere.
                float per=upgrade+Math.Max(0f,package.Cost*.20f);
                int soldiers=(int)Math.Floor(available/(unit+per));
                if(soldiers<minimum)continue;
                float value=NJRMarketMathR088.ForecastValue(soldiers,package.Utility,package.Fit);
                if(value>bestValue){bestValue=value;bestGear=available-soldiers*unit;}
            }
            if(bestValue<0f)bestGear=available-core;
            float reserve=NJRMarketMathR088.ReserveR089(available,core,previous,bestGear,NJRDefenseSurveyR083.HardArmorR086(party));
            Log.Message("[NJR][R088][Forecast] available="+available.ToString("F1")+" core="+core.ToString("F1")+" basePackage="+baseCost.ToString("F1")+" baseUtility="+baseUtility.ToString("F3")+" reserve="+reserve.ToString("F1")+" oldReserve="+previous.ToString("F1"));
            return reserve;
        }
        // R089: exclude non-tradeable and ceremonial apparel before constructing instances.
        private static bool MarketLegalR089(ThingDef d)
        {
            if(d==null||!d.destroyable)return false;
            if(d.apparel==null)return true;
            string n=d.defName??"";
            if(n.StartsWith("Apparel_Kid",StringComparison.OrdinalIgnoreCase)||
               n.IndexOf("Crown",StringComparison.OrdinalIgnoreCase)>=0||
               n.IndexOf("Coronet",StringComparison.OrdinalIgnoreCase)>=0||
               n=="Apparel_VisageMask"||n=="Apparel_Slicecap")return false;
            if(Read(d.apparel,"tags") is IEnumerable tags)foreach(object tag in tags)
            {
                string t=tag?.ToString()??"";
                if(t.IndexOf("Royal",StringComparison.OrdinalIgnoreCase)>=0||
                   t.IndexOf("Ceremonial",StringComparison.OrdinalIgnoreCase)>=0||
                   t.IndexOf("Child",StringComparison.OrdinalIgnoreCase)>=0||
                   t.IndexOf("Baby",StringComparison.OrdinalIgnoreCase)>=0)return false;
            }
            return true;
        }
        private static List<VariantR088> CatalogR088(RHFStrikeParty party,float maxMarket)
        {
            var defs=DefDatabase<ThingDef>.AllDefsListForReading;
            var stuffs=defs.Where(d=>d.IsStuff && d.category==ThingCategory.Item).ToList();
            var result=new List<VariantR088>();int inspected=0,rejected=0,techRejected=0;
            foreach(ThingDef d in defs)
            {
                bool armor=d.apparel!=null;
                if(d.category!=ThingCategory.Item || !(armor || d.IsRangedWeapon || d.IsMeleeWeapon) || !RegularProcurementR087(d) || !MarketLegalR089(d))continue;
                if(d.IsRangedWeapon && (d.equipmentType!=EquipmentType.Primary || !Profile(d).Valid || Profile(d).Thrown || party.Drop && LauncherR085(d)))continue;
                bool shield=d.comps?.Any(c=>ShieldCompR080(c.compClass))==true;
                if(!TechAllowedR086(d,party,false) && !(shield && !NJRForceCompositionS42.LowTech(party.Faction) && d.techLevel<=TechLevel.Spacer)){techRejected++;continue;}
                foreach(ThingDef stuff in StuffsR088(d,stuffs,party))
                {
                    ThingWithComps t=null;
                    try
                    {
                        t=ThingMaker.MakeThing(d,stuff) as ThingWithComps;if(t==null)continue;
                        var quality=t.GetComp<CompQuality>();
                        var qualities=quality==null?new[]{QualityCategory.Normal}:(QualityCategory[])Enum.GetValues(typeof(QualityCategory));
                        foreach(QualityCategory q in qualities)
                        {
                            if(quality!=null)quality.SetQuality(q,ArtGenerationContext.Outsider);
                            var v=DescribeR088(t);inspected++;
                            if(!FiniteR088(v.Value)||v.Value<=0f||v.Value>maxMarket)continue;
                            if(armor){if(v.Shield||v.PhysicalShield||v.Sharp>=(AmmoType!=null?1f:.10f)||v.Blunt>=(AmmoType!=null?3f:.10f)||v.Utility>0f)result.Add(v);continue;}
                            if(v.Melee){if(v.MeleePower>0f)result.Add(v);continue;}
                            object comp=Ammo(t);
                            if(Read(comp,"UseAmmo") is bool use && use)
                            {
                                int mag=Math.Max(1,Integer(Read(comp,"MagSize"),1));
                                int loaded=Read(comp,"HasMagazine") is bool has && has?mag:0;
                                foreach(ThingDef ammo in AmmoDefs(comp))
                                {
                                    ThingDef proj=AmmoProjectileR084(comp,ammo);
                                    if(ammo.BaseMarketValue<=0f||ammo.stackLimit<=0||!Damaging(proj)||party.Drop && ProjectileBlastR085(proj)>0f)continue;
                                    result.Add(PairR088(v,ammo,proj,mag,loaded,Number(Read(comp,"ReloadTime"),2f)));
                                }
                            }
                            else if(d.Verbs!=null)foreach(VerbProperties verb in d.Verbs)
                                if(verb!=null && !verb.IsMeleeAttack && Damaging(verb.defaultProjectile) && (!party.Drop||ProjectileBlastR085(verb.defaultProjectile)<=0f))
                                    result.Add(PairR088(v,null,verb.defaultProjectile,0,0,0));
                        }
                    }
                    catch(Exception){rejected++;}
                    finally{if(t!=null&&!t.Destroyed)t.Destroy();}
                }
            }
            Log.Message("[NJR][R088][Market] defs="+defs.Count+" stuff="+stuffs.Count+" variantsInspected="+inspected+" offers="+result.Count+" failed="+rejected+" techRejected="+techRejected+" marketLimit="+maxMarket.ToString("F1"));
            return result;
        }
        private static float WeaponUtilityR088(VariantR088 v,RHFStrikeParty party,int rounds)
        {
            if(v==null)return 0f;
            if(v.Melee)return (float)Math.Log(1f+v.MeleePower)*.85f;
            if(!Damaging(v.Projectile))return 0f;
            float blast=ProjectileBlastR085(v.Projectile);
            if(party.Drop && (LauncherR085(v.Def)||blast>0f))return 0f;
            float cadence=Math.Max(1f,v.Burst)/Math.Max(.35f,v.Warmup+v.Cooldown+.10f*Math.Max(1f,v.Burst)+v.Reload*Math.Max(1f,v.Burst)/Math.Max(1,v.Magazine));
            float distance=party.Drop?8f:32f;
            float reach=Math.Min(1f,v.Range/distance);
            float handling=party.Drop?CloseHandlingR087(v.Def):1f;
            float fit=PenFitR084(v.Projectile,party);
            float damage=Number(Read(v.Projectile.projectile,"damageAmountBase"),10f);
            float accuracy=party.Drop?v.Accuracy:v.MediumAccuracy;
            if(AmmoType!=null && (v.Spread>0f||v.Sway>0f))
                accuracy=Math.Max(.15f,Math.Min(1f,Math.Max(.25f,v.Sights)/(1f+Math.Max(0f,v.Spread)*distance*.035f+Math.Max(0f,v.Sway)*.18f)));
            float fire=NJRMarketMathR088.Fire(damage,cadence,reach,accuracy,handling,fit);
            if(!party.Drop && !NJRDefenseSurveyR083.HardArmorR086(party))fire+=StructureImpactR082(v.Projectile)*cadence*reach*.20f;
            if(blast>0f)fire=StructureImpactR082(v.Projectile)*cadence*reach*.40f;
            float supply=v.AmmoDef==null?1f:Math.Min(1f,rounds/(float)Math.Max(1,v.Loaded+v.Reserve));
            return (float)Math.Log(1f+Math.Max(0f,fire))*(.15f+.85f*supply);
        }
        private static int HeldR088(Pawn p,ThingDef ammo)=>ammo==null?0:p.inventory?.innerContainer?.Where(t=>t.def==ammo).Sum(t=>t.stackCount)??0;
        private static VariantR088 CurrentR088(Pawn p)
        {
            ThingWithComps t=p.equipment?.Primary;if(t==null)return null;
            var v=DescribeR088(t);if(v.Melee)return v;
            object comp=Ammo(t);ThingDef ammo=Read(comp,"CurrentAmmo") as ThingDef;
            ThingDef projectile=Read(comp,"CurAmmoProjectile") as ThingDef??t.def.Verbs?.FirstOrDefault(x=>x!=null&&!x.IsMeleeAttack)?.defaultProjectile;
            int mag=Magazine(p);
            int loaded=ammo!=null && Read(comp,"HasMagazine") is bool has && has?mag:0;
            return PairR088(v,ammo,projectile,mag,loaded,Number(Read(comp,"ReloadTime"),2f));
        }
        private static int OwnedRoundsR088(Pawn p,ThingDef ammo)
        {
            object comp=Ammo(p.equipment?.Primary);
            return HeldR088(p,ammo)+(ammo!=null && Read(comp,"CurrentAmmo")==ammo?Math.Max(0,Integer(Read(comp,"CurMagCount"))):0);
        }
        private static float WeaponCostR088(Pawn p,VariantR088 v)
        {
            float cost=NJRProcurementR085.Price(v.Value-(p.equipment?.Primary?.MarketValue??0f));
            if(v.AmmoDef!=null)cost+=NJRProcurementR085.Price(v.AmmoDef.BaseMarketValue)*Math.Max(0,v.Loaded+v.Reserve-OwnedRoundsR088(p,v.AmmoDef));
            return cost;
        }
        private static bool BuyWeaponR088(Pawn p,RHFStrikeParty party,VariantR088 v)
        {
            ThingWithComps old=p.equipment?.Primary,weapon=null;var stacks=new List<Thing>();bool committed=false;
            var detached=new List<Thing>();float paid=0f;
            try
            {
                weapon=MakeR088(v);if(weapon==null||!EquipmentUtility.CanEquip(weapon,p))return false;
                paid=NJRProcurementR085.Price(weapon.MarketValue-(old?.MarketValue??0f));
                object comp=Ammo(weapon);int reserve=0;
                if(v.AmmoDef!=null)
                {
                    if(!(Read(comp,"UseAmmo") is bool use && use)||!AmmoDefs(comp).Contains(v.AmmoDef)||p.inventory?.innerContainer==null)return false;
                    int owned=OwnedRoundsR088(p,v.AmmoDef);reserve=Math.Max(v.Reserve,owned-v.Loaded);
                    // Keep excess selected rounds, including multiple full stacks.
                    paid+=NJRProcurementR085.Price(v.AmmoDef.BaseMarketValue)*Math.Max(0,v.Loaded+reserve-owned);
                    var reset=AccessTools.Method(comp.GetType(),"ResetAmmoCount");if(reset==null||reset.GetParameters().Length!=1)return false;
                    reset.Invoke(comp,new object[]{v.AmmoDef});
                    if(Read(comp,"CurrentAmmo")!=v.AmmoDef||Integer(Read(comp,"CurMagCount"))<v.Loaded)return false;
                    for(int left=reserve;left>0;)
                    {
                        Thing stack=ThingMaker.MakeThing(v.AmmoDef);stack.stackCount=Math.Min(left,v.AmmoDef.stackLimit);left-=stack.stackCount;stacks.Add(stack);
                    }
                }
                else if(Read(comp,"UseAmmo") is bool uses && uses)return false;
                else if(comp!=null && Read(comp,"HasMagazine") is bool has && has && Integer(Read(comp,"CurMagCount"))==0)
                {var reset=AccessTools.Method(comp.GetType(),"ResetAmmoCount");if(reset==null||reset.GetParameters().Length!=1)return false;reset.Invoke(comp,new object[]{null});}
                if(paid>MandatoryAvailableR079(party)+.001f)return false;
                if(old!=null)p.equipment.Remove(old);p.equipment.AddEquipment(weapon);
                if(p.equipment.Primary!=weapon)return false;
                if(p.inventory?.innerContainer!=null)
                {
                    var primary=AmmoDefs(Ammo(old));primary.AddRange(AmmoDefs(comp));
                    var side=new HashSet<ThingDef>();foreach(Thing x in p.inventory.innerContainer)if(x is ThingWithComps w && x.def.IsRangedWeapon)foreach(ThingDef a in AmmoDefs(Ammo(w)))side.Add(a);
                    foreach(Thing x in p.inventory.innerContainer.ToList())if(x.def==v.AmmoDef||primary.Contains(x.def)&&!side.Contains(x.def))
                    {p.inventory.innerContainer.Remove(x);detached.Add(x);}
                }
                Refresh(p);
                foreach(Thing stack in stacks)
                {
                    if(CapacityR079(p,stack,stack.stackCount)<stack.stackCount||MassUtility.WillBeOverEncumberedAfterPickingUp(p,stack,stack.stackCount)||!p.inventory.innerContainer.TryAdd(stack,false))return false;
                    Refresh(p);
                }
                Refresh(p);
                Verb verb=weapon.GetComp<CompEquippable>()?.PrimaryVerb;
                if(!FitsR079(p)||(!v.Melee&&verb==null)||(verb!=null&&p.apparel?.WornApparel.Any(a=>!a.AllowVerbCast(verb))==true))return false;
                Bill(party,paid);committed=true;
                foreach(Thing t in detached)if(!t.Destroyed)t.Destroy();
                if(old!=null&&!old.Destroyed)old.Destroy();
                Log.Message("[NJR][R088][Buy] pawn="+p.LabelShortCap+" type=weapon key="+v.Key+" rounds="+(v.Loaded+reserve)+" fit="+PenFitR084(v.Projectile,party).ToString("F3")+" paid="+paid.ToString("F2")+" remaining="+MandatoryAvailableR079(party).ToString("F2"));
                return true;
            }
            catch(Exception e){Log.Warning("[NJR][R088][WeaponReject] "+v.Key+" "+e.Message);return committed;}
            finally
            {
                if(!committed)
                {
                    foreach(Thing stack in stacks)if(!stack.Destroyed)stack.Destroy();
                    if(weapon!=null&&p.equipment.Primary==weapon)p.equipment.Remove(weapon);
                    if(weapon!=null&&!weapon.Destroyed)weapon.Destroy();
                    if(old!=null&&!old.Destroyed&&p.equipment.Primary==null)p.equipment.AddEquipment(old);
                    foreach(Thing t in detached)if(!t.Destroyed&&t.ParentHolder==null)p.inventory.innerContainer.TryAdd(t,false);
                    Refresh(p);
                }
            }
        }
        private static float ArmorUtilityR088(Pawn p,VariantR088 v)
        {
            if(v==null)return 0f;
            float coverage=0f;
            foreach(BodyPartRecord part in p.health.hediffSet.GetNotMissingParts())
                if(part.depth==BodyPartDepth.Outside && v.Def.apparel?.CoversBodyPart(part)==true)coverage+=part.coverageAbs;
            float unit=AmmoType!=null?10f:.5f;
            float protection=(float)Math.Log(1f+Math.Max(0f,v.Sharp+.25f*v.Blunt)/unit)*coverage*2.2f;
            return protection+(v.Shield?1.8f:0f)+(v.PhysicalShield ? .45f : 0f)+v.Utility;
        }
        private static List<Apparel> ConflictsR088(Pawn p,VariantR088 v)
        {
            if(p.apparel==null||p.RaceProps?.body==null)return null;
            if(p.equipment?.Primary?.def?.IsRangedWeapon==true&&(v.Shield||v.PhysicalShield))return null;
            if(v.PhysicalShield&&p.equipment?.Primary!=null&&p.equipment.Primary.def.weaponTags?.Contains("CE_OneHandedWeapon")!=true)return null;
            try
            {
                object ageFilter=Read(v.Def.apparel,"developmentalStageFilter"),age=Read(p,"DevelopmentalStage");
                if(ageFilter is Enum && age is Enum && (Convert.ToInt64(ageFilter)&Convert.ToInt64(age))==0)return null;
                var hasParts=AccessTools.Method(typeof(ApparelUtility),"HasPartsToWear",new[]{typeof(Pawn),typeof(ThingDef)});
                if(hasParts!=null && hasParts.Invoke(null,new object[]{p,v.Def}) is bool has && !has)return null;
                var removed=p.apparel.WornApparel.Where(a=>!ApparelUtility.CanWearTogether(a.def,v.Def,p.RaceProps.body)).ToList();
                if(removed.Any(a=>NJRAdaptiveLoadoutsS42.RequiredR079(p,a)))return null;
                return removed;
            }catch{return null;}
        }
        private static bool BuyArmorR088(Pawn p,RHFStrikeParty party,VariantR088 v)
        {
            Apparel item=null;bool committed=false;var removed=new List<Apparel>();
            try
            {
                var conflicts=ConflictsR088(p,v);if(conflicts==null)return false;
                item=MakeR088(v) as Apparel;if(item==null)return false;
                float cost=NJRProcurementR085.Price(item.MarketValue-conflicts.Sum(a=>a.MarketValue));
                if(cost>MandatoryAvailableR079(party)+.001f)return false;
                foreach(Apparel a in conflicts){p.apparel.Remove(a);if(!p.apparel.WornApparel.Contains(a))removed.Add(a);}
                if(!NJRApparelCompatibilityS43.CanAdd(p,v.Def))return false;
                p.apparel.Wear(item);Refresh(p);
                Verb verb=p.equipment?.Primary?.GetComp<CompEquippable>()?.PrimaryVerb;
                if(!p.apparel.WornApparel.Contains(item)||!FitsR079(p)||verb!=null&&!item.AllowVerbCast(verb))return false;
                Bill(party,cost);committed=true;foreach(Apparel a in removed)if(!a.Destroyed)a.Destroy();
                Log.Message("[NJR][R088][Buy] pawn="+p.LabelShortCap+" type=apparel key="+v.Key+" sharp="+v.Sharp.ToString("F2")+" blunt="+v.Blunt.ToString("F2")+" paid="+cost.ToString("F2")+" remaining="+MandatoryAvailableR079(party).ToString("F2"));return true;
            }
            catch(Exception e){Log.Warning("[NJR][R088][ArmorReject] "+v.Key+" "+e.Message);return committed;}
            finally
            {
                if(!committed)
                {
                    if(item!=null&&!item.Destroyed){if(p.apparel.WornApparel.Contains(item))p.apparel.Remove(item);if(item.ParentHolder==null)item.Destroy();}
                    foreach(Apparel a in removed)if(!a.Destroyed&&!p.apparel.WornApparel.Contains(a))p.apparel.Wear(a);
                    Refresh(p);
                }
            }
        }
        private static PurchaseR088 BestR088(Pawn p,RHFStrikeParty party,List<VariantR088> catalog,HashSet<string> rejected,int explosiveSlots,float penetrationFunds=float.MaxValue)
        {
            PurchaseR088 best=null;float funds=MandatoryAvailableR079(party);VariantR088 current=CurrentR088(p);
            bool sapper=RHFTactical.IsBreachAxe(p),primitive=NJRForceCompositionS42.LowTech(party.Faction);
            bool meleeRole=sapper||primitive&&current?.Melee==true;
            float baseline=WeaponUtilityR088(current,party,OwnedRoundsR088(p,current?.AmmoDef));
            if(!meleeRole&&current?.Melee==true)baseline=0f;
            bool invalidExplosive=ExplosiveR085(p)&&(party.Drop||explosiveSlots<1);
            bool hard=NJRDefenseSurveyR083.HardArmorR086(party)&&!meleeRole;
            float currentFit=current?.Projectile==null||ProjectileBlastR085(current.Projectile)>0f?0f:PenFitR084(current.Projectile,party);
            bool directReady=current?.Projectile!=null && !current.Melee && Profile(current.Def).Valid && !Profile(current.Def).Thrown && !LauncherR085(current.Def)&&ProjectileBlastR085(current.Projectile)<=0f && !invalidExplosive;
            if(invalidExplosive)baseline=0f;
            var conflictCache=new Dictionary<ThingDef,List<Apparel>>();
            var armorCache=new Dictionary<Apparel,float>();
            var coverageCache=new Dictionary<ThingDef,float>();
            foreach(Apparel a in p.apparel?.WornApparel?.AsEnumerable()??Enumerable.Empty<Apparel>())armorCache[a]=ArmorUtilityR088(p,DescribeR088(a));
            // Per-pawn rejection is local to this planning pass, not a def blacklist.
            var owned=new Dictionary<ThingDef,int>();
            float oldValue=p.equipment?.Primary?.MarketValue??0f;
            foreach(VariantR088 v in catalog)
            {
                if(rejected.Contains(v.Key))continue;
                float cost,gain,fit=0f;int tier=0;
                if(v.Def.apparel!=null)
                {
                    if(!MarketLegalR089(v.Def))continue;
                    if(!conflictCache.TryGetValue(v.Def,out var conflicts)){conflicts=ConflictsR088(p,v);conflictCache[v.Def]=conflicts;}
                    if(conflicts==null)continue;
                    cost=NJRProcurementR085.Price(v.Value-conflicts.Sum(a=>a.MarketValue));
                    if(!coverageCache.TryGetValue(v.Def,out float coverage))
                    {
                        coverage=0f;foreach(BodyPartRecord part in p.health.hediffSet.GetNotMissingParts())
                            if(part.depth==BodyPartDepth.Outside&&v.Def.apparel?.CoversBodyPart(part)==true)coverage+=part.coverageAbs;
                        coverageCache[v.Def]=coverage;
                    }
                    float unit=AmmoType!=null?10f:.5f;
                    gain=(float)Math.Log(1f+Math.Max(0f,v.Sharp+.25f*v.Blunt)/unit)*coverage*2.2f+(v.Shield?1.8f:0f)+(v.PhysicalShield ? .45f : 0f)+v.Utility-conflicts.Sum(a=>armorCache[a]);
                    if(!meleeRole&&(v.Shield||v.PhysicalShield))continue;
                }
                else
                {
                    if(v.Melee!=meleeRole||sapper&&v.Def!=current?.Def||!v.Melee&&v.Projectile==null)continue;
                    if(!v.Melee&&(LauncherR085(v.Def)||ProjectileBlastR085(v.Projectile)>0f)&&explosiveSlots<=0)continue;
                    if(!v.Melee&&party.Drop&&(LauncherR085(v.Def)||ProjectileBlastR085(v.Projectile)>0f))continue;
                    if(p.equipment==null||p.WorkTagIsDisabled(WorkTags.Violent))continue;
                    cost=NJRProcurementR085.Price(v.Value-oldValue);
                    if(v.AmmoDef!=null)
                    {
                        if(!owned.TryGetValue(v.AmmoDef,out int count)){count=OwnedRoundsR088(p,v.AmmoDef);owned[v.AmmoDef]=count;}
                        cost+=NJRProcurementR085.Price(v.AmmoDef.BaseMarketValue)*Math.Max(0,v.Loaded+v.Reserve-count);
                    }
                    gain=WeaponUtilityR088(v,party,v.Loaded+v.Reserve)-baseline;
                    bool direct=!v.Melee&&v.Projectile!=null&&!LauncherR085(v.Def)&&ProjectileBlastR085(v.Projectile)<=0f;
                    if(!v.Melee && direct)
                    {
                        fit=PenFitR084(v.Projectile,party);
                        if(hard && directReady && fit+.001f<currentFit)continue; // no HP downgrade
                        if(party.Drop && directReady && CloseSuitableR087(current.Def)&&!CloseSuitableR087(v.Def))continue;
                        if(NJRMarketMathR088.PenetrationUpgradeR089(hard,directReady,currentFit,fit))
                        {
                            if(cost>penetrationFunds+.001f)continue;
                            tier=2; // all useful penetration purchases precede optional training/apparel
                            gain=Math.Max(.05f,gain)+Math.Max(0f,fit-currentFit)*8f;
                        }
                        else if(!directReady){tier=1;gain=Math.Max(.05f,gain)+8f;}
                        if(current!=null&&v.Def==current.Def&&v.Stuff==current.Stuff&&v.HasQuality&&current.HasQuality&&v.Quality<current.Quality&&fit<=currentFit+.005f)continue;
                    }
                    if(hard && directReady && !v.Melee && !direct)continue; // do not trade personal weapon for structural support under armor pressure
                    // Completing a viable combat kit precedes luxury improvements.
                    if(baseline<=.001f&&gain>0f)gain+=8f;
                    if(current!=null && v.Def==current.Def && v.Stuff==current.Stuff && v.Quality==current.Quality && v.AmmoDef==current.AmmoDef)continue;
                }
                if(!FiniteR088(cost)||!FiniteR088(gain)||cost>funds+.001f||gain<=.012f)continue;
                VariantR088 choice=v;
                var offer=new PurchaseR088{Pawn=p,Key=v.Key,Cost=cost,Gain=gain,Tier=tier,Fit=fit,Apply=()=>choice.Def.apparel!=null?BuyArmorR088(p,party,choice):BuyWeaponR088(p,party,choice)};
                if(best==null||offer.Priority>best.Priority)best=offer;
            }
            object ammoComp=Ammo(p.equipment?.Primary);
            if(!invalidExplosive && current?.AmmoDef!=null && Read(ammoComp,"UseAmmo") is bool use&&use&&p.inventory?.innerContainer!=null)
            {
                int held=HeldR088(p,current.AmmoDef),mag=Math.Max(1,current.Magazine);
                int desired=Math.Min(mag,Math.Max(0,mag*6-held));float unit=NJRProcurementR085.Price(current.AmmoDef.BaseMarketValue);
                int quantity=unit>0f?Math.Min(desired,(int)Math.Floor(funds/unit)):0;
                string key="reserve:"+current.AmmoDef.defName+":"+held;
                float gain=quantity>0 ? .65f*(float)Math.Log(1f+quantity/(float)Math.Max(1,mag+held)):0f;
                if(held<mag)gain*=3f;
                var offer=new PurchaseR088{Pawn=p,Key=key,Cost=quantity*unit,Gain=gain,Apply=()=>
                {
                    var selected=AccessTools.Property(ammoComp.GetType(),"SelectedAmmo");
                    if(selected?.CanWrite==true)selected.SetValue(ammoComp,current.AmmoDef);
                    return TryReserveAmmo(p,party,held+quantity,quantity,true)>0;
                }};
                if(quantity>0&&!rejected.Contains(key)&&(best==null||offer.Priority>best.Priority))best=offer;
            }
            return best;
        }
        internal static void JointPrepareR088(RHFStrikeParty party,List<Pawn> fresh,HashSet<Pawn> engineers)
        {
            if(fresh.Count==0)return;
            party.ProfileBudgetR070=party.ProfileSpentR070; // one wallet; no artificial reservation
            foreach(Pawn p in fresh)
            {
                PruneUnmatchedAmmoR079(p);NJRAdaptiveLoadoutsS42.PruneUtilityR079(p);RemoveBlockingApparelR086(p,true);
                if(p.inventory?.innerContainer!=null)foreach(Thing held in p.inventory.innerContainer.ToList())
                    if(held.def.IsRangedWeapon&&(NJRAdaptiveLoadoutsS42.UtilityWeaponR066(held.def)||LauncherR085(held.def)))
                    {p.inventory.innerContainer.Remove(held);held.Destroy();}
                Refresh(p);
            }
            float maxCredit=fresh.Max(p=>Math.Max(p.equipment?.Primary?.MarketValue??0f,p.apparel?.WornApparel.Sum(a=>a.MarketValue)??0f));
            var catalog=MarketForR088(party,MandatoryAvailableR079(party)/NJRProcurementR085.EquipmentCostFactor+maxCredit);
            var rejected=fresh.ToDictionary(p=>p,p=>new HashSet<string>());
            var offers=new Dictionary<Pawn,PurchaseR088>();
            int limit=ExplosiveLimitR085(party,Math.Max(fresh.Count(p=>!RHFTactical.IsBreachAxe(p)),party.Members-party.BreachKits));
            int Explosives()=>party.ExplosiveIssuedR085+fresh.Count(ExplosiveR085);
            bool fairPass=NJRDefenseSurveyR083.HardArmorR086(party);
            PurchaseR088 FindOffer(Pawn p)
            {
                int slots=limit-Explosives()+(ExplosiveR085(p)?1:0);
                float funds=MandatoryAvailableR079(party);
                int shooters=fairPass?Math.Max(1,fresh.Count(x=>!RHFTactical.IsBreachAxe(x) && !x.WorkTagIsDisabled(WorkTags.Violent) && PenFitR084(CurrentR088(x)?.Projectile,party)<.75f)):1;
                float capForPenetration=fairPass?funds/shooters:funds;
                var equipment=BestR088(p,party,catalog,rejected[p],slots,capForPenetration);
                var training=NJRCombatGenerationR070.TrainingOfferR088(p,party,engineers.Contains(p),rejected[p]);
                return equipment==null||training!=null&&training.Priority>equipment.Priority?training:equipment;
            }
            Log.Message("[NJR][R088][Frontier] "+string.Join(",",catalog.Where(v=>v.Projectile!=null&&ProjectileBlastR085(v.Projectile)<=0f).OrderByDescending(v=>PenFitR084(v.Projectile,party)).ThenBy(v=>v.Value).Select(v=>v.Key+":fit="+PenFitR084(v.Projectile,party).ToString("F3")+":price="+NJRProcurementR085.Price(v.Value+((v.AmmoDef?.BaseMarketValue??0f)*(v.Loaded+v.Reserve))).ToString("F1")).Distinct().Take(12)));
            foreach(Pawn p in fresh)offers[p]=FindOffer(p);
            int iterations=0,successful=0;
            // Re-evaluate only the affected pawn and any offers no longer affordable.
            // Bound generation work; never run this market from a tick handler.
            int cap=Math.Max(128,fresh.Count*48);
            while(iterations++<cap)
            {
                foreach(Pawn p in fresh)if(offers[p]!=null&&offers[p].Cost>MandatoryAvailableR079(party)+.001f)offers[p]=FindOffer(p);
                PurchaseR088 best=offers.Values.Where(x=>x!=null).OrderByDescending(x=>x.Priority).FirstOrDefault();
                if(fairPass && (best==null||best.Tier<2))
                {
                    // First spread affordable upgrades; only then consider costly
                    // remaining upgrades with the shared balance, before luxuries.
                    fairPass=false;
                    foreach(Pawn p in fresh)offers[p]=FindOffer(p);
                    continue;
                }
                if(best==null)break;
                int oldExplosives=Explosives();
                bool ok=false;try{ok=best.Apply();}catch(Exception e){Log.Warning("[NJR][R088][Reject] "+best.Key+" "+e.Message);}
                if(ok)successful++;
                rejected[best.Pawn].Add(best.Key); // successful variants and failed offers are not retried in this market
                offers[best.Pawn]=FindOffer(best.Pawn);
                if(Explosives()!=oldExplosives||fairPass&&best.Tier>=2)foreach(Pawn p in fresh)offers[p]=FindOffer(p);
            }
            foreach(Pawn p in fresh)
            {
                RemoveBlockingApparelR086(p);
                if(ExplosiveR085(p)&&(party.Drop||Explosives()>limit))
                {
                    if(!TryOwnedDirectR085(p))
                    {var prohibited=p.equipment?.Primary;if(prohibited!=null){p.equipment.Remove(prohibited);prohibited.Destroy();PruneUnmatchedAmmoR079(p);}}
                    Log.Warning("[NJR][R088][PolicyRepair] pawn="+p.LabelShortCap+" primary="+(p.equipment?.Primary?.def.defName??"none"));
                }
                var v=CurrentR088(p);object comp=Ammo(p.equipment?.Primary);
                if(v?.AmmoDef!=null && p.inventory?.innerContainer!=null)
                {
                    var selection=AccessTools.Property(comp.GetType(),"SelectedAmmo");
                    if(selection?.CanWrite==true)try{selection.SetValue(comp,v.AmmoDef);}catch(Exception e){Log.Warning("[NJR][R088][AmmoSelection] "+e.Message);}
                    foreach(Thing t in p.inventory.innerContainer.ToList())if(AmmoDefs(comp).Contains(t.def)&&t.def!=v.AmmoDef)
                    {p.inventory.innerContainer.Remove(t);t.Destroy();}
                }
                Refresh(p);
                if(p.equipment?.Primary?.def?.IsRangedWeapon==true)
                {
                    Verb verb=p.equipment.Primary.GetComp<CompEquippable>()?.PrimaryVerb;
                    bool blocked=verb==null||p.apparel?.WornApparel.Any(a=>!a.AllowVerbCast(verb))==true;
                    if(blocked||v?.AmmoDef!=null&&OwnedRoundsR088(p,v.AmmoDef)<=0||!FitsR079(p))Log.Warning("[NJR][R088][FinalInvalid] pawn="+p.LabelShortCap+" blocked="+blocked+" rounds="+OwnedRoundsR088(p,v?.AmmoDef)+" fits="+FitsR079(p));
                }
                if(v?.Projectile!=null)
                {
                    float bestFit=0f,lowest=float.MaxValue;
                    foreach(var candidate in catalog)
                    {
                        if(candidate.Projectile==null||LauncherR085(candidate.Def)||ProjectileBlastR085(candidate.Projectile)>0f||party.Drop&&CloseSuitableR087(v.Def)&&!CloseSuitableR087(candidate.Def))continue;
                        float candidateFit=PenFitR084(candidate.Projectile,party);
                        if(candidateFit>bestFit+.001f){bestFit=candidateFit;lowest=WeaponCostR088(p,candidate);}
                        else if(Math.Abs(candidateFit-bestFit)<=.001f)lowest=Math.Min(lowest,WeaponCostR088(p,candidate));
                    }
                    Log.Message("[NJR][R089][Penetration] pawn="+p.LabelShortCap+" sharp="+Number(Read(v.Projectile.projectile,"armorPenetrationSharp"),Number(Read(v.Projectile.projectile,"armorPenetrationBase"))).ToString("F2")+" blunt="+Number(Read(v.Projectile.projectile,"armorPenetrationBlunt")).ToString("F2")+" fit="+PenFitR084(v.Projectile,party).ToString("F3")+" catalogBestFit="+bestFit.ToString("F3")+" cheapestBestUpgrade="+lowest.ToString("F2")+" left="+MandatoryAvailableR079(party).ToString("F2"));
                }
                Log.Message("[NJR][R088][Final] pawn="+p.LabelShortCap+" weapon="+(v?.Key??"none")+" rounds="+OwnedRoundsR088(p,v?.AmmoDef)+" fit="+PenFitR084(v?.Projectile,party).ToString("F3")+" apparel="+string.Join(",",p.apparel?.WornApparel.Select(a=>DescribeR088(a).Key)??Enumerable.Empty<string>())+" shooting="+(p.skills?.GetSkill(SkillDefOf.Shooting)?.Level??0)+" melee="+(p.skills?.GetSkill(SkillDefOf.Melee)?.Level??0));
            }
            party.ExplosiveIssuedR085+=fresh.Count(ExplosiveR085);
            Log.Message("[NJR][R088][Ledger] budget="+party.LoadoutBudgetS42.ToString("F2")+" spent="+party.LoadoutSpentS42.ToString("F2")+" training="+party.ProfileSpentR070.ToString("F2")+" left="+MandatoryAvailableR079(party).ToString("F2")+" purchases="+successful+" steps="+iterations+" bounded="+(iterations>=cap));
        }
    }
}
