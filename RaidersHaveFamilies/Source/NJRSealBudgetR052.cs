using System;
using System.Collections.Generic;
using RimWorld;
using Verse;
using UnityEngine;

namespace RaidersHaveFamilies
{
    internal static class NJRSealBudgetR052
    {
        private static bool Finite(float value)=>!float.IsNaN(value) && !float.IsInfinity(value) && value>0f;
        private sealed class Material
        {
            public ThingDef Stuff;
            public int Units,Count;
            public float Cost,Mass,Score;
        }
        // Forecast regular fighter equivalents after the launcher/pod/fuel
        // expense. This is a procurement estimate, not a forced roster size.
        // Two seals minimum; one per two projected carriers, no eight-wall cap.
        internal static int DesiredCount(int projectedCrew)=>Math.Max(2,projectedCrew/2+projectedCrew%2);
        internal static bool Plan(RHFOperation op,RHFStrikeParty party,float fixedKitCost,float available,int? exactCountR069=null,bool previewR069=false)
        {
            ThingDef wall=ThingDefOf.Wall;
            if(party?.Faction?.def==null || wall==null || !wall.MadeFromStuff || wall.CostStuffCount<=0 || wall.stuffCategories==null)return false;
            float points=party.Points;
            bool exact=op.PreplannedSealsR069 || exactCountR069.HasValue;
            if(exact && (exactCountR069??op.SealTargetsR069.Count)==0)return true;
            float discretionary=exact?available:Math.Min(points*0.10f,available);
            if(!Finite(discretionary))return false;
            float ordinary=NJRForceStrengthR017.RegularCombatCost(party.Faction);
            int projectedCrew=Math.Max(NJRForceStrengthR017.RequiredMembers(party),
                Mathf.FloorToInt(Math.Max(0f,points-fixedKitCost-Math.Min(points*0.10f,available))/ordinary));
            int desired=exactCountR069??(op.PreplannedSealsR069?op.SealTargetsR069.Count:DesiredCount(projectedCrew));
            // Provisional wall cargo allowance scales with expected manpower.
            // NativeIssueSupplies still validates actual MassUtility capacity.
            float maxMass=3f*projectedCrew;
            var choices=new List<Material>();
            int rejectedTech=0,rejectedRecipe=0,rejectedBudget=0,maxCount=0;
            foreach(ThingDef stuff in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                if(stuff==null || !stuff.IsStuff || stuff.category!=ThingCategory.Item || stuff.stackLimit<=0 ||
                   stuff.stuffProps?.categories==null || stuff.MadeFromStuff)continue;
                if(!stuff.stuffProps.categories.Exists(c=>wall.stuffCategories.Contains(c)))continue;
                // A declared technology above the faction's level is ineligible.
                // Unspecified tech is not proof of scarcity or unavailability.
                if(stuff.techLevel>party.Faction.def.techLevel){rejectedTech++;continue;}
                try
                {
                    float unitCost=0f,unitMass=0f;int units=0;bool valid=true;
                    foreach(ThingDefCountClass item in wall.CostListAdjusted(stuff,errorOnNullStuff:false))
                    {
                        if(item?.thingDef==null || item.count<=0 || item.thingDef.stackLimit<=0 || item.thingDef.MadeFromStuff ||
                           item.thingDef.techLevel>party.Faction.def.techLevel)
                        {valid=false;break;}
                        float price=item.thingDef.BaseMarketValue,mass=item.thingDef.GetStatValueAbstract(StatDefOf.Mass);
                        if(!Finite(price) || !Finite(mass)){valid=false;break;}
                        unitCost+=item.count*price;unitMass+=item.count*mass;
                        if(item.thingDef==stuff)units+=item.count;
                    }
                    float hp=wall.GetStatValueAbstract(StatDefOf.MaxHitPoints,stuff);
                    float work=wall.GetStatValueAbstract(StatDefOf.WorkToBuild,stuff);
                    if(!valid || units<=0 || !Finite(unitCost) || !Finite(unitMass) || !Finite(hp) || !Finite(work))
                    {rejectedRecipe++;continue;}
                    // Compute affordable count in O(1) for each def rather than
                    // rescanning every mod material for every potential wall.
                    float candidateMass=exact?3f*Math.Max(NJRForceStrengthR017.RequiredMembers(party),Mathf.FloorToInt(Math.Max(0f,points-fixedKitCost-desired*unitCost)/ordinary)):maxMass;
                    int count=Math.Min(desired,Mathf.FloorToInt(Math.Min(discretionary/unitCost,candidateMass/unitMass)));
                    if(count<(exact?desired:2)){rejectedBudget++;continue;}
                    float cost=count*unitCost,weight=count*unitMass;
                    if(cost>discretionary || weight>candidateMass){rejectedBudget++;continue;}
                    // Prefer strong, quick walls; the same score no longer
                    // deterministically selects one def in every operation.
                    float score=hp/(Mathf.Pow(Math.Max(1f,work),0.35f)*Mathf.Pow(Math.Max(1f,unitCost),0.25f)*Mathf.Pow(Math.Max(1f,unitMass),0.15f));
                    if(!Finite(score)){rejectedRecipe++;continue;}
                    maxCount=Math.Max(maxCount,count);
                    choices.Add(new Material{Stuff=stuff,Units=units,Count=count,Cost=cost,Mass=weight,Score=score});
                }
                catch(Exception){rejectedRecipe++;} // malformed optional mod definition
            }
            // Quantity remains important, but do not force a cheap material
            // when a comparable stronger alternative can equip most of the crew.
            int minCount=exact?desired:Math.Max(2,Mathf.CeilToInt(maxCount*0.80f));
            choices.RemoveAll(x=>x.Count<minCount);
            foreach(Material m in choices)m.Score*=m.Count/(float)maxCount;
            choices.Sort((a,b)=>b.Score.CompareTo(a.Score));
            if(choices.Count==0)
            {
                if(!previewR069)Log.Warning("[NJR][R064][SealPlan] no funded material faction="+party.Faction.Name+
                    " requested="+desired+" allowance="+discretionary+" tech="+rejectedTech+
                    " recipe="+rejectedRecipe+" budgetOrMass="+rejectedBudget);
                return false;
            }
            // Only near-optimal candidates compete. No blacklist of Bioferrite,
            // no requirement to select objectively bad material for variety.
            if(previewR069)return true;
            float best=choices[0].Score,total=0f;
            foreach(Material m in choices)if(m.Score>=best*0.65f)total+=Mathf.Pow(m.Score/best,2f);
            float pick=Rand.Value*total;
            Material chosen=choices[0];
            foreach(Material m in choices)
            {
                if(m.Score<best*0.65f)break;
                chosen=m;pick-=Mathf.Pow(m.Score/best,2f);if(pick<=0f)break;
            }
            op.SealStuffR052=chosen.Stuff;op.SealCountR052=chosen.Count;
            op.SealUnitsR052=chosen.Units;op.SealCostR052=chosen.Cost;
            var top=new List<string>();
            for(int i=0;i<Math.Min(8,choices.Count);i++)
                top.Add(choices[i].Stuff.defName+":"+choices[i].Score.ToString("F2")+":"+choices[i].Cost.ToString("F1"));
            Log.Message("[NJR][R064][SealPlan] faction="+party.Faction.Name+" projectedCrew="+projectedCrew+
                " requested="+desired+" bought="+chosen.Count+" stuff="+chosen.Stuff.defName+
                " unitsPerWall="+chosen.Units+" cost="+chosen.Cost.ToString("F1")+" mass="+chosen.Mass.ToString("F1")+
                " allowance="+discretionary.ToString("F1")+" massLimit="+maxMass.ToString("F1")+
                " rejectedTech="+rejectedTech+" rejectedRecipe="+rejectedRecipe+" rejectedBudgetOrMass="+rejectedBudget+
                " alternatives="+string.Join(",",top));
            return true;
        }
    }
}
