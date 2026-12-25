using LgTyLib.Core;
using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public class ShopDirectorItemDebug
{
    public string itemName;
    public float baseWeight;
    public float existingDecisionMultiplier;
    [Range(0f, 1f)] public float helpfulness;
    public float directorMultiplier;
    public float finalWeight;
    [Range(0f, 100f)] public float finalChancePercent;
}

public class ShopManager : BaseSingleton<ShopManager>
{
    [SerializeField]
    private List<ItemInShop> itemInShops;
    public List<Item> currentItems = new List<Item>();

    [SerializeField]
    private InventoryViewSO so;
    public InventoryViewSO SO => so != null ? so : (InventoryManager.HasInstance ? InventoryManager.Instance.SO : null);

    [Header("Adaptive Shop Director")]
    [SerializeField, Tooltip("Adjusts item odds using the current estimated win rate.")]
    private bool adaptiveDirectorEnabled = true;
    [SerializeField, Range(0f, 1f), Tooltip("Desired heuristic win rate. Helpful items gain weight below this target and lose weight above it.")]
    private float targetWinRate = 0.65f;
    [SerializeField, Range(0f, 0.25f), Tooltip("Small target errors inside this range do not change item odds.")]
    private float winRateDeadZone = 0.05f;
    [SerializeField, Range(0f, 3f), Tooltip("Strength of the odds adjustment for helpful items.")]
    private float responseStrength = 1.25f;
    [SerializeField, Range(0.1f, 1f), Tooltip("Lower bound for the adaptive multiplier applied to a pool weight.")]
    private float minimumDirectorMultiplier = 0.55f;
    [SerializeField, Range(1f, 3f), Tooltip("Upper bound for the adaptive multiplier applied to a pool weight.")]
    private float maximumDirectorMultiplier = 1.8f;

    [Header("Runtime Diagnostics (last shop roll)")]
    [SerializeField, Range(0f, 1f), Tooltip("Heuristic completion estimate captured during the last shop roll.")]
    private float lastEstimatedWinRate;
    [SerializeField, Range(0f, 1f), Tooltip("Active win-rate target captured during the last shop roll.")]
    private float lastTargetWinRate;
    [SerializeField, Tooltip("Weights and normalized probabilities used for the last shop roll.")]
    private List<ShopDirectorItemDebug> lastItemOdds = new();

    private readonly HashSet<int> boughtIndices = new();

    private void Start()
    {
        RerollShop();
    }

    public void RerollShop()
    {
        LevelSO level = GameplayPageController.HasInstance ? GameplayPageController.Instance.LevelSO : null;
        Dictionary<ItemPrototype, float> itemPool = level != null ? level.itemAndChancePool : null;
        Inventory inventory = InventoryManager.HasInstance ? InventoryManager.Instance.Inventory : null;
        var pool = new List<KeyValuePair<ItemPrototype, float>>();
        if (itemPool != null)
            foreach (var entry in itemPool)
                if (entry.Key != null && entry.Key.item != null)
                    pool.Add(entry);

        if (pool.Count == 0)
            return;

        boughtIndices.Clear();

        Farm farm = FarmMono.HasInstance ? FarmMono.Instance.Farm : null;
        float estimatedWinRate = ShopDecisionTree.EstimateWinRate(level, inventory, farm);
        float targetRate = adaptiveDirectorEnabled ? targetWinRate : estimatedWinRate;
        float correction = adaptiveDirectorEnabled
            ? ShopDecisionTree.GetWinRateCorrection(estimatedWinRate, targetWinRate, winRateDeadZone)
            : 0f;
        lastEstimatedWinRate = estimatedWinRate;
        lastTargetWinRate = targetRate;

        var weightedPool = new List<KeyValuePair<Item, float>>(pool.Count);
        lastItemOdds.Clear();
        float totalWeight = 0f;
        foreach (var entry in pool)
        {
            Item item = entry.Key.item;
            float baseWeight = Mathf.Max(0f, entry.Value);
            float existingMultiplier = ShopDecisionTree.GetWeightMultiplier(item, level, inventory);
            float helpfulness = ShopDecisionTree.GetHelpfulness(item, level, inventory, farm);
            float directorMultiplier = ShopDecisionTree.GetDirectorMultiplier(
                correction,
                helpfulness,
                responseStrength,
                minimumDirectorMultiplier,
                maximumDirectorMultiplier);
            float finalWeight = baseWeight * existingMultiplier * directorMultiplier;

            weightedPool.Add(new KeyValuePair<Item, float>(item, finalWeight));
            totalWeight += finalWeight;
            lastItemOdds.Add(new ShopDirectorItemDebug
            {
                itemName = item.Name,
                baseWeight = baseWeight,
                existingDecisionMultiplier = existingMultiplier,
                helpfulness = helpfulness,
                directorMultiplier = directorMultiplier,
                finalWeight = finalWeight
            });
        }

        if (totalWeight <= 0f)
        {
            totalWeight = weightedPool.Count;
            for (int i = 0; i < weightedPool.Count; i++)
                weightedPool[i] = new KeyValuePair<Item, float>(weightedPool[i].Key, 1f);

            foreach (ShopDirectorItemDebug odds in lastItemOdds)
                odds.finalWeight = 1f;
        }

        if (totalWeight > 0f)
            foreach (ShopDirectorItemDebug odds in lastItemOdds)
                odds.finalChancePercent = odds.finalWeight / totalWeight * 100f;

        if (itemInShops != null && itemInShops.Count > 0)
        {
            foreach (ItemInShop itemInShop in itemInShops)
            {
                if (itemInShop != null)
                    itemInShop.SetData(ChooseItem(weightedPool));
            }
            SetCurrentItems();
        }
        else
        {
            currentItems.Clear();
            for (int i = 0; i < 3; i++)
                currentItems.Add(ChooseItem(weightedPool));
            SyncViewSO();
        }
    }

    private static Item ChooseItem(List<KeyValuePair<Item, float>> pool)
    {
        if (pool == null || pool.Count == 0)
            return null;

        float totalWeight = 0f;
        for (int i = 0; i < pool.Count; i++)
            totalWeight += Mathf.Max(0f, pool[i].Value);

        // All-zero legacy weights should still produce a usable shop.
        if (totalWeight <= 0f)
            totalWeight = pool.Count;

        float roll = Random.value * totalWeight;
        for (int i = 0; i < pool.Count; i++)
        {
            roll -= Mathf.Max(0f, pool[i].Value);
            if (roll <= 0f)
                return pool[i].Key.Clone();
        }
        return pool[pool.Count - 1].Key.Clone();
    }

    private void SetCurrentItems()
    {
        currentItems.Clear();
        foreach (ItemInShop itemInShop in itemInShops)
        {
            currentItems.Add(itemInShop != null ? itemInShop.item : null);
        }
        SyncViewSO();
    }

    public void SyncViewSO()
    {
        InventoryViewSO targetSO = SO;
        if (targetSO == null)
            return;

        targetSO.EnsureInitialized();
        var shopList = new List<ShopInventoryItemData>();

        for (int i = 0; i < currentItems.Count; i++)
        {
            Item item = currentItems[i];
            if (item == null)
                continue;

            int w = 1;
            int h = 1;
            bool[] mask = { true };

            if (item.Footprint?.Requiring != null &&
                item.Footprint.Requiring.GetLength(0) > 0 &&
                item.Footprint.Requiring.GetLength(1) > 0)
            {
                bool[,] req = item.Footprint.Requiring;
                w = req.GetLength(0);
                h = req.GetLength(1);
                mask = new bool[w * h];
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        mask[y * w + x] = req[x, y];
                    }
                }
            }

            shopList.Add(new ShopInventoryItemData
            {
                ItemName = item.Name,
                Price = item.Price,
                Icon = item.Icon,
                Item = item,
                Width = w,
                Height = h,
                Mask = mask,
                IsOwned = boughtIndices.Contains(i)
            });
        }

        targetSO.Data.ShopItems = shopList;
        targetSO.NotifySynced();
    }

    public bool IsItemBought(int index) => boughtIndices.Contains(index);

    public void NotifyItemBought(int index)
    {
        if (index < 0 || index >= currentItems.Count)
            return;

        boughtIndices.Add(index);
        if (itemInShops != null && index < itemInShops.Count && itemInShops[index] != null)
            itemInShops[index].TryBuy();
    }

    public void ShowItemInfo(int index)
    {
        if (index < 0 || index >= currentItems.Count || currentItems[index] == null)
            return;

        if (GameplayPageController.HasInstance)
            GameplayPageController.Instance.ShowItemInfo(currentItems[index]);
    }
}

internal static class ShopDecisionTree
{
    public static float EstimateWinRate(LevelSO level, Inventory inventory, Farm farm)
    {
        float goalProgress = EstimateGoalProgress(level, inventory, farm);
        float resourceCoverage = EstimateResourceCoverage(inventory, farm);
        return Mathf.Clamp01(goalProgress * 0.7f + resourceCoverage * 0.3f);
    }

    public static float GetWinRateCorrection(float estimated, float target, float deadZone)
    {
        float difference = target - estimated;
        if (Mathf.Abs(difference) <= deadZone)
            return 0f;

        return Mathf.Clamp(difference - Mathf.Sign(difference) * deadZone, -1f, 1f);
    }

    public static float GetDirectorMultiplier(
        float correction,
        float helpfulness,
        float responseStrength,
        float minimumMultiplier,
        float maximumMultiplier)
    {
        float multiplier = 1f + correction * Mathf.Clamp01(helpfulness) * Mathf.Max(0f, responseStrength);
        return Mathf.Clamp(multiplier, minimumMultiplier, maximumMultiplier);
    }

    public static float GetHelpfulness(Item item, LevelSO level, Inventory inventory, Farm farm)
    {
        if (item?.Uses == null)
            return 0f;

        float score = 0f;
        foreach (ItemUse use in item.Uses)
        {
            if (use is AddPlantUse add && add.PlantToAdd?.Crop != null)
            {
                Crop crop = add.PlantToAdd.Crop;
                int missing = GetMissingCropAmount(crop, level, inventory, farm);
                if (missing > 0)
                    score = Mathf.Max(score, 1f);
                else if (HasOpenFarmSlot(farm))
                    score = Mathf.Max(score, 0.2f);
            }
            else if (use is ProviceResourceUse resourceUse && HasResourceShortage(resourceUse.Resource, farm, inventory))
            {
                score = Mathf.Max(score, 0.75f);
            }
            else if (use is HarvestUse && HasHarvestablePlant(farm))
            {
                score = Mathf.Max(score, 0.65f);
            }
        }

        return score;
    }

    private static float EstimateGoalProgress(LevelSO level, Inventory inventory, Farm farm)
    {
        if (level?.requiringCrops == null || level.requiringCrops.Count == 0)
            return 0.5f;

        float requiredTotal = 0f;
        float completedTotal = 0f;
        foreach (var requirement in level.requiringCrops)
        {
            Crop required = requirement.Key;
            int requiredAmount = Mathf.Max(0, requirement.Value);
            if (required == null || requiredAmount == 0)
                continue;

            requiredTotal += requiredAmount;
            int owned = CountOwnedCrop(required, inventory);
            int pending = CountPendingCrop(required, farm);
            completedTotal += Mathf.Min(requiredAmount, owned + pending * 0.5f);
        }

        return requiredTotal <= 0f ? 0.5f : Mathf.Clamp01(completedTotal / requiredTotal);
    }

    private static float EstimateResourceCoverage(Inventory inventory, Farm farm)
    {
        var demandByResource = new Dictionary<Resource, int>();
        var supplyByResource = new Dictionary<Resource, int>();
        if (farm?.FarmSlots != null)
            foreach (FarmSlot slot in farm.FarmSlots)
            {
                if (slot?.Plant?.NextStageRequirement == null)
                    continue;

                foreach (var amount in slot.Plant.NextStageRequirement)
                    AddResourceAmount(demandByResource, amount.Key, amount.Value);
            }

        if (inventory?.Items != null)
            foreach (StoredObject stored in inventory.Items)
                if (stored?.Item?.Uses != null)
                    foreach (ItemUse use in stored.Item.Uses)
                        if (use is ProviceResourceUse resourceUse)
                            AddResourceAmount(supplyByResource, resourceUse.Resource, resourceUse.Amount);

        int totalDemand = 0;
        int coveredDemand = 0;
        foreach (var demand in demandByResource)
        {
            int amount = Mathf.Max(0, demand.Value);
            supplyByResource.TryGetValue(demand.Key, out int supply);
            totalDemand += amount;
            coveredDemand += Mathf.Min(amount, Mathf.Max(0, supply));
        }

        return totalDemand <= 0 ? 0.5f : Mathf.Clamp01((float)coveredDemand / totalDemand);
    }

    private static void AddResourceAmount(Dictionary<Resource, int> amounts, Resource resource, int amount)
    {
        amounts.TryGetValue(resource, out int current);
        amounts[resource] = current + Mathf.Max(0, amount);
    }

    private static int GetMissingCropAmount(Crop crop, LevelSO level, Inventory inventory, Farm farm)
    {
        if (level?.requiringCrops == null)
            return 0;

        int missing = 0;
        foreach (var requirement in level.requiringCrops)
        {
            Crop required = requirement.Key;
            if (required == null || required.CropID != crop.CropID || crop.Stars < required.Stars)
                continue;

            missing = Mathf.Max(missing, requirement.Value - CountOwnedCrop(required, inventory) - CountPendingCrop(required, farm));
        }
        return Mathf.Max(0, missing);
    }

    private static int CountOwnedCrop(Crop required, Inventory inventory)
    {
        int count = 0;
        if (inventory?.Crops != null)
            foreach (var crop in inventory.Crops)
                if (crop.Key != null && crop.Key.CropID == required.CropID && crop.Key.Stars >= required.Stars)
                    count += crop.Value;
        return count;
    }

    private static int CountPendingCrop(Crop required, Farm farm)
    {
        int count = 0;
        if (farm?.FarmSlots != null)
            foreach (FarmSlot slot in farm.FarmSlots)
            {
                Crop planted = slot?.Plant?.Crop;
                if (planted != null && planted.CropID == required.CropID && planted.Stars >= required.Stars)
                    count += Mathf.Max(1, slot.Plant.AverageCropCount);
            }
        return count;
    }

    private static bool HasOpenFarmSlot(Farm farm)
    {
        if (farm?.FarmSlots != null)
            foreach (FarmSlot slot in farm.FarmSlots)
                if (slot != null && slot.level > 0 && slot.Plant == null && !slot.beingEffected)
                    return true;
        return false;
    }

    private static bool HasResourceShortage(Resource resource, Farm farm, Inventory inventory)
    {
        int demand = 0;
        if (farm?.FarmSlots != null)
            foreach (FarmSlot slot in farm.FarmSlots)
                if (slot?.Plant?.NextStageRequirement != null &&
                    slot.Plant.NextStageRequirement.TryGetValue(resource, out int amount) && amount > 0)
                    demand += amount;

        int supply = 0;
        if (inventory?.Items != null)
            foreach (StoredObject stored in inventory.Items)
                if (stored?.Item?.Uses != null)
                    foreach (ItemUse use in stored.Item.Uses)
                        if (use is ProviceResourceUse resourceUse && resourceUse.Resource == resource)
                            supply += Mathf.Max(0, resourceUse.Amount);

        return demand > supply;
    }

    private static bool HasHarvestablePlant(Farm farm)
    {
        if (farm?.FarmSlots != null)
            foreach (FarmSlot slot in farm.FarmSlots)
                if (slot?.Plant?.IsFullyGrown == true)
                    return true;
        return false;
    }

    public static float GetWeightMultiplier(Item item, LevelSO level, Inventory inventory)
    {
        if (item == null) return 0f;

        int money = inventory != null ? inventory.Money : 0;
        float multiplier = money <= 0 || item.Price > money ? 0.45f : 1f;
        if (money > 0 && item.Price <= money && item.Price > money * 0.65f)
            multiplier *= 0.7f;
        else if (money < 60 && item.Price <= money * 0.2f)
            multiplier *= 1.15f;

        multiplier *= Mathf.Pow(0.75f, CountOwnedCopies(item, inventory));

        bool missingGoalSupported = false;
        bool completedGoalSupported = false;
        if (level != null && level.requiringCrops != null && item.Uses != null)
        {
            foreach (ItemUse use in item.Uses)
            {
                if (use is not AddPlantUse add || add.PlantToAdd?.Crop == null)
                    continue;

                Crop planted = add.PlantToAdd.Crop;
                foreach (var requirement in level.requiringCrops)
                {
                    Crop required = requirement.Key;
                    if (required == null || required.CropID != planted.CropID || planted.Stars < required.Stars)
                        continue;

                    int owned = 0;
                    if (inventory != null)
                        foreach (var crop in inventory.Crops)
                            if (crop.Key != null && crop.Key.CropID == required.CropID && crop.Key.Stars >= required.Stars)
                                owned += crop.Value;

                    if (owned < requirement.Value)
                        missingGoalSupported = true;
                    else
                        completedGoalSupported = true;
                }
            }
        }

        if (missingGoalSupported)
            multiplier *= 2f;
        else if (completedGoalSupported)
            multiplier *= 0.65f;

        return multiplier;
    }

    private static int CountOwnedCopies(Item item, Inventory inventory)
    {
        if (inventory?.Items == null) return 0;

        int count = 0;
        foreach (StoredObject stored in inventory.Items)
            if (stored?.Item != null && stored.Item.Id == item.Id)
                count++;
        return count;
    }
}
