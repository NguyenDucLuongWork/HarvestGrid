namespace HarvestGrid.UI
{
    public static class AuthSession
    {
        public static string UserId { get; private set; }
        public static string Username { get; private set; }
        public static string SessionToken { get; private set; }

        /// <summary>
        /// True chỉ khi tài khoản vừa được tạo mới trong phiên xác thực này (từ Register hoặc Google NewlyCreated).
        /// Không dựa vào PlayerPrefs hay dữ liệu local.
        /// </summary>
        public static bool IsNewUser { get; private set; }

        /// <summary>
        /// Trạng thái đã nhận 50 Coins khởi tạo hay chưa, được đồng bộ trực tiếp từ PlayFab Server.
        /// </summary>
        public static bool HasClaimedInitialCoins { get; private set; }

        public static bool IsAuthenticated =>
            !string.IsNullOrEmpty(UserId) &&
            !string.IsNullOrEmpty(SessionToken);

        public static void Set(string userId, string username, string sessionToken, bool isNewUser = false)
        {
            UserId = userId;
            Username = username;
            SessionToken = sessionToken;
            IsNewUser = isNewUser;
        }

        public static void SetOnboardingFlags(bool isNewUser, bool hasClaimedInitialCoins)
        {
            IsNewUser = isNewUser;
            HasClaimedInitialCoins = hasClaimedInitialCoins;
        }

        public static void Clear()
        {
            UserId = null;
            Username = null;
            SessionToken = null;
            IsNewUser = false;
            HasClaimedInitialCoins = false;
        }
    }
}
