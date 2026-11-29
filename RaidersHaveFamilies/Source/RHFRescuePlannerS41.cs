// RHF S4.1-B: rescue strategy writes saveable role orders, never regular Pawn jobs.
// The only direct jobs in this class are one-shot native physical carry/ExitMap actions.
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace RaidersHaveFamilies
{
    internal static class RHFRescuePlannerS41
    {
        internal static bool Enabled => true;
        internal static bool ActiveForRoleS41(Pawn pawn,Map map) => Active(pawn,map);

        private const int PlanCadence = 90;
        private sealed class AssaultApproachR080
        {
            internal Map Map;
            internal Thing Barrier;
            internal IntVec3 Anchor;
            internal NJRRallyFieldR037 Field;
        }
        private static readonly ConditionalWeakTable<RHFOperation,AssaultApproachR080> AssaultApproachesR080=
            new ConditionalWeakTable<RHFOperation,AssaultApproachR080>();
        // Pursuit memory is map/operation-scoped, rebuilt after loading. It
        // detects PLAYER pawns genuinely moving closer to the exiting convoy;
        // a static colonist or turret does not force a permanent rearguard.
        private sealed class PursuitMemory
        {
            internal readonly Dictionary<int,IntVec3> Previous =
                new Dictionary<int,IntVec3>();
            // Relative movement requires BOTH snapshots. Comparing an old
            // enemy position with the new convoy position can label an enemy
            // as "catching up" even when the convoy is outrunning them.
            internal IntVec3 PreviousConvoy = IntVec3.Invalid;
        }
        private static readonly ConditionalWeakTable<RHFOperation,PursuitMemory>
            Pursuits = new ConditionalWeakTable<RHFOperation,PursuitMemory>();
        private sealed class BarrierEventCache
        {
            internal readonly Dictionary<int,int> Seen = new Dictionary<int,int>();
        }
        private static readonly ConditionalWeakTable<RHFOperation,BarrierEventCache>
            BarrierPulses = new ConditionalWeakTable<RHFOperation,BarrierEventCache>();
        private sealed class BreachProgressR031
        {
            internal Pawn Actor;
            internal Thing Target;
            internal IntVec3 Position;
            internal int HP, Changed;
            internal Thing NoSlotTargetR077;
            internal int NoSlotSinceR077, NoSlotDistanceR077;
            internal Dictionary<Pawn,int> Failed = new Dictionary<Pawn,int>();
            internal readonly Dictionary<Thing,Dictionary<Pawn,int>> Failures =
                new Dictionary<Thing,Dictionary<Pawn,int>>();
        }
        private static readonly ConditionalWeakTable<RHFOperation,BreachProgressR031> BreachProgress =
            new ConditionalWeakTable<RHFOperation,BreachProgressR031>();

        // Failure is scoped to the actual obstacle, not the nominal role.
        // Keep it visible to ALL subsequent selection paths, including R068.
        internal static bool BreachFailedR074(RHFOperation op,Pawn pawn,Thing obstacle,int now)
        {
            return pawn!=null && obstacle!=null && BreachProgress.TryGetValue(op,out var state) &&
                state.Failures.TryGetValue(obstacle,out var failures) && failures.TryGetValue(pawn,out int until) && until>now;
        }
        private static void ExcludeFailedR074(RHFOperation op,Thing obstacle,HashSet<Pawn> excluded,int now)
        {
            if(obstacle==null || !BreachProgress.TryGetValue(op,out var state) ||
               !state.Failures.TryGetValue(obstacle,out var failures))return;
            foreach(var entry in failures)if(entry.Value>now)excluded.Add(entry.Key);
        }
        private static bool CheckBreachProgressR031(RHFOperation op,Map map,
            RHFTacticalBoardS41 board,Thing obstacle,HashSet<Pawn> reserved,int now)
        {
            var state=BreachProgress.GetValue(op,_=>new BreachProgressR031());
            Pawn actor=board.Breacher;
            if(obstacle!=null && state.Target!=obstacle)
            {
                // Keep the per-barrier cooldown when the route changes, but
                // remove expired/destroyed targets instead of growing the cache.
                var stale=new List<Thing>();
                foreach(var pair in state.Failures)
                {
                    bool active=false;foreach(int until in pair.Value.Values)if(until>now){active=true;break;}
                    if(pair.Key.Destroyed || !active)stale.Add(pair.Key);
                }
                foreach(Thing old in stale)state.Failures.Remove(old);
                if(!state.Failures.TryGetValue(obstacle,out var table))
                {table=new Dictionary<Pawn,int>();state.Failures[obstacle]=table;}
                state.Failed=table;state.Target=obstacle;state.Actor=null;
            }
            if(!Active(actor,map) || obstacle==null)return false;
            RHFOrderS41 actual=board.For(actor,false);
            if(actual==null || actual.Role!=(int)RHFRoleS41.Breach || actual.Objective!=obstacle ||
               !actual.Cell.IsValid || actor.Position!=actual.Cell)
            {state.Actor=actor;state.Changed=now;state.Position=actor.Position;state.HP=obstacle.HitPoints;return false;}
            if(state.Actor!=actor || state.Position!=actor.Position || state.HP!=obstacle.HitPoints ||
               RHFCombatPlannerV125.IsCombatEmergencyJob(actor))
            {state.Actor=actor;state.Position=actor.Position;state.HP=obstacle.HitPoints;state.Changed=now;return false;}
            if(now-state.Changed<600)return false;
            // R074: a single-person assault wing is NOT the entire pool of
            // available replacements. Borrow an idle engineer if necessary.
            state.Failed[actor]=now+3600;
            var excluded=new HashSet<Pawn>(reserved);
            ExcludeFailedR074(op,obstacle,excluded,now);
            Pawn replacement=RHFCombatPlannerV125.SelectBreachOperator(op,map,obstacle,excluded);
            if(replacement==null)
                replacement=NJREarlyWingR053.BorrowReplacementR074(op,map,obstacle,reserved,actor,now);
            // Remove the old permit before ending the job, so a synchronous
            // ThinkTree evaluation cannot reacquire the failed attack.
            board.Assign(actor,RHFRoleS41.Hold,null,actor.Position,now);
            board.Breacher=replacement;
            Job running=actor.jobs?.curJob;
            if(running!=null && (running.targetA.Thing==obstacle || running.def==JobDefOf.Goto))
                actor.jobs.EndCurrentJob(JobCondition.InterruptForced,false);
            state.Actor=replacement;state.Position=replacement?.Position??IntVec3.Invalid;
            state.HP=obstacle.HitPoints;state.Changed=now;
            Log.Message("[NJR][R074][BreachWatch] no motion/damage; actor="+actor.LabelShortCap+
                " replacement="+(replacement?.LabelShortCap.ToString()??"NONE; reroute")+" target="+obstacle.Position+" hp="+obstacle.HitPoints+
                " job="+running?.def?.defName+" weapon="+actor.equipment?.Primary?.def?.defName+
                " shield="+NJRGroundKitR073.WearingShield(actor)+" slot="+actual.Cell);
            if(replacement!=null)return false;
            // No verified replacement: discard the failed corridor, rather
            // than resetting the timer and giving it to the same pawn again.
            RHFObjectiveRouteV128.RejectUnworkableBarrier(op,obstacle,now);
            board.Barrier=null;board.Breacher=null;board.NextReplanTick=0;
            board.Decision="R074 breach exhausted; searching another corridor";
            return true;
        }
        // R021: NO squad leader. The tactical board holds the shared objective
        // and at most one demolition permit; fighters retain personal combat AI.
        // The route solver accepts all available fighter positions as sources.

        internal static RHFOperation MissionFor(Map map, Pawn member)
        {
            if (map == null || member == null) return null;
            List<RHFOperation> operations = RHFMissionIntegrityV130.Operations(map);
            if (operations == null) return null;
            string lordKey=(member.GetLord()?.LordJob as RHFRescueLordJobV124)?.MissionKey;
            if(lordKey==null)return null;
            for (int i = 0; i < operations.Count; i++)
            {
                RHFOperation op = operations[i];
                if (op == null || op.Finished || !op.Deployed ||
                    op.Type != (int)RHFOperationType.Rescue ||
                    RHFRescueCommandV124.Key(op)!=lordKey) continue;
                if (op.Squad != null && op.Squad.Contains(member)) return op;
                if (op.Freed != null && op.Freed.Contains(member)) return op;
            }
            return null;
        }

        private static bool Active(Pawn p, Map map) => p != null && p.Spawned &&
            p.Map == map && !p.Dead && !p.Downed && !p.InMentalState &&
            p.jobs != null;

        private static Pawn CurrentCaptive(RHFOperation op, Map map)
        {
            if (op?.Targets == null) return null;
            if (Captive(op, op.Vip, map)) return op.Vip;
            for (int i = 0; i < op.Targets.Count; i++)
                if (Captive(op, op.Targets[i], map)) return op.Targets[i];
            return null;
        }

        private static bool Captive(RHFOperation op, Pawn p, Map map) =>
            p != null && p.Spawned && p.Map == map && !p.Dead &&
            (p.IsPrisonerOfColony || p.IsSlaveOfColony) &&
            (op.Freed == null || !op.Freed.Contains(p));

        private static bool InTouch(RHFOperation op, Pawn captive, Map map)
        {
            if(captive==null || op?.Squad==null)return false;
            for(int i=0;i<op.Squad.Count;i++)
            {
                Pawn rescuer=op.Squad[i];
                if(Active(rescuer,map) &&
                   (rescuer.Position-captive.Position).LengthHorizontalSquared<=5 &&
                   SameAccessibleRoom(rescuer,captive,map) &&
                   rescuer.CanReach(captive,PathEndMode.Touch,Danger.Deadly))return true;
            }
            return false;
        }

        // Physical contact is not equivalent to a pathfinder's Destroyable/Deadly
        // route through a still-closed hostile door. Both sides must be in the
        // same actual room; otherwise an unbreached cell is NOT liberated.
        private static bool SameAccessibleRoom(Pawn rescuer,Pawn captive,Map map)
        {
            if (rescuer?.Map!=map || captive?.Map!=map)return false;
            // Do not compare Room IDs. A physically open passage may separate
            // game Room records while remaining accessible to the soldier.
            // Room identity is NOT a physical-contact test: RimWorld can keep
            // separate Room objects on opposite sides of an OPEN DOOR.
            // At rescue-contact range, a real unobstructed sightline plus a
            // native walkable path is sufficient; a solid wall or shut door
            // blocks sight and can never free the hostage remotely.
            return GenSight.LineOfSight(rescuer.Position,captive.Position,map) &&
                rescuer.CanReach(captive,PathEndMode.Touch,Danger.Deadly);
        }

        internal static bool PhysicalContact(RHFOperation op, Pawn captive, Map map)
        {
            if (captive == null || !captive.Spawned || captive.Map != map ||
                op?.Squad == null) return false;
            for (int i = 0; i < op.Squad.Count; i++)
            {
                Pawn rescuer = op.Squad[i];
                if (!Active(rescuer, map) ||
                    (rescuer.Position-captive.Position).LengthHorizontalSquared>36)continue;
                if (SameAccessibleRoom(rescuer,captive,map) &&
                    rescuer.CanReach(captive,PathEndMode.Touch,Danger.Deadly))return true;
            }
            return false;
        }

        // Event-scoped adoption: not every released prisoner, only an operation's
        // named target physically reached by its own rescuers. Never grant success
        // to player-initiated releases on the far side of the map.
        internal static bool TryAdoptReleased(Pawn captive,RHFOperation preferred=null)
        {
            Map map = captive?.Map;
            // Vanilla GenGuest.PrisonerRelease may set Released=true while
            // keeping IsPrisonerOfColony until a later transition.
            bool vanillaReleased=captive?.guest?.Released==true;
            if (map == null || captive.Dead || captive.IsSlaveOfColony ||
                (captive.IsPrisonerOfColony && !vanillaReleased)) return false;
            RHFOperationController controller=map.GetComponent<RHFOperationController>();
            RHFOperation owner=controller?.FreedOwnerR028(captive);
            if(owner!=null)
            {
                if(preferred!=null && preferred!=owner)return false;
                // The owning release transaction will bind after faction/status changes.
                return true;
            }
            // The release hook must select a physically present expedition,
            // not the first earlier expedition listed for the same prisoner.
            RHFOperation op=preferred;
            if(op==null)
            {
                var active=RHFMissionIntegrityV130.Operations(map);
                if(active!=null)
                    foreach(RHFOperation candidate in active)
                        if(candidate!=null && !candidate.Finished && candidate.Deployed &&
                           candidate.Phase==1 && candidate.Type==(int)RHFOperationType.Rescue &&
                           candidate.Targets?.Contains(captive)==true && PhysicalContact(candidate,captive,map))
                        {op=candidate;break;}
            }
            if (op == null || !op.Deployed || op.Finished || op.Phase != 1 ||
                op.Targets == null || !op.Targets.Contains(captive) ||
                !PhysicalContact(op,captive,map))return false;
            if (op.Freed == null) op.Freed = new List<Pawn>();
            if(op.Freed.Contains(captive))
            {
                RHFRescueCommandV124.StabilizeFreed(op,captive);
                return true; // event hook re-entry; restore lord/duty if needed
            }
            op.Freed.Add(captive);
            if(op.FortifyPrison && captive==op.Vip && !op.PodPrisonAnchorR043.IsValid)
                op.PodPrisonAnchorR043=captive.Position;
            // Clear native Release-to-exit state only after real rescue contact.
            // The status hook can re-enter; Freed membership makes it idempotent.
            if(captive.IsPrisonerOfColony && vanillaReleased)
                captive.guest.SetGuestStatus(null);
            RHFHostageRecord record=Current.Game?.GetComponent<RHFGameLedger>()?.FindHostage(captive);
            if(captive.Faction==Faction.OfPlayer && record?.OriginalFaction!=null &&
               !record.OriginalFaction.IsPlayer)
                captive.SetFaction(record.OriginalFaction);
            EnsureEscort(op,captive,map);
            RHFRescueCommandV124.StabilizeFreed(op,captive);
            // A newly freed pawn must receive mission orders on this SAME tick.
            // Without this, the vanilla release/flee job can win before the
            // next 90/180-tick strategy update.
            op.BoardS41 ??= new RHFTacticalBoardS41();
            op.BoardS41.NextReplanTick=0;
            op.BoardS41.LastPlanTick=0;
            AssignFreedEscort(op,map,Find.TickManager.TicksGame,null);
            // GenGuest.PrisonerRelease can have already issued a vanilla
            // exitMapOnArrival Goto. One single corrective job is allowed here.
            Job job=captive.jobs?.curJob;
            if (job != null && job.exitMapOnArrival)
                captive.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.Wait,captive.Position));
            op.BoardS41.Decision="event rescue adoption: " + captive.LabelShortCap;
            op.BoardS41.LastProgressTick=Find.TickManager.TicksGame;
            op.LastProgressTick=Find.TickManager.TicksGame;
            return true;
        }

        internal static bool GuardExit(Pawn pawn)
        {
            Map map=pawn?.Map;
            if(map==null)return true;
            RHFOperation op=map.GetComponent<RHFOperationController>()?.FindRescueFor(pawn.ThingID);
            if(op==null || op.Finished || !op.Deployed || op.Phase<1)return true;
            if(op.Freed!=null && op.Freed.Contains(pawn))
                return RHFRescueCommandV124.PermitExit(pawn);
            // A named target physically reached by the rescue is protected even
            // when prisoner escape AI leaves IsPrisonerOfColony=true. No global
            // ban on remote vanilla prison breaks or player releases.
            if(op.Targets!=null && op.Targets.Contains(pawn) &&
               !pawn.IsSlaveOfColony && PhysicalContact(op,pawn,map))
            {
                if(!pawn.IsPrisonerOfColony || pawn.guest?.Released==true)
                    TryAdoptReleased(pawn);
                return false;
            }
            return true;
        }

        internal static RHFEscortLink EnsureEscort(RHFOperation op, Pawn captive, Map map)
        {
            if (op == null || captive == null || op.Squad == null) return null;
            if (op.Escorts == null) op.Escorts = new List<RHFEscortLink>();
            RHFEscortLink existing = null;
            foreach (RHFEscortLink link in op.Escorts)
                if (link?.Captive == captive) { existing=link; break; }
            // Never keep an escort who is already carrying ANOTHER VIP or
            // has been bound to another live captive in an old save.
            bool reserved=false;
            if(existing?.Escort!=null)
                foreach(RHFEscortLink link in op.Escorts)
                {
                    if(link==existing)break; // earliest valid allocation wins
                    if(link!=null && link.Escort==existing.Escort &&
                       link.Captive!=null && !link.Captive.Dead &&
                       link.Captive.MapHeld==map)
                    {reserved=true;break;}
                }
            if(Active(existing?.Escort,map) && !reserved &&
               existing.Escort.CanReach(captive,PathEndMode.ClosestTouch,Danger.Deadly) &&
               EscortCanReachWithdrawalR029(op,existing.Escort) &&
               (!captive.Downed ||
                (existing.Escort.health?.capacities?.CapableOf(PawnCapacityDefOf.Manipulation)==true &&
                 existing.Escort.carryTracker?.CarriedThing==null)))return existing;
            Pawn previous=existing?.Escort;
            Pawn selected=null;
            int best=int.MaxValue;
            for (int i=0;i<op.Squad.Count;i++)
            {
                Pawn candidate=op.Squad[i];
                if (!Active(candidate,map) || candidate==op.BoardS41?.Breacher ||
                    (op.Phase==3 && candidate==op.BoardS41?.PodEngineerS41) ||
                    !RHFMissionIntegrityV130.MayEscort(op,candidate,captive))continue;
                // Exclusivity is a HARD constraint. A 100000-point penalty
                // still selected a busy escort when all other troops were down.
                // Holding the second VIP is safer than losing both to one pawn.
                bool occupied=false;
                foreach(RHFEscortLink link in op.Escorts)
                    if(link?.Escort==candidate && link.Captive!=captive &&
                       link.Captive!=null && link.Captive.MapHeld==map && !link.Captive.Dead)
                    {occupied=true;break;}
                if(occupied)continue;
                if(!candidate.CanReach(captive,PathEndMode.ClosestTouch,Danger.Deadly) ||
                   !EscortCanReachWithdrawalR029(op,candidate))continue;
                if(captive.Downed &&
                   (candidate.health?.capacities?.CapableOf(PawnCapacityDefOf.Manipulation)!=true ||
                    candidate.carryTracker?.CarriedThing!=null ||
                    !candidate.CanReach(captive,PathEndMode.ClosestTouch,Danger.Some)))
                    continue;
                int score=(candidate.Position-captive.Position).LengthHorizontalSquared;
                if(score<best){best=score;selected=candidate;}
            }
            if(selected==null)
            {
                if(existing!=null)
                {
                    existing.Escort=null; // invalidate stale double allocation
                    if(op.BoardS41!=null)op.BoardS41.NextReplanTick=0;
                }
                return null;
            }
            if(existing==null){existing=new RHFEscortLink(captive,selected);op.Escorts.Add(existing);}
            else existing.Escort=selected;
            if(previous!=null && previous!=selected)
            {
                RHFOrderS41 stale=op.BoardS41?.For(previous,false);
                if(stale!=null && stale.Role==(int)RHFRoleS41.Escort &&
                   stale.Objective==captive)
                    op.BoardS41.Assign(previous,RHFRoleS41.Hold,null,previous.Position,
                        Find.TickManager.TicksGame);
            }
            if(op.BoardS41!=null)
            {
                int now=Find.TickManager.TicksGame;
                op.BoardS41.Assign(selected,RHFRoleS41.Escort,captive,captive.Position,now);
            }
            return existing;
        }

        private static bool EscortCanReachWithdrawalR029(RHFOperation op,Pawn escort)
        {
            IntVec3 exit=op.BoardS41?.WithdrawalCell ?? IntVec3.Invalid;
            return op.Phase!=2 || !exit.IsValid ||
                escort.CanReach(exit,PathEndMode.OnCell,Danger.Deadly);
        }

        // Protect released prisoners throughout Phase 1, not only after all
        // other cells are breached. One-to-one escort reserves assigned soldiers
        // from the later assault loop; no second Job writer is introduced.
        private static void AssignFreedEscort(RHFOperation op,Map map,int now,
            HashSet<Pawn> escortsReserved)
        {
            if(op?.Freed==null || map==null)return;
            RHFTacticalBoardS41 board=op.BoardS41 ??= new RHFTacticalBoardS41();
            for(int i=0;i<op.Freed.Count;i++)
            {
                Pawn freed=op.Freed[i];
                if(freed==null || freed.Dead || freed.MapHeld!=map || !freed.Spawned)continue;
                RHFRescueCommandV124.StabilizeFreed(op,freed);
                RHFEscortLink link=EnsureEscort(op,freed,map);
                Pawn escort=link?.Escort;
                if(!Active(escort,map))
                {board.Assign(freed,RHFRoleS41.Hold,null,freed.Position,now);continue;}
                escortsReserved?.Add(escort);
                // Keep the early-liberated hostage sheltered near their escort
                // until the operation is ready for a coordinated departure.
                board.Assign(escort,RHFRoleS41.Escort,freed,freed.Position,now);
                board.Assign(freed,RHFRoleS41.FollowEscort,escort,escort.Position,now);
            }
        }

        // Event hook for actual structural destruction. Never turn destruction
        // of an unrelated door into an automatic prisoner release; physical
        // contact remains mandatory and ordinary prison breaks are untouched.
        internal static void OnBarrierDestroyed(Map map,Thing barrier)
        {
            if(map==null || barrier==null)return;
            var operations=RHFMissionIntegrityV130.Operations(map);
            if(operations==null)return;
            int now=Find.TickManager.TicksGame;
            for(int i=0;i<operations.Count;i++)
            {
                RHFOperation op=operations[i];
                if(op==null || !op.Deployed || op.Finished || op.Phase!=1 ||
                   op.Type!=(int)RHFOperationType.Rescue || op.BoardS41==null)continue;
                if(op.BoardS41.Barrier==barrier)
                {
                    op.BoardS41.Barrier=null;
                    op.BoardS41.Breacher=null;
                    op.BoardS41.NextReplanTick=0;
                    op.BoardS41.LastPlanTick=0;
                    op.BoardS41.Decision="breach destroyed; replan next pulse";
                }
                if(op.Targets==null)continue;
                BarrierEventCache cache=BarrierPulses.GetValue(op,_=>new BarrierEventCache());
                for(int j=0;j<op.Targets.Count;j++)
                {
                    Pawn captive=op.Targets[j];
                    if(captive==null || captive.Dead || captive.Map!=map ||
                       (captive.Position-barrier.Position).LengthHorizontalSquared>225)
                        continue;
                    // Multiple walls can disappear in the same explosion. We
                    // only query pathing for this prisoner once per operation/tick.
                    int key=captive.thingIDNumber;
                    if(cache.Seen.TryGetValue(key,out int seen) && seen==now)continue;
                    cache.Seen[key]=now;
                    // First attempt event adoption for a genuinely released
                    // prisoner; for a still imprisoned captive, the mission
                    // must walk in and free them physically, never by geometry.
                    if(!captive.IsPrisonerOfColony || captive.guest?.Released==true)
                        TryAdoptReleased(captive);
                    else if(InTouch(op,captive,map))
                    {
                        // Only a genuine rescuer already inside the breached
                        // detention area may liberate a still-held prisoner.
                        // The wall's destruction itself grants no success.
                        map.GetComponent<RHFOperationController>()?.S41FreeTarget(captive,op);
                    }
                }
            }
        }

        internal static void Infiltrate(RHFOperationController controller,RHFOperation op,int now)
        {
            if(controller==null || op==null || op.Finished)return;
            Map map=MapFor(op);
            if(map==null)return;
            RHFTactical.EnsureBreachTeam(op,map);
            RHFTacticalBoardS41 board=op.BoardS41 ??= new RHFTacticalBoardS41();
            board.Prune(map);
            if(board.ObservedPhase!=op.Phase)
            {board.ObservedPhase=op.Phase;board.NextReplanTick=0;board.LastPlanTick=0;}

            // Sync with actual release state even when a mod altered guest status
            // without going through standard GenGuest/SetGuestStatus APIs.
            if (op.Targets != null)
                for(int i=0;i<op.Targets.Count;i++)
                    if(op.Targets[i]!=null &&
                       (!op.Targets[i].IsPrisonerOfColony || op.Targets[i].guest?.Released==true) &&
                       !op.Targets[i].IsSlaveOfColony)
                        TryAdoptReleased(op.Targets[i],op);
            var escortedDuringAssault=new HashSet<Pawn>();
            AssignFreedEscort(op,map,now,escortedDuringAssault);
            Pawn captive=CurrentCaptive(op,map);
            NJREarlyWingR053.Reserve(op,map,captive,escortedDuringAssault,now);
            if(captive==null)
            {
                NJRRescueFirebreakR034.End(op);
                op.Phase=op.Freed!=null && op.Freed.Contains(op.Vip) && op.TryPod &&
                    op.Vip!=null && op.Vip.Map==map ? 3 : 2;
                op.PhaseStartTick=now;
                board.NextReplanTick=0;
                board.LastPlanTick=0;
                board.Decision="no captive remaining; switching to extraction";
                if(op.Phase==2)Extract(controller,op,now);
                return;
            }
            Pawn previousTarget=board.RescueTarget;
            board.RescueTarget=captive;
            board.LastKnownCell=captive.Position; // declared hostage location, not enemy omniscience
            // Select every combat-capable, unreserved rescuer as a possible
            // route source. This is NOT a commander election: the route search
            // evaluates an approach from the whole available wing at once.
            Pawn sample=null;
            int available=0;
            int bestDistance=int.MaxValue;
            for(int i=0;i<op.Squad.Count;i++)
            {
                Pawn member=op.Squad[i];
                if(!Active(member,map) || escortedDuringAssault.Contains(member))continue;
                available++;
                if(sample==null)sample=member; // fallback-only physical probe
                int distance=(member.Position-captive.Position).LengthHorizontalSquared;
                if(distance<bestDistance)
                {
                    bestDistance=distance;
                    board.LeadProgressCell=member.Position; // legacy save field
                }
            }
            if(available==0)
            {
                bool anyone=false;
                foreach(Pawn member in op.Squad)
                    if(Active(member,map)){anyone=true;break;}
                if(!anyone){op.Finished=true;board.Orders.Clear();}
                else if(now-Math.Max(op.LastProgressTick,op.PhaseStartTick)>27000)
                {
                    board.Decision="all fighters escort earlier captives; abort remaining targets";
                    op.Phase=2;
                    op.PhaseStartTick=now;
                    board.NextReplanTick=0;
                    board.LastPlanTick=0;
                    Extract(controller,op,now);
                    return;
                }
                board.Decision=anyone ?
                    "all fighters reserved for escort; no available assault wing" :
                    "rescue force destroyed";
                return;
            }
            if(previousTarget!=captive)
                board.BestLeadDistance=int.MaxValue;
            if(bestDistance<board.BestLeadDistance)
            {
                board.BestLeadDistance=bestDistance;
                board.LastProgressTick=now;
                op.LastProgressTick=now;
            }
            if (InTouch(op,captive,map))
            {
                controller.S41FreeTarget(captive,op);
                board.Decision="contact established and prisoner released";
                board.LastProgressTick=now;
                board.LastPlanTick=0;
                board.NextReplanTick=0;
                // Rebind the just-freed target and allocate its escort now;
                // do not leave 90-180 ticks of stale Breach/Advance jobs.
                AssignFreedEscort(op,map,now,escortedDuringAssault);
                if(op.Phase==2)Extract(controller,op,now);
                else if(op.Phase==1)
                {
                    // If an incompatible guest state rejected FreeTarget,
                    // don't recurse on the same prisoner forever.
                    Pawn next=CurrentCaptive(op,map);
                    if(next!=captive)Infiltrate(controller,op,now);
                    else board.Decision="physical contact but release rejected; inspect guest state";
                }
                return;
            }
            NJRRescueFirebreakR034.Observe(op,map,now);
            if(now<board.NextReplanTick && board.LastPlanTick>0)return;
            board.NextReplanTick=now+PlanCadence;
            board.LastPlanTick=now;
            // If the native RimWorld pathfinder already has an actual route to
            // the prisoner, do not let the tactical A* invent a wall breach.
            // This is evaluated once per strategy pulse, not per pawn tick.
            int nativeAccess=0;
            foreach(Pawn fighter in op.Squad)
                if(Active(fighter,map) && !escortedDuringAssault.Contains(fighter) &&
                   fighter.CanReach(captive,PathEndMode.Touch,Danger.Deadly))
                    nativeAccess++;
            if(nativeAccess>0)
            {
                // Native access is not proof of a fire-free route. Use the
                // rally for a complete exposed corridor without demolition.
                RHFRoutePlanV128 accessRoute=RHFObjectiveRouteV128.ResolveShared(
                    op,map,op.Squad,escortedDuringAssault,captive,now);
                if(accessRoute.Valid && accessRoute.FirstBarrier==null &&
                   NJRRescueRallyR033.TryGather(op,map,board,accessRoute,
                       FirstRouteTurret(accessRoute,map),escortedDuringAssault,now))
                {CancelObsoleteStructureJobs(op,map,board);return;}
                NJRRescueRallyR033.StopGathering(op);
                if(NJRRescueFirebreakR034.TryControl(op,map,board,accessRoute,
                    FirstRouteTurret(accessRoute,map),escortedDuringAssault,now))
                {CancelObsoleteStructureJobs(op,map,board);return;}
                board.Barrier=null;board.Breacher=null;board.Threat=null;
                int advancing=0;
                var contactSlots=new HashSet<IntVec3>();
                foreach(Pawn soldier in op.Squad)
                {
                    if(!Active(soldier,map) || escortedDuringAssault.Contains(soldier))continue;
                    if(soldier.CanReach(captive,PathEndMode.Touch,Danger.Deadly))
                    {
                        IntVec3 contact=NJRRescueFormationR032.ContactSlot(soldier,captive,map,contactSlots);
                        if(contact.IsValid)
                        {contactSlots.Add(contact);board.Assign(soldier,RHFRoleS41.Advance,null,contact,now);advancing++;}
                        else if(advancing==0)
                        {board.Assign(soldier,RHFRoleS41.Advance,captive,IntVec3.Invalid,now);advancing++;}
                        else board.Assign(soldier,RHFRoleS41.Hold,null,soldier.Position,now);
                    }
                    else board.Assign(soldier,RHFRoleS41.Hold,null,soldier.Position,now);
                }
                CancelObsoleteStructureJobs(op,map,board);
                board.Decision="R026: native reachable prisoner; assault advance="+advancing;
                return;
            }
            RHFRoutePlanV128 route=RHFObjectiveRouteV128.ResolveShared(
                op,map,op.Squad,escortedDuringAssault,captive,now);
            // One trace per NEW plan, never one message per pawn or game tick.
            if(route.Tick==now && RHFMod.Settings?.VerboseLogging==true)
                Log.Message("[NJR][R021][SharedRoute] members="+available+
                    ", target="+captive.Position+", origin="+route.From+
                    ", valid="+route.Valid+", CPUExceeded="+route.BudgetExceeded+
                    ", steps="+(route.Cells?.Count??0)+", doors="+route.Doors+
                    ", walls="+route.Walls+", expanded="+route.Expanded+
                    ", cost="+route.TotalCost+", result="+route.Explanation);
            Thing obstacle=route.Valid ? route.FirstBarrier : null;
            // A perfectly costed route is useless if its first demolition
            // cannot be executed by any soldier. Try ONE alternative plan
            // excluding this barrier instead of waiting 27,000 ticks.
            if(obstacle!=null && !op.FortifyPrison &&
               RHFCombatPlannerV125.SelectBreachOperator(op,map,obstacle,
                   escortedDuringAssault)==null)
            {
                RHFObjectiveRouteV128.RejectUnworkableBarrier(op,obstacle,now);
                route=RHFObjectiveRouteV128.ResolveShared(
                    op,map,op.Squad,escortedDuringAssault,captive,now);
                obstacle=route.Valid?route.FirstBarrier:null;
            }
            // If the expensive route solver cannot establish a corridor,
            // rally toward an actually reachable objective approach instead
            // of giving every soldier Hold for 27,000 ticks.
            // A budget-exhausted A* is an UNKNOWN, never a license to
            // generate more expensive path probes or demolish a guessed wall.
            IntVec3 fallback=route.Valid || (!op.TryPod && route.SearchPending) ? IntVec3.Invalid :
                ChooseReachableApproach(sample,captive,map);
            // A failed A* route is not permission to pick a random wall
            // approximately toward the captive. Only the validated shared
            // objective corridor may authorize demolition.
            if(!route.Valid)obstacle=null;
            if(obstacle!=null && (obstacle.Destroyed || !obstacle.Spawned))obstacle=null;
            if (board.Barrier != obstacle)
            {
                // Record each REAL change of entry rather than printing one
                // line per pawn/tick. Needed to diagnose unnecessary breaches.
                if(RHFMod.Settings?.VerboseLogging==true)
                    Log.Message("[NJR][R020][EntryChoice] captive="+
                        captive.LabelShortCap+", sources="+available+
                        ", previous="+(board.Barrier?.LabelShortCap??"none")+
                        ", next="+(obstacle?.LabelShortCap??"none")+
                        ", doors="+route.Doors+", walls="+route.Walls+
                        ", nodes="+route.Expanded+", reason="+route.Explanation);
                board.Barrier=obstacle;
                board.Breacher=null;
                board.LastObstacleHP=obstacle?.HitPoints ?? 0;
                board.LastProgressTick=now;
            }
            else if(obstacle!=null && obstacle.HitPoints<board.LastObstacleHP)
            {
                board.LastObstacleHP=obstacle.HitPoints;
                board.LastProgressTick=now;
                op.LastProgressTick=now;
            }
            Thing routeGun=FirstRouteTurret(route,map);
            if(NJRRescueRallyR033.TryGather(op,map,board,route,routeGun,escortedDuringAssault,now))
            {
                CancelObsoleteStructureJobs(op,map,board);
                return;
            }
            if(NJRRescueFirebreakR034.TryControl(op,map,board,route,routeGun,escortedDuringAssault,now))
            {CancelObsoleteStructureJobs(op,map,board);return;}
            if(op.FortifyPrison && obstacle!=null && op.Squad.Exists(p=>Active(p,map) &&
                p.jobs?.curJob?.def?.defName=="NJR_MoveSealCargoR044") &&
                NJRRescueAccessR040.TryEntryDebrisR048(op,map,route,now))
            {CancelObsoleteStructureJobs(op,map,board);return;}
            bool firebreakBeforeBreach=route.Valid && !route.RiskFallback &&
                route.FirstTurretExposureIndex>=0 &&
                (route.FirstBarrierIndex<0 ||
                 route.FirstTurretExposureIndex<=route.FirstBarrierIndex);
            // A long stalemate is a failed mission, never an endless "Wait".
            if(now-Math.Max(op.LastProgressTick,op.PhaseStartTick)>27000)
            {
                board.Decision="no objective progress; organized withdrawal";
                op.Phase=2;
                op.PhaseStartTick=now;
                return;
            }
            if (obstacle != null && !firebreakBeforeBreach)
            {
                NJREarlyWingR053.PromoteSapperR068(op,map,obstacle,escortedDuringAssault);
                var eligibleBreachR074=new HashSet<Pawn>(escortedDuringAssault);
                ExcludeFailedR074(op,obstacle,eligibleBreachR074,now);
                Pawn preferredR068=RHFCombatPlannerV125.SelectBreachOperator(op,map,obstacle,eligibleBreachR074);
                if(RHFTactical.IsBreachAxe(preferredR068) && !RHFTactical.IsBreachAxe(board.Breacher) &&
                   (op.TryPod || (preferredR068.Position-obstacle.Position).LengthHorizontalSquared<=144 &&
                    (board.Breacher==null || board.For(board.Breacher,false)?.Role!=(int)RHFRoleS41.Breach)))
                    board.Breacher=preferredR068;
                if(!Active(board.Breacher,map) ||
                   eligibleBreachR074.Contains(board.Breacher) ||
                   board.Breacher.health?.capacities==null ||
                   !board.Breacher.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation) ||
                   !board.Breacher.CanReach(obstacle,PathEndMode.Touch,Danger.Deadly))
                    board.Breacher=RHFCombatPlannerV125.SelectBreachOperator(op,map,
                        obstacle,eligibleBreachR074);
                if(board.Breacher==null)
                    board.Breacher=NJREarlyWingR053.BorrowReplacementR074(op,map,obstacle,escortedDuringAssault,null,now);
            }
            else board.Breacher=null;
            if(obstacle!=null && board.Breacher!=null &&
                CheckBreachProgressR031(op,map,board,obstacle,escortedDuringAssault,now))
            {CancelObsoleteStructureJobs(op,map,board);return;}
            if(obstacle!=null && !firebreakBeforeBreach && board.Breacher==null)
            {
                RHFObjectiveRouteV128.RejectUnworkableBarrier(op,obstacle,now);
                board.Barrier=null;board.NextReplanTick=0;
                board.Decision="R074 no available breach operator; alternate corridor";
                CancelObsoleteStructureJobs(op,map,board);return;
            }
            board.Threat=route.Valid && (route.FirstBarrierIndex<0 ||
                route.FirstTurretExposureIndex<=route.FirstBarrierIndex) ? routeGun : null;
            // Do NOT send a third of the rescue wing after an unrelated
            // visible turret if the hostage route is already clear of guns.
            // Only a failed route triggers a defensive-front recovery.
            if(board.Threat==null && !route.Valid && !route.SearchPending)
                board.Threat=DefensiveTurretFront(op,map);
            if(board.Threat!=null && board.Threat.HitPoints<board.LastThreatHP)
            {
                op.LastProgressTick=now;
                board.LastProgressTick=now;
            }
            board.LastThreatHP=board.Threat?.HitPoints ?? 0;
            int shooters=0;
            int supportBudget=board.Threat==null?0:Math.Max(2,op.Squad.Count/3);
            var allocated=new HashSet<IntVec3>();
            // Reserve attack positions BEFORE assigning any screening or transit.
            // The primary is a watchdog reference, not a commander.
            var breachSlots=new Dictionary<Pawn,IntVec3>();
            var excludedBreach=new HashSet<Pawn>(escortedDuringAssault);
            ExcludeFailedR074(op,obstacle,excludedBreach,now);
            if(obstacle!=null && !firebreakBeforeBreach && Active(board.Breacher,map))
            {
                int maxOperators=Math.Min(3,Math.Max(1,available-2));
                Pawn actor=board.Breacher;
                for(int n=0;n<op.Squad.Count && actor!=null && breachSlots.Count<maxOperators;n++)
                {
                    excludedBreach.Add(actor);
                    if((actor==board.Breacher || actor.equipment?.Primary?.def?.IsMeleeWeapon==true) &&
                       (actor.Position-obstacle.Position).LengthHorizontalSquared<=144)
                    {
                        RHFOrderS41 previous=board.For(actor,false);
                        IntVec3 priorSlot=previous!=null && previous.Role==(int)RHFRoleS41.Breach &&
                            previous.Objective==obstacle ? previous.Cell : IntVec3.Invalid;
                        IntVec3 slot=NJRRescueFormationR032.BreachSlot(actor,obstacle,map,
                            allocated,op.Squad,route.RiskFallback,priorSlot,op.TryPod);
                        if(!slot.IsValid && !op.TryPod)
                            slot=NJRRescueFormationR032.GroundBreachSlotR077(actor,obstacle,map,allocated,op.Squad,route.RiskFallback,priorSlot);
                        if(slot.IsValid){breachSlots.Add(actor,slot);allocated.Add(slot);}
                    }
                    actor=RHFCombatPlannerV125.SelectBreachOperator(op,map,obstacle,excludedBreach);
                    // A ranged candidate must not terminate the search for a
                    // second equipped melee specialist farther down the roster.
                }
                // R080: the best nominal axe is not an executable breach. A
                // nearby rifleman may use his native melee verbs on this SAME
                // authorized barrier rather than wait for a distant axe.
                if(!op.TryPod && breachSlots.Count==0)
                {
                    var local=new List<Pawn>();
                    foreach(Pawn p in op.Squad)
                        if(Active(p,map) && !escortedDuringAssault.Contains(p) &&
                           !BreachFailedR074(op,p,obstacle,now) &&
                           !RHFCombatPlannerV125.IsCombatEmergencyJob(p) &&
                           !p.WorkTagIsDisabled(WorkTags.Violent) &&
                           p.health?.capacities?.CapableOf(PawnCapacityDefOf.Manipulation)==true &&
                           (p.Position-obstacle.Position).LengthHorizontalSquared<=144)
                            local.Add(p);
                    local.Sort((a,b)=>(a.Position-obstacle.Position).LengthHorizontalSquared.CompareTo(
                        (b.Position-obstacle.Position).LengthHorizontalSquared));
                    int probes=0;
                    foreach(Pawn p in local)
                    {
                        if(++probes>4)break;
                        IntVec3 cell=NJRRescueFormationR032.BreachSlot(p,obstacle,map,allocated,op.Squad,route.RiskFallback,IntVec3.Invalid);
                        if(!cell.IsValid)cell=NJRRescueFormationR032.GroundBreachSlotR077(p,obstacle,map,allocated,op.Squad,route.RiskFallback,IntVec3.Invalid);
                        if(!cell.IsValid)continue;
                        board.Breacher=p;breachSlots.Add(p,cell);allocated.Add(cell);
                        NJRRescueRallyR033.NoteOnce(op,"[NJR][R080][LocalBreach] actor="+p.LabelShortCap+" barrier="+obstacle.Position+" slot="+cell,obstacle.thingIDNumber^p.thingIDNumber^800031);
                        break;
                    }
                }
                // Non-breach members cannot camp on the remaining striking cells.
                foreach(IntVec3 cell in NJRRescueFormationR032.StrikeCandidatesR077(obstacle))
                {
                    if(NJRRescueFormationR032.StrikeCell(map,obstacle,cell,board.Breacher))allocated.Add(cell);
                }
            }
            // R048: the route is not executable merely because it names a door.
            // If nominal allocation is empty, use another reachable cardinal
            // operator (including a rifle butt), or physically clear the prefix.
            if(op.FortifyPrison && obstacle!=null && !firebreakBeforeBreach && breachSlots.Count==0)
            {
                var blocked=new HashSet<Pawn>(escortedDuringAssault);
                ExcludeFailedR074(op,obstacle,blocked,now);
                var strikeUsed=new HashSet<IntVec3>();
                Pawn actor= NJRRescueAccessR040.SelectVipPairR048(op,map,obstacle,blocked,strikeUsed,board.Breacher,out IntVec3 cell);
                bool hauling=op.Squad.Exists(p=>Active(p,map) && p.jobs?.curJob?.def?.defName=="NJR_MoveSealCargoR044");
                if((hauling || actor==null) && NJRRescueAccessR040.TryEntryDebrisR048(op,map,route,now))
                {CancelObsoleteStructureJobs(op,map,board);return;}
                if(actor!=null)
                {
                    board.Breacher=actor;breachSlots.Add(actor,cell);allocated.Add(cell);
                    NJRRescueRallyR033.NoteOnce(op,"[NJR][R048][Entry] executable door operator="+actor.LabelShortCap+" slot="+cell,obstacle.thingIDNumber^480018);
                }
            }
            // Ground assaults could oscillate between approach cells forever:
            // CheckBreachProgress only watches an actor already in a strike slot.
            if(!op.TryPod && obstacle!=null && !firebreakBeforeBreach)
            {
                var state=BreachProgress.GetValue(op,_=>new BreachProgressR031());
                if(breachSlots.Count>0)
                {
                    state.NoSlotTargetR077=null;
                    // Track an operator who actually has a legal assignment.
                    if(board.Breacher==null || !breachSlots.ContainsKey(board.Breacher))
                        foreach(Pawn assigned in breachSlots.Keys){board.Breacher=assigned;break;}
                }
                else
                {
                    int distance=board.Breacher==null?int.MaxValue:(board.Breacher.Position-obstacle.Position).LengthHorizontalSquared;
                    if(state.NoSlotTargetR077!=obstacle || distance<state.NoSlotDistanceR077)
                    {state.NoSlotTargetR077=obstacle;state.NoSlotSinceR077=now;state.NoSlotDistanceR077=distance;}
                    if(now-state.NoSlotSinceR077>=600)
                    {
                        Log.Message("[NJR][R077][BreachSlot] no executable strike position; replan "+obstacle.LabelShortCap+" at "+obstacle.Position);
                        RHFObjectiveRouteV128.RejectUnworkableBarrier(op,obstacle,now);
                        board.Barrier=null;board.Breacher=null;board.NextReplanTick=0;
                        state.NoSlotTargetR077=null;
                        CancelObsoleteStructureJobs(op,map,board);return;
                    }
                }
            }
            int screened=0;
            // Process primary and assigned helpers before the rest, reserving
            // their movement destinations as well as the actual strike cells.
            var formation=new List<Pawn>();
            foreach(Pawn member in op.Squad)
                if(Active(member,map) && !escortedDuringAssault.Contains(member))formation.Add(member);
            formation.Sort((a,b)=> (a==board.Breacher?0:breachSlots.ContainsKey(a)?1:2).CompareTo(
                b==board.Breacher?0:breachSlots.ContainsKey(b)?1:2));
            for(int i=0;i<formation.Count;i++)
            {
                Pawn soldier=formation[i];
                if(!Active(soldier,map) || escortedDuringAssault.Contains(soldier))continue;
                if(breachSlots.TryGetValue(soldier,out IntVec3 strikeCell))
                {
                    board.Assign(soldier,RHFRoleS41.Breach,obstacle,strikeCell,now);
                    continue;
                }
                if(soldier==board.Breacher && obstacle!=null)
                {
                    IntVec3 approach=RHFObjectiveRouteV128.Waypoint(route,soldier,map);
                    approach=RHFObjectiveRouteV128.FormationWaypoint(route,soldier,map,allocated,approach);
                    if(approach.IsValid)
                    {allocated.Add(approach);board.Assign(soldier,RHFRoleS41.Advance,null,approach,now);}
                    else if((soldier.Position-obstacle.Position).LengthHorizontalSquared<=144)
                    {
                        IntVec3 staging=NJRRescueFormationR032.SpreadNear(soldier,obstacle.Position,map,
                            allocated,9,8,route.RiskFallback);
                        if(staging.IsValid)
                        {allocated.Add(staging);board.Assign(soldier,RHFRoleS41.Advance,null,staging,now);}
                        else board.Assign(soldier,RHFRoleS41.Hold,null,soldier.Position,now);
                    }
                    else board.Assign(soldier,RHFRoleS41.Hold,null,soldier.Position,now);
                    continue;
                }
                if(board.Threat!=null && shooters<supportBudget)
                {
                    IntVec3 fire=TurretFirePosition(soldier,board.Threat,map);
                    if(!fire.IsValid)
                        fire=TurretStagingCell(soldier,board.Threat,map,allocated);
                    if(fire.IsValid && !allocated.Contains(fire))
                    {
                        board.Assign(soldier,RHFRoleS41.SuppressTurret,board.Threat,fire,now);
                        allocated.Add(fire);shooters++;
                        continue;
                    }
                }
                IntVec3 way=route.Valid ? RHFObjectiveRouteV128.Waypoint(route,soldier,map) : IntVec3.Invalid;
                way=RHFObjectiveRouteV128.FormationWaypoint(route,soldier,map,allocated,way);
                // R021: rejoin the SAME common corridor using native
                // reachability. Never build per-pawn alternative A* corridors
                // and NEVER authorize demolition outside the shared permit.
                if(obstacle!=null && !firebreakBeforeBreach && breachSlots.Count>0 &&
                   (soldier.Position-obstacle.Position).LengthHorizontalSquared<=144 &&
                   screened<Math.Max(1,op.Squad.Count/4))
                {
                    IntVec3 screen=ScreenCell(soldier,obstacle.Position,map,allocated);
                    if(screen.IsValid)
                    {
                        board.Assign(soldier,RHFRoleS41.Screen,null,screen,now);
                        screened++;
                        continue;
                    }
                }
                // At the breach, clear its actual attack cells and spread
                // the waiting fighters into reachable local positions.
                if(!way.IsValid && obstacle!=null && !firebreakBeforeBreach &&
                   (soldier.Position-obstacle.Position).LengthHorizontalSquared<=144)
                    way=NJRRescueFormationR032.SpreadNear(soldier,obstacle.Position,map,
                        allocated,9,8,route.RiskFallback);
                if(way.IsValid)
                {
                    allocated.Add(way);
                    board.Assign(soldier,RHFRoleS41.Advance,null,way,now);
                }
                else if(obstacle==null && !route.Valid &&
                    soldier.CanReach(captive,PathEndMode.Touch,Danger.Deadly))
                    // A real vanilla route to the prisoner outranks a FAILED
                    // strategic scan AND the fallback staging position.
                    board.Assign(soldier,RHFRoleS41.Advance,captive,IntVec3.Invalid,now);
                else if(!route.Valid && obstacle==null && fallback.IsValid &&
                    !allocated.Contains(fallback) && !CrossesTurretLane(map,soldier.Position,fallback) &&
                    soldier.CanReach(fallback,PathEndMode.OnCell,Danger.Some) &&
                    (soldier.Position-fallback).LengthHorizontalSquared>4)
                    {allocated.Add(fallback);board.Assign(soldier,RHFRoleS41.Advance,null,fallback,now);}
                else board.Assign(soldier,RHFRoleS41.Hold,null,soldier.Position,now);
            }
            // R080: a multi-source route can start near ONE forward fighter,
            // not near the whole wing. A shared safe approach field reconnects
            // all isolated Hold orders; no separate wall permits or global AI.
            if(!op.TryPod && !firebreakBeforeBreach)
            {
                int limit=RHFObjectiveRouteV128.SafeAdvanceLimit(route);
                IntVec3 anchor=limit>=0?route.Cells[limit]:fallback;
                if(anchor.IsValid && anchor.InBounds(map) && anchor.Standable(map) &&
                   !RHFObjectiveRouteV128.StagingExposedToTurret(map,anchor))
                {
                    var laggards=new List<Pawn>();
                    foreach(Pawn soldier in formation)
                    {
                        RHFOrderS41 old=board.For(soldier,false);
                        if(old!=null && old.Role==(int)RHFRoleS41.Hold &&
                           (soldier.Position-anchor).LengthHorizontalSquared>36 &&
                           !RHFCombatPlannerV125.IsCombatEmergencyJob(soldier))laggards.Add(soldier);
                    }
                    if(laggards.Count>0)
                    {
                        var state=AssaultApproachesR080.GetValue(op,_=>new AssaultApproachR080());
                        if(state.Field==null || state.Map!=map || state.Barrier!=obstacle ||
                           (state.Anchor-anchor).LengthHorizontalSquared>64 ||
                           now-state.Field.Created>=1800 && !state.Field.Pending)
                        {
                            state.Map=map;state.Barrier=obstacle;state.Anchor=anchor;
                            state.Field=new NJRRallyFieldR037(map,anchor,now);
                        }
                        state.Field.ExpandFor(laggards);
                        foreach(Pawn soldier in laggards)
                        {
                            IntVec3 join=state.Field.Waypoint(soldier,allocated);
                            if(!join.IsValid)continue;
                            allocated.Add(join);board.Assign(soldier,RHFRoleS41.Advance,null,join,now);
                        }
                    }
                }
            }
            // JobGivers do not run while a long-lived native Attack job
            // continues. An obsolete target must therefore be interrupted
            // during the mission replan, not only on the next ThinkTree job.
            // Free assigned striking cells immediately, rather than let a
            // previous Goto/Wait occupy them for a full job lifetime.
            foreach(Pawn soldier in formation)
            {
                if(!Active(soldier,map) || escortedDuringAssault.Contains(soldier))continue;
                RHFOrderS41 order=board.For(soldier,false);
                Job running=soldier.jobs.curJob;
                if(order==null || running==null || RHFCombatPlannerV125.IsCombatEmergencyJob(soldier))continue;
                bool waiting=running.def==JobDefOf.Wait || running.def==JobDefOf.Wait_Combat;
                bool move=running.def==JobDefOf.Goto || waiting;
                if(!move)continue;
                bool breachMove=breachSlots.ContainsKey(soldier) &&
                    soldier.Position!=order.Cell && running.targetA.Cell!=order.Cell;
                bool blocking=false;
                foreach(var pair in breachSlots)
                    if(pair.Key!=soldier && (soldier.Position==pair.Value ||
                       running.targetA.Cell==pair.Value)){blocking=true;break;}
                bool obsoleteDestination=running.def==JobDefOf.Goto &&
                    allocated.Contains(running.targetA.Cell) && running.targetA.Cell!=order.Cell;
                bool newMove=waiting && order.Cell.IsValid && order.Cell!=soldier.Position;
                if((breachMove || blocking || obsoleteDestination || newMove) && order.Cell.IsValid && order.Cell!=soldier.Position &&
                   (waiting || running.targetA.Cell!=order.Cell))
                    soldier.jobs.EndCurrentJob(JobCondition.InterruptForced,false);
            }
            CancelObsoleteStructureJobs(op,map,board);
            if(obstacle!=null && board.Breacher==null)
                NJRRescueRallyR033.NoteOnce(op,"[NJR][R026] Missing executable breacher: barrier="+
                    obstacle.LabelShortCap+" at "+obstacle.Position+
                    ", reason="+route.Explanation,
                    obstacle.thingIDNumber ^ 260027);
            board.Decision=obstacle!=null ?
                "breach="+obstacle.LabelShortCap+" owner="+(board.Breacher?.LabelShortCap??"MISSING")+
                "; operators="+breachSlots.Count+" screen="+screened+" suppress="+shooters+
                (board.Threat!=null && shooters==0?" / NO VIABLE TURRET FIRE POSITION":"") :
                route.Valid?"advance via cached corridor; suppress="+shooters:
                "no valid route: "+route.Explanation;
            // Once per stalled mission: evidence of what the real JobGivers
            // were ordered to do. This is intentionally not a per-pawn log.
            if(now-Math.Max(op.LastProgressTick,op.PhaseStartTick)>1200)
                NJRRescueRallyR033.NoteOnce(op,"[NJR][R026][STALL] phase="+op.Phase+
                    " captive="+captive.Position+" available="+available+
                    " route="+route.Valid+" expanded="+route.Expanded+
                    " barrier="+(board.Barrier?.Position.ToString()??"none")+
                    " breacher="+(board.Breacher?.LabelShortCap??"none")+
                    " decision="+board.Decision+
                    " (developer actions: NJR - ТЕСТЫ | ДИАГНОСТИКА / 29)",
                    op.GetHashCode() ^ 260026);
        }

        private static void CancelObsoleteStructureJobs(RHFOperation op,Map map,
            RHFTacticalBoardS41 board)
        {
            if(op?.Squad==null || board==null || map==null)return;
            foreach(Pawn soldier in op.Squad)
            {
                if(!Active(soldier,map))continue;
                Job current=soldier.jobs.curJob;
                if(current==null || (current.def!=JobDefOf.AttackStatic &&
                   current.def!=JobDefOf.AttackMelee))continue;
                Building target=current.targetA.Thing as Building;
                if(target==null || RHFCombatPlannerV125.IsTurret(target))continue;
                if(((op.Phase==1 && board.PermitsAssaultBreach(soldier,target)) ||
                    (op.Phase==2 && board.Barrier==target && board.Breacher==soldier && target is Building_Door)) &&
                   RHFObjectiveRouteV128.IsRescueStructuralBarrier(target))continue;
                soldier.jobs.EndCurrentJob(JobCondition.InterruptForced);
                NJRRescueRallyR033.NoteOnce(op,"[NJR][R025] Stopped unauthorized structural attack: "+
                    soldier.LabelShortCap+" -> "+target.LabelShortCap,
                    soldier.thingIDNumber ^ target.thingIDNumber ^ 250025);
            }
        }

        // A direct fallback Goto is NOT a tactical route. Do not allow the
        // vanilla pathfinder to drag stranded troops through a visible
        // turret firing lane simply because a waypoint could not be found.
        private static bool CrossesTurretLane(Map map,IntVec3 a,IntVec3 b)
        {
            if(map==null)return true;
            int steps=Math.Max(Math.Abs(b.x-a.x),Math.Abs(b.z-a.z));
            for(int i=1;i<=steps;i++)
            {
                IntVec3 sample=new IntVec3(a.x+(b.x-a.x)*i/steps,0,
                    a.z+(b.z-a.z)*i/steps);
                if(RHFObjectiveRouteV128.StagingExposedToTurret(map,sample))
                    return true;
            }
            return false;
        }

        // Bounded fallthrough for a failed route: choose a physically reachable
        // cell nearer the prisoner without teleporting through solid rock.
        // One lookup per strategic plan, never one A* scan per combat tick.
        private static IntVec3 ChooseReachableApproach(Pawn lead,Pawn captive,Map map)
        {
            if(lead==null || captive==null || map==null)return IntVec3.Invalid;
            int start=(lead.Position-captive.Position).LengthHorizontalSquared;
            IntVec3 best=IntVec3.Invalid;int bestDistance=start;
            // Probe a few points along the direct advance first.
            for(int step=9;step>=1;step--)
            {
                IntVec3 cell=new IntVec3(
                    lead.Position.x+(captive.Position.x-lead.Position.x)*step/10,
                    0,
                    lead.Position.z+(captive.Position.z-lead.Position.z)*step/10);
                if(!cell.InBounds(map) || !cell.Standable(map) ||
                   cell.GetEdifice(map)!=null)continue;
                int distance=(cell-captive.Position).LengthHorizontalSquared;
                if(distance>=bestDistance ||
                   !lead.CanReach(cell,PathEndMode.OnCell,Danger.Some))continue;
                best=cell;bestDistance=distance;
            }
            // When the line intersects a mountain, sample a finite set of
            // genuinely reachable exterior points, not every cell of sixteen
            // perimeter rings (which used hundreds of native path queries).
            if(!best.IsValid)
            {
                int[] radii={2,4,6,9,12,16};
                for(int r=0;r<radii.Length;r++)
                {
                    int radius=radii[r];
                    for(int direction=0;direction<8;direction++)
                    {
                        int dx=direction==0||direction==4?0:
                            direction==1||direction==2||direction==3?radius:-radius;
                        int dz=direction==2||direction==6?0:
                            direction==3||direction==4||direction==5?radius:-radius;
                        IntVec3 cell=captive.Position+new IntVec3(dx,0,dz);
                        if(!cell.InBounds(map) || !cell.Standable(map) ||
                           cell.GetEdifice(map)!=null)continue;
                        int distance=(cell-captive.Position).LengthHorizontalSquared;
                        if(distance>=bestDistance)continue;
                        if(lead.CanReach(cell,PathEndMode.OnCell,Danger.Some))
                        {best=cell;bestDistance=distance;}
                    }
                }
            }
            return best;
        }

        // When every approach crosses a turret ring the safe objective route
        // may be invalid: never turn the entire assault into HOLD. Choose a
        // truly active turret visible from an achievable front; the ordinary
        // attack jobs retain real line-of-fire and weapon-range requirements.
        private static Building DefensiveTurretFront(RHFOperation op,Map map)
        {
            if(map==null || op?.Squad==null)return null;
            Building best=null, nearest=null;
            int cost=int.MaxValue, nearDist=int.MaxValue;
            foreach(Building turret in map.listerBuildings.allBuildingsColonist)
            {
                // All registered player turrets, not only the first 250 buildings.
                if(!RHFCombatPlannerV125.IsTurret(turret) ||
                   !turret.Spawned || turret.Destroyed)continue;
                // Fallback suppression needs an actual sighting by a living
                // rescuer, not omniscient knowledge of every hidden gun.
                bool spotted=false;
                foreach(Pawn observer in op.Squad)
                    if(Active(observer,map) &&
                       GenSight.LineOfSight(observer.Position,turret.Position,map))
                    {spotted=true;break;}
                if(!spotted)continue;
                // Any soldier may observe and engage the relevant defence;
                // a single arbitrarily chosen member cannot exclude a gun.
                int dist=int.MaxValue;
                foreach(Pawn member in op.Squad)
                    if(Active(member,map))
                        dist=Math.Min(dist,
                            (member.Position-turret.Position).LengthHorizontalSquared);
                if(dist>7000)continue;
                if(dist<nearDist){nearest=turret;nearDist=dist;}
                bool feasible=false;
                foreach(Pawn soldier in op.Squad)
                {
                    if(!Active(soldier,map))continue;
                    if(TurretFirePosition(soldier,turret,map).IsValid)
                    {feasible=true;break;}
                }
                if(feasible && dist<cost){best=turret;cost=dist;}
            }
            // A turret ring outside current weapon range must not make the
            // entire squad HOLD. Advance physically until a firing lane is
            // available; never fabricate a shot or teleport past the guns.
            return best??nearest;
        }

        // Threat MUST be a real active player turret with a verified firing
        // line to the first exposed corridor cell. Bounded combat-lister scan.
        private static Thing FirstRouteTurret(RHFRoutePlanV128 route,Map map)
        {
            if(route==null || !route.Valid || route.FirstTurretExposureIndex<0 ||
               route.FirstTurretExposureIndex>=route.Cells.Count)return null;
            IntVec3 exposure=route.Cells[route.FirstTurretExposureIndex];
            Thing chosen=null;
            int score=int.MaxValue;
            foreach(Building building in map.listerBuildings.allBuildingsColonist)
            {
                // Keep the observed route exposure tied to an actual turret.
                if(building==null || building.Destroyed || !building.Spawned ||
                   !RHFCombatPlannerV125.IsTurret(building))continue;
                int distance=(building.Position-exposure).LengthHorizontalSquared;
                if(distance>=score || !RHFObjectiveRouteV128.TurretCoversR037(building,map,exposure))continue;
                score=distance;chosen=building;
            }
            return chosen;
        }

        // A shooter needs an actual accessible line of fire, not a static
        // offset relative to a random prison door. Called only on strategy pulses.
        private static IntVec3 TurretFirePosition(Pawn soldier,Thing turret,Map map)
        {
            if(soldier==null || turret==null || map==null)return IntVec3.Invalid;
            float range=RHFCombatPlannerV125.WeaponRange(soldier);
            if(range<=2f)return IntVec3.Invalid;
            IntVec3 origin=soldier.Position;
            IntVec3 best=IntVec3.Invalid;
            int cost=int.MaxValue;
            // R019: check reachable fire positions within one tactical move,
            // rather than the whole map for every shooter every plan pulse.
            for(int x=Math.Max(0,origin.x-20);x<=Math.Min(map.Size.x-1,origin.x+20);x++)
            for(int z=Math.Max(0,origin.z-20);z<=Math.Min(map.Size.z-1,origin.z+20);z++)
            {
                IntVec3 cell=new IntVec3(x,0,z);
                if(!cell.InBounds(map) || !cell.Standable(map) ||
                   cell.GetRoom(map)!=origin.GetRoom(map))continue;
                int targetDist=(cell-turret.Position).LengthHorizontalSquared;
                if(targetDist>range*range ||
                   !GenSight.LineOfSight(cell,turret.Position,map))continue;
                int pathDist=(cell-origin).LengthHorizontalSquared;
                if(pathDist>=cost ||
                   !soldier.CanReach(cell,PathEndMode.OnCell,Danger.Some))continue;
                cost=pathDist;best=cell;
            }
            return best;
        }

        // Bounded physical bounding move for riflemen unable to fire on the
        // distant ring of turrets. Scores actual reachable cells by progress,
        // cover and nearby turret sight-lines. Does not create artificial fire.
        private static IntVec3 TurretStagingCell(Pawn soldier,Thing turret,Map map,
            HashSet<IntVec3> occupied)
        {
            if(soldier==null || turret==null || map==null ||
               RHFCombatPlannerV125.WeaponRange(soldier)<=2f)
                return IntVec3.Invalid;
            IntVec3 origin=soldier.Position;
            int starting=(origin-turret.Position).LengthHorizontalSquared;
            int dx=turret.Position.x-origin.x;
            int dz=turret.Position.z-origin.z;
            int scale=Math.Max(1,Math.Max(Math.Abs(dx),Math.Abs(dz)));
            IntVec3 best=IntVec3.Invalid;
            int bestCost=int.MaxValue;
            // Plan a short tactical leg; on the next pulse another leg may
            // advance. Full-map CanReach queries created severe TPS spikes.
            for(int x=Math.Max(0,origin.x-14);x<=Math.Min(map.Size.x-1,origin.x+14);x++)
            for(int z=Math.Max(0,origin.z-14);z<=Math.Min(map.Size.z-1,origin.z+14);z++)
            {
                IntVec3 cell=new IntVec3(x,0,z);
                if(!cell.InBounds(map) || !cell.Standable(map) ||
                   cell.GetEdifice(map)!=null || occupied.Contains(cell))continue;
                int distance=(cell-turret.Position).LengthHorizontalSquared;
                if(distance>=starting-9 ||
                   !soldier.CanReach(cell,PathEndMode.OnCell,Danger.Deadly))continue;
                int exposures=0;
                foreach(Building gun in map.listerBuildings.allBuildingsColonist)
                {
                    // Prevent later turrets from disappearing behind list caps.
                    if(!RHFCombatPlannerV125.IsTurret(gun))continue;
                    if((cell-gun.Position).LengthHorizontalSquared<=1600 &&
                       GenSight.LineOfSight(gun.Position,cell,map))exposures++;
                }
                // Progress must be real. Prefer cover, but do not turn an
                // unavoidable turret perimeter into an infinite HOLD order.
                int move=(cell-origin).LengthHorizontalSquared;
                int cost=distance+exposures*240+move;
                if(cost<bestCost){best=cell;bestCost=cost;}
            }
            return best;
        }

        private static IntVec3 ScreenCell(Pawn soldier,IntVec3 barrier,Map map,
            HashSet<IntVec3> occupied)
        {
            // Only screen near the selected breach. Far fighters advance on
            // the corridor instead of inventing independent staging paths.
            var candidates=new List<IntVec3>();
            for(int x=Math.Max(0,barrier.x-8);x<=Math.Min(map.Size.x-1,barrier.x+8);x++)
            for(int z=Math.Max(0,barrier.z-8);z<=Math.Min(map.Size.z-1,barrier.z+8);z++)
            {
                IntVec3 cell=new IntVec3(x,0,z);
                int range=(cell-barrier).LengthHorizontalSquared;
                if(range<9 || range>64 || !cell.Standable(map) ||
                   cell.GetEdifice(map)!=null || occupied.Contains(cell) ||
                   (cell.GetFirstPawn(map)!=null && cell.GetFirstPawn(map)!=soldier) ||
                   cell.GetRoom(map)!=soldier.Position.GetRoom(map))continue;
                candidates.Add(cell);
            }
            candidates.Sort((a,b)=>((soldier.Position-a).LengthHorizontalSquared+
                (a-barrier).LengthHorizontalSquared).CompareTo(
                (soldier.Position-b).LengthHorizontalSquared+(b-barrier).LengthHorizontalSquared));
            for(int i=0;i<candidates.Count && i<12;i++)
            {
                IntVec3 cell=candidates[i];
                if(CrossesTurretLane(map,soldier.Position,cell) ||
                   !soldier.CanReach(cell,PathEndMode.OnCell,Danger.Deadly))continue;
                occupied.Add(cell);return cell;
            }
            return IntVec3.Invalid;
        }

        private static Map MapFor(RHFOperation op)
        {
            if(op?.Squad!=null)
                foreach(Pawn p in op.Squad)
                    if(p?.Map!=null)return p.Map;
            if(op?.Vip?.Map!=null)return op.Vip.Map;
            if(op?.Targets!=null)
                foreach(Pawn p in op.Targets)
                    if(p?.Map!=null)return p.Map;
            return null;
        }

        private static List<Pawn> ActivePursuers(RHFOperation op,Map map,
            IntVec3 convoy,IntVec3 exit)
        {
            var memory=Pursuits.GetValue(op,_=>new PursuitMemory());
            var result=new List<Pawn>();
            var stillHere=new HashSet<int>();
            IntVec3 heading=exit.IsValid?exit-convoy:IntVec3.Invalid;
            foreach(Pawn enemy in map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer))
            {
                if(enemy==null || !enemy.Spawned || enemy.Dead || enemy.Downed ||
                   enemy.Map!=map || op.Targets?.Contains(enemy)==true ||
                   op.Freed?.Contains(enemy)==true)continue;
                // Never infer a pursuer's position through impassable rocks.
                // Faction-scoped contact must be physically observed.
                bool observed=false;
                if(op.Squad!=null)
                    foreach(Pawn observer in op.Squad)
                        if(Active(observer,map) &&
                           GenSight.LineOfSight(observer.Position,enemy.Position,map))
                        {observed=true;break;}
                if(!observed)continue;
                int id=enemy.thingIDNumber;
                stillHere.Add(id);
                int distance=(enemy.Position-convoy).LengthHorizontalSquared;
                // An enemy ahead of the fleeing column is a blocking contact,
                // not a chaser: the escort's ordinary combat resolves it.
                bool behind=!heading.IsValid ||
                    (enemy.Position.x-convoy.x)*heading.x+
                    (enemy.Position.z-convoy.z)*heading.z<=40;
                if(behind && distance<=900 &&
                   memory.PreviousConvoy.IsValid &&
                   memory.Previous.TryGetValue(id,out IntVec3 before) &&
                   before!=enemy.Position &&
                   distance < (before-memory.PreviousConvoy).LengthHorizontalSquared)
                    result.Add(enemy);
                memory.Previous[id]=enemy.Position;
            }
            // Avoid retaining dead/despawned defenders from previous battles.
            var stale=new List<int>();
            foreach(int id in memory.Previous.Keys)
                if(!stillHere.Contains(id))stale.Add(id);
            foreach(int id in stale)memory.Previous.Remove(id);
            memory.PreviousConvoy=convoy;
            return result;
        }

        private static IntVec3 RearguardCell(Pawn soldier,Pawn captive,Pawn pursuer,
            Map map,HashSet<IntVec3> occupied)
        {
            IntVec3 best=IntVec3.Invalid;
            int bestScore=int.MaxValue;
            // Place the screen BETWEEN the advancing pursuer and convoy,
            // never on the destination edge ahead of the prisoner.
            for(int x=Math.Max(0,captive.Position.x-15);x<=Math.Min(map.Size.x-1,captive.Position.x+15);x++)
            for(int z=Math.Max(0,captive.Position.z-15);z<=Math.Min(map.Size.z-1,captive.Position.z+15);z++)
            {
                IntVec3 cell=new IntVec3(x,0,z);
                if(!cell.Standable(map) || cell.GetEdifice(map)!=null ||
                   occupied.Contains(cell) ||
                   (cell-captive.Position).LengthHorizontalSquared>225 ||
                   !soldier.CanReach(cell,PathEndMode.OnCell,Danger.Deadly))continue;
                int pursuit=(cell-pursuer.Position).LengthHorizontalSquared;
                int movement=(cell-soldier.Position).LengthHorizontalSquared;
                int score=pursuit*2+movement;
                if(RHFObjectiveRouteV128.StagingExposedToTurret(map,cell))
                    score+=15000;
                if(score<bestScore){best=cell;bestScore=score;}
            }
            if(best.IsValid)occupied.Add(best);
            return best;
        }

        // If no edge is passable, at least clear an actual obstructing wall
        // and maintain an active convoy, rather than returning from Extract()
        // with stale combat roles and idle rescued pawns forever.
        private static void RecoverBlockedExit(RHFOperation op,Map map,
            RHFTacticalBoardS41 board,Pawn anchor,Pawn navigator,int now)
        {
            board.Decision="no open exit: engage or breach toward nearest map edge";
            // The only legal retreat breach is a door on a validated route
            // to a real exit; never a random wall along a straight map ray.
            // VIP withdrawal uses the common access authority; a stale independent
            // door search must not authorize an unrelated structural attack.
            if(NJRRescueAccessR040.FortifiedWithdrawalR075(op) && op.Squad.Exists(p=>Active(p,map) && p.jobs?.curJob?.def?.defName=="NJR_MoveSealCargoR044") &&
               NJRRescueAccessR040.TryExitDebrisR047(op,map,navigator,now))return;
            if(NJRRescueAccessR040.TryExitAccess(op,map,navigator,now))return;
            if(NJRRescueAccessR040.FortifiedWithdrawalR075(op) && op.Squad.Count>1)
            {
                for(int offset=0;offset<op.Squad.Count;offset++)
                {
                    Pawn member=op.Squad[(now/PlanCadence+offset)%op.Squad.Count];
                    if(member==navigator || !Active(member,map))continue;
                    if(NJRRescueAccessR040.TryExitAccess(op,map,member,now))return;
                    break; // one alternate origin per pulse, not one full-map search per soldier
                }
            }
            if(NJRRescueAccessR040.FortifiedWithdrawalR075(op) && NJRRescueAccessR040.TryExitDebrisR047(op,map,navigator,now))return;
            Building barrier=op.FortifyPrison?null:NJRRescueExitS41.FirstBlockedExitDoor(map,op,navigator);
            if(!op.FortifyPrison && barrier==null && NJRRescueAccessR040.TryExitAccess(op,map,navigator,now))return;
            if(barrier!=null)NJRRescueAccessR040.Clear(op);
            board.Barrier=barrier;
            board.Breacher=null;
            IntVec3 progress=NJRRescueExitS41.ReachableProgress(map,op,navigator);
            var reserved=new HashSet<Pawn>();
            var fallbackSlotsR047=new HashSet<IntVec3>();
            // If a reachable progress cell exists, keep the liberated pair
            // together. If a sealed wall must be breached, shelter the VIP
            // until a physical access route has opened.
            if(op.Freed!=null)
                foreach(Pawn captive in op.Freed)
                {
                    if(captive==null || !captive.Spawned || captive.Map!=map)continue;
                    if(barrier==null && progress.IsValid && !captive.Downed)
                    {
                        RHFEscortLink pair=EnsureEscort(op,captive,map);
                        if(Active(pair?.Escort,map))
                        {
                            board.Assign(pair.Escort,RHFRoleS41.Escort,captive,progress,now);
                            board.Assign(captive,RHFRoleS41.FollowEscort,
                                pair.Escort,progress,now);
                            reserved.Add(pair.Escort);
                            continue;
                        }
                    }
                    board.Assign(captive,RHFRoleS41.Hold,null,captive.Position,now);
                }
            // Fallback ground door proof also prefers the actual sapper.
            Pawn fallbackBreacher=barrier!=null?RHFCombatPlannerV125.SelectBreachOperator(op,map,barrier,reserved):null;
            bool assigned=false;
            foreach(Pawn soldier in op.Squad)
            {
                if(!Active(soldier,map) || reserved.Contains(soldier))continue;
                if(!assigned && barrier!=null && soldier==fallbackBreacher &&
                   soldier.CanReach(barrier.Position,PathEndMode.Touch,Danger.Deadly))
                {
                    board.Breacher=soldier;
                    board.Assign(soldier,RHFRoleS41.Breach,barrier,barrier.Position,now);
                    assigned=true;
                }
                else if(NJRRescueAccessR040.FortifiedWithdrawalR075(op))
                {
                    IntVec3 point=progress.IsValid?progress:soldier.Position;
                    IntVec3 slot=NJRRescueFormationR032.SpreadNear(soldier,point,map,fallbackSlotsR047,0,5,true);
                    if(slot.IsValid){fallbackSlotsR047.Add(slot);board.Assign(soldier,RHFRoleS41.Screen,null,slot,now);}
                    else {fallbackSlotsR047.Add(soldier.Position);board.Assign(soldier,RHFRoleS41.Hold,null,soldier.Position,now);}
                }
                else
                {
                    IntVec3 point=progress.IsValid?progress:soldier.Position;
                    IntVec3 slot=NJRRescueFormationR032.SpreadNear(soldier,point,map,fallbackSlotsR047,0,5,true);
                    if(slot.IsValid){fallbackSlotsR047.Add(slot);board.Assign(soldier,RHFRoleS41.Screen,null,slot,now);}
                    else board.Assign(soldier,RHFRoleS41.Hold,null,soldier.Position,now);
                }
            }
            board.NextReplanTick=now+PlanCadence;
        }

        internal static bool Extract(RHFOperationController controller,RHFOperation op,int now)
        {
            if(controller==null || op==null || op.Finished)return true;
            Map map=MapFor(op);
            if(map==null)return true;
            RHFTacticalBoardS41 board=op.BoardS41 ??= new RHFTacticalBoardS41();
            board.Prune(map);
            NJRRescueFirebreakR034.End(op);
            bool enteringWithdrawal=board.ObservedPhase!=op.Phase;
            if(enteringWithdrawal)
            {
                board.ObservedPhase=op.Phase;
                board.NextReplanTick=0;board.LastPlanTick=0;
                board.Breacher=null;board.Barrier=null;
                // Entry/landing focus is not a validated withdrawal route.
                op.ExitCell=IntVec3.Invalid;board.WithdrawalCell=IntVec3.Invalid;
                // Advance/Goto-to-contact tasks from the assault must not
                // persist through the withdrawal handoff.
                foreach(Pawn soldier in op.Squad)
                    if(Active(soldier,map) && soldier.jobs?.curJob!=null &&
                       !RHFCombatPlannerV125.IsCombatEmergencyJob(soldier) &&
                       (soldier.jobs.curJob.def==JobDefOf.Goto || soldier.jobs.curJob.def==JobDefOf.Wait ||
                        (soldier.jobs.curJob.def==JobDefOf.AttackMelee && soldier.jobs.curJob.targetA.Thing is Building oldBarrier &&
                         RHFObjectiveRouteV128.IsRescueStructuralBarrier(oldBarrier))))
                        soldier.jobs.EndCurrentJob(JobCondition.InterruptForced,false);
            }
            if(op.FortifyPrison && op.Freed!=null)
                foreach(Pawn captive in op.Freed)RHFRescueCommandV124.StabilizeFreed(op,captive);
            // Keep a physically assigned door breaker until the next replan.
            // Clearing Breacher on every pulse invalidated phase-2 access jobs.
            if (now<board.NextReplanTick && board.LastPlanTick>0)return true;
            board.NextReplanTick=now+PlanCadence;
            board.LastPlanTick=now;
            // A downed VIP is the *defence anchor*, not a pathfinding actor.
            // Always choose an actual mobile rescuer for exit routing. Asking
            // RCellFinder to find an exit for a downed pawn can deadlock all
            // carriers even when a reachable ground evacuation exists.
            Pawn anchor=null;
            Pawn navigator=null;
            if(op.Freed!=null)
                for(int i=0;i<op.Freed.Count;i++)
                {
                    Pawn freed=op.Freed[i];
                    if(freed==null || freed.Dead || freed.MapHeld!=map)continue;
                    if(anchor==null && freed.Spawned)anchor=freed;
                    if(navigator==null && Active(freed,map))navigator=freed;
                }
            if(op.Squad!=null)
                for(int i=0;i<op.Squad.Count;i++)
                {
                    Pawn member=op.Squad[i];
                    if(!Active(member,map))continue;
                    if(anchor==null)anchor=member;
                    if(navigator==null)navigator=member;
                }
            if(anchor==null)
            {
                // All soldiers may have left while the final patient is still
                // physically carried. Never record a false completed mission.
                if(op.Freed!=null && op.Freed.Exists(p=>p!=null && !p.Dead && p.MapHeld==map))
                {board.Decision="evacuation pending: captive is still held on map";return true;}
                op.Finished=true;op.Phase=4;board.Orders.Clear();return true;
            }
            if(navigator==null)
            {board.Decision="evacuation stalled: no mobile rescuer to carry VIP";return true;}
            if(op.FortifyPrison && op.PodLaunchCompleted &&
               (op.Freed==null || !op.Freed.Exists(p=>p!=null && p!=op.Vip && !p.Dead && p.MapHeld==map)))
                return PostLaunchCohortsR053(op,map,board,now);
            // A ground rescue with no remaining captive must not keep all
            // survivors tied to the first trapped pawn's exit.
            if(!op.FortifyPrison && !op.AssaultAfterObjective &&
               (op.Freed==null || !op.Freed.Exists(p=>p!=null && !p.Dead && p.MapHeld==map)))
                return PostLaunchCohortsR053(op,map,board,now);

            if(enteringWithdrawal ||
               !NJRRescueExitS41.Eligible(map,op,navigator,op.ExitCell,Danger.Deadly))
            {
                // Freeze a single exit for all rescued pawns. A vanilla
                // TryFindBestExitSpot per moving pawn causes back-and-forth
                // between unrelated edges and can strand the VIP in a cave.
                op.ExitCell=NJRRescueExitS41.Choose(map,op,navigator);
                if(op.FortifyPrison && op.PodLaunchCompleted && !op.ExitCell.IsValid)
                    for(int offset=0;offset<op.Squad.Count;offset++)
                    {
                        Pawn member=op.Squad[(now/PlanCadence+offset)%op.Squad.Count];
                        if(member==navigator || !Active(member,map))continue;
                        IntVec3 alternative=NJRRescueExitS41.Choose(map,op,member);
                        if(alternative.IsValid)op.ExitCell=alternative;
                        break;
                    }
            }
            board.WithdrawalCell=op.ExitCell;
            if(!board.WithdrawalCell.IsValid)
            {
                RecoverBlockedExit(op,map,board,anchor,navigator,now);
                return true;
            }
            // A guard outside a newly sealed pocket can reach an edge while the
            // engineer inside cannot. Reopen our exact wall before withdrawal.
            if(op.FortifyPrison && (op.PodLaunchCompleted || op.CompletedBarricades.Count>0 || op.BarricadeCell.IsValid))
                foreach(Pawn member in op.Squad)
                    if(Active(member,map) && !member.CanReach(board.WithdrawalCell,PathEndMode.OnCell,Danger.Deadly) &&
                       NJRRescueAccessR040.TryExitAccess(op,map,member,now))return true;
            // Once a real exit opens, drop any previous access-door permit.
            NJRRescueAccessR040.Clear(op);
            board.Barrier=null;board.Breacher=null;
            int remaining=0;
            var paired=new HashSet<Pawn>();
            if(op.Freed!=null)
            for(int i=0;i<op.Freed.Count;i++)
            {
                Pawn rescued=op.Freed[i];
                if(rescued==null || rescued.Dead || rescued.MapHeld!=map ||
                   (op.PodLaunchCompleted && rescued==op.Vip))continue;
                remaining++;
                if(!rescued.Spawned)continue; // carried by a physical JobDriver
                RHFRescueCommandV124.StabilizeFreed(op,rescued);
                RHFEscortLink pair=EnsureEscort(op,rescued,map);
                if(rescued.Downed)
                {
                    // The mission's ThinkTree is the ONLY carrier job writer.
                    // Old carrier dispatch injected ordered jobs and could
                    // steal a different VIP's escort or the pod engineer.
                    Pawn carrier=pair?.Escort;
                    if(Active(carrier,map))
                    {
                        paired.Add(carrier);
                        board.Assign(carrier,RHFRoleS41.Escort,rescued,
                            board.WithdrawalCell,now);
                    }
                    board.Assign(rescued,RHFRoleS41.Hold,null,rescued.Position,now);
                    continue;
                }
                Pawn escort=pair?.Escort;
                if(!Active(escort,map))
                {
                    // Do not strand an ambulatory captive with a valid exit.
                    // Retry escort allocation on the next planner pulse.
                    board.Assign(rescued,RHFRoleS41.FollowEscort,null,board.WithdrawalCell,now);
                    TryUnescortedExitR029(op,rescued,map,board.WithdrawalCell);
                    continue;
                }
                paired.Add(escort);
                board.Assign(rescued,RHFRoleS41.FollowEscort,escort,board.WithdrawalCell,now);
                board.Assign(escort,RHFRoleS41.Escort,rescued,board.WithdrawalCell,now);
                if((rescued.Position-board.WithdrawalCell).LengthHorizontalSquared<=10 &&
                   (escort.Position-board.WithdrawalCell).LengthHorizontalSquared<=25 &&
                   (rescued.Position-escort.Position).LengthHorizontalSquared<=36)
                {
                    // RimWorld ExitMap is not an atomic pair API. Fail closed:
                    // never remove the VIP first, leaving them unescorted.
                    // Preflight both pawns, then exit the escort first.
                    if(Active(escort,map) && rescued.Spawned &&
                       !rescued.InMentalState &&
                       escort.CanReach(board.WithdrawalCell,PathEndMode.OnCell,Danger.Some) &&
                       rescued.CanReach(board.WithdrawalCell,PathEndMode.OnCell,Danger.Some))
                    {
                        RHFRescueCommandV124.MissionExit(escort);
                        if(escort.MapHeld!=map)
                        {
                            RHFRescueCommandV124.MissionExit(rescued);
                            if(rescued.MapHeld!=map)op.EscapedWithEscort++;
                            else
                            {
                                // Real escort left but the VIP did not: select
                                // another one instead of declaring success.
                                pair.Escort=null;
                                board.NextReplanTick=0;
                                board.Decision="pair exit incomplete: VIP stays on map";
                            }
                        }
                    }
                }
            }
            // A rearguard is NOT automatic. It exists only while player
            // defenders really move to catch the already escaping convoy.
            // Other mobile rescuers withdraw WITH the prisoners, not to the
            // map edge alone and then back to the prisoner in a loop.
            Pawn convoy=anchor;
            if(op.Escorts!=null)
                foreach(RHFEscortLink link in op.Escorts)
                    if(link?.Captive!=null && op.Freed?.Contains(link.Captive)==true &&
                       Active(link.Escort,map))
                    {convoy=link.Escort;break;}
            List<Pawn> chasers=remaining>0 ?
                ActivePursuers(op,map,convoy.Position,board.WithdrawalCell) :
                new List<Pawn>();
            var available=new List<Pawn>();
            foreach(Pawn soldier in op.Squad)
                if(Active(soldier,map) && !paired.Contains(soldier))
                    available.Add(soldier);
            available.Sort((a,b)=>
            {
                if(chasers.Count==0)return a.thingIDNumber.CompareTo(b.thingIDNumber);
                int ad=int.MaxValue,bd=int.MaxValue;
                foreach(Pawn enemy in chasers)
                {ad=Math.Min(ad,(a.Position-enemy.Position).LengthHorizontalSquared);
                 bd=Math.Min(bd,(b.Position-enemy.Position).LengthHorizontalSquared);}
                return ad!=bd?ad.CompareTo(bd):a.thingIDNumber.CompareTo(b.thingIDNumber);
            });
            int rearCount=remaining>0 && paired.Count>0 ?
                Math.Min(chasers.Count,Math.Max(1,available.Count/2)) : 0;
            var coverSlots=new HashSet<IntVec3>();
            for(int i=0;i<available.Count;i++)
            {
                Pawn soldier=available[i];
                if(remaining>0 && i<rearCount)
                {
                    Pawn chaser=chasers[0];int nearest=int.MaxValue;
                    foreach(Pawn enemy in chasers)
                    {
                        int d=(soldier.Position-enemy.Position).LengthHorizontalSquared;
                        if(d<nearest){nearest=d;chaser=enemy;}
                    }
                    IntVec3 cover=RearguardCell(soldier,convoy,chaser,map,coverSlots);
                    board.Assign(soldier,RHFRoleS41.Screen,chaser,
                        cover.IsValid?cover:soldier.Position,now);
                }
                else if(remaining>0)
                {
                    board.Assign(soldier,RHFRoleS41.Withdraw,null,
                        board.WithdrawalCell,now);
                }
                else
                {
                    IntVec3 destination=board.WithdrawalCell;
                    if(op.FortifyPrison && op.PodLaunchCompleted && !soldier.CanReach(destination,PathEndMode.OnCell,Danger.Deadly))
                    {
                        destination=NJRRescueExitS41.Choose(map,op,soldier);
                        if(!destination.IsValid){board.Assign(soldier,RHFRoleS41.Hold,null,soldier.Position,now);continue;}
                    }
                    board.Assign(soldier,RHFRoleS41.Withdraw,null,destination,now);
                    if((soldier.Position-destination).LengthHorizontalSquared<=10)
                        RHFRescueCommandV124.MissionExit(soldier);
                }
            }
            if(remaining==0)
            {
                if(op.AssaultAfterObjective && (op.EscapedWithEscort>0 || op.PodLaunchCompleted))
                { op.Phase=5;op.PhaseStartTick=now; }
                else
                {
                    bool anySoldier=false;
                    foreach(Pawn s in op.Squad)if(Active(s,map)){anySoldier=true;break;}
                    if(!anySoldier){op.Phase=4;op.Finished=true;board.Orders.Clear();}
                }
            }
            // Clear stale prisoner/assault jobs once, AFTER new orders exist.
            // Never interrupt a new movement job on every planner pulse.
            if(enteringWithdrawal && op.Freed!=null)
                foreach(Pawn freed in op.Freed)
                {
                    if(!Active(freed,map) || RHFCombatPlannerV125.IsCombatEmergencyJob(freed))continue;
                    Job current=freed.jobs.curJob;
                    if(current!=null && (current.def!=JobDefOf.Goto ||
                       current.targetA.Cell!=board.WithdrawalCell))
                        freed.jobs.EndCurrentJob(JobCondition.InterruptForced,false);
                }
            board.Decision="extraction; remaining="+remaining+"; escorted="+
                op.EscapedWithEscort+"; pursuers="+chasers.Count+
                "; rearguard="+rearCount;
            return true;
        }

        // The VIP is already off-map. A trapped pocket must not hold all other
        // raiders hostage to one unreachable navigator. Keep real repair workers
        // on their tasks; everyone with a proved exit proceeds independently.
        private sealed class ExitActionR065
        {
            internal Pawn Anchor;
            internal Thing Target;
            internal int HP, BestDistance, LastProgress;
            internal IntVec3 Position;
            internal bool Carried;
            internal readonly HashSet<Pawn> Actors=new HashSet<Pawn>();
            internal readonly Dictionary<Pawn,ExitTravelR065> Travel=new Dictionary<Pawn,ExitTravelR065>();
        }
        private sealed class ExitTravelR065
        {
            internal IntVec3 Goal=IntVec3.Invalid;
            internal int LastProgress;
            internal readonly HashSet<IntVec3> Visited=new HashSet<IntVec3>();
        }
        private static IntVec3 CheckTravelR065(RHFOperation op,Map map,Pawn p,IntVec3 goal,ExitActionR065 action,int now)
        {
            if(!action.Travel.TryGetValue(p,out ExitTravelR065 state))
                action.Travel.Add(p,state=new ExitTravelR065());
            if(state.Goal!=goal)
            {state.Goal=goal;state.Visited.Clear();state.LastProgress=now;}
            if(state.Visited.Add(p.Position))
            {state.LastProgress=now;if(state.Visited.Count>256){state.Visited.Clear();state.Visited.Add(p.Position);}}
            if(RHFCombatPlannerV125.IsCombatEmergencyJob(p) || p.jobs?.curJob?.def==JobDefOf.AttackMelee || p.jobs?.curJob?.def==JobDefOf.AttackStatic)
            {state.LastProgress=now;return goal;}
            if(now-state.LastProgress<900)return goal;
            IntVec3 alternative=NJRRescueExitS41.ChooseAlternateR065(map,op,p,goal);
            state.LastProgress=now;
            Log.Message("[NJR][R065][Exit] travel stalled: pawn="+p.LabelShortCap+" goal="+goal+" alternative="+alternative);
            if(!alternative.IsValid)return goal;
            state.Goal=alternative;state.Visited.Clear();state.Visited.Add(p.Position);
            return alternative;
        }
        private static readonly ConditionalWeakTable<RHFOperation,ExitActionR065> ExitActionsR065=new ConditionalWeakTable<RHFOperation,ExitActionR065>();
        private static bool RecoveryOrderR065(RHFOperation op,Map map,Pawn p,RHFOrderS41 order)
        {
            if(!Active(p,map) || order?.Objective==null || order.Objective.Destroyed)return false;
            Thing target=order.Objective;
            if(order.Role==(int)RHFRoleS41.Breach)
                return target.Spawned && target.Map==map && NJRRescueAccessR040.PermitsExit(op,target) &&
                    order.Cell.IsValid && p.CanReach(order.Cell,PathEndMode.OnCell,Danger.Deadly);
            if(order.Role==(int)RHFRoleS41.Engineer)
                return NJRRescueAccessR040.IsOwnExitStructureR054(op,target) && p.CanReach(target,PathEndMode.Touch,Danger.Deadly);
            if(order.Role==(int)RHFRoleS41.PodSupply)
                return NJRVipDebrisR045.IsDebris(target) && order.Cell.IsValid && p.CanReach(order.Cell,PathEndMode.OnCell,Danger.Deadly) &&
                    ((target.Spawned && target.Map==map && target.Position!=order.Cell && p.CanReach(target,PathEndMode.Touch,Danger.Deadly)) ||
                     p.carryTracker?.CarriedThing==target);
            return order.Role==(int)RHFRoleS41.SuppressTurret && target.Spawned && target.Map==map &&
                target is Building gun && RHFCombatPlannerV125.IsTurret(gun) && order.Cell.IsValid && p.CanReach(order.Cell,PathEndMode.OnCell,Danger.Deadly);
        }
        private static bool ExitActionCarriedR065(ExitActionR065 action)
        {
            foreach(Pawn p in action.Actors)if(p.carryTracker?.CarriedThing==action.Target)return true;
            return false;
        }
        private static int ExitActionDistanceR065(RHFOperation op,ExitActionR065 action)
        {
            int best=int.MaxValue;
            foreach(Pawn p in action.Actors)
            {
                RHFOrderS41 order=op.BoardS41.For(p,false);
                if(order==null)continue;
                IntVec3 goal=order.Role==(int)RHFRoleS41.Engineer?action.Target.Position:
                    order.Role==(int)RHFRoleS41.PodSupply && action.Target.Spawned?action.Target.Position:order.Cell;
                if(goal.IsValid)best=Math.Min(best,(p.Position-goal).LengthHorizontalSquared);
            }
            return best;
        }
        private static bool ContinueExitActionR065(RHFOperation op,Map map,List<Pawn> trapped,ExitActionR065 action,int now)
        {
            if(action.Target==null || action.Target.Destroyed || !trapped.Contains(action.Anchor))return false;
            action.Actors.RemoveWhere(p=>!RecoveryOrderR065(op,map,p,op.BoardS41.For(p,false)) || op.BoardS41.For(p,false).Objective!=action.Target);
            if(action.Actors.Count==0)return false;
            int distance=ExitActionDistanceR065(op,action);
            int hp=action.Target.HitPoints;IntVec3 position=action.Target.PositionHeld;
            bool carried=!action.Target.Spawned && ExitActionCarriedR065(action);
            // Pickup is a real transition; oscillating with a carried chunk is not.
            if(hp<action.HP || distance<action.BestDistance || carried!=action.Carried ||
               (!carried && position!=action.Position))
            {action.LastProgress=now;action.HP=hp;action.BestDistance=distance;action.Position=position;action.Carried=carried;}
            if(now-action.LastProgress<1200)return true;
            Log.Warning("[NJR][R065][Exit] no physical progress: target="+action.Target+" anchor="+action.Anchor.LabelShortCap);
            NJRRescueAccessR040.RejectExitActionR065(op,action.Target,now);
            foreach(Pawn p in action.Actors)
                if(p.jobs?.curJob!=null && !RHFCombatPlannerV125.IsCombatEmergencyJob(p))p.jobs.EndCurrentJob(JobCondition.InterruptForced,false);
            return false;
        }
        private static bool CaptureExitActionR065(RHFOperation op,Map map,Pawn anchor,ExitActionR065 action,int now)
        {
            action.Actors.Clear();action.Anchor=anchor;action.Target=null;
            foreach(Pawn p in op.Squad)
            {
                RHFOrderS41 order=op.BoardS41.For(p,false);
                if(!RecoveryOrderR065(op,map,p,order))continue;
                if(!anchor.CanReach(p.Position,PathEndMode.OnCell,Danger.Deadly) &&
                   !(order.Objective.Spawned && anchor.CanReach(order.Objective,PathEndMode.Touch,Danger.Deadly)))continue;
                if(action.Target==null)action.Target=order.Objective;
                if(order.Objective==action.Target)action.Actors.Add(p);
            }
            if(action.Target==null || action.Actors.Count==0)return false;
            action.LastProgress=now;action.HP=action.Target.HitPoints;
            action.BestDistance=ExitActionDistanceR065(op,action);action.Position=action.Target.PositionHeld;action.Carried=ExitActionCarriedR065(action);
            Log.Message("[NJR][R065][Exit] physical recovery: anchor="+anchor.LabelShortCap+" target="+action.Target+" workers="+action.Actors.Count);
            return true;
        }

        private static bool PostLaunchCohortsR053(RHFOperation op,Map map,RHFTacticalBoardS41 board,int now)
        {
            var exits=new Dictionary<Pawn,IntVec3>();var trapped=new List<Pawn>();
            var known=new List<IntVec3>();IntVec3 cachedExit=op.ExitCell;
            var tested=new List<Pawn>();
            foreach(Pawn member in op.Squad)
            {
                if(!Active(member,map))continue;
                IntVec3 exit=IntVec3.Invalid;
                RHFOrderS41 old=board.For(member,false);
                if(old!=null && old.Role==(int)RHFRoleS41.Withdraw && NJRRescueExitS41.Eligible(map,op,member,old.Cell,Danger.Deadly))exit=old.Cell;
                if(!exit.IsValid && NJRRescueExitS41.Eligible(map,op,member,cachedExit,Danger.Deadly))exit=cachedExit;
                foreach(IntVec3 c in known)if(!exit.IsValid && NJRRescueExitS41.Eligible(map,op,member,c,Danger.Deadly)){exit=c;break;}
                if(!exit.IsValid)
                {
                    bool sameFailed=false;
                    foreach(Pawn prior in tested)if(member.CanReach(prior.Position,PathEndMode.OnCell,Danger.Deadly) &&
                        prior.CanReach(member.Position,PathEndMode.OnCell,Danger.Deadly)){sameFailed=true;break;}
                    if(!sameFailed){exit=NJRRescueExitS41.Choose(map,op,member);if(!exit.IsValid)tested.Add(member);}
                    
                }
                if(exit.IsValid)exits[member]=exit;else trapped.Add(member);
                if(exit.IsValid && !known.Contains(exit))known.Add(exit);
            }
            if(known.Count>0)op.ExitCell=known[0];
            bool working=false;
            var action=ExitActionsR065.GetValue(op,_=>new ExitActionR065());
            if(trapped.Count>0)
            {
                // Search once per mutually reachable component, at the existing strategic cadence.
                // Never march toward a geometric near-edge waypoint that is NOT an actual edge.
                working=ContinueExitActionR065(op,map,trapped,action,now);
                if(!working)
                {
                    action.Actors.Clear();action.Target=null;
                    // Round-robin failed native components, not individual pawns
                    // in a single pocket. At most one full repair search per pulse.
                    Pawn isolated=tested.Count>0?tested[(now/PlanCadence)%tested.Count]:trapped[(now/PlanCadence)%trapped.Count];
                    // Reconnect to a genuinely open cohort first, otherwise prove a full repair route.
                    bool assigned=op.FortifyPrison && op.PodLaunchCompleted ?
                        NJRRescueAccessR040.TryLocalPocketR053(op,map,isolated,now) ||
                        NJRRescueAccessR040.TryExitRepairR054(op,map,isolated,now) :
                        NJRRescueAccessR040.TryExitAccess(op,map,isolated,now);
                    working=assigned && CaptureExitActionR065(op,map,isolated,action,now);
                    if(!working)NJRRescueAccessR040.Clear(op);
                }
                var occupied=new HashSet<IntVec3>();
                foreach(Pawn p in trapped)
                {
                    RHFOrderS41 order=board.For(p,false);
                    if(working && action.Actors.Contains(p) && order!=null && order.Objective==action.Target)
                    {if(order.Cell.IsValid)occupied.Add(order.Cell);continue;}
                    IntVec3 cell=p.Position;
                    if(occupied.Contains(cell))
                    {
                        IntVec3 spread=NJRRescueFormationR032.SpreadNear(p,p.Position,map,occupied,1,4,true);
                        if(spread.IsValid && !NJRPodSiteClearS41.ReservedFootprint(op,spread))cell=spread;
                    }
                    occupied.Add(cell);
                    bool changed=order==null || order.Cell!=cell || order.Role!=(int)(cell==p.Position?RHFRoleS41.Hold:RHFRoleS41.Screen);
                    board.Assign(p,cell==p.Position?RHFRoleS41.Hold:RHFRoleS41.Screen,null,cell,now);
                    if(changed && p.jobs?.curJob?.def==JobDefOf.Goto && !RHFCombatPlannerV125.IsCombatEmergencyJob(p))
                        p.jobs.EndCurrentJob(JobCondition.InterruptForced,false);
                }
            }
            else {action.Actors.Clear();action.Target=null;NJRRescueAccessR040.Clear(op);board.Barrier=null;board.Breacher=null;board.Threat=null;}
            foreach(var pair in exits)
            {
                Pawn soldier=pair.Key;IntVec3 destination=pair.Value;
                RHFOrderS41 order=board.For(soldier,false);
                if(working && action.Actors.Contains(soldier) && order!=null && order.Objective==action.Target)continue;
                destination=CheckTravelR065(op,map,soldier,destination,action,now);
                bool changed=order==null || order.Role!=(int)RHFRoleS41.Withdraw || order.Cell!=destination;
                board.Assign(soldier,RHFRoleS41.Withdraw,null,destination,now);
                if(changed && soldier.jobs?.curJob!=null && !RHFCombatPlannerV125.IsCombatEmergencyJob(soldier) &&
                   (soldier.jobs.curJob.def==JobDefOf.Goto || soldier.jobs.curJob.def==JobDefOf.Wait))soldier.jobs.EndCurrentJob(JobCondition.InterruptForced,false);
                if((soldier.Position-destination).LengthHorizontalSquared<=10)RHFRescueCommandV124.MissionExit(soldier);
            }
            op.ExitCell=known.Count>0?known[0]:IntVec3.Invalid;board.WithdrawalCell=op.ExitCell;
            bool any=false;foreach(Pawn p in op.Squad)if(Active(p,map)){any=true;break;}
            if(!any){op.Finished=true;op.Phase=4;board.Orders.Clear();}
            board.Decision="R054 post-launch: reachable="+exits.Count+" isolated="+trapped.Count+" recovery="+working;
            board.NextReplanTick=now+PlanCadence;
            return true;
        }

        // Last resort when no reachable escort can be allocated: a mobile
        // former captive at the genuine map edge may leave on their own.
        // This does not count as an escorted extraction or remove a downed pawn.
        private static void TryUnescortedExitR029(RHFOperation op,Pawn captive,Map map,IntVec3 exit)
        {
            if(!Active(captive,map) || !exit.IsValid ||
               (captive.Position-exit).LengthHorizontalSquared>10 ||
               !NJRRescueExitS41.Eligible(map,op,captive,exit,Danger.Deadly))return;
            // Require the actual edge (not just the ordinary pair staging radius).
            if(captive.Position.x>1 && captive.Position.z>1 &&
               captive.Position.x<map.Size.x-2 && captive.Position.z<map.Size.z-2)return;
            RHFRescueCommandV124.MissionExit(captive);
            if(captive.MapHeld!=map)
                Log.Message("[NJR][R029] Unescorted physical exit: "+captive.LabelShortCap);
        }
    }

    public sealed partial class RHFOperationController
    {
        internal void S41FreeTarget(Pawn captive,RHFOperation operation)
        {
            // Only the controller owns the original guest/faction side-effects.
            FreeTarget(operation,captive);
        }
    }
}
