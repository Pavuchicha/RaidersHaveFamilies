// R083: per-incident snapshot, no global tick or damage patches.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using RimWorld;
using Verse;

namespace RaidersHaveFamilies
{
    internal static class NJRDefenseSurveyR083
    {
        private sealed class Sample { internal float Sharp,Blunt,Weight; }
        private sealed class Survey
        {
            internal readonly List<Sample> Samples=new List<Sample>();
            internal readonly Dictionary<ThingDef,int> Purchases=new Dictionary<ThingDef,int>();
            internal int ExplosiveSupport;
            internal readonly Dictionary<Tuple<bool,bool,float,float>,float> EffectCache=new Dictionary<Tuple<bool,bool,float,float>,float>();
        }
        private static readonly ConditionalWeakTable<RHFStrikeParty,Survey> Surveys=new ConditionalWeakTable<RHFStrikeParty,Survey>();
        internal static void Capture(Map map,RHFStrikeParty party)
        {
            if(map==null || party==null || RHFMod.Settings?.RoleEquipment!=true || NJRForceCompositionS42.LowTech(party.Faction))return;
            Surveys.Remove(party);var survey=Surveys.GetValue(party,_=>new Survey());
            int defenders=0;
            foreach(Pawn pawn in map.mapPawns.FreeColonistsSpawned)
            {
                if(pawn==null || pawn.Dead || pawn.Downed || pawn.WorkTagIsDisabled(WorkTags.Violent))continue;
                try
                {
                    // Read the native coverage test for each actual exposed body part.
                    // One pawn contributes one unit of weight, independent of race anatomy.
                    var parts=pawn.health.hediffSet.GetNotMissingParts().Where(part=>part.depth==BodyPartDepth.Outside && part.coverageAbs>0f).ToList();
                    float total=parts.Sum(part=>part.coverageAbs);
                    if(total<=0f)continue;
                    var worn=pawn.apparel?.WornApparel;
                    foreach(BodyPartRecord part in parts)
                    {
                        float sharp=0f,blunt=0f;
                        if(worn!=null)foreach(Apparel a in worn)
                        {
                            if(a.def.apparel?.CoversBodyPart(part)!=true)continue;
                            sharp+=Math.Max(0f,a.GetStatValue(StatDefOf.ArmorRating_Sharp));
                            blunt+=Math.Max(0f,a.GetStatValue(StatDefOf.ArmorRating_Blunt));
                        }
                        survey.Samples.Add(new Sample{Sharp=sharp,Blunt=blunt,Weight=part.coverageAbs/total});
                    }
                    defenders++;
                }
                catch(Exception e){Log.Warning("[NJR][R083][Survey] "+e.Message);}
            }
            Log.Message("[NJR][R083][Survey] defenders="+defenders+" sharpMax="+(survey.Samples.Count==0?0f:survey.Samples.Max(x=>x.Sharp)).ToString("F2")+
                " bluntMax="+(survey.Samples.Count==0?0f:survey.Samples.Max(x=>x.Blunt)).ToString("F2"));
        }
        // Compare protected hit zones, not naked fingers/tails versus armor.
        // Coverage-weighted penetration adequacy is a procurement heuristic,
        // not a claim about exact CE post-armor injury probability.
        internal static bool HardArmorR086(RHFStrikeParty party)
        {
            return party!=null && Surveys.TryGetValue(party,out Survey survey) &&
                survey.Samples.Any(x=>x.Sharp>=20f || x.Blunt>=60f);
        }
        internal static float PenetrationFitR084(RHFStrikeParty party,bool ce,bool bluntDamage,float sharp,float blunt)
        {
            if(party==null || !Surveys.TryGetValue(party,out Survey s) || s.Samples.Count==0)return 1f;
            float sum=0f,total=0f,passed=0f,hard=1f,pen=bluntDamage?blunt:sharp;
            float threshold=ce?1f:.10f;
            foreach(Sample x in s.Samples)
            {
                float armor=bluntDamage?x.Blunt:x.Sharp;
                if(armor<threshold)continue;
                float ratio=Math.Max(0f,Math.Min(1f,pen/Math.Max(.01f,armor)));
                sum+=ratio*x.Weight;total+=x.Weight;hard=Math.Min(hard,ratio);
                if(pen>=armor)passed+=x.Weight;
            }
            if(total<=0f)return 1f;
            return .55f*sum/total+.25f*passed/total+.20f*hard;
        }
        internal static float Effectiveness(RHFStrikeParty party,bool ce,bool bluntDamage,float sharp,float blunt)
        {
            if(party==null || !Surveys.TryGetValue(party,out Survey s) || s.Samples.Count==0)return 1f;
            var key=Tuple.Create(ce,bluntDamage,sharp,blunt);
            if(s.EffectCache.TryGetValue(key,out float cached))return cached;
            float sum=0f,total=0f;
            foreach(Sample x in s.Samples)
            {
                float armor=bluntDamage?x.Blunt:x.Sharp,pen=bluntDamage?blunt:sharp;
                float effect=ce?(armor<=.001f?1f:Math.Max(.02f,Math.Min(1f,(pen-armor)/Math.Max(.01f,pen)))):
                    1f-.75f*Math.Max(0f,Math.Min(1f,armor-pen));
                sum+=effect*x.Weight;total+=x.Weight;
            }
            float fit=PenetrationFitR084(party,ce,bluntDamage,sharp,blunt);
            // Naked zones cannot make hollow points outrank ammunition that
            // actually has a chance against the protected parts.
            return s.EffectCache[key]=(.20f+.80f*fit)*(.25f+.75f*fit)*(.70f+.30f*sum/Math.Max(.01f,total));
        }
        internal static float Variety(RHFStrikeParty party,ThingDef def,bool heavy,bool explosive)
        {
            if(!heavy || party==null || !Surveys.TryGetValue(party,out Survey s))return 1f;
            s.Purchases.TryGetValue(def,out int count);
            // Prefer an affordable complementary support gun; no artificial ban on duplicate defs.
            return 1f/(1f+count*.65f+(explosive?s.ExplosiveSupport*.70f:0f));
        }
        internal static void Record(RHFStrikeParty party,ThingDef def,bool heavy,bool explosive)
        {
            if(!heavy || party==null || !Surveys.TryGetValue(party,out Survey s))return;
            s.Purchases.TryGetValue(def,out int count);s.Purchases[def]=count+1;if(explosive)s.ExplosiveSupport++;
        }
    }
}
