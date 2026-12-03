using GameJson;
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

[Serializable]
[ItemUseType(ItemUseType.ProviceResource)]
public class ProviceResourceUse : ItemUse
{
    public override ItemUseType UseType => ItemUseType.ProviceResource;
    [ContextData]
    [SerializeField]
    private Resource resource;
    [ContextData]
    [SerializeField]
    private int amount;

    public Resource Resource => resource;
    public int Amount => amount;

    public ProviceResourceUse() { }
    public ProviceResourceUse(ProviceResourceUse original)
    {
        this.resource = original.resource;
        this.amount = original.amount;
    }

    public override void Apply(ItemUseContext ctx)
    {
        Debug.Log(ctx.Use.ToString());
        float slotEfficiency = ctx.TargetSlot != null ? ctx.TargetSlot.GetEfficiencyMultiplier() : 1f;
        int effectiveAmount = Mathf.Max(1, Mathf.RoundToInt(amount * slotEfficiency));
        FarmMono.Instance.ProvidingResource(resource, effectiveAmount, ctx.TargetSlot);
    }
}
