using System;

namespace HarvestGrid.Managers.Auth
{
    public class AuthResult
    {
        public string PlayerId { get; set; }
        public string Username { get; set; }
        public string SessionToken { get; set; }
        public AuthMethod Method { get; set; } = AuthMethod.UsernamePassword;
        public bool IsNewUser { get; set; }
        public bool HasClaimedInitialCoins { get; set; }
    }

    public interface IAuthService
    {
        void Login(string username, string password, Action<AuthResult> onSuccess, Action<string> onError);
        void Login(string username, string password, Action<AuthResult> onSuccess, Action<AuthErrorInfo> onError);

        void Register(string username, string password, Action<AuthResult> onSuccess, Action<string> onError);
        void Register(string username, string password, Action<AuthResult> onSuccess, Action<AuthErrorInfo> onError);

        void LoginWithGoogle(
            IGoogleAuthProvider googleProvider,
            Action<AuthResult> onSuccess,
            Action<AuthErrorInfo> onError,
            Action onGoogleAuthCompleted = null);
        void LinkGoogleAccount(IGoogleAuthProvider googleProvider, Action onSuccess, Action<AuthErrorInfo> onError);

        void Logout();
    }
}
