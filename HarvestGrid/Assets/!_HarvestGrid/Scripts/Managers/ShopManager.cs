using LgTyLib.Core;
using System.Collections.Generic;
using UnityEngine;

public class ShopManager : BaseSingleton<ShopManager>
{
    [SerializeField]
    private List<ItemInShop> itemInShops;
    public List<Item> currentItems = new List<Item>();

    [SerializeField]
    private InventoryViewSO so;
    public InventoryViewSO SO => so != null ? so : (InventoryManager.HasInstance ? InventoryManager.Instance.SO : null);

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

        if (itemInShops != null && itemInShops.Count > 0)
        {
            foreach (ItemInShop itemInShop in itemInShops)
            {
                if (itemInShop != null)
                    itemInShop.SetData(ChooseItem(pool, level, inventory));
            }
            SetCurrentItems();
        }
        else
        {
            currentItems.Clear();
            for (int i = 0; i < 3; i++)
                currentItems.Add(ChooseItem(pool, level, inventory));
            SyncViewSO();
        }
    }

    private static Item ChooseItem(List<KeyValuePair<ItemPrototype, float>> pool, LevelSO level, Inventory inventory)
    {
        if (pool == null || pool.Count == 0)
            return null;

        var weights = new float[pool.Count];
        float totalWeight = 0f;
        for (int i = 0; i < pool.Count; i++)
        {
            weights[i] = Mathf.Max(0f, pool[i].Value) * ShopDecisionTree.GetWeightMultiplier(pool[i].Key.item, level, inventory);
            totalWeight += weights[i];
        }

        // All-zero legacy weights should still produce a usable shop.
        if (totalWeight <= 0f)
        {
            for (int i = 0; i < weights.Length; i++)
            {
                weights[i] = 1f;
                totalWeight += 1f;
            }
        }

        float roll = Random.value * totalWeight;
        for (int i = 0; i < weights.Length; i++)
        {
            roll -= weights[i];
            if (roll <= 0f)
                return pool[i].Key.item.Clone();
        }
        return pool[pool.Count - 1].Key.item.Clone();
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
