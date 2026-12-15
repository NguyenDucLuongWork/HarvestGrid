using HarvestGrid.Managers;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Populates the item info overlay declared in UIInventoryPanel.uxml.
/// </summary>
public sealed class UIItemInfoOverlay : MonoBehaviour
{
    private PanelRenderer panelRenderer;
    private VisualElement overlay;
    private Label title;
    private Label duration;
    private Label price;
    private Image icon;
    private VisualElement footprint;
    private VisualElement uses;
    private VisualElement inventoryStack;
    private VisualElement rerollConfirmOverlay;
    private Item displayedItem;
    private bool wasPausedBeforeOpen;
    private bool isOpen;

    public static void ShowGlobalItemInfo(Item item)
    {
        if (item == null)
            return;

        UIInventoryPanel inventoryPanel = FindFirstObjectByType<UIInventoryPanel>(FindObjectsInactive.Include);
        if (inventoryPanel == null)
        {
            Debug.LogWarning("[UIItemInfoOverlay] Could not find the inventory UI panel.");
            return;
        }

        UIItemInfoOverlay info = inventoryPanel.GetComponent<UIItemInfoOverlay>();
        if (info == null)
            info = inventoryPanel.gameObject.AddComponent<UIItemInfoOverlay>();

        info.Show(item);
    }

    public static void ResetForNewLevel()
    {
        UIInventoryPanel inventoryPanel = FindFirstObjectByType<UIInventoryPanel>(FindObjectsInactive.Include);
        if (inventoryPanel == null)
            return;

        UIItemInfoOverlay info = inventoryPanel.GetComponent<UIItemInfoOverlay>();
        if (info == null)
            info = inventoryPanel.gameObject.AddComponent<UIItemInfoOverlay>();

        info.ResetPanelState();
    }

    private void Awake()
    {
        panelRenderer = GetComponent<PanelRenderer>();
        if (panelRenderer != null)
            panelRenderer.RegisterUIReloadCallback(OnUIReload);
    }

    private void OnDestroy()
    {
        if (panelRenderer != null)
            panelRenderer.UnregisterUIReloadCallback(OnUIReload);
    }

    private void OnUIReload(PanelRenderer renderer, VisualElement root, int version)
    {
        overlay = root.Q<VisualElement>("item-info-overlay");
        title = root.Q<Label>("item-info-title");
        duration = root.Q<Label>("item-info-duration");
        price = root.Q<Label>("item-info-price");
        icon = root.Q<Image>("item-info-icon");
        footprint = root.Q<VisualElement>("item-info-footprint");
        uses = root.Q<VisualElement>("item-info-uses-list");
        inventoryStack = root.Q<VisualElement>("inventory-stack");
        rerollConfirmOverlay = root.Q<VisualElement>("reroll-confirm-overlay");

        Button close = root.Q<Button>("btn-CloseItemInfo");
        if (close != null)
            close.clicked += Close;

        if (overlay != null && !isOpen)
            overlay.AddToClassList("hidden");

        if (displayedItem != null)
        {
            if (isOpen)
            {
                Render(displayedItem);
                overlay?.RemoveFromClassList("hidden");
            }
            else
            {
                Show(displayedItem);
            }
        }
    }

    private void ResetPanelState()
    {
        overlay?.AddToClassList("hidden");
        rerollConfirmOverlay?.AddToClassList("hidden");
        inventoryStack?.AddToClassList("inventory-stack--closed");
        displayedItem = null;
        isOpen = false;
        wasPausedBeforeOpen = false;
    }

    private void Show(Item item)
    {
        if (overlay == null)
        {
            // The renderer can deliver its initial UXML reload after this
            // component is attached dynamically. Keep the item until then.
            displayedItem = item;
            return;
        }

        if (!isOpen)
            wasPausedBeforeOpen = TimeManager.HasInstance && TimeManager.Instance.IsPaused;

        displayedItem = item;
        isOpen = true;
        Render(item);
        overlay.RemoveFromClassList("hidden");
        overlay.BringToFront();

        UITutorialPanel.NotifyTutorialItemInfoOpened();

        if (TimeManager.HasInstance)
            TimeManager.Instance.Pause();
    }

    private void Render(Item item)
    {
        if (item == null || overlay == null)
            return;

        if (title != null)
            title.text = item.Name;
        if (duration != null)
            duration.text = item.ProgressTimer != null ? $"Duration: {item.ProgressTimer.Duration:0.##}s" : "Duration: —";
        if (price != null)
            price.text = $"Price: {item.Price}";
        if (icon != null)
        {
            icon.sprite = item.Icon;
            icon.style.display = item.Icon != null ? DisplayStyle.Flex : DisplayStyle.None;
        }

        RenderFootprint(item.Footprint);
        RenderUses(item);
    }

    private void RenderFootprint(Footprint itemFootprint)
    {
        if (footprint == null)
            return;

        footprint.Clear();
        bool[,] cells = itemFootprint?.Requiring;
        if (cells == null || cells.GetLength(0) == 0 || cells.GetLength(1) == 0)
        {
            footprint.Add(new Label("Footprint unavailable"));
            return;
        }

        float cellSize = Mathf.Clamp(220f / Mathf.Max(cells.GetLength(0), cells.GetLength(1)), 28f, 56f);
        footprint.Add(new Label($"{cells.GetLength(0)} × {cells.GetLength(1)} cells"));
        for (int y = cells.GetLength(1) - 1; y >= 0; y--)
        {
            VisualElement row = new VisualElement();
            row.AddToClassList("item-info-footprint-row");
            for (int x = 0; x < cells.GetLength(0); x++)
            {
                VisualElement cell = new VisualElement();
                cell.AddToClassList("item-info-footprint-cell");
                cell.AddToClassList(cells[x, y] ? "item-info-footprint-cell--active" : "item-info-footprint-cell--empty");
                cell.style.width = cellSize;
                cell.style.height = cellSize;
                row.Add(cell);
            }
            footprint.Add(row);
        }
    }

    private void RenderUses(Item item)
    {
        if (uses == null)
            return;

        uses.Clear();
        if (item.Uses == null || item.Uses.Count == 0)
        {
            AddGenericCard("No effect details available");
            return;
        }

        foreach (ItemUse use in item.Uses)
        {
            if (use == null)
                continue;

            switch (use)
            {
                case HarvestUse harvest:
                    AddHarvestCard(harvest);
                    break;

                case AddPlantUse addPlant when addPlant.PlantToAdd != null:
                    AddPlantCard(addPlant.PlantToAdd);
                    break;

                case ProviceResourceUse resource:
                    AddResourceCard(resource);
                    break;

                default:
                    AddGenericCard(use.UseType.ToString());
                    break;
            }
        }
    }

    private void AddResourceCard(ProviceResourceUse use)
    {
        Sprite resourceSprite = null;
        if (EnumIconManager.HasInstance && EnumIconManager.Instance.resourceIconDict != null)
            EnumIconManager.Instance.resourceIconDict.TryGetValue(use.Resource, out resourceSprite);

        VisualElement card = CreateEffectCard("item-info-effect-card--resource");
        AddEffectTitle(card, "Provide resource", "RESOURCE");

        VisualElement main = new VisualElement();
        main.AddToClassList("item-info-effect-main");
        AddEffectIcon(main, resourceSprite, "item-info-resource-icon");

        VisualElement resourceInfo = new VisualElement();
        resourceInfo.AddToClassList("item-info-effect-copy");
        AddEffectLabel(resourceInfo, use.Resource.ToString(), "item-info-effect-name");
        AddEffectLabel(resourceInfo, "Added to the matching plant", "item-info-effect-caption");
        main.Add(resourceInfo);

        VisualElement amount = new VisualElement();
        amount.AddToClassList("item-info-amount-badge");
        AddEffectLabel(amount, $"×{use.Amount}", "item-info-amount-value");
        AddEffectLabel(amount, "amount", "item-info-amount-caption");
        main.Add(amount);
        card.Add(main);
    }

    private void AddHarvestCard(HarvestUse use)
    {
        int quality = Mathf.Clamp(Mathf.FloorToInt(use.Effective * 2f), 1, 5);
        VisualElement card = CreateEffectCard("item-info-effect-card--harvest");
        AddEffectTitle(card, "Harvest", "HARVEST");

        VisualElement qualityRow = new VisualElement();
        qualityRow.AddToClassList("item-info-quality-row");
        AddEffectLabel(qualityRow, new string('★', quality) + new string('☆', 5 - quality), "item-info-stars");

        VisualElement qualityInfo = new VisualElement();
        qualityInfo.AddToClassList("item-info-effect-copy");
        AddEffectLabel(qualityInfo, $"Quality {quality} / 5", "item-info-effect-name");
        AddEffectLabel(qualityInfo, $"Efficiency ×{use.Effective:0.##} · farm bonuses may affect final quality", "item-info-effect-caption");
        qualityRow.Add(qualityInfo);
        card.Add(qualityRow);
    }

    private void AddPlantCard(Plant plant)
    {
        string plantName = string.IsNullOrWhiteSpace(plant.PlantName) ? plant.PlantID : plant.PlantName;
        Crop crop = plant.Crop;
        string cropName = crop != null ? crop.Name : "Crop not set";
        int stageCount = plant.Stages != null ? plant.Stages.Count : 0;
        Sprite finalPlantSprite = plant.CurrentState != null ? plant.CurrentState.Sprite : null;
        if (stageCount > 0 && plant.Stages[stageCount - 1] != null)
            finalPlantSprite = plant.Stages[stageCount - 1].Sprite;

        VisualElement card = CreateEffectCard("item-info-effect-card--plant");
        AddEffectTitle(card, "Plant", "SEED");

        VisualElement plantRow = new VisualElement();
        plantRow.AddToClassList("item-info-plant-row");
        AddEffectIcon(plantRow, finalPlantSprite, "item-info-plant-sprite");
        AddEffectIcon(plantRow, crop != null ? crop.Icon : null, "item-info-crop-icon");

        VisualElement plantInfo = new VisualElement();
        plantInfo.AddToClassList("item-info-effect-copy");
        AddEffectLabel(plantInfo, plantName, "item-info-effect-name");
        AddEffectLabel(plantInfo, $"Crop: {cropName}", "item-info-effect-caption");
        plantRow.Add(plantInfo);
        card.Add(plantRow);

        VisualElement stats = new VisualElement();
        stats.AddToClassList("item-info-plant-stats");
        AddEffectLabel(stats, $"Average yield  {plant.AverageCropCount}", "item-info-stat-pill");
        AddEffectLabel(stats, $"Growth stages  {stageCount}", "item-info-stat-pill");
        card.Add(stats);
    }

    private void AddGenericCard(string text)
    {
        VisualElement card = CreateEffectCard("item-info-effect-card--generic");
        AddEffectTitle(card, text, "EFFECT");
    }

    private VisualElement CreateEffectCard(string modifierClass)
    {
        VisualElement card = new VisualElement();
        card.AddToClassList("item-info-effect-card");
        card.AddToClassList(modifierClass);
        uses.Add(card);
        return card;
    }

    private static void AddEffectTitle(VisualElement parent, string text, string badge)
    {
        VisualElement row = new VisualElement();
        row.AddToClassList("item-info-effect-header");
        AddEffectLabel(row, text, "item-info-effect-heading");
        VisualElement badgeElement = new VisualElement();
        badgeElement.AddToClassList("item-info-effect-type");
        AddEffectLabel(badgeElement, badge, "item-info-effect-type-label");
        row.Add(badgeElement);
        parent.Add(row);
    }

    private static void AddEffectIcon(VisualElement parent, Sprite sprite, string className)
    {
        if (sprite == null)
            return;

        Image effectIcon = new Image { sprite = sprite, scaleMode = ScaleMode.ScaleToFit };
        effectIcon.AddToClassList("item-info-effect-icon");
        effectIcon.AddToClassList(className);
        parent.Add(effectIcon);
    }

    private static void AddEffectLabel(VisualElement parent, string text, string className)
    {
        Label label = new Label(text);
        label.AddToClassList(className);
        parent.Add(label);
    }

    private void Close()
    {
        if (overlay == null)
            return;

        overlay.AddToClassList("hidden");
        isOpen = false;
        bool gameOver = GameplayPageController.HasInstance && GameplayPageController.Instance.IsGameOver;
        if (!wasPausedBeforeOpen && !gameOver && TimeManager.HasInstance)
            TimeManager.Instance.StartTime();
    }
}
