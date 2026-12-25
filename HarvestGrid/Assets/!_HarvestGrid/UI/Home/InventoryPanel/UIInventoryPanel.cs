using LgTyLib.Modules.AutoBindedPanel;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

public class UIInventoryPanel : BindedPanel
{
    [Header("Data")]
    [SerializeField] public InventoryViewSO so;

    [Header("Grid Layout")]
    [SerializeField] private float storingCellSize = 100f;
    [SerializeField] private float storingCellMargin = 1f;
    [SerializeField] private float shopCellSize = 28f;
    [SerializeField] private float shopCellMargin = 0.5f;

    private const float DragThreshold = 8f;
    private const int RerollCost = 5;

    protected override object DataSource => so;

    public VisualElement FindTutorialElement(string elementName) => root?.Q<VisualElement>(elementName);


    private VisualElement inventoryStack;
    private ScrollView scrollCrops;
    private ScrollView scrollItems;
    private VisualElement shopCardsRow;
    private VisualElement unstoreZone;
    private VisualElement holderItemHost;
    private Button btnSwapBag;
    private Label lblBagCount;
    private VisualElement storingSpaceHost;
    private VisualElement storingGrid;
    private VisualElement previewLayer;
    private VisualElement placedItemsLayer;
    private VisualElement dragLayer;
    private VisualElement rerollConfirmOverlay;
    private Label lblRerollMsg;
    private Label lblStatus;

    // Selection & Drag state
    private InventoryItemData selectedPlacedItem;
    private InventoryItemData pendingDragItem;
    private bool pendingFromPlaced;
    private int pendingShopIndex = -1;
    private Vector2 pointerDownPosition;

    private InventoryItemData draggedItem;
    private bool draggedFromPlaced;
    private int draggedShopIndex = -1;
    private Vector2Int dragOriginalPivot;
    private int dragOriginalRotated;
    private VisualElement dragGhost;
    private int activePointerId = -1;
    private Vector2 lastPointerPosition;
    private bool hasHoveredPivot;
    private Vector2Int hoveredPivot;
    private bool isInternalMutation;
    private static UIInventoryPanel activePanel;
    private readonly List<(ProgressTimer timer, VisualElement fill)> itemBarProgress = new();

    private float CellStep => storingCellSize + storingCellMargin * 2f;

    protected override void OnBound()
    {
        base.OnBound();

        if (so == null && InventoryManager.HasInstance)
            so = InventoryManager.Instance.SO;
        if (so == null && ShopManager.HasInstance)
            so = ShopManager.Instance.SO;

        if (so == null)
        {
            Debug.LogWarning("[UIInventoryPanel] InventoryViewSO is not assigned.", this);
            return;
        }

        EnsureTemplatesLoaded();
        so.EnsureInitialized();

        so.OnSynced -= HandleSOSynced;
        so.OnSynced += HandleSOSynced;

        inventoryStack = root.Q<VisualElement>("inventory-stack");
        scrollCrops = root.Q<ScrollView>("scroll-Crops");
        scrollItems = root.Q<ScrollView>("scroll-Items");
        shopCardsRow = root.Q<VisualElement>("shop-cards-row");
        unstoreZone = root.Q<VisualElement>("unstore-zone");
        holderItemHost = root.Q<VisualElement>("holder-item-host");
        btnSwapBag = root.Q<Button>("btn-SwapBag");
        if (btnSwapBag != null)
            btnSwapBag.clicked += SwapBagItem;
        lblBagCount = root.Q<Label>("lbl-bag-count");
        storingSpaceHost = root.Q<VisualElement>("storing-space-host");
        dragLayer = root.Q<VisualElement>("drag-layer");
        rerollConfirmOverlay = root.Q<VisualElement>("reroll-confirm-overlay");
        lblRerollMsg = root.Q<Label>("lbl-reroll-msg");
        lblStatus = root.Q<Label>("lbl-status");

        root.focusable = true;
        root.RegisterCallback<PointerMoveEvent>(OnPointerMove);
        root.RegisterCallback<PointerUpEvent>(OnPointerUp);
        root.RegisterCallback<KeyDownEvent>(OnKeyDown);

        activePanel = this;

        if (InventoryManager.HasInstance)
        {
            isInternalMutation = true;
            InventoryManager.Instance.SyncViewSO();
            isInternalMutation = false;
        }

        if (ShopManager.HasInstance)
        {
            isInternalMutation = true;
            ShopManager.Instance.SyncViewSO();
            isInternalMutation = false;
        }

        RebuildCropBar();
        RebuildItemBar();
        RebuildShopRow();
        RebuildStoringSpace();
        UpdateBagCount();
    }

    protected override void OnDestroy()
    {
        if (activePanel == this)
            activePanel = null;

        if (so != null)
            so.OnSynced -= HandleSOSynced;

        base.OnDestroy();
    }

    public static void ResetForNewLevel()
    {
        UIInventoryPanel panel = activePanel;
        if (panel == null)
            panel = FindAnyObjectByType<UIInventoryPanel>(FindObjectsInactive.Include);
        panel?.ResetLevelUIState();
    }

    private void ResetLevelUIState()
    {
        selectedPlacedItem = null;
        pendingDragItem = null;
        pendingFromPlaced = false;
        pendingShopIndex = -1;
        dragLayer?.Clear();
        previewLayer?.Clear();
        dragGhost = null;
        draggedItem = null;
        draggedFromPlaced = false;
        draggedShopIndex = -1;
        activePointerId = -1;
        hasHoveredPivot = false;

        rerollConfirmOverlay?.AddToClassList("hidden");
        inventoryStack?.AddToClassList("inventory-stack--closed");
        SetStatus(string.Empty);

        if (so?.Data?.BagItems != null && so.Data.BagItems.Count > 0)
        {
            foreach (InventoryItemData bagItem in so.Data.BagItems)
                bagItem?.Item?.OnDestroy();
            so.Data.BagItems.Clear();
            isInternalMutation = true;
            so.Sync();
            isInternalMutation = false;
        }

        UpdateBagCount();
    }

    private void HandleSOSynced()
    {
        if (isInternalMutation || root == null)
            return;

        Refresh();
        RebuildCropBar();
        RebuildItemBar();
        RebuildShopRow();
        RebuildStoringSpace();
        UpdateBagCount();
    }

    private void EnsureTemplatesLoaded()
    {
#if UNITY_EDITOR
        if (so.footprintTemplate == null)
            so.footprintTemplate = FindTemplate("UIFootprint");
        if (so.storingSpaceTemplate == null)
            so.storingSpaceTemplate = FindTemplate("UIStoringSpace");
        if (so.shopItemTemplate == null)
            so.shopItemTemplate = FindTemplate("UIShopInventoryItem");
        if (so.cropBarItemTemplate == null)
            so.cropBarItemTemplate = FindTemplate("UICropBarItem");
        if (so.itemBarItemTemplate == null)
            so.itemBarItemTemplate = FindTemplate("UIItemBarItem");
#endif
    }

#if UNITY_EDITOR
    private static VisualTreeAsset FindTemplate(string assetName)
    {
        var guids = UnityEditor.AssetDatabase.FindAssets($"{assetName} t:VisualTreeAsset");
        if (guids.Length == 0) return null;
        return UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
            UnityEditor.AssetDatabase.GUIDToAssetPath(guids[0]));
    }
#endif

    // ============================================================
    // UI ACTIONS
    // ============================================================

    [UIAction("ToggleDrawer")]
    public void OnToggleDrawerClicked()
    {
        if (inventoryStack == null) return;
        inventoryStack.ToggleInClassList("inventory-stack--closed");
    }

    public void RebuildCropBar()
    {
        if (scrollCrops == null || so == null || so.cropBarItemTemplate == null || so.Data?.CropBarItems == null)
            return;

        scrollCrops.Clear();

        foreach (CropBarEntryData entry in so.Data.CropBarItems)
        {
            if (entry == null) continue;

            VisualElement chip = so.cropBarItemTemplate.Instantiate();
            Button btn = chip.Q<Button>("crop-bar-item") ?? chip as Button;
            var imgIcon = chip.Q<Image>("img-icon");
            var lblStars = chip.Q<Label>("lbl-stars");
            var lblAmount = chip.Q<Label>("lbl-amount");
            var lblPrice = chip.Q<Label>("lbl-price");

            if (imgIcon != null)
            {
                imgIcon.sprite = entry.Icon;
                imgIcon.scaleMode = ScaleMode.ScaleToFit;
            }
            if (lblStars != null) lblStars.text = entry.Stars.ToString();
            if (lblAmount != null)
                lblAmount.text = entry.RequiredAmount > 0 ? $"{entry.Amount}/{entry.RequiredAmount}" : entry.Amount.ToString();
            if (lblPrice != null) lblPrice.text = entry.SellPrice.ToString();

            var captured = entry;
            if (btn != null)
                btn.clicked += () => SellCrop(captured);

            scrollCrops.Add(chip);
        }
    }

    public void SellCrop(CropBarEntryData entry)
    {
        if (entry == null) return;

        if (InventoryManager.HasInstance && entry.Crop != null)
        {
            InventoryManager.Instance.SellOne(entry.Crop);
            return;
        }

        if (entry.Amount <= 0) return;
        entry.Amount--;
        so.Data.Money += entry.SellPrice;
        so.Sync();
        Refresh();
        RebuildCropBar();
    }

    public void RebuildItemBar()
    {
        itemBarProgress.Clear();

        if (scrollItems == null || so == null || so.itemBarItemTemplate == null || so.Data?.PlacedItems == null)
            return;

        scrollItems.Clear();

        foreach (InventoryItemData item in so.Data.PlacedItems)
        {
            if (item == null) continue;

            VisualElement chip = so.itemBarItemTemplate.Instantiate();
            var imgIcon = chip.Q<Image>("img-icon");
            if (imgIcon != null)
            {
                imgIcon.sprite = item.ResolvedIcon;
                imgIcon.scaleMode = ScaleMode.ScaleToFit;
            }

            var fill = chip.Q<VisualElement>("progress-fill");
            ProgressTimer timer = item.Item?.ProgressTimer;
            if (fill != null && timer != null)
            {
                fill.style.height = Length.Percent(Mathf.Clamp01(timer.Progress) * 100f);
                itemBarProgress.Add((timer, fill));
            }

            scrollItems.Add(chip);
        }
    }

    protected override void LateUpdate()
    {
        base.LateUpdate();

        for (int i = 0; i < itemBarProgress.Count; i++)
        {
            var (timer, fill) = itemBarProgress[i];
            if (timer == null || fill == null) continue;
            fill.style.height = Length.Percent(Mathf.Clamp01(timer.Progress) * 100f);
        }
    }

    [UIAction("Rotate")]
    public void OnRotateClicked()
    {
        if (draggedItem != null)
        {
            int previousRotation = draggedItem.Rotated;
            RotateDraggedItem();
            if (draggedItem != null && draggedItem.Rotated != previousRotation)
                UITutorialPanel.NotifyTutorialStepAction(12);
            return;
        }

        if (selectedPlacedItem == null || so?.Data?.StoringSpace == null)
        {
            SetStatus("Tap an item in the grid to rotate it.");
            return;
        }

        StoringSpace space = so.Data.StoringSpace;
        Footprint fp = selectedPlacedItem.ResolvedFootprint;
        if (fp == null)
            return;

        // Ensure StoringSpace has up-to-date occupancy before testing rotation
        if (!space.CheckIfRotatable(fp))
        {
            SetStatus("Cannot rotate here: blocked or out of bounds!");
            return;
        }

        space.RemoveFootprint(fp);
        fp.Rotate();
        if (!space.TryAddFootprint(fp, selectedPlacedItem.Pivot))
        {
            // Rollback if placement fails
            fp.Rotate();
            fp.Rotate();
            fp.Rotate();
            space.TryAddFootprint(fp, selectedPlacedItem.Pivot);
            SetStatus("Cannot rotate here: blocked or out of bounds!");
            return;
        }

        selectedPlacedItem.Rotated = (selectedPlacedItem.Rotated + 1) % 4;

        isInternalMutation = true;
        SyncPlacedItemToInventory(selectedPlacedItem);
        so.Sync();
        isInternalMutation = false;

        RebuildStoringSpace();
        SetStatus($"Rotated {selectedPlacedItem.ItemName}.");
        UITutorialPanel.NotifyTutorialStepAction(12);
    }

    // ============================================================
    // SHOP ROW
    // ============================================================

    public void RebuildShopRow()
    {
        if (shopCardsRow == null || so == null || so.shopItemTemplate == null || so.Data?.ShopItems == null)
            return;

        shopCardsRow.Clear();

        int count = Mathf.Min(3, so.Data.ShopItems.Count);
        for (int i = 0; i < count; i++)
        {
            ShopInventoryItemData data = so.Data.ShopItems[i];
            VisualElement card = so.shopItemTemplate.Instantiate();

            var view = new InventoryViewSO.ShopInventoryItemView();
            AttachBindedView(view, card, i, data);

            shopCardsRow.Add(card);
        }
    }

    private void AttachBindedView(BindedView view, VisualElement element, int index, object data)
    {
        // Attach & SetData are internal to LgTyLib.Modules.AutoBindedPanel,
        // so we bind via reflection or directly hook buttons if needed.
        // Instead, let's bind cleanly using public methods on ShopInventoryItemData!
        var rootEl = element.Q<VisualElement>("shop-item-root") ?? element;
        var lblName = element.Q<Label>("lbl-name");
        var footprintHost = element.Q<VisualElement>("shop-footprint-host");
        var btnBuy = element.Q<Button>("btn-Buy");
        var btnInfo = element.Q<Button>("btn-Info");

        var item = (ShopInventoryItemData)data;
        if (lblName != null) lblName.text = item.ItemName;

        rootEl.EnableInClassList("shop-card--owned", item.IsOwned);

        if (btnBuy != null)
        {
            btnBuy.EnableInClassList("shop-buy-pill--owned", item.IsOwned);
            btnBuy.text = item.IsOwned ? "Owned" : item.Price.ToString();
            btnBuy.SetEnabled(!item.IsOwned);
            btnBuy.clicked += () => BuyShopItem(index);
        }

        if (btnInfo != null)
        {
            btnInfo.clicked += () => ShowShopItemInfo(index);
        }

        if (footprintHost != null)
        {
            RenderShopFootprint(footprintHost, item);
        }

        rootEl.RegisterCallback<PointerDownEvent>(evt =>
        {
            if (evt.button != 0 || item.IsOwned || evt.target is Button) return;
            BeginDragFromShop(index, evt);
        });
    }

    public void RenderShopFootprint(VisualElement host, ShopInventoryItemData shopItem)
    {
        if (host == null || so?.footprintTemplate == null || shopItem == null)
            return;

        host.Clear();

        VisualElement fpCard = so.footprintTemplate.Instantiate();
        VisualElement fpRoot = fpCard.Q<VisualElement>("footprint-root") ?? fpCard;

        var tempData = new InventoryItemData
        {
            ItemName = shopItem.ItemName,
            Icon = shopItem.ResolvedIcon,
            Footprint = shopItem.CreateFootprint(),
            Rotated = 0
        };

        Footprint fp = tempData.ResolvedFootprint;
        int maxDim = fp?.Requiring != null
            ? Mathf.Max(fp.Requiring.GetLength(0), fp.Requiring.GetLength(1))
            : 1;
        float fitCellSize = Mathf.Min(48f, 136f / Mathf.Max(1, maxDim));

        RenderFootprintVisual(fpRoot, tempData, fitCellSize, cellMargin: shopCellMargin, hideFootprintGrid: false, isShopCard: true);
        host.Add(fpRoot);
    }

    public void BuyShopItem(int index)
    {
        if (so?.Data?.ShopItems == null || index < 0 || index >= so.Data.ShopItems.Count)
            return;

        ShopInventoryItemData shopItem = so.Data.ShopItems[index];
        if (shopItem.IsOwned)
            return;

        if (!TrySpendMoney(shopItem.Price))
        {
            SetStatus("Not enough coins!");
            return;
        }

        shopItem.IsOwned = true;

        var newItem = new InventoryItemData
        {
            ItemName = shopItem.ItemName,
            Price = shopItem.Price,
            Icon = shopItem.ResolvedIcon,
            Item = shopItem.Item != null ? shopItem.Item.Clone() : null,
            Footprint = shopItem.CreateFootprint(),
            Rotated = 0
        };

        isInternalMutation = true;
        // Put purchased item into the temporary holder (BagItems), not directly into StoringSpace
        so.Data.BagItems.Add(newItem);
        so.Sync();
        isInternalMutation = false;

        if (ShopManager.HasInstance)
            ShopManager.Instance.NotifyItemBought(index);

        Refresh();
        RebuildShopRow();
        UpdateBagCount();
    }

    public void ShowShopItemInfo(int index)
    {
        if (ShopManager.HasInstance)
            ShopManager.Instance.ShowItemInfo(index);

        if (so?.Data?.ShopItems == null || index < 0 || index >= so.Data.ShopItems.Count)
            return;

        var item = so.Data.ShopItems[index];
        SetStatus($"{item.ItemName}: {item.Description} ({item.Width}x{item.Height})");
    }

    [UIAction("Reroll")]
    public void OnRerollClicked()
    {
        if (!ShopManager.HasInstance)
        {
            SetStatus("Shop is unavailable.");
            return;
        }

        if (so?.Data?.BagItems != null && so.Data.BagItems.Count > 0)
        {
            int halfRefund = CalculateHolderHalfPrice();
            if (lblRerollMsg != null)
                lblRerollMsg.text = $"Sell {so.Data.BagItems.Count} item(s) in holder for half price (+{halfRefund} coins) and spend {RerollCost} coins to reroll?";

            rerollConfirmOverlay?.RemoveFromClassList("hidden");
            return;
        }

        if (!TrySpendMoney(RerollCost))
        {
            SetStatus($"Not enough coins! Reroll costs {RerollCost}.");
            return;
        }

        ShopManager.Instance.RerollShop();
        NotifyTutorialRerollCompleted();
    }

    [UIAction("ConfirmSellReroll")]
    public void OnConfirmSellRerollClicked()
    {
        int halfRefund = CalculateHolderHalfPrice();

        int currentMoney = InventoryManager.HasInstance && InventoryManager.Instance.Inventory != null
            ? InventoryManager.Instance.Inventory.Money
            : so?.Data?.Money ?? 0;
        if (currentMoney + halfRefund < RerollCost)
        {
            SetStatus($"Not enough coins! Reroll costs {RerollCost}.");
            return;
        }

        AddMoney(halfRefund);
        if (!TrySpendMoney(RerollCost))
        {
            SetStatus($"Not enough coins! Reroll costs {RerollCost}.");
            return;
        }

        so?.Data?.BagItems?.Clear();
        rerollConfirmOverlay?.AddToClassList("hidden");

        if (so != null)
        {
            isInternalMutation = true;
            so.Sync();
            isInternalMutation = false;
        }

        Refresh();
        UpdateBagCount();

        ShopManager.Instance.RerollShop();
        NotifyTutorialRerollCompleted();
    }

    [UIAction("CancelSellReroll")]
    public void OnCancelSellRerollClicked()
    {
        rerollConfirmOverlay?.AddToClassList("hidden");
    }

    private void NotifyTutorialRerollCompleted()
    {
        UITutorialPanel.NotifyTutorialStepAction(7);
        UITutorialPanel.NotifyTutorialStepAction(14);
    }

    private int CalculateHolderHalfPrice()
    {
        if (so?.Data?.BagItems == null) return 0;
        int total = 0;
        foreach (var item in so.Data.BagItems)
        {
            if (item == null) continue;
            total += item.ResolvedPrice / 2;
        }
        return total;
    }

    private void AddMoney(int amount)
    {
        if (amount <= 0) return;

        if (InventoryManager.HasInstance && InventoryManager.Instance.Inventory != null)
        {
            InventoryManager.Instance.AddMoney(amount);
            if (so?.Data != null)
                so.Data.Money = InventoryManager.Instance.Inventory.Money;
        }
        else if (so?.Data != null)
        {
            so.Data.Money += amount;
        }
    }

    // ============================================================
    // STORING SPACE RENDERING
    // ============================================================

    public void RebuildStoringSpace()
    {
        if (storingSpaceHost == null || so == null || so.storingSpaceTemplate == null || so.Data?.StoringSpace == null)
            return;

        storingSpaceHost.Clear();
        
        VisualElement spaceRoot = so.storingSpaceTemplate.Instantiate();
        storingGrid = spaceRoot.Q<VisualElement>("storing-grid");
        previewLayer = spaceRoot.Q<VisualElement>("preview-layer");
        placedItemsLayer = spaceRoot.Q<VisualElement>("placed-items-layer");

        StoringSpace space = so.Data.StoringSpace;
        space.UpdateOccupiedDataFully(null);
        ReapplyPlacedItemsToSpace(space);

        StoringCellType[,] cells = space.Cells;
        int width = cells.GetLength(0);
        int height = cells.GetLength(1);

        int maxGridDim = Mathf.Max(width, height, 1);
        float maxAllowedCell = Mathf.Min(700f / Mathf.Max(1, width), 720f / Mathf.Max(1, height)) - storingCellMargin * 2f;
        if (storingCellSize > maxAllowedCell)
            storingCellSize = Mathf.Floor(maxAllowedCell);

        // Top row first in flex-column so y=0 is at the bottom, matching StoringSpace.cs
        for (int y = height - 1; y >= 0; y--)
        {
            var row = new VisualElement();
            row.AddToClassList("storing-row");

            for (int x = 0; x < width; x++)
            {
                var cell = new VisualElement();
                cell.AddToClassList("storing-cell");
                cell.style.width = storingCellSize;
                cell.style.height = storingCellSize;
                cell.style.marginLeft = storingCellMargin;
                cell.style.marginRight = storingCellMargin;
                cell.style.marginTop = storingCellMargin;
                cell.style.marginBottom = storingCellMargin;

                switch (cells[x, y])
                {
                    case StoringCellType.Unavailable:
                        cell.AddToClassList("storing-cell--unavailable");
                        break;
                    case StoringCellType.Occupied:
                        cell.AddToClassList("storing-cell--occupied");
                        break;
                }

                row.Add(cell);
            }

            storingGrid.Add(row);
        }

        RenderPlacedItems(height);
        storingSpaceHost.Add(spaceRoot);
    }

    private void ReapplyPlacedItemsToSpace(StoringSpace space)
    {
        if (so.Data.PlacedItems == null) return;

        foreach (var placed in so.Data.PlacedItems)
        {
            Footprint fp = placed?.ResolvedFootprint;
            if (fp == null) continue;
            if (placed == draggedItem && draggedFromPlaced) continue;
            space.TryAddFootprint(fp, placed.Pivot);
        }
    }

    private void RenderPlacedItems(int gridHeight)
    {
        if (placedItemsLayer == null || so.footprintTemplate == null || so.Data.PlacedItems == null)
            return;

        placedItemsLayer.Clear();

        foreach (var placed in so.Data.PlacedItems)
        {
            Footprint fp = placed?.ResolvedFootprint;
            if (fp?.Requiring == null) continue;
            if (placed == draggedItem && draggedFromPlaced) continue;

            VisualElement card = so.footprintTemplate.Instantiate();
            VisualElement rootEl = card.Q<VisualElement>("footprint-root") ?? card;
            rootEl.AddToClassList("footprint-card--placed");
            if (placed == selectedPlacedItem)
                rootEl.AddToClassList("footprint-card--selected");

            RenderFootprintVisual(rootEl, placed, storingCellSize, cellMargin: storingCellMargin, hideFootprintGrid: true, isShopCard: false);

            int fpWidth = fp.Requiring.GetLength(0);
            int fpHeight = fp.Requiring.GetLength(1);

            float left = placed.Pivot.x * CellStep;
            float top = (gridHeight - placed.Pivot.y - fpHeight) * CellStep;

            rootEl.style.left = left;
            rootEl.style.top = top;
            rootEl.style.width = fpWidth * CellStep;
            rootEl.style.height = fpHeight * CellStep;

            var captured = placed;
            rootEl.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.button != 0) return;
                evt.StopPropagation();
                selectedPlacedItem = captured;
                BeginDragFromPlaced(captured, evt);
            });

            placedItemsLayer.Add(rootEl);
        }
    }

    // ============================================================
    // FOOTPRINT + SPRITE ICON RENDERING (ICON ALWAYS ON TOP)
    // ============================================================

    public void RenderFootprintVisual(
        VisualElement cardRoot,
        InventoryItemData item,
        float cellSize,
        float cellMargin,
        bool hideFootprintGrid,
        bool isShopCard)
    {
        if (cardRoot == null || item == null) return;

        var visualEl = cardRoot.Q<VisualElement>("footprint-visual");
        var gridEl = cardRoot.Q<VisualElement>("footprint-grid");
        var imgIcon = cardRoot.Q<Image>("img-icon");

        Footprint fp = item.ResolvedFootprint;
        bool[,] req = fp?.Requiring;
        if (req == null || req.GetLength(0) == 0 || req.GetLength(1) == 0)
            return;

        int width = req.GetLength(0);
        int height = req.GetLength(1);
        float step = cellSize + cellMargin * 2f;
        float totalW = width * step;
        float totalH = height * step;

        if (visualEl != null)
        {
            visualEl.style.width = totalW;
            visualEl.style.height = totalH;
        }

        if (gridEl != null)
        {
            gridEl.Clear();
            gridEl.style.display = hideFootprintGrid ? DisplayStyle.None : DisplayStyle.Flex;

            if (!hideFootprintGrid)
            {
                string activeClass = isShopCard ? "footprint-cell--shop-active" : "footprint-cell--active";

                for (int y = height - 1; y >= 0; y--)
                {
                    var row = new VisualElement();
                    row.AddToClassList("footprint-row");

                    for (int x = 0; x < width; x++)
                    {
                        var cell = new VisualElement();
                        cell.AddToClassList("footprint-cell");
                        cell.AddToClassList(req[x, y] ? activeClass : "footprint-cell--empty");
                        cell.style.width = cellSize;
                        cell.style.height = cellSize;
                        cell.style.marginLeft = cellMargin;
                        cell.style.marginRight = cellMargin;
                        cell.style.marginTop = cellMargin;
                        cell.style.marginBottom = cellMargin;
                        row.Add(cell);
                    }

                    gridEl.Add(row);
                }
            }
        }

        if (imgIcon != null)
        {
            Sprite sprite = item.ResolvedIcon;
            imgIcon.sprite = sprite;
            imgIcon.scaleMode = ScaleMode.ScaleToFit;
            imgIcon.pickingMode = PickingMode.Ignore;
            imgIcon.style.display = sprite != null ? DisplayStyle.Flex : DisplayStyle.None;

            // The footprint dimensions are already swapped for 90/270-degree
            // rotations. Size the icon in its unrotated orientation before
            // applying the visual rotation, then center it in the rotated box.
            bool swapsDimensions = Mathf.Abs(item.Rotated) % 2 == 1;
            float iconWidth = (swapsDimensions ? totalH : totalW) - 4f;
            float iconHeight = (swapsDimensions ? totalW : totalH) - 4f;
            imgIcon.style.left = (totalW - iconWidth) * 0.5f;
            imgIcon.style.top = (totalH - iconHeight) * 0.5f;
            imgIcon.style.right = StyleKeyword.Auto;
            imgIcon.style.bottom = StyleKeyword.Auto;
            imgIcon.style.width = iconWidth;
            imgIcon.style.height = iconHeight;
            imgIcon.style.rotate = new Rotate(new Angle(item.Rotated * 90f, AngleUnit.Degree));
            imgIcon.BringToFront();
        }
    }

    // ============================================================
    // DRAG & DROP + CLICK TO ROTATE
    // ============================================================

    public void BeginDragFromShop(int shopIndex, PointerDownEvent evt)
    {
        if (draggedItem != null || pendingDragItem != null) return;
        if (so?.Data?.ShopItems == null || shopIndex < 0 || shopIndex >= so.Data.ShopItems.Count) return;

        ShopInventoryItemData shopItem = so.Data.ShopItems[shopIndex];
        if (shopItem.IsOwned || so.Data.Money < shopItem.Price)
        {
            SetStatus(shopItem.IsOwned ? "Already owned." : "Not enough coins!");
            return;
        }

        var tempItem = new InventoryItemData
        {
            ItemName = shopItem.ItemName,
            Icon = shopItem.ResolvedIcon,
            Item = shopItem.Item,
            Footprint = shopItem.CreateFootprint(),
            Rotated = 0
        };

        pendingShopIndex = shopIndex;
        BeginPointerPress(tempItem, fromPlaced: false, evt);
    }

    public void BeginDragFromBag(InventoryItemData item, PointerDownEvent evt)
    {
        if (item == null || draggedItem != null || pendingDragItem != null) return;
        pendingShopIndex = -1;
        BeginPointerPress(item, fromPlaced: false, evt);
    }

    private void BeginDragFromPlaced(InventoryItemData item, PointerDownEvent evt)
    {
        if (item == null || draggedItem != null || pendingDragItem != null) return;
        pendingShopIndex = -1;
        BeginPointerPress(item, fromPlaced: true, evt);
    }

    private void BeginPointerPress(InventoryItemData item, bool fromPlaced, PointerDownEvent evt)
    {
        pendingDragItem = item;
        pendingFromPlaced = fromPlaced;
        activePointerId = evt.pointerId;
        pointerDownPosition = evt.position;
        lastPointerPosition = evt.position;

        root.CapturePointer(activePointerId);
        root.Focus();
    }

    private void PromotePendingToDrag(Vector2 currentPosition)
    {
        InventoryItemData item = pendingDragItem;
        bool fromPlaced = pendingFromPlaced;
        draggedShopIndex = pendingShopIndex;
        pendingDragItem = null;
        pendingShopIndex = -1;

        if (fromPlaced)
        {
            dragOriginalPivot = item.Pivot;
            dragOriginalRotated = item.Rotated;
            so.Data.StoringSpace.RemoveFootprint(item.ResolvedFootprint);
        }

        StartDrag(item, fromPlaced, currentPosition);

        if (fromPlaced)
            RebuildStoringSpace();
    }

    private void StartDrag(InventoryItemData item, bool fromPlaced, Vector2 pointerPos)
    {
        draggedItem = item;
        draggedFromPlaced = fromPlaced;
        lastPointerPosition = pointerPos;

        CreateDragGhost();
        PositionDragGhost(pointerPos);
        UpdatePlacementPreview(pointerPos);

        SetStatus($"Dragging {item.ItemName}. Press R or right-click to rotate.");
    }

    private void CreateDragGhost()
    {
        if (dragLayer == null || so.footprintTemplate == null || draggedItem == null)
            return;

        dragLayer.Clear();
        VisualElement instance = so.footprintTemplate.Instantiate();
        dragGhost = instance.Q<VisualElement>("footprint-root") ?? instance;
        dragGhost.AddToClassList("footprint-card--ghost");
        dragGhost.pickingMode = PickingMode.Ignore;

        // Hide footprint cells while dragging/hovering so only the icon + green/red prediction cells show
        RenderFootprintVisual(dragGhost, draggedItem, storingCellSize, cellMargin: storingCellMargin, hideFootprintGrid: true, isShopCard: false);
        dragLayer.Add(dragGhost);
    }

    private void PositionDragGhost(Vector2 panelPos)
    {
        Footprint fp = draggedItem?.ResolvedFootprint;
        if (dragGhost == null || dragLayer == null || fp?.Requiring == null)
            return;

        Vector2 local = dragLayer.WorldToLocal(panelPos);
        int w = fp.Requiring.GetLength(0);
        int h = fp.Requiring.GetLength(1);
        float ghostW = w * CellStep;
        float ghostH = h * CellStep;

        dragGhost.style.left = local.x - ghostW * 0.5f;
        dragGhost.style.top = local.y - ghostH * 0.5f;
        dragGhost.style.width = ghostW;
        dragGhost.style.height = ghostH;
    }

    private void OnPointerMove(PointerMoveEvent evt)
    {
        if (evt.pointerId != activePointerId)
            return;

        if (draggedItem == null && pendingDragItem != null)
        {
            Vector2 delta = (Vector2)evt.position - pointerDownPosition;
            if (delta.sqrMagnitude >= DragThreshold * DragThreshold)
                PromotePendingToDrag(evt.position);
            return;
        }

        if (draggedItem == null)
            return;

        lastPointerPosition = evt.position;
        PositionDragGhost(evt.position);
        UpdatePlacementPreview(evt.position);
    }

    private void OnPointerUp(PointerUpEvent evt)
    {
        if (evt.pointerId != activePointerId)
            return;

        if (draggedItem == null && pendingDragItem != null)
        {
            if (root.HasPointerCapture(activePointerId))
                root.ReleasePointer(activePointerId);

            InventoryItemData clickedItem = pendingDragItem;
            bool wasPlaced = pendingFromPlaced;
            pendingDragItem = null;
            pendingShopIndex = -1;
            activePointerId = -1;

            if (evt.button == 0 && wasPlaced)
            {
                selectedPlacedItem = clickedItem;
                OnRotateClicked();
            }

            return;
        }

        if (draggedItem == null)
            return;

        if (evt.button == 1)
        {
            int previousRotation = draggedItem.Rotated;
            RotateDraggedItem();
            if (draggedItem != null && draggedItem.Rotated != previousRotation)
                UITutorialPanel.NotifyTutorialStepAction(12);
            return;
        }

        if (evt.button != 0)
            return;

        FinishDrag(evt.position);
    }

    private void OnKeyDown(KeyDownEvent evt)
    {
        if (evt.keyCode == KeyCode.R)
        {
            OnRotateClicked();
            evt.StopPropagation();
        }
    }

    private void RotateDraggedItem()
    {
        Footprint fp = draggedItem?.ResolvedFootprint;
        if (fp == null) return;

        fp.Rotate();
        draggedItem.Rotated = (draggedItem.Rotated + 1) % 4;

        CreateDragGhost();
        PositionDragGhost(lastPointerPosition);
        UpdatePlacementPreview(lastPointerPosition);
    }

    private void UpdatePlacementPreview(Vector2 panelPos)
    {
        hasHoveredPivot = false;
        Footprint fp = draggedItem?.ResolvedFootprint;
        if (previewLayer == null || storingGrid == null || fp?.Requiring == null)
            return;

        previewLayer.Clear();

        StoringSpace space = so.Data.StoringSpace;
        int gridW = space.Cells.GetLength(0);
        int gridH = space.Cells.GetLength(1);

        Vector2 local = storingGrid.WorldToLocal(panelPos);
        if (local.x < 0 || local.y < 0 || local.x > gridW * CellStep || local.y > gridH * CellStep)
            return;

        int fpW = fp.Requiring.GetLength(0);
        int fpH = fp.Requiring.GetLength(1);

        int pivotX = Mathf.FloorToInt((local.x - fpW * CellStep * 0.5f) / CellStep + 0.5f);
        int topRow = Mathf.FloorToInt((local.y - fpH * CellStep * 0.5f) / CellStep + 0.5f);
        int pivotY = gridH - topRow - fpH;

        hoveredPivot = new Vector2Int(pivotX, pivotY);
        hasHoveredPivot = true;

        bool canPlace = CanPreviewPlace(space, fp, hoveredPivot);
        string cssClass = canPlace ? "preview-cell--valid" : "preview-cell--invalid";

        foreach (Vector2Int cellPos in fp.ToSpace(hoveredPivot))
        {
            if (cellPos.x < 0 || cellPos.y < 0 || cellPos.x >= gridW || cellPos.y >= gridH)
                continue;

            var preview = new VisualElement();
            preview.AddToClassList("preview-cell");
            preview.AddToClassList(cssClass);
            preview.pickingMode = PickingMode.Ignore;
            preview.style.left = cellPos.x * CellStep + storingCellMargin;
            preview.style.top = (gridH - 1 - cellPos.y) * CellStep + storingCellMargin;
            preview.style.width = storingCellSize;
            preview.style.height = storingCellSize;
            previewLayer.Add(preview);
        }
    }

    private static bool CanPreviewPlace(StoringSpace space, Footprint footprint, Vector2Int pivot)
    {
        if (space?.Cells == null || footprint?.Requiring == null) return false;
        int gridW = space.Cells.GetLength(0);
        int gridH = space.Cells.GetLength(1);

        foreach (Vector2Int pos in footprint.ToSpace(pivot))
        {
            if (pos.x < 0 || pos.y < 0 || pos.x >= gridW || pos.y >= gridH)
                return false;

            if (space.Cells[pos.x, pos.y] != StoringCellType.Available)
                return false;
        }

        return true;
    }

    private static bool TryFindFirstValidPivot(StoringSpace space, Footprint footprint, out Vector2Int foundPivot)
    {
        foundPivot = default;
        if (space?.Cells == null || footprint?.Requiring == null) return false;

        int gridW = space.Cells.GetLength(0);
        int gridH = space.Cells.GetLength(1);

        for (int y = gridH - 1; y >= 0; y--)
        {
            for (int x = 0; x < gridW; x++)
            {
                var p = new Vector2Int(x, y);
                if (CanPreviewPlace(space, footprint, p))
                {
                    foundPivot = p;
                    return true;
                }
            }
        }

        return false;
    }

    private void FinishDrag(Vector2 dropPos)
    {
        if (root.HasPointerCapture(activePointerId))
            root.ReleasePointer(activePointerId);

        StoringSpace space = so.Data.StoringSpace;
        Footprint fp = draggedItem.ResolvedFootprint;

        isInternalMutation = true;

        // Check if dropped into the unstore/bag zone
        if (draggedFromPlaced && unstoreZone != null && unstoreZone.worldBound.Contains(dropPos))
        {
            so.Data.PlacedItems.Remove(draggedItem);
            so.Data.BagItems.Add(draggedItem);
            RemoveItemFromInventory(draggedItem);
            selectedPlacedItem = null;
            SetStatus($"Moved {draggedItem.ItemName} to Bag.");
            UITutorialPanel.NotifyTutorialStepAction(13);
        }
        else if (hasHoveredPivot && space.TryAddFootprint(fp, hoveredPivot))
        {
            draggedItem.Pivot = hoveredPivot;
            selectedPlacedItem = draggedItem;

            if (draggedShopIndex >= 0 && draggedShopIndex < so.Data.ShopItems.Count)
            {
                var shopItem = so.Data.ShopItems[draggedShopIndex];
                if (TrySpendMoney(shopItem.Price))
                {
                    shopItem.IsOwned = true;
                    if (shopItem.Item != null && draggedItem.Item == null)
                        draggedItem.Item = shopItem.Item.Clone();
                    so.Data.PlacedItems.Add(draggedItem);
                    SyncPlacedItemToInventory(draggedItem);
                    if (ShopManager.HasInstance)
                        ShopManager.Instance.NotifyItemBought(draggedShopIndex);
                    SetStatus($"Bought and placed {draggedItem.ItemName}!");
                }
                else
                {
                    space.RemoveFootprint(fp);
                    SetStatus("Not enough coins!");
                }
            }
            else if (!draggedFromPlaced)
            {
                so.Data.BagItems.Remove(draggedItem);
                so.Data.PlacedItems.Add(draggedItem);
                SyncPlacedItemToInventory(draggedItem);
                SetStatus($"Placed {draggedItem.ItemName} at ({hoveredPivot.x}, {hoveredPivot.y}).");
                UITutorialPanel.NotifyTutorialStepAction(9);
            }
            else
            {
                SyncPlacedItemToInventory(draggedItem);
                SetStatus($"Moved {draggedItem.ItemName} to ({hoveredPivot.x}, {hoveredPivot.y}).");
            }
        }
        else
        {
            if (draggedFromPlaced)
            {
                while (draggedItem.Rotated != dragOriginalRotated)
                {
                    fp.Rotate();
                    draggedItem.Rotated = (draggedItem.Rotated + 1) % 4;
                }
                space.TryAddFootprint(fp, dragOriginalPivot);
                SetStatus("Invalid placement — restored previous position.");
            }
            else
            {
                SetStatus("Invalid placement.");
            }
        }

        dragLayer?.Clear();
        previewLayer?.Clear();
        dragGhost = null;
        draggedItem = null;
        draggedShopIndex = -1;
        activePointerId = -1;
        hasHoveredPivot = false;

        so.Sync();
        isInternalMutation = false;
        Refresh();
        RebuildCropBar();
        RebuildItemBar();
        RebuildShopRow();
        RebuildStoringSpace();
        UpdateBagCount();
    }

    private bool TrySpendMoney(int amount)
    {
        if (amount <= 0) return true;

        if (InventoryManager.HasInstance && InventoryManager.Instance.Inventory != null)
        {
            if (!InventoryManager.Instance.RemoveMoney(amount))
                return false;

            so.Data.Money = InventoryManager.Instance.Inventory.Money;
            return true;
        }

        if (so.Data.Money < amount)
            return false;

        so.Data.Money -= amount;
        return true;
    }

    private void SyncPlacedItemToInventory(InventoryItemData data)
    {
        if (data == null) return;

        if (data.StoredObject != null)
        {
            data.StoredObject.Pivot = data.Pivot;
            data.StoredObject.Rotated = data.Rotated;
        }
        else if (data.Item != null && InventoryManager.HasInstance && InventoryManager.Instance.Inventory != null)
        {
            data.Item.SetFootprint(data.ResolvedFootprint);
            data.StoredObject = new StoredObject(data.Item, data.Rotated, data.Pivot);
            InventoryManager.Instance.Inventory.AddItem(data.StoredObject);
        }

        if (data.Item?.ProgressTimer != null)
            data.Item.Start();

        if (StoringSpaceManager.HasInstance)
            StoringSpaceManager.Instance.RefreshVisuals();
    }

    private void RemoveItemFromInventory(InventoryItemData data)
    {
        data?.Item?.OnDestroy();

        if (data?.StoredObject != null && InventoryManager.HasInstance && InventoryManager.Instance.Inventory != null)
        {
            InventoryManager.Instance.Inventory.RemoveItem(data.StoredObject);
            data.StoredObject = null;
        }

        if (StoringSpaceManager.HasInstance)
            StoringSpaceManager.Instance.RefreshVisuals();
    }

    public void SwapBagItem()
    {
        if (so?.Data?.BagItems == null || so.Data.BagItems.Count <= 1)
            return;

        int lastIdx = so.Data.BagItems.Count - 1;
        InventoryItemData last = so.Data.BagItems[lastIdx];
        so.Data.BagItems.RemoveAt(lastIdx);
        so.Data.BagItems.Insert(0, last);
        UpdateBagCount();
    }

    private void UpdateBagCount()
    {
        if (holderItemHost != null && so?.Data?.BagItems != null && so.footprintTemplate != null)
        {
            holderItemHost.Clear();

            if (so.Data.BagItems.Count > 0)
            {
                InventoryItemData holderItem = so.Data.BagItems[so.Data.BagItems.Count - 1];
                VisualElement fpCard = so.footprintTemplate.Instantiate();
                VisualElement fpRoot = fpCard.Q<VisualElement>("footprint-root") ?? fpCard;

                Footprint fp = holderItem.ResolvedFootprint;
                int maxDim = fp?.Requiring != null
                    ? Mathf.Max(fp.Requiring.GetLength(0), fp.Requiring.GetLength(1))
                    : 1;
                float holderFitCell = Mathf.Min(48f, 150f / Mathf.Max(1, maxDim));

                RenderFootprintVisual(fpRoot, holderItem, cellSize: holderFitCell, cellMargin: 1f, hideFootprintGrid: false, isShopCard: true);

                var captured = holderItem;
                fpRoot.RegisterCallback<PointerDownEvent>(evt =>
                {
                    if (evt.button != 0) return;
                    evt.StopPropagation();
                    BeginDragFromBag(captured, evt);
                });

                holderItemHost.Add(fpRoot);
            }
        }

        if (btnSwapBag != null && so?.Data?.BagItems != null)
            btnSwapBag.style.display = so.Data.BagItems.Count > 1 ? DisplayStyle.Flex : DisplayStyle.None;

        if (lblBagCount != null && so?.Data?.BagItems != null)
            lblBagCount.text = so.Data.BagItems.Count > 1 ? $"x{so.Data.BagItems.Count}" : string.Empty;
    }

    private void SetStatus(string message)
    {
        if (lblStatus != null)
            lblStatus.text = message;
    }
}
