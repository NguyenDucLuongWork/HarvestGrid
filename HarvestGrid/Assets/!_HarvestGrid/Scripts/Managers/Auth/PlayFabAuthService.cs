using System;
using PlayFab;
using PlayFab.ClientModels;
using UnityEngine;
using HarvestGrid.UI;
using LgTyLib.Modules.DataPersistence;

namespace HarvestGrid.Managers.Auth
{
    public class PlayFabAuthService : IAuthService
    {
        private const string PLAYFAB_TITLE_ID = "14B566";
        private const int MAX_TRANSIENT_PLAYFAB_RETRIES = 1;

        public PlayFabAuthService()
        {
            if (string.IsNullOrEmpty(PlayFabSettings.staticSettings.TitleId))
            {
                PlayFabSettings.staticSettings.TitleId = PLAYFAB_TITLE_ID;
            }
        }

        public void Login(
            string username,
            string password,
            Action<AuthResult> onSuccess,
            Action<string> onError)
        {
            Login(username, password, onSuccess, errorInfo => onError?.Invoke(errorInfo?.FriendlyMessage));
        }

        public void Login(
            string username,
            string password,
            Action<AuthResult> onSuccess,
            Action<AuthErrorInfo> onError)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(username))
                {
                    var err = AuthErrorHandler.CreateValidationError("Please enter your username.");
                    AuthErrorHandler.LogError(AuthErrorHandler.ContextLogin, err);
                    onError?.Invoke(err);
                    return;
                }

                if (string.IsNullOrEmpty(password))
                {
                    var err = AuthErrorHandler.CreateValidationError("Please enter your password.");
                    AuthErrorHandler.LogError(AuthErrorHandler.ContextLogin, err);
                    onError?.Invoke(err);
                    return;
                }

                var request = new LoginWithPlayFabRequest
                {
                    Username = username,
                    Password = password,
                    InfoRequestParameters = new GetPlayerCombinedInfoRequestParams
                    {
                        GetUserAccountInfo = true
                    }
                };

                Debug.Log($"{AuthErrorHandler.ContextLogin} Gửi yêu cầu đăng nhập PlayFab...");
                PlayFabClientAPI.LoginWithPlayFab(
                    request,
                    result => HandlePlayFabLoginSuccess(
                        result,
                        username,
                        AuthMethod.UsernamePassword,
                        AuthErrorHandler.ContextLogin,
                        onSuccess,
                        onError),
                    error =>
                    {
                        var mapped = AuthErrorHandler.MapPlayFabError(error, AuthMethod.UsernamePassword);
                        AuthErrorHandler.LogError(AuthErrorHandler.ContextLogin, mapped, error);
                        onError?.Invoke(mapped);
                    });
            }
            catch (Exception ex)
            {
                var mapped = AuthErrorHandler.MapException(ex, AuthErrorHandler.ContextLogin);
                AuthErrorHandler.LogError(AuthErrorHandler.ContextLogin, mapped, exception: ex);
                onError?.Invoke(mapped);
            }
        }

        public void Register(
            string username,
            string password,
            Action<AuthResult> onSuccess,
            Action<string> onError)
        {
            Register(username, password, onSuccess, errorInfo => onError?.Invoke(errorInfo?.FriendlyMessage));
        }

        public void Register(
            string username,
            string password,
            Action<AuthResult> onSuccess,
            Action<AuthErrorInfo> onError)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(username))
                {
                    var err = AuthErrorHandler.CreateValidationError("Please enter your username.");
                    AuthErrorHandler.LogError(AuthErrorHandler.ContextRegister, err);
                    onError?.Invoke(err);
                    return;
                }

                if (string.IsNullOrEmpty(password))
                {
                    var err = AuthErrorHandler.CreateValidationError("Please enter your password.");
                    AuthErrorHandler.LogError(AuthErrorHandler.ContextRegister, err);
                    onError?.Invoke(err);
                    return;
                }

                var request = new RegisterPlayFabUserRequest
                {
                    Username = username,
                    Password = password,
                    DisplayName = username,
                    RequireBothUsernameAndEmail = false
                };

                Debug.Log($"{AuthErrorHandler.ContextRegister} Gửi yêu cầu đăng ký tài khoản PlayFab...");
                PlayFabClientAPI.RegisterPlayFabUser(
                    request,
                    result =>
                    {
                        try
                        {
                            if (result == null || string.IsNullOrEmpty(result.PlayFabId))
                            {
                                var nullErr = AuthErrorHandler.CreateSystemError(
                                    "Registration could not be completed due to an invalid server response. Please try again.",
                                    "RegisterPlayFabUser returned null result or empty PlayFabId.");
                                AuthErrorHandler.LogError(AuthErrorHandler.ContextRegister, nullErr);
                                onError?.Invoke(nullErr);
                                return;
                            }

                            Debug.Log($"{AuthErrorHandler.ContextRegister} Account Created. PlayFabId={result.PlayFabId}");
                            string registeredUsername = result.Username ?? username;

                            if (DataPersistenceManager.HasInstance)
                            {
                                DataPersistenceManager.Instance.SetCurrentPlayer(result.PlayFabId, registeredUsername);
                                DataPersistenceManager.Instance.LoadCurrentUserData();
                                if (DataPersistenceManager.Instance.UserData != null)
                                {
                                    DataPersistenceManager.Instance.UserData.username = registeredUsername;
                                    DataPersistenceManager.Instance.UserData.beginner = true;
                                    DataPersistenceManager.Instance.SaveCurrentUserData();
                                }
                            }

                            // Cấp thưởng mặc định 50 Coins lần đầu qua PlayFab CloudScript (server xác minh tài khoản thực sự mới)
                            AuthSession.Set(result.PlayFabId, registeredUsername, result.SessionTicket, isNewUser: true);
                            CoinRewardManager.GetOrCreate().ClaimRegisterWelcomeReward(
                                rewardResult =>
                                {
                                    bool claimed = rewardResult != null && rewardResult.HasClaimedInitialCoins;
                                    // Giữ đúng hành vi hiện tại: xóa phiên tạm để người chơi đăng nhập lại ở LoginPanel
                                    AuthSession.Clear();
                                    onSuccess?.Invoke(new AuthResult
                                    {
                                        PlayerId = result.PlayFabId,
                                        Username = registeredUsername,
                                        SessionToken = result.SessionTicket,
                                        Method = AuthMethod.Register,
                                        IsNewUser = true,
                                        HasClaimedInitialCoins = claimed
                                    });
                                },
                                showPopup: false);
                        }
                        catch (Exception ex)
                        {
                            var mapped = AuthErrorHandler.MapException(ex, AuthErrorHandler.ContextRegister);
                            AuthErrorHandler.LogError(AuthErrorHandler.ContextRegister, mapped, exception: ex);
                            onError?.Invoke(mapped);
                        }
                    },
                    error =>
                    {
                        var mapped = AuthErrorHandler.MapPlayFabError(error, AuthMethod.Register);
                        AuthErrorHandler.LogError(AuthErrorHandler.ContextRegister, mapped, error);
                        onError?.Invoke(mapped);
                    });
            }
            catch (Exception ex)
            {
                var mapped = AuthErrorHandler.MapException(ex, AuthErrorHandler.ContextRegister);
                AuthErrorHandler.LogError(AuthErrorHandler.ContextRegister, mapped, exception: ex);
                onError?.Invoke(mapped);
            }
        }

        public void LoginWithGoogle(
            IGoogleAuthProvider googleProvider,
            Action<AuthResult> onSuccess,
            Action<AuthErrorInfo> onError,
            Action onGoogleAuthCompleted = null)
        {
            try
            {
                if (googleProvider == null || !googleProvider.IsConfigured)
                {
                    var sdkErr = AuthErrorHandler.CreateGoogleSdkNotConfiguredError();
                    AuthErrorHandler.LogError(AuthErrorHandler.ContextGoogleLogin, sdkErr);
                    onError?.Invoke(sdkErr);
                    return;
                }

                Debug.Log($"{AuthErrorHandler.ContextGoogleLogin} Bắt đầu xác thực tài khoản Google...");
                googleProvider.SignIn(
                    serverAuthCode =>
                    {
                        try
                        {
                            if (string.IsNullOrWhiteSpace(serverAuthCode))
                            {
                                var codeErr = AuthErrorHandler.CreateGoogleAccountError(
                                    "Google Authorization returned empty ServerAuthCode.");
                                AuthErrorHandler.LogError(AuthErrorHandler.ContextGoogleLogin, codeErr);
                                onError?.Invoke(codeErr);
                                return;
                            }

                            onGoogleAuthCompleted?.Invoke();
                            ExecuteLoginWithGoogleAccount(serverAuthCode, 0, onSuccess, onError);
                        }
                        catch (Exception ex)
                        {
                            var mapped = AuthErrorHandler.MapException(ex, AuthErrorHandler.ContextGoogleLogin);
                            AuthErrorHandler.LogError(AuthErrorHandler.ContextGoogleLogin, mapped, exception: ex);
                            onError?.Invoke(mapped);
                        }
                    },
                    providerError =>
                    {
                        var mapped = providerError ?? AuthErrorHandler.CreateGoogleAccountError("Unknown Google provider failure.");
                        AuthErrorHandler.LogError(AuthErrorHandler.ContextGoogleLogin, mapped);
                        onError?.Invoke(mapped);
                    });
            }
            catch (Exception ex)
            {
                var mapped = AuthErrorHandler.MapException(ex, AuthErrorHandler.ContextGoogleLogin);
                AuthErrorHandler.LogError(AuthErrorHandler.ContextGoogleLogin, mapped, exception: ex);
                onError?.Invoke(mapped);
            }
        }

        private void ExecuteLoginWithGoogleAccount(
            string serverAuthCode,
            int attempt,
            Action<AuthResult> onSuccess,
            Action<AuthErrorInfo> onError)
        {
            var request = new LoginWithGoogleAccountRequest
            {
                ServerAuthCode = serverAuthCode,
                CreateAccount = true,
                InfoRequestParameters = new GetPlayerCombinedInfoRequestParams
                {
                    GetUserAccountInfo = true
                }
            };

            Debug.Log($"{AuthErrorHandler.ContextGoogleLogin} Gửi mã xác thực tới PlayFab LoginWithGoogleAccount (lần {attempt + 1})...");
            PlayFabClientAPI.LoginWithGoogleAccount(
                request,
                result =>
                {
                    string resolvedDisplayName = ResolveDisplayName(result, "GooglePlayer");
                    EnsureDisplayNameIfMissing(result, resolvedDisplayName);
                    HandlePlayFabLoginSuccess(
                        result,
                        resolvedDisplayName,
                        AuthMethod.Google,
                        AuthErrorHandler.ContextGoogleLogin,
                        onSuccess,
                        onError);
                },
                error =>
                {
                    if (attempt < MAX_TRANSIENT_PLAYFAB_RETRIES && IsTransientNetworkError(error))
                    {
                        Debug.LogWarning($"{AuthErrorHandler.ContextGoogleLogin} Lỗi mạng tạm thời khi gọi PlayFab ({error?.Error}, HTTP {error?.HttpCode}). Thử lại lần {attempt + 2}...");
                        ExecuteLoginWithGoogleAccount(serverAuthCode, attempt + 1, onSuccess, onError);
                        return;
                    }

                    var mapped = AuthErrorHandler.MapPlayFabError(error, AuthMethod.Google);
                    AuthErrorHandler.LogError(AuthErrorHandler.ContextGoogleLogin, mapped, error);
                    onError?.Invoke(mapped);
                });
        }

        private static bool IsTransientNetworkError(PlayFabError error)
        {
            if (error == null)
                return false;

            // Tuyệt đối không retry InvalidGoogleToken vì ServerAuthCode chỉ dùng được 1 lần.
            if (error.Error == PlayFabErrorCode.InvalidGoogleToken)
                return false;

            return error.Error == PlayFabErrorCode.ConnectionError ||
                   error.Error == PlayFabErrorCode.ServiceUnavailable ||
                   error.Error == PlayFabErrorCode.DownstreamServiceUnavailable ||
                   error.HttpCode == 408 ||
                   error.HttpCode == 504;
        }

        public void LinkGoogleAccount(
            IGoogleAuthProvider googleProvider,
            Action onSuccess,
            Action<AuthErrorInfo> onError)
        {
            try
            {
                if (!PlayFabClientAPI.IsClientLoggedIn() || !AuthSession.IsAuthenticated)
                {
                    var sessionErr = AuthErrorHandler.CreateSystemError(
                        "Bạn cần đăng nhập trước khi liên kết tài khoản Google.",
                        "Attempted LinkGoogleAccount while not authenticated.");
                    AuthErrorHandler.LogError(AuthErrorHandler.ContextGoogleLogin, sessionErr);
                    onError?.Invoke(sessionErr);
                    return;
                }

                if (googleProvider == null || !googleProvider.IsConfigured)
                {
                    var sdkErr = AuthErrorHandler.CreateGoogleSdkNotConfiguredError();
                    AuthErrorHandler.LogError(AuthErrorHandler.ContextGoogleLogin, sdkErr);
                    onError?.Invoke(sdkErr);
                    return;
                }

                googleProvider.SignIn(
                    serverAuthCode =>
                    {
                        if (string.IsNullOrWhiteSpace(serverAuthCode))
                        {
                            var codeErr = AuthErrorHandler.CreateGoogleAccountError(
                                "Google Sign-In returned empty ServerAuthCode for linking.");
                            AuthErrorHandler.LogError(AuthErrorHandler.ContextGoogleLogin, codeErr);
                            onError?.Invoke(codeErr);
                            return;
                        }

                        var request = new LinkGoogleAccountRequest
                        {
                            ServerAuthCode = serverAuthCode,
                            ForceLink = false
                        };

                        PlayFabClientAPI.LinkGoogleAccount(
                            request,
                            _ =>
                            {
                                Debug.Log($"{AuthErrorHandler.ContextGoogleLogin} Liên kết tài khoản Google với PlayFabId={AuthSession.UserId} thành công.");
                                onSuccess?.Invoke();
                            },
                            error =>
                            {
                                var mapped = AuthErrorHandler.MapPlayFabError(error, AuthMethod.Google);
                                AuthErrorHandler.LogError(AuthErrorHandler.ContextGoogleLogin, mapped, error);
                                onError?.Invoke(mapped);
                            });
                    },
                    providerError =>
                    {
                        var mapped = providerError ?? AuthErrorHandler.CreateGoogleAccountError("Google linking failed.");
                        AuthErrorHandler.LogError(AuthErrorHandler.ContextGoogleLogin, mapped);
                        onError?.Invoke(mapped);
                    });
            }
            catch (Exception ex)
            {
                var mapped = AuthErrorHandler.MapException(ex, AuthErrorHandler.ContextGoogleLogin);
                AuthErrorHandler.LogError(AuthErrorHandler.ContextGoogleLogin, mapped, exception: ex);
                onError?.Invoke(mapped);
            }
        }

        private void HandlePlayFabLoginSuccess(
            LoginResult result,
            string resolvedUsername,
            AuthMethod method,
            string contextTag,
            Action<AuthResult> onSuccess,
            Action<AuthErrorInfo> onError)
        {
            try
            {
                if (result == null || string.IsNullOrEmpty(result.PlayFabId) || string.IsNullOrEmpty(result.SessionTicket))
                {
                    var nullErr = AuthErrorHandler.CreateSystemError(
                        "Sign-in could not be completed due to missing session information. Please try again.",
                        $"{contextTag} LoginResult missing PlayFabId or SessionTicket.");
                    AuthErrorHandler.LogError(contextTag, nullErr);
                    onError?.Invoke(nullErr);
                    return;
                }

                Debug.Log($"{contextTag} Đăng nhập PlayFab thành công. PlayFabId={result.PlayFabId}, NewlyCreated={result.NewlyCreated}");

                AuthSession.Set(result.PlayFabId, resolvedUsername, result.SessionTicket, isNewUser: result.NewlyCreated);

                if (!DataPersistenceManager.HasInstance)
                {
                    AuthSession.Clear();
                    var dpErr = AuthErrorHandler.CreateSystemError(
                        "Save system is not ready. Please restart the game.",
                        $"{contextTag} DataPersistenceManager.Instance is null.");
                    AuthErrorHandler.LogError(contextTag, dpErr);
                    onError?.Invoke(dpErr);
                    return;
                }

                DataPersistenceManager.Instance.SetCurrentPlayer(result.PlayFabId, resolvedUsername);
                DataPersistenceManager.Instance.LoadCloudSaves(success =>
                {
                    if (!success)
                    {
                        AuthSession.Clear();
                        var syncErr = AuthErrorHandler.CreateCloudSyncError();
                        AuthErrorHandler.LogError(contextTag, syncErr);
                        onError?.Invoke(syncErr);
                        return;
                    }

                    Debug.Log($"{contextTag} Đồng bộ Cloud Save hoàn tất cho PlayFabId={result.PlayFabId}.");

                    // Tài khoản vừa tạo mới (ví dụ Google NewlyCreated) -> server xác minh tuổi tài khoản & cấp 50 Coins 1 lần duy nhất.
                    // Tài khoản đã tồn tại -> chỉ đồng bộ trạng thái HasClaimedInitialCoins + số dư CN từ PlayFab (không cấp lại).
                    if (result.NewlyCreated)
                    {
                        Debug.Log($"{contextTag} Account Created (NewlyCreated=true). Requesting server-verified Initial Coin Reward...");
                        CoinRewardManager.GetOrCreate().ClaimRegisterWelcomeReward(showPopup: true);
                    }
                    else
                    {
                        CoinRewardManager.GetOrCreate().SyncOnboardingStatusFromPlayFab();
                    }

                    onSuccess?.Invoke(new AuthResult
                    {
                        PlayerId = result.PlayFabId,
                        Username = resolvedUsername,
                        SessionToken = result.SessionTicket,
                        Method = method,
                        IsNewUser = result.NewlyCreated,
                        HasClaimedInitialCoins = AuthSession.HasClaimedInitialCoins
                    });
                });
            }
            catch (Exception ex)
            {
                var mapped = AuthErrorHandler.MapException(ex, contextTag);
                AuthErrorHandler.LogError(contextTag, mapped, exception: ex);
                onError?.Invoke(mapped);
            }
        }

        private static string ResolveDisplayName(LoginResult result, string fallbackPrefix)
        {
            var accountInfo = result?.InfoResultPayload?.AccountInfo;
            string displayName = accountInfo?.TitleInfo?.DisplayName;
            if (!string.IsNullOrWhiteSpace(displayName))
                return displayName;

            string username = accountInfo?.Username;
            if (!string.IsNullOrWhiteSpace(username))
                return username;

            string shortId = !string.IsNullOrEmpty(result?.PlayFabId) && result.PlayFabId.Length >= 6
                ? result.PlayFabId.Substring(0, 6)
                : (result?.PlayFabId ?? "User");

            return $"{fallbackPrefix}_{shortId}";
        }

        private static void EnsureDisplayNameIfMissing(LoginResult result, string displayName)
        {
            string existing = result?.InfoResultPayload?.AccountInfo?.TitleInfo?.DisplayName;
            if (!string.IsNullOrWhiteSpace(existing) || string.IsNullOrWhiteSpace(displayName))
                return;

            // PlayFab yêu cầu DisplayName từ 3-25 ký tự
            string sanitized = displayName.Trim();
            if (sanitized.Length < 3) sanitized = $"Player_{sanitized}";
            if (sanitized.Length > 25) sanitized = sanitized.Substring(0, 25);

            PlayFabClientAPI.UpdateUserTitleDisplayName(
                new UpdateUserTitleDisplayNameRequest { DisplayName = sanitized },
                _ => Debug.Log($"{AuthErrorHandler.ContextGoogleLogin} Đã đồng bộ DisplayName lên PlayFab."),
                err => Debug.LogWarning($"{AuthErrorHandler.ContextGoogleLogin} Không thể cập nhật DisplayName tự động: {err?.Error}"));
        }

        public void Logout()
        {
            // AuthManager sẽ xóa AuthSession và gọi SignOut của Google provider nếu có.
        }
    }
}
