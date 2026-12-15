using System;

namespace HarvestGrid.Managers.Auth
{
    /// <summary>
    /// Trạng thái luồng xác thực của UI.
    /// </summary>
    public enum AuthFlowState
    {
        Idle,
        Loading,
        GoogleAuthenticating,
        PlayFabLoggingIn,
        Success,
        Cancelled,
        Failed
    }

    /// <summary>
    /// Phương thức xác thực đang thực thi.
    /// </summary>
    public enum AuthMethod
    {
        UsernamePassword,
        Register,
        Google,
        Guest
    }

    /// <summary>
    /// Phân loại lỗi xác thực đã chuẩn hóa.
    /// </summary>
    public enum AuthErrorType
    {
        None,
        Validation,
        UserNotFound,
        InvalidCredentials,
        UsernameTaken,
        EmailTaken,
        InvalidUsername,
        InvalidPassword,
        InvalidEmail,
        AccountBanned,
        NetworkError,
        Timeout,
        ServiceUnavailable,
        RateLimited,
        SessionExpired,
        CloudSyncFailed,
        GoogleCancelled,
        GoogleAccountError,
        GoogleSdkNotConfigured,
        AccountLinkError,
        PlayFabAuthError,
        NullReference,
        Unknown
    }

    /// <summary>
    /// Thông tin lỗi xác thực tách biệt giữa thông báo cho người chơi và ngữ cảnh log cho Developer.
    /// </summary>
    public class AuthErrorInfo
    {
        public AuthErrorType ErrorType { get; set; }
        public string FriendlyMessage { get; set; }
        public string DeveloperMessage { get; set; }
        public bool IsCancelled => ErrorType == AuthErrorType.GoogleCancelled;
        public bool IsRecoverable { get; set; } = true;
    }

    /// <summary>
    /// Interface trừu tượng cho Google OAuth Authorization Provider (Android Identity Services AuthorizationClient).
    /// Trả về one-time ServerAuthCode để xác thực với PlayFab LoginWithGoogleAccount.
    /// </summary>
    public interface IGoogleAuthProvider
    {
        bool IsConfigured { get; }
        void SignIn(Action<string> onServerAuthCodeSuccess, Action<AuthErrorInfo> onError);
        void SignOut();
    }
}

