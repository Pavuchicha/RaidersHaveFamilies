// Pure math used by the live market and linked directly into the CI harness.
using System;
namespace RaidersHaveFamilies
{
    internal static class NJRMarketMathR088
    {
        internal static float Priority(float gain,float cost)=>gain/(float)Math.Pow(30f+Math.Max(0f,cost),.65);
        internal static float Fire(float damage,float cadence,float reach,float accuracy,float handling,float fit)
        {
            fit=Math.Max(0f,Math.Min(1f,fit));
            return Math.Max(0f,damage)*Math.Max(0f,cadence)*reach*reach*Math.Max(.15f,accuracy)*Math.Max(0f,handling)*(.035f+.965f*fit*fit);
        }
        internal static bool PenetrationUpgradeR089(bool hard,bool ready,float current,float candidate)=>hard&&(!ready||candidate>current+.005f);
        internal static float ReserveR089(float available,float core,float previous,float forecast,bool hard)
        {
            float maximum=Math.Max(0f,available-core);
            return hard?maximum:Math.Min(maximum,Math.Max(previous,forecast));
        }
        internal static float ForecastValue(int soldiers,float utility,float fit)=>(float)Math.Pow(Math.Max(0,soldiers),.70)*(utility+.05f)*(.25f+.75f*fit);
    }
}
