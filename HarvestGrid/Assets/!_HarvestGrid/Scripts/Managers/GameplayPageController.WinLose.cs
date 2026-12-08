using HarvestGrid.Leaderboard;
using LgTyLib.Modules.DataPersistence;
using TMPro;
using UnityEngine;

public partial class GameplayPageController
{
    [Header("Optional Result Panels")]
    public ItemInfoPanel itemInfoPanel;
    public RectTransform plantRequieContainer;
    public RectTransform wonPanel;
    public TextMeshProUGUI timeText;
    public RectTransform losePanel;

    private bool isGameOver;

    public void ShowItemInfo(Item item)
    {
        if (itemInfoPanel == null || item == null)
            return;

        itemInfoPanel.Display(item);
        itemInfoPanel.gameObject.SetActive(true);
    }

    public void WinGame()
    {
        if (isGameOver)
            return;

        isGameOver = true;

        if (TimeManager.HasInstance)
            TimeManager.Instance.Pause();

        if (timeText != null)
            timeText.text = PassedTimeFormatted;

        if (UserManager.HasInstance && UserManager.Instance.userData == null)
            UserManager.Instance.Load();

        float finalTime = PassedTime;
        int levelId = LevelSO != null ? LevelSO.levelID : 0;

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

        if (wonPanel != null)
        {
            wonPanel.gameObject.SetActive(true);

            var leaderboardHandler = wonPanel.GetComponentInChildren<LevelCompletionLeaderboardHandler>(true);
            if (leaderboardHandler != null)
            {
                leaderboardHandler.HandleLevelCompleted(levelId, finalTime, isNewBest, previousBest);
                return;
            }
        }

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

        if (losePanel != null)
            losePanel.gameObject.SetActive(true);
    }

    public float PassedTime => Mathf.Max(0f, timeBudget - remainingTime);

    public int PassedMinutes => Mathf.FloorToInt(PassedTime / 60f);

    public float PassedSeconds => PassedTime % 60f;

    public string PassedTimeFormatted =>
        $"{PassedMinutes}m {PassedSeconds:.0}s";
}
