// S4.1-A/E: Phase 3 single-writer dispatch. Strategic orders ONLY;
// actual construction, refueling and boarding jobs come from ThinkTree.
using System;
using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace RaidersHaveFamilies
{
    internal static class RHFPodPlannerS41
    {

        // Stable owner for native work. The old nearest-pawn selector ran every
        // 90 ticks and could repeatedly interrupt builders as they moved.
        internal static bool PinnedEngineerValid(RHFOperation op,Map map,IntVec3 workCell)
        {
            Pawn p=op?.BoardS41?.PodEngineerS41;
            Thing current=null;
            if(op!=null && workCell.IsValid && workCell.InBounds(map))
                foreach(Thing t in map.thingGrid.ThingsListAt(workCell))
                    if(t.Faction==op.PodCargoOwnerFactionS311 && (t is Blueprint_Build || t is Frame)){current=t;break;}
            return p!=null && !RHFOperationController.BusyProjectR055(p,current) && op.Squad!=null && op.Squad.Contains(p) &&
                p.jobs?.curJob?.def?.defName!="NJR_MoveSealCargoR044" &&
                RHFRescuePlannerS41.ActiveForRoleS41(p,map) &&
                p.health?.capacities!=null &&
                p.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation) &&
                !p.WorkTypeIsDisabled(WorkTypeDefOf.Construction) &&
                workCell.IsValid && workCell.InBounds(map) &&
                p.CanReach(workCell,PathEndMode.Touch,Danger.Some);
        }

        internal static void RememberEngineer(RHFOperation op,Pawn engineer)
        {
            if(op?.BoardS41!=null)
                op.BoardS41.PodEngineerS41=engineer;
        }

        // R065: recover leases from the actual job, not a stale role or nominal
        // engineer. Both the pre-release and post-release dispatchers use this.
        // Only tasks on this mission's sites qualify; combat remains native.
        internal static bool ProjectJobNameR065(string name)
        {
            return name!=null && (name.Contains("Construct") || name=="FinishFrame" ||
                name=="HaulToContainer" || name=="Refuel");
        }
        internal static void KeepActiveEngineeringR065(RHFOperation op,Map map,
            RHFTacticalBoardS41 board,IEnumerable<Pawn> crew,HashSet<Pawn> used,
            HashSet<IntVec3> deliverySlots,int now,Func<Pawn,Thing,bool> wallSafe=null)
        {
            if(crew==null || op.PodLaunchCompleted || op.PodConstructionStage<1 || op.PodConstructionStage>3)return;
            var claimed=new HashSet<Thing>();
            foreach(Pawn p in crew)
            {
                if(used.Contains(p) || !RHFRescuePlannerS41.ActiveForRoleS41(p,map) ||
                   p.Faction!=op.PodCargoOwnerFactionS311 || RHFCombatPlannerV125.IsCombatEmergencyJob(p))continue;
                Job job=p.jobs?.curJob;
                string name=job?.def?.defName;
                if(ProjectJobNameR065(name))
                {
                    Thing site=null;
                    foreach(Thing t in new[]{job.targetB.Thing,job.targetC.Thing,job.targetA.Thing})
                    {
                        if(t==null || t.Destroyed || !t.Spawned || t.Map!=map || t.Faction!=op.PodCargoOwnerFactionS311)continue;
                        if((t is Blueprint_Build || t is Frame) &&
                           (t.Position==op.PodLauncherCell || t.Position==op.PodCell || op.PlannedBarricadesR055.Contains(t.Position)))
                        {site=t;break;}
                        if(name=="Refuel" && t==op.PodLauncherThing){site=t;break;}
                    }
                    if(name=="FinishFrame" && site!=null && op.PlannedBarricadesR055.Contains(site.Position) && wallSafe!=null && !wallSafe(p,site))
                    {
                        // Do not finish a wall that now closes on a VIP/worker outside.
                        p.jobs.EndCurrentJob(JobCondition.InterruptForced,false);
                        continue;
                    }
                    if(site!=null)
                    {
                        // A native delivery queue may include two wall sites. Do not
                        // revoke a live native reservation just because another worker
                        // is delivering to a different entry in that queue.
                        claimed.Add(site);
                        board.Assign(p,RHFRoleS41.Engineer,site,site.Position,now);used.Add(p);continue;
                    }
                }
                if(name=="RHF_UnloadPodCargoS41" && job.targetA.Cell.IsValid &&
                   !deliverySlots.Contains(job.targetA.Cell) && RHFPodSupplyS41.HasCargo(op,p) &&
                   RHFPodSupplyS41.CanIssueUnloadR063(op,p,job.targetA.Cell))
                {
                    deliverySlots.Add(job.targetA.Cell);
                    board.Assign(p,RHFRoleS41.PodSupply,null,job.targetA.Cell,now);used.Add(p);continue;
                }
                if(name=="NJR_MoveSealCargoR044" && job.targetA.Thing is Thing cargo &&
                   !cargo.Destroyed && job.targetB.Cell.IsValid &&
                   (p.carryTracker?.CarriedThing==cargo || (cargo.Spawned && cargo.Map==map && cargo.Position!=job.targetB.Cell)) &&
                   (op.PodCargoStacksS41?.Contains(cargo)==true || NJRVipDebrisR045.IsDebris(cargo)))
                {
                    deliverySlots.Add(job.targetB.Cell);
                    board.Assign(p,RHFRoleS41.PodSupply,cargo,job.targetB.Cell,now);used.Add(p);
                }
            }
            // Preserve a recent, executable assignment before the ThinkTree has
            // taken its job. Do not renew the age of a failed/stale assignment.
            foreach(Pawn p in crew)
            {
                if(used.Contains(p) || !RHFRescuePlannerS41.ActiveForRoleS41(p,map) ||
                   p.Faction!=op.PodCargoOwnerFactionS311 || RHFCombatPlannerV125.IsCombatEmergencyJob(p))continue;
                RHFOrderS41 prior=board.For(p,false);
                Thing site=prior?.Objective;
                if(prior?.Role!=(int)RHFRoleS41.Engineer || now-prior.ChangedTick>=60 ||
                   site==null || !site.Spawned || site.Map!=map || site.Faction!=op.PodCargoOwnerFactionS311 ||
                   claimed.Contains(site) || RHFOperationController.BusyProjectR055(p,site))continue;
                if(!(site is Blueprint_Build || site is Frame) && site!=op.PodLauncherThing)continue;
                if(site.Position!=op.PodLauncherCell && site.Position!=op.PodCell && !op.PlannedBarricadesR055.Contains(site.Position))continue;
                if(WorkJob(p,site)==null)continue;
                claimed.Add(site);used.Add(p);
                if(p.jobs?.curJob?.def==JobDefOf.Wait)p.jobs.EndCurrentJob(JobCondition.InterruptForced,false);
            }
        }

        internal static bool SiteClaimedR065(RHFTacticalBoardS41 board,HashSet<Pawn> used,Thing site)
        {
            if(site==null)return false;
            foreach(Pawn p in used)
            {
                RHFOrderS41 order=board.For(p,false);
                if(order?.Role==(int)RHFRoleS41.Engineer && order.Objective==site)return true;
            }
            return false;
        }

        private static bool HasParallelOrder(RHFTacticalBoardS41 board,Pawn primary)
        {
            foreach(RHFOrderS41 order in board.Orders)
                if(order!=null && order.Member!=primary && order.Role==(int)RHFRoleS41.Engineer)return true;
            return false;
        }

        internal static void Plan(RHFOperation op,Map map,Pawn engineer,Thing work,int now,
            Pawn fortifier=null,Thing parallelWall=null,Pawn refueler=null,Thing launcher=null,
            Pawn sealMover=null,Thing sealCargo=null,IntVec3 sealDestination=default,Func<Pawn,Thing,bool> wallSafe=null)
        {
            if(op==null || map==null || op.Phase!=3 || op.Finished)return;
            RHFTacticalBoardS41 board=op.BoardS41 ??= new RHFTacticalBoardS41();
            board.Prune(map);
            if(board.ObservedPhase!=3 || (board.PodWorkStageS41<1 && op.PodConstructionStage>=1))
            {
                board.ObservedPhase=3;
                board.LastPlanTick=0;
                board.NextReplanTick=0;
                board.Orders.Clear();
            }
            if(now<board.NextReplanTick && board.LastPlanTick>0 &&
               board.PodWorkTargetS41==work && board.PodWorkStageS41==op.PodConstructionStage &&
               fortifier==null && refueler==null && sealMover==null && !HasParallelOrder(board,engineer))
                return;
            board.PodWorkTargetS41=work;
            board.PodWorkStageS41=op.PodConstructionStage;
            board.LastPlanTick=now;
            board.NextReplanTick=now+120;
            board.Decision="Phase3 native build/load: stage "+op.PodConstructionStage;
            IntVec3 assembly=ChooseAssemblyCell(op,map);
            // Do not move the VIP's assembly point after every 120-tick plan.
            // The old nearest-cell heuristic chased its own moving target.
            RHFOrderS41 vipOrder=board.For(op.Vip,false);
            if(vipOrder!=null && vipOrder.Role==(int)RHFRoleS41.PodAssembly &&
               vipOrder.Cell.IsValid && vipOrder.Cell.InBounds(map) &&
               vipOrder.Cell.Standable(map) && op.Vip!=null &&
               !NJRPodSiteClearS41.ReservedFootprint(op,vipOrder.Cell) &&
               (!op.FortifyPrison || vipOrder.Cell==assembly) &&
               (!assembly.IsValid || assembly.GetRoom(map)==null || vipOrder.Cell.GetRoom(map)==assembly.GetRoom(map)) &&
               op.Vip.CanReach(vipOrder.Cell,PathEndMode.OnCell,Danger.Some))
                assembly=vipOrder.Cell;
            var occupied=new HashSet<Pawn>();
            var deliverySlotsR063=new HashSet<IntVec3>();
            KeepActiveEngineeringR065(op,map,board,op.Squad,occupied,deliverySlotsR063,now,wallSafe);
            // Supplies arrived in soldier inventories, NOT as spawned loot.
            // Carriers must physically travel to the build site to unpack.
            if(op.PodConstructionStage>=1 && op.PodConstructionStage<=3 && op.Squad!=null)
            for(int i=0;i<op.Squad.Count;i++)
            {
                Pawn carrier=op.Squad[i];
                if(occupied.Contains(carrier) || !RHFRescuePlannerS41.ActiveForRoleS41(carrier,map) ||
                   !RHFPodSupplyS41.HasCargo(op,carrier))continue;
                IntVec3 unload=RHFPodSupplyS41.UnloadCell(carrier,op,map,deliverySlotsR063);
                if(!unload.IsValid)continue;
                deliverySlotsR063.Add(unload);
                board.Assign(carrier,RHFRoleS41.PodSupply,null,unload,now);
                occupied.Add(carrier);
            }
            if(sealMover!=null && sealMover!=engineer && sealMover!=refueler &&
               !occupied.Contains(sealMover) && sealCargo!=null && sealDestination.IsValid)
            {
                board.Assign(sealMover,RHFRoleS41.PodSupply,sealCargo,sealDestination,now);
                occupied.Add(sealMover);
            }
            if(work is Building wall &&
               RHFCombatPlannerV125.RequiresBreach(wall))
            {
                Pawn breacher=null;
                foreach(Pawn fighter in op.Squad)
                    if(RHFRescuePlannerS41.ActiveForRoleS41(fighter,map) &&
                       fighter.health?.capacities?.CapableOf(PawnCapacityDefOf.Manipulation)==true &&
                       fighter.CanReach(wall.Position,PathEndMode.Touch,Danger.Deadly) &&
                       (breacher==null || RHFTactical.IsBreachAxe(fighter)))
                    {breacher=fighter;if(RHFTactical.IsBreachAxe(fighter))break;}
                if(breacher!=null)
                {
                    board.Assign(breacher,RHFRoleS41.Breach,wall,wall.Position,now);
                    occupied.Add(breacher);
                }
            }
            if(engineer!=null && !occupied.Contains(engineer) && !SiteClaimedR065(board,occupied,work) &&
               RHFRescuePlannerS41.ActiveForRoleS41(engineer,map) &&
               op.PodConstructionStage>=1 && op.PodConstructionStage<=4 && work!=null &&
               !(work is Building hostileWall && hostileWall.Faction==Faction.OfPlayer) &&
               work.Spawned && work.Map==map)
            {
                board.Assign(engineer,RHFRoleS41.Engineer,work,assembly,now);
                occupied.Add(engineer);
            }
            if(fortifier!=null && fortifier!=engineer && !occupied.Contains(fortifier) && !SiteClaimedR065(board,occupied,parallelWall) &&
               parallelWall!=null && parallelWall.Spawned && parallelWall.Map==map &&
               RHFRescuePlannerS41.ActiveForRoleS41(fortifier,map))
            {
                board.Assign(fortifier,RHFRoleS41.Engineer,parallelWall,assembly,now);
                occupied.Add(fortifier);
            }
            if(refueler!=null && refueler!=engineer && refueler!=fortifier && !occupied.Contains(refueler) && !SiteClaimedR065(board,occupied,launcher) &&
               launcher!=null && launcher.Spawned && launcher.Map==map &&
               RHFRescuePlannerS41.ActiveForRoleS41(refueler,map))
            {
                board.Assign(refueler,RHFRoleS41.Engineer,launcher,assembly,now);
                occupied.Add(refueler);
            }
            // The VIP may board only in the real native CompTransporter stage.
            // No external TryTakeOrderedJob or artificial removal from the map.
            if(op.Vip!=null && op.Freed!=null && op.Freed.Contains(op.Vip) &&
               op.Vip.Spawned && op.Vip.Map==map)
            {
                if(op.PodConstructionStage==4 && work!=null && work.Spawned &&
                   work.Map==map && (work as ThingWithComps)?.GetComp<CompTransporter>()!=null)
                    board.Assign(op.Vip,RHFRoleS41.BoardPod,work,assembly,now);
                else
                    board.Assign(op.Vip,RHFRoleS41.PodAssembly,null,assembly,now);
            }
            // Every OTHER liberated prisoner remains with a living escort at
            // the protected assembly point. A VIP pod cannot silently abandon
            // another rescued pawn or make that pawn take a vanilla flee job.
            if(op.Freed!=null)
            for(int i=0;i<op.Freed.Count;i++)
            {
                Pawn freed=op.Freed[i];
                if(freed==null || freed==op.Vip || freed.Dead || !freed.Spawned ||
                   freed.Map!=map)continue;
                RHFRescueCommandV124.StabilizeFreed(op,freed);
                RHFEscortLink link=RHFRescuePlannerS41.EnsureEscort(op,freed,map);
                Pawn escort=link?.Escort;
                if(!RHFRescuePlannerS41.ActiveForRoleS41(escort,map))
                {board.Assign(freed,RHFRoleS41.Hold,null,freed.Position,now);continue;}
                occupied.Add(escort);
                board.Assign(escort,RHFRoleS41.Escort,freed,assembly,now);
                board.Assign(freed,RHFRoleS41.FollowEscort,escort,assembly,now);
            }
            if(op.Squad==null)return;
            // Guard slots are distinct accessible cells; do not overwrite an
            // engineer, escort or existing physical rescue job.
            var positions=new HashSet<IntVec3>(deliverySlotsR063);
            if(assembly.IsValid)positions.Add(assembly);
            if(sealDestination.IsValid)positions.Add(sealDestination);
            ReserveWorkCellR041(engineer,work,map,positions,op);
            ReserveWorkCellR041(fortifier,parallelWall,map,positions,op);
            ReserveWorkCellR041(refueler,launcher,map,positions,op);
            for(int i=0;i<op.Squad.Count;i++)
            {
                Pawn soldier=op.Squad[i];
                if(!RHFRescuePlannerS41.ActiveForRoleS41(soldier,map) ||
                   occupied.Contains(soldier))continue;
                RHFOrderS41 previous=board.For(soldier,false);
                IntVec3 cell=IntVec3.Invalid;
                // A stable interior guard slot is a tactical position, not
                // a continuously moving waypoint calculated from current feet.
                if(previous!=null && previous.Role==(int)RHFRoleS41.Screen &&
                   ValidGuardCell(previous.Cell,op,map,positions) &&
                   assembly.IsValid && (previous.Cell-assembly).LengthHorizontalSquared<=144 &&
                   previous.Cell.GetRoom(map)==assembly.GetRoom(map) &&
                   soldier.CanReach(previous.Cell,PathEndMode.OnCell,Danger.Some))
                {cell=previous.Cell;positions.Add(cell);}
                else cell=GuardCell(soldier,assembly,map,positions,op);
                if(cell.IsValid)
                    board.Assign(soldier,RHFRoleS41.Screen,null,cell,now);
                else board.Assign(soldier,RHFRoleS41.Hold,null,soldier.Position,now);
            }
        }

        // The VIP must never be ordered INTO the pod blueprint/launcher footprint.
        // Wait near the assembly point in a real, standable, reachable cell.
        private static IntVec3 ChooseAssemblyCell(RHFOperation op,Map map)
        {
            Pawn vip=op?.Vip;
            IntVec3 site=op!=null && op.PodCell.IsValid ? op.PodCell :
                op!=null ? op.PodLauncherCell : IntVec3.Invalid;
            if(!site.IsValid || !site.InBounds(map))
                return vip!=null && vip.Spawned ? vip.Position : IntVec3.Invalid;
            if(vip==null || !vip.Spawned || vip.Map!=map)return site;
            // Pod assembly is LOCAL. Searching all map cells and calling
            // VIP.CanReach for most of them every 120 ticks caused TPS loss.
            IntVec3 best=IntVec3.Invalid;
            Room siteRoom=site.GetRoom(map)??op.PodLauncherCell.GetRoom(map);
            HashSet<IntVec3> sealPocket=RHFPodSupplyS41.SealPocketR044(op);
            HashSet<IntVec3> future=RHFPodSupplyS41.DeferredPocketR058(op);
            // Get the rescued pawn to the inside of the future wall as soon as
            // it can cross. Never wait for launcher completion to stage the VIP.
            if(op.PodConstructionStage<=3 && future!=null && op.DeferredSealClearR057.IsValid)
            {
                IntVec3 preferred=IntVec3.Invalid;int bestCost=int.MaxValue;
                foreach(IntVec3 c in future)
                {
                    if((c-site).LengthHorizontalSquared>25 || !c.Standable(map) || c.GetEdifice(map)!=null ||
                       c==op.DeferredSealClearR057 || (sealPocket!=null && !sealPocket.Contains(c)) || NJRPodSiteClearS41.ReservedFootprint(op,c))continue;
                    int cost=(c-site).LengthHorizontalSquared*10+(c-vip.Position).LengthHorizontalSquared;
                    if(cost>=bestCost || !vip.CanReach(c,PathEndMode.OnCell,Danger.Some))continue;
                    preferred=c;bestCost=cost;
                }
                if(preferred.IsValid)return preferred;
            }
            if(op.FortifyPrison && op.Freed?.Contains(vip)==true && sealPocket!=null && !sealPocket.Contains(vip.Position))
                for(int d=0;d<4;d++)
                {
                    IntVec3 stand=RHFObjectiveRouteV128.CardinalR044(op.PodCell,d);
                    if(vip.Position==stand && stand!=op.BarricadeCell && stand.Standable(map) &&
                       !NJRPodSiteClearS41.ReservedFootprint(op,stand))return stand;
                }
            if(op.FortifyPrison)
            {
                // A pad footprint can have no Room or belong to a different
                // region; choose the actual native reachable boarding side.
                int localScore=int.MaxValue;
                for(int d=0;d<4;d++)
                {
                    IntVec3 stand=RHFObjectiveRouteV128.CardinalR044(site,d);
                    if(!stand.InBounds(map) || !stand.Standable(map) || stand.GetEdifice(map)!=null ||
                       NJRPodSiteClearS41.ReservedFootprint(op,stand) || stand==op.BarricadeCell ||
                       (sealPocket!=null && !sealPocket.Contains(stand)) || !vip.CanReach(stand,PathEndMode.OnCell,Danger.Some))continue;
                    int cost=(stand-vip.Position).LengthHorizontalSquared;
                    if(cost<localScore){localScore=cost;best=stand;}
                }
                if(best.IsValid)return best;
            }
            int score=int.MaxValue;
            for(int x=Math.Max(0,site.x-10);x<=Math.Min(map.Size.x-1,site.x+10);x++)
            for(int z=Math.Max(0,site.z-10);z<=Math.Min(map.Size.z-1,site.z+10);z++)
            {
                IntVec3 cell=new IntVec3(x,0,z);
                if(!cell.Standable(map) || cell.GetEdifice(map)!=null ||
                   (op.FortifyPrison && (cell==op.BarricadeCell || (sealPocket!=null && !sealPocket.Contains(cell)))) ||
                   InFootprint(cell,op.PodLauncherCell,
                       DefDatabase<ThingDef>.GetNamedSilentFail("PodLauncher"),
                       NJRPodSiteClearS41.RotationFor(op.PodLauncherCell,op.PodCell)) ||
                   InFootprint(cell,op.PodCell,
                       DefDatabase<ThingDef>.GetNamedSilentFail("TransportPod")) ||
                   !vip.CanReach(cell,PathEndMode.OnCell,Danger.Some))continue;
                int candidate=(site-cell).LengthHorizontalSquared*4+
                    (vip.Position-cell).LengthHorizontalSquared+
                    (siteRoom!=null && cell.GetRoom(map)!=siteRoom?10000:0);
                if(candidate<score){best=cell;score=candidate;}
            }
            return best.IsValid ? best : vip.Position;
        }

        private static bool InFootprint(IntVec3 cell,IntVec3 origin,ThingDef def,Rot4 rotation=default)
        {
            return origin.IsValid && def!=null &&
                NJRPodSiteClearS41.Contains(cell,origin,def,rotation);
        }

        private static void ReserveWorkCellR041(Pawn pawn,Thing target,Map map,HashSet<IntVec3> occupied,RHFOperation op)
        {
            if(pawn==null || target==null || !target.Spawned)return;
            IntVec3 best=IntVec3.Invalid;int score=int.MaxValue;
            foreach(IntVec3 tile in GenAdj.OccupiedRect(target.Position,target.Rotation,target.def.size))
            foreach(IntVec3 dir in GenAdj.CardinalDirections)
            {
                IntVec3 c=tile+dir;
                if(!ValidGuardCell(c,op,map,occupied) || !pawn.CanReach(c,PathEndMode.OnCell,Danger.Some))continue;
                int n=(pawn.Position-c).LengthHorizontalSquared;
                if(n<score){best=c;score=n;}
            }
            if(best.IsValid)occupied.Add(best);
        }
        private static bool ValidGuardCell(IntVec3 cell,RHFOperation op,Map map,
            HashSet<IntVec3> occupied)
        {
            HashSet<IntVec3> pocket=RHFPodSupplyS41.SealPocketR044(op);
            if(pocket!=null && !pocket.Contains(cell))return false;
            return cell.IsValid && cell.InBounds(map) && cell.Standable(map) &&
                cell.GetEdifice(map)==null && !occupied.Contains(cell) && !op.ReservedSealR069(cell) && cell!=op.BarricadeCell &&
                cell!=op.DeferredSealClearR057 && !op.PlannedBarricadesR055.Contains(cell) &&
                !InFootprint(cell,op.PodLauncherCell,
                    DefDatabase<ThingDef>.GetNamedSilentFail("PodLauncher"),
                    NJRPodSiteClearS41.RotationFor(op.PodLauncherCell,op.PodCell)) &&
                !InFootprint(cell,op.PodCell,
                    DefDatabase<ThingDef>.GetNamedSilentFail("TransportPod"));
        }

        private static IntVec3 GuardCell(Pawn pawn,IntVec3 anchor,Map map,
            HashSet<IntVec3> occupied,RHFOperation op)
        {
            if(!anchor.IsValid || !anchor.InBounds(map) || pawn==null)
                return IntVec3.Invalid;
            Room siteRoom=anchor.GetRoom(map);
            Room startRoom=pawn.Position.GetRoom(map);
            IntVec3 best=IntVec3.Invalid;
            int bestScore=int.MaxValue;
            // Stable guard positions inside a tactical perimeter. Searching
            // an entire map in nested rings multiplied the problem by squad size.
            for(int radius=1;radius<=12;radius++)
            for(int dx=-radius;dx<=radius;dx++)
            for(int dz=-radius;dz<=radius;dz++)
            {
                if(Math.Max(Math.Abs(dx),Math.Abs(dz))!=radius)continue;
                IntVec3 cell=anchor+new IntVec3(dx,0,dz);
                if(!ValidGuardCell(cell,op,map,occupied))continue;
                Room room=cell.GetRoom(map);
                bool atSite=siteRoom!=null && room==siteRoom;
                if(!atSite && room!=startRoom && !(op.FortifyPrison && RHFPodSupplyS41.SealPocketR044(op)?.Contains(cell)==true))continue;
                int dist=(pawn.Position-cell).LengthHorizontalSquared;
                int score=(atSite?0:12000)+dist*3+radius*5;
                if(op.FortifyPrison)
                    for(int dx2=-1;dx2<=1;dx2++)for(int dz2=-1;dz2<=1;dz2++)
                    {
                        IntVec3 near=cell+new IntVec3(dx2,0,dz2);
                        if(!near.InBounds(map))continue;
                        Pawn other=near.GetFirstPawn(map);
                        if(other!=null && other.IsPrisonerOfColony && op.Targets?.Contains(other)!=true)score+=100;
                    }
                if(score>=bestScore)continue;
                if(!pawn.CanReach(cell,PathEndMode.OnCell,Danger.Some))continue;
                best=cell;bestScore=score;
            }
            if(best.IsValid)occupied.Add(best);
            return best;
        }

        internal static Job WorkJob(Pawn pawn,Thing site)
        {
            if(pawn==null || site==null || !site.Spawned || pawn.Map!=site.Map ||
               pawn.Downed || pawn.InMentalState ||
               pawn.health?.capacities==null ||
               !pawn.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation))return null;
            RHFOperation mission=RHFRescuePlannerS41.MissionFor(pawn.Map,pawn);
            if(mission!=null && mission.Phase==3 && mission.PodConstructionStage==4 &&
               mission.PodVehicleThing==site &&
               NJRPodRoofS41.NeedsWork(pawn.Map,site.Position))
            {
                JobDef roof=DefDatabase<JobDef>.GetNamedSilentFail("NJR_RemovePodRoofS41");
                return roof!=null ? JobMaker.MakeJob(roof,site.Position) : null;
            }
            if(!(site is Blueprint_Build) && !(site is Frame))
            {
                CompRefuelable fuel=(site as ThingWithComps)?.GetComp<CompRefuelable>();
                if(fuel==null || fuel.IsFull)return null;
            }
            string[] names=site is Blueprint_Build ?
                new[]{"ConstructDeliverResourcesToBlueprints"} :
                site is Frame ?
                new[]{"ConstructDeliverResourcesToFrames","ConstructFinishFrames"} :
                new[]{"Refuel"};
            for(int i=0;i<names.Length;i++)
            {
                WorkGiverDef def=DefDatabase<WorkGiverDef>.GetNamedSilentFail(names[i]);
                if(!(def?.Worker is WorkGiver_Scanner giver))continue;
                try
                {
                    if(names[i]=="Refuel" && !giver.HasJobOnThing(pawn,site,true))continue;
                    Job result=giver.JobOnThing(pawn,site,true);
                    if(result!=null)
                    {
                        if(result.def?.defName=="FinishFrame" && mission!=null && mission.FortifyPrison &&
                           mission.PlannedBarricadesR055.Contains(site.Position))
                        {
                            var controller=pawn.Map.GetComponent<RHFOperationController>();
                            if(controller?.SafeActiveWallR065(mission,pawn,site)!=true)
                            {
                                IntVec3 inside=controller==null?IntVec3.Invalid:controller.WallWorkCellR075(mission,pawn,site);
                                if(inside.IsValid && inside!=pawn.Position)
                                {Job move=JobMaker.MakeJob(JobDefOf.Goto,inside);move.expiryInterval=120;return move;}
                                continue;
                            }
                        }
                        if(result.targetA.IsValid && !pawn.CanReserve(result.targetA))continue;
                        if(result.targetB.IsValid && !pawn.CanReserve(result.targetB))continue;
                        return result;
                    }
                }
                catch(Exception e)
                { Log.Warning("[RHF S41][Native work] "+names[i]+": "+e.Message); }
            }
            return null;
        }

        internal static void ResetAfterFallback(RHFOperation op)
        {
            RHFTacticalBoardS41 board=op?.BoardS41;
            if(board==null)return;
            board.Orders.Clear();
            board.PodWorkTargetS41=null;
            board.PodWorkStageS41=-1;
            board.PodEngineerS41=null;
            board.LastPlanTick=0;
            board.NextReplanTick=0;
            board.ObservedPhase=-1;
            board.Decision="Native pod aborted: ground escort replan required";
        }
    }
}
