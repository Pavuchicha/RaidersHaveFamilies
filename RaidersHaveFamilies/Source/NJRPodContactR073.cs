// R073: local landing-zone emergency. Only a live fortified rescue can enter
// this state; no background work for vanilla raids or unrelated rooms.
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RimWorld;
using Verse;
using Verse.AI;

namespace RaidersHaveFamilies
{
    internal static class NJRPodContactR073
    {
        private sealed class State
        {
            internal readonly List<Thing> Targets=new List<Thing>();
            internal readonly HashSet<Room> Rooms=new HashSet<Room>();
            internal bool Fighting;
            internal int LastScan=-100;
            internal int LastPlan=-100;
            internal int LastCombatWake=-100;
        }
        private static readonly ConditionalWeakTable<RHFOperation,State> States=new ConditionalWeakTable<RHFOperation,State>();
        internal static bool Eligible(RHFOperation op)=>op!=null && op.Deployed && !op.Finished && op.TryPod && op.FortifyPrison && !op.PodLaunchCompleted && (op.Phase==0 || op.Phase==1 || op.Phase==3);
        private static bool Active(Pawn p,Map map)=>p!=null && p.Spawned && p.Map==map && !p.Dead && !p.Downed && !p.InMentalState;
        private static bool Valid(Thing t,Map map)=>t!=null && t.Spawned && t.Map==map && !t.Destroyed && t.Faction==Faction.OfPlayer &&
            (t is Pawn p ? !p.Dead && !p.Downed && !p.IsPrisonerOfColony : t is Building b && RHFCombatPlannerV125.IsTurret(b));
        private static bool InZone(State state,Thing t,Map map,IntVec3 center)
        {
            if(!Valid(t,map) || (t.Position-center).LengthHorizontalSquared>484)return false;
            Room room=t.Position.GetRoom(map);
            return room!=null && state.Rooms.Contains(room);
        }
        // No roof requirement: drop pods may remove the roof of a real room.
        // A door cell or an enormous outdoor region is not an indoor room.
        private static void AddRoom(State state,Map map,IntVec3 cell)
        {
            if(!cell.IsValid || !cell.InBounds(map) || cell.GetEdifice(map) is Building_Door)return;
            Room room=cell.GetRoom(map);
            if(room!=null && !room.TouchesMapEdge)state.Rooms.Add(room);
        }
        internal static void Invalidate(RHFOperation op)
        {State state=States.GetValue(op,_=>new State());state.LastScan=-100;state.LastPlan=-100;}
        internal static bool TakePlanPulse(RHFOperation op,int now)
        {
            State state=States.GetValue(op,_=>new State());
            if(now-state.LastPlan<15)return false;
            state.LastPlan=now;return true;
        }
        internal static bool Fighting(RHFOperation op)=>Eligible(op) && States.TryGetValue(op,out State state) && state.Fighting;
        internal static bool Pulse(RHFOperation op,Map map,int now)
        {
            if(!Eligible(op) || op.Squad==null || op.Squad.Count==0)return false;
            State state=States.GetValue(op,_=>new State());
            if(now-state.LastScan<5)return state.Fighting;
            state.LastScan=now;state.Rooms.Clear();state.Targets.Clear();
            IntVec3 center=op.PodCell.IsValid?op.PodCell:op.PlannedDropR069;
            if(!center.IsValid)center=op.Vip?.Position??IntVec3.Invalid;
            if(!center.IsValid)return false;
            AddRoom(state,map,op.PlannedDropR069);AddRoom(state,map,op.PodCell);AddRoom(state,map,op.PodLauncherCell);
            for(int i=0;i<4;i++)AddRoom(state,map,RHFObjectiveRouteV128.CardinalR044(center,i));
            // All actual landing rooms in the local operation area, including
            // the separate prison room if a rescuer really enters it.
            foreach(Pawn p in op.Squad)
                if(Active(p,map) && (p.Position-center).LengthHorizontalSquared<=484)AddRoom(state,map,p.Position);
            foreach(Pawn p in map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer))
                if(op.Freed?.Contains(p)!=true && op.Targets?.Contains(p)!=true && InZone(state,p,map,center))state.Targets.Add(p);
            foreach(Building b in NJRContactIndexR067.For(map).Turrets)
                if(InZone(state,b,map,center))state.Targets.Add(b);
            bool fighting=state.Targets.Count>0;
            if(fighting!=state.Fighting)
            {
                state.Fighting=fighting;state.LastPlan=-100;
                if(op.BoardS41!=null)op.BoardS41.NextReplanTick=0;
                Log.Message("[NJR][R073][LandingContact] active="+fighting+" targets="+state.Targets.Count+" tick="+now);
                foreach(Pawn p in op.Squad)
                {
                    if(!Active(p,map) || op.Freed?.Contains(p)==true || p.carryTracker?.CarriedThing is Pawn || RHFCombatPlannerV125.IsCombatEmergencyJob(p))continue;
                    // Interrupt ON transition, not on each tick. Native job giver
                    // selects the combat job or resumes the unchanged physical frame.
                    if(p.jobs?.curJob!=null)p.jobs.EndCurrentJob(JobCondition.InterruptForced,false);
                }
            }
            if(fighting)
            {
                // Native checkOverrideOnExpire can retain the same idle job
                // indefinitely; explicitly wake stationary combatants on a
                // bounded pulse, including late arrivals. Keep real attacks.
                if(now-state.LastCombatWake>=60)
                {
                    state.LastCombatWake=now;
                    foreach(Pawn p in op.Squad)
                    {
                        if(!Active(p,map) || op.Freed?.Contains(p)==true || p.carryTracker?.CarriedThing is Pawn ||
                           RHFCombatPlannerV125.IsCombatEmergencyJob(p) || NJRRescueFirebreakR034.NativeSuppression(p)==true)continue;
                        Job j=p.jobs?.curJob;
                        if(j!=null && (j.def==JobDefOf.Wait || j.def==JobDefOf.Wait_Combat ||
                           j.def.defName=="Wait_MaintainPosture" && NJRRescueFirebreakR034.NativeSuppression(p)==false))
                            p.jobs.EndCurrentJob(JobCondition.InterruptForced,false);
                    }
                }
                // Late pods and new construction jobs may appear after the first
                // transition. Do not allow any such role to keep working in contact.
                foreach(Pawn p in op.Squad)
                {
                    if(!Active(p,map) || p.carryTracker?.CarriedThing is Pawn || RHFCombatPlannerV125.IsCombatEmergencyJob(p))continue;
                    string name=p.jobs?.curJob?.def?.defName;
                    if(RHFPodPlannerS41.ProjectJobNameR065(name) || name=="RHF_UnloadPodCargoS41" || name=="NJR_MoveSealCargoR044")
                        p.jobs.EndCurrentJob(JobCondition.InterruptForced,false);
                }
            }
            return fighting;
        }
        internal static Job CombatJob(Pawn pawn,RHFOperation op)
        {
            if(!Fighting(op) || pawn.WorkTagIsDisabled(WorkTags.Violent) || op.Freed?.Contains(pawn)==true || pawn.carryTracker?.CarriedThing is Pawn)return null;
            State s=States.GetValue(op,_=>new State());
            var ordered=new List<Thing>();
            foreach(Thing target in s.Targets)if(Valid(target,pawn.Map))ordered.Add(target);
            float range=RHFCombatPlannerV125.WeaponRange(pawn);
            ordered.Sort((a,b)=>Score(pawn,op,a,range).CompareTo(Score(pawn,op,b,range)));
            foreach(Thing t in ordered)
            {
                Job j=NJRCombatContactS44.EngageTargetR073(pawn,op,t,true,22);
                if(j!=null)return j;
            }
            // A gun without a safe shot is not a reason to stand still when
            // a hostile intruder is in melee reach. Native melee owns damage.
            foreach(Thing t in ordered)
                if((!(t is Pawn) || NJRRangedContactR081.Melee(pawn)) && pawn.CanReach(t,PathEndMode.Touch,Danger.Deadly))
                {Job j=JobMaker.MakeJob(JobDefOf.AttackMelee,t);j.expiryInterval=150;j.checkOverrideOnExpire=true;return j;}
            return null;
        }
        private static int Score(Pawn p,RHFOperation op,Thing t,float range)
        {
            int d=(p.Position-t.Position).LengthHorizontalSquared;
            bool shot=range>0f && d<=range*range && GenSight.LineOfSight(p.Position,t.Position,p.Map) && !RHFRescueFireDisciplineV136.UnsafeLine(op,p,t);
            return d+(shot?0:10000)+(t is Pawn?0:100);
        }
    }
}
