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

    private void Start()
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

        int? savedLevelId = GetSavedLevelId();
        view?.SetLevelsData(levels, finishedLevels, savedLevelId);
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

        RefreshAllUI();
    }

    public int GetNextLevelIndex() => GetNextLevel();

    public int CompleteAllLevelsForDevelopment()
    {
        if (levels == null || levels.Length == 0)
            return 0;

        finishedLevels ??= new List<PlayTime>();
        int completedCount = 0;
        for (int index = 0; index < levels.Length; index++)
        {
            if (levels[index] == null || IsIndexFinished(index))
                continue;

            while (finishedLevels.Count < index)
                finishedLevels.Add(null);

            var completion = new PlayTime(0, 0f);
            if (index == finishedLevels.Count)
                finishedLevels.Add(completion);
            else
                finishedLevels[index] = completion;

            completedCount++;
        }

        if (completedCount == 0)
            return 0;

        if (UserManager.HasInstance)
            UserManager.Instance.SetFinishedLevels(finishedLevels);
        else if (DataPersistenceManager.HasInstance)
        {
            if (DataPersistenceManager.Instance.HasCurrentPlayer)
                DataPersistenceManager.Instance.SaveCurrentUserData();
            else
                DataPersistenceManager.Instance.SaveUserData("N138");
        }

        RefreshAllUI();
        return completedCount;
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
