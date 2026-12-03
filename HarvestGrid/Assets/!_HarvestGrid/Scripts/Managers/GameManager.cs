using LgTyLib.Core;
using LgTyLib.Modules.DataPersistence;
using LLMUnity;
using System.Collections;
using System.Threading.Tasks;
using UnityEngine;

public class GameManager : BaseSingleton<GameManager>
{
    [Header("Save")]
    public SaveSlotId saveSlotId;

    [Header("Data")]
    public GameplaySceneDataSO gameplaySceneDataSO;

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

        UserManager.Instance.Load();
        LevelsManager.Instance.SyncLoadView();

        LoadHomePage();
    }

    #region Page Navigation

    public void LoadHomePage()
    {
        LoadPage(GamePage.Home);
    }

    public void LoadGameplayPage()
    {
        LoadPage(GamePage.Gameplay);
    }

    public void LoadLoginPage()
    {
        LoadPage(GamePage.Login);
    }

    public void LoadPage(GamePage page)
    {
        if (currentPage == page)
            return;

        if (!UIManager.Instance.CanLoadPage(page))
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
                break;
        }
    }

    private void OnEnterPage(GamePage page)
    {
        switch (page)
        {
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