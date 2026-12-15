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
        ResetSharedScenePanels();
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

    private void ResetSharedScenePanels()
    {
        UIItemInfoOverlay.ResetForNewLevel();
        UILevelInfoPanel.ResetForNewLevel();

        // These scene objects belong to the older UGUI flow. Keep them hidden
        // when Home and Gameplay reuse the same loaded scene.
        string[] legacyPanelNames = { "ItemInfoPanel", "WonPanel", "LosePanel", "QuickMenuPanel" };
        foreach (string panelName in legacyPanelNames)
        {
            GameObject panel = GameObject.Find(panelName);
            if (panel != null)
                panel.SetActive(false);
        }
    }

    public void ConsumeTime(float amount)
    {
        if (amount <= 0f || isGameOver)
            return;

        remainingTime = Mathf.Max(0f, remainingTime - amount);

        if (remainingTime <= 0f)
        {
            if (levelSO != null && levelSO.levelID == 0 && UITutorialPanel.TryDeferLevelZeroTimeout())
                return;

            LoseGame();
        }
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

        bool loadingSavedGame = GameManager.HasInstance
            && GameManager.Instance.gameplaySceneDataSO != null
            && GameManager.Instance.gameplaySceneDataSO.toLoad;

        if (loadingSavedGame)
        {
            Debug.Log("Loading...");
            GameManager.Instance.gameplaySceneDataSO.toLoad = false;
            GameManager.Instance.Load();
            if (DataTransfer.HasInstance)
                DataTransfer.Instance.toLoad = false;
        }
        else if (InventoryManager.HasInstance && levelSO != null && levelSO.startingMoney > 0)
        {
            // Apply the level's starting funds after scene/save setup so the
            // initial inventory sync cannot overwrite the grant.
            InventoryManager.Instance.AddMoney(levelSO.startingMoney);
        }

        if (InventoryManager.HasInstance)
            InventoryManager.Instance.SyncViewSO();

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

}
