/**
 * Harvest Grid – PlayFab Legacy CloudScript (Server-Authoritative Coin Rewards)
 * Deploy in PlayFab Game Manager (Title 14B566) -> Automation -> Revisions (Legacy) -> Deploy Revision.
 *
 * Prerequisites in PlayFab Game Manager (Title 14B566):
 *   1. Economy (Legacy) -> Currencies -> Create Virtual Currency with Code: "CN" (Initial deposit: 0).
 *   2. Leaderboards (Legacy) -> Leaderboard_Level_{id} with Aggregation: Maximum.
 */

var COIN_CURRENCY_CODE = "CN";
var REGISTER_WELCOME_REWARD = 50;
var LEVEL_COMPLETION_REWARD = 10;
var MAX_STORED_COMPLETION_IDS = 100;
var MIN_SECONDS_BETWEEN_LEVEL_REWARDS = 5;
// Only accounts created within the last 10 minutes are eligible for automatic Initial Coin Reward.
// Prevents legacy/existing accounts from automatically receiving initial coins without controlled migration.
var NEW_USER_MAX_ACCOUNT_AGE_SECONDS = 600;

function getTop50TierReward(rank) {
    if (rank >= 1 && rank <= 10) return 20;
    if (rank >= 11 && rank <= 30) return 15;
    if (rank >= 31 && rank <= 50) return 10;
    return 0;
}

function getCurrentCoinBalance(playFabId) {
    var inv = server.GetUserInventory({ PlayFabId: playFabId });
    if (inv && inv.VirtualCurrency && typeof inv.VirtualCurrency[COIN_CURRENCY_CODE] === "number") {
        return inv.VirtualCurrency[COIN_CURRENCY_CODE];
    }
    return 0;
}

function parseJsonSafe(raw, fallback) {
    if (!raw) return fallback;
    try {
        return JSON.parse(raw);
    } catch (e) {
        return fallback;
    }
}

/**
 * 0. Read-only Onboarding Status sync across devices (for existing players logging in).
 * Returns authoritative { isNewUser, hasClaimedInitialCoins, newBalance } from PlayFab Server.
 */
handlers.getOnboardingStatus = function (args, context) {
    var key = "reward_register_v1";
    var internalData = server.GetUserInternalData({
        PlayFabId: currentPlayerId,
        Keys: [key]
    });

    var hasClaimed = !!(internalData && internalData.Data && internalData.Data[key]);
    var balance = getCurrentCoinBalance(currentPlayerId);

    return {
        success: true,
        isNewUser: false,
        hasClaimedInitialCoins: hasClaimed,
        newBalance: balance
    };
};

/**
 * 1. Register Welcome Reward: +50 Coins (strictly once per newly created PlayFab account).
 * Server-authoritative checks:
 *   (a) UserInternalData["reward_register_v1"] idempotency check (client cannot read/modify).
 *   (b) server.GetUserAccountInfo().UserInfo.Created age check (<= 10 min) so legacy/existing
 *       accounts cannot auto-claim initial coins without explicit controlled migration.
 */
handlers.claimRegisterReward = function (args, context) {
    var key = "reward_register_v1";
    var internalData = server.GetUserInternalData({
        PlayFabId: currentPlayerId,
        Keys: [key]
    });

    if (internalData && internalData.Data && internalData.Data[key]) {
        return {
            success: true,
            granted: false,
            alreadyClaimed: true,
            eligible: false,
            isNewUser: false,
            hasClaimedInitialCoins: true,
            rewardAmount: 0,
            newBalance: getCurrentCoinBalance(currentPlayerId),
            rewardId: key,
            message: "Initial coin reward was already claimed for this account."
        };
    }

    // Verify account creation timestamp directly on PlayFab Server
    var accountInfoRes = server.GetUserAccountInfo({ PlayFabId: currentPlayerId });
    var createdIso = accountInfoRes && accountInfoRes.UserInfo ? accountInfoRes.UserInfo.Created : null;
    var createdMs = createdIso ? Date.parse(createdIso) : NaN;
    var accountAgeSec = !isNaN(createdMs) ? Math.max(0, (Date.now() - createdMs) / 1000) : Number.MAX_SAFE_INTEGER;

    if (accountAgeSec > NEW_USER_MAX_ACCOUNT_AGE_SECONDS) {
        return {
            success: true,
            granted: false,
            alreadyClaimed: false,
            eligible: false,
            isNewUser: false,
            hasClaimedInitialCoins: false,
            rewardAmount: 0,
            newBalance: getCurrentCoinBalance(currentPlayerId),
            rewardId: key,
            message: "Existing/legacy account is not eligible for automatic initial coin reward."
        };
    }

    var addResult = server.AddUserVirtualCurrency({
        PlayFabId: currentPlayerId,
        VirtualCurrency: COIN_CURRENCY_CODE,
        Amount: REGISTER_WELCOME_REWARD
    });

    var record = {
        rewardType: "REGISTER_WELCOME",
        rewardId: key,
        amount: REGISTER_WELCOME_REWARD,
        accountCreatedAtUtc: createdIso,
        claimedAtUtc: new Date().toISOString()
    };

    var updateData = {};
    updateData[key] = JSON.stringify(record);
    server.UpdateUserInternalData({
        PlayFabId: currentPlayerId,
        Data: updateData
    });

    return {
        success: true,
        granted: true,
        alreadyClaimed: false,
        eligible: true,
        isNewUser: true,
        hasClaimedInitialCoins: true,
        rewardAmount: REGISTER_WELCOME_REWARD,
        newBalance: addResult.Balance,
        rewardId: key,
        message: "Initial coin reward granted."
    };
};

/**
 * 2. Level Completion Reward: +10 Coins per valid unique completionId.
 * Supports level replay while preventing duplicate callbacks, retries, or WonPanel reopens.
 * Args: { levelId: int, completionId: string }
 */
handlers.claimLevelCompletionReward = function (args, context) {
    var levelId = args && typeof args.levelId === "number" ? Math.floor(args.levelId) : -1;
    var completionId = args && typeof args.completionId === "string" ? args.completionId.trim() : "";

    if (levelId < 0 || completionId.length < 8 || completionId.length > 64) {
        return {
            success: false,
            granted: false,
            alreadyClaimed: false,
            rewardAmount: 0,
            newBalance: getCurrentCoinBalance(currentPlayerId),
            message: "Invalid levelId or completionId."
        };
    }

    var historyKey = "reward_level_completions_v1";
    var internalData = server.GetUserInternalData({
        PlayFabId: currentPlayerId,
        Keys: [historyKey]
    });

    var history = parseJsonSafe(
        internalData && internalData.Data && internalData.Data[historyKey]
            ? internalData.Data[historyKey].Value
            : null,
        { ids: [], lastClaimEpochSec: 0 }
    );

    if (!Array.isArray(history.ids)) history.ids = [];

    // Anti-duplicate check for the same completionId
    if (history.ids.indexOf(completionId) !== -1) {
        return {
            success: true,
            granted: false,
            alreadyClaimed: true,
            rewardAmount: 0,
            newBalance: getCurrentCoinBalance(currentPlayerId),
            rewardId: completionId,
            message: "Reward for this level completion was already claimed."
        };
    }

    // Basic anti-spam cooldown between separate completions
    var nowSec = Math.floor(Date.now() / 1000);
    if (history.lastClaimEpochSec && (nowSec - history.lastClaimEpochSec) < MIN_SECONDS_BETWEEN_LEVEL_REWARDS) {
        return {
            success: false,
            granted: false,
            alreadyClaimed: false,
            rewardAmount: 0,
            newBalance: getCurrentCoinBalance(currentPlayerId),
            message: "Completion requests are too frequent. Please wait a moment."
        };
    }

    var addResult = server.AddUserVirtualCurrency({
        PlayFabId: currentPlayerId,
        VirtualCurrency: COIN_CURRENCY_CODE,
        Amount: LEVEL_COMPLETION_REWARD
    });

    history.ids.push(completionId);
    if (history.ids.length > MAX_STORED_COMPLETION_IDS) {
        history.ids = history.ids.slice(history.ids.length - MAX_STORED_COMPLETION_IDS);
    }
    history.lastClaimEpochSec = nowSec;

    var updateData = {};
    updateData[historyKey] = JSON.stringify(history);
    server.UpdateUserInternalData({
        PlayFabId: currentPlayerId,
        Data: updateData
    });

    return {
        success: true,
        granted: true,
        alreadyClaimed: false,
        rewardAmount: LEVEL_COMPLETION_REWARD,
        newBalance: addResult.Balance,
        rewardId: completionId,
        message: "Level completion reward granted."
    };
};

/**
 * 3. Leaderboard Top 50 Reward (Per Level & Leaderboard Version).
 * Server queries PlayFab's real Leaderboard_Level_{levelId} rank directly (never trusts client rank).
 * Tier policy: Rank 1-10 = 20, Rank 11-30 = 15, Rank 31-50 = 10, >50 = 0.
 * Anti-duplicate policy: Tracks highestClaimedCoins per (levelId, leaderboardVersion).
 *   - Re-claiming same tier -> 0 Coins (alreadyClaimed).
 *   - Improving to a higher tier -> grants ONLY the delta (e.g., 10 -> 20 grants +10, max 20 per version).
 *   - If Leaderboard is reset (Version increments) -> fresh claim period opens automatically.
 * Args: { levelId: int }
 */
handlers.claimLeaderboardTop50Reward = function (args, context) {
    var levelId = args && typeof args.levelId === "number" ? Math.floor(args.levelId) : -1;
    if (levelId < 0) {
        return {
            success: false,
            granted: false,
            alreadyClaimed: false,
            rewardAmount: 0,
            rank: 0,
            newBalance: getCurrentCoinBalance(currentPlayerId),
            message: "Invalid levelId."
        };
    }

    var statName = "Leaderboard_Level_" + levelId;
    var lbResult = server.GetLeaderboardAroundUser({
        PlayFabId: currentPlayerId,
        StatisticName: statName,
        MaxResultsCount: 1
    });

    if (!lbResult || !lbResult.Leaderboard || lbResult.Leaderboard.length === 0) {
        return {
            success: false,
            granted: false,
            alreadyClaimed: false,
            rewardAmount: 0,
            rank: 0,
            newBalance: getCurrentCoinBalance(currentPlayerId),
            message: "No PlayFab leaderboard record found for this level."
        };
    }

    var entry = null;
    for (var i = 0; i < lbResult.Leaderboard.length; i++) {
        if (lbResult.Leaderboard[i].PlayFabId === currentPlayerId) {
            entry = lbResult.Leaderboard[i];
            break;
        }
    }

    if (!entry) {
        return {
            success: false,
            granted: false,
            alreadyClaimed: false,
            rewardAmount: 0,
            rank: 0,
            newBalance: getCurrentCoinBalance(currentPlayerId),
            message: "Player entry not found on PlayFab leaderboard."
        };
    }

    var rank = entry.Position + 1;
    var version = typeof lbResult.Version === "number" ? lbResult.Version : 0;
    var tierReward = getTop50TierReward(rank);

    if (tierReward <= 0) {
        return {
            success: true,
            granted: false,
            alreadyClaimed: false,
            rewardAmount: 0,
            rank: rank,
            leaderboardVersion: version,
            newBalance: getCurrentCoinBalance(currentPlayerId),
            message: "Player is outside Top 50."
        };
    }

    var claimKey = "reward_lb_L" + levelId + "_V" + version;
    var internalData = server.GetUserInternalData({
        PlayFabId: currentPlayerId,
        Keys: [claimKey]
    });

    var existing = parseJsonSafe(
        internalData && internalData.Data && internalData.Data[claimKey]
            ? internalData.Data[claimKey].Value
            : null,
        { highestClaimedCoins: 0, bestClaimedRank: 0 }
    );

    var alreadyClaimedCoins = typeof existing.highestClaimedCoins === "number" ? existing.highestClaimedCoins : 0;
    var deltaReward = tierReward - alreadyClaimedCoins;

    if (deltaReward <= 0) {
        return {
            success: true,
            granted: false,
            alreadyClaimed: true,
            rewardAmount: 0,
            rank: rank,
            leaderboardVersion: version,
            newBalance: getCurrentCoinBalance(currentPlayerId),
            rewardId: claimKey,
            message: "Top 50 reward for this tier/period has already been claimed."
        };
    }

    var addResult = server.AddUserVirtualCurrency({
        PlayFabId: currentPlayerId,
        VirtualCurrency: COIN_CURRENCY_CODE,
        Amount: deltaReward
    });

    var updatedRecord = {
        rewardType: "LEADERBOARD_TOP50",
        levelId: levelId,
        leaderboardVersion: version,
        highestClaimedCoins: tierReward,
        bestClaimedRank: rank,
        lastGrantedDelta: deltaReward,
        claimedAtUtc: new Date().toISOString()
    };

    var updateData = {};
    updateData[claimKey] = JSON.stringify(updatedRecord);
    server.UpdateUserInternalData({
        PlayFabId: currentPlayerId,
        Data: updateData
    });

    return {
        success: true,
        granted: true,
        alreadyClaimed: false,
        rewardAmount: deltaReward,
        rank: rank,
        leaderboardVersion: version,
        newBalance: addResult.Balance,
        rewardId: claimKey,
        message: "Top 50 leaderboard reward granted."
    };
};

