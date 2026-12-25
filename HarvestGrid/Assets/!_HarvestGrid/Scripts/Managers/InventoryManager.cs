using LgTyLib.Core;
using LgTyLib.Modules.DataPersistence;
using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;

[Serializable]
public class InventoryManager : BaseSingleton<InventoryManager>, IDataPersistence
{
    [Header("Config")]
    [SerializeField]
    private CropUIComponent cropUIComponent;

    [SerializeField]
    private RectTransform cropBar;

    [SerializeField]
    private ItemUIComponent itemUIComponent;

    [SerializeField]
    private RectTransform itemBar;

    [SerializeField]
    private TextMeshProUGUI moneyText;

    [SerializeField]
    public RectTransform itemTemporaryHolder;

    [Header("Data")]
    [SerializeField]
    private Inventory inventory;

    [SerializeField]
    private InventoryViewSO so;
    public InventoryViewSO SO => so;

    [SerializeField]
    private Dictionary<string, int> itemUsesAccumilation = new();

    public Inventory Inventory => inventory;

    public Dictionary<string, int> ItemUsesAccumilation => itemUsesAccumilation;

    public void ClearTemporaryItems()
    {
        ClearViewBagItems(notify: true);

        if (itemTemporaryHolder == null)
            return;

        for (int i = itemTemporaryHolder.childCount - 1; i >= 0; i--)
        {
            Transform temporaryItem = itemTemporaryHolder.GetChild(i);
            temporaryItem.gameObject.SetActive(false);
            temporaryItem.SetParent(null, false);
            Destroy(temporaryItem.gameObject);
        }
    }

    private void ClearViewBagItems(bool notify)
    {
        if (so?.Data?.BagItems == null)
            return;

        if (so.Data.BagItems.Count == 0)
            return;

        foreach (InventoryItemData bagItem in so.Data.BagItems)
            bagItem?.Item?.OnDestroy();

        so.Data.BagItems.Clear();
        if (notify)
            so.NotifySynced();
    }

    public void ClearLevelInventory()
    {
        StopLevelItemTimers();
        ClearTemporaryItems();

        if (ItemManager.HasInstance)
            ItemManager.Instance.ClearStoredItemViews();

        ClearAllInventory();
    }

    private void StopLevelItemTimers()
    {
        if (inventory?.Items != null)
        {
            foreach (StoredObject stored in inventory.Items)
                stored?.Item?.Stop();
        }

        if (itemBar != null)
        {
            foreach (ItemMono itemMono in itemBar.GetComponentsInChildren<ItemMono>(true))
                itemMono?.Item?.Stop();
        }

        if (itemTemporaryHolder != null)
        {
            foreach (ItemMono itemMono in itemTemporaryHolder.GetComponentsInChildren<ItemMono>(true))
                itemMono?.Item?.Stop();
        }

        if (ItemManager.HasInstance && ItemManager.Instance.itemPlaceHolder != null)
        {
            foreach (ItemWithFootprintMono itemView in ItemManager.Instance.itemPlaceHolder
                         .GetComponentsInChildren<ItemWithFootprintMono>(true))
            {
                itemView?.StoredData?.Item?.Stop();
            }
        }
    }

    public Vector3 GetCenterPosition(
        Vector2Int pivotBottomLeft,
        Vector2Int widthAndHeight)
    {
        if (widthAndHeight.x <= 0 || widthAndHeight.y <= 0)
        {
            return new Vector3(
                pivotBottomLeft.x,
                pivotBottomLeft.y,
                0f
            );
        }

        return new Vector3(
            pivotBottomLeft.x + widthAndHeight.x * 0.5f,
            pivotBottomLeft.y + widthAndHeight.y * 0.5f,
            0f
        );
    }

    // Tracks spawned crop UI entries.
    private readonly Dictionary<(string cropID, int stars), CropUIComponent> cropUIEntries = new();

    // Tracks spawned item UI entries.
    private readonly Dictionary<Item, ItemUIComponent> itemUIEntries = new();

    protected override void Awake()
    {
        base.Awake();

        inventory ??= new Inventory();
    }

    private void Start()
    {
        inventory ??= new Inventory();

        // Money changes
        inventory.OnMoneyChanged += HandleMoneyChanged;

        // Crop changes
        inventory.OnCropsChanged += HandleCropsChanged;

        // Item changes
        inventory.OnItemsChanged += HandleItemsChanged;

        // Build initial UI
        UpdateMoneyText();
        AddCropToCropBar();
        AddItemToItemBar();
        SyncViewSO();
    }

    protected override void OnDestroy()
    {
        if (inventory != null)
        {
            inventory.OnMoneyChanged -= HandleMoneyChanged;
            inventory.OnCropsChanged -= HandleCropsChanged;
            inventory.OnItemsChanged -= HandleItemsChanged;
        }

        base.OnDestroy();
    }

    // ============================================================
    // MONEY
    // ============================================================

    private void HandleMoneyChanged(int money)
    {
        UpdateMoneyText(money);
        SyncViewSO();
    }

    private void UpdateMoneyText()
    {
        if (inventory == null)
            return;

        UpdateMoneyText(inventory.Money);
    }

    private void UpdateMoneyText(int money)
    {
        if (moneyText == null)
            return;

        moneyText.text = money.ToString();
    }

    public void SellOne(Crop crop)
    {
        if (crop == null || inventory == null)
            return;

        if (!inventory.Crops.TryGetValue(crop, out int amount) || amount <= 0)
            return;

        if (!inventory.RemoveCrop(crop, 1))
            return;

        int sellPrice = crop.GetSellPrice();
        inventory.AddMoney(sellPrice);
    }

    public void AddMoney(int amount)
    {
        if (inventory == null)
            return;

        inventory.AddMoney(amount);
    }

    public bool RemoveMoney(int amount)
    {
        if (inventory == null)
            return false;

        return inventory.RemoveMoney(amount);
    }

    // ============================================================
    // ITEM USES
    // ============================================================

    public void AddItemUses(string itemID, int uses)
    {
        if (string.IsNullOrEmpty(itemID))
            return;

        if (itemUsesAccumilation.TryGetValue(itemID, out int currentUses))
        {
            itemUsesAccumilation[itemID] = currentUses + uses;
        }
        else
        {
            itemUsesAccumilation.Add(itemID, uses);
        }
    }

    public int GetAndSubtractItemUses(string itemID, int requirement)
    {
        if (string.IsNullOrEmpty(itemID) || requirement <= 0)
            return 0;

        if (!itemUsesAccumilation.TryGetValue(itemID, out int currentUses))
            return 0;

        int used = Mathf.Min(currentUses, requirement);

        itemUsesAccumilation[itemID] = currentUses - used;

        return used;
    }

    // ============================================================
    // CROP BAR
    // ============================================================

    private void HandleCropsChanged(
        IReadOnlyDictionary<Crop, int> crops)
    {
        AddCropToCropBar();
        SyncViewSO();

        if (HasMetAllCropRequirements())
        {
            GameplayPageController.Instance.WinGame();
        }
    }

    public void AddCropToCropBar()
    {
        if (cropBar == null || cropUIComponent == null || inventory == null)
            return;

        // ============================================================
        // 1. Get current inventory crops
        // ============================================================

        var crops = inventory.Crops;

        // Group inventory by CropID + Stars.
        var inventoryGrouped =
            new Dictionary<
                (string cropID, int stars),
                (Crop crop, int amount)
            >();

        foreach (var kvp in crops)
        {
            Crop crop = kvp.Key;
            int amount = kvp.Value;

            if (crop == null)
                continue;

            var key = (crop.CropID, crop.Stars);

            if (inventoryGrouped.TryGetValue(key, out var existing))
            {
                inventoryGrouped[key] =
                    (existing.crop, existing.amount + amount);
            }
            else
            {
                inventoryGrouped[key] = (crop, amount);
            }
        }

        // ============================================================
        // 2. Get level requirements
        // ============================================================

        var level = GameplayPageController.Instance != null
            ? GameplayPageController.Instance.LevelSO
            : null;

        var requirements =
            new Dictionary<
                (string cropID, int stars),
                (Crop crop, int requiredAmount)
            >();

        if (level != null)
        {
            level.EnsureInitialized();

            foreach (var kvp in level.requiringCrops)
            {
                Crop crop = kvp.Key;
                int requiredAmount = kvp.Value;

                if (crop == null || requiredAmount <= 0)
                    continue;

                var key = (crop.CropID, crop.Stars);

                requirements[key] =
                    (crop, requiredAmount);
            }
        }

        // ============================================================
        // 3. Build combined list
        // ============================================================

        var combined =
            new Dictionary<
                (string cropID, int stars),
                (Crop crop, int amount, int requiredAmount)
            >();

        // First add inventory crops.
        foreach (var kvp in inventoryGrouped)
        {
            var key = kvp.Key;

            combined[key] =
                (
                    kvp.Value.crop,
                    kvp.Value.amount,
                    0
                );
        }

        // Then add required crops.
        // If the player doesn't own one, amount = 0.
        foreach (var kvp in requirements)
        {
            var key = kvp.Key;

            if (combined.TryGetValue(key, out var existing))
            {
                combined[key] =
                    (
                        existing.crop,
                        existing.amount,
                        kvp.Value.requiredAmount
                    );
            }
            else
            {
                combined[key] =
                    (
                        kvp.Value.crop,
                        0,
                        kvp.Value.requiredAmount
                    );
            }
        }

        // ============================================================
        // 4. Remove UI entries that no longer exist
        // ============================================================

        List<(string cropID, int stars)> toRemove = null;

        foreach (var kvp in cropUIEntries)
        {
            if (!combined.ContainsKey(kvp.Key))
            {
                (toRemove ??=
                    new List<(string, int)>()).Add(kvp.Key);
            }
        }

        if (toRemove != null)
        {
            foreach (var key in toRemove)
            {
                if (cropUIEntries[key] != null)
                    Destroy(cropUIEntries[key].gameObject);

                cropUIEntries.Remove(key);
            }
        }

        // ============================================================
        // 5. Sort
        // ============================================================
        //
        // Priority:
        //   1. Required + insufficient
        //   2. Required + fulfilled
        //   3. Normal inventory crops
        //
        // This makes missing/short crops appear at the top.
        // ============================================================

        var sorted = combined
            .OrderByDescending(x =>
                x.Value.requiredAmount > 0 &&
                x.Value.amount < x.Value.requiredAmount)
            .ThenByDescending(x =>
                x.Value.requiredAmount > 0)
            .ThenBy(x => x.Key.cropID)
            .ThenBy(x => x.Key.stars)
            .ToList();

        // ============================================================
        // 6. Create / update UI
        // ============================================================

        int index = 0;

        foreach (var kvp in sorted)
        {
            var key = kvp.Key;

            Crop crop = kvp.Value.crop;
            int amount = kvp.Value.amount;
            int requiredAmount = kvp.Value.requiredAmount;

            if (!cropUIEntries.TryGetValue(
                    key,
                    out CropUIComponent uiEntry))
            {
                uiEntry = Instantiate(
                    cropUIComponent,
                    cropBar);

                cropUIEntries.Add(key, uiEntry);
            }

            uiEntry.SetData(
                crop,
                amount,
                requiredAmount);

            uiEntry.transform.SetSiblingIndex(index);

            index++;
        }
    }

    // ============================================================
    // ITEM BAR
    // ============================================================

    private void HandleItemsChanged(IReadOnlyList<Item> items)
    {
        AddItemToItemBar();
        StoringSpaceManager.Instance.AutoUpdateDataAndRefreshUI();
        SyncViewSO();
    }

    public void SyncViewSO()
    {
        if (so == null || inventory == null)
            return;

        so.EnsureInitialized();
        so.Data.Money = inventory.Money;

        if (StoringSpaceManager.HasInstance && StoringSpaceManager.Instance.StoringSpace != null)
            so.Data.StoringSpace = StoringSpaceManager.Instance.StoringSpace;

        var placed = new List<InventoryItemData>();
        if (inventory.Items != null)
        {
            foreach (StoredObject stored in inventory.Items)
            {
                if (stored == null || stored.Item == null)
                    continue;

                placed.Add(new InventoryItemData
                {
                    ItemName = stored.Item.Name,
                    Icon = stored.Item.Icon,
                    Item = stored.Item,
                    StoredObject = stored,
                    Footprint = stored.Item.Footprint,
                    Rotated = stored.Rotated,
                    Pivot = stored.Pivot
                });
            }
        }

        so.Data.PlacedItems = placed;
        so.Data.CropBarItems = BuildSortedCropBarEntries();
        so.NotifySynced();
    }

    private List<CropBarEntryData> BuildSortedCropBarEntries()
    {
        var combined = new Dictionary<(string cropID, int stars), (Crop crop, int amount, int requiredAmount)>();

        if (inventory.Crops != null)
        {
            foreach (var kvp in inventory.Crops)
            {
                Crop crop = kvp.Key;
                if (crop == null) continue;
                var key = (crop.CropID, crop.Stars);
                if (combined.TryGetValue(key, out var existing))
                    combined[key] = (existing.crop, existing.amount + kvp.Value, 0);
                else
                    combined[key] = (crop, kvp.Value, 0);
            }
        }

        var level = GameplayPageController.HasInstance ? GameplayPageController.Instance.LevelSO : null;
        if (level != null)
        {
            level.EnsureInitialized();
            foreach (var kvp in level.requiringCrops)
            {
                Crop crop = kvp.Key;
                int reqAmount = kvp.Value;
                if (crop == null || reqAmount <= 0) continue;
                var key = (crop.CropID, crop.Stars);
                if (combined.TryGetValue(key, out var existing))
                    combined[key] = (existing.crop, existing.amount, reqAmount);
                else
                    combined[key] = (crop, 0, reqAmount);
            }
        }

        return combined
            .OrderByDescending(x => x.Value.requiredAmount > 0 && x.Value.amount < x.Value.requiredAmount)
            .ThenByDescending(x => x.Value.requiredAmount > 0)
            .ThenBy(x => x.Key.cropID)
            .ThenBy(x => x.Key.stars)
            .Select(x => new CropBarEntryData
            {
                Crop = x.Value.crop,
                CropName = x.Value.crop.CropID,
                Icon = x.Value.crop.Icon,
                Stars = x.Value.crop.Stars,
                Amount = x.Value.amount,
                RequiredAmount = x.Value.requiredAmount,
                SellPrice = x.Value.crop.GetSellPrice()
            })
            .ToList();
    }

    public void AddItemToItemBar()
    {
        if (itemBar == null || itemUIComponent == null)
            return;

        var items = inventory.GetItemList();

        // Remove UI entries for items that no longer exist.
        List<Item> toRemove = null;

        foreach (var kvp in itemUIEntries)
        {
            if (!items.Contains(kvp.Key))
            {
                (toRemove ??=
                    new List<Item>()).Add(kvp.Key);
            }
        }

        if (toRemove != null)
        {
            foreach (var item in toRemove)
            {
                Destroy(itemUIEntries[item].gameObject);
                itemUIEntries.Remove(item);
            }
        }

        // Add/update entries.
        int index = 0;

        foreach (Item item in items)
        {
            if (item == null)
                continue;

            if (!itemUIEntries.TryGetValue(
                    item,
                    out ItemUIComponent uiEntry))
            {
                uiEntry =
                    item.gameObject.GetComponent<ItemUIComponent>();

                item.gameObject.transform.parent =
                    itemBar.transform;

                itemUIEntries.Add(item, uiEntry);
            }

            uiEntry.SetItem(item);
            uiEntry.transform.SetSiblingIndex(index);

            index++;
        }
    }

    // ============================================================
    // SAVE / LOAD
    // ============================================================

    public void LoadGame(GameData gameData)
    {
        // 1. Clear existing items, crops, and UI before loading new data.
        ClearAllInventory();

        if (gameData == null || gameData.inventory == null)
            return;

        // =========================
        // MONEY
        // =========================

        if (gameData.inventory.Money > 0)
        {
            inventory.AddMoney(gameData.inventory.Money);
        }

        // =========================
        // CROPS
        // =========================

        foreach (var pair in gameData.inventory.Crops)
        {
            Crop crop = pair.Key;
            int amount = pair.Value;

            if (crop == null || amount <= 0)
                continue;

            inventory.AddCrop(crop, amount);
        }

        // =========================
        // ITEMS
        // =========================

        foreach (StoredObject savedObject
                 in gameData.inventory.Items)
        {
            if (savedObject == null || savedObject.Item == null)
                continue;

            StoredObject restoredObject =
                savedObject.Clone();

            // The ItemMono owns the inventory-bar UI object and
            // assigns it to Item.gameObject before the item is
            // added to the inventory.
            ItemManager.Instance.SpawnItemWithoutClone(
                restoredObject.Item);

            inventory.AddItem(restoredObject);

            // This restores the storage-space visual only.
            ItemWithFootprintMono itemMono =
                ItemManager.Instance
                    .SpawnItemMonoWithFootprint(restoredObject);
        }
    }

    /// <summary>
    /// Clears all items, crops, tracking dictionaries, and UI elements.
    /// </summary>
    private void ClearAllInventory()
    {
        // --- Clear Items ---
        foreach (var kvp in itemUIEntries)
        {
            if (kvp.Value != null)
                Destroy(kvp.Value.gameObject);

            // If the Item GameObject is separate from the UI component,
            // destroy it as well.
            if (kvp.Key != null &&
                kvp.Key.gameObject != null &&
                (kvp.Value == null ||
                 kvp.Key.gameObject != kvp.Value.gameObject))
            {
                Destroy(kvp.Key.gameObject);
            }
        }

        itemUIEntries.Clear();

        // --- Clear Crops UI ---
        foreach (var kvp in cropUIEntries)
        {
            if (kvp.Value != null)
                Destroy(kvp.Value.gameObject);
        }

        cropUIEntries.Clear();

        // --- Clear Data ---
        itemUsesAccumilation.Clear();
        ClearViewBagItems(notify: false);

        // Re-initialize inventory instance to ensure a clean state.
        inventory = new Inventory();

        // Re-subscribe events for the new inventory instance.
        inventory.OnMoneyChanged += HandleMoneyChanged;
        inventory.OnCropsChanged += HandleCropsChanged;
        inventory.OnItemsChanged += HandleItemsChanged;

        // Refresh money UI for the new inventory.
        UpdateMoneyText();
        SyncViewSO();
    }

    public void SaveGame(ref GameData gameData)
    {
        gameData.inventory = inventory;
    }

    private bool HasMetAllCropRequirements()
    {
        LevelSO level = GameplayPageController.Instance != null
            ? GameplayPageController.Instance.LevelSO
            : null;

        if (level == null)
            return false;

        level.EnsureInitialized();

        // No crop requirements = don't win from this check.
        if (level.requiringCrops == null ||
            level.requiringCrops.Count == 0)
        {
            return false;
        }

        foreach (var requirement in level.requiringCrops)
        {
            Crop requiredCrop = requirement.Key;
            int requiredAmount = requirement.Value;

            if (requiredCrop == null || requiredAmount <= 0)
                continue;

            int currentAmount = 0;

            // Match BOTH CropID and Stars.
            foreach (var inventoryCrop in inventory.Crops)
            {
                Crop crop = inventoryCrop.Key;

                if (crop == null)
                    continue;

                if (crop.CropID == requiredCrop.CropID &&
                    crop.Stars == requiredCrop.Stars)
                {
                    currentAmount += inventoryCrop.Value;
                }
            }

            // This requirement has not been fulfilled.
            if (currentAmount < requiredAmount)
                return false;
        }

        return true;
    }
}
