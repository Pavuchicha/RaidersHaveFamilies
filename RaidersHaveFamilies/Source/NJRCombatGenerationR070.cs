// R070: one-shot mission-only generation. Native PawnKinds, gene/backstory
// constraints and CE-owned weapon/ammunition remain authoritative.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using Verse;
using UnityEngine;
using RimWorld.Planet;

namespace RaidersHaveFamilies
{
    internal static partial class NJRCombatGenerationR070
    {
        private sealed class Profile {internal bool Engineer,Applied; internal float Quota;}
        private static readonly ConditionalWeakTable<Pawn,Profile> Profiles=new ConditionalWeakTable<Pawn,Profile>();
        private static object Read(object o,string key)
        {
            if(o==null)return null;
            try{return AccessTools.Field(o.GetType(),key)?.GetValue(o) ?? AccessTools.Property(o.GetType(),key)?.GetValue(o);}
            catch{return null;}
        }
        private static bool Flag(object o,string key)=>Read(o,key) is bool b && b;
        private static IEnumerable Entries(object o,string key)=>Read(o,key) as IEnumerable ?? Array.Empty<object>();
        private static float Number(object v,float fallback=0f)
        {try{return v==null?fallback:Convert.ToSingle(v);}catch{return fallback;}}
        private static bool Fresh(Pawn p,RHFStrikeParty party)=>p!=null && p.Faction==party?.Faction &&
            p.RaceProps?.Humanlike==true && p.skills!=null && !p.Spawned && !p.IsWorldPawn() && !p.Dead;
        private static bool Engineer(Pawn p)=>p?.skills!=null && !p.WorkTypeIsDisabled(WorkTypeDefOf.Construction) &&
            p.health?.capacities?.CapableOf(PawnCapacityDefOf.Manipulation)==true;
        private static int Skill(Pawn p,SkillDef def)=>p?.skills?.GetSkill(def)?.Level??0;
        internal static float GearRemaining(RHFStrikeParty party)=>Math.Max(0f,party.LoadoutBudgetS42-party.LoadoutSpentS42-
            Math.Max(0f,party.ProfileBudgetR070-party.ProfileSpentR070));
        private static float ProfileRemaining(RHFStrikeParty party)=>Math.Max(0f,Math.Min(party.ProfileBudgetR070-party.ProfileSpentR070,
            party.LoadoutBudgetS42-party.LoadoutSpentS42));
        private static void Charge(RHFStrikeParty party,Profile plan,float price)
        {party.ProfileSpentR070+=price;party.LoadoutSpentS42+=price;plan.Quota=Math.Max(0f,plan.Quota-price);}
        internal static void Prepare(RHFOperation op,RHFStrikeParty party,List<Pawn> pawns)
        {
            if(op==null || party?.Faction==null || pawns==null || !party.Attempted || op.Parties==null || !op.Parties.Contains(party))return;
            var fresh=pawns.FindAll(p=>Fresh(p,party) && !Profiles.TryGetValue(p,out _));
            if(fresh.Count==0)return;
            if(!NJRForceCompositionS42.LowTech(party.Faction) && RHFMod.Settings?.RoleEquipment==true && fresh.Count==pawns.Count)
            {
                float spent=0f;
                foreach(Pawn p in pawns)if(p?.Faction==party.Faction)spent+=Math.Max(0f,p.kindDef?.combatPower??0f);
                float spare=Math.Max(0f,party.Points-party.PodCostR060-party.SupplyBudget-party.AnimalBudgetS42-party.LoadoutBudgetS42-spent);
                if(spare>=8f){party.LoadoutBudgetS42+=spare;party.ProfileBudgetR070+=spare*0.5f;}
            }
            if(party.Role==(int)RHFStrikeRole.Rescue && RHFMod.Settings?.RoleEquipment==true && !NJRForceCompositionS42.LowTech(party.Faction))
            {
                int desired=pawns.Count>=12?2:1;
                int actual=pawns.FindAll(p=>p?.Faction==party.Faction && RHFTactical.IsBreachAxe(p)).Count;
                fresh.Sort((a,b)=>SapperRank(b).CompareTo(SapperRank(a)));
                foreach(Pawn p in fresh)
                {
                    if(actual>=desired)break;
                    if(!RHFTactical.IsBreachAxe(p) && RHFTactical.IssueBreachAxe(p,party))actual++;
                }
            }
            if(RHFMod.Settings?.RoleEquipment==true)
            {
                var candidates=fresh.Where(p=>!RHFTactical.IsBreachAxe(p)&&Engineer(p)).OrderByDescending(p=>Skill(p,SkillDefOf.Construction)).ToList();
                int count=(party.Drop && op.TryPod && party.Role==(int)RHFStrikeRole.Rescue || party.Siege)?Math.Min(candidates.Count,pawns.Count>=7?3:2):0;
                var builders=new HashSet<Pawn>(candidates.Take(count));
                NJRGroundKitR073.JointPrepareR088(party,fresh,builders);
                foreach(Pawn p in fresh)Profiles.Add(p,new Profile{Engineer=builders.Contains(p),Applied=true,Quota=0f});
                return;
            }
            NJRGroundKitR073.Prepare(party,fresh);
            if(!NJRForceCompositionS42.LowTech(party.Faction) && party.Points>=4500f)
            {
                float implantBudget=GearRemaining(party)*0.30f;
                foreach(Pawn p in fresh)
                    if(implantBudget>0f)implantBudget-=TryImplantR070(p,party,implantBudget);
            }
            var engineers=fresh.FindAll(p=>!RHFTactical.IsBreachAxe(p) && Engineer(p));
            engineers.Sort((a,b)=>Skill(b,SkillDefOf.Construction).CompareTo(Skill(a,SkillDefOf.Construction)));
            int n=(party.Drop && op.TryPod && party.Role==(int)RHFStrikeRole.Rescue || party.Siege)?Math.Min(engineers.Count,pawns.Count>=7?3:2):0;
            // Allocate WHOLE affordable training steps before splitting the reserve.
            // With 80 points / 12 soldiers, ten soldiers get one paid step,
            // rather than twelve impossible quotas of 6.67.
            float pool=ProfileRemaining(party);
            int steps=Mathf.FloorToInt(pool/8f),each=steps/fresh.Count,extraSteps=steps%fresh.Count;
            int order=0;
            var prioritized=new List<Pawn>();
            for(int i=0;i<n;i++)prioritized.Add(engineers[i]);
            foreach(Pawn p in fresh)if(!prioritized.Contains(p))prioritized.Add(p);
            foreach(Pawn p in prioritized)
            {
                int index=engineers.IndexOf(p);
                float quota=8f*(each+(order++<extraSteps?1:0));
                Profiles.Add(p,new Profile{Engineer=index>=0 && index<n,Quota=quota});
            }
            Log.Message("[NJR][R070][Profiles] new="+fresh.Count+" engineers="+n+" profileReserve="+party.ProfileBudgetR070.ToString("F1"));
        }
        // Use a real available operation recipe and its body-part restrictions.
        // No magical free hediffs, no replacement of existing implants.
        private static float TryImplantR070(Pawn pawn,RHFStrikeParty party,float allowance)
        {
            try
            {
                bool ranged=pawn.equipment?.Primary?.def?.IsRangedWeapon==true;
                string[] preferred=ranged?new[]{"BionicEye","BionicLeg"}:new[]{"BionicArm","BionicLeg"};
                foreach(string key in preferred)
                {
                    ThingDef item=DefDatabase<ThingDef>.GetNamedSilentFail(key);
                    if(item==null || item.techLevel>party.Faction.def.techLevel || item.BaseMarketValue<=0f ||
                       item.BaseMarketValue>Math.Min(allowance,GearRemaining(party)))continue;
                    foreach(object raw in Entries(pawn.def,"AllRecipes"))
                    {
                        if(!(raw is RecipeDef recipe))continue;
                        HediffDef hd=Read(recipe,"addsHediff") as HediffDef;
                        if(hd==null || Read(hd,"spawnThingOnRemoved")!=item)continue;
                        var fixedParts=Entries(recipe,"appliedOnFixedBodyParts").Cast<object>().ToList();
                        foreach(BodyPartRecord part in pawn.health.hediffSet.GetNotMissingParts())
                        {
                            if(!fixedParts.Contains(part.def))continue;
                            bool occupied=false;
                            foreach(Hediff old in pawn.health.hediffSet.hediffs)
                            {
                                if(old.Part==null)continue;
                                if(old.Part==part){occupied=true;break;}
                                for(BodyPartRecord ancestor=old.Part.parent;ancestor!=null;ancestor=ancestor.parent)
                                    if(ancestor==part){occupied=true;break;}
                                for(BodyPartRecord ancestor=part.parent;ancestor!=null;ancestor=ancestor.parent)
                                    if(ancestor==old.Part){occupied=true;break;}
                                if(occupied)break;
                            }
                            if(occupied)continue;
                            Hediff implant=HediffMaker.MakeHediff(hd,pawn,part);
                            pawn.health.AddHediff(implant,part);
                            if(!pawn.health.hediffSet.hediffs.Contains(implant))continue;
                            party.LoadoutSpentS42+=item.BaseMarketValue;
                            Log.Message("[NJR][R070][Implant] "+pawn.LabelShortCap+" "+key+" paid="+item.BaseMarketValue);
                            return item.BaseMarketValue;
                        }
                    }
                }
            }
            catch(Exception ex){Log.Warning("[NJR][R070][Implant] "+ex.Message);}
            return 0f;
        }
        private static int SapperRank(Pawn p)=>(p.equipment?.Primary?.def?.IsMeleeWeapon==true?1000:0)+Skill(p,SkillDefOf.Melee)*25-Skill(p,SkillDefOf.Construction)*50;
        internal static void MarkSupplement(RHFOperation op,RHFStrikeParty party,Pawn pawn)
        {if(op!=null && Fresh(pawn,party) && !Profiles.TryGetValue(pawn,out _))
            {
                if(RHFMod.Settings?.RoleEquipment==true)
                {NJRGroundKitR073.JointPrepareR088(party,new List<Pawn>{pawn},new HashSet<Pawn>());Profiles.Add(pawn,new Profile{Quota=0f,Applied=true});}
                else Profiles.Add(pawn,new Profile{Quota=0f});
            }}
        internal static bool PreparedR079(Pawn pawn)=>pawn!=null && Profiles.TryGetValue(pawn,out _);
        internal static void ReprofileSapperR079(Pawn pawn,RHFStrikeParty party)
        {
            if(pawn==null || !Profiles.TryGetValue(pawn,out Profile plan) || !plan.Applied || !RHFTactical.IsBreachAxe(pawn))return;
            SetSkill(pawn,SkillDefOf.Shooting,1);SetSkill(pawn,SkillDefOf.Melee,Mathf.Clamp(Skill(pawn,SkillDefOf.Melee),7,12));
            plan.Engineer=false;plan.Quota=0f;Traits(pawn,party,plan,false);
            Log.Message("[NJR][R079][LateSapper] "+pawn.LabelShortCap+" shooting="+Skill(pawn,SkillDefOf.Shooting)+" melee="+Skill(pawn,SkillDefOf.Melee));
        }
        // Limit detection is opt-in evidence from the actual loaded mods or a relevant
        // patched SkillRecord method. Never force private levelInt past vanilla 20.
        private static bool? Extended;
        private static bool ExtendedSkills()
        {
            if(Extended.HasValue)return Extended.Value;
            bool detected=false;
            foreach(var mod in LoadedModManager.RunningModsListForReading)
            {
                string id=(mod?.PackageId??"").ToLowerInvariant();
                if(id.Contains("endlessgrowth") || id.Contains("insaneskills"))detected=true;
            }
            foreach(string name in new[]{"get_Level","set_Level","Learn"})
            foreach(MethodInfo m in AccessTools.GetDeclaredMethods(typeof(SkillRecord)))
                if(m.Name==name)
                {
                    var info=Harmony.GetPatchInfo(m);
                    if(info==null)continue;
                    foreach(string owner in info.Owners)
                    {
                        string id=owner.ToLowerInvariant();
                        if(id.Contains("endlessgrowth") || id.Contains("insaneskills") || id.Contains("skillcap") || id.Contains("uncappedskill"))detected=true;
                    }
                }
            Extended=detected;return detected;
        }
        // Read the result after the real, possibly Harmony-patched setter. Unknown
        // cap extensions are not guessed; a detected mod may still clamp a skill.
        private static int SetSkill(Pawn pawn,SkillDef def,int target)
        {
            SkillRecord r=pawn.skills.GetSkill(def);
            if(r==null || r.TotallyDisabled)return 0;
            int allowed=target>20 && !ExtendedSkills()?20:target;
            r.Level=allowed;
            return r.Level;
        }
        private sealed class Candidate {internal TraitDef Def;internal int Degree;internal float Score;}
        // Stat metadata from ALL loaded TraitDefs, not a list of vanilla traits.
        // Conservative: unknown scripted effects do not qualify on their own.
        private static float CombatDirection(string stat,bool ranged,bool engineer)
        {
            switch(stat)
            {
                case "IncomingDamageFactor":case "PainShockThresholdFactor": // pain shock threshold itself: see below
                case "AimingDelayFactor":case "RangedCooldownFactor":case "MeleeCooldownFactor":
                case "StaggerDurationFactor":case "Suppressability":case "SuppressionSensitivity":
                    if(stat=="PainShockThresholdFactor")return 1f;
                    if(stat=="AimingDelayFactor" || stat=="RangedCooldownFactor")return ranged?-1f:0f;
                    if(stat=="MeleeCooldownFactor")return ranged?0f:-1f;
                    return -1f;
                case "ShootingAccuracyPawn":case "ShootingAccuracy":case "AimingAccuracy":case "SightsEfficiency":return ranged?1f:0f;
                case "MeleeHitChance":case "MeleeDodgeChance":case "MeleeDamageFactor":case "MeleeArmorPenetration":return ranged?0f:1f;
                case "ConstructionSpeed":case "ConstructSuccessChance":return engineer?1f:0f;
                case "MoveSpeed":case "ArmorRating_Sharp":case "ArmorRating_Blunt":case "ArmorRating_Heat":
                case "PainShockThreshold":case "InjuryHealingFactor":case "CarryingCapacity":return 1f;
                default:return 0f;
            }
        }
        private static float Score(object degree,bool ranged,bool engineer)
        {
            float positive=0f;
            foreach(string list in new[]{"statOffsets","statFactors"})foreach(object entry in Entries(degree,list))
            {
                string name=(Read(entry,"stat") as StatDef)?.defName??"";
                float sign=CombatDirection(name,ranged,engineer);
                float amount=Number(Read(entry,"value"),list=="statFactors"?1f:0f)-(list=="statFactors"?1f:0f);
                if(sign*amount<-.00001f)return 0f;
                positive+=Math.Max(0f,sign*amount);
            }
            foreach(object entry in Entries(degree,"skillGains"))
            {
                SkillDef skill=Read(entry,"skill") as SkillDef ?? Read(entry,"Key") as SkillDef;
                float value=Number(Read(entry,"amount")??Read(entry,"Value"));
                bool relevant=skill==(ranged?SkillDefOf.Shooting:SkillDefOf.Melee) || (engineer && skill==SkillDefOf.Construction);
                if(relevant && value<0f)return 0f;
                if(relevant)positive+=Math.Max(0f,value)*.05f;
            }
            return positive;
        }
        private static bool ProtectedTrait(Pawn pawn,Trait trait)
        {
            if(Flag(trait,"Forced") || Flag(trait,"forced") || Read(trait,"sourceGene")!=null || Read(trait,"SourceGene")!=null)return true;
            foreach(object entry in Entries(pawn.kindDef,"forcedTraits"))
                if(Read(entry,"def")==trait.def || Read(entry,"trait")==trait.def)return true;
            // Backstory-forced traits may be required by a race/faction mod.
            foreach(string age in new[]{"Childhood","Adulthood"})foreach(object entry in Entries(Read(pawn.story,age),"forcedTraits"))
                if(Read(entry,"def")==trait.def || Read(entry,"trait")==trait.def)return true;
            return false;
        }
        private static bool Conflict(TraitDef a,TraitDef b)
        {
            if(a==b)return true;
            foreach(object item in Entries(a,"conflictingTraits"))if(item==b)return true;
            foreach(object item in Entries(b,"conflictingTraits"))if(item==a)return true;
            try{var m=AccessTools.Method(typeof(TraitDef),"ConflictsWith",new[]{typeof(TraitDef)});return m!=null && (bool)m.Invoke(a,new object[]{b});}catch{return true;}
        }
        private static readonly Dictionary<int,List<Candidate>> TraitCache=new Dictionary<int,List<Candidate>>();
        private static List<Candidate> Candidates(bool ranged,bool engineer)
        {
            int key=(ranged?1:0)+(engineer?2:0);
            if(TraitCache.TryGetValue(key,out var found))return found;
            var choices=new List<Candidate>();
            foreach(TraitDef def in DefDatabase<TraitDef>.AllDefsListForReading)
            foreach(object degree in Entries(def,"degreeDatas"))
            {
                float score=Score(degree,ranged,engineer);
                if(score<=0f || Flag(def,"disabled"))continue;
                choices.Add(new Candidate{Def=def,Degree=(int)Number(Read(degree,"degree")),Score=score});
            }
            choices.Sort((a,b)=>b.Score.CompareTo(a.Score));TraitCache[key]=choices;return choices;
        }
        private static object Data(Trait trait)
        {
            object data=Read(trait,"CurrentData")??Read(trait,"currentData");if(data!=null)return data;
            int degree=(int)Number(Read(trait,"Degree")??Read(trait,"degree"));
            foreach(object entry in Entries(trait.def,"degreeDatas"))if((int)Number(Read(entry,"degree"))==degree)return entry;
            return null;
        }
        private static void NotifyTraitsR079(Pawn pawn)
        {
            try{AccessTools.Method(pawn.GetType(),"Notify_DisabledWorkTypesChanged",Type.EmptyTypes)?.Invoke(pawn,null);}catch{}
            try{if(pawn.skills!=null)AccessTools.Method(pawn.skills.GetType(),"Notify_SkillDisablesChanged",Type.EmptyTypes)?.Invoke(pawn.skills,null);}catch{}
        }
        private static void Traits(Pawn pawn,RHFStrikeParty party,Profile plan,bool ranged)
        {
            var set=pawn.story?.traits;if(set==null)return;
            // Do not mutate mandatory genes or backstories; remove only ordinary
            // generated noncombat traits through TraitSet's own API.
            MethodInfo remove=AccessTools.GetDeclaredMethods(set.GetType()).FirstOrDefault(m=>m.Name=="RemoveTrait" &&
                m.GetParameters().Length>=1 && m.GetParameters()[0].ParameterType==typeof(Trait) &&
                m.GetParameters().Skip(1).All(p=>p.ParameterType==typeof(bool) || p.IsOptional));
            int kept=0,free=0;
            foreach(Trait t in new List<Trait>(set.allTraits))
            {
                if(ProtectedTrait(pawn,t))
                {kept++;Log.Message("[NJR][R079][TraitProtected] "+pawn.LabelShortCap+" "+t.def.defName);continue;}
                if(Score(Data(t),ranged,plan.Engineer)>0f){kept++;continue;}
                if(remove!=null)
                {
                    var args=new object[remove.GetParameters().Length];args[0]=t;
                    for(int i=1;i<args.Length;i++)args[i]=remove.GetParameters()[i].HasDefaultValue?remove.GetParameters()[i].DefaultValue:false;
                    remove.Invoke(set,args);
                }
                else if(!pawn.IsWorldPawn())set.allTraits.Remove(t); // generated mission pawn only
                if(!set.allTraits.Contains(t)){free++;NotifyTraitsR079(pawn);}
                else {kept++;Log.Warning("[NJR][R079][TraitRetained] "+pawn.LabelShortCap+" "+t.def.defName); }
            }
            int target=Math.Max(kept,Math.Max(1,Math.Min(2,kept+free))); // no extra free slots beyond native roster
            var choices=Candidates(ranged,plan.Engineer);
            int extra=0;
            foreach(Candidate c in choices)
            {
                bool paid=kept>=target;
                if(paid && (extra>=3 || plan.Quota<35f || ProfileRemaining(party)<35f || NJRForceCompositionS42.LowTech(party.Faction)))break;
                bool conflict=false;
                foreach(Trait old in set.allTraits)if(Conflict(c.Def,old.def)){conflict=true;break;}
                if(conflict)continue;
                // Do not acquire work-disabling traits for a military pawn.
                if(Read(c.Def,"disabledWorkTags") is WorkTags tags && (tags&(WorkTags.Violent|WorkTags.ManualDumb|WorkTags.ManualSkilled))!=0)continue;
                var trait=new Trait(c.Def,c.Degree);
                set.GainTrait(trait);
                if(!set.allTraits.Contains(trait))continue;
                kept++;
                if(paid){Charge(party,plan,35f);extra++;}
            }
        }
        internal static NJRGroundKitR073.PurchaseR088 TrainingOfferR088(Pawn pawn,RHFStrikeParty party,bool engineer,HashSet<string> rejected)
        {
            if(pawn.skills==null)return null;
            float funds=Math.Max(0f,party.LoadoutBudgetS42-party.LoadoutSpentS42);
            bool ranged=pawn.equipment?.Primary?.def?.IsRangedWeapon==true;
            var main=ranged?SkillDefOf.Shooting:SkillDefOf.Melee;
            var skills=new List<SkillDef>{main};if(engineer)skills.Add(SkillDefOf.Construction);
            NJRGroundKitR073.PurchaseR088 best=null;
            foreach(SkillDef def in skills)
            {
                SkillRecord rec=pawn.skills.GetSkill(def);if(rec==null||rec.TotallyDisabled)continue;
                int level=rec.Level,ceiling=ExtendedSkills()?32:20;
                if(level>=ceiling)continue;
                string key="skill:"+def.defName+":"+level;
                float cost=8f+.6f*level;
                float gain=(def==SkillDefOf.Construction?(level<6?5f:1.6f):1.1f)/(4f+level);
                if(cost>funds||rejected.Contains(key))continue;
                SkillDef chosen=def;int before=level;float price=cost;
                var option=new NJRGroundKitR073.PurchaseR088{Pawn=pawn,Key=key,Cost=cost,Gain=gain,Apply=()=>
                {
                    if(price>party.LoadoutBudgetS42-party.LoadoutSpentS42||Skill(pawn,chosen)!=before)return false;
                    int actual=SetSkill(pawn,chosen,before+1);if(actual!=before+1){SetSkill(pawn,chosen,before);return false;}
                    party.ProfileSpentR070+=price;party.ProfileBudgetR070=party.ProfileSpentR070;party.LoadoutSpentS42+=price;
                    Log.Message("[NJR][R088][Buy] pawn="+pawn.LabelShortCap+" type=skill key="+chosen.defName+" level="+actual+" paid="+price.ToString("F2"));return true;
                }};
                if(best==null||option.Priority>best.Priority)best=option;
            }
            var set=pawn.story?.traits;
            if(set==null)return best;
            // Native trait slots are not erased. Each additional compatible trait is a paid purchase.
            foreach(Candidate c in Candidates(ranged,engineer))
            {
                if(set.allTraits.Any(t=>Conflict(c.Def,t.def)))continue;
                if(Read(c.Def,"disabledWorkTags") is WorkTags tags&&(tags&(WorkTags.Violent|WorkTags.ManualDumb|WorkTags.ManualSkilled))!=0)continue;
                string key="trait:"+c.Def.defName+":"+c.Degree;
                float cost=35f*(1f+.20f*set.allTraits.Count);
                if(cost>funds||rejected.Contains(key))continue;
                Candidate chosen=c;float price=cost;
                var option=new NJRGroundKitR073.PurchaseR088{Pawn=pawn,Key=key,Cost=cost,Gain=(float)Math.Log(1f+c.Score)*.55f,Apply=()=>
                {
                    if(price>party.LoadoutBudgetS42-party.LoadoutSpentS42||set.allTraits.Any(t=>Conflict(chosen.Def,t.def)))return false;
                    var trait=new Trait(chosen.Def,chosen.Degree);set.GainTrait(trait);
                    if(!set.allTraits.Contains(trait))return false;
                    party.ProfileSpentR070+=price;party.ProfileBudgetR070=party.ProfileSpentR070;party.LoadoutSpentS42+=price;NotifyTraitsR079(pawn);
                    Log.Message("[NJR][R088][Buy] pawn="+pawn.LabelShortCap+" type=trait key="+chosen.Def.defName+":"+chosen.Degree+" paid="+price.ToString("F2"));return true;
                }};
                if(best==null||option.Priority>best.Priority)best=option;
            }
            return best;
        }
        internal static void ImproveGearR070(Pawn pawn,RHFStrikeParty party,float allowance)
        {
            var items=new List<ThingWithComps>();
            if(pawn.equipment?.Primary!=null && (pawn.equipment.Primary.def.IsMeleeWeapon || NJRGroundKitR073.CombatPrimaryR079(pawn.equipment.Primary.def,!party.Drop)))items.Add(pawn.equipment.Primary);
            if(pawn.apparel!=null)foreach(Apparel a in pawn.apparel.WornApparel)if(NJRAdaptiveLoadoutsS42.CombatApparelR079(a))items.Add(a);
            foreach(ThingWithComps item in items)
            {
                var quality=item.GetComp<CompQuality>();if(quality==null)continue;
                QualityCategory ceiling=party.Points>=8000f?QualityCategory.Excellent:QualityCategory.Good;
                while(quality.Quality<ceiling && GearRemaining(party)>0f && allowance>0f)
                {
                    QualityCategory before=quality.Quality;
                    QualityCategory desired=(QualityCategory)((int)before+1);
                    float previous=item.MarketValue;
                    // Native quality owns the real stat changes, including CE.
                    quality.SetQuality(desired,ArtGenerationContext.Outsider);
                    float delta=NJRProcurementR085.Price(item.MarketValue-previous);
                    if(quality.Quality!=desired || delta>GearRemaining(party) || delta>allowance){quality.SetQuality(before,ArtGenerationContext.Outsider);break;}
                    party.LoadoutSpentS42+=delta;allowance-=delta;
                    Log.Message("[NJR][R071][Quality] "+pawn.LabelShortCap+" "+item.def.defName+" "+before+" -> "+desired+" paid="+delta.ToString("F1"));
                    if(party.Points<4500f)break;
                }
            }
        }
        internal static void ApplyAfterGear(RHFOperation op,RHFStrikeParty party,Pawn pawn)
        {
            if(op==null || party==null || pawn==null || !Profiles.TryGetValue(pawn,out Profile plan) || plan.Applied)return;
            plan.Applied=true;
            try
            {
                bool ranged=pawn.equipment?.Primary?.def?.IsRangedWeapon==true && !NJRAdaptiveLoadoutsS42.UtilityWeaponR066(pawn.equipment.Primary.def);
                // Equipment quality was evaluated before arrival. Train against final primary.
                SkillDef main=ranged?SkillDefOf.Shooting:SkillDefOf.Melee;
                bool primitive=NJRForceCompositionS42.LowTech(party.Faction);
                // Basic specialization is part of the native kind, not a free
                // unlimited elite. Extra training and extra trait slots are paid.
                int basic=Mathf.Clamp(Math.Max(7,Skill(pawn,main)),7,primitive?10:12);
                foreach(SkillDef def in DefDatabase<SkillDef>.AllDefsListForReading)
                    if(def!=main && !(def==SkillDefOf.Construction && plan.Engineer))
                        SetSkill(pawn,def,Rand.RangeInclusive(1,5));
                SetSkill(pawn,ranged?SkillDefOf.Melee:SkillDefOf.Shooting,1);
                SetSkill(pawn,main,basic);
                if(plan.Engineer)SetSkill(pawn,SkillDefOf.Construction,10);
                Traits(pawn,party,plan,ranged);
                // A trait/gene may alter effective aptitude. Reapply the requested
                // role bounds through public setters; genetic constraints remain native.
                foreach(SkillDef def in DefDatabase<SkillDef>.AllDefsListForReading)
                    if(def!=main && !(def==SkillDefOf.Construction && plan.Engineer) && Skill(pawn,def)>5)
                        SetSkill(pawn,def,5);
                SetSkill(pawn,ranged?SkillDefOf.Melee:SkillDefOf.Shooting,1);
                if(Skill(pawn,main)<basic)SetSkill(pawn,main,basic);
                int ceiling=ExtendedSkills() && party.Points>=8000f?32:20;
                if(plan.Engineer && !primitive)
                {
                    int construction=Skill(pawn,SkillDefOf.Construction);
                    int extra=Math.Min(Math.Max(0,ceiling-construction),Mathf.FloorToInt(Math.Min(plan.Quota,ProfileRemaining(party))/8f));
                    if(extra>0)
                    {
                        int trained=SetSkill(pawn,SkillDefOf.Construction,construction+extra);
                        Charge(party,plan,Math.Min(extra,Math.Max(0,trained-construction))*8f);
                    }
                }
                int current=Skill(pawn,main);
                int gain=primitive?0:Math.Min(Math.Max(0,ceiling-current),Mathf.FloorToInt(Math.Min(plan.Quota,ProfileRemaining(party))/8f));
                if(gain>0)
                {
                    int actual=SetSkill(pawn,main,current+gain);
                    Charge(party,plan,Math.Min(gain,Math.Max(0,actual-current))*8f);
                }
                Log.Message("[NJR][R079][FinalKit] pawn="+pawn.LabelShortCap+" primary="+(pawn.equipment?.Primary?.def?.defName??"none")+
                    " apparel="+string.Join(",",pawn.apparel?.WornApparel?.Select(a=>a.def.defName).ToArray()??Array.Empty<string>())+
                    " inventory="+string.Join(",",pawn.inventory?.innerContainer?.Select(t=>t.def.defName+":"+t.stackCount).ToArray()??Array.Empty<string>())+
                    " gearLeft="+GearRemaining(party).ToString("F1")+" profileLeft="+ProfileRemaining(party).ToString("F1"));
                Log.Message("[NJR][R071][Actual] pawn="+pawn.LabelShortCap+" kind="+pawn.kindDef.defName+
                    " gun="+(pawn.equipment?.Primary?.def?.defName??"none")+" traits="+
                    string.Join(",",pawn.story?.traits?.allTraits?.Select(t=>t.def.defName+":"+Number(Read(t,"Degree")??Read(t,"degree"))).ToArray()??Array.Empty<string>())+
                    " quotaLeft="+plan.Quota.ToString("F1")+" loadoutSpent="+party.LoadoutSpentS42.ToString("F1"));
                Log.Message("[NJR][R070][Profile] pawn="+pawn.LabelShortCap+" ranged="+ranged+" shooting="+Skill(pawn,SkillDefOf.Shooting)+" melee="+Skill(pawn,SkillDefOf.Melee)+" construction="+Skill(pawn,SkillDefOf.Construction)+" extendedDetected="+ExtendedSkills()+" profileSpent="+party.ProfileSpentR070.ToString("F1"));
            }
            catch(Exception ex){Log.Warning("[NJR][R070][Profile] "+pawn.LabelShortCap+": "+ex.Message);}
        }
    }
    [HarmonyPatch]
    internal static class NJRAdditionalArrivalProfilesR070
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach(Type type in typeof(PawnsArrivalModeWorker).Assembly.GetTypes())
            {
                if(type==typeof(PawnsArrivalModeWorker_EdgeWalkIn) || type==typeof(PawnsArrivalModeWorker_CenterDrop) ||
                   !typeof(PawnsArrivalModeWorker).IsAssignableFrom(type))continue;
                foreach(MethodInfo method in AccessTools.GetDeclaredMethods(type))
                {
                    var args=method.GetParameters();
                    if(method.Name=="Arrive" && !method.IsAbstract && args.Length==2 &&
                       args[0].ParameterType==typeof(List<Pawn>) && args[1].ParameterType==typeof(IncidentParms))yield return method;
                }
            }
        }
        private static void Prefix(List<Pawn> __0,IncidentParms __1)
        {
            if(!(__1?.target is Map map))return;
            RHFOperation op=RHFMissionIntegrityV130.ActiveRaidLetterOperation;
            RHFStrikeParty party=RHFOperationController.ActiveRaidParty(map,op);
            if(op==null || party==null)return;
            NJRCombatGenerationR070.Prepare(op,party,__0);
        }
    }

}
