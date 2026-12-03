using LgTyLib.Modules.AutoBindedPanel;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

[CreateAssetMenu(fileName = "InventoryViewSO", menuName = "Scriptable Objects/View/InventoryViewSO")]
public class InventoryViewSO : ViewSO<InventoryViewData>
{
    [Header("UXML Templates")]
    public VisualTreeAsset footprintTemplate;
    public VisualTreeAsset storingSpaceTemplate;
    public VisualTreeAsset shopItemTemplate;
    public VisualTreeAsset cropBarItemTemplate;
    public VisualTreeAsset itemBarItemTemplate;

    [UIField.Sync(nameof(MoneyTextLink))]
    public string MoneyText;
    string MoneyTextLink => Data != null ? Data.Money.ToString("N0") : "0";

    public event Action OnSynced;

    public void NotifySynced()
    {
        Sync();
        OnSynced?.Invoke();
    }

    private void Reset()
    {
        InitializeDefaultData();
    }

    public void EnsureInitialized()
    {
        if (Data == null)
        {
            InitializeDefaultData();
            return;
        }

        if (Data.StoringSpace == null || Data.StoringSpace.Cells == null ||
            Data.StoringSpace.Cells.GetLength(0) == 0 || Data.StoringSpace.Cells.GetLength(1) == 0)
        {
            Data.StoringSpace = new StoringSpace(4, 4);
        }

        Data.BagItems ??= new List<InventoryItemData>();
        Data.PlacedItems ??= new List<InventoryItemData>();
        Data.ShopItems ??= new List<ShopInventoryItemData>();
        Data.CropBarItems ??= new List<CropBarEntryData>();
        Sync();
    }

    public void InitializeDefaultData()
    {
        var defaultData = new InventoryViewData
        {
            Money = 20,
            StoringSpace = new StoringSpace(4, 4),
            BagItems = new List<InventoryItemData>(),
            PlacedItems = new List<InventoryItemData>(),
            ShopItems = new List<ShopInventoryItemData>
            {
                new ShopInventoryItemData
                {
                    ItemName = "CucumberSeed",
                    Description = "Grows fresh cucumbers.",
                    Price = 2,
                    Width = 2,
                    Height = 2,
                    Mask = new[] { true, true, true, true }
                },
                new ShopInventoryItemData
                {
                    ItemName = "LightBuff",
                    Description = "Speeds up nearby crops.",
                    Price = 1,
                    Width = 1,
                    Height = 3,
                    Mask = new[] { true, true, true }
                },
                new ShopInventoryItemData
                {
                    ItemName = "LongScythe",
                    Description = "Harvests in an L-shape.",
                    Price = 3,
                    Width = 2,
                    Height = 3,
                    Mask = new[] { true, false, true, false, true, true }
                }
            }
        };

        SetData(defaultData);
    }

    public static Footprint CreateFootprint(int width, int height, bool[] rowMajorBottomToTop)
    {
        bool[,] grid = new bool[width, height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int idx = y * width + x;
                grid[x, y] = rowMajorBottomToTop != null && idx < rowMajorBottomToTop.Length
                    ? rowMajorBottomToTop[idx]
                    : true;
            }
        }
        return new Footprint(grid);
    }

    public class ShopInventoryItemView : BindedView<ShopInventoryItemData>
    {
        private Label lblName;
        private VisualElement footprintHost;
        private Button btnBuy;
        private UIInventoryPanel InventoryPanel => (UIInventoryPanel)Owner;

        protected override void OnAttached()
        {
            lblName = Root.Q<Label>("lbl-name");
            footprintHost = Root.Q<VisualElement>("shop-footprint-host");
            btnBuy = Root.Q<Button>("btn-Buy");

            Root.RegisterCallback<PointerDownEvent>(OnPointerDown);
        }

        protected override void OnBind()
        {
            if (Item == null || InventoryPanel == null) return;

            if (lblName != null) lblName.text = Item.ItemName;

            Root.EnableInClassList("shop-card--owned", Item.IsOwned);

            if (btnBuy != null)
            {
                btnBuy.EnableInClassList("shop-buy-pill--owned", Item.IsOwned);
                btnBuy.text = Item.IsOwned ? "Owned" : Item.Price.ToString();
                btnBuy.SetEnabled(!Item.IsOwned);
            }

            if (footprintHost != null)
                InventoryPanel.RenderShopFootprint(footprintHost, Item);
        }

        private void OnPointerDown(PointerDownEvent evt)
        {
            if (evt.button != 0 || Item == null || Item.IsOwned || InventoryPanel == null) return;
            // Don't start drag if clicking the Buy or Info buttons
            if (evt.target is Button) return;
            InventoryPanel.BeginDragFromShop(Index, evt);
        }

        [UIAction("Buy")]
        private void Buy()
        {
            InventoryPanel?.BuyShopItem(Index);
        }

        [UIAction("Info")]
        private void Info()
        {
            InventoryPanel?.ShowShopItemInfo(Index);
        }
    }
}

[Serializable]
public class InventoryViewData
{
    public int Money = 20;
    public StoringSpace StoringSpace = new(4, 4);
    public List<InventoryItemData> BagItems = new();
    public List<InventoryItemData> PlacedItems = new();
    public List<ShopInventoryItemData> ShopItems = new();
    public List<CropBarEntryData> CropBarItems = new();
}

[Serializable]
public class CropBarEntryData
{
    public Crop Crop;
    public string CropName;
    public Sprite Icon;
    public int Stars;
    public int Amount;
    public int RequiredAmount;
    public int SellPrice;
}

[Serializable]
public class InventoryItemData
{
    public string ItemName;
    public int Price;
    public Sprite Icon;
    public Item Item;
    public StoredObject StoredObject;
    public Footprint Footprint;
    public int Rotated;
    public Vector2Int Pivot;

    public int ResolvedPrice => Item != null ? Item.Price : Price;
    public Sprite ResolvedIcon => Icon != null ? Icon : Item?.Icon;
    public Footprint ResolvedFootprint => Footprint ?? Item?.Footprint;
}

[Serializable]
public class ShopInventoryItemData
{
    public string ItemName;
    public string Description;
    public int Price = 1;
    public Sprite Icon;
    public Item Item;
    public int Width = 1;
    public int Height = 1;
    public bool[] Mask = { true };
    public bool IsOwned;

    public Sprite ResolvedIcon => Icon != null ? Icon : Item?.Icon;

    public Footprint CreateFootprint()
    {
        if (Item != null && Item.Footprint != null)
            return Item.Footprint.Clone();

        return InventoryViewSO.CreateFootprint(Mathf.Max(1, Width), Mathf.Max(1, Height), Mask);
    }
}
