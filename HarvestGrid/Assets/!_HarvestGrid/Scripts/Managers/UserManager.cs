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

    private string ActiveUsername =>
        !string.IsNullOrEmpty(AuthSession.Username) ? AuthSession.Username : UserName;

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
        userData ??= new UserData();
        userData.coin += amount;
    }
}