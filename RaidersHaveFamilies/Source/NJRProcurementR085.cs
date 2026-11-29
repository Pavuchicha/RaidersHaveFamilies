// NJR-only budget prices; never mutate ThingDef market value or native PawnKind.
using System;
namespace RaidersHaveFamilies
{
    internal static class NJRProcurementR085
    {
        internal const float EquipmentCostFactor=0.7f;
        internal static float Price(float marketValue)=>Math.Max(0f,marketValue)*EquipmentCostFactor;
    }
}
