// NJR S4.2 — role-aware equipment profiles funded from the SAME raid points.
// One-shot on Pawn.SpawnSetup; no ordinary background ticks. Mod faction
// PawnKind tags and existing CE weapons/ammunition are respected.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;
using UnityEngine;

namespace RaidersHaveFamilies
{
    internal static class NJRAdaptiveLoadoutsS42
    {
        private static int VarietySeed(RHFOperation op,RHFStrikeParty party,Pawn pawn)
        {
            unchecked
            {
                int seed=pawn.thingIDNumber*1103515245;
                seed^=(op?.CreatedTick??0)*13007;
                seed^=(party?.Members??0)*1619;
                seed^=(int)(party?.Points??0f)*17;
                return seed&int.MaxValue;
            }
        }
        private static readonly Dictionary<ThingDef,bool> UtilityCacheR066=new Dictionary<ThingDef,bool>();
        internal static bool UtilityWeaponR066(ThingDef def)
        {
            if(def?.IsRangedWeapon!=true)return false;
            if(UtilityCacheR066.TryGetValue(def,out bool result))return result;
            result=ClassifyUtilityR066(def);UtilityCacheR066[def]=result;return result;
        }
        private static bool ClassifyUtilityR066(ThingDef def)
        {
            string name=def.defName??"";
            // Explicit utility exceptions; a damage-bearing incendiary flare
            // does not turn a signal pistol into a service firearm.
            if(name=="CE_FlareGun" || name=="Gun_SmokeLauncher")return true;
            if(NJRGroundKitR073.HasDamagingProfile(def))return false;
            bool known=false, damaging=false;
            if(def.Verbs!=null)foreach(VerbProperties verb in def.Verbs)
            {
                if(verb==null || verb.IsMeleeAttack || verb.defaultProjectile?.projectile?.damageDef==null)continue;
                known=true;
                string damage=verb.defaultProjectile.projectile.damageDef.defName??"";
                if(damage!="Smoke" && damage!="Flare" && damage!="Extinguish" && damage!="Foam" && damage!="Firefoam")damaging=true;
            }
            // Unknown CE dynamic ammo is not assumed non-damaging; CE still
            // controls real verbs, magazines, reload and ammo availability.
            return known && !damaging;
        }
        private static object ReadR079(object obj,string name)
        {
            if(obj==null)return null;
            try{return AccessTools.Field(obj.GetType(),name)?.GetValue(obj)??AccessTools.Property(obj.GetType(),name)?.GetValue(obj);}catch{return null;}
        }
        internal static bool RequiredR079(Pawn p,Apparel a)
        {
            if(ReadR079(p.kindDef,"apparelRequired") is IEnumerable required)
                foreach(object d in required)if(d==a.def)return true;
            return ReadR079(a,"QuestItem") is bool quest && quest;
        }
        private static bool ShieldR079(Apparel a)=>a.AllComps.Any(c=>NJRGroundKitR073.ShieldCompR080(c.GetType()) || c.GetType().Name.IndexOf("Shield",StringComparison.OrdinalIgnoreCase)>=0);
        private static float ProtectionR079(Apparel a)
        {
            try{return Math.Max(0f,a.GetStatValue(StatDefOf.ArmorRating_Sharp))+.25f*Math.Max(0f,a.GetStatValue(StatDefOf.ArmorRating_Blunt));}
            catch{return 0f;}
        }
        private static float CoverageR079(ThingDef d)
        {
            if(d?.apparel?.bodyPartGroups==null)return 0f;
            float value=0f;
            foreach(var g in d.apparel.bodyPartGroups)
            {
                string n=g.defName.ToLowerInvariant();
                value+=n.Contains("torso")?3f:n.Contains("head")||n.Contains("fullhead")?2f:0.5f;
            }
            return value;
        }
        private static float ArmorValueR079(Apparel a)=>ProtectionR079(a)*CoverageR079(a.def);
        private static bool UtilitySlotR079(Apparel a)
        {
            if(a.def.apparel?.layers!=null)foreach(var layer in a.def.apparel.layers)
                if(layer.defName.IndexOf("belt",StringComparison.OrdinalIgnoreCase)>=0 || layer.defName.IndexOf("backpack",StringComparison.OrdinalIgnoreCase)>=0 || layer.defName.IndexOf("utility",StringComparison.OrdinalIgnoreCase)>=0)return true;
            if(a.AllComps.Any(c=>c.GetType().Name.IndexOf("Firefoam",StringComparison.OrdinalIgnoreCase)>=0 || c.GetType().Name.IndexOf("Reloadable",StringComparison.OrdinalIgnoreCase)>=0))return true;
            if(a.def.equippedStatOffsets!=null)foreach(StatModifier stat in a.def.equippedStatOffsets)
                if(stat.stat?.defName=="CarryBulk" || stat.stat?.defName=="CarryWeight")return true;
            return false;
        }
        // Never delete required apparel, protective gear or capacity actually in use.
        internal static void PruneUtilityR079(Pawn pawn)
        {
            if(pawn?.apparel==null || pawn.Spawned || pawn.IsWorldPawn())return;
            foreach(Apparel worn in pawn.apparel.WornApparel.ToList())
            {
                if(RequiredR079(pawn,worn) || ShieldR079(worn) || ProtectionR079(worn)>.05f || !UtilitySlotR079(worn))continue;
                try
                {
                    pawn.apparel.Remove(worn);NJRGroundKitR073.RefreshR079(pawn);
                    if(pawn.apparel.WornApparel.Contains(worn))continue;
                    if(!NJRGroundKitR073.FitsR079(pawn)){pawn.apparel.Wear(worn);NJRGroundKitR073.RefreshR079(pawn);continue;}
                    Log.Message("[NJR][R079][Prune] pawn="+pawn.LabelShortCap+" apparel="+worn.def.defName);
                    worn.Destroy();
                }
                catch(Exception e)
                {
                    if(!worn.Destroyed && !pawn.apparel.WornApparel.Contains(worn))try{pawn.apparel.Wear(worn);}catch{}
                    Log.Warning("[NJR][R079][Prune] "+e.Message);
                }
            }
        }
        private static readonly Dictionary<ThingDef,float> ArmorPotentialR079=new Dictionary<ThingDef,float>();
        private static readonly Dictionary<TechLevel,List<ThingDef>> ArmorCandidatesR079=new Dictionary<TechLevel,List<ThingDef>>();
        private static List<ThingDef> ArmorDefsR079(TechLevel tech)
        {
            if(ArmorCandidatesR079.TryGetValue(tech,out var cached))return cached;
            var result=new List<ThingDef>();
            foreach(ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                if(def.apparel==null || def.techLevel>tech || def.BaseMarketValue<=0f || CoverageR079(def)<=0f)continue;
                try
                {
                    ThingDef stuff=def.MadeFromStuff?GenStuff.DefaultStuffFor(def):null;
                    if(def.MadeFromStuff && stuff==null)continue;
                    float sharp=def.GetStatValueAbstract(StatDefOf.ArmorRating_Sharp,stuff);
                    float blunt=def.GetStatValueAbstract(StatDefOf.ArmorRating_Blunt,stuff);
                    if(sharp+.25f*blunt>.1f){result.Add(def);ArmorPotentialR079[def]=(sharp+.25f*blunt)*CoverageR079(def);}
                }catch{}
            }
            ArmorCandidatesR079[tech]=result;return result;
        }
        internal static float ProtectionTotalR079(Pawn pawn)=>pawn?.apparel?.WornApparel.Sum(a=>ArmorValueR079(a))??0f;
        // Replace only weaker, optional, conflicting apparel, with a bounded actual
        // positive price difference. No credit from deleted utility clothing.
        private static float ArmorUpgrade(Pawn pawn,RHFStrikeParty party,float allowance)
        {
            if(pawn?.apparel==null || party==null || allowance<=0f)return 0f;
            Apparel best=null;List<Apparel> bestRemoved=null;float bestCost=0f,bestScore=0f;
            int tried=0;
            foreach(ThingDef armor in ArmorDefsR079(party.Faction.def.techLevel).OrderByDescending(d=>ArmorPotentialR079[d]/(1f+(float)Math.Sqrt(d.BaseMarketValue))))
            {
                Apparel candidate=null;
                try
                {
                    if(pawn.equipment?.Primary?.def?.IsRangedWeapon==true &&
                        (NJRGroundKitR073.PhysicalShieldR086(armor.thingClass) || armor.comps?.Any(c=>NJRGroundKitR073.ShieldCompR080(c.compClass))==true))continue;
                    var hasParts=AccessTools.Method(typeof(ApparelUtility),"HasPartsToWear",new[]{typeof(Pawn),typeof(ThingDef)});
                    if(hasParts!=null && hasParts.Invoke(null,new object[]{pawn,armor}) is bool can && !can)continue;
                    var removed=new List<Apparel>();
                    foreach(Apparel worn in pawn.apparel.WornApparel)
                        if(!ApparelUtility.CanWearTogether(worn.def,armor,pawn.RaceProps.body))removed.Add(worn);
                    if(removed.Any(a=>RequiredR079(pawn,a)||ShieldR079(a)))continue;
                    if(NJRProcurementR085.Price(armor.BaseMarketValue-removed.Sum(a=>a.MarketValue))>Math.Min(allowance,NJRCombatGenerationR070.GearRemaining(party)))continue;
                    if(ArmorPotentialR079[armor]-removed.Sum(a=>ArmorValueR079(a))<=.05f)continue;
                    if(tried++>=24)break;
                    candidate=ThingMaker.MakeThing(armor,armor.MadeFromStuff?GenStuff.DefaultStuffFor(armor):null) as Apparel;
                    if(candidate==null)continue;
                    float gain=ArmorValueR079(candidate)-removed.Sum(a=>ArmorValueR079(a));
                    float actual=NJRProcurementR085.Price(candidate.MarketValue-removed.Sum(a=>a.MarketValue));
                    if(actual>Math.Min(allowance,NJRCombatGenerationR070.GearRemaining(party)) || gain<=.05f)continue;
                    float score=gain/(1f+(float)Math.Sqrt(actual));
                    if(score<=bestScore)continue;
                    if(best!=null)best.Destroy();best=candidate;candidate=null;bestRemoved=removed;bestCost=actual;bestScore=score;
                }
                catch(Exception){ /* optional mod apparel can be invalid */ }
                finally{if(candidate!=null && !candidate.Destroyed)candidate.Destroy();}
            }
            if(best==null)return 0f;
            bool committed=false;
            try
            {
                foreach(Apparel old in bestRemoved)pawn.apparel.Remove(old);
                if(!NJRApparelCompatibilityS43.CanAdd(pawn,best.def))return 0f;
                pawn.apparel.Wear(best);NJRGroundKitR073.RefreshR079(pawn);
                if(!pawn.apparel.WornApparel.Contains(best) || !NJRGroundKitR073.FitsR079(pawn))return 0f;
                committed=true;
                foreach(Apparel old in bestRemoved)if(!old.Destroyed && !pawn.apparel.WornApparel.Contains(old))old.Destroy();
                Log.Message("[NJR][R079][Armor] pawn="+pawn.LabelShortCap+" apparel="+best.def.defName+" paid="+bestCost.ToString("F1"));
                return bestCost;
            }
            catch(Exception e){Log.Warning("[NJR][R079][Armor] "+e.Message);return committed?bestCost:0f;}
            finally
            {
                if(!committed)
                {
                    if(pawn.apparel.WornApparel.Contains(best))pawn.apparel.Remove(best);
                    if(!best.Destroyed)best.Destroy();
                    foreach(Apparel old in bestRemoved)if(!old.Destroyed && !pawn.apparel.WornApparel.Contains(old))pawn.apparel.Wear(old);
                    NJRGroundKitR073.RefreshR079(pawn);
                }
            }
        }
        internal static void PrepareArmorR079(Pawn pawn,RHFStrikeParty party,float allowance)
        {
            try{party.LoadoutSpentS42+=ArmorUpgrade(pawn,party,allowance);}catch(Exception e){Log.Warning("[NJR][R079][Armor] "+e.Message);}
        }
        internal static bool CombatApparelR079(Apparel a)=>a!=null && (ArmorValueR079(a)>.1f || ShieldR079(a));
        internal static void Equip(RHFOperation op,RHFStrikeParty party,RHFTacticalMember member)
        {
            Pawn pawn=member?.Pawn;
            if(op==null || party==null || pawn?.Faction!=party.Faction || NJRCombatGenerationR070.PreparedR079(pawn) ||
               pawn.equipment==null || NJRCombatGenerationR070.GearRemaining(party)<=0f ||
               RHFMod.Settings?.RoleEquipment!=true)return;
            int seed=VarietySeed(op,party,pawn);
            float points=party.Points;
            bool primitive=NJRForceCompositionS42.LowTech(party.Faction);
            bool heavyTier=points>=4500f;
            if(op.Type==(int)RHFOperationType.Vengeance && points>=8500f && seed%9==0 &&
               party.HeavyWeaponsIssuedS42==0 && NJROrbitalSupportS42.TryIssue(party,member))return;
            // Weapons are selected once in NJRGroundKitR073.Prepare before skills.
            // Do not silently replace the paid role weapon after CE ammo issue.
            // Armor already evaluated on the actual pre-arrival roster. No late random upgrade.
        }
    }
}
