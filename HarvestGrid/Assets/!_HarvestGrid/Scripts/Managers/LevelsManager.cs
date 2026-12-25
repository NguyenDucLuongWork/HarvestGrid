using HarvestGrid.Leaderboard;
using LgTyLib.Core;
using LgTyLib.Modules.DataPersistence;
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class LevelsManager : BaseSingleton<LevelsManager>, IUserDataPersistence
{
    public static event Action OnLevelsUpdated;

    [SerializeField] private LevelGroup levelGroup;
    [SerializeField] private LevelSO[] levels;
    public LevelSO[] Levels => levels;
    [SerializeField] private List<PlayTime> finishedLevels = new();

    [SerializeField] private Button levelBtn;
    [SerializeField] private GameplaySceneDataSO gameplaySceneDataSO;

    private GameplaySceneDataSO SceneData =>
        gameplaySceneDataSO != null
            ? gameplaySceneDataSO
            : (GameManager.HasInstance ? GameManager.Instance.gameplaySceneDataSO : null);

    public LevelSO SelectedLevel => SceneData != null ? SceneData.level : null;

    public void Setup()
    {
        if (UserManager.HasInstance)
            UserManager.Instance.Load();
        else if (DataPersistenceManager.HasInstance)
            DataPersistenceManager.Instance.LoadUserData("N138");

        if (GameManager.HasInstance && GameManager.Instance.CurrentPage == GamePage.Gameplay)
            return;

        if (levelBtn != null)
            levelBtn.onClick.AddListener(LoadNextLevel);

        RefreshAllUI();
    }

    public void RefreshAllUI()
    {
        UpdateLevelButton();
        levelGroup?.UpdateLevels();
        SyncLoadView();
    }

    public void SyncLoadView(LoadViewSO view = null)
    {
        if (view == null && UIManager.HasInstance)
            view = UIManager.Instance.loadViewSO;

        view?.SetLevelsData(levels, finishedLevels);
        OnLevelsUpdated?.Invoke();
    }

    private int? GetSavedLevelId()
    {
        if (!DataPersistenceManager.HasInstance || !GameManager.HasInstance)
            return null;

        SaveSlotId slot = GameManager.Instance.saveSlotId;
        if (!DataPersistenceManager.Instance.SaveExists(slot))
            return null;

        GameData saved = DataPersistenceManager.Instance.PeekSave(slot);
        return saved != null ? saved.levelID : null;
    }

    protected override void OnDestroy()
    {
        if (levelBtn != null)
            levelBtn.onClick.RemoveListener(LoadNextLevel);
        base.OnDestroy();
    }

    public void LoadLevel(LevelSO levelSO)
    {
        LoadLevel(levelSO, false);
    }

    public void LoadLevel(LevelSO levelSO, bool loadSaved)
    {
        if (levelSO == null)
        {
            Debug.LogWarning("[LevelsManager] Cannot load null LevelSO.");
            return;
        }

        GameplaySceneDataSO sceneData = SceneData;
        if (sceneData != null)
        {
            sceneData.level = levelSO;
            sceneData.toLoad = loadSaved;
        }

        if (GameManager.HasInstance)
            GameManager.Instance.LoadGameplayPage();
        else
            GameManager.LaunchGameplayScene();
    }

    public bool TryLoadSavedLevel()
    {
        int? savedLevelId = GetSavedLevelId();
        if (!savedLevelId.HasValue)
        {
            Debug.LogWarning("[LevelsManager] No saved level found to load.");
            return false;
        }

        LevelSO levelSO = GetLevelById(savedLevelId.Value);
        if (levelSO == null)
        {
            Debug.LogWarning($"[LevelsManager] Saved levelID {savedLevelId.Value} was not found in Levels.");
            return false;
        }

        LoadLevel(levelSO, true);
        return true;
    }

    public LevelSO GetLevelById(int levelID)
    {
        if (levels == null) return null;

        for (int i = 0; i < levels.Length; i++)
        {
            if (levels[i] != null && levels[i].levelID == levelID)
                return levels[i];
        }

        return null;
    }

    public string GetNextLevelDisplayName()
    {
        int nextLevel = GetNextLevel();
        if (nextLevel < 0 || levels == null || nextLevel >= levels.Length)
            return "All Levels";

        int displayId = levels[nextLevel] != null ? levels[nextLevel].levelID : nextLevel + 1;
        return "Level " + displayId;
    }

    private void UpdateLevelButton()
    {
        string displayName = GetNextLevelDisplayName();

        if (UIManager.HasInstance && UIManager.Instance.homeViewSO != null && UIManager.Instance.homeViewSO.Data != null)
        {
            UIManager.Instance.homeViewSO.Data.playButtonText = displayName;
            UIManager.Instance.homeViewSO.Sync();
        }

        if (levelBtn == null) return;

        int nextLevel = GetNextLevel();

        TextMeshProUGUI text =
            levelBtn.GetComponentInChildren<TextMeshProUGUI>();
        if (text == null) return;

        if (nextLevel < 0 || levels == null || nextLevel >= levels.Length)
        {
            text.text = "All Levels Completed";
            levelBtn.interactable = false;
            return;
        }

        text.text = displayName;
        levelBtn.interactable = true;
    }

    public void LoadNextLevel()
    {
        int nextLevel = GetNextLevel();

        if (levels == null || nextLevel < 0 || nextLevel >= levels.Length)
        {
            Debug.LogWarning("No more levels available.");
            return;
        }

        LoadLevel(levels[nextLevel], false);
    }

    public IReadOnlyList<PlayTime> FinishedLevels => finishedLevels;

    public void LoadUserData(UserData userData)
    {
        finishedLevels = userData?.finishedLevels ?? new List<PlayTime>();
        RefreshAllUI();
    }

    public void SaveUserData(ref UserData userData)
    {
        userData ??= new UserData();
        userData.finishedLevels = finishedLevels;
    }

    public int GetLevelIndex(int levelID)
    {
        if (levels != null)
        {
            for (int i = 0; i < levels.Length; i++)
            {
                if (levels[i] != null && levels[i].levelID == levelID)
                    return i;
            }
        }
        return levelID;
    }

    public void FinishLevel(int level, PlayTime playTime)
    {
        if (levels == null || levels.Length == 0)
        {
            Debug.LogError("[LevelsManager] Levels array is empty.");
            return;
        }

        int index = GetLevelIndex(level);
        if (index < 0 || index >= levels.Length)
        {
            Debug.LogError($"Invalid level index: {index} (level ID: {level})");
            return;
        }

        if (playTime == null)
        {
            Debug.LogError("PlayTime cannot be null.");
            return;
        }

        finishedLevels ??= new List<PlayTime>();

        // Level already has a recorded completion time.
        if (index < finishedLevels.Count && finishedLevels[index] != null)
        {
            PlayTime bestTime = finishedLevels[index];

            // Replace only if the new time is better.
            if (playTime.TotalSeconds < bestTime.TotalSeconds)
            {
                finishedLevels[index] = playTime;
            }
        }
        else
        {
            // Fill missing indices if necessary.
            while (finishedLevels.Count < index)
            {
                finishedLevels.Add(null);
            }

            if (index == finishedLevels.Count)
            {
                finishedLevels.Add(playTime);
            }
            else
            {
                finishedLevels[index] = playTime;
            }
        }

        SaveFinishedLevels();
        RefreshAllUI();
    }

    public int GetNextLevelIndex() => GetNextLevel();

    public int CompleteAllLevelsForDevelopment()
    {
        return CompleteAllLevelsForDevelopment(out _, out _, out _);
    }

    public int CompleteAllLevelsForDevelopment(
        out bool isPlayFabAuthenticated,
        out int syncQueuedCount,
        out string summary)
    {
        isPlayFabAuthenticated = false;
        syncQueuedCount = 0;
        summary = string.Empty;

        if (levels == null || levels.Length == 0)
            return 0;

        finishedLevels ??= new List<PlayTime>();
        int completedCount = 0;
        var updatedSummaries = new List<string>();
        var syncTargets = new List<(int levelId, float seconds)>();

        for (int index = 0; index < levels.Length; index++)
        {
            LevelSO level = levels[index];
            if (level == null)
                continue;

            while (finishedLevels.Count < index)
                finishedLevels.Add(null);

            bool hasValidExisting = IsIndexFinished(index) && finishedLevels[index].TotalSeconds > 0f;
            if (!hasValidExisting)
            {
                float randomSeconds = GenerateRandomDebugCompletionSeconds(level);
                PlayTime completion = CreatePlayTimeFromSeconds(randomSeconds);

                if (index == finishedLevels.Count)
                    finishedLevels.Add(completion);
                else
                    finishedLevels[index] = completion;

                completedCount++;
                updatedSummaries.Add($"L{level.levelID}: {LeaderboardUtils.FormatTime(randomSeconds)}");
                syncTargets.Add((level.levelID, randomSeconds));
            }
            else
            {
                syncTargets.Add((level.levelID, finishedLevels[index].TotalSeconds));
            }
        }

        if (completedCount > 0)
        {
            SaveFinishedLevels();
            RefreshAllUI();
        }

        LeaderboardManager lb = LeaderboardManager.GetOrCreate();
        isPlayFabAuthenticated = lb.IsAuthenticated;
        if (isPlayFabAuthenticated && syncTargets.Count > 0)
        {
            syncQueuedCount = syncTargets.Count;
            lb.SubmitLevelScoresBatch(
                syncTargets,
                (success, uploadedCount, error) =>
                {
                    if (success)
                        Debug.Log($"[LevelsManager] Batch PlayFab rank sync finished: {uploadedCount} level(s) uploaded.");
                    else
                        Debug.LogWarning($"[LevelsManager] Batch PlayFab rank sync failed ({uploadedCount} uploaded): {error}");
                });
        }

        summary = updatedSummaries.Count > 0
            ? string.Join(", ", updatedSummaries)
            : "all levels already had valid times";
        return completedCount;
    }

    public bool CompleteLevelForDevelopment(
        int levelId,
        float completionSeconds,
        out string statusMessage,
        Action<LeaderboardSubmitResult> onLeaderboardSync = null)
    {
        if (levels == null || levels.Length == 0)
        {
            statusMessage = "Levels array is empty.";
            return false;
        }

        LevelSO targetLevel = GetLevelById(levelId);
        if (targetLevel == null)
        {
            statusMessage = $"Level {levelId} was not found.";
            return false;
        }

        if (float.IsNaN(completionSeconds) || float.IsInfinity(completionSeconds) ||
            completionSeconds <= 0f || completionSeconds > LeaderboardUtils.MAX_TIME_SECONDS)
        {
            statusMessage = $"Invalid completion time ({completionSeconds}s). Must be > 0 and <= {LeaderboardUtils.MAX_TIME_SECONDS:0}s.";
            return false;
        }

        int index = GetLevelIndex(levelId);
        if (index < 0 || index >= levels.Length)
        {
            statusMessage = $"Invalid level index for Level {levelId}.";
            return false;
        }

        finishedLevels ??= new List<PlayTime>();
        while (finishedLevels.Count < index)
            finishedLevels.Add(null);

        PlayTime completion = CreatePlayTimeFromSeconds(completionSeconds);
        if (index == finishedLevels.Count)
            finishedLevels.Add(completion);
        else
            finishedLevels[index] = completion;

        SaveFinishedLevels();
        RefreshAllUI();

        string formatted = LeaderboardUtils.FormatTime(completionSeconds);
        LeaderboardManager lb = LeaderboardManager.GetOrCreate();
        if (!lb.IsAuthenticated)
        {
            statusMessage = $"Completed Level {levelId} in {formatted} ({completionSeconds:0.##}s) and saved locally. PlayFab rank sync skipped (not signed in with PlayFab).";
            return true;
        }

        lb.SubmitLevelScore(
            levelId,
            completionSeconds,
            result =>
            {
                if (result.Success)
                    Debug.Log($"[LevelsManager] Debug complete Level {levelId} synced to PlayFab ({completionSeconds:0.##}s, newBest={result.IsNewBest}).");
                else
                    Debug.LogWarning($"[LevelsManager] Debug complete Level {levelId} PlayFab sync failed: {result.ErrorMessage}");
                onLeaderboardSync?.Invoke(result);
            },
            isNewBest: true);

        statusMessage = $"Completed Level {levelId} in {formatted} ({completionSeconds:0.##}s), saved locally, and queued PlayFab rank sync.";
        return true;
    }

    private void SaveFinishedLevels()
    {
        if (UserManager.HasInstance)
        {
            UserManager.Instance.SetFinishedLevels(finishedLevels);
        }
        else if (DataPersistenceManager.HasInstance)
        {
            if (DataPersistenceManager.Instance.HasCurrentPlayer)
                DataPersistenceManager.Instance.SaveCurrentUserData();
            else
                DataPersistenceManager.Instance.SaveUserData("N138");
        }
    }

    private static PlayTime CreatePlayTimeFromSeconds(float totalSeconds)
    {
        float clamped = Mathf.Max(0.1f, totalSeconds);
        int minutes = Mathf.FloorToInt(clamped / 60f);
        float seconds = clamped - minutes * 60f;
        return new PlayTime(minutes, seconds);
    }

    private static float GenerateRandomDebugCompletionSeconds(LevelSO level)
    {
        float budget = level != null && level.timeBudget > 0f ? level.timeBudget : 120f;
        float minTime = Mathf.Clamp(budget * 0.25f, 5f, Mathf.Max(5f, budget - 1f));
        float maxTime = Mathf.Clamp(budget * 0.75f, minTime + 1f, Mathf.Max(minTime + 1f, budget * 0.9f));
        float raw = UnityEngine.Random.Range(minTime, maxTime);
        return Mathf.Round(raw * 10f) / 10f;
    }

    public bool IsLevelFinished(int level)
    {
        int index = GetLevelIndex(level);
        return IsIndexFinished(index);
    }

    private bool IsIndexFinished(int index)
    {
        return finishedLevels != null
            && index >= 0
            && index < finishedLevels.Count
            && finishedLevels[index] != null;
    }

    public bool TryGetBestTime(int level, out PlayTime playTime)
    {
        playTime = null;
        int index = GetLevelIndex(level);

        if (finishedLevels == null || index < 0 || index >= finishedLevels.Count || finishedLevels[index] == null)
            return false;

        playTime = finishedLevels[index];
        return true;
    }

    private int GetNextLevel()
    {
        if (levels == null) return -1;

        for (int i = 0; i < levels.Length; i++)
        {
            if (levels[i] != null && !IsIndexFinished(i))
                return i;
        }

        return -1;
    }
}
