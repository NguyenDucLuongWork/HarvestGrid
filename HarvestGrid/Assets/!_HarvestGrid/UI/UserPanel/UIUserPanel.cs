using HarvestGrid.Managers;
using HarvestGrid.UI;
using LgTyLib.Modules.AutoBindedPanel;
using LgTyLib.Modules.DataPersistence;
using PlayFab;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

public class UIUserPanel : BindedPanel
{
    [SerializeField]
    public UserViewSO so;

    protected override object DataSource => so != null ? so.userView : null;

    [UIAction("save")]
    public void OnSaveClicked()
    {
        if (so != null && so.userView != null)
        {
            Debug.Log($"[UIUserPanel] Saved farmer profile! Name: '{so.userView.username}'");
            if (UserManager.HasInstance)
                UserManager.Instance.Save();
            Refresh();
        }
    }

    [UIAction("logout")]
    public void OnLogoutClicked()
    {
        Debug.Log("[UIUserPanel] Logout clicked. Returning to LoginScene...");

        if (AuthManager.HasInstance)
        {
            AuthManager.Instance.Logout();
            return;
        }

        // Fallback if HomeScene was opened directly without passing through LoginScene
        AuthSession.Clear();
        PlayFabClientAPI.ForgetAllCredentials();
        GameManager.ResetPendingLaunch();

        if (DataPersistenceManager.HasInstance)
            DataPersistenceManager.Instance.ClearCurrentPlayer();

        SceneManager.LoadScene("LoginScene");
    }

    protected override void OnBound()
    {
        base.OnBound();

        // Optional synchronization with UserManager if available in runtime
        if (UserManager.HasInstance)
        {
            if (UserManager.Instance.userData == null && DataPersistenceManager.HasInstance)
                UserManager.Instance.Load();

            if (UserManager.Instance.userData != null && so != null)
            {
                so.SetData(UserManager.Instance.userData);
                Refresh();
            }
        }
    }
}
