using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RimWorld;
using Verse;

namespace RaidersHaveFamilies
{
    // Candidate membership only. Current positions, visibility and validity
    // must be rechecked by each caller. Weak map keys avoid retaining old maps.
    internal static class NJRContactIndexR067
    {
        internal sealed class Snapshot
        {
            internal int Tick=-30;
            internal readonly List<Pawn> Pawns=new List<Pawn>();
            internal readonly List<Building> Turrets=new List<Building>();
        }
        private static readonly ConditionalWeakTable<Map,Snapshot> Maps=new ConditionalWeakTable<Map,Snapshot>();
        internal static Snapshot For(Map map)
        {
            Snapshot snapshot=Maps.GetValue(map,_=>new Snapshot());
            int now=Find.TickManager.TicksGame;
            if(now>=snapshot.Tick && now-snapshot.Tick<30)return snapshot;
            snapshot.Tick=now;snapshot.Pawns.Clear();snapshot.Turrets.Clear();
            foreach(Pawn p in map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer))
                if(p!=null && p.Spawned && !p.Dead && !p.Downed)snapshot.Pawns.Add(p);
            foreach(Building b in map.listerBuildings.allBuildingsColonist)
                if(RHFCombatPlannerV125.IsTurret(b))snapshot.Turrets.Add(b);
            return snapshot;
        }
    }
}
