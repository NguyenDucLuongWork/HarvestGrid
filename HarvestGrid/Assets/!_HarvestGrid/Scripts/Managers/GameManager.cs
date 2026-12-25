using LgTyLib.Core;
using LgTyLib.Modules.DataPersistence;
using LLMUnity;
using System.Collections;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

public class GameManager : BaseSingleton<GameManager>
{
    [Header("Save")]
    public SaveSlotId saveSlotId;

    [Header("Data")]
    public GameplaySceneDataSO gameplaySceneDataSO;

    [Header("Scenes")]
    [SerializeField] private string homeSceneName = "HomeScene";
    [SerializeField] private string gameplaySceneName = "GameplayScene";

    private static bool pendingLaunchGameplay;

    [Header("State")]
    [SerializeField]
    private GamePage currentPage = GamePage.Unknown;

    public GamePage CurrentPage => currentPage;

    private void Start()
    {
        StartCoroutine(SetupNextFrame());
    }

    private IEnumerator SetupNextFrame()
    {
        yield return null;
        Setup();
    }

    private async void Setup()
    {
        await DownloadThenWarmup();

        if (UserManager.HasInstance)
        {
            UserManager.Instance.Load();
            UserManager.Instance.GrantBeginnerCoinsOnGameEntry();
        }

        if (LevelsManager.HasInstance)
            LevelsManager.Instance.SyncLoadView();

        if (pendingLaunchGameplay && UIManager.HasInstance && UIManager.Instance.CanLoadPage(GamePage.Gameplay))
        {
            pendingLaunchGameplay = false;
            LoadGameplayPage();
            return;
        }

        if (UIManager.HasInstance && UIManager.Instance.CanLoadPage(GamePage.Home))
        {
            LoadHomePage();
        }

        LevelsManager.Instance.Setup();
    }

    #region Page Navigation

    public void LoadHomePage()
    {
        if (!string.IsNullOrEmpty(homeSceneName) &&
            SceneManager.GetActiveScene().name == gameplaySceneName)
        {
            pendingLaunchGameplay = false;
            ClearLevelSessionState();
            SceneManager.LoadScene(homeSceneName);
            return;
        }

        if (!UIManager.HasInstance || !UIManager.Instance.CanLoadPage(GamePage.Home))
            return;

        LoadPage(GamePage.Home);
    }

    public void LoadGameplayPage()
    {
        if (!UIManager.HasInstance || !UIManager.Instance.CanLoadPage(GamePage.Gameplay))
        {
            LaunchGameplayScene(gameplaySceneName);
            return;
        }

        LoadPage(GamePage.Gameplay);
    }

    public static void LaunchGameplayScene(string sceneName = "GameplayScene")
    {
        if (string.IsNullOrEmpty(sceneName))
            return;

        if (SceneManager.GetActiveScene().name == sceneName)
            return;

        pendingLaunchGameplay = true;
        SceneManager.LoadScene(sceneName);
    }

    public static void ResetPendingLaunch()
    {
        pendingLaunchGameplay = false;
    }

    public void LoadLoginPage()
    {
        LoadPage(GamePage.Login);
    }

    public void LoadPage(GamePage page)
    {
        if (currentPage == page)
            return;

        if (!UIManager.HasInstance || !UIManager.Instance.CanLoadPage(page))
        {
            Debug.LogWarning($"Cannot load page: {page}");
            return;
        }

        // Exit current page
        OnExitPage(currentPage);

        // Update UI
        UIManager.Instance.ShowPage(page);

        // Enter new page
        currentPage = page;
        OnEnterPage(currentPage);
    }

    private void OnExitPage(GamePage page)
    {
        switch (page)
        {
            case GamePage.Gameplay:
                GameplayPageController.Instance.ToggleGameplay(false);
                ClearLevelSessionState();
                break;
        }
    }

    private void ClearLevelSessionState()
    {
        if (InventoryManager.HasInstance)
            InventoryManager.Instance.ClearLevelInventory();

        if (ItemManager.HasInstance)
            ItemManager.Instance.ClearLevelEffects();

        if (FarmMono.HasInstance)
            FarmMono.Instance.ClearLevelData();

        // Some Home buttons save before requesting the page change. Save again
        // after cleanup so the cleared effect list is not restored on continue.
        if (DataPersistenceManager.HasInstance)
            DataPersistenceManager.Instance.SaveGame(saveSlotId);
    }

    private void OnEnterPage(GamePage page)
    {
        switch (page)
        {
            case GamePage.Home:
                UITutorialPanel.ShowIfBeginner();
                break;

            case GamePage.Gameplay:
                GameplayPageController.Instance.ToggleGameplay(true);
                AIHelper.Instance.Setup();
                break;
        }
    }

    #endregion

    #region Save / Load

    public void Save()
    {
        DataPersistenceManager.Instance.SaveGame(saveSlotId);
    }

    public void Load()
    {
        DataPersistenceManager.Instance.LoadGame(saveSlotId);
    }

    #endregion

    #region Initialization

    private async Task DownloadThenWarmup()
    {
        await LLM.WaitUntilModelSetup(SetProgress);

        void SetProgress(float progress)
        {
            Debug.Log($"Download progress: {(int)(progress * 100)}%");
        }
    }

    #endregion
}

public enum GamePage
{
    Unknown,
    Login,
    Home,
    Gameplay
}
