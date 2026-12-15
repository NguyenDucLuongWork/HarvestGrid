using System;
using System.Text.RegularExpressions;
using HarvestGrid.Managers;
using HarvestGrid.Managers.Auth;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace HarvestGrid.UI
{
    /// <summary>Drives the UI Toolkit login and registration views.</summary>
    [RequireComponent(typeof(UIDocument))]
    public class LoginUI : MonoBehaviour
    {
        [SerializeField] private string nextSceneName = "GameScene";

        public AuthFlowState CurrentState { get; private set; } = AuthFlowState.Idle;

        private UIDocument document;
        private VisualElement root;
        private VisualElement loginView;
        private VisualElement registerView;
        private TextField usernameField;
        private TextField passwordField;
        private TextField registerUsernameField;
        private TextField registerPasswordField;
        private TextField confirmPasswordField;
        private Label loginStatus;
        private Label registerStatus;
        private Button loginButton;
        private Button googleButton;
        private Button guestButton;
        private Button showRegisterButton;
        private Button createAccountButton;
        private Button backToLoginButton;
        private bool isSubmitting;
        private bool isNavigating;
        private int activeRequestId;

        private void Awake()
        {
            document = GetComponent<UIDocument>();

            // LoginScene previously rendered a uGUI login canvas. The new UXML owns the full screen.
            GameObject legacyCanvas = GameObject.Find("LoginCanva");
            if (legacyCanvas != null && legacyCanvas != gameObject)
                legacyCanvas.SetActive(false);
        }

        private void Start()
        {
            root = document.rootVisualElement;
            if (root == null)
            {
                Debug.LogError("Login UXML did not create a root VisualElement.", this);
                return;
            }

            loginView = root.Q<VisualElement>("login-view");
            registerView = root.Q<VisualElement>("register-view");
            usernameField = root.Q<TextField>("username-input");
            passwordField = root.Q<TextField>("password-input");
            registerUsernameField = root.Q<TextField>("register-username-input");
            registerPasswordField = root.Q<TextField>("register-password-input");
            confirmPasswordField = root.Q<TextField>("confirm-password-input");
            loginStatus = root.Q<Label>("login-status");
            registerStatus = root.Q<Label>("register-status");
            loginButton = root.Q<Button>("login-button");
            googleButton = root.Q<Button>("google-button");
            guestButton = root.Q<Button>("guest-button");
            showRegisterButton = root.Q<Button>("show-register-button");
            createAccountButton = root.Q<Button>("create-account-button");
            backToLoginButton = root.Q<Button>("back-to-login-button");

            if (passwordField != null) passwordField.isPasswordField = true;
            if (registerPasswordField != null) registerPasswordField.isPasswordField = true;
            if (confirmPasswordField != null) confirmPasswordField.isPasswordField = true;

            if (loginButton != null) loginButton.clicked += Login;
            if (googleButton != null) googleButton.clicked += LoginWithGoogle;
            if (guestButton != null) guestButton.clicked += ContinueAsGuest;
            if (showRegisterButton != null) showRegisterButton.clicked += OpenRegister;
            if (createAccountButton != null) createAccountButton.clicked += Register;
            if (backToLoginButton != null) backToLoginButton.clicked += OpenLogin;

            ShowLogin();
        }

        private void OnDestroy()
        {
            activeRequestId++;
            if (loginButton != null) loginButton.clicked -= Login;
            if (googleButton != null) googleButton.clicked -= LoginWithGoogle;
            if (guestButton != null) guestButton.clicked -= ContinueAsGuest;
            if (showRegisterButton != null) showRegisterButton.clicked -= OpenRegister;
            if (createAccountButton != null) createAccountButton.clicked -= Register;
            if (backToLoginButton != null) backToLoginButton.clicked -= OpenLogin;
        }

        public void Login()
        {
            if (isSubmitting || isNavigating) return;
            string username = usernameField?.value?.Trim() ?? string.Empty;
            string password = passwordField?.value ?? string.Empty;
            if (string.IsNullOrWhiteSpace(username))
            {
                ShowStatus(loginStatus, "Please enter your username.", true);
                return;
            }
            if (string.IsNullOrEmpty(password))
            {
                ShowStatus(loginStatus, "Please enter your password.", true);
                return;
            }
            if (AuthManager.Instance == null || AuthManager.Instance.AuthService == null)
            {
                ShowStatus(loginStatus, "Sign-in is not ready. Please try again.", true);
                return;
            }

            int requestId = ++activeRequestId;
            SetSubmitting(true);
            CurrentState = AuthFlowState.Loading;
            ShowStatus(loginStatus, "Welcome back! Signing you in…", false);
            AuthManager.Instance.AuthService.Login(
                username,
                password,
                result => OnLoginSuccess(requestId, result),
                error => OnLoginError(requestId, error));
        }

        public void LoginWithGoogle()
        {
            if (isSubmitting || isNavigating) return;
            if (AuthManager.Instance == null)
            {
                ShowStatus(loginStatus, "Sign-in is not ready. Please try again.", true);
                return;
            }

            int requestId = ++activeRequestId;
            SetSubmitting(true);
            CurrentState = AuthFlowState.GoogleAuthenticating;
            ShowStatus(loginStatus, "Connecting to Google…", false);
            AuthManager.Instance.LoginWithGoogle(
                result => OnLoginSuccess(requestId, result),
                error => OnLoginError(requestId, error),
                () =>
                {
                    if (requestId == activeRequestId)
                    {
                        CurrentState = AuthFlowState.PlayFabLoggingIn;
                        ShowStatus(loginStatus, "Signing in securely…", false);
                    }
                });
        }

        public void ContinueAsGuest()
        {
            if (isSubmitting || isNavigating) return;
            if (AuthManager.Instance == null)
            {
                ShowStatus(loginStatus, "Guest profile storage is not ready. Please try again.", true);
                return;
            }

            int requestId = ++activeRequestId;
            SetSubmitting(true);
            CurrentState = AuthFlowState.Loading;
            ShowStatus(loginStatus, "Preparing your farm…", false);
            AuthManager.Instance.LoginAsGuest(
                result => OnLoginSuccess(requestId, result),
                error => OnLoginError(requestId, error));
        }

        public void Register()
        {
            if (isSubmitting || isNavigating) return;
            string username = registerUsernameField?.value?.Trim() ?? string.Empty;
            string password = registerPasswordField?.value ?? string.Empty;
            string confirm = confirmPasswordField?.value ?? string.Empty;

            if (username.Length < 3 || username.Length > 20 || !Regex.IsMatch(username, "^[a-zA-Z0-9_]+$"))
            {
                ShowStatus(registerStatus, "Choose a username with 3–20 letters, numbers or underscores.", true);
                return;
            }
            if (password.Length < 6 || password.Length > 100)
            {
                ShowStatus(registerStatus, "Your password must be at least 6 characters.", true);
                return;
            }
            if (password != confirm)
            {
                ShowStatus(registerStatus, "Those passwords don't match yet.", true);
                return;
            }
            if (AuthManager.Instance == null || AuthManager.Instance.AuthService == null)
            {
                ShowStatus(registerStatus, "Registration is not ready. Please try again.", true);
                return;
            }

            int requestId = ++activeRequestId;
            SetSubmitting(true);
            CurrentState = AuthFlowState.Loading;
            ShowStatus(registerStatus, "Planting the seeds for your account…", false);
            AuthManager.Instance.AuthService.Register(
                username,
                password,
                result =>
                {
                    if (requestId != activeRequestId || this == null) return;
                    SetSubmitting(false);
                    CurrentState = AuthFlowState.Success;
                    if (usernameField != null) usernameField.value = result?.Username ?? username;
                    if (passwordField != null) passwordField.value = string.Empty;
                    OpenLogin();
                    ShowStatus(loginStatus, "Account created! Sign in to visit your farm.", false);
                },
                error =>
                {
                    if (requestId != activeRequestId || this == null) return;
                    SetSubmitting(false);
                    CurrentState = AuthFlowState.Failed;
                    ShowStatus(registerStatus, FriendlyError(error), true);
                });
        }

        public void OpenRegister()
        {
            if (isSubmitting || isNavigating) return;
            if (loginView != null) loginView.style.display = DisplayStyle.None;
            if (registerView != null) registerView.style.display = DisplayStyle.Flex;
            ClearStatus(loginStatus);
            ClearStatus(registerStatus);
            registerUsernameField?.Focus();
        }

        public void OpenLogin()
        {
            if (loginView != null) loginView.style.display = DisplayStyle.Flex;
            if (registerView != null) registerView.style.display = DisplayStyle.None;
            ClearStatus(registerStatus);
            usernameField?.Focus();
        }

        private void ShowLogin()
        {
            if (loginView != null) loginView.style.display = DisplayStyle.Flex;
            if (registerView != null) registerView.style.display = DisplayStyle.None;
            ClearStatus(loginStatus);
            ClearStatus(registerStatus);
        }

        private void OnLoginSuccess(int requestId, AuthResult result)
        {
            if (requestId != activeRequestId || this == null || isNavigating) return;
            isNavigating = true;
            SetSubmitting(false);
            CurrentState = AuthFlowState.Success;
            ShowStatus(loginStatus, "Your farm is ready!", false);
            if (!string.IsNullOrWhiteSpace(nextSceneName))
                SceneManager.LoadScene(nextSceneName);
        }

        private void OnLoginError(int requestId, AuthErrorInfo error)
        {
            if (requestId != activeRequestId || this == null || isNavigating) return;
            SetSubmitting(false);
            CurrentState = error != null && error.IsCancelled ? AuthFlowState.Cancelled : AuthFlowState.Failed;
            ShowStatus(loginStatus, FriendlyError(error), true);
        }

        private static string FriendlyError(AuthErrorInfo error) =>
            !string.IsNullOrWhiteSpace(error?.FriendlyMessage)
                ? error.FriendlyMessage
                : "Something went wrong. Please try again.";

        private void SetSubmitting(bool value)
        {
            isSubmitting = value;
            SetEnabled(loginButton, !value);
            SetEnabled(googleButton, !value);
            SetEnabled(guestButton, !value);
            SetEnabled(showRegisterButton, !value);
            SetEnabled(createAccountButton, !value);
            SetEnabled(backToLoginButton, !value);
            usernameField?.SetEnabled(!value);
            passwordField?.SetEnabled(!value);
            registerUsernameField?.SetEnabled(!value);
            registerPasswordField?.SetEnabled(!value);
            confirmPasswordField?.SetEnabled(!value);
        }

        private static void SetEnabled(VisualElement element, bool enabled) => element?.SetEnabled(enabled);

        private static void ShowStatus(Label label, string message, bool isError)
        {
            if (label == null) return;
            label.text = message;
            label.EnableInClassList("status-error", isError);
            label.EnableInClassList("status-success", !isError);
            label.style.display = DisplayStyle.Flex;
        }

        private static void ClearStatus(Label label)
        {
            if (label == null) return;
            label.text = string.Empty;
            label.style.display = DisplayStyle.None;
        }
    }
}
