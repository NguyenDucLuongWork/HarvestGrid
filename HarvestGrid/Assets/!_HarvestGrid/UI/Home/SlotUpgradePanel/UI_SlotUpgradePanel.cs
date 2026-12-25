using LgTyLib.Modules.AutoBindedPanel;
using UnityEngine;
using UnityEngine.UIElements;

public class UI_SlotUpgradePanel : BindedPanel
{
    [SerializeField]
    public SlotUpgradeViewSO so;

    private FarmSlotMono targetSlot;

    public VisualElement FindTutorialElement(string elementName) => root?.Q<VisualElement>(elementName);

    protected override object DataSource => so != null ? so.slotUpgrade : null;

    public void Open(FarmSlotMono slotMono)
    {
        if (slotMono == null || slotMono.FarmSlot == null) return;

        targetSlot = slotMono;

        int slotIndex = ParseSlotIndex(slotMono);
        int slotLevel = slotMono.FarmSlot.level;
        int price = SlotUpgradeView.GetUpgradeCost(slotLevel);

        OpenInternal(slotIndex, slotLevel, price);
    }

    public void Open(int slotIndex, int slotLevel, int price)
    {
        targetSlot = null;
        OpenInternal(slotIndex, slotLevel, price);
    }

    private void OpenInternal(int slotIndex, int slotLevel, int price)
    {
        if (so == null) return;

        int money = 0;
        if (UserManager.Instance != null && UserManager.Instance.userData != null)
            money = UserManager.Instance.userData.coin;

        so.SetData(slotIndex, slotLevel, price, money);
        gameObject.SetActive(true);
        Refresh();
        UpdateAffordability();
    }

    private static int ParseSlotIndex(FarmSlotMono slotMono)
    {
        string id = slotMono.FarmSlot.SlotID;
        if (!string.IsNullOrEmpty(id) && id.StartsWith("slot_") && int.TryParse(id.Substring(5), out int parsed))
            return parsed;

        return slotMono.transform.GetSiblingIndex();
    }

    [UIAction("yes")]
    public void OnYesClicked()
    {
        if (so == null || so.slotUpgrade == null) return;
        if (so.slotUpgrade.IsMaxLevel)
        {
            Debug.LogWarning("[UI_SlotUpgradePanel] Slot is already at max level.");
            return;
        }

        if (!so.slotUpgrade.CanAfford)
        {
            Debug.LogWarning("[UI_SlotUpgradePanel] Not enough coins to buy/upgrade.");
            return;
        }

        if (UserManager.HasInstance)
            UserManager.Instance.AddMoney(-so.slotUpgrade.price);

        if (targetSlot != null && targetSlot.FarmSlot != null)
            targetSlot.SetLevel(targetSlot.FarmSlot.level + 1);

        if (UIManager.HasInstance && UIManager.Instance.homeViewSO != null)
            UIManager.Instance.homeViewSO.Sync();

        var metricsPanel = FindAnyObjectByType<UIMetricsPanel>();
        if (metricsPanel != null && metricsPanel.so != null && UserManager.HasInstance)
        {
            metricsPanel.so.SetData(UserManager.Instance.userData);
            metricsPanel.Refresh();
        }

        if (UserManager.HasInstance)
            UserManager.Instance.Save();

        UITutorialPanel.NotifyFarmSlotUpgradeAccepted();

        Debug.Log($"[UI_SlotUpgradePanel] Yes: slot {so.slotUpgrade.slotIndex}, new level {so.slotUpgrade.slotLevel + 1}, price {so.slotUpgrade.price}");
        targetSlot = null;
        gameObject.SetActive(false);
    }

    [UIAction("no")]
    public void OnNoClicked()
    {
        Debug.Log("[UI_SlotUpgradePanel] Cancelled slot buy/upgrade.");
        targetSlot = null;
        gameObject.SetActive(false);
    }

    protected override void OnBound()
    {
        base.OnBound();
        if (so != null)
        {
            so.SyncMoneyFromUser();
            Refresh();
        }
        UpdateAffordability();
    }

    void UpdateAffordability()
    {
        if (root == null || so == null || so.slotUpgrade == null) return;

        var title = root.Q<Label>("val-title");
        if (title != null)
        {
            bool isMax = so.slotUpgrade.IsMaxLevel;
            bool isNewPlot = !isMax && so.slotUpgrade.slotLevel <= 0;
            title.EnableInClassList("icon--sparkles", isMax);
            title.EnableInClassList("icon--seedling", isNewPlot);
            title.EnableInClassList("icon--arrow-up", !isMax && !isNewPlot);
        }

        bool canProceed = so.slotUpgrade.CanUpgrade;
        var yes = root.Q<Button>("btn-yes");
        if (yes != null) yes.SetEnabled(canProceed);

        var warn = root.Q<Label>("val-warning");
        if (warn != null)
        {
            if (canProceed) warn.AddToClassList("hidden");
            else warn.RemoveFromClassList("hidden");
        }
    }
}
