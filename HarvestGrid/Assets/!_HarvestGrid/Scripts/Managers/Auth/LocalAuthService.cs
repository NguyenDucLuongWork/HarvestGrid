using System;
using UnityEngine;
using LgTyLib.Modules.DataPersistence;

namespace HarvestGrid.Managers.Auth
{
    public class LocalAuthService : IAuthService
    {
        public void Login(string username, string password, Action<AuthResult> onSuccess, Action<string> onError)
        {
            Login(username, password, onSuccess, errorInfo => onError?.Invoke(errorInfo?.FriendlyMessage));
        }

        public void Login(string username, string password, Action<AuthResult> onSuccess, Action<AuthErrorInfo> onError)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(username))
                {
                    var err = AuthErrorHandler.CreateValidationError("Vui lòng nhập tên đăng nhập.");
                    AuthErrorHandler.LogError(AuthErrorHandler.ContextLogin, err);
                    onError?.Invoke(err);
                    return;
                }

                if (AuthManager.Instance == null || !DataPersistenceManager.HasInstance)
                {
                    var sysErr = AuthErrorHandler.CreateSystemError(
                        "Hệ thống xác thực cục bộ chưa sẵn sàng. Vui lòng thử lại.",
                        "AuthManager or DataPersistenceManager is null in LocalAuthService.");
                    AuthErrorHandler.LogError(AuthErrorHandler.ContextLogin, sysErr);
                    onError?.Invoke(sysErr);
                    return;
                }

                AuthManager.Instance.SetPendingLogin(username);
                DataPersistenceManager.Instance.LoadUserData(username);

                if (DataPersistenceManager.Instance.UserData != null &&
                    string.IsNullOrEmpty(DataPersistenceManager.Instance.UserData.username))
                {
                    Debug.Log($"{AuthErrorHandler.ContextLogin} Tạo UserData cục bộ mới cho {username}.");
                    DataPersistenceManager.Instance.UserData.username = username;
                    DataPersistenceManager.Instance.UserData.beginner = true;
                    DataPersistenceManager.Instance.SaveUserData(username);
                }

                SaveSlotId slot = new SaveSlotId("Players", username);
                if (DataPersistenceManager.Instance.SaveExists(slot))
                {
                    DataPersistenceManager.Instance.LoadGame(slot);
                }
                else
                {
                    DataPersistenceManager.Instance.SaveGame(slot);
                }

                string userId = HarvestGrid.UI.AuthSession.UserId;
                if (string.IsNullOrEmpty(userId))
                {
                    var loadErr = AuthErrorHandler.CreateSystemError(
                        "Không thể tải hoặc khởi tạo dữ liệu người chơi.",
                        "AuthSession.UserId remained empty after local load.");
                    AuthErrorHandler.LogError(AuthErrorHandler.ContextLogin, loadErr);
                    onError?.Invoke(loadErr);
                    return;
                }

                onSuccess?.Invoke(new AuthResult
                {
                    PlayerId = userId,
                    Username = HarvestGrid.UI.AuthSession.Username,
                    SessionToken = HarvestGrid.UI.AuthSession.SessionToken,
                    Method = AuthMethod.Guest
                });
            }
            catch (Exception ex)
            {
                var mapped = AuthErrorHandler.MapException(ex, AuthErrorHandler.ContextLogin);
                AuthErrorHandler.LogError(AuthErrorHandler.ContextLogin, mapped, exception: ex);
                onError?.Invoke(mapped);
            }
        }

        public void Register(string username, string password, Action<AuthResult> onSuccess, Action<string> onError)
        {
            Register(username, password, onSuccess, errorInfo => onError?.Invoke(errorInfo?.FriendlyMessage));
        }

        public void Register(string username, string password, Action<AuthResult> onSuccess, Action<AuthErrorInfo> onError)
        {
            if (string.IsNullOrWhiteSpace(username))
            {
                onError?.Invoke(AuthErrorHandler.CreateValidationError("Tên đăng nhập không được để trống."));
                return;
            }

            if (string.IsNullOrEmpty(password))
            {
                onError?.Invoke(AuthErrorHandler.CreateValidationError("Mật khẩu không được để trống."));
                return;
            }

            Login(username, password, onSuccess, onError);
        }

        public void LoginWithGoogle(
            IGoogleAuthProvider googleProvider,
            Action<AuthResult> onSuccess,
            Action<AuthErrorInfo> onError,
            Action onGoogleAuthCompleted = null)
        {
            var err = AuthErrorHandler.CreateGoogleSdkNotConfiguredError();
            AuthErrorHandler.LogError(AuthErrorHandler.ContextGoogleLogin, err);
            onError?.Invoke(err);
        }

        public void LinkGoogleAccount(IGoogleAuthProvider googleProvider, Action onSuccess, Action<AuthErrorInfo> onError)
        {
            var err = AuthErrorHandler.CreateGoogleSdkNotConfiguredError();
            AuthErrorHandler.LogError(AuthErrorHandler.ContextGoogleLogin, err);
            onError?.Invoke(err);
        }

        public void Logout()
        {
            // Handled by AuthManager
        }
    }
}
