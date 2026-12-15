using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

[RequireComponent(typeof(UIDocument))]
public class UITutorialPanel : MonoBehaviour
{
    private const string HiddenClass = "hidden";

    private static readonly string[] DefaultTargetNames =
    {
        null, "btn-load", "tutorial-level-requirements-and-play", "time-bar-track", "btn-bag",
        "storing-space-host", "btn-Info", "btn-Reroll", "btn-Buy", "holder-item-host",
        "btn-bag", "btn-bag", "holder-item-host", "holder-item-host", "btn-Reroll"
    };

    private UIDocument uiDocument;
    private VisualElement root;
    private readonly List<VisualElement> pages = new();
    private readonly List<VisualElement> cards = new();
    private VisualElement targetFocus;
    private Rect focusTargetBounds;
    private bool focusPulseExpanded;
    private VisualElement autoNextTarget;
    private int autoNextTargetPage = -1;
    private bool itemInfoOpened;
    private bool levelZeroTimeoutDeferred;
    private bool autoNextPending;
    private int currentPage;
    private VisualElement cachedFocusTarget;
    private VisualElement positionedFocusTarget;
    private string cachedFocusTargetName;
    private int cachedFocusPage = -1;
    private float nextFocusLookupTime;
    private bool hasFocusGeometry;

    public bool IsVisible => root != null && !root.ClassListContains(HiddenClass);

    public static void ShowIfBeginner()
    {
        if (!UserManager.HasInstance || UserManager.Instance.userData == null || !UserManager.Instance.userData.beginner)
            return;

        UITutorialPanel tutorial = FindFirstObjectByType<UITutorialPanel>(FindObjectsInactive.Include);
        if (tutorial != null)
            tutorial.Show();
        else
            Debug.LogWarning("[UITutorialPanel] Beginner is enabled, but no tutorial panel exists in this scene.");
    }

    private void Awake()
    {
        uiDocument = GetComponent<UIDocument>();
        if (uiDocument != null)
            uiDocument.sortingOrder = 10000;
    }

    private void OnEnable() => Bind();

    private void OnDisable() => SetAutoNextTarget(null);

    private void Bind()
    {
        if (uiDocument == null || uiDocument.rootVisualElement == null)
            return;

        root = uiDocument.rootVisualElement.Q<VisualElement>("tutorial-root");
        if (root == null)
            return;

        pages.Clear();
        cards.Clear();
        targetFocus = root.Q<VisualElement>("tutorial-target-focus");
        if (targetFocus == null)
        {
            targetFocus = new VisualElement { name = "tutorial-target-focus", pickingMode = PickingMode.Ignore };
            targetFocus.AddToClassList("tutorial-target-focus");
            targetFocus.style.position = Position.Absolute;
            targetFocus.style.display = DisplayStyle.None;

            VisualElement halo = new VisualElement { name = "tutorial-target-halo", pickingMode = PickingMode.Ignore };
            halo.AddToClassList("tutorial-target-halo");
            targetFocus.Add(halo);
            root.Insert(0, targetFocus);
        }

        cachedFocusTarget = null;
        cachedFocusTargetName = null;
        cachedFocusPage = -1;
        positionedFocusTarget = null;
        hasFocusGeometry = false;
        focusPulseExpanded = false;
        targetFocus.schedule.Execute(() =>
        {
            if (targetFocus == null || targetFocus.panel == null)
                return;
            focusPulseExpanded = !focusPulseExpanded;
            targetFocus.style.opacity = focusPulseExpanded ? 1f : 0.55f;
            UpdateFocusRingBounds();
        }).Every(420);

        root.Query<VisualElement>(className: "tutorial-page").ForEach(page =>
        {
            pages.Add(page);
            cards.Add(page.Q<VisualElement>(className: "tutorial-card"));
        });

        root.Query<Button>(className: "btn-close").ForEach(button =>
        {
            button.clicked -= Hide;
            button.clicked += Hide;
        });
        root.Query<Button>(className: "btn-next").ForEach(button =>
        {
            button.clicked -= NextPage;
            button.clicked += NextPage;
        });
    }

    [ContextMenu("Show")]
    public void Show()
    {
        if (root == null)
            Bind();
        if (root == null)
            return;

        levelZeroTimeoutDeferred = false;
        root.RemoveFromClassList(HiddenClass);
        ShowPage(0);
    }

    [ContextMenu("Hide")]
    public void Hide()
    {
        root?.AddToClassList(HiddenClass);
        SetAutoNextTarget(null);
        MarkBeginnerTutorialComplete();

        if (levelZeroTimeoutDeferred && GameplayPageController.HasInstance)
        {
            levelZeroTimeoutDeferred = false;
            GameplayPageController.Instance.LoseGame();
        }
    }

    public void NextPage()
    {
        if (currentPage + 1 >= pages.Count)
        {
            CompleteTutorial();
            return;
        }
        ShowPage(currentPage + 1);
    }

    private void ShowPage(int index)
    {
        if (pages.Count == 0)
            return;

        currentPage = Mathf.Clamp(index, 0, pages.Count - 1);
        if (currentPage != 6)
            itemInfoOpened = false;
        else
        {
            Label body = pages[6].Q<Label>("tutorial-step-7-body");
            if (body != null && !itemInfoOpened)
                body.text = "7. Click the info button to see item details.";
        }

        for (int i = 0; i < pages.Count; i++)
        {
            if (i == currentPage)
                pages[i].RemoveFromClassList(HiddenClass);
            else
                pages[i].AddToClassList(HiddenClass);
        }
        UpdateTargetFocus();
    }

    private void LateUpdate()
    {
        if (root == null || root.ClassListContains(HiddenClass))
            return;
        UpdateTargetFocus();
    }

    private void UpdateTargetFocus()
    {
        if (currentPage < 0 || currentPage >= pages.Count || targetFocus == null || root == null)
            return;

        string targetName = currentPage == 0
            ? "btn-yes"
            : currentPage == 6 && itemInfoOpened
                ? "btn-CloseItemInfo"
                : (currentPage < DefaultTargetNames.Length ? DefaultTargetNames[currentPage] : null);

        bool targetChanged = cachedFocusPage != currentPage || cachedFocusTargetName != targetName;
        bool cachedTargetUnavailable = cachedFocusTarget == null || cachedFocusTarget.panel == null;
        if (targetChanged || (cachedTargetUnavailable && Time.unscaledTime >= nextFocusLookupTime))
        {
            cachedFocusPage = currentPage;
            cachedFocusTargetName = targetName;
            cachedFocusTarget = FindToolkitTarget(targetName, root.resolvedStyle.width, root.resolvedStyle.height);
            nextFocusLookupTime = Time.unscaledTime + 0.35f;
            hasFocusGeometry = false;
        }

        Rect bounds;
        VisualElement target = cachedFocusTarget;
        if (currentPage == 0 && target == null)
        {
            float width = root.resolvedStyle.width;
            float height = root.resolvedStyle.height;
            bounds = new Rect(width * 0.32f, height * 0.34f, width * 0.36f, height * 0.32f);
        }
        else
        {
            if (target == null || target.panel == null || root.panel == null)
            {
                targetFocus.style.display = DisplayStyle.None;
                SetAutoNextTarget(null);
                return;
            }
            bounds = target.worldBound;
        }

        if (bounds.width <= 0f || bounds.height <= 0f)
        {
            targetFocus.style.display = DisplayStyle.None;
            SetAutoNextTarget(null);
            return;
        }

        if (!hasFocusGeometry || positionedFocusTarget != target || focusTargetBounds != bounds)
        {
            PositionCard(cards[currentPage]);
            focusTargetBounds = bounds;
            positionedFocusTarget = target;
            hasFocusGeometry = true;
            UpdateFocusRingBounds();
        }

        targetFocus.style.display = DisplayStyle.Flex;
        SetAutoNextTarget(GetAutoNextTargetForPage(target));
    }

    private VisualElement GetAutoNextTargetForPage(VisualElement target)
    {
        switch (currentPage)
        {
            case 1: // Open Levels
            case 4: // Open the bag
            case 8: // Buy
            case 10: // Close the bag after placing the item
            case 11: // Reopen the bag to adjust the item
                return target;
            case 2: // Start the level after reading its requirements
                return target?.Q<Button>("btn-go");
            case 6: // Close item info after opening it
                return itemInfoOpened ? target : null;
            default:
                return null;
        }
    }

    private void SetAutoNextTarget(VisualElement target)
    {
        if (autoNextTarget == target && autoNextTargetPage == currentPage)
            return;
        if (autoNextTarget != null)
            autoNextTarget.UnregisterCallback<ClickEvent>(HandleAutoNextClick);
        autoNextTarget = target;
        autoNextTargetPage = currentPage;
        if (autoNextTarget != null)
            autoNextTarget.RegisterCallback<ClickEvent>(HandleAutoNextClick);
    }

    private void HandleAutoNextClick(ClickEvent evt)
    {
        if (root == null || root.ClassListContains(HiddenClass) || autoNextTargetPage != currentPage)
            return;

        // The Play button changes the active page and initializes gameplay during
        // the same UI event. Advance after that transition has completed to avoid
        // querying the gameplay panel while UI Toolkit is still dispatching it.
        if (currentPage == 2)
        {
            if (autoNextPending)
                return;

            autoNextPending = true;
            int clickedPage = currentPage;
            root.schedule.Execute(() =>
            {
                autoNextPending = false;
                if (root != null && !root.ClassListContains(HiddenClass) && currentPage == clickedPage)
                    NextPage();
            }).StartingIn(150);
            return;
        }

        NextPage();
    }

    public static void NotifyFarmSlotUpgradeAccepted() => NotifyTutorialStepAction(0);

    public static void NotifyTutorialItemInfoOpened()
    {
        UITutorialPanel tutorial = FindFirstObjectByType<UITutorialPanel>();
        if (tutorial == null || tutorial.currentPage != 6 || !tutorial.IsVisible)
            return;

        tutorial.itemInfoOpened = true;
        Label body = tutorial.pages[6].Q<Label>("tutorial-step-7-body");
        if (body != null)
            body.text = "Close the item information with the X button to continue.";
        tutorial.UpdateTargetFocus();
    }

    public static bool TryDeferLevelZeroTimeout()
    {
        UITutorialPanel tutorial = FindFirstObjectByType<UITutorialPanel>();
        if (tutorial == null || !tutorial.IsVisible)
            return false;
        tutorial.levelZeroTimeoutDeferred = true;
        return true;
    }

    private void CompleteTutorial()
    {
        root?.AddToClassList(HiddenClass);
        SetAutoNextTarget(null);
        MarkBeginnerTutorialComplete();
        if (GameplayPageController.HasInstance && GameplayPageController.Instance.LevelSO != null && GameplayPageController.Instance.LevelSO.levelID == 0)
            GameplayPageController.Instance.WinGame();
    }

    private void MarkBeginnerTutorialComplete()
    {
        if (UserManager.HasInstance && UserManager.Instance.userData != null && UserManager.Instance.userData.beginner)
        {
            UserManager.Instance.userData.beginner = false;
            UserManager.Instance.Save();
        }
    }

    public static void NotifyTutorialStepAction(int zeroBasedStep)
    {
        UITutorialPanel tutorial = FindFirstObjectByType<UITutorialPanel>();
        if (tutorial != null && tutorial.currentPage == zeroBasedStep && tutorial.IsVisible)
            tutorial.NextPage();
    }

    private void PositionCard(VisualElement card)
    {
        if (card == null || root == null)
            return;
        card.style.position = Position.Absolute;
        card.style.left = Length.Percent(49f);
        card.style.width = Length.Percent(48f);

        float panelHeight = root.resolvedStyle.height;
        float cardHeight = card.layout.height;
        if (panelHeight <= 0f || cardHeight <= 0f)
            return;
        float top = Mathf.Max(44f, panelHeight * 0.025f);
        card.style.top = Mathf.Clamp(top, top, Mathf.Max(top, panelHeight - cardHeight - top));
    }

    private void UpdateFocusRingBounds()
    {
        if (targetFocus == null)
            return;
        float padding = focusPulseExpanded ? 24f : 10f;
        targetFocus.style.left = focusTargetBounds.xMin - padding;
        targetFocus.style.top = focusTargetBounds.yMin - padding;
        targetFocus.style.width = focusTargetBounds.width + padding * 2f;
        targetFocus.style.height = focusTargetBounds.height + padding * 2f;
    }

    private static VisualElement FindToolkitTarget(string elementName, float panelWidth, float panelHeight)
    {
        if (string.IsNullOrWhiteSpace(elementName))
            return null;

        foreach (UIInventoryPanel panel in FindObjectsByType<UIInventoryPanel>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            VisualElement target = panel.FindTutorialElement(elementName);
            if (IsVisibleTarget(target, panelWidth, panelHeight)) return target;
        }
        foreach (UILevelInfoPanel panel in FindObjectsByType<UILevelInfoPanel>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            VisualElement target = panel.FindTutorialElement(elementName);
            if (IsVisibleTarget(target, panelWidth, panelHeight)) return target;
        }
        foreach (UIHomePanel panel in FindObjectsByType<UIHomePanel>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            VisualElement target = panel.FindTutorialElement(elementName);
            if (IsVisibleTarget(target, panelWidth, panelHeight)) return target;
        }
        foreach (UILoadPanel panel in FindObjectsByType<UILoadPanel>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            VisualElement target = panel.FindTutorialElement(elementName);
            if (IsVisibleTarget(target, panelWidth, panelHeight)) return target;
        }
        foreach (UIBottomBarPanel panel in FindObjectsByType<UIBottomBarPanel>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            VisualElement target = panel.FindTutorialElement(elementName);
            if (IsVisibleTarget(target, panelWidth, panelHeight)) return target;
        }
        foreach (UI_SlotUpgradePanel panel in FindObjectsByType<UI_SlotUpgradePanel>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            VisualElement target = panel.FindTutorialElement(elementName);
            if (IsVisibleTarget(target, panelWidth, panelHeight)) return target;
        }
        return null;
    }

    private static bool IsVisibleTarget(VisualElement target, float panelWidth, float panelHeight)
    {
        if (target == null || target.panel == null)
            return false;
        Rect bounds = target.worldBound;
        Rect panelBounds = new Rect(0f, 0f, panelWidth, panelHeight);
        return bounds.width > 0f && bounds.height > 0f && panelBounds.Overlaps(bounds);
    }
}
