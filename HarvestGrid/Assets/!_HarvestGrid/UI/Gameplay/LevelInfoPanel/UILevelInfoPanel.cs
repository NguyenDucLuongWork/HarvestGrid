using System.Collections;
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

    public VisualElement FindTutorialElement(string elementName) => root?.Q<VisualElement>(elementName);


    private VisualElement timeBarFill;
    private VisualElement timeBarTrack;
    private Label timeCountdownLabel;
    private Label levelCoinRewardLabel;
    private VisualElement quickMenuOverlay;
    private static UILevelInfoPanel activePanel;
    private VisualElement winResultOverlay;
    private VisualElement loseResultOverlay;
    private VisualElement helpSortAdOverlay;
    private Label adCountdownLabel;
    private Button helpSortExitButton;
    private Label winResultTime;
    private Label winResultReward;
    private Button helpButton;
    private PanelRenderer panelRenderer;
    private int originalSortingOrder;
    private bool hasOriginalSortingOrder;
    private bool rewardedAdShowing;
    private bool wasPausedBeforeAd;
    private Coroutine placeholderAdCoroutine;
    private const int ModalSortingOrder = 500;
    private const float PlaceholderAdDurationSeconds = 5f;

    protected override void OnBound()
    {
        base.OnBound();
        panelRenderer = GetComponent<PanelRenderer>();
        if (panelRenderer != null && !hasOriginalSortingOrder)
        {
            originalSortingOrder = panelRenderer.sortingOrder;
            hasOriginalSortingOrder = true;
        }

        if (so == null)
        {
            Debug.LogWarning("[UILevelInfoPanel] LevelInfoViewSO is not assigned.", this);
            return;
        }

        so.EnsureInitialized();

        timeBarFill = root.Q<VisualElement>("time-bar-fill");
        timeBarTrack = root.Q<VisualElement>("time-bar-track");
        timeCountdownLabel = root.Q<Label>("time-countdown");
        levelCoinRewardLabel = root.Q<Label>("level-coin-reward");
        quickMenuOverlay = root.Q<VisualElement>("quick-menu-overlay");
        winResultOverlay = root.Q<VisualElement>("win-result-overlay");
        loseResultOverlay = root.Q<VisualElement>("lose-result-overlay");
        helpSortAdOverlay = root.Q<VisualElement>("help-sort-ad-overlay");
        adCountdownLabel = root.Q<Label>("ad-countdown");
        helpSortExitButton = root.Q<Button>("btn-HelpSortExit");
        helpButton = root.Q<Button>("btn-Help");
        winResultTime = root.Q<Label>("win-result-time");
        winResultReward = root.Q<Label>("win-result-reward");
        activePanel = this;

        Button winHomeButton = root.Q<Button>("btn-WinHome");
        Button loseHomeButton = root.Q<Button>("btn-LoseHome");
        if (winHomeButton != null) winHomeButton.clicked += ReturnHomeFromResult;
        if (loseHomeButton != null) loseHomeButton.clicked += ReturnHomeFromResult;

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

    protected override void OnDestroy()
    {
        StopPlaceholderAdCoroutine();
        if (activePanel == this)
            activePanel = null;
        base.OnDestroy();
    }

    public static void ResetForNewLevel()
    {
        UILevelInfoPanel panel = activePanel;
        if (panel == null)
            panel = FindFirstObjectByType<UILevelInfoPanel>(FindObjectsInactive.Include);
        panel?.ResetResultPanels();
    }

    private void ResetResultPanels()
    {
        StopPlaceholderAdCoroutine();
        rewardedAdShowing = false;
        helpButton?.SetEnabled(true);
        winResultOverlay?.AddToClassList("hidden");
        loseResultOverlay?.AddToClassList("hidden");
        quickMenuOverlay?.AddToClassList("hidden");
        helpSortAdOverlay?.AddToClassList("hidden");
        helpSortExitButton?.AddToClassList("hidden");
        SetModalPriority(false);
    }

    public static void ShowWin(string formattedTime, int reward, bool rewardGranted)
    {
        UILevelInfoPanel panel = activePanel;
        if (panel == null)
            panel = FindFirstObjectByType<UILevelInfoPanel>(FindObjectsInactive.Include);
        if (panel == null)
        {
            Debug.LogWarning("[UILevelInfoPanel] Could not find the result UI.");
            return;
        }

        panel.ShowWinResult(formattedTime, reward, rewardGranted);
    }

    public static void ShowLose()
    {
        UILevelInfoPanel panel = activePanel;
        if (panel == null)
            panel = FindFirstObjectByType<UILevelInfoPanel>(FindObjectsInactive.Include);
        if (panel == null)
        {
            Debug.LogWarning("[UILevelInfoPanel] Could not find the result UI.");
            return;
        }

        panel.loseResultOverlay?.RemoveFromClassList("hidden");
        panel.winResultOverlay?.AddToClassList("hidden");
        panel.quickMenuOverlay?.AddToClassList("hidden");
        if (TimeManager.HasInstance)
            TimeManager.Instance.Pause();
    }

    private void ShowWinResult(string formattedTime, int reward, bool rewardGranted)
    {
        if (winResultOverlay == null)
            return;

        winResultTime.text = $"Time: {formattedTime}";
        winResultReward.text = reward <= 0
            ? "No coin reward for this level"
            : rewardGranted
                ? $"First completion reward: +{reward} coins"
                : "First completion reward already claimed";

        winResultOverlay.RemoveFromClassList("hidden");
        loseResultOverlay?.AddToClassList("hidden");
        quickMenuOverlay?.AddToClassList("hidden");
        if (TimeManager.HasInstance)
            TimeManager.Instance.Pause();
    }

    private void ReturnHomeFromResult()
    {
        ResetResultPanels();
        if (GameManager.HasInstance)
            GameManager.Instance.LoadHomePage();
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
        if (levelCoinRewardLabel != null)
        {
            int reward = gs.LevelSO != null ? Mathf.Max(0, gs.LevelSO.coinReward) : 0;
            bool alreadyClaimed = reward > 0 && LevelsManager.HasInstance && LevelsManager.Instance.IsLevelFinished(gs.LevelSO.levelID);
            string rewardText = reward <= 0 ? "No coin reward" : alreadyClaimed
                ? $"Reward claimed · {reward} coins"
                : $"First clear: +{reward} coins";
            if (levelCoinRewardLabel.text != rewardText)
                levelCoinRewardLabel.text = rewardText;
        }

        if (gs.LevelSO != null)
            so.Data.LevelNumber = gs.LevelSO.levelID;

        float progress = gs.TimeBudget > 0f
            ? Mathf.Clamp01(gs.RemainingTime / gs.TimeBudget)
            : 0f;

        float remainingSeconds = Mathf.Max(0f, gs.RemainingTime);
        int displaySeconds = Mathf.CeilToInt(remainingSeconds);
        if (timeCountdownLabel != null)
            timeCountdownLabel.text = $"{displaySeconds / 60:00}:{displaySeconds % 60:00}";

        bool timeIsCritical = remainingSeconds > 0f && remainingSeconds <= 30f;
        if (timeBarTrack != null)
        {
            timeBarTrack.EnableInClassList("time-low", timeIsCritical);
            float pulse = timeIsCritical ? 0.72f + 0.28f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 6f)) : 1f;
            timeBarTrack.style.opacity = pulse;
        }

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
        if (rewardedAdShowing || (GameplayPageController.HasInstance && GameplayPageController.Instance.IsGameOver))
            return;

        wasPausedBeforeAd = TimeManager.HasInstance && TimeManager.Instance.IsPaused;
        if (TimeManager.HasInstance)
            TimeManager.Instance.Pause();

        rewardedAdShowing = true;

        if (!GoogleAdsManager.HasInstance)
        {
            Debug.LogWarning("[UILevelInfoPanel] GoogleAdsManager is missing. Showing 5s placeholder ad.", this);
            ShowPlaceholderAd();
            return;
        }

        if (GoogleAdsManager.Instance.ShowRewardedAd(OnHelpRewardEarned, OnHelpAdClosed, OnHelpAdFailed))
            return;

        Debug.Log("[UILevelInfoPanel] Rewarded ad unavailable. Showing 5s placeholder ad.", this);
        ShowPlaceholderAd();
    }

    private void OnHelpAdFailed()
    {
        if (this == null)
            return;

        Debug.LogWarning("[UILevelInfoPanel] Rewarded ad failed to display. Showing 5s placeholder ad.", this);
        ShowPlaceholderAd();
    }

    private void ShowPlaceholderAd()
    {
        if (helpSortAdOverlay == null || !isActiveAndEnabled)
        {
            OnHelpAdClosed();
            OnHelpRewardEarned();
            return;
        }

        StopPlaceholderAdCoroutine();
        SetModalPriority(true);
        helpSortAdOverlay.RemoveFromClassList("hidden");
        helpSortExitButton?.AddToClassList("hidden");
        if (helpButton != null)
            helpButton.SetEnabled(false);

        placeholderAdCoroutine = StartCoroutine(RunPlaceholderAdCountdown());
    }

    private IEnumerator RunPlaceholderAdCountdown()
    {
        float remaining = PlaceholderAdDurationSeconds;
        int lastDisplayed = -1;

        while (remaining > 0f)
        {
            int secondsLeft = Mathf.CeilToInt(remaining);
            if (secondsLeft != lastDisplayed && adCountdownLabel != null)
            {
                lastDisplayed = secondsLeft;
                adCountdownLabel.text = secondsLeft == 1
                    ? "Your short break ends in 1 second"
                    : $"Your short break ends in {secondsLeft} seconds";
            }

            remaining -= Time.unscaledDeltaTime;
            yield return null;
        }

        if (adCountdownLabel != null)
            adCountdownLabel.text = "Ready to continue!";

        helpSortExitButton?.RemoveFromClassList("hidden");
        placeholderAdCoroutine = null;
    }

    [UIAction("HelpSortExit")]
    public void OnHelpSortExitClicked()
    {
        StopPlaceholderAdCoroutine();
        helpSortAdOverlay?.AddToClassList("hidden");
        helpSortExitButton?.AddToClassList("hidden");

        if (helpButton != null)
            helpButton.SetEnabled(true);

        if (quickMenuOverlay == null || quickMenuOverlay.ClassListContains("hidden"))
            SetModalPriority(false);

        bool canReward = !GameplayPageController.HasInstance || !GameplayPageController.Instance.IsGameOver;
        OnHelpAdClosed();
        if (canReward)
            OnHelpRewardEarned();
    }

    private void StopPlaceholderAdCoroutine()
    {
        if (placeholderAdCoroutine != null)
        {
            StopCoroutine(placeholderAdCoroutine);
            placeholderAdCoroutine = null;
        }
    }

    private void OnHelpRewardEarned()
    {
        if (this != null && InventorySortUIMono.HasInstance)
            InventorySortUIMono.Instance.SortAllItems();
    }

    private void OnHelpAdClosed()
    {
        if (this == null)
            return;

        rewardedAdShowing = false;
        if (helpButton != null)
            helpButton.SetEnabled(true);

        bool canResume = !GameplayPageController.HasInstance || !GameplayPageController.Instance.IsGameOver;
        if (!wasPausedBeforeAd && TimeManager.HasInstance && canResume)
            TimeManager.Instance.StartTime();
    }

    private void SetModalPriority(bool enabled)
    {
        if (panelRenderer == null)
            panelRenderer = GetComponent<PanelRenderer>();
        if (panelRenderer == null)
            return;

        panelRenderer.sortingOrder = enabled ? Mathf.Max(originalSortingOrder, ModalSortingOrder) : originalSortingOrder;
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
        SetModalPriority(true);
    }

    [UIAction("CloseMenu")]
    public void OnCloseMenuClicked()
    {
        quickMenuOverlay?.AddToClassList("hidden");
        SetModalPriority(false);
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