using HarvestGrid.Payment.Mock;
using LgTyLib.Modules.AutoBindedPanel;
using UnityEngine;

public class UIMetricsPanel : BindedPanel
{
    [SerializeField]
    public UserMetricsViewSO so;

    protected override object DataSource => so != null ? so.userMetrics : null;

    private void OnEnable()
    {
        UserManager.OnCoinsChanged += HandleCoinsChanged;
    }

    private void OnDisable()
    {
        UserManager.OnCoinsChanged -= HandleCoinsChanged;
    }

    [UIAction("topUp")]
    public void OnTopUpClicked()
    {
        MockPaymentManager.OpenCoinShop();
    }

    protected override void OnBound()
    {
        base.OnBound();
        if (UserManager.HasInstance && UserManager.Instance.userData != null && so != null)
        {
            so.SetData(UserManager.Instance.userData);
            Refresh();
        }
    }

    private void HandleCoinsChanged(int newCoins)
    {
        if (so == null || so.userMetrics == null)
            return;

        so.userMetrics.coin = newCoins;
        Refresh();
    }
}
