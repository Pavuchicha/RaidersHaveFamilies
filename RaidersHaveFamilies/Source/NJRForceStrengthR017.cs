// NJR R059: tactical roster targets are aspirational, never point grants.
// Complete an underfilled wing only from unspent storyteller allocation.
// All work happens on incident dispatch; there are no new per-pawn tick scans.
using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI.Group;

namespace RaidersHaveFamilies
{
    internal static class NJRForceStrengthR017
    {
        internal static int RequiredMembers(RHFStrikeParty party)
        {
            if(party==null)return 0;
            switch((RHFStrikeRole)party.Role)
            {
                case RHFStrikeRole.Rescue: return 5;
                case RHFStrikeRole.Diversion: return 3;
                case RHFStrikeRole.Vengeance: return 5;
                default: return 0;
            }
        }

        // Only actual COMBAT pawn-group options, never a faction's traders,
        // caravaneers, animals or a world-wide list of generic human kinds.
        // The lowest regular combat kind is a conservative reference for a
        // squad-sized floor, while native RimWorld may still buy elite pawns.
        private static readonly Dictionary<FactionDef,List<PawnKindDef>> combatKinds =
            new Dictionary<FactionDef,List<PawnKindDef>>();

        private static List<PawnKindDef> CombatKinds(Faction faction)
        {
            if(faction?.def==null)return new List<PawnKindDef>(0);
            if(combatKinds.TryGetValue(faction.def,out List<PawnKindDef> known))
                return known;
            var result=new List<PawnKindDef>();
            if(faction.def.pawnGroupMakers!=null)
                foreach(PawnGroupMaker maker in faction.def.pawnGroupMakers)
                {
                    if(maker?.kindDef!=PawnGroupKindDefOf.Combat || maker.options==null)continue;
                    foreach(PawnGenOption option in maker.options)
                    {
                        PawnKindDef kind=option?.kind;
                        if(kind?.race?.race?.Humanlike!=true || kind.combatPower<=0f ||
                           float.IsNaN(kind.combatPower) || float.IsInfinity(kind.combatPower) ||
                           result.Contains(kind))continue;
                        result.Add(kind);
                    }
                }
            if(result.Count==0)
            {
                PawnKindDef basic=faction.def.basicMemberKind;
                if(basic?.race?.race?.Humanlike==true && basic.combatPower>0f &&
                   !float.IsNaN(basic.combatPower) && !float.IsInfinity(basic.combatPower))
                    result.Add(basic);
            }
            result.Sort((a,b)=>a.combatPower.CompareTo(b.combatPower));
            combatKinds[faction.def]=result;
            return result;
        }

        internal static float RegularCombatCost(Faction faction)
        {
            List<PawnKindDef> kinds=CombatKinds(faction);
            if(kinds.Count==0)return 100f;
            // The lowest faction-native combatant can fill ordinary cover,
            // escort and breacher positions without inventing a new pawn kind.
            return Mathf.Max(35f,kinds[0].combatPower);
        }

        internal static float HumanCoreFloor(RHFStrikeParty party)
        {
            int count=RequiredMembers(party);
            return count==0?0f:count*RegularCombatCost(party.Faction);
        }

        private static bool QualifiedPodEngineer(Pawn pawn,Faction faction)
        {
            return pawn!=null && pawn.Faction==faction &&
                pawn.RaceProps?.Humanlike==true && !pawn.Dead &&
                pawn.health?.capacities?.CapableOf(PawnCapacityDefOf.Manipulation)==true &&
                !pawn.WorkTypeIsDisabled(WorkTypeDefOf.Construction) && pawn.skills?.GetSkill(SkillDefOf.Construction)!=null;
        }

        private static int EngineerCountR041(List<Pawn> pawns,Faction faction)
        {return pawns.FindAll(p=>QualifiedPodEngineer(p,faction)).Count;}

        private static void PreparePodRosterR041(RHFOperation op,RHFStrikeParty party,List<Pawn> pawns)
        {
            if(!party.Drop || !op.TryPod || party.Role!=(int)RHFStrikeRole.Rescue)return;
            int desired=pawns.Count>=7?3:2;
            var eligible=pawns.FindAll(p=>QualifiedPodEngineer(p,party.Faction) &&
                (!p.IsWorldPawn() && !p.Spawned || p.skills.GetSkill(SkillDefOf.Construction).Level>=10));
            List<PawnKindDef> kinds=CombatKinds(party.Faction);
            float spent=0;
            foreach(Pawn p in pawns)if(p!=null && p.Faction==party.Faction)spent+=Mathf.Max(0f,p.kindDef?.combatPower??0f);
            float unused=Mathf.Max(0f,party.Points-party.SupplyBudget-party.AnimalBudgetS42-
                party.LoadoutBudgetS42-party.PodCostR060-spent);
            for(int trial=0;eligible.Count<desired && trial<18 && kinds.Count>0;trial++)
            {
                PawnKindDef kind=kinds[trial%kinds.Count];
                if(kind.combatPower>unused)continue;
                Pawn p=null;
                try
                {
                    p=PawnGenerator.GeneratePawn(kind,party.Faction);
                    if(!QualifiedPodEngineer(p,party.Faction) || p.Spawned || p.IsWorldPawn() ||
                       (!NJRForceCompositionS42.LowTech(party.Faction) && !NJRRescueFirebreakR034.DirectGun(p)))
                    {
                        if(p!=null && !p.Spawned && !p.IsWorldPawn())Find.WorldPawns.PassToWorld(p);
                        continue;
                    }
                    pawns.Add(p);eligible.Add(p);
                    unused=Mathf.Max(0f,unused-kind.combatPower);
                    Log.Message("[NJR][R059] construction specialist "+p.LabelShortCap+" paid="+kind.combatPower.ToString("F0"));
                }
                catch(Exception ex)
                {
                    if(p!=null && !p.Spawned && !p.IsWorldPawn() && !pawns.Contains(p))Find.WorldPawns.PassToWorld(p);
                    Log.Message("[NJR][R041] engineer candidate unavailable: "+ex.Message);
                }
            }
            eligible.Sort((a,b)=>b.skills.GetSkill(SkillDefOf.Construction).Level.CompareTo(a.skills.GetSkill(SkillDefOf.Construction).Level));
            int selected=Math.Min(desired,eligible.Count),trained=0;
            // Explicit pre-landing specialization, equivalent in principle to
            // vanilla siege builders. Never increase skills mid-operation.
            for(int i=0;i<selected;i++)
            {
                Pawn p=eligible[i];
                if(RHFMod.Settings?.RoleEquipment!=true && !p.IsWorldPawn() && !p.Spawned)
                    p.skills.GetSkill(SkillDefOf.Construction).EnsureMinLevelWithMargin(10);
                if(p.skills.GetSkill(SkillDefOf.Construction).Level>=10)trained++;
                Log.Message("[NJR][R041] pod engineer "+p.LabelShortCap+" Construction="+p.skills.GetSkill(SkillDefOf.Construction).Level);
            }
            Log.Message("[NJR][R041] specialist roster="+trained+"/"+desired);
        }

        private static bool MediumRangeSupport(Pawn p)
        {
            return !NJRGroundKitR073.LauncherR085(p?.equipment?.Primary?.def) && NJRGroundKitR073.CombatPrimaryR079(p?.equipment?.Primary?.def,true) && RHFCombatPlannerV125.WeaponRange(p)>=32f;
        }

        // Ground rescue: retain at least one non-shooter for breaching where
        // present, but aim for 75% native direct-fire weapons. Generate native
        // candidates (including CE ammo) before arrival, never rearm by hand.
        // Replace only non-ranged slots, within the already committed budget.
        private static void BalanceGroundRescue(RHFOperation op,RHFStrikeParty party,List<Pawn> pawns)
        {
            if(party.Role!=(int)RHFStrikeRole.Rescue ||
               NJRForceCompositionS42.LowTech(party.Faction) ||
               RHFMod.Settings?.RoleEquipment!=true)return;
            int humans=0, guns=0, support=0;
            float spent=0f;
            foreach(Pawn pawn in pawns)
                if(pawn!=null && pawn.Faction==party.Faction)
                {
                    spent+=Mathf.Max(0f,pawn.kindDef?.combatPower??0f);
                    if(pawn.RaceProps?.Humanlike!=true)continue;
                    humans++;
                    if(NJRGroundKitR073.CombatPrimaryR079(pawn.equipment?.Primary?.def,!party.Drop))
                    {guns++;if(MediumRangeSupport(pawn))support++;}
                }
            int desired=Math.Min(humans,Math.Max(0,(humans*3+3)/4));
            int desiredSupport=party.Drop?0:Math.Max(0,(desired*3+3)/4);
            float remaining=Mathf.Max(0f,party.Points-party.SupplyBudget-party.AnimalBudgetS42-
                party.LoadoutBudgetS42-spent-party.PodCostR060);
            List<PawnKindDef> kinds=CombatKinds(party.Faction);
            int attempts=0;
            // First secure the headcount, THEN upgrade short-range shooters where
            // the faction's native combat kinds and existing budget permit it.
            for(int pass=0;pass<2 && attempts<24;pass++)
            for(int i=0;i<pawns.Count && (pass==0?guns<desired:support<desiredSupport) && attempts<24;i++)
            {
                Pawn original=pawns[i];
                if(original?.RaceProps?.Humanlike!=true || original.Faction!=party.Faction ||
                   original.Spawned || original.IsWorldPawn())continue;
                bool oldGun=NJRGroundKitR073.CombatPrimaryR079(original.equipment?.Primary?.def,!party.Drop);
                if(pass==0 && oldGun || pass==1 && (!oldGun || MediumRangeSupport(original)))continue;
                // Keep actual rescue targets and explicitly recorded family/rescuer
                // identities intact; do not replace an existing world pawn.
                if(op.Targets!=null && op.Targets.Contains(original))continue;
                float cap=original.kindDef?.combatPower??0f;
                var affordable=new List<PawnKindDef>();
                foreach(PawnKindDef kind in kinds)if(kind.combatPower<=cap+remaining)affordable.Add(kind);
                if(affordable.Count==0)continue;
                for(int trial=0;trial<6 && attempts<24;trial++)
                {
                    attempts++;
                    Pawn candidate=null;
                    try
                    {
                        candidate=PawnGenerator.GeneratePawn(affordable[(attempts-1)%affordable.Count],party.Faction);
                        if(candidate==null || candidate.Spawned || candidate.IsWorldPawn())continue;
                        if(!NJRGroundKitR073.CombatPrimaryR079(candidate.equipment?.Primary?.def,!party.Drop))
                        {Find.WorldPawns.PassToWorld(candidate);continue;}
                        // A drop roster must retain at least one real construction-capable soldier.
                        if(party.Drop && op.TryPod && QualifiedPodEngineer(original,party.Faction) &&
                           !QualifiedPodEngineer(candidate,party.Faction) &&
                           EngineerCountR041(pawns,party.Faction)<=Math.Min(2,humans))
                        {Find.WorldPawns.PassToWorld(candidate);continue;}
                        bool longGun=MediumRangeSupport(candidate);
                        if(pass==1 && !longGun){Find.WorldPawns.PassToWorld(candidate);continue;}
                        // Keep the discarded roster member in the world, not dead.
                        Find.WorldPawns.PassToWorld(original,PawnDiscardDecideMode.KeepForever);
                        remaining=Mathf.Max(0f,remaining+cap-candidate.kindDef.combatPower);
                        pawns[i]=candidate;if(!oldGun)guns++;if(longGun)support++;break;
                    }
                    catch(Exception ex)
                    {
                        if(candidate!=null && !candidate.Spawned && !candidate.IsWorldPawn() && !pawns.Contains(candidate))
                            Find.WorldPawns.PassToWorld(candidate);
                        Log.Message("[NJR][R035][Roster] native candidate unavailable: "+ex.Message);
                        break;
                    }
                }
            }
            Log.Message("[NJR][R035][Roster] direct fire="+guns+"/"+humans+" target="+desired+" range32="+support+"/"+desiredSupport+" attempts="+attempts);
        }

        // The mission owns the allocated roster budget. Native generation may
        // leave points unused (especially the center-drop arrival multiplier).
        // Complete the actual pre-arrival list, not a second raid or a tick job.
        private static PawnKindDef SpendKindR070(RHFStrikeParty party,List<PawnKindDef> kinds,float remaining)
        {
            if(NJRForceCompositionS42.LowTech(party.Faction))return kinds[0];
            float target=remaining;
            for(int i=kinds.Count-1;i>=0;i--)
                if(kinds[i].combatPower<=remaining && kinds[i].combatPower<=target)return kinds[i];
            return kinds[0];
        }
        // At high tech and high strength, concentrate several cheap freshly
        // generated slots into a better faction-native kind. Never touch world
        // pawns, target identities, animals or the paid minimum assault core.
        private static void ConcentrateRosterR070(RHFOperation op,RHFStrikeParty party,List<Pawn> pawns)
        {
            if(NJRForceCompositionS42.LowTech(party.Faction))return;
            var kinds=CombatKinds(party.Faction);if(kinds.Count<2)return;
            float budget=Math.Max(0f,party.Points-party.SupplyBudget-party.AnimalBudgetS42-party.LoadoutBudgetS42-party.PodCostR060);
            float spent=0f;int humans=0;
            foreach(Pawn p in pawns)if(p?.Faction==party.Faction)
            {spent+=Math.Max(0f,p.kindDef?.combatPower??0f);if(p.RaceProps?.Humanlike==true)humans++;}
            if(spent>budget+.01f)return;
            var cheap=pawns.FindAll(p=>p?.Faction==party.Faction && p.RaceProps?.Humanlike==true &&
                !p.Spawned && !p.IsWorldPawn() && !(op.Targets?.Contains(p)??false));
            cheap.Sort((a,b)=>a.kindDef.combatPower.CompareTo(b.kindDef.combatPower));
            int floor=Math.Max(RequiredMembers(party),party.Drop?5:3);
            int converted=0;
            for(int i=0;i+1<cheap.Count && humans>floor;i+=2)
            {
                Pawn a=cheap[i],b=cheap[i+1];float old=a.kindDef.combatPower+b.kindDef.combatPower;
                PawnKindDef elite=SpendKindR070(party,kinds,old+budget-spent);
                if(elite.combatPower<old*.8f || elite.combatPower<=Math.Max(a.kindDef.combatPower,b.kindDef.combatPower)*1.3f ||
                   elite.combatPower>old+budget-spent)continue;
                Pawn next=null;
                try
                {
                    next=PawnGenerator.GeneratePawn(elite,party.Faction);
                    if(next==null || next.Spawned || next.IsWorldPawn() || next.Faction!=party.Faction || next.RaceProps?.Humanlike!=true ||
                       (party.Role==(int)RHFStrikeRole.Rescue && (NJRRescueFirebreakR034.DirectGun(a) || NJRRescueFirebreakR034.DirectGun(b)) && !NJRRescueFirebreakR034.DirectGun(next)))
                    {if(next!=null && !next.Spawned && !next.IsWorldPawn())Find.WorldPawns.PassToWorld(next);continue;}
                    if(party.Drop && op.TryPod && !QualifiedPodEngineer(next,party.Faction) &&
                       EngineerCountR041(pawns,party.Faction)-(QualifiedPodEngineer(a,party.Faction)?1:0)-(QualifiedPodEngineer(b,party.Faction)?1:0)<2)
                    {Find.WorldPawns.PassToWorld(next);continue;}
                    pawns.Remove(a);pawns.Remove(b);pawns.Add(next);humans--;spent+=elite.combatPower-old;converted++;
                    Find.WorldPawns.PassToWorld(a);Find.WorldPawns.PassToWorld(b);
                }
                catch(Exception ex){Log.Warning("[NJR][R070][Elite] "+ex.Message);break;}
            }
            Log.Message("[NJR][R070][Elite] conversions="+converted+" humans="+humans+" spent="+spent.ToString("F1"));
        }
        private static void SpendRosterR064(RHFStrikeParty party,List<Pawn> pawns)
        {
            List<PawnKindDef> kinds=CombatKinds(party.Faction);
            if(kinds.Count==0)return;
            float budget=Mathf.Max(0f,party.Points-party.SupplyBudget-party.AnimalBudgetS42-
                party.LoadoutBudgetS42-party.PodCostR060);
            float spent=0f;
            foreach(Pawn pawn in pawns)
                if(pawn?.Faction==party.Faction)spent+=Mathf.Max(0f,pawn.kindDef?.combatPower??0f);
            int added=0;
            float cheapest=kinds[0].combatPower;
            if(float.IsNaN(cheapest) || float.IsInfinity(cheapest) || cheapest<=0f)return;
            string stop="no affordable native combat kind";
            // Every successful iteration consumes positive combatPower. No
            // five-pawn cap; no loop retry on failed generation or invalid kind.
            while(budget-spent>=cheapest)
            {
                Pawn soldier=null;
                try
                {
                    soldier=PawnGenerator.GeneratePawn(SpendKindR070(party,kinds,budget-spent),party.Faction);
                    float cost=soldier?.kindDef?.combatPower??0f;
                    if(soldier==null || soldier.Faction!=party.Faction || soldier.RaceProps?.Humanlike!=true ||
                       soldier.Spawned || soldier.IsWorldPawn() || pawns.Contains(soldier) ||
                       cost<=0f || float.IsNaN(cost) || float.IsInfinity(cost) || cost>budget-spent)
                    {
                        if(soldier!=null && !soldier.Spawned && !soldier.IsWorldPawn() && !pawns.Contains(soldier))
                            Find.WorldPawns.PassToWorld(soldier);
                        stop="native candidate invalid or unaffordable";break;
                    }
                    pawns.Add(soldier);spent+=cost;added++;
                }
                catch(Exception e)
                {
                    if(soldier!=null && !soldier.Spawned && !soldier.IsWorldPawn() && !pawns.Contains(soldier))
                        Find.WorldPawns.PassToWorld(soldier);
                    stop="generation refused: "+e.Message;break;
                }
            }
            if(spent>budget+0.01f)stop="native roster already exceeded allocation; no supplement";
            Log.Message("[NJR][R064][RosterSpend] faction="+party.Faction.Name+
                " budget="+budget.ToString("F2")+" spent="+spent.ToString("F2")+
                " remaining="+(budget-spent).ToString("F2")+" cheapest="+cheapest.ToString("F2")+
                " added="+added+" count="+pawns.Count+" stop="+stop);
        }

        // Called at the native Arrive(List<Pawn>, IncidentParms) boundary,
        // AFTER the native PawnGroupMaker made its choices and BEFORE either
        // spawning or native MakeLords. This is the authoritative roster gate:
        // it works for regular walk-in rescue and VIP center-drop capsules.
        internal static void CompleteGeneratedRoster(RHFOperation op,
            RHFStrikeParty party,List<Pawn> pawns)
        {
            if(op==null || party?.Faction==null || pawns==null || !party.Attempted ||
               op.Parties==null || !op.Parties.Contains(party))return;
            int minimum=RequiredMembers(party);
            if(minimum==0)return;
            int humans=0;
            float nativeSpent=0f;
            foreach(Pawn pawn in pawns)
            {
                if(pawn==null || pawn.Faction!=party.Faction)continue;
                nativeSpent+=Mathf.Max(0f,pawn.kindDef?.combatPower ?? 0f);
                if(pawn.RaceProps?.Humanlike==true)humans++;
            }
            bool requiresEngineer=party.Drop && op.TryPod &&
                party.Role==(int)RHFStrikeRole.Rescue;
            bool hasEngineer=false;
            if(requiresEngineer)
                foreach(Pawn pawn in pawns)
                    if(QualifiedPodEngineer(pawn,party.Faction))
                    {hasEngineer=true;break;}
            if(humans>=minimum && (!requiresEngineer || hasEngineer))
            {
                SpendRosterR064(party,pawns);
                ConcentrateRosterR070(op,party,pawns);
                BalanceGroundRescue(op,party,pawns);PreparePodRosterR041(op,party,pawns);return;
            }
            List<PawnKindDef> kinds=CombatKinds(party.Faction);
            if(kinds.Count==0)
            {
                Log.Error("[NJR][ForceR017] No native Combat PawnKind for "+
                    party.Faction.Name+"; generated only "+humans+"/"+minimum);
                return;
            }
            float humanBudget=Mathf.Max(0f,party.Points-party.SupplyBudget-
                party.AnimalBudgetS42-party.LoadoutBudgetS42-
                party.PodCostR060);
            if(party.Role==(int)RHFStrikeRole.Rescue && humans<minimum)
            {
                float cheap=kinds[0].combatPower;
                // Make room for the missing ordinary fighters rather than add points.
                for(int i=pawns.Count-1;i>=0 && nativeSpent+(minimum-humans)*cheap>humanBudget;i--)
                {
                    Pawn original=pawns[i];
                    if(original?.RaceProps?.Humanlike!=true || original.Faction!=party.Faction ||
                       original.Spawned || original.IsWorldPawn() || original.kindDef.combatPower<=cheap)continue;
                    Pawn replacement=null;
                    try
                    {
                        replacement=PawnGenerator.GeneratePawn(kinds[0],party.Faction);
                        if(replacement==null || replacement.Spawned || replacement.IsWorldPawn())continue;
                        nativeSpent+=cheap-original.kindDef.combatPower;
                        pawns[i]=replacement;
                        Find.WorldPawns.PassToWorld(original,PawnDiscardDecideMode.KeepForever);
                    }
                    catch(Exception ex)
                    {
                        if(replacement!=null && !replacement.Spawned && !replacement.IsWorldPawn() && !pawns.Contains(replacement))
                            Find.WorldPawns.PassToWorld(replacement);
                        Log.Warning("[NJR][R060] Affordable roster replacement failed: "+ex.Message);
                    }
                }
                if(requiresEngineer)
                {
                    hasEngineer=false;
                    foreach(Pawn pawn in pawns)
                        if(QualifiedPodEngineer(pawn,party.Faction)){hasEngineer=true;break;}
                }
            }
            float unused=Mathf.Max(0f,humanBudget-nativeSpent);
            int added=0;
            while(humans<minimum)
            {
                PawnKindDef kind=kinds[0];
                float cost=kind.combatPower;
                if(cost>unused)break;
                Pawn soldier=null;
                try
                {
                    soldier=PawnGenerator.GeneratePawn(kind,party.Faction);
                    if(soldier==null)break;
                    pawns.Add(soldier);
                    unused=Mathf.Max(0f,unused-cost);
                    added++;humans++;
                }
                catch(Exception e)
                {
                    Log.Error("[NJR][ForceR017] Pawn generation refused: "+e);
                    if(soldier!=null && !soldier.Spawned && !pawns.Contains(soldier))
                        soldier.Destroy(DestroyMode.Vanish);
                    break;
                }
            }
            // R019: five armed soldiers are not an air rescue team if none
            // can perform Construction. Add ONE qualified native combatant
            // before the real drop pods are instantiated; never conjure an
            // engineer at the prison later. All extra strength is paid.
            if(requiresEngineer && !hasEngineer)
            {
                int attempts=0;
                foreach(PawnKindDef kind in kinds)
                {
                    int trialsForKind=0;
                    while(attempts<8 && trialsForKind<3 && !hasEngineer)
                    {
                        attempts++;trialsForKind++;
                        Pawn candidate=null;
                        try
                        {
                            candidate=PawnGenerator.GeneratePawn(kind,party.Faction);
                            if(!QualifiedPodEngineer(candidate,party.Faction))
                            {candidate?.Destroy(DestroyMode.Vanish);continue;}
                            if(kind.combatPower>unused)
                            {candidate.Destroy(DestroyMode.Vanish);break;}
                            pawns.Add(candidate);
                            unused=Mathf.Max(0f,unused-kind.combatPower);
                            hasEngineer=true;
                            Log.Message("[NJR][AirR019] Real pod engineer "+
                                candidate.LabelShortCap+" included in landing; paid "+
                                kind.combatPower.ToString("F0"));
                        }
                        catch(Exception e)
                        {
                            if(candidate!=null && !candidate.Spawned &&
                               !pawns.Contains(candidate))candidate.Destroy(DestroyMode.Vanish);
                            Log.Warning("[NJR][AirR019] Engineer generation: "+e.Message);
                            break;
                        }
                    }
                    if(hasEngineer || attempts>=8)break;
                }
                if(!hasEngineer)
                    Log.Error("[NJR][AirR019] No qualified Construction pawn "+
                        "for funded VIP drop. Air extraction may fall back; "+
                        "check faction's native PawnKind labor tags.");
            }
            SpendRosterR064(party,pawns);
            ConcentrateRosterR070(op,party,pawns);
            BalanceGroundRescue(op,party,pawns);
            PreparePodRosterR041(op,party,pawns);
            humans=pawns.FindAll(p=>p?.Faction==party.Faction && p.RaceProps?.Humanlike==true).Count;
            Log.Message("[NJR][ForceR017] Native list before arrival: "+
                party.Faction.Name+", required="+minimum+", actual="+humans+
                ", native supplements="+added+", point commitment="+
                party.Points.ToString("F0"));
            if(humans<minimum)
                Log.Warning("[NJR][ForceR017] Combat maker cannot fund "+
                    "a complete wing under allocated points: "+humans+"/"+minimum);
        }

        // A vanilla Combat PawnGroupMaker may spend an entire budget on one
        // elite, even when the budget was sized for several ordinary fighters.
        // Supplement ONLY actual ground rescuers, in the existing native lord,
        // using that faction's own combat pawn kinds and a real, logged budget.
        // Never materialize a soldier beside a delayed incoming drop pod.
        internal static void CompleteGroundRescue(RHFOperation op,
            RHFStrikeParty party,Map map,IntVec3 spawnCenter)
        {
            if(op==null || party==null || map==null || party.Drop ||
               party.Role!=(int)RHFStrikeRole.Rescue || !party.Succeeded ||
               party.Members>=RequiredMembers(party))return;
            List<PawnKindDef> candidates=CombatKinds(party.Faction);
            if(candidates.Count==0)
            {
                Log.Error("[NJR][ForceR017] Cannot complete rescue wing: faction "+
                    party.Faction.Name+" has no humanlike combat PawnGroupMaker options.");
                return;
            }
            Pawn leader=null;
            foreach(Pawn soldier in op.Squad)
                if(soldier?.Spawned==true && !soldier.Dead &&
                   soldier.Faction==party.Faction && soldier.Map==map &&
                   soldier.GetLord()!=null) {leader=soldier;break;}
            Lord nativeLord=leader?.GetLord();
            if(nativeLord==null || nativeLord.faction!=party.Faction)
            {
                Log.Warning("[NJR][ForceR017] Native rescue Lord not ready; "+
                    "cannot attach reinforcing soldiers without splitting AI authority.");
                return;
            }
            List<IntVec3> cells=RHFRescueGroundEntryS41.DeploymentCells(map,spawnCenter);
            int placed=0;
            float originalHumanBudget=Mathf.Max(0f,party.Points-
                party.SupplyBudget-party.AnimalBudgetS42-party.LoadoutBudgetS42-party.PodCostR060);
            float nativeSpent=0f;
            foreach(Pawn member in op.Squad)
                if(member?.Faction==party.Faction && member.Spawned &&
                   member.Map==map && member.kindDef!=null)
                    nativeSpent+=Mathf.Max(0f,member.kindDef.combatPower);
            // A finite, real budget; native spending is reconciled first.
            float spare=Mathf.Max(0f,originalHumanBudget-nativeSpent);
            for(int index=0;index<cells.Count &&
                party.Members<RequiredMembers(party);index++)
            {
                IntVec3 cell=cells[index];
                if(cell.GetFirstPawn(map)!=null || cell.GetEdifice(map)!=null)continue;
                PawnKindDef kind=candidates[0];
                float cost=kind.combatPower;
                if(cost>spare)break;
                Pawn created=null;
                try
                {
                    created=PawnGenerator.GeneratePawn(kind,party.Faction);
                    if(created==null)continue;
                    NJRCombatGenerationR070.MarkSupplement(op,party,created);
                    GenSpawn.Spawn(created,cell,map);
                    nativeLord.AddPawn(created);
                    if(!op.Squad.Contains(created))
                    {
                        op.Squad.Add(created);
                        party.Members++;
                        RHFTactical.Register(op,party,created);
                    }
                    spare-=cost;
                    placed++;
                }
                catch(Exception e)
                {
                    Log.Error("[NJR][ForceR017] Real rescue reinforcement failed: "+e);
                    if(created!=null && created.Spawned &&
                       !op.Squad.Contains(created))created.Destroy(DestroyMode.Vanish);
                    break;
                }
            }
            Log.Message("[NJR][ForceR017] Rescue roster "+party.Faction.Name+
                ": actual="+party.Members+", required="+RequiredMembers(party)+
                ", reinforcement="+placed+", committed points="+
                party.Points.ToString("F0")+", spawn="+spawnCenter);
            if(party.Members<RequiredMembers(party))
                Log.Warning("[NJR][ForceR017] UNDERSTRENGTH rescue wing: "+
                    party.Members+"/"+RequiredMembers(party)+
                    ". Inspect RimWorld faction/lord/spawn diagnostics.");
        }
        internal static void AuditArrival(RHFStrikeParty party,List<Pawn> pawns,IncidentParms parms)
        {
            if(party?.Faction==null || pawns==null || parms==null)return;
            float cost=0f;int count=0;
            var kinds=new Dictionary<string,int>();
            foreach(Pawn pawn in pawns)
            {
                if(pawn?.Faction!=party.Faction)continue;
                count++;
                cost+=Mathf.Max(0f,pawn.kindDef?.combatPower??0f);
                string key=pawn.kindDef?.defName??"unknown";
                kinds.TryGetValue(key,out int n);kinds[key]=n+1;
            }
            var names=new List<string>();
            foreach(var k in kinds)names.Add(k.Key+":"+k.Value);
            float humanBudget=party.Points-party.PodCostR060-party.SupplyBudget-
                party.AnimalBudgetS42-party.LoadoutBudgetS42;
            Log.Message("[NJR][R061][Arrival] faction="+party.Faction.Name+
                " mode="+parms.raidArrivalMode?.defName+" strategy="+parms.raidStrategy?.defName+
                " gross="+party.Points.ToString("F1")+" rosterBudget="+humanBudget.ToString("F1")+
                " enginePoints="+parms.points.ToString("F1")+" generatedCost="+cost.ToString("F1")+
                " count="+count+" kinds="+string.Join(",",names));
        }

    }

    // The native incident owns the very same List<Pawn> used for pod arrival,
    // the raid letter AND the Lord. Adding soldiers before Arrive makes them
    // arrive in REAL capsules and join the normal operation, not materialize.
    [HarmonyPatch(typeof(PawnsArrivalModeWorker_CenterDrop),
        nameof(PawnsArrivalModeWorker_CenterDrop.Arrive))]
    internal static class NJRCenterDropRosterPatchR017
    {
        [HarmonyPrefix]
        private static void Prefix(List<Pawn> pawns,IncidentParms parms)
        {
            if(parms?.target is not Map map ||
               parms.raidArrivalMode!=PawnsArrivalModeDefOf.CenterDrop)return;
            RHFOperation operation=RHFMissionIntegrityV130.ActiveRaidLetterOperation;
            RHFStrikeParty party=RHFOperationController.ActiveRaidParty(map,operation);
            NJRForceStrengthR017.CompleteGeneratedRoster(operation,party,pawns);
            NJRCombatGenerationR070.Prepare(operation,party,pawns);
            if(operation!=null && party?.Drop==true && party.Role==(int)RHFStrikeRole.Rescue && pawns!=null)
                foreach(Pawn p in pawns)if(p?.Faction==party.Faction && p.RaceProps?.Humanlike==true && !operation.PendingDropR073.Contains(p))operation.PendingDropR073.Add(p);
            NJRForceStrengthR017.AuditArrival(party,pawns,parms);
        }
    }
}
