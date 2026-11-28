// S4.1-A/O: no instant spawned supplies. A mission carrier walks to the
// assembly point and physically drops only the pre-issued stacks from its
// inventory. Native vanilla WorkGivers then haul them into the enemy's frame.
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RimWorld;
using Verse;
using Verse.AI;

namespace RaidersHaveFamilies
{
    internal static class RHFPodSupplyS41
    {
        private sealed class SealStateR044
        {internal IntVec3 Wall=IntVec3.Invalid;internal HashSet<IntVec3> Pocket;internal IntVec3 Deferred=IntVec3.Invalid;internal HashSet<IntVec3> DeferredPocket;}
        private static readonly ConditionalWeakTable<RHFOperation,SealStateR044> SealStatesR044=new ConditionalWeakTable<RHFOperation,SealStateR044>();
        internal static void RememberSealPocketR044(RHFOperation op,IntVec3 wall,HashSet<IntVec3> pocket)
        {var state=SealStatesR044.GetValue(op,_=>new SealStateR044());state.Wall=wall;state.Pocket=pocket;}
        internal static HashSet<IntVec3> SealPocketR044(RHFOperation op)
        {
            return op!=null && op.FortifyPrison && op.BarricadeCell.IsValid &&
                SealStatesR044.TryGetValue(op,out SealStateR044 state) && state.Wall==op.BarricadeCell?state.Pocket:null;
        }
        internal static void RememberDeferredR058(RHFOperation op,IntVec3 wall,HashSet<IntVec3> pocket)
        {var state=SealStatesR044.GetValue(op,_=>new SealStateR044());state.Deferred=wall;state.DeferredPocket=pocket;}
        internal static HashSet<IntVec3> DeferredPocketR058(RHFOperation op)
        {return op!=null && op.DeferredSealClearR057.IsValid && SealStatesR044.TryGetValue(op,out SealStateR044 state) && state.Deferred==op.DeferredSealClearR057?state.DeferredPocket:null;}
        internal static bool SafeCargoCellR058(RHFOperation op,Map map,IntVec3 c)
        {
            if(!c.InBounds(map) || !c.Standable(map) || c.GetEdifice(map)!=null || c.GetFirstBuilding(map)!=null ||
               op.ReservedSealR069(c) || c==op.BarricadeCell || c==op.DeferredSealClearR057 || op.PlannedBarricadesR055.Contains(c) || NJRPodSiteClearS41.ReservedFootprint(op,c))return false;
            bool n=SolidSupplySideR044(map,c+IntVec3.North),s=SolidSupplySideR044(map,c+IntVec3.South);
            bool e=SolidSupplySideR044(map,c+IntVec3.East),w=SolidSupplySideR044(map,c+IntVec3.West);
            if((n&&s)||(e&&w))return false;
            for(int d=0;d<4;d++)
            {IntVec3 near=RHFObjectiveRouteV128.CardinalR044(c,d);if(near.InBounds(map) && near.GetEdifice(map) is Building_Door)return false;}
            return true;
        }
        // Retry state is per operation and pawn, not global. It is deliberately
        // transient: a reload may retry once, but never creates a tight loop.
        private sealed class DeliveryRetryR063
        {
            internal int RetryAt, BadCellUntil;
            internal IntVec3 BadCell=IntVec3.Invalid;
        }
        private static readonly ConditionalWeakTable<RHFOperation,Dictionary<Pawn,DeliveryRetryR063>> RetriesR063 =
            new ConditionalWeakTable<RHFOperation,Dictionary<Pawn,DeliveryRetryR063>>();
        private static DeliveryRetryR063 RetryR063(RHFOperation op,Pawn pawn,bool create)
        {
            if(op==null || pawn==null)return null;
            if(!RetriesR063.TryGetValue(op,out var all))
            {
                if(!create)return null;
                all=RetriesR063.GetValue(op,_=>new Dictionary<Pawn,DeliveryRetryR063>());
            }
            if(!all.TryGetValue(pawn,out var state) && create)
            {state=new DeliveryRetryR063();all.Add(pawn,state);}
            return state;
        }
        internal static bool DeliveryPhaseR063(RHFOperation op,Pawn pawn)
        {
            return op!=null && pawn?.Spawned==true && !pawn.Dead && !pawn.Downed &&
                !op.Finished && !op.PodLaunchCompleted && pawn.Faction!=null &&
                pawn.Faction==op.PodCargoOwnerFactionS311 && !pawn.Faction.IsPlayer &&
                (op.Phase==3 || (op.Phase==1 && op.TryPod && op.FortifyPrison)) &&
                op.PodConstructionStage>=1 && op.PodConstructionStage<=3;
        }
        private static bool CoolingR063(RHFOperation op,Pawn pawn)
        {return (RetryR063(op,pawn,false)?.RetryAt??0)>Find.TickManager.TicksGame;}
        private static bool BadCellR063(RHFOperation op,Pawn pawn,IntVec3 cell)
        {
            var state=RetryR063(op,pawn,false);
            return state!=null && state.BadCell==cell && state.BadCellUntil>Find.TickManager.TicksGame;
        }
        private static bool DeliveryCellR063(RHFOperation op,Map map,IntVec3 cell)
        {
            if(map==null || !cell.InBounds(map) || !cell.Standable(map) ||
               NJRPodSiteClearS41.ReservedFootprint(op,cell) || cell.GetEdifice(map)!=null ||
               cell==op.BarricadeCell || cell==op.DeferredSealClearR057 || op.PlannedBarricadesR055.Contains(cell))return false;
            var pocket=SealPocketR044(op);
            return (!op.FortifyPrison || SafeCargoCellR058(op,map,cell)) && (pocket==null || pocket.Contains(cell));
        }
        // A direct placement can reject a cell with an incompatible/full item
        // stack. Pick one physically admissible stack, not every def at once.
        private static Thing CargoForCellR063(RHFOperation op,Pawn pawn,IntVec3 cell)
        {
            if(!HasCargo(op,pawn) || pawn.Map==null || !cell.InBounds(pawn.Map))return null;
            var contents=pawn.Map.thingGrid.ThingsListAt(cell);
            foreach(Thing item in op.PodCargoStacksS41)
            {
                if(item==null || item.Destroyed || !pawn.inventory.innerContainer.Contains(item))continue;
                bool blocked=false;
                foreach(Thing ground in contents)
                    if(ground.def.category==ThingCategory.Item &&
                       (!ground.CanStackWith(item) || ground.def.stackLimit-ground.stackCount<item.stackCount))
                    {blocked=true;break;}
                if(!blocked)return item;
            }
            return null;
        }
        internal static bool CanIssueUnloadR063(RHFOperation op,Pawn pawn,IntVec3 cell)
        {
            return DeliveryPhaseR063(op,pawn) && HasCargo(op,pawn) && !CoolingR063(op,pawn) &&
                !BadCellR063(op,pawn,cell) && DeliveryCellR063(op,pawn.Map,cell) && CargoForCellR063(op,pawn,cell)!=null;
        }
        internal static void FailedDeliveryR063(RHFOperation op,Pawn pawn,IntVec3 cell,string reason)
        {
            if(!DeliveryPhaseR063(op,pawn) || !HasCargo(op,pawn) || CoolingR063(op,pawn))return;
            int now=Find.TickManager.TicksGame;
            var state=RetryR063(op,pawn,true);
            state.RetryAt=now+90;state.BadCell=cell;state.BadCellUntil=now+300;
            if(op.BoardS41!=null)op.BoardS41.NextReplanTick=0;
            Log.Message("[NJR][R063][Cargo] rejected pawn="+pawn.LabelShortCap+" cell="+cell+" reason="+reason+" retry="+state.RetryAt);
        }
        internal static Job UnloadJobR063(RHFOperation op,Pawn pawn,IntVec3 cell,JobDef def)
        {
            if(def==null || !DeliveryPhaseR063(op,pawn) || !HasCargo(op,pawn) || CoolingR063(op,pawn))return null;
            if(BadCellR063(op,pawn,cell))return null;
            if(!CanIssueUnloadR063(op,pawn,cell))
            {FailedDeliveryR063(op,pawn,cell,"order invalidated");return null;}
            return JobMaker.MakeJob(def,cell);
        }
        private static int InventoryUnitsR063(RHFOperation op,Pawn pawn)
        {
            if(op?.PodCargoStacksS41==null || pawn?.inventory?.innerContainer==null)return 0;
            var unique=new HashSet<Thing>();int count=0;
            foreach(Thing item in op.PodCargoStacksS41)
                if(item!=null && !item.Destroyed && unique.Add(item) && pawn.inventory.innerContainer.Contains(item))count+=item.stackCount;
            return count;
        }
        internal static bool HasCargo(RHFOperation op,Pawn pawn)
        {
            if(op?.PodCargoStacksS41==null || pawn?.inventory?.innerContainer==null)
                return false;
            for(int i=0;i<op.PodCargoStacksS41.Count;i++)
            {
                Thing item=op.PodCargoStacksS41[i];
                if(item!=null && !item.Destroyed &&
                   pawn.inventory.innerContainer.Contains(item))return true;
            }
            return false;
        }

        internal static IntVec3 UnloadCell(Pawn pawn,RHFOperation op,Map map,HashSet<IntVec3> allocated=null)
        {
            if(!DeliveryPhaseR063(op,pawn) || map==null || pawn.Map!=map ||
               !HasCargo(op,pawn) || CoolingR063(op,pawn) || !op.PodLauncherCell.IsValid)return IntVec3.Invalid;
            Job active=pawn.jobs?.curJob;
            if(active?.def?.defName=="RHF_UnloadPodCargoS41" &&
               (allocated==null || !allocated.Contains(active.targetA.Cell)) && CanIssueUnloadR063(op,pawn,active.targetA.Cell))return active.targetA.Cell;
            IntVec3 center=op.PodLauncherCell;
            HashSet<IntVec3> pocket=SealPocketR044(op);
            HashSet<IntVec3> future=DeferredPocketR058(op);
            Room siteRoom=op.PodCell.GetRoom(map)??center.GetRoom(map);
            IntVec3 best=IntVec3.Invalid;int score=int.MaxValue;
            for(int radius=op.FortifyPrison?1:2;radius<=7;radius++)
            for(int dx=-radius;dx<=radius;dx++)
            for(int dz=-radius;dz<=radius;dz++)
            {
                if(Math.Max(Math.Abs(dx),Math.Abs(dz))!=radius)continue;
                IntVec3 c=center+new IntVec3(dx,0,dz);
                // Delivery stacks must never block the actual physical
                // launcher/pod footprints while the engineer is building.
                if((allocated!=null && allocated.Contains(c)) || NJRPodSiteClearS41.ReservedFootprint(op,c) ||
                   (c==op.BarricadeCell || c==op.DeferredSealClearR057 || op.PlannedBarricadesR055.Contains(c)) || (pocket!=null && !pocket.Contains(c)) ||
                   !c.InBounds(map) || !c.Standable(map) ||
                   c.GetEdifice(map)!=null)continue;
                if(op.FortifyPrison && !SafeCargoCellR058(op,map,c))continue;
                if(!DeliveryCellR063(op,map,c) || BadCellR063(op,pawn,c) || CargoForCellR063(op,pawn,c)==null || !pawn.CanReserve(c) || !pawn.CanReach(c,PathEndMode.OnCell,Danger.Some))continue;
                int candidate=(future!=null && !future.Contains(c)?30000:0)+(pawn.Position-c).LengthHorizontalSquared+
                    (siteRoom!=null && c.GetRoom(map)!=siteRoom?10000:0)+radius*radius*2+
                    (op.FortifyPrison && center.Roofed(map) && !c.Roofed(map)?10000:0);
                if(candidate<score){best=c;score=candidate;}
            }
            if(!best.IsValid)FailedDeliveryR063(op,pawn,IntVec3.Invalid,"no safe receiving cell");
            return best;
        }

        private static bool SolidSupplySideR044(Map map,IntVec3 c)
        {return c.InBounds(map) && c.GetEdifice(map)!=null && !(c.GetEdifice(map) is Building_Door) && !c.Standable(map);}
        internal static bool Unload(RHFOperation op,Pawn carrier)
        {
            if(!DeliveryPhaseR063(op,carrier) || !HasCargo(op,carrier))return false;
            if(op.FortifyPrison && !SafeCargoCellR058(op,carrier.Map,carrier.Position))return false;
            if(!DeliveryCellR063(op,carrier.Map,carrier.Position))return false;
            Thing selected=CargoForCellR063(op,carrier,carrier.Position);
            if(selected==null)return false;
            int before=InventoryUnitsR063(op,carrier);
            int delivered=0;
            ThingOwner inventory=carrier.inventory.innerContainer;
            for(int i=0;i<op.PodCargoStacksS41.Count;i++)
            {
                Thing item=op.PodCargoStacksS41[i];
                if(item!=selected || item.Destroyed || !inventory.Contains(item))continue;
                int units=item.stackCount;
                if(inventory.TryDrop(item,carrier.Position,carrier.Map,
                    ThingPlaceMode.Direct,out Thing dropped) && dropped!=null && dropped.Spawned && dropped.Map==carrier.Map && dropped.Position==carrier.Position)
                {
                    // Item refs survive a normal drop, but vanilla can merge
                    // into an existing ground stack. Keep the actual reference.
                    delivered+=units;
                    for(int k=0;k<op.PodCargoStacksS41.Count;k++)
                        if(op.PodCargoStacksS41[k]==item)op.PodCargoStacksS41[k]=dropped;
                    if(op.PodSteel==item)op.PodSteel=dropped;
                    if(op.PodSteelExtra==item)op.PodSteelExtra=dropped;
                    if(op.PodComponents==item)op.PodComponents=dropped;
                    if(op.PodFuelStacksS311!=null)
                    for(int j=0;j<op.PodFuelStacksS311.Count;j++)
                        if(op.PodFuelStacksS311[j]==item)
                            op.PodFuelStacksS311[j]=dropped;
                    break;
                }
            }
            int removed=before-InventoryUnitsR063(op,carrier);
            if(delivered<=0 || removed<=0)return false;
            if(RetriesR063.TryGetValue(op,out var retries))retries.Remove(carrier);
            if(op.BoardS41!=null)op.BoardS41.NextReplanTick=0;
            Log.Message("[NJR][R063][Cargo] delivered pawn="+carrier.LabelShortCap+" cell="+carrier.Position+" units="+removed);
            return true;
        }
        private sealed class MoveRetryR065
        {internal int RetryAt, Until;internal Thing Item;internal IntVec3 Cell;}
        private static readonly ConditionalWeakTable<RHFOperation,Dictionary<Pawn,MoveRetryR065>> MoveRetriesR065=new ConditionalWeakTable<RHFOperation,Dictionary<Pawn,MoveRetryR065>>();
        internal static bool MoveAllowedR065(RHFOperation op,Pawn pawn,Thing item,IntVec3 cell)
        {
            if(op==null || pawn?.Map==null || item==null || !item.Spawned || item.Map!=pawn.Map || item.Position==cell || !cell.InBounds(pawn.Map) || !cell.Standable(pawn.Map))return false;
            if(!pawn.CanReserve(item) || !pawn.CanReserve(cell))return false;
            if(!MoveRetriesR065.TryGetValue(op,out var states) || !states.TryGetValue(pawn,out var state))return true;
            int now=Find.TickManager.TicksGame;
            return now>=state.RetryAt && (now>=state.Until || state.Item!=item || state.Cell!=cell);
        }
        internal static void MarkMoveFailedR065(RHFOperation op,Pawn pawn,Thing item,IntVec3 cell)
        {
            if(op==null || pawn==null)return;
            int now=Find.TickManager.TicksGame;
            var states=MoveRetriesR065.GetValue(op,_=>new Dictionary<Pawn,MoveRetryR065>());
            if(states.TryGetValue(pawn,out var old) && now<old.RetryAt)return;
            states[pawn]=new MoveRetryR065{RetryAt=now+90,Until=now+300,Item=item,Cell=cell};
            if(op.BoardS41!=null)op.BoardS41.NextReplanTick=0;
            Log.Message("[NJR][R065][Move] failed physical move pawn="+pawn.LabelShortCap+" target="+item+" cell="+cell);
        }
    }

    public sealed class JobDriver_RHFPodCargoS41 : JobDriver
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            RHFOperation op=pawn.Map==null?null:RHFRescuePlannerS41.MissionFor(pawn.Map,pawn);
            IntVec3 cell=job.targetA.Cell;
            if(!RHFPodSupplyS41.CanIssueUnloadR063(op,pawn,cell) || !pawn.Reserve(job.GetTarget(TargetIndex.A),job,1,-1,null,errorOnFailed))
            {RHFPodSupplyS41.FailedDeliveryR063(op,pawn,cell,"reservation or validation failed");return false;}
            return true;
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOn(() => pawn.Dead || pawn.Downed || pawn.Map==null ||
                !RHFPodSupplyS41.DeliveryPhaseR063(RHFRescuePlannerS41.MissionFor(pawn.Map,pawn),pawn));
            yield return Toils_Goto.GotoCell(TargetIndex.A,PathEndMode.OnCell);
            yield return Toils_General.DoAtomic(() =>
            {
                RHFOperation op=RHFRescuePlannerS41.MissionFor(pawn.Map,pawn);
                if(pawn.Position==job.targetA.Cell && RHFPodSupplyS41.Unload(op,pawn))return;
                RHFPodSupplyS41.FailedDeliveryR063(op,pawn,job.targetA.Cell,"zero physical delivery or stale phase/cell");
                EndJobWith(JobCondition.Incompletable);
            });
        }
    }
    public sealed class JobDriver_NJRMoveSealCargoR044 : JobDriver
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            RHFOperation op=pawn.Map==null?null:RHFRescuePlannerS41.MissionFor(pawn.Map,pawn);
            if(job.targetA.Thing!=null && job.targetA.Thing.Spawned && job.targetA.Thing.Position!=job.targetB.Cell &&
               RHFPodSupplyS41.MoveAllowedR065(op,pawn,job.targetA.Thing,job.targetB.Cell) && MayCarryR047(op,NJRVipDebrisR045.IsDebris(job.targetA.Thing)) &&
               pawn.Reserve(job.GetTarget(TargetIndex.A),job,1,-1,null,errorOnFailed) &&
               pawn.Reserve(job.GetTarget(TargetIndex.B),job,1,-1,null,errorOnFailed))return true;
            RHFPodSupplyS41.MarkMoveFailedR065(op,pawn,job.targetA.Thing,job.targetB.Cell);return false;
        }
        private static bool MayCarryR047(RHFOperation op,bool debris)
        {return op!=null && ((op.Phase==3 && !op.PodLaunchCompleted && op.PodConstructionStage<4) || (op.FortifyPrison && ((op.Phase==1 && (debris || op.TryPod)) || (debris && NJRRescueAccessR040.FortifiedWithdrawalR075(op)))));}

        protected override IEnumerable<Toil> MakeNewToils()
        {
            Thing original=job.targetA.Thing;
            bool debris=NJRVipDebrisR045.IsDebris(original);
            this.FailOn(() => pawn.Dead || pawn.Downed || pawn.Map==null ||
                !MayCarryR047(RHFRescuePlannerS41.MissionFor(pawn.Map,pawn),debris));
            yield return Toils_Goto.GotoThing(TargetIndex.A,PathEndMode.ClosestTouch);
            this.FailOnDestroyedOrNull(TargetIndex.A);
            yield return Toils_Haul.StartCarryThing(TargetIndex.A);
            // Track split stacks immediately, even if CE interrupts the haul.
            yield return Toils_General.DoAtomic(() =>
            {
                RHFOperation op=RHFRescuePlannerS41.MissionFor(pawn.Map,pawn);
                Thing carried=pawn.carryTracker?.CarriedThing;
                if(op==null || carried==null || debris)return;
                if(!op.PodCargoStacksS41.Contains(carried))op.PodCargoStacksS41.Add(carried);
                if(carried.def==ThingDefOf.Chemfuel && !op.PodFuelStacksS311.Contains(carried))op.PodFuelStacksS311.Add(carried);
            });
            yield return Toils_Goto.GotoCell(TargetIndex.B,PathEndMode.OnCell);
            yield return Toils_General.DoAtomic(() =>
            {
                RHFOperation op=RHFRescuePlannerS41.MissionFor(pawn.Map,pawn);
                if(op==null || pawn.carryTracker?.CarriedThing==null || pawn.Position!=job.targetB.Cell ||
                   (debris && !NJRVipDebrisR045.SafeDrop(op,pawn.Map,job.targetB.Cell,pawn)) ||
                   !pawn.carryTracker.TryDropCarriedThing(job.targetB.Cell,ThingPlaceMode.Direct,out Thing dropped) ||
                   dropped==null || !dropped.Spawned || dropped.Map!=pawn.Map || dropped.Position!=job.targetB.Cell || pawn.carryTracker.CarriedThing!=null)
                {
                    RHFPodSupplyS41.MarkMoveFailedR065(op,pawn,original,job.targetB.Cell);
                    EndJobWith(JobCondition.Incompletable);return;
                }
                if(op.BoardS41!=null)op.BoardS41.NextReplanTick=0;
                if(debris)
                {
                    NJRVipDebrisR045.Completed(op,original,dropped);
                    Log.Message("[NJR][R046] physically cleared drop debris "+dropped.Position);
                    return;
                }
                if(!op.PodCargoStacksS41.Contains(dropped))op.PodCargoStacksS41.Add(dropped);
                if(original!=null && (original.Destroyed || !original.Spawned))
                {
                    if(op.PodSteel==original)op.PodSteel=dropped;
                    if(op.PodSteelExtra==original)op.PodSteelExtra=dropped;
                    if(op.PodComponents==original)op.PodComponents=dropped;
                }
                if(dropped.def==ThingDefOf.Chemfuel && !op.PodFuelStacksS311.Contains(dropped))op.PodFuelStacksS311.Add(dropped);
                Log.Message("[NJR][R044][Fortify] moved mission cargo "+dropped+" to "+dropped.Position);
            });
        }
    }

}
