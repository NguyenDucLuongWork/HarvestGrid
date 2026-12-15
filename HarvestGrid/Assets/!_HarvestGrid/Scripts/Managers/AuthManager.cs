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

        /// <summary>
        /// Starts a persistent local guest profile. The generated username is stored per device,
        /// so local saves remain attached to the same guest on later launches.
        /// </summary>
        public void LoginAsGuest(Action<AuthResult> onSuccess, Action<AuthErrorInfo> onError)
        {
            if (!AuthServiceReadyForGuest(onError))
                return;

            const string guestKey = "HarvestGrid.GuestProfileName";
            string guestName = PlayerPrefs.GetString(guestKey, string.Empty);
            if (string.IsNullOrWhiteSpace(guestName))
            {
                guestName = "Guest_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                PlayerPrefs.SetString(guestKey, guestName);
                PlayerPrefs.Save();
            }

            SetPendingLogin(guestName);
            new LocalAuthService().Login(
                guestName,
                string.Empty,
                result =>
                {
                    OnLoginSucceeded?.Invoke(result);
                    onSuccess?.Invoke(result);
                },
                onError);
        }

        private bool AuthServiceReadyForGuest(Action<AuthErrorInfo> onError)
        {
            if (AuthService != null && LgTyLib.Modules.DataPersistence.DataPersistenceManager.HasInstance)
                return true;

            var err = AuthErrorHandler.CreateSystemError(
                "Guest profile storage is not ready. Please try again later.",
                "AuthService or DataPersistenceManager is not ready during guest login.");
            AuthErrorHandler.LogError(AuthErrorHandler.ContextAuthManager, err);
            onError?.Invoke(err);
            return false;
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
            }
            catch (Exception ex)
            {
                var mapped = AuthErrorHandler.MapException(ex, AuthErrorHandler.ContextAuthManager);
                AuthErrorHandler.LogError(AuthErrorHandler.ContextAuthManager, mapped, exception: ex);
            }
            finally
            {
                // Always return to login, even if a session cleanup/sign-out step fails.
                LoadLoginScene();
            }
        }

        private void LoadLoginScene()
        {
            var targetScene = string.IsNullOrWhiteSpace(loginSceneName) ? "LoginScene" : loginSceneName;

            try
            {
                if (LgTyLib.SceneManagement.SceneLoader.HasInstance)
                    LgTyLib.SceneManagement.SceneLoader.Instance.LoadScene(targetScene);
                else
                    SceneManager.LoadScene(targetScene);
            }
            catch (Exception ex)
            {
                var mapped = AuthErrorHandler.MapException(ex, AuthErrorHandler.ContextAuthManager);
                AuthErrorHandler.LogError(AuthErrorHandler.ContextAuthManager, mapped, exception: ex);

                // Fall back to Unity's loader if the project's scene loader fails.
                try
                {
                    SceneManager.LoadScene(targetScene);
                }
                catch (Exception fallbackException)
                {
                    var fallbackError = AuthErrorHandler.MapException(fallbackException, AuthErrorHandler.ContextAuthManager);
                    AuthErrorHandler.LogError(AuthErrorHandler.ContextAuthManager, fallbackError, exception: fallbackException);
                }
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
