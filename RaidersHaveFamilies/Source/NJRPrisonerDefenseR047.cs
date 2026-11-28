using System.Collections.Generic;
using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace RaidersHaveFamilies
{
    // R050: share verified incoming prisoner attacks with the local rescue squad.
    [HarmonyPatch(typeof(Thing),"TakeDamage",new System.Type[]{typeof(DamageInfo)})]
    internal static class NJRPrisonerDefenseR047
    {
        private sealed class Contact
        {
            internal Pawn Attacker, Victim, Relief;
            internal int Tick;
            
            internal readonly List<Pawn> Responders=new List<Pawn>(2);
        }
        private sealed class DefenseState
        {
            internal readonly List<Contact> Active=new List<Contact>();
            internal readonly HashSet<Pawn> Assigned=new HashSet<Pawn>();
            internal int LastRefresh=-90,LastPulse=-30;
            internal bool Dirty;
        }
        private static readonly ConditionalWeakTable<RHFOperation,DefenseState> Contacts=new ConditionalWeakTable<RHFOperation,DefenseState>();
        private static bool ValidAttacker(RHFOperation op,Pawn attacker,Map map)
        {
            return op!=null && !op.Finished && op.Phase<=3 && op.Type==(int)RHFOperationType.Rescue &&
                attacker!=null && attacker.IsPrisonerOfColony && !attacker.Dead && !attacker.Downed &&
                attacker.Spawned && attacker.Map==map && op.Targets?.Contains(attacker)!=true &&
                op.Freed?.Contains(attacker)!=true && op.Squad?.Contains(attacker)!=true;
        }
        private static bool Eligible(RHFOperation op,Pawn pawn,Pawn attacker)
        {
            return pawn!=null && pawn.Spawned && !pawn.Dead && !pawn.Downed && !pawn.InMentalState && pawn.Map==attacker.Map &&
                op.Squad?.Contains(pawn)==true && op.Freed?.Contains(pawn)!=true &&
                !pawn.WorkTagIsDisabled(WorkTags.Violent) && !RHFCombatPlannerV125.IsCombatEmergencyJob(pawn) &&
                (pawn.Position-attacker.Position).LengthHorizontalSquared<=100;
        }
        private static bool BusyCritical(RHFOperation op,Pawn pawn)
        {
            RHFOrderS41 order=op.BoardS41?.For(pawn,false);
            if(pawn.carryTracker?.CarriedThing is Pawn passenger && op.Freed?.Contains(passenger)==true)return true;
            if(order?.Role==(int)RHFRoleS41.Escort && order.Objective is Pawn vip &&
               vip!=null && !vip.Dead && vip.MapHeld==pawn.Map && vip.Downed)return true;
            if(!op.FortifyPrison || (op.Phase!=3 && op.Phase!=1))return false;
            return pawn==op.BoardS41?.PodEngineerS41 ||
                order?.Role==(int)RHFRoleS41.Engineer || order?.Role==(int)RHFRoleS41.PodSupply ||
                RHFPodSupplyS41.HasCargo(op,pawn);
        }
        private static void Prefix(Thing __instance,DamageInfo __0)
        {
            if(!(__instance is Pawn victim) || !(__0.Instigator is Pawn attacker) ||
               !attacker.IsPrisonerOfColony || victim.Map==null || attacker.Map!=victim.Map ||
               __0.Amount<=0f)return;
            RHFOperation op=RHFRescuePlannerS41.MissionFor(victim.Map,victim);
            // A freed VIP may have no rescue Lord. Membership, not Lord identity,
            // is authoritative for the protected person.
            if(op==null)
            {
                var missions=RHFMissionIntegrityV130.Operations(victim.Map);
                if(missions!=null)foreach(RHFOperation candidate in missions)
                    if(candidate!=null && !candidate.Finished && candidate.Deployed &&
                       (candidate.Squad?.Contains(victim)==true || candidate.Freed?.Contains(victim)==true))
                    {op=candidate;break;}
            }
            if(!ValidAttacker(op,attacker,victim.Map) ||
               (op.Squad?.Contains(victim)!=true && op.Freed?.Contains(victim)!=true))return;
            int now=Find.TickManager.TicksGame;
            DefenseState state=Contacts.GetValue(op,_=>new DefenseState());
            Contact c=state.Active.Find(x=>x.Attacker==attacker);
            bool fresh=c==null;
            if(fresh){c=new Contact{Attacker=attacker};state.Active.Add(c);}
            if(fresh || c.Victim!=victim || now-c.Tick>360)state.Dirty=true;
            c.Victim=victim;c.Tick=now;
            // No reachability search inside TakeDamage. The strategic pulse
            // allocates responders across all verified, still live contacts.
            if(fresh)Log.Message("[NJR][R067][PrisonerDefense] incoming="+attacker.LabelShortCap+" victim="+victim.LabelShortCap);
        }
        private static void RefreshAll(RHFOperation op,DefenseState state,int now)
        {
            state.Active.RemoveAll(c=>now-c.Tick>360 || !ValidAttacker(op,c.Attacker,c.Attacker?.Map));
            state.Assigned.Clear();
            // First reserve a victim's own self-defence, before assigning any
            // helpers. No pawn can receive two competing contact orders.
            foreach(Contact c in state.Active)
            {
                c.Responders.Clear();c.Relief=null;
                Pawn victim=c.Victim;
                if(Eligible(op,victim,c.Attacker) && !state.Assigned.Contains(victim) &&
                   victim.CanReach(c.Attacker,PathEndMode.Touch,Danger.Deadly))
                {c.Responders.Add(victim);state.Assigned.Add(victim);}
            }
            // Round one assigns a responder to every still unanswered attack;
            // round two supplies extra assistance where capacity remains.
            for(int pass=0;pass<2;pass++)
                foreach(Contact c in state.Active)
                    if(c.Responders.Count==pass)RefreshRespondersR067(op,c,state.Assigned);
            state.LastRefresh=now;state.Dirty=false;
        }
        private static void RefreshRespondersR067(RHFOperation op,Contact c,HashSet<Pawn> assigned)
        {
            Pawn attacker=c.Attacker;
            if(!(c.Responders.Count<2) || op.Squad==null)return;
            Pawn best=null;int score=int.MaxValue;
            foreach(Pawn p in op.Squad)
            {
                if(!Eligible(op,p,attacker) || assigned.Contains(p) || BusyCritical(op,p))continue;
                int distance=(p.Position-attacker.Position).LengthHorizontalSquared;
                if(distance>=score || !p.CanReach(attacker,PathEndMode.Touch,Danger.Deadly))continue;
                best=p;score=distance;
            }
            if(best==null && c.Relief==null && op.FortifyPrison && (op.Phase==1 || op.Phase==3))
            {
                foreach(Pawn p in op.Squad)
                {
                    if(!Eligible(op,p,attacker) || assigned.Contains(p) || p==op.BoardS41?.PodEngineerS41 ||
                       p.carryTracker?.CarriedThing!=null || op.BoardS41?.For(p,false)?.Role==(int)RHFRoleS41.Escort)continue;
                    int distance=(p.Position-attacker.Position).LengthHorizontalSquared;
                    if(distance>=score || !p.CanReach(attacker,PathEndMode.Touch,Danger.Deadly))continue;
                    best=p;score=distance;
                }
                c.Relief=best;
            }
            if(best!=null){c.Responders.Add(best);assigned.Add(best);}
        }
        internal static bool MayDefend(RHFOperation op,Pawn pawn,Pawn attacker)
        {
            if(pawn==null || !ValidAttacker(op,attacker,pawn.Map) || !Contacts.TryGetValue(op,out DefenseState state))return false;
            Contact c=state.Active.Find(x=>x.Attacker==attacker);
            return c!=null && Find.TickManager.TicksGame-c.Tick<=360 && c.Responders.Contains(pawn) &&
                Eligible(op,pawn,attacker) &&
                (pawn==c.Victim || !BusyCritical(op,pawn) ||
                 (pawn==c.Relief && pawn!=op.BoardS41?.PodEngineerS41 && pawn.carryTracker?.CarriedThing==null &&
                  op.BoardS41?.For(pawn,false)?.Role!=(int)RHFRoleS41.Escort));
        }
        internal static void Pulse(RHFOperation op,int now)
        {
            if(op==null || op.Finished || !Contacts.TryGetValue(op,out DefenseState state) || state.Active.Count==0)return;
            if(now-state.LastPulse<30)return;
            state.LastPulse=now;
            if(state.Dirty || now-state.LastRefresh>=90)RefreshAll(op,state,now);
            foreach(Contact c in state.Active)
                foreach(Pawn member in c.Responders)
                {
                    if(!MayDefend(op,member,c.Attacker) || member.jobs==null)continue;
                    if(member.CurJobDef==JobDefOf.AttackMelee && member.jobs.curJob.targetA.Thing==c.Attacker)continue;
                    if(member.jobs.curJob!=null)member.jobs.EndCurrentJob(JobCondition.InterruptForced);
                }
        }
        internal static Job Counter(RHFOperation op,Pawn pawn)
        {
            if(op==null || !Contacts.TryGetValue(op,out DefenseState state))return null;
            foreach(Contact c in state.Active)
                if(MayDefend(op,pawn,c.Attacker))
                {
                    Job job=JobMaker.MakeJob(JobDefOf.AttackMelee,c.Attacker);job.expiryInterval=90;job.checkOverrideOnExpire=true;return job;
                }
            return null;
        }
    }
}
