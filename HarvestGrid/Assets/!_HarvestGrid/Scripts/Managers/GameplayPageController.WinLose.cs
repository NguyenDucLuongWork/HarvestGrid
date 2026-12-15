using HarvestGrid.Leaderboard;
using HarvestGrid.Managers;
using LgTyLib.Modules.DataPersistence;
using UnityEngine;

public partial class GameplayPageController
{
    [Header("Optional Result Panels")]
    public RectTransform plantRequieContainer;

    private bool isGameOver;

    public bool IsGameOver => isGameOver;

    public void ShowItemInfo(Item item)
    {
        if (item == null)
            return;

        UIItemInfoOverlay.ShowGlobalItemInfo(item);
    }

    [ContextMenu("Win Game")]
    public void WinGame()
    {
        if (isGameOver)
            return;

        isGameOver = true;

        if (TimeManager.HasInstance)
            TimeManager.Instance.Pause();

        if (UserManager.HasInstance && UserManager.Instance.userData == null)
            UserManager.Instance.Load();

        float finalTime = PassedTime;
        int levelId = LevelSO != null ? LevelSO.levelID : 0;
        bool firstCompletion;
        if (LevelsManager.HasInstance)
        {
            firstCompletion = !LevelsManager.Instance.IsLevelFinished(levelId);
        }
        else
        {
            int index = levelId;
            var finished = UserManager.HasInstance ? UserManager.Instance.userData?.finishedLevels : null;
            firstCompletion = finished == null || index < 0 || index >= finished.Count || finished[index] == null;
        }
        int coinReward = LevelSO != null ? Mathf.Max(0, LevelSO.coinReward) : 0;

        bool isNewBest = true;
        float previousBest = 0f;
        if (LevelsManager.HasInstance && LevelsManager.Instance.TryGetBestTime(levelId, out PlayTime oldRecord) && oldRecord != null)
        {
            previousBest = oldRecord.TotalSeconds;
            isNewBest = finalTime < previousBest;
        }

        // Clear any mid-level save for this completed level before syncing the level panel.
        if (DataPersistenceManager.HasInstance && GameManager.HasInstance)
        {
            SaveSlotId slot = GameManager.Instance.saveSlotId;
            if (DataPersistenceManager.Instance.SaveExists(slot))
            {
                GameData saved = DataPersistenceManager.Instance.PeekSave(slot);
                if (saved == null || saved.levelID == levelId)
                    DataPersistenceManager.Instance.DeleteSave(slot);
            }
        }

        if (LevelsManager.HasInstance)
        {
            LevelsManager.Instance.FinishLevel(
                levelId,
                new PlayTime(PassedMinutes, PassedSeconds)
            );
        }

        bool rewardGranted = false;
        if (firstCompletion && coinReward > 0 && UserManager.HasInstance)
        {
            if (!UserManager.Instance.TryAddCoinsAndSave(coinReward, out string saveError))
            {
                Debug.LogError($"[GameplayPageController] Failed to save level reward for level {levelId}: {saveError}");
            }
            else
            {
                rewardGranted = true;
            }
        }

        UILevelInfoPanel.ShowWin(PassedTimeFormatted, coinReward, rewardGranted);

        // Always ensure LeaderboardManager exists so level completion time is uploaded to PlayFab
        // even when WonPanel does not have LevelCompletionLeaderboardHandler attached.
        LeaderboardManager.GetOrCreate().SubmitLevelScore(levelId, finalTime, null, isNewBest, previousBest);
    }

    public void LoseGame()
    {
        if (isGameOver)
            return;

        isGameOver = true;

        if (TimeManager.HasInstance)
            TimeManager.Instance.Pause();

        UILevelInfoPanel.ShowLose();
    }

    public float PassedTime => Mathf.Max(0f, timeBudget - remainingTime);

    public int PassedMinutes => Mathf.FloorToInt(PassedTime / 60f);

    public float PassedSeconds => PassedTime % 60f;

    public string PassedTimeFormatted =>
        $"{PassedMinutes}m {PassedSeconds:.0}s";
}
