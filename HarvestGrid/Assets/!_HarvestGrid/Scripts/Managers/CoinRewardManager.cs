using System;
using System.Collections.Generic;
using HarvestGrid.UI;
using HarvestGrid.UI.Common;
using LgTyLib.Core;
using PlayFab;
using PlayFab.ClientModels;
using PlayFab.Json;
using UnityEngine;

namespace HarvestGrid.Managers
{
    public enum CoinRewardType
    {
        RegisterWelcome,
        LevelCompletion,
        LeaderboardTop50
    }

    [Serializable]
    public class CoinRewardResult
    {
        public bool Success;
        public bool Granted;
        public bool AlreadyClaimed;
        public bool Eligible;
        public bool IsNewUser;
        public bool HasClaimedInitialCoins;
        public CoinRewardType RewardType;
        public int RewardAmount;
        public int NewBalance;
        public int Rank;
        public string RewardId;
        public string Message;
    }

    /// <summary>
    /// Điều phối nhận thưởng Coins server-authoritative qua PlayFab CloudScript
    /// và đồng bộ số dư PlayFab Virtual Currency ("CN") về UserManager / UIMetricsPanel.
    /// KHÔNG tự cộng Coins giả lập ở client khi server chưa xác nhận.
    /// </summary>
    public class CoinRewardManager : BaseSingleton<CoinRewardManager>
    {
        public const string CoinCurrencyCode = "CN";
        public const int RegisterWelcomeCoins = 50;
        public const int LevelCompletionCoins = 10;

        private const string FnGetOnboardingStatus = "getOnboardingStatus";
        private const string FnClaimRegister = "claimRegisterReward";
        private const string FnClaimLevelCompletion = "claimLevelCompletionReward";
        private const string FnClaimLeaderboardTop50 = "claimLeaderboardTop50Reward";

        private readonly HashSet<string> inFlightRewardKeys = new HashSet<string>();
        private readonly HashSet<string> completedRewardKeys = new HashSet<string>();

        public static CoinRewardManager GetOrCreate()
        {
            if (HasInstance) return Instance;
            var go = new GameObject("CoinRewardManager");
            return go.AddComponent<CoinRewardManager>();
        }

        protected override void Awake()
        {
            base.Awake();
            if (Instance == this && transform.parent == null)
            {
                DontDestroyOnLoad(gameObject);
            }
        }

        public bool IsPlayFabAuthenticated =>
            PlayFabClientAPI.IsClientLoggedIn() &&
            AuthSession.IsAuthenticated &&
            !string.IsNullOrEmpty(AuthSession.UserId);

        /// <summary>
        /// Công thức xác định thưởng Top 50 theo đúng quy định (dùng để hiển thị UI;
        /// server CloudScript vẫn tự tính lại từ PlayFab Leaderboard thật).
        /// </summary>
        public static int CalculateTop50Reward(int rank)
        {
            if (rank >= 1 && rank <= 10)
                return 20;
            if (rank >= 11 && rank <= 30)
                return 15;
            if (rank >= 31 && rank <= 50)
                return 10;
            return 0;
        }

        public void ClearSessionGuards()
        {
            inFlightRewardKeys.Clear();
            completedRewardKeys.Clear();
        }

        /// <summary>
        /// Đồng bộ trạng thái IsNewUser / HasClaimedInitialCoins và số dư CN chính thức từ PlayFab Server
        /// (dùng khi người chơi đã tồn tại đăng nhập trên bất kỳ thiết bị nào).
        /// </summary>
        public void SyncOnboardingStatusFromPlayFab(Action<bool, bool, int> onComplete = null)
        {
            if (!IsPlayFabAuthenticated)
            {
                onComplete?.Invoke(false, false, UserManager.HasInstance ? UserManager.Instance.CurrentCoins : 0);
                return;
            }

            PlayFabClientAPI.ExecuteCloudScript(
                new ExecuteCloudScriptRequest
                {
                    FunctionName = FnGetOnboardingStatus
                },
                result =>
                {
                    if (result.Error != null)
                    {
                        Debug.LogWarning($"[CoinRewardManager] getOnboardingStatus CloudScript error: {result.Error.Error}. Falling back to GetUserInventory.");
                        RefreshBalanceFromPlayFab((ok, bal) => onComplete?.Invoke(false, false, bal));
                        return;
                    }

                    bool isNewUser = false;
                    bool hasClaimed = false;
                    int balance = -1;

                    if (result.FunctionResult is JsonObject json)
                    {
                        if (json.TryGetValue("isNewUser", out object nu) && nu is bool b1) isNewUser = b1;
                        if (json.TryGetValue("hasClaimedInitialCoins", out object hc) && hc is bool b2) hasClaimed = b2;
                        if (json.TryGetValue("newBalance", out object nb)) balance = Convert.ToInt32(nb);
                    }

                    AuthSession.SetOnboardingFlags(isNewUser, hasClaimed);
                    if (balance >= 0)
                        ApplyAuthoritativeBalance(balance);

                    Debug.Log($"[CoinRewardManager] New User Status: IsNewUser={isNewUser}, HasClaimedInitialCoins={hasClaimed}, Balance={balance} {CoinCurrencyCode}");
                    onComplete?.Invoke(isNewUser, hasClaimed, balance >= 0 ? balance : (UserManager.HasInstance ? UserManager.Instance.CurrentCoins : 0));
                },
                error =>
                {
                    Debug.LogWarning($"[CoinRewardManager] getOnboardingStatus failed: {error?.Error}. Falling back to GetUserInventory.");
                    RefreshBalanceFromPlayFab((ok, bal) => onComplete?.Invoke(false, false, bal));
                });
        }

        /// <summary>
        /// Đọc số dư Virtual Currency "CN" chính thức từ PlayFab và đồng bộ về UserManager / HUD.
        /// Không ghi đè số dư PlayFab bằng dữ liệu local cũ.
        /// </summary>
        public void RefreshBalanceFromPlayFab(Action<bool, int> onComplete = null)
        {
            if (!IsPlayFabAuthenticated)
            {
                onComplete?.Invoke(false, UserManager.HasInstance ? UserManager.Instance.CurrentCoins : 0);
                return;
            }

            PlayFabClientAPI.GetUserInventory(
                new GetUserInventoryRequest(),
                result =>
                {
                    int balance = 0;
                    if (result?.VirtualCurrency != null &&
                        result.VirtualCurrency.TryGetValue(CoinCurrencyCode, out int pfCoins))
                    {
                        balance = pfCoins;
                    }

                    ApplyAuthoritativeBalance(balance);
                    Debug.Log($"[CoinRewardManager] Synced authoritative PlayFab balance: {balance} {CoinCurrencyCode}.");
                    onComplete?.Invoke(true, balance);
                },
                error =>
                {
                    Debug.LogWarning($"[CoinRewardManager] GetUserInventory failed: {error?.Error} - {error?.ErrorMessage}");
                    onComplete?.Invoke(false, UserManager.HasInstance ? UserManager.Instance.CurrentCoins : 0);
                });
        }

        /// <summary>
        /// 1. Thưởng 50 Coins lần đầu khi đăng ký tài khoản PlayFab thành công.
        /// </summary>
        public void ClaimRegisterWelcomeReward(Action<CoinRewardResult> onComplete = null, bool showPopup = false)
        {
            string guardKey = $"register:{AuthSession.UserId}";
            if (!TryBeginReward(guardKey, CoinRewardType.RegisterWelcome, onComplete))
                return;

            ExecuteRewardCloudScript(
                guardKey,
                CoinRewardType.RegisterWelcome,
                FnClaimRegister,
                null,
                showPopup,
                onComplete);
        }

        /// <summary>
        /// 2. Thưởng 10 Coins khi hoàn thành hợp lệ một Level với completionId duy nhất.
        /// </summary>
        public void ClaimLevelCompletionReward(
            int levelId,
            string completionId,
            Action<CoinRewardResult> onComplete = null,
            bool showPopup = true)
        {
            if (levelId < 0 || string.IsNullOrWhiteSpace(completionId))
            {
                onComplete?.Invoke(new CoinRewardResult
                {
                    Success = false,
                    RewardType = CoinRewardType.LevelCompletion,
                    Message = "Invalid level completion identifier."
                });
                return;
            }

            string guardKey = $"level:{levelId}:{completionId}";
            if (!TryBeginReward(guardKey, CoinRewardType.LevelCompletion, onComplete))
                return;

            var parameters = new Dictionary<string, object>
            {
                { "levelId", levelId },
                { "completionId", completionId }
            };

            ExecuteRewardCloudScript(
                guardKey,
                CoinRewardType.LevelCompletion,
                FnClaimLevelCompletion,
                parameters,
                showPopup,
                onComplete);
        }

        /// <summary>
        /// 3. Nhận thưởng Top 50 cho một Level. Server CloudScript tự kiểm tra thứ hạng thật trên PlayFab.
        /// </summary>
        public void ClaimLeaderboardTop50Reward(
            int levelId,
            Action<CoinRewardResult> onComplete = null,
            bool showPopup = true)
        {
            if (levelId < 0)
            {
                onComplete?.Invoke(new CoinRewardResult
                {
                    Success = false,
                    RewardType = CoinRewardType.LeaderboardTop50,
                    Message = "Invalid level ID."
                });
                return;
            }

            string guardKey = $"lb_inflight:{levelId}";
            if (inFlightRewardKeys.Contains(guardKey))
            {
                return;
            }

            if (!IsPlayFabAuthenticated)
            {
                var unauth = new CoinRewardResult
                {
                    Success = false,
                    RewardType = CoinRewardType.LeaderboardTop50,
                    Message = "Please sign in with PlayFab to claim leaderboard rewards."
                };
                if (showPopup)
                    AlertManager.ShowWarning("Sign-In Required", unauth.Message);
                onComplete?.Invoke(unauth);
                return;
            }

            inFlightRewardKeys.Add(guardKey);

            var parameters = new Dictionary<string, object>
            {
                { "levelId", levelId }
            };

            ExecuteRewardCloudScript(
                guardKey,
                CoinRewardType.LeaderboardTop50,
                FnClaimLeaderboardTop50,
                parameters,
                showPopup,
                onComplete,
                markCompletedKeyPermanently: false);
        }

        private bool TryBeginReward(
            string guardKey,
            CoinRewardType rewardType,
            Action<CoinRewardResult> onComplete)
        {
            if (inFlightRewardKeys.Contains(guardKey) || completedRewardKeys.Contains(guardKey))
            {
                onComplete?.Invoke(new CoinRewardResult
                {
                    Success = true,
                    Granted = false,
                    AlreadyClaimed = true,
                    RewardType = rewardType,
                    Message = "Reward request already processed."
                });
                return false;
            }

            if (!IsPlayFabAuthenticated)
            {
                Debug.LogWarning($"[CoinRewardManager] Skipped {rewardType}: player is not authenticated with PlayFab.");
                onComplete?.Invoke(new CoinRewardResult
                {
                    Success = false,
                    Granted = false,
                    RewardType = rewardType,
                    Message = "PlayFab authentication is required to grant coin rewards."
                });
                return false;
            }

            inFlightRewardKeys.Add(guardKey);
            return true;
        }

        private void ExecuteRewardCloudScript(
            string guardKey,
            CoinRewardType rewardType,
            string functionName,
            object functionParameter,
            bool showPopup,
            Action<CoinRewardResult> onComplete,
            bool markCompletedKeyPermanently = true)
        {
            var request = new ExecuteCloudScriptRequest
            {
                FunctionName = functionName,
                FunctionParameter = functionParameter,
                GeneratePlayStreamEvent = true
            };

            Debug.Log($"[CoinRewardManager] Calling CloudScript '{functionName}' for {rewardType}...");

            PlayFabClientAPI.ExecuteCloudScript(
                request,
                result =>
                {
                    inFlightRewardKeys.Remove(guardKey);

                    if (result.Error != null)
                    {
                        Debug.LogError($"[CoinRewardManager] Initial Reward Failed / CloudScript '{functionName}' runtime error: {result.Error.Error} - {result.Error.Message}");
                        var scriptErr = new CoinRewardResult
                        {
                            Success = false,
                            Granted = false,
                            RewardType = rewardType,
                            Message = "Reward server is not configured yet. Please deploy HarvestGridRewards.js to PlayFab CloudScript."
                        };
                        if (showPopup)
                            AlertManager.ShowError("Reward Failed", scriptErr.Message);
                        onComplete?.Invoke(scriptErr);
                        return;
                    }

                    CoinRewardResult parsed = ParseCloudScriptResult(result.FunctionResult, rewardType);

                    if (rewardType == CoinRewardType.RegisterWelcome)
                    {
                        AuthSession.SetOnboardingFlags(parsed.IsNewUser, parsed.HasClaimedInitialCoins);
                        Debug.Log($"[CoinRewardManager] New User Status: IsNewUser={parsed.IsNewUser}, HasClaimedInitialCoins={parsed.HasClaimedInitialCoins}");
                        Debug.Log($"[CoinRewardManager] Initial Reward Eligibility: Eligible={parsed.Eligible}, AlreadyClaimed={parsed.AlreadyClaimed}");
                    }

                    if (parsed.Success && markCompletedKeyPermanently)
                    {
                        completedRewardKeys.Add(guardKey);
                    }

                    if (parsed.Success && parsed.NewBalance >= 0)
                    {
                        ApplyAuthoritativeBalance(parsed.NewBalance);
                    }
                    else if (parsed.Granted)
                    {
                        RefreshBalanceFromPlayFab();
                    }

                    if (parsed.Granted && parsed.RewardAmount > 0)
                    {
                        string prefix = rewardType == CoinRewardType.RegisterWelcome ? "Initial Reward Granted" : $"Reward GRANTED ({rewardType})";
                        Debug.Log($"[CoinRewardManager] {prefix}: +{parsed.RewardAmount} {CoinCurrencyCode}, NewBalance={parsed.NewBalance}");
                        if (showPopup)
                        {
                            string title = GetPopupTitle(rewardType);
                            string msg = GetGrantedPopupMessage(rewardType, parsed.RewardAmount, parsed.Rank);
                            AlertManager.ShowSuccess(title, msg);
                        }
                    }
                    else if (parsed.AlreadyClaimed)
                    {
                        string prefix = rewardType == CoinRewardType.RegisterWelcome ? "Initial Reward Already Claimed" : $"Reward ALREADY CLAIMED ({rewardType})";
                        Debug.Log($"[CoinRewardManager] {prefix}: {parsed.Message}");
                        if (showPopup && rewardType == CoinRewardType.LeaderboardTop50)
                        {
                            AlertManager.ShowInfo("Already Claimed", "You have already claimed the Top 50 reward for this rank tier.");
                        }
                    }
                    else if (rewardType == CoinRewardType.RegisterWelcome && !parsed.Eligible)
                    {
                        Debug.Log($"[CoinRewardManager] Initial Reward Eligibility: Not eligible ({parsed.Message})");
                    }
                    else if (showPopup && rewardType == CoinRewardType.LeaderboardTop50)
                    {
                        AlertManager.ShowInfo("No Reward Available", parsed.Message ?? "You are not currently eligible for a Top 50 reward.");
                    }

                    onComplete?.Invoke(parsed);
                },
                error =>
                {
                    inFlightRewardKeys.Remove(guardKey);
                    string failPrefix = rewardType == CoinRewardType.RegisterWelcome ? "Initial Reward Failed" : $"CloudScript '{functionName}' API failed";
                    Debug.LogError($"[CoinRewardManager] {failPrefix}: {error?.Error} - {error?.ErrorMessage}");
                    var fail = new CoinRewardResult
                    {
                        Success = false,
                        Granted = false,
                        RewardType = rewardType,
                        Message = "Could not connect to reward server. Please try again later."
                    };
                    if (showPopup && rewardType == CoinRewardType.LeaderboardTop50)
                    {
                        AlertManager.ShowError("Reward Error", fail.Message);
                    }
                    onComplete?.Invoke(fail);
                });
        }

        private static CoinRewardResult ParseCloudScriptResult(object functionResult, CoinRewardType rewardType)
        {
            var res = new CoinRewardResult
            {
                Success = false,
                Granted = false,
                AlreadyClaimed = false,
                RewardType = rewardType,
                NewBalance = -1
            };

            if (functionResult is JsonObject json)
            {
                if (json.TryGetValue("success", out object sObj) && sObj is bool s) res.Success = s;
                if (json.TryGetValue("granted", out object gObj) && gObj is bool g) res.Granted = g;
                if (json.TryGetValue("alreadyClaimed", out object aObj) && aObj is bool a) res.AlreadyClaimed = a;
                if (json.TryGetValue("eligible", out object eObj) && eObj is bool el) res.Eligible = el;
                if (json.TryGetValue("isNewUser", out object nuObj) && nuObj is bool nu) res.IsNewUser = nu;
                if (json.TryGetValue("hasClaimedInitialCoins", out object hcObj) && hcObj is bool hc) res.HasClaimedInitialCoins = hc;
                if (json.TryGetValue("rewardAmount", out object rObj)) res.RewardAmount = Convert.ToInt32(rObj);
                if (json.TryGetValue("newBalance", out object bObj)) res.NewBalance = Convert.ToInt32(bObj);
                if (json.TryGetValue("rank", out object rkObj)) res.Rank = Convert.ToInt32(rkObj);
                if (json.TryGetValue("rewardId", out object idObj) && idObj != null) res.RewardId = idObj.ToString();
                if (json.TryGetValue("message", out object mObj) && mObj != null) res.Message = mObj.ToString();
            }

            return res;
        }

        private static void ApplyAuthoritativeBalance(int playFabBalance)
        {
            if (UserManager.HasInstance)
            {
                UserManager.Instance.SetAuthoritativeCoins(playFabBalance);
            }
        }

        private static string GetPopupTitle(CoinRewardType rewardType)
        {
            return rewardType switch
            {
                CoinRewardType.RegisterWelcome => "Welcome Bonus!",
                CoinRewardType.LevelCompletion => "Level Reward!",
                CoinRewardType.LeaderboardTop50 => "Top 50 Reward!",
                _ => "Reward Received!"
            };
        }

        private static string GetGrantedPopupMessage(CoinRewardType rewardType, int amount, int rank)
        {
            return rewardType switch
            {
                CoinRewardType.RegisterWelcome => $"Welcome to Harvest Grid! You received +{amount} Coins.",
                CoinRewardType.LevelCompletion => $"Level completed! You earned +{amount} Coins.",
                CoinRewardType.LeaderboardTop50 => $"Congratulations on Rank #{rank}! You received +{amount} Coins.",
                _ => $"You received +{amount} Coins."
            };
        }
    }
}

