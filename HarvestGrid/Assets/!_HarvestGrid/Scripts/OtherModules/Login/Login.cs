using System;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using HarvestGrid.Managers;
using HarvestGrid.Managers.Auth;
using HarvestGrid.UI.Common;

namespace HarvestGrid.UI
{
    public class LoginUI : MonoBehaviour
    {
        [Header("Navigation")]
        [SerializeField] private string nextSceneName = "HomeScene";

        [Header("Panels")]
        [Tooltip("Panel chứa form đăng nhập (mặc định hiển thị)")]
        [SerializeField] private GameObject loginPanel;
        [Tooltip("Panel chứa form đăng ký (mặc định ẩn)")]
        [SerializeField] private GameObject registerPanel;

        [Header("Login UI References")]
        [SerializeField] private TMP_InputField emailInput;
        [SerializeField] private TMP_InputField passwordInput;
        [SerializeField] private Button loginButton;
        [Tooltip("Nút đăng nhập bằng tài khoản Google")]
        [SerializeField] private Button googleLoginButton;
        [Tooltip("Nút chuyển sang giao diện đăng ký")]
        [SerializeField] private Button openRegisterButton;
        [SerializeField] private TextMeshProUGUI messageText;
        [SerializeField] private GameObject loadingIndicator;

        [Header("Register UI References")]
        [SerializeField] private TMP_InputField regUsernameInput;
        [SerializeField] private TMP_InputField regPasswordInput;
        [SerializeField] private TMP_InputField regConfirmPasswordInput;
        [SerializeField] private Button submitRegisterButton;
        [SerializeField] private Button backToLoginButton;
        [SerializeField] private TextMeshProUGUI regMessageText;
        [SerializeField] private GameObject regLoadingIndicator;

        private readonly Color neutralColor = Color.white;

        public AuthFlowState CurrentState { get; private set; } = AuthFlowState.Idle;

        private bool isSubmitting;
        private bool isNavigating;
        private int activeRequestId;
        private AuthMethod activeLoginMethod = AuthMethod.UsernamePassword;

        private bool hasRuntimeLoginListener;
        private bool hasRuntimeGoogleLoginListener;
        private bool hasRuntimeOpenRegisterListener;
        private bool hasRuntimeSubmitRegisterListener;
        private bool hasRuntimeBackToLoginListener;
        private bool isDestroyed;

        private void Awake()
        {
            if (passwordInput != null)
                passwordInput.contentType = TMP_InputField.ContentType.Password;

            if (regPasswordInput != null)
                regPasswordInput.contentType = TMP_InputField.ContentType.Password;

            if (regConfirmPasswordInput != null)
                regConfirmPasswordInput.contentType = TMP_InputField.ContentType.Password;

            if (loginButton != null && loginButton.onClick.GetPersistentEventCount() == 0)
            {
                loginButton.onClick.AddListener(Login);
                hasRuntimeLoginListener = true;
            }

            if (googleLoginButton != null && googleLoginButton.onClick.GetPersistentEventCount() == 0)
            {
                googleLoginButton.onClick.AddListener(LoginWithGoogle);
                hasRuntimeGoogleLoginListener = true;
            }

            if (passwordInput != null)
                passwordInput.onSubmit.AddListener(OnPasswordSubmitted);

            if (openRegisterButton != null && openRegisterButton.onClick.GetPersistentEventCount() == 0)
            {
                openRegisterButton.onClick.AddListener(OpenRegisterPanel);
                hasRuntimeOpenRegisterListener = true;
            }

            if (backToLoginButton != null && backToLoginButton.onClick.GetPersistentEventCount() == 0)
            {
                backToLoginButton.onClick.AddListener(OpenLoginPanel);
                hasRuntimeBackToLoginListener = true;
            }

            if (submitRegisterButton != null && submitRegisterButton.onClick.GetPersistentEventCount() == 0)
            {
                submitRegisterButton.onClick.AddListener(Register);
                hasRuntimeSubmitRegisterListener = true;
            }

            if (regConfirmPasswordInput != null)
                regConfirmPasswordInput.onSubmit.AddListener(OnRegConfirmPasswordSubmitted);

            SetState(AuthFlowState.Idle);
            SetLoginSubmitting(false);
            SetRegisterSubmitting(false);
            OpenLoginPanel();
            ClearLoginStatus();
            ClearRegisterStatus();
        }

        private void OnDestroy()
        {
            isDestroyed = true;
            activeRequestId++;

            if (hasRuntimeLoginListener && loginButton != null)
                loginButton.onClick.RemoveListener(Login);

            if (hasRuntimeGoogleLoginListener && googleLoginButton != null)
                googleLoginButton.onClick.RemoveListener(LoginWithGoogle);

            if (passwordInput != null)
                passwordInput.onSubmit.RemoveListener(OnPasswordSubmitted);

            if (hasRuntimeOpenRegisterListener && openRegisterButton != null)
                openRegisterButton.onClick.RemoveListener(OpenRegisterPanel);

            if (hasRuntimeBackToLoginListener && backToLoginButton != null)
                backToLoginButton.onClick.RemoveListener(OpenLoginPanel);

            if (hasRuntimeSubmitRegisterListener && submitRegisterButton != null)
                submitRegisterButton.onClick.RemoveListener(Register);

            if (regConfirmPasswordInput != null)
                regConfirmPasswordInput.onSubmit.RemoveListener(OnRegConfirmPasswordSubmitted);
        }

        #region Navigation & Panel Switching

        public void OpenRegisterPanel()
        {
            if (isSubmitting || isNavigating || AlertManager.IsOpen) return;

            SetState(AuthFlowState.Idle);

            if (loginPanel != null)
                loginPanel.SetActive(false);

            if (openRegisterButton != null)
                openRegisterButton.gameObject.SetActive(false);

            if (registerPanel != null)
                registerPanel.SetActive(true);

            if (regUsernameInput != null) regUsernameInput.text = string.Empty;
            if (regPasswordInput != null) regPasswordInput.text = string.Empty;
            if (regConfirmPasswordInput != null) regConfirmPasswordInput.text = string.Empty;

            ClearRegisterStatus();
            SetRegisterSubmitting(false);

            if (regUsernameInput != null)
                regUsernameInput.Select();
        }

        public void OpenLoginPanel()
        {
            if (isSubmitting || isNavigating || AlertManager.IsOpen) return;

            SetState(AuthFlowState.Idle);

            if (registerPanel != null)
                registerPanel.SetActive(false);

            if (loginPanel != null)
                loginPanel.SetActive(true);

            if (openRegisterButton != null)
                openRegisterButton.gameObject.SetActive(true);

            if (regPasswordInput != null) regPasswordInput.text = string.Empty;
            if (regConfirmPasswordInput != null) regConfirmPasswordInput.text = string.Empty;

            ClearLoginStatus();
            SetLoginSubmitting(false);
        }

        #endregion

        #region Login Logic

        private void OnPasswordSubmitted(string _)
        {
            Login();
        }

        public void Login()
        {
            if (isSubmitting || isNavigating || AlertManager.IsOpen) return;

            try
            {
                string username = emailInput != null ? emailInput.text.Trim() : string.Empty;
                string password = passwordInput != null ? passwordInput.text : string.Empty;

                if (string.IsNullOrWhiteSpace(username))
                {
                    SetState(AuthFlowState.Failed);
                    AlertManager.ShowWarning("Invalid Input", "Please enter your username.");
                    return;
                }

                if (string.IsNullOrEmpty(password))
                {
                    SetState(AuthFlowState.Failed);
                    AlertManager.ShowWarning("Invalid Input", "Please enter your password.");
                    return;
                }

                if (AuthManager.Instance == null || AuthManager.Instance.AuthService == null)
                {
                    var sysErr = AuthErrorHandler.CreateSystemError(
                        "Authentication service is not ready. Please try again later.",
                        "AuthManager.Instance or AuthService is null during Login.");
                    AuthErrorHandler.LogError(AuthErrorHandler.ContextLogin, sysErr);
                    SetState(AuthFlowState.Failed);
                    ShowAuthErrorAlert(sysErr, AuthMethod.UsernamePassword);
                    return;
                }

                int reqId = ++activeRequestId;
                activeLoginMethod = AuthMethod.UsernamePassword;
                SetState(AuthFlowState.Loading);
                SetLoginSubmitting(true);
                ShowLoginStatus("Signing in, please wait...");

                AuthManager.Instance.AuthService.Login(
                    username,
                    password,
                    result => OnLoginSuccess(reqId, result),
                    errorInfo => OnLoginError(reqId, errorInfo));
            }
            catch (Exception ex)
            {
                var mapped = AuthErrorHandler.MapException(ex, AuthErrorHandler.ContextLogin);
                AuthErrorHandler.LogError(AuthErrorHandler.ContextLogin, mapped, exception: ex);
                SetState(AuthFlowState.Failed);
                SetLoginSubmitting(false);
                ClearLoginStatus();
                ShowAuthErrorAlert(mapped, AuthMethod.UsernamePassword);
            }
        }

        public void LoginWithGoogle()
        {
            if (isSubmitting || isNavigating || AlertManager.IsOpen) return;

            try
            {
                if (AuthManager.Instance == null || AuthManager.Instance.AuthService == null)
                {
                    var sysErr = AuthErrorHandler.CreateSystemError(
                        "Authentication service is not ready. Please try again later.",
                        "AuthManager.Instance or AuthService is null during Google Login.");
                    AuthErrorHandler.LogError(AuthErrorHandler.ContextGoogleLogin, sysErr);
                    SetState(AuthFlowState.Failed);
                    ShowAuthErrorAlert(sysErr, AuthMethod.Google);
                    return;
                }

                int reqId = ++activeRequestId;
                activeLoginMethod = AuthMethod.Google;
                SetState(AuthFlowState.GoogleAuthenticating);
                SetLoginSubmitting(true);
                ShowLoginStatus("Authenticating with Google...");

                AuthManager.Instance.LoginWithGoogle(
                    result => OnLoginSuccess(reqId, result),
                    errorInfo => OnLoginError(reqId, errorInfo),
                    () => OnGoogleAuthCompleted(reqId));
            }
            catch (Exception ex)
            {
                var mapped = AuthErrorHandler.MapException(ex, AuthErrorHandler.ContextGoogleLogin);
                AuthErrorHandler.LogError(AuthErrorHandler.ContextGoogleLogin, mapped, exception: ex);
                SetState(AuthFlowState.Failed);
                SetLoginSubmitting(false);
                ClearLoginStatus();
                ShowAuthErrorAlert(mapped, AuthMethod.Google);
            }
        }

        private void OnGoogleAuthCompleted(int reqId)
        {
            if (isDestroyed || this == null || reqId != activeRequestId || isNavigating)
                return;

            SetState(AuthFlowState.PlayFabLoggingIn);
            ShowLoginStatus("Signing in to PlayFab...");
        }

        private void OnLoginSuccess(int reqId, AuthResult result)
        {
            if (isDestroyed || this == null || reqId != activeRequestId || isNavigating)
                return;

            try
            {
                isNavigating = true;
                SetState(AuthFlowState.Success);
                SetLoginSubmitting(false);
                ClearLoginStatus();

                if (!string.IsNullOrWhiteSpace(nextSceneName))
                {
                    SceneManager.LoadScene(nextSceneName);
                }
            }
            catch (Exception ex)
            {
                isNavigating = false;
                var mapped = AuthErrorHandler.MapException(ex, AuthErrorHandler.ContextLogin);
                AuthErrorHandler.LogError(AuthErrorHandler.ContextLogin, mapped, exception: ex);
                SetState(AuthFlowState.Failed);
                SetLoginSubmitting(false);
                ClearLoginStatus();
                ShowAuthErrorAlert(mapped, activeLoginMethod);
            }
        }

        private void OnLoginError(int reqId, AuthErrorInfo errorInfo)
        {
            if (isDestroyed || this == null || reqId != activeRequestId || isNavigating)
                return;

            bool isCancelled = errorInfo != null && errorInfo.IsCancelled;
            SetState(isCancelled ? AuthFlowState.Cancelled : AuthFlowState.Failed);
            SetLoginSubmitting(false);
            ClearLoginStatus();

            ShowAuthErrorAlert(errorInfo, activeLoginMethod);
        }

        #endregion

        #region Register Logic

        private void OnRegConfirmPasswordSubmitted(string _)
        {
            Register();
        }

        public void Register()
        {
            if (isSubmitting || isNavigating || AlertManager.IsOpen) return;

            try
            {
                string rawUsername = regUsernameInput != null ? regUsernameInput.text : string.Empty;
                string username = rawUsername.Trim();
                string password = regPasswordInput != null ? regPasswordInput.text : string.Empty;
                string confirmPassword = regConfirmPasswordInput != null ? regConfirmPasswordInput.text : string.Empty;

                if (string.IsNullOrWhiteSpace(username))
                {
                    SetState(AuthFlowState.Failed);
                    AlertManager.ShowWarning("Invalid Input", "Please enter a username.");
                    return;
                }

                if (username.Length < 3 || username.Length > 20)
                {
                    SetState(AuthFlowState.Failed);
                    AlertManager.ShowWarning("Invalid Username", "Username must be between 3 and 20 characters.");
                    return;
                }

                if (!Regex.IsMatch(username, "^[a-zA-Z0-9_]+$"))
                {
                    SetState(AuthFlowState.Failed);
                    AlertManager.ShowWarning("Invalid Username", "Username can only contain letters, numbers, and underscores (_).");
                    return;
                }

                if (string.IsNullOrEmpty(password))
                {
                    SetState(AuthFlowState.Failed);
                    AlertManager.ShowWarning("Invalid Input", "Please enter a password.");
                    return;
                }

                if (password.Length < 6)
                {
                    SetState(AuthFlowState.Failed);
                    AlertManager.ShowWarning("Invalid Password", "Password must be at least 6 characters long.");
                    return;
                }

                if (password.Length > 100)
                {
                    SetState(AuthFlowState.Failed);
                    AlertManager.ShowWarning("Invalid Password", "Password cannot exceed 100 characters.");
                    return;
                }

                if (string.IsNullOrEmpty(confirmPassword))
                {
                    SetState(AuthFlowState.Failed);
                    AlertManager.ShowWarning("Invalid Input", "Please confirm your password.");
                    return;
                }

                if (password != confirmPassword)
                {
                    SetState(AuthFlowState.Failed);
                    AlertManager.ShowWarning("Password Mismatch", "Passwords do not match.");
                    return;
                }

                if (AuthManager.Instance == null || AuthManager.Instance.AuthService == null)
                {
                    var sysErr = AuthErrorHandler.CreateSystemError(
                        "Registration service is not ready. Please try again later.",
                        "AuthManager.Instance or AuthService is null during Register.");
                    AuthErrorHandler.LogError(AuthErrorHandler.ContextRegister, sysErr);
                    SetState(AuthFlowState.Failed);
                    ShowAuthErrorAlert(sysErr, AuthMethod.Register);
                    return;
                }

                int reqId = ++activeRequestId;
                SetState(AuthFlowState.Loading);
                SetRegisterSubmitting(true);
                ShowRegisterStatus("Creating your account...");

                AuthManager.Instance.AuthService.Register(
                    username,
                    password,
                    result => OnRegisterSuccess(reqId, result),
                    errorInfo => OnRegisterError(reqId, errorInfo));
            }
            catch (Exception ex)
            {
                var mapped = AuthErrorHandler.MapException(ex, AuthErrorHandler.ContextRegister);
                AuthErrorHandler.LogError(AuthErrorHandler.ContextRegister, mapped, exception: ex);
                SetState(AuthFlowState.Failed);
                SetRegisterSubmitting(false);
                ClearRegisterStatus();
                ShowAuthErrorAlert(mapped, AuthMethod.Register);
            }
        }

        private void OnRegisterSuccess(int reqId, AuthResult result)
        {
            if (isDestroyed || this == null || reqId != activeRequestId)
                return;

            Debug.Log($"{AuthErrorHandler.ContextRegister} Đăng ký thành công cho tài khoản: {result?.Username}");
            SetState(AuthFlowState.Success);
            SetRegisterSubmitting(false);
            ClearRegisterStatus();

            OpenLoginPanel();

            if (emailInput != null && result != null)
                emailInput.text = result.Username;

            if (passwordInput != null)
                passwordInput.text = string.Empty;

            AlertManager.ShowSuccess(
                "Account Created",
                "Account created successfully! Please enter your password to sign in.",
                () =>
                {
                    if (!isDestroyed && passwordInput != null)
                        passwordInput.Select();
                });
        }

        private void OnRegisterError(int reqId, AuthErrorInfo errorInfo)
        {
            if (isDestroyed || this == null || reqId != activeRequestId)
                return;

            SetState(AuthFlowState.Failed);
            SetRegisterSubmitting(false);
            ClearRegisterStatus();

            // Giữ nguyên dữ liệu người dùng đã nhập (username/password) khi có lỗi.
            ShowAuthErrorAlert(errorInfo, AuthMethod.Register);
        }

        #endregion

        #region Helper Methods

        private void SetState(AuthFlowState nextState)
        {
            CurrentState = nextState;
        }

        private void SetLoginSubmitting(bool value)
        {
            isSubmitting = value;

            if (loginButton != null) loginButton.interactable = !value;
            if (googleLoginButton != null) googleLoginButton.interactable = !value;
            if (openRegisterButton != null) openRegisterButton.interactable = !value;
            if (emailInput != null) emailInput.interactable = !value;
            if (passwordInput != null) passwordInput.interactable = !value;

            if (loadingIndicator != null) loadingIndicator.SetActive(value);
        }

        private void SetRegisterSubmitting(bool value)
        {
            isSubmitting = value;

            if (submitRegisterButton != null) submitRegisterButton.interactable = !value;
            if (backToLoginButton != null) backToLoginButton.interactable = !value;
            if (regUsernameInput != null) regUsernameInput.interactable = !value;
            if (regPasswordInput != null) regPasswordInput.interactable = !value;
            if (regConfirmPasswordInput != null) regConfirmPasswordInput.interactable = !value;

            if (regLoadingIndicator != null) regLoadingIndicator.SetActive(value);
        }

        private void ShowAuthErrorAlert(AuthErrorInfo errorInfo, AuthMethod method)
        {
            string title = AuthErrorHandler.GetAlertTitle(errorInfo, method);
            AlertType alertType = AuthErrorHandler.GetAlertType(errorInfo);
            string friendly = !string.IsNullOrWhiteSpace(errorInfo?.FriendlyMessage)
                ? errorInfo.FriendlyMessage
                : "Something went wrong. Please try again later.";

            AlertManager.Show(title, friendly, alertType);
        }

        private void ShowLoginStatus(string statusMessage)
        {
            if (messageText == null) return;
            messageText.gameObject.SetActive(!string.IsNullOrEmpty(statusMessage));
            messageText.text = statusMessage;
            messageText.color = neutralColor;
        }

        private void ClearLoginStatus()
        {
            if (messageText == null) return;
            messageText.text = string.Empty;
            messageText.gameObject.SetActive(false);
        }

        private void ShowRegisterStatus(string statusMessage)
        {
            if (regMessageText == null) return;
            regMessageText.gameObject.SetActive(!string.IsNullOrEmpty(statusMessage));
            regMessageText.text = statusMessage;
            regMessageText.color = neutralColor;
        }

        private void ClearRegisterStatus()
        {
            if (regMessageText == null) return;
            regMessageText.text = string.Empty;
            regMessageText.gameObject.SetActive(false);
        }

        #endregion
    }
}
