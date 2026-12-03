using LgTyLib.Core;
using UnityEngine;

public class UIManager : BaseSingleton<UIManager>
{
    [Header("Pages")]
    public GameObject loginPage;
    public GameObject homePage;
    public GameObject gameplayPage;

    [Header("UI Roots")]
    public GameObject MainMenuUI;
    public GameObject GameplayUI;

    [Header("UI Panels")]
    public UI_SlotUpgradePanel slotUpgradePanel;

    [Header("Data")]
    public LoadViewSO loadViewSO;
    public HomeViewSO homeViewSO;

    public GamePage CurrentVisiblePage { get; private set; }

    private void Awake()
    {
        HideAllPages();
    }

    public bool CanLoadPage(GamePage page)
    {
        switch (page)
        {
            case GamePage.Login:
                return loginPage != null;

            case GamePage.Home:
                return homePage != null;

            case GamePage.Gameplay:
                return gameplayPage != null;

            default:
                return false;
        }
    }

    public void ShowPage(GamePage page)
    {
        HideAllPages();

        switch (page)
        {
            case GamePage.Login:
                loginPage.SetActive(true);
                break;

            case GamePage.Home:
                homePage.SetActive(true);
                break;

            case GamePage.Gameplay:
                gameplayPage.SetActive(true);
                break;

            default:
                Debug.LogWarning($"Unknown UI page: {page}");
                return;
        }

        CurrentVisiblePage = page;
    }

    public void HideAllPages()
    {
        if (loginPage != null)
            loginPage.SetActive(false);

        if (homePage != null)
            homePage.SetActive(false);

        if (gameplayPage != null)
            gameplayPage.SetActive(false);
    }
}