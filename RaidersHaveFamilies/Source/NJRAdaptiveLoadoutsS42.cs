// NJR S4.2 — role-aware equipment profiles funded from the SAME raid points.
// One-shot on Pawn.SpawnSetup; no ordinary background ticks. Mod faction
// PawnKind tags and existing CE weapons/ammunition are respected.
using System;
using System.Collections.Generic;
using RimWorld;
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
            if(NJRGroundKitR073.HasDamagingProfile(def))return false;
            string name=def.defName??"";
            // Explicit known utility defs, not every gun containing "flare".
            if(name=="CE_FlareGun" || name=="Gun_SmokeLauncher")return true;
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
        private static float ArmorUpgrade(Pawn pawn,RHFStrikeParty party,bool heavy)
        {
            if(pawn?.apparel==null || party==null)return 0f;
            foreach(Apparel worn in pawn.apparel.WornApparel)
                if(worn?.def?.defName!=null &&
                   (worn.def.defName.Contains("MarineArmor") ||
                    worn.def.defName.Contains("CataphractArmor") ||
                    worn.def.defName.Contains("PlateArmor")))return 0f;
            bool spacer=party.Faction.def.techLevel>=TechLevel.Spacer;
            ThingDef armor=DefDatabase<ThingDef>.GetNamedSilentFail(
                heavy && spacer ? "Apparel_MarineArmor" : "Apparel_FlakVest");
            if(armor==null || armor.BaseMarketValue<=0f ||
               armor.BaseMarketValue>NJRCombatGenerationR070.GearRemaining(party) ||
               armor.techLevel>party.Faction.def.techLevel)return 0f;
            if(!NJRApparelCompatibilityS43.CanAdd(pawn,armor))return 0f;
            Apparel apparel=null;
            try
            {
                apparel=ThingMaker.MakeThing(armor) as Apparel;
                if(apparel==null)return 0f;
                // Modded stuff/quality may differ from BaseMarketValue.
                float actual=apparel.MarketValue;
                if(actual>NJRCombatGenerationR070.GearRemaining(party))
                {apparel.Destroy(DestroyMode.Vanish);return 0f;}
                pawn.apparel.Wear(apparel);
                if(pawn.apparel.WornApparel.Contains(apparel))return actual;
                if(!apparel.Destroyed && !apparel.Spawned && apparel.ParentHolder==null)
                    apparel.Destroy(DestroyMode.Vanish);
                return 0f;
            }
            catch(Exception e)
            {
                Log.Warning("[NJR][KitS42] Armor not wearable: "+e.Message);
                // A modded Wear hook may throw AFTER attaching the item.
                // Roll back the optional upgrade instead of leaving free gear.
                if(apparel!=null && pawn.apparel.WornApparel.Contains(apparel))
                    try { pawn.apparel.Remove(apparel); }
                    catch(Exception rollback) { Log.Warning("[NJR][KitS42] Armor rollback: "+rollback.Message); }
                if(apparel!=null && !apparel.Destroyed && !apparel.Spawned &&
                   apparel.ParentHolder==null)apparel.Destroy(DestroyMode.Vanish);
                return 0f;
            }
        }
        internal static void Equip(RHFOperation op,RHFStrikeParty party,RHFTacticalMember member)
        {
            Pawn pawn=member?.Pawn;
            if(op==null || party==null || pawn?.Faction!=party.Faction ||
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
            if(!primitive && points>=1700f)party.LoadoutSpentS42+=ArmorUpgrade(pawn,party,heavyTier);
        }
    }
}
