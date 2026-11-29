// R081: bounded, mission-owned ranged contact. Actual weapons/verbs deal damage.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace RaidersHaveFamilies
{
    internal static class NJRRangedContactR081
    {
        internal static bool Shooter(Pawn p)=>p?.equipment?.Primary?.def?.IsRangedWeapon==true &&
            !NJRAdaptiveLoadoutsS42.UtilityWeaponR066(p.equipment.Primary.def);
        internal static bool Melee(Pawn p)=>!Shooter(p);
        private static readonly Type CE=AccessTools.TypeByName("CombatExtended.Verb_LaunchProjectileCE");
        private static readonly Type CEProjectile=AccessTools.TypeByName("CombatExtended.ProjectileCE");
        private static readonly MethodInfo CEIgnoreDistance=CE==null?null:AccessTools.Method(CE,"GetMinCollisionDistance",new[]{typeof(float)});
        private static readonly PropertyInfo CEAmmoProjectile=CE==null?null:AccessTools.Property(CE,"Projectile");
        private static readonly PropertyInfo PrimaryVerb=AccessTools.Property(typeof(CompEquippable),"PrimaryVerb");
        private static readonly MethodInfo NativeFrom=AccessTools.Method(typeof(Verb),"CanHitTargetFrom",new[]{typeof(IntVec3),typeof(LocalTargetInfo)});
        private static Verb WeaponVerb(Pawn p)=>PrimaryVerb?.GetValue(p.equipment?.Primary?.GetComp<CompEquippable>()) as Verb;
        internal static bool Shoulder(Pawn shooter,Pawn ally,IntVec3 from,Thing target)
        {
            if(ally.Faction==null || ally.Faction!=shooter.Faction || ally==target ||
               ally.IsPrisonerOfColony || (ally.Position-target.Position).LengthHorizontalSquared==0)return false;
            int distance=(ally.Position-from).LengthHorizontalSquared;
            if(CE==null)return distance<=25;
            // CE ballistic (not instant) projectiles skip incidental collisions
            // within the verb's actual minCollisionDistance. Use only directly
            // adjacent stationary allies, and a margin for the rendered origin.
            // No exemption for unknown ammo, other projectile types or bursts
            // once the live cast-time geometry becomes unsafe.
            if(distance!=1 || ally.pather?.Moving==true || CEIgnoreDistance==null || CEAmmoProjectile==null || CEProjectile==null)return false;
            try
            {
                Verb verb=WeaponVerb(shooter);
                if(verb==null || !CE.IsInstanceOfType(verb))return false;
                ThingDef projectile=CEAmmoProjectile.GetValue(verb) as ThingDef;
                if(projectile?.projectile==null || projectile.thingClass==null || !CEProjectile.IsAssignableFrom(projectile.thingClass))return false;
                object props=projectile.projectile;
                FieldInfo instant=AccessTools.Field(props.GetType(),"isInstant");
                FieldInfo free=AccessTools.Field(props.GetType(),"alwaysFreeIntercept");
                object freeValue=free!=null?free.GetValue(props):AccessTools.Property(props.GetType(),"alwaysFreeIntercept")?.GetValue(props);
                if(instant==null || !(instant.GetValue(props) is bool ins) || ins || !(freeValue is bool intercept) || intercept)return false;
                if(NJRGroundKitR073.ProjectileBlastR085(projectile)>0f)return false;
                float targetDistance=(float)Math.Sqrt((target.Position-from).LengthHorizontalSquared)-.25f;
                if(targetDistance<=0f || !(CEIgnoreDistance.Invoke(verb,new object[]{targetDistance}) is float min))return false;
                float ax=ally.DrawPos.x-(from.x+.5f),az=ally.DrawPos.z-(from.z+.5f);
                return ax*ax+az*az<(min-.25f)*(min-.25f) && min>.25f;
            }
            catch{return false;}
        }
        internal static bool CanFireFrom(Pawn p,IntVec3 cell,Thing target)
        {
            try
            {
                Verb verb=WeaponVerb(p);
                return verb!=null && NativeFrom!=null && NativeFrom.Invoke(verb,new object[]{cell,new LocalTargetInfo(target)}) is bool allowed && allowed;
            }
            catch{return false;}
        }
        private static Job Order(JobDef def,LocalTargetInfo target,int expiry)
        {Job j=JobMaker.MakeJob(def,target);j.expiryInterval=expiry;j.checkOverrideOnExpire=true;return j;}
        private sealed class AccuracyModel
        {
            internal readonly float[] Values=new float[4];
            internal float PawnAccuracy=1f;
            internal bool Known;
            internal float SpreadSlope=.045f;
            internal AccuracyModel(Pawn p)
            {
                if(CE!=null)
                {
                    try
                    {
                        StatDef spread=DefDatabase<StatDef>.GetNamedSilentFail("ShotSpread");
                        StatDef sway=DefDatabase<StatDef>.GetNamedSilentFail("SwayFactor");
                        float degrees=spread==null?0f:Math.Max(0f,p.equipment.Primary.GetStatValue(spread));
                        float wobble=sway==null?0f:Math.Max(0f,p.equipment.Primary.GetStatValue(sway));
                        if(degrees+wobble>0f)SpreadSlope=Math.Max(.012f,Math.Min(.3f,(degrees+wobble)*(float)Math.PI/180f));
                    }
                    catch{}
                    return;
                }
                try
                {
                    string[] names={"AccuracyTouch","AccuracyShort","AccuracyMedium","AccuracyLong"};
                    for(int i=0;i<4;i++)
                    {
                        StatDef stat=DefDatabase<StatDef>.GetNamedSilentFail(names[i]);if(stat==null)return;
                        Values[i]=p.equipment.Primary.GetStatValue(stat);
                    }
                    StatDef pawnAccuracy=DefDatabase<StatDef>.GetNamedSilentFail("ShootingAccuracyPawn");
                    if(pawnAccuracy!=null)PawnAccuracy=Math.Max(.01f,Math.Min(1f,p.GetStatValue(pawnAccuracy)));
                    Known=true;
                }
                catch{}
            }
            internal float At(float distance)
            {
                // CE accuracy is ballistic, not vanilla range-interpolation.
                // Distance is a conservative proxy, not an asserted hit %.
                if(!Known)return 1f/(1f+distance*SpreadSlope);
                int i=distance>25f?2:distance>12f?1:0;
                float lo=i==0?3f:i==1?12f:25f,hi=i==0?12f:i==1?25f:40f;
                float t=Math.Max(0f,Math.Min(1f,(distance-lo)/(hi-lo)));
                return (Values[i]*(1f-t)+Values[i+1]*t)*(float)Math.Pow(PawnAccuracy,distance);
            }
        }
        private sealed class SearchState {internal int Last=-999, LastFailure=-999; internal Thing Target; internal IntVec3 Origin,TargetCell;}
        private static readonly ConditionalWeakTable<Pawn,SearchState> SearchStates=new ConditionalWeakTable<Pawn,SearchState>();
        // Directional cover estimate using actual adjacent game objects.
        // Full walls are handled separately by native line of sight.
        private static float Cover(Map map,IntVec3 at,IntVec3 toward)
        {
            float cover=0f;int dx=toward.x-at.x,dz=toward.z-at.z;
            for(int x=-1;x<=1;x++)for(int z=-1;z<=1;z++)
            {
                if(x==0 && z==0 || x*dx+z*dz<=0)continue;
                // Only the neighbours directly facing the incoming line.
                int cross=x*dz-z*dx;
                if((long)cross*cross*2>(long)dx*dx+(long)dz*dz)continue;
                IntVec3 c=at+new IntVec3(x,0,z);if(!c.InBounds(map))continue;
                foreach(Thing thing in c.GetThingList(map))
                    if(thing.def.fillPercent>0f && !(thing is Pawn))cover=Math.Max(cover,Math.Min(.95f,thing.def.fillPercent));
            }
            return cover;
        }
        private static bool Usable(Pawn p,RHFOperation op,Thing target,IntVec3 cell,float range)
        {
            Map map=p.Map;int d=(cell-target.Position).LengthHorizontalSquared;
            if(d<1 || d>range*range || !cell.InBounds(map) || !cell.Standable(map) ||
               (cell!=p.Position && cell.GetEdifice(map)!=null) || !GenSight.LineOfSight(cell,target.Position,map) ||
               RHFRescueFireDisciplineV136.UnsafeLineFrom(op,p,target,cell))return false;
            Pawn occ=cell.GetFirstPawn(map);if(occ!=null && occ!=p)return false;
            foreach(Pawn ally in op.Squad)
            {
                if(ally==null || ally==p || !ally.Spawned || ally.Map!=map || ally.Dead)continue;
                Job job=ally.jobs?.curJob;
                if(job?.def==JobDefOf.Goto && job.targetA.Cell==cell)return false;
            }
            return true;
        }
        private static float Score(Pawn p,RHFOperation op,Thing target,IntVec3 cell,AccuracyModel model)
        {
            float distance=(float)Math.Sqrt((cell-target.Position).LengthHorizontalSquared);
            float value=model.At(distance)*(1f-Cover(p.Map,target.Position,cell))*100f;
            value+=Cover(p.Map,cell,target.Position)*18f;
            // Spread around the target, but never trade a clean shot for
            // a blocked one. Existing allied positions/orders reserve sectors.
            foreach(Pawn ally in op.Squad)
            {
                if(ally==null || ally==p || !ally.Spawned || ally.Map!=p.Map || ally.Dead || ally.Downed || !Shooter(ally))continue;
                Job j=ally.jobs?.curJob;
                IntVec3 other=j?.def==JobDefOf.Goto?j.targetA.Cell:ally.Position;
                if(!other.IsValid)continue;
                int ax=cell.x-target.Position.x,az=cell.z-target.Position.z,bx=other.x-target.Position.x,bz=other.z-target.Position.z;
                long dot=(long)ax*bx+(long)az*bz;
                long a2=(long)ax*ax+(long)az*az,b2=(long)bx*bx+(long)bz*bz;
                if(dot>0 && dot*dot*2>a2*b2)value-=5f;
                if((cell-other).LengthHorizontalSquared<=2)value-=8f;
            }
            value-= (float)Math.Sqrt((cell-p.Position).LengthHorizontalSquared)*1.8f;
            return value;
        }
        internal static Job Engage(Pawn p,RHFOperation op,Thing target,bool maneuver,int radius)
        {
            if(!Shooter(p) || op?.Squad==null || p.WorkTagIsDisabled(WorkTags.Violent) || target==null || !target.Spawned || target.Destroyed || p.Map!=target.Map ||
                target is Pawn enemy && (enemy.Dead || enemy.Downed || RHFRescueFireDisciplineV136.IsProtected(op,enemy)))return null;
            if(NJRGroundKitR073.Dry(p))return NJRGroundKitR073.AlternateWeapon(p);
            float range=RHFCombatPlannerV125.WeaponRange(p);if(range<=0f)return null;
            bool current=Usable(p,op,target,p.Position,range) && NJRRescueFirebreakR034.NativeCanFire(p,target);
            // Do not throw away useful fire during withdrawal or a critical hold.
            if(!maneuver || current && Cover(p.Map,target.Position,p.Position)<.35f)return current?Order(JobDefOf.AttackStatic,target,150):null;
            // Expensive local repositioning is rate-limited; immediate shots
            // and a moving/adjacent attacker still get a new response.
            int now=Find.TickManager.TicksGame;
            SearchState state=SearchStates.GetValue(p,_=>new SearchState());
            if(state.Target==target && state.Origin==p.Position && state.TargetCell==target.Position && now-state.Last<30)
                return current?Order(JobDefOf.AttackStatic,target,150):null;
            state.Target=target;state.Origin=p.Position;state.TargetCell=target.Position;state.Last=now;
            var model=new AccuracyModel(p);
            float baseline=current?Score(p,op,target,p.Position,model):float.MinValue;
            var cells=new List<IntVec3>(12);var scores=new List<float>(12);
            int bound=Math.Min(16,Math.Max(3,radius));
            for(int x=-bound;x<=bound;x++)for(int z=-bound;z<=bound;z++)
            {
                if(x*x+z*z>bound*bound || (x==0 && z==0))continue;
                IntVec3 cell=p.Position+new IntVec3(x,0,z);
                if(!Usable(p,op,target,cell,range))continue;
                float score=Score(p,op,target,cell,model);
                // Hysteresis: a working shot beats a negligible improvement.
                if(current && score<baseline+18f)continue;
                int i=0;while(i<scores.Count && scores[i]>=score)i++;
                if(i>=12)continue;
                cells.Insert(i,cell);scores.Insert(i,score);
                if(cells.Count>12){cells.RemoveAt(12);scores.RemoveAt(12);}
            }
            foreach(IntVec3 cell in cells)
                if(CanFireFrom(p,cell,target) && p.CanReach(cell,PathEndMode.OnCell,Danger.Deadly))return Order(JobDefOf.Goto,cell,180);
            if(current)return Order(JobDefOf.AttackStatic,target,150);
            // Adjacent enemy: disengage instead of treating a rifle as a club.
            // A blocked lane with no feasible firing tile must not become melee.
            if((p.Position-target.Position).LengthHorizontalSquared<=16)
                foreach(IntVec3 offset in new[]{new IntVec3(1,0,0),new IntVec3(-1,0,0),new IntVec3(0,0,1),new IntVec3(0,0,-1),new IntVec3(1,0,1),new IntVec3(1,0,-1),new IntVec3(-1,0,1),new IntVec3(-1,0,-1)})
                {
                    IntVec3 c=p.Position+offset;
                    if(!c.InBounds(p.Map) || !c.Standable(p.Map) || c.GetEdifice(p.Map)!=null || c.GetFirstPawn(p.Map)!=null ||
                       (c-target.Position).LengthHorizontalSquared<4 ||
                       (c-target.Position).LengthHorizontalSquared<=(p.Position-target.Position).LengthHorizontalSquared ||
                       !p.CanReach(c,PathEndMode.OnCell,Danger.Deadly))continue;
                    return Order(JobDefOf.Goto,c,90);
                }
            if(now-state.LastFailure>=180)
            {
                state.LastFailure=now;
                Log.Message("[NJR][R086][NoFirePosition] pawn="+p.LabelShortCap+" weapon="+p.equipment.Primary.def.defName+
                    " target="+target.LabelShortCap+" distance2="+(p.Position-target.Position).LengthHorizontalSquared+
                    " native="+CanFireFrom(p,p.Position,target)+" unsafe="+RHFRescueFireDisciplineV136.UnsafeLine(op,p,target)+
                    " los="+GenSight.LineOfSight(p.Position,target.Position,p.Map)+" slots="+cells.Count+" dry="+NJRGroundKitR073.Dry(p));
            }
            return null;
        }
        // Scoped native reaction adapter. Leave ordinary raids and CE reload,
        // suppression, flee, hostage/critical cargo duties unchanged.
        internal static void Install(Harmony h)
        {
            Type t=AccessTools.TypeByName("RimWorld.JobGiver_ReactToCloseMeleeThreat");
            MethodInfo m=t==null?null:AccessTools.DeclaredMethod(t,"TryGiveJob",new[]{typeof(Pawn)});
            if(m==null){Log.Warning("[NJR][R081] Native melee reaction hook unavailable");return;}
            h.Patch(m,postfix:new HarmonyMethod(AccessTools.Method(typeof(NJRRangedContactR081),nameof(React))));
            Log.Message("[NJR][R081] Native melee reaction adapter installed");
        }
        private static void React(Pawn __0,ref Job __result)
        {
            Pawn p=__0;
            if(__result?.def!=JobDefOf.AttackMelee || !(__result.targetA.Thing is Pawn target) ||
               p?.Spawned!=true || !Shooter(p) || (!(p.GetLord()?.LordJob is RHFRescueLordJobV124) && !(p.GetLord()?.LordJob is RHFOffenseLordJobS41)) ||
               RHFCombatPlannerV125.IsCombatEmergencyJob(p))return;
            RHFOperation op=RHFRescueFireDisciplineV136.RescueFor(p)??RHFOffenseDirectorS41.MissionFor(p);
            if(op==null || op.Freed?.Contains(p)==true || p.carryTracker?.CarriedThing is Pawn)return;
            // The explicitly authorised prisoner self-defence remains a
            // separate melee-only contract; never shoot a neutral prisoner.
            if(target.IsPrisonerOfColony && NJRPrisonerDefenseR047.MayDefend(op,p,target))return;
            __result=Engage(p,op,target,true,12)??Order(JobDefOf.Wait,p.Position,30);
        }
    }
}
