using LgTyLib.Modules.AutoBindedPanel;
using LgTyLib.Modules.DataPersistence;
using UnityEngine;
using UnityEngine.UIElements;

public class UILevelInfoPanel : BindedPanel
{
    [Header("Data")]
    [SerializeField] public LevelInfoViewSO so;

    [Header("Optional References")]
    [SerializeField] private AIMessage aiMessage;
    [SerializeField] private GameObject settingPanelObject;

    [Header("Optional Custom Sprites")]
    [SerializeField] private Sprite helpIconSprite;
    [SerializeField] private Sprite assistantIconSprite;

    protected override object DataSource => so;

    private VisualElement timeBarFill;
    private VisualElement quickMenuOverlay;

    protected override void OnBound()
    {
        base.OnBound();

        if (so == null)
        {
            Debug.LogWarning("[UILevelInfoPanel] LevelInfoViewSO is not assigned.", this);
            return;
        }

        so.EnsureInitialized();

        timeBarFill = root.Q<VisualElement>("time-bar-fill");
        quickMenuOverlay = root.Q<VisualElement>("quick-menu-overlay");

        ApplyOptionalIcon("img-help", "lbl-help-fallback", helpIconSprite);
        ApplyOptionalIcon("img-assistant", "lbl-assistant-fallback", assistantIconSprite);

        SyncFromGameplayScene();
    }

    private void ApplyOptionalIcon(string imgName, string fallbackName, Sprite sprite)
    {
        var img = root.Q<Image>(imgName);
        var fallback = root.Q<Label>(fallbackName);

        if (img != null)
        {
            img.sprite = sprite;
            img.scaleMode = ScaleMode.ScaleToFit;
            img.style.display = sprite != null ? DisplayStyle.Flex : DisplayStyle.None;
        }

        if (fallback != null)
            fallback.style.display = sprite != null ? DisplayStyle.None : DisplayStyle.Flex;
    }

    private void Update()
    {
        SyncFromGameplayScene();
    }

    private void SyncFromGameplayScene()
    {
        if (so == null || so.Data == null || !GameplayPageController.HasInstance)
            return;

        GameplayPageController gs = GameplayPageController.Instance;
        if (gs.LevelSO != null)
            so.Data.LevelNumber = gs.LevelSO.levelID;

        float progress = gs.TimeBudget > 0f
            ? Mathf.Clamp01(gs.RemainingTime / gs.TimeBudget)
            : 0f;

        so.Data.TimeProgress = progress;
        so.Sync();

        if (timeBarFill != null)
            timeBarFill.style.width = Length.Percent(progress * 100f);
    }

    // ============================================================
    // ACTIONS
    // ============================================================

    [UIAction("Help")]
    public void OnHelpClicked()
    {
        if (InventorySortUIMono.HasInstance)
            InventorySortUIMono.Instance.SortAllItems();
    }

    [UIAction("Assistant")]
    public void OnAssistantClicked()
    {
        if (aiMessage == null)
            aiMessage = FindFirstObjectByType<AIMessage>();

        if (aiMessage != null)
            aiMessage.GetHelp();
    }

    [UIAction("QuickMenu")]
    public void OnQuickMenuClicked()
    {
        quickMenuOverlay?.RemoveFromClassList("hidden");
    }

    [UIAction("CloseMenu")]
    public void OnCloseMenuClicked()
    {
        quickMenuOverlay?.AddToClassList("hidden");
    }

    [UIAction("Home")]
    public void OnHomeClicked()
    {
        OnCloseMenuClicked();

        if (DataPersistenceManager.HasInstance && GameManager.HasInstance)
            DataPersistenceManager.Instance.SaveGame(GameManager.Instance.saveSlotId);

        if (GameManager.HasInstance)
            GameManager.Instance.LoadHomePage();
    }

    [UIAction("Setting")]
    public void OnSettingClicked()
    {
        OnCloseMenuClicked();

        if (settingPanelObject != null)
            settingPanelObject.SetActive(true);
    }

    [UIAction("Quit")]
    public void OnQuitClicked()
    {
        OnCloseMenuClicked();

#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
