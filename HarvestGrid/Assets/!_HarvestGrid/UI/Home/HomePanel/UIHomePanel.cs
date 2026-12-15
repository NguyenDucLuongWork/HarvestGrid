using LgTyLib.Modules.AutoBindedPanel;
using UnityEngine;
using UnityEngine.UIElements;

public class UIHomePanel : BindedPanel
{
    [SerializeField]
    public HomeViewSO so;

    [Header("Play Button Breath Effect")]
    [SerializeField] private float breathScaleAmount = 1.06f;
    [SerializeField] private float breathSpeed = 2.6f;

    protected override object DataSource => so;

    public VisualElement FindTutorialElement(string elementName) => root?.Q<VisualElement>(elementName);


    private Button btnPlay;

    private void OnEnable()
    {
        LevelsManager.OnLevelsUpdated += SyncPlayButtonText;

        if (root != null)
            SyncPlayButtonText();
    }

    private void OnDisable()
    {
        LevelsManager.OnLevelsUpdated -= SyncPlayButtonText;

        if (btnPlay != null)
            btnPlay.style.scale = new Scale(Vector3.one);
    }

    protected override void OnBound()
    {
        base.OnBound();

        if (so == null && UIManager.HasInstance)
            so = UIManager.Instance.homeViewSO;

        btnPlay = root?.Q<Button>("btn-play");
        SyncPlayButtonText();
    }

    private void Update()
    {
        if (btnPlay == null)
            return;

        float t = (Mathf.Sin(Time.unscaledTime * breathSpeed) + 1f) * 0.5f;
        float s = Mathf.Lerp(1f, breathScaleAmount, t);
        btnPlay.style.scale = new Scale(new Vector3(s, s, 1f));
    }

    public void SyncPlayButtonText()
    {
        string label = "Level 1";

        if (LevelsManager.HasInstance)
            label = LevelsManager.Instance.GetNextLevelDisplayName();

        if (so != null && so.Data != null)
        {
            so.Data.playButtonText = label;
            so.Sync();
        }

        if (btnPlay != null)
            btnPlay.text = label;
    }

    [UIAction("play")]
    public void OnPlayClicked()
    {
        Debug.Log("[UIHomePanel] PLAY button clicked! Starting farming session...");

        if (LevelsManager.HasInstance)
        {
            LevelsManager.Instance.LoadNextLevel();
        }
    }

    [UIAction("save")]
    public void OnSaveClicked()
    {
        Debug.Log("[UIHomePanel] Quick Save clicked!");

        if (GameManager.HasInstance && GameManager.Instance.CurrentPage == GamePage.Gameplay)
            GameManager.Instance.Save();

        if (UserManager.HasInstance)
            UserManager.Instance.Save();
    }

    [UIAction("loadg")]
    public void OnLoadClicked()
    {
        Debug.Log("[UIHomePanel] Quick Load clicked!");

        if (LevelsManager.HasInstance && LevelsManager.Instance.TryLoadSavedLevel())
            return;

        if (LevelsManager.HasInstance)
            LevelsManager.Instance.LoadNextLevel();
    }
}
