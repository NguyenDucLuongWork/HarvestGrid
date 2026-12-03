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
        Dictionary<ItemPrototype, float> itemPool =
            GameplayPageController.Instance.LevelSO.itemAndChancePool;
        if (itemPool == null || itemPool.Count == 0)
            return;

        List<KeyValuePair<ItemPrototype, float>> pool =
            new List<KeyValuePair<ItemPrototype, float>>(itemPool);

        boughtIndices.Clear();

        if (itemInShops != null && itemInShops.Count > 0)
        {
            int poolIndex = 0;
            foreach (ItemInShop itemInShop in itemInShops)
            {
                bool found = false;

                while (!found)
                {
                    KeyValuePair<ItemPrototype, float> candidate = pool[poolIndex];
                    poolIndex = (poolIndex + 1) % pool.Count;

                    if (Random.value <= candidate.Value)
                    {
                        itemInShop.SetData(candidate.Key.item.Clone());
                        found = true;
                    }
                }
            }
            SetCurrentItems();
        }
        else
        {
            currentItems.Clear();
            int poolIndex = 0;
            for (int i = 0; i < 3; i++)
            {
                bool found = false;
                while (!found)
                {
                    KeyValuePair<ItemPrototype, float> candidate = pool[poolIndex];
                    poolIndex = (poolIndex + 1) % pool.Count;

                    if (Random.value <= candidate.Value)
                    {
                        currentItems.Add(candidate.Key.item.Clone());
                        found = true;
                    }
                }
            }
            SyncViewSO();
        }
    }

    private void SetCurrentItems()
    {
        currentItems.Clear();
        foreach (ItemInShop itemInShop in itemInShops)
        {
            currentItems.Add(itemInShop.item);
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
