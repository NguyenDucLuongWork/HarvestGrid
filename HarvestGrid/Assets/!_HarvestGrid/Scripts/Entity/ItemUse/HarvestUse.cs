using GameJson;
using System;
using UnityEngine;

[Serializable]
[ItemUseType(ItemUseType.Harvest)]
public class HarvestUse : ItemUse
{
    public override ItemUseType UseType => ItemUseType.Harvest;
    [ContextData]
    [SerializeField]
    private float effective;

    public float Effective => effective;

    public HarvestUse()
    {
    }

    public HarvestUse(HarvestUse original)
    {
        this.effective = original.Effective;
    }

    public override void Apply(ItemUseContext ctx)
    {
        float slotEfficiency = ctx.TargetSlot != null ? ctx.TargetSlot.GetEfficiencyMultiplier() : 1f;
        FarmMono.Instance.HarvestRandom(ctx.TargetSlot, effective * slotEfficiency);
    }
}
