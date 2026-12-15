using System;
using PlayFab;
using UnityEngine;
using HarvestGrid.UI.Common;

namespace HarvestGrid.Managers.Auth
{
    /// <summary>
    /// Chuẩn hóa lỗi xác thực (PlayFab, Google OAuth, Exception) thành thông báo thân thiện
    /// cho người chơi và ghi log có ngữ cảnh an toàn cho Developer.
    /// </summary>
    public static class AuthErrorHandler
    {
        public const string ContextAuthManager = "[AuthManager]";
        public const string ContextLogin = "[Login]";
        public const string ContextRegister = "[Register]";
        public const string ContextGoogleLogin = "[GoogleLogin]";

        public static string GetContextTag(AuthMethod method)
        {
            return method switch
            {
                AuthMethod.Register => ContextRegister,
                AuthMethod.Google => ContextGoogleLogin,
                AuthMethod.Guest => ContextAuthManager,
                _ => ContextLogin
            };
        }

        public static string GetAlertTitle(AuthErrorInfo errorInfo, AuthMethod method = AuthMethod.UsernamePassword)
        {
            if (errorInfo == null)
            {
                return method switch
                {
                    AuthMethod.Register => "Registration Failed",
                    AuthMethod.Google => "Google Sign-In Failed",
                    _ => "Sign-In Failed"
                };
            }

            return errorInfo.ErrorType switch
            {
                AuthErrorType.GoogleCancelled => "Sign-In Cancelled",
                AuthErrorType.Validation => "Invalid Input",
                AuthErrorType.NetworkError or AuthErrorType.Timeout => "Connection Error",
                AuthErrorType.CloudSyncFailed => "Cloud Sync Error",
                AuthErrorType.GoogleAccountError or AuthErrorType.GoogleSdkNotConfigured => "Google Sign-In Failed",
                AuthErrorType.AccountLinkError => "Account Link Failed",
                _ => method switch
                {
                    AuthMethod.Register => "Registration Failed",
                    AuthMethod.Google => "Google Sign-In Failed",
                    _ => "Sign-In Failed"
                }
            };
        }

        public static AlertType GetAlertType(AuthErrorInfo errorInfo)
        {
            if (errorInfo == null)
                return AlertType.Error;

            return errorInfo.ErrorType switch
            {
                AuthErrorType.GoogleCancelled => AlertType.Info,
                AuthErrorType.Validation => AlertType.Warning,
                _ => AlertType.Error
            };
        }

        public static AuthErrorInfo MapPlayFabError(PlayFabError error, AuthMethod method = AuthMethod.UsernamePassword)
        {
            if (error == null)
            {
                return CreateError(
                    AuthErrorType.Unknown,
                    "Something went wrong. Please try again later.",
                    "PlayFabError is null.",
                    isRecoverable: false
                );
            }

            // Check HTTP Timeout first
            if (error.HttpCode == 408 || error.HttpCode == 504)
            {
                return CreateError(
                    AuthErrorType.Timeout,
                    "The server took too long to respond. Please try again.",
                    $"HTTP {error.HttpCode} Timeout on {error.ApiEndpoint}"
                );
            }

            // Check HTTP connection error
            if (error.HttpCode == 0 && error.Error == PlayFabErrorCode.ConnectionError)
            {
                return CreateError(
                    AuthErrorType.NetworkError,
                    "Unable to connect to the server. Please check your Internet connection.",
                    $"ConnectionError on {error.ApiEndpoint}"
                );
            }

            // Check ErrorDetails for InvalidParams
            if (error.Error == PlayFabErrorCode.InvalidParams && error.ErrorDetails != null)
            {
                foreach (var kvp in error.ErrorDetails)
                {
                    if (string.Equals(kvp.Key, "Password", StringComparison.OrdinalIgnoreCase))
                    {
                        return CreateError(
                            AuthErrorType.InvalidPassword,
                            "Password must be between 6 and 100 characters.",
                            $"InvalidParams: Password validation failed on {error.ApiEndpoint}"
                        );
                    }

                    if (string.Equals(kvp.Key, "Username", StringComparison.OrdinalIgnoreCase))
                    {
                        return CreateError(
                            AuthErrorType.InvalidUsername,
                            "Username must be 3-20 characters and contain only letters, numbers, and underscores.",
                            $"InvalidParams: Username validation failed on {error.ApiEndpoint}"
                        );
                    }

                    if (string.Equals(kvp.Key, "Email", StringComparison.OrdinalIgnoreCase))
                    {
                        return CreateError(
                            AuthErrorType.InvalidEmail,
                            "Please enter a valid email address.",
                            $"InvalidParams: Email validation failed on {error.ApiEndpoint}"
                        );
                    }
                }
            }

            string devSummary = $"Endpoint={error.ApiEndpoint}, ErrorCode={error.Error}, HttpCode={error.HttpCode}";

            return error.Error switch
            {
                PlayFabErrorCode.AccountNotFound => CreateError(
                    AuthErrorType.UserNotFound,
                    "Account not found. Please check your username and try again.",
                    devSummary
                ),

                PlayFabErrorCode.InvalidUsernameOrPassword or
                PlayFabErrorCode.InvalidEmailOrPassword => CreateError(
                    AuthErrorType.InvalidCredentials,
                    method == AuthMethod.Register
                        ? "Invalid account details. Please check your input and try again."
                        : "Incorrect username or password. Please try again.",
                    devSummary
                ),

                PlayFabErrorCode.UsernameNotAvailable or
                PlayFabErrorCode.DuplicateUsername => CreateError(
                    AuthErrorType.UsernameTaken,
                    "Username is already taken. Please choose another one.",
                    devSummary
                ),

                PlayFabErrorCode.EmailAddressNotAvailable => CreateError(
                    AuthErrorType.EmailTaken,
                    "This email address is already in use.",
                    devSummary
                ),

                PlayFabErrorCode.InvalidUsername => CreateError(
                    AuthErrorType.InvalidUsername,
                    "Username must be 3-20 characters and contain only letters, numbers, and underscores.",
                    devSummary
                ),

                PlayFabErrorCode.InvalidPassword => CreateError(
                    AuthErrorType.InvalidPassword,
                    "Password must be between 6 and 100 characters.",
                    devSummary
                ),

                PlayFabErrorCode.InvalidEmailAddress => CreateError(
                    AuthErrorType.InvalidEmail,
                    "Please enter a valid email address.",
                    devSummary
                ),

                PlayFabErrorCode.AccountBanned or
                PlayFabErrorCode.AccountLinkedToABannedPlayer => CreateError(
                    AuthErrorType.AccountBanned,
                    "This account has been suspended. Please contact support.",
                    devSummary,
                    isRecoverable: false
                ),

                PlayFabErrorCode.ConnectionError => CreateError(
                    AuthErrorType.NetworkError,
                    "Unable to connect to the server. Please check your Internet connection.",
                    devSummary
                ),

                PlayFabErrorCode.ExperimentationClientTimeout or
                PlayFabErrorCode.TradeWaitForStatusTimeout => CreateError(
                    AuthErrorType.Timeout,
                    "The server took too long to respond. Please try again.",
                    devSummary
                ),

                PlayFabErrorCode.ServiceUnavailable or
                PlayFabErrorCode.DownstreamServiceUnavailable => CreateError(
                    AuthErrorType.ServiceUnavailable,
                    "Authentication is temporarily unavailable. Please try again later.",
                    devSummary,
                    isRecoverable: false
                ),

                PlayFabErrorCode.APIClientRequestRateLimitExceeded or
                PlayFabErrorCode.APIRequestLimitExceeded or
                PlayFabErrorCode.FailedLoginAttemptRateLimitExceeded or
                PlayFabErrorCode.OverLimit => CreateError(
                    AuthErrorType.RateLimited,
                    "Too many attempts. Please wait a few seconds and try again.",
                    devSummary
                ),

                PlayFabErrorCode.InvalidSessionTicket or
                PlayFabErrorCode.InvalidTicket or
                PlayFabErrorCode.RegistrationSessionNotFound => CreateError(
                    AuthErrorType.SessionExpired,
                    "Your session has expired. Please sign in again.",
                    devSummary
                ),

                PlayFabErrorCode.InvalidGoogleToken or
                PlayFabErrorCode.InvalidGooglePlayGamesServerAuthCode or
                PlayFabErrorCode.GoogleServiceAccountFailedAuth => CreateError(
                    AuthErrorType.GoogleAccountError,
                    "Unable to verify your Google account. Please try again.",
                    devSummary
                ),

                PlayFabErrorCode.MissingTitleGoogleProperties or
                PlayFabErrorCode.GoogleAPIServiceUnavailable or
                PlayFabErrorCode.GoogleAPIServiceUnknownError => CreateError(
                    AuthErrorType.PlayFabAuthError,
                    "Google Sign-In is temporarily unavailable. Please try again later or sign in with your username.",
                    devSummary,
                    isRecoverable: false
                ),

                PlayFabErrorCode.AccountAlreadyLinked or
                PlayFabErrorCode.LinkedAccountAlreadyClaimed or
                PlayFabErrorCode.AccountNotLinked or
                PlayFabErrorCode.IdentifierAlreadyClaimed or
                PlayFabErrorCode.IdentifierNotLinked => CreateError(
                    AuthErrorType.AccountLinkError,
                    "Unable to link this account. Please try again or use your previously linked sign-in method.",
                    devSummary
                ),

                PlayFabErrorCode.InvalidTitleId or
                PlayFabErrorCode.InvalidTitleForDeveloper or
                PlayFabErrorCode.TitleNotActivated => CreateError(
                    AuthErrorType.PlayFabAuthError,
                    "Authentication is temporarily unavailable. Please try again later.",
                    devSummary,
                    isRecoverable: false
                ),

                PlayFabErrorCode.ProfaneDisplayName => CreateError(
                    AuthErrorType.InvalidUsername,
                    "This username contains restricted words. Please choose another one.",
                    devSummary
                ),

                _ => CreateError(
                    method == AuthMethod.Google ? AuthErrorType.PlayFabAuthError : AuthErrorType.Unknown,
                    method == AuthMethod.Google
                        ? "Google Sign-In is temporarily unavailable. Please try again later."
                        : "Something went wrong. Please try again later.",
                    devSummary,
                    isRecoverable: false
                )
            };
        }

        public static AuthErrorInfo MapException(Exception ex, string contextTag)
        {
            if (ex == null)
            {
                return CreateError(
                    AuthErrorType.Unknown,
                    "Something went wrong. Please try again later.",
                    $"{contextTag} Unknown null exception.",
                    isRecoverable: false
                );
            }

            if (ex is TimeoutException)
            {
                return CreateError(
                    AuthErrorType.Timeout,
                    "The server took too long to respond. Please try again.",
                    $"{contextTag} TimeoutException: {ex.Message}"
                );
            }

            if (ex is NullReferenceException)
            {
                return CreateError(
                    AuthErrorType.NullReference,
                    "Authentication service is not ready. Please try again later.",
                    $"{contextTag} NullReferenceException: {ex.Message}",
                    isRecoverable: false
                );
            }

            return CreateError(
                AuthErrorType.Unknown,
                "Something went wrong. Please try again later.",
                $"{contextTag} Exception ({ex.GetType().Name}): {ex.Message}",
                isRecoverable: false
            );
        }

        public static AuthErrorInfo CreateValidationError(string friendlyMessage, string devDetail = null)
        {
            return CreateError(
                AuthErrorType.Validation,
                friendlyMessage,
                devDetail ?? friendlyMessage,
                isRecoverable: true
            );
        }

        public static AuthErrorInfo CreateCloudSyncError()
        {
            return CreateError(
                AuthErrorType.CloudSyncFailed,
                "Signed in successfully, but failed to load your cloud save. Please check your connection and try again.",
                "LoadCloudSaves returned false.",
                isRecoverable: true
            );
        }

        public static AuthErrorInfo CreateGoogleCancelledError()
        {
            return CreateError(
                AuthErrorType.GoogleCancelled,
                "Google Sign-In was cancelled.",
                "Google Sign-In flow cancelled by user.",
                isRecoverable: true
            );
        }

        public static AuthErrorInfo CreateGoogleAccountError(string devDetail)
        {
            return CreateError(
                AuthErrorType.GoogleAccountError,
                "Unable to verify your Google account. Please try again.",
                devDetail,
                isRecoverable: true
            );
        }

        public static AuthErrorInfo CreateGoogleSdkNotConfiguredError()
        {
            return CreateError(
                AuthErrorType.GoogleSdkNotConfigured,
                "Google Sign-In is not configured on this build. Please sign in with your username or try again later.",
                "IGoogleAuthProvider is null or Web OAuth Client ID is not configured.",
                isRecoverable: false
            );
        }

        public static AuthErrorInfo CreateGoogleEditorNotSupportedError()
        {
            return CreateError(
                AuthErrorType.GoogleSdkNotConfigured,
                "Google Sign-In is only available on Android devices or emulators. Please use username sign-in inside Unity Editor.",
                "Native Android Google AuthorizationClient cannot execute inside Unity Editor.",
                isRecoverable: true
            );
        }

        public static AuthErrorInfo MapGoogleAndroidError(int statusCode, string detail)
        {
            string safeDetail = string.IsNullOrWhiteSpace(detail) ? "No detail" : detail;

            switch (statusCode)
            {
                case 16:    // CommonStatusCodes.CANCELED
                case 12501: // SIGN_IN_CANCELLED
                    return CreateGoogleCancelledError();

                case 7: // CommonStatusCodes.NETWORK_ERROR
                    return CreateError(
                        AuthErrorType.NetworkError,
                        "Unable to connect to Google services. Please check your Internet connection.",
                        $"Google Android Auth NETWORK_ERROR (StatusCode={statusCode}): {safeDetail}",
                        isRecoverable: true
                    );

                case 15: // CommonStatusCodes.TIMEOUT
                    return CreateError(
                        AuthErrorType.Timeout,
                        "Google authentication timed out. Please try again.",
                        $"Google Android Auth TIMEOUT (StatusCode={statusCode}): {safeDetail}",
                        isRecoverable: true
                    );

                case 10: // CommonStatusCodes.DEVELOPER_ERROR
                    return CreateError(
                        AuthErrorType.GoogleSdkNotConfigured,
                        "Google Sign-In configuration mismatch on this build. Please try again later or use username sign-in.",
                        $"Google Android Auth DEVELOPER_ERROR (StatusCode=10). Check Android OAuth Client SHA-1, Package Name, and Web Client ID. Detail={safeDetail}",
                        isRecoverable: false
                    );

                case 1: // SERVICE_MISSING
                case 2: // SERVICE_VERSION_UPDATE_REQUIRED
                case 3: // SERVICE_DISABLED
                    return CreateError(
                        AuthErrorType.GoogleAccountError,
                        "Google Play Services is required or needs an update on this device.",
                        $"Google Play Services unavailable (StatusCode={statusCode}): {safeDetail}",
                        isRecoverable: false
                    );

                case -1002: // GoogleAuthBridge.ERROR_ALREADY_IN_PROGRESS
                    return CreateValidationError(
                        "Google Sign-In is already in progress. Please wait.",
                        $"GoogleAuthBridge already in progress: {safeDetail}"
                    );

                default:
                    return CreateError(
                        AuthErrorType.GoogleAccountError,
                        "Unable to verify your Google account. Please try again.",
                        $"Google Android Auth failed (StatusCode={statusCode}): {safeDetail}",
                        isRecoverable: true
                    );
            }
        }

        public static AuthErrorInfo CreateSystemError(string friendlyMessage, string devDetail)
        {
            return CreateError(
                AuthErrorType.NullReference,
                friendlyMessage,
                devDetail,
                isRecoverable: false
            );
        }

        public static void LogError(
            string contextTag,
            AuthErrorInfo errorInfo,
            PlayFabError playFabError = null,
            Exception exception = null)
        {
            string tag = string.IsNullOrWhiteSpace(contextTag) ? ContextAuthManager : contextTag;

            if (exception != null)
            {
                Debug.LogError($"{tag} Exception trong quá trình xác thực: {errorInfo?.DeveloperMessage}");
                Debug.LogException(exception);
                return;
            }

            if (errorInfo == null)
            {
                Debug.LogError($"{tag} Lỗi xác thực không xác định.");
                return;
            }

            if (errorInfo.IsRecoverable)
            {
                if (playFabError != null)
                {
                    Debug.LogWarning($"{tag} {errorInfo.ErrorType}: {errorInfo.DeveloperMessage} | Endpoint={playFabError.ApiEndpoint}, Code={playFabError.Error}");
                }
                else
                {
                    Debug.LogWarning($"{tag} {errorInfo.ErrorType}: {errorInfo.DeveloperMessage}");
                }
            }
            else
            {
                if (playFabError != null)
                {
                    Debug.LogError($"{tag} {errorInfo.ErrorType}: {errorInfo.DeveloperMessage} | Report={playFabError.GenerateErrorReport()}");
                }
                else
                {
                    Debug.LogError($"{tag} {errorInfo.ErrorType}: {errorInfo.DeveloperMessage}");
                }
            }
        }

        private static AuthErrorInfo CreateError(
            AuthErrorType errorType,
            string friendlyMessage,
            string developerMessage,
            bool isRecoverable = true)
        {
            return new AuthErrorInfo
            {
                ErrorType = errorType,
                FriendlyMessage = friendlyMessage,
                DeveloperMessage = developerMessage,
                IsRecoverable = isRecoverable
            };
        }
    }
}

