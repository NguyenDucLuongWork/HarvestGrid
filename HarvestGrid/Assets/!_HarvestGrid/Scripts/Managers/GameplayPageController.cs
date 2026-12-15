using LgTyLib.Core;
using LgTyLib.Modules.Audio;
using LgTyLib.Modules.DataPersistence;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public partial class GameplayPageController : BaseSingleton<GameplayPageController>, IDataPersistence
{
    [SerializeField]
    private GameplaySceneDataSO gameplaySceneData;

    [Header("Time")]
    [SerializeField]
    private float timeBudget = 300f;

    [SerializeField]
    private float remainingTime;

    public float TimeBudget => timeBudget;
    public float RemainingTime => remainingTime;

    private LevelSO levelSO;
    public LevelSO LevelSO => levelSO;

    [Header("Page Objects")]
    public List<GameObject> gameplayRelated = new();

    [Header("Tutorial")]
    [SerializeField] private UITutorialPanel tutorialPanel;

    public void LoadGame(GameData gameData)
    {
        if (gameData == null)
            return;

        if ((levelSO == null || levelSO.levelID != gameData.levelID) && LevelsManager.HasInstance)
        {
            LevelSO resolved = LevelsManager.Instance.GetLevelById(gameData.levelID);
            if (resolved != null)
            {
                levelSO = resolved;
                timeBudget = levelSO.timeBudget;
            }
        }

        if (gameData.remainingTime > 0f)
            remainingTime = Mathf.Clamp(gameData.remainingTime, 0f, timeBudget > 0f ? timeBudget : gameData.remainingTime);
    }

    public void SaveGame(ref GameData gameData)
    {
        if (levelSO != null)
            gameData.levelID = levelSO.levelID;

        gameData.remainingTime = remainingTime;
    }

    public void SetupGameplay()
    {
        isGameOver = false;

        if (gameplaySceneData != null && gameplaySceneData.level != null)
            levelSO = gameplaySceneData.level;

        if (levelSO != null)
        {
            timeBudget = levelSO.timeBudget;
            remainingTime = timeBudget;

            if (StoringSpaceManager.HasInstance && levelSO.storingSpaceSO != null && levelSO.storingSpaceSO.storingSpace != null)
            {
                StoringSpaceManager.Instance.SetData(levelSO.storingSpaceSO.storingSpace.Clone());
            }

            if (InventoryManager.HasInstance && levelSO.money > 0)
            {
                InventoryManager.Instance.AddMoney(levelSO.money);
            }
        }
        else
        {
            remainingTime = timeBudget;
        }

        if (ShopManager.HasInstance)
            ShopManager.Instance.RerollShop();

        if (InventoryManager.HasInstance)
            InventoryManager.Instance.SyncViewSO();

        StartCoroutine(LoadNextFrame());

        ShowTutorialIfBeginner();

        if (AudioManager.HasInstance && AudioManager.Instance.audioLibSO != null && AudioManager.Instance.audioSettingsDataSO != null)
        {
            AudioManager.Instance.PlaySoundFXClip(
                AudioManager.Instance.audioLibSO.bgm1,
                Vector3.zero,
                AudioManager.Instance.audioSettingsDataSO.audioSettingsData.musicAudioScale,
                true
            );
        }
    }

    public void ConsumeTime(float amount)
    {
        if (amount <= 0f || isGameOver)
            return;

        remainingTime = Mathf.Max(0f, remainingTime - amount);

        if (remainingTime <= 0f)
            LoseGame();
    }

    public void ResetTime()
    {
        remainingTime = timeBudget;
    }

    public bool IsTimeUp()
    {
        return remainingTime <= 0f;
    }

    private IEnumerator LoadNextFrame()
    {
        yield return null;

        if (GameManager.HasInstance && GameManager.Instance.gameplaySceneDataSO != null && GameManager.Instance.gameplaySceneDataSO.toLoad)
        {
            Debug.Log("Loading...");
            GameManager.Instance.gameplaySceneDataSO.toLoad = false;
            GameManager.Instance.Load();
            if (DataTransfer.HasInstance)
                DataTransfer.Instance.toLoad = false;
        }

        TimeManager.Instance.StartTime();
    }

    public void AddMoney(int amount)
    {
        if (InventoryManager.HasInstance)
            InventoryManager.Instance.AddMoney(amount);
    }

    public void ToggleGameplay(bool toggle)
    {
        foreach (GameObject gameplayObject in gameplayRelated)
        {
            if (gameplayObject != null)
                gameplayObject.SetActive(toggle);
        }

        if (toggle)
        {
            SetupGameplay();
        }
        else if (TimeManager.HasInstance)
        {
            TimeManager.Instance.Pause();
        }
    }

    private void ShowTutorialIfBeginner()
    {
        if (!UserManager.HasInstance || UserManager.Instance.userData == null || !UserManager.Instance.userData.beginner)
            return;

        UITutorialPanel panel = tutorialPanel != null
            ? tutorialPanel
            : FindFirstObjectByType<UITutorialPanel>(FindObjectsInactive.Include);

        if (panel != null)
            panel.Show();

        UserManager.Instance.userData.beginner = false;
        UserManager.Instance.Save();
    }
}
