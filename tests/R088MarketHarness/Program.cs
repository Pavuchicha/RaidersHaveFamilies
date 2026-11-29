using System;
using RaidersHaveFamilies;
static void Check(bool condition,string why){if(!condition)throw new Exception(why);}
Check(NJRMarketMathR088.Fire(18,4,1,.8f,1,.8f)>NJRMarketMathR088.Fire(24,5,1,.8f,1,.12f),"Armor fit must matter");
Check(NJRMarketMathR088.Fire(20,2,.5f,.8f,1,.5f)<NJRMarketMathR088.Fire(20,2,1,.8f,1,.5f),"Reach must matter");
Check(NJRMarketMathR088.Priority(1,50)>NJRMarketMathR088.Priority(1,100),"Price must matter");
Check(NJRMarketMathR088.Priority(2,100)>NJRMarketMathR088.Priority(1,100),"Marginal gain must matter");
Check(Math.Abs(NJRProcurementR085.Price(400-200)+30*NJRProcurementR085.Price(2)-182)<.001,"Paid exchange and ammo");
Check(NJRProcurementR085.Price(-1)==0,"No cash minted on downgrade");
Check(NJRMarketMathR088.ForecastValue(10,3,.7f)>NJRMarketMathR088.ForecastValue(15,.6f,.1f),"Roster forecast must value effectiveness");
Check(Math.Abs(NJRMarketMathR088.ReserveR089(839.8f,350f,477.2f,39.8f,true)-489.8f)<.01f,"Do not starve armor countermeasures");
Check(NJRMarketMathR088.ReserveR089(839.8f,350f,477.2f,39.8f,false)==477.2f,"Preserve valid budget floor");
Check(NJRMarketMathR088.PenetrationUpgradeR089(true,true,.034f,.432f),"Buy actual penetration gain");
Check(!NJRMarketMathR088.PenetrationUpgradeR089(true,true,.12f,.034f),"Do not reward penetration downgrade");
Console.WriteLine("PASS R088: linked production math, not a copied Python formula; RimWorld execution still required");
