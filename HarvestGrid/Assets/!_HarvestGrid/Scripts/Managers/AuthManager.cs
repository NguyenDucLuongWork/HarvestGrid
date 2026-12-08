using LgTyLib.Core;
using HarvestGrid.UI; // For AuthSession
using UnityEngine;
using UnityEngine.SceneManagement;
using System;
using PlayFab;
using LgTyLib.Modules.DataPersistence;
using HarvestGrid.Managers.Auth;

namespace HarvestGrid.Managers
{
    public class AuthManager : BaseSingleton<AuthManager>, IUserDataPersistence
    {
        [Header("Config")]
        [SerializeField] private string loginSceneName = "LoginScene";

        public event Action<AuthResult> OnLoginSucceeded;
        public event Action OnLoggedOut;

        public IAuthService AuthService { get; private set; }
        public IGoogleAuthProvider GoogleAuthProvider { get; private set; }

        private string pendingUsername;

        protected override void Awake()
        {
            base.Awake();
            if (Instance == this && transform.parent == null)
            {
                DontDestroyOnLoad(gameObject);
            }
            AuthService = new PlayFabAuthService();
            GoogleAuthProvider ??= GetComponent<IGoogleAuthProvider>() ?? GetComponentInChildren<IGoogleAuthProvider>();
        }

        public void RegisterGoogleAuthProvider(IGoogleAuthProvider provider)
        {
            GoogleAuthProvider = provider;
            Debug.Log($"{AuthErrorHandler.ContextAuthManager} Đã gắn GoogleAuthProvider: {(provider != null ? provider.GetType().Name : "null")}");
        }

        public void SetPendingLogin(string username)
        {
            pendingUsername = username;
        }

        public void LoginWithGoogle(
            Action<AuthResult> onSuccess,
            Action<AuthErrorInfo> onError,
            Action onGoogleAuthCompleted = null)
        {
            if (AuthService == null)
            {
                var err = AuthErrorHandler.CreateSystemError(
                    "Authentication service is not ready. Please try again later.",
                    "AuthService is null in AuthManager.");
                AuthErrorHandler.LogError(AuthErrorHandler.ContextAuthManager, err);
                onError?.Invoke(err);
                return;
            }

            GoogleAuthProvider ??= GetComponent<IGoogleAuthProvider>() ?? GetComponentInChildren<IGoogleAuthProvider>();
            AuthService.LoginWithGoogle(
                GoogleAuthProvider,
                result =>
                {
                    OnLoginSucceeded?.Invoke(result);
                    onSuccess?.Invoke(result);
                },
                onError,
                onGoogleAuthCompleted);
        }

        public void LinkGoogleAccount(Action onSuccess, Action<AuthErrorInfo> onError)
        {
            if (AuthService == null)
            {
                var err = AuthErrorHandler.CreateSystemError(
                    "Authentication service is not ready. Please try again later.",
                    "AuthService is null in AuthManager.");
                AuthErrorHandler.LogError(AuthErrorHandler.ContextAuthManager, err);
                onError?.Invoke(err);
                return;
            }

            GoogleAuthProvider ??= GetComponent<IGoogleAuthProvider>();
            AuthService.LinkGoogleAccount(GoogleAuthProvider, onSuccess, onError);
        }

        public void Logout()
        {
            try
            {
                AuthSession.Clear();
                PlayFabClientAPI.ForgetAllCredentials();
                GameManager.ResetPendingLaunch();

                if (DataPersistenceManager.HasInstance)
                    DataPersistenceManager.Instance.ClearCurrentPlayer();

                if (CoinRewardManager.HasInstance)
                    CoinRewardManager.Instance.ClearSessionGuards();

                AuthService?.Logout();
                GoogleAuthProvider?.SignOut();

                OnLoggedOut?.Invoke();

                if (!string.IsNullOrEmpty(loginSceneName))
                {
                    if (LgTyLib.SceneManagement.SceneLoader.HasInstance)
                    {
                        LgTyLib.SceneManagement.SceneLoader.Instance.LoadScene(loginSceneName);
                    }
                    else
                    {
                        SceneManager.LoadScene(loginSceneName);
                    }
                }
                else
                {
                    Debug.LogWarning($"{AuthErrorHandler.ContextAuthManager} LoginSceneName chưa được cấu hình khi Logout.");
                }
            }
            catch (Exception ex)
            {
                var mapped = AuthErrorHandler.MapException(ex, AuthErrorHandler.ContextAuthManager);
                AuthErrorHandler.LogError(AuthErrorHandler.ContextAuthManager, mapped, exception: ex);
            }
        }

        // --- IUserDataPersistence Implementation ---

        public void LoadUserData(UserData data)
        {
            if (data == null)
            {
                Debug.LogWarning($"{AuthErrorHandler.ContextAuthManager} LoadUserData nhận dữ liệu null.");
                return;
            }

            if (!AuthSession.IsAuthenticated && !string.IsNullOrEmpty(data.userId))
            {
                AuthSession.Set(
                    data.userId,
                    data.username,
                    "local_token_" + data.userId);
            }

            Debug.Log($"{AuthErrorHandler.ContextAuthManager} Loaded Session for {data.username}");
        }

        public void SaveUserData(ref UserData data)
        {
            data ??= new UserData();

            if (string.IsNullOrEmpty(data.userId))
            {
                data.userId = Guid.NewGuid().ToString();
                data.username = pendingUsername;
                Debug.Log($"{AuthErrorHandler.ContextAuthManager} Generated new ID {data.userId} for new player {data.username}");
            }
            else if (!string.IsNullOrEmpty(AuthSession.Username))
            {
                data.username = AuthSession.Username;
            }

            if (string.IsNullOrEmpty(AuthSession.UserId) && !string.IsNullOrEmpty(data.userId))
            {
                AuthSession.Set(data.userId, data.username, "local_token_" + data.userId);
            }
        }
    }
}
