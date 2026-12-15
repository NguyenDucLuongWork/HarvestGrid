using HarvestGrid.Managers;
using HarvestGrid.UI;
using LgTyLib.Core;
using LgTyLib.Modules.DataPersistence;
using System;
using System.Collections.Generic;
using System.Text;

public class UserManager : BaseSingleton<UserManager>, IUserDataPersistence
{
    public string UserName = "N138";
    public UserData userData;

    /// <summary>
    /// Phát sự kiện ngay khi số Coins trong UserData thay đổi để cập nhật HUD / Profile / Shop.
    /// </summary>
    public static event Action<int> OnCoinsChanged;

    public int CurrentCoins => userData != null ? userData.coin : 0;

    private string ActiveUsername =>
        !string.IsNullOrEmpty(AuthSession.Username) ? AuthSession.Username : UserName;

    private void Start()
    {
        if (userData == null && DataPersistenceManager.HasInstance)
        {
            Load();
            if (LevelsManager.HasInstance)
                LevelsManager.Instance.SyncLoadView();
        }

        // Luôn đồng bộ số dư Coins chính thức từ PlayFab (không để local cũ ghi đè PlayFab)
        if (CoinRewardManager.GetOrCreate().IsPlayFabAuthenticated)
        {
            CoinRewardManager.GetOrCreate().RefreshBalanceFromPlayFab();
        }
    }

    public void Load()
    {
        if (!DataPersistenceManager.HasInstance)
            return;

        if (DataPersistenceManager.Instance.HasCurrentPlayer)
            DataPersistenceManager.Instance.LoadCurrentUserData();
        else
            DataPersistenceManager.Instance.LoadUserData(ActiveUsername);
    }

    public void LoadUserData(UserData userData)
    {
        this.userData = userData ?? new UserData();

        if (UIManager.HasInstance && UIManager.Instance.homeViewSO != null && UIManager.Instance.homeViewSO.Data != null)
            UIManager.Instance.homeViewSO.Data.userData = this.userData;

        OnCoinsChanged?.Invoke(this.userData.coin);
    }

    public void Save()
    {
        if (!DataPersistenceManager.HasInstance)
            return;

        if (DataPersistenceManager.Instance.HasCurrentPlayer)
            DataPersistenceManager.Instance.SaveCurrentUserData();
        else
            DataPersistenceManager.Instance.SaveUserData(ActiveUsername);
    }

    public void SaveUserData(ref UserData userData)
    {
        if (this.userData == null)
            this.userData = userData ?? new UserData();
        else
            userData = this.userData;
    }

    public void SetSlotsLevels(List<int> levels)
    {
        userData ??= new UserData();
        userData.slotsLevels = levels;
        Save();
    }

    public void SetFinishedLevels(List<PlayTime> finishedLevels)
    {
        userData ??= new UserData();
        userData.finishedLevels = finishedLevels;
        Save();
    }

    public void AddMoney(int amount)
    {
        if (amount == 0) return;
        userData ??= new UserData();
        userData.coin += amount;
        OnCoinsChanged?.Invoke(userData.coin);
    }

    /// <summary>
    /// Cập nhật số dư Coins chính thức nhận từ PlayFab Virtual Currency ("CN")
    /// và đồng bộ ngay lập tức lên UIMetricsPanel / UserProfilePopup + cache local.
    /// </summary>
    public void SetAuthoritativeCoins(int authoritativeCoins)
    {
        userData ??= new UserData();
        userData.coin = Math.Max(0, authoritativeCoins);

        if (UIManager.HasInstance && UIManager.Instance.homeViewSO != null && UIManager.Instance.homeViewSO.Data != null)
            UIManager.Instance.homeViewSO.Data.userData = userData;

        OnCoinsChanged?.Invoke(userData.coin);
        Save();
    }

    /// <summary>
    /// Cộng Coins vào UserData hiện có và lưu ngay qua DataPersistenceManager.
    /// Nếu quá trình lưu thất bại, tự động hoàn tác (rollback) số Coins để tránh lệch dữ liệu.
    /// </summary>
    public bool TryAddCoinsAndSave(int amount, out string errorMessage)
    {
        errorMessage = null;

        if (amount <= 0)
        {
            errorMessage = "Invalid coin amount.";
            return false;
        }

        if (!DataPersistenceManager.HasInstance)
        {
            errorMessage = "Save system is not available. Please restart the game.";
            return false;
        }

        userData ??= new UserData();
        int previousCoins = userData.coin;
        userData.coin = previousCoins + amount;

        bool saved = DataPersistenceManager.Instance.HasCurrentPlayer
            ? DataPersistenceManager.Instance.TrySaveCurrentUserData(out errorMessage)
            : DataPersistenceManager.Instance.TrySaveUserData(ActiveUsername, out errorMessage);

        if (!saved)
        {
            // Rollback để tránh trạng thái cộng Coins trong RAM nhưng lưu đĩa thất bại
            userData.coin = previousCoins;
            OnCoinsChanged?.Invoke(userData.coin);
            return false;
        }

        if (UIManager.HasInstance && UIManager.Instance.homeViewSO != null && UIManager.Instance.homeViewSO.Data != null)
            UIManager.Instance.homeViewSO.Data.userData = userData;

        OnCoinsChanged?.Invoke(userData.coin);
        return true;
    }
}