using HarvestGrid.Leaderboard;
using HarvestGrid.UI;
using LgTyLib.Modules.AutoBindedPanel;
using LgTyLib.Modules.DataPersistence;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

public class UILoadPanel : BindedPanel
{
    [SerializeField]
    public LoadViewSO so;

    [Tooltip("Sub-UXML template for each level item card")]
    [SerializeField]
    public VisualTreeAsset levelItemTemplate;

    protected override object DataSource => so != null ? so.loadView : null;
    public VisualElement FindTutorialElement(string elementName)
    {
        if (root == null)
            return null;

        if (elementName == "tutorial-level-requirements-and-play")
        {
            ScrollView levels = root.Q<ScrollView>("levels-scroll");
            if (levels != null)
            {
                foreach (VisualElement levelCard in levels.contentContainer.Children())
                {
                    Rect bounds = levelCard.worldBound;
                    if (levelCard.panel != null && bounds.width > 0f && bounds.height > 0f)
                        return levelCard;
                }
            }
        }

        return root.Q<VisualElement>(elementName);
    }

    private void OnEnable()
    {
        LevelsManager.OnLevelsUpdated += HandleLevelsUpdated;
        DataPersistenceManager.OnUserDataLoaded += HandleDataChanged;
        DataPersistenceManager.OnGameSaved += HandleSaveChanged;
        DataPersistenceManager.OnSaveDeleted += HandleSaveChanged;

        if (root != null)
            RefreshPanel();
    }

    private void OnDisable()
    {
        LevelsManager.OnLevelsUpdated -= HandleLevelsUpdated;
        DataPersistenceManager.OnUserDataLoaded -= HandleDataChanged;
        DataPersistenceManager.OnGameSaved -= HandleSaveChanged;
        DataPersistenceManager.OnSaveDeleted -= HandleSaveChanged;
    }

    protected override void OnBound()
    {
        base.OnBound();
        RefreshPanel();
    }

    private void HandleDataChanged()
    {
        RefreshPanel();
    }

    private void HandleSaveChanged(SaveSlotId slot)
    {
        RefreshPanel();
    }

    private void HandleLevelsUpdated()
    {
        PopulateLevelList();
        Refresh();
    }

    public void RefreshPanel()
    {
        if (so == null && UIManager.HasInstance)
            so = UIManager.Instance.loadViewSO;

        if (LevelsManager.HasInstance)
            LevelsManager.Instance.SyncLoadView(so);
        else
        {
            PopulateLevelList();
            Refresh();
        }
    }

    public void PopulateLevelList()
    {
        if (root == null) return;

        var container = root.Q<ScrollView>("levels-scroll") ?? root.Q<VisualElement>("levels");
        if (container == null)
        {
            Debug.LogWarning("[UILoadPanel] Missing 'levels-scroll' or 'levels' container in UXML.");
            return;
        }

        container.Clear();

        if (so == null || so.loadView == null || so.loadView.levels == null) return;

#if UNITY_EDITOR
        if (levelItemTemplate == null)
        {
            var guids = UnityEditor.AssetDatabase.FindAssets("UILevelItem t:VisualTreeAsset");
            if (guids.Length > 0)
            {
                string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guids[0]);
                levelItemTemplate = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(path);
            }
        }
#endif

        if (levelItemTemplate == null)
        {
            Debug.LogWarning("[UILoadPanel] Please assign 'levelItemTemplate' (UILevelItem.uxml) in Inspector.", this);
            return;
        }

        foreach (var level in so.loadView.levels)
        {
            var itemInstance = levelItemTemplate.Instantiate();
            BindLevelItem(itemInstance, level);
            container.Add(itemInstance);
        }
    }

    private void BindLevelItem(VisualElement item, LevelItemData data)
    {
        var lvRoot = item.Q<VisualElement>("lv-root");
        var lblNum = item.Q<Label>("lbl-num");
        var lblReward = item.Q<Label>("lbl-reward");
        var lblBadge = item.Q<Label>("lbl-badge");
        var reqScroll = item.Q<ScrollView>("req-scroll");
        var reqContainer = reqScroll != null ? reqScroll.contentContainer : item.Q<VisualElement>("req-container");
        var lblTime = item.Q<Label>("lbl-time");
        var btnRank = item.Q<Button>("btn-rank");
        var btnGo = item.Q<Button>("btn-go");
        var rankBox = item.Q<VisualElement>("rank-box");

        if (lblNum != null) lblNum.text = data.levelId.ToString();
        if (lblReward != null)
        {
            int coinReward = data.levelSO != null ? Mathf.Max(0, data.levelSO.coinReward) : 0;
            lblReward.text = $"Coin reward: +{coinReward} coins";
        }

        if (lblBadge != null && lvRoot != null)
        {
            lblBadge.RemoveFromClassList("done");
            lblBadge.RemoveFromClassList("go");
            lblBadge.RemoveFromClassList("icon--check");
            lblBadge.RemoveFromClassList("icon--play");
            lblBadge.RemoveFromClassList("icon--lock");
            lvRoot.RemoveFromClassList("lock");

            switch (data.status)
            {
                case LevelStatus.Completed:
                    lblBadge.text = "Completed";
                    lblBadge.AddToClassList("icon--check");
                    lblBadge.AddToClassList("done");
                    break;
                case LevelStatus.InProgress:
                    lblBadge.text = "Playing";
                    lblBadge.AddToClassList("icon--play");
                    lblBadge.AddToClassList("go");
                    break;
                case LevelStatus.Available:
                    lblBadge.text = "Ready";
                    lblBadge.AddToClassList("icon--play");
                    lblBadge.AddToClassList("go");
                    break;
                case LevelStatus.Locked:
                default:
                    lblBadge.text = "Locked";
                    lblBadge.AddToClassList("icon--lock");
                    lvRoot.AddToClassList("lock");
                    break;
            }
        }

        if (reqContainer != null)
        {
            reqContainer.Clear();
            if (data.requirements != null)
            {
                foreach (var req in data.requirements)
                {
                    var card = new VisualElement();
                    card.AddToClassList("req-card");

                    string displayName = !string.IsNullOrEmpty(req.cropName) ? req.cropName : req.description;
                    var nameLbl = new Label(displayName);
                    nameLbl.AddToClassList("req-name");
                    card.Add(nameLbl);

                    var body = new VisualElement();
                    body.AddToClassList("req-body");

                    var numLbl = new Label($"{req.target}");
                    numLbl.AddToClassList("req-num");
                    if (req.IsMet)
                        numLbl.AddToClassList("met");
                    body.Add(numLbl);

                    var iconWrap = new VisualElement();
                    iconWrap.AddToClassList("req-icon-wrap");

                    if (req.icon != null)
                    {
                        var img = new Image
                        {
                            sprite = req.icon,
                            scaleMode = ScaleMode.ScaleToFit
                        };
                        img.AddToClassList("req-icon");
                        iconWrap.Add(img);
                    }

                    if (req.stars > 0)
                    {
                        var starLbl = new Label(req.stars.ToString());
                        starLbl.AddToClassList("req-star");
                        AddTextIcon(starLbl, "star", iconOnRight: true);
                        iconWrap.Add(starLbl);
                    }

                    body.Add(iconWrap);
                    card.Add(body);
                    reqContainer.Add(card);
                }
            }
        }

        if (lblTime != null)
        {
            int budgetSeconds = data.levelSO != null ? Mathf.CeilToInt(Mathf.Max(0f, data.levelSO.timeBudget)) : 0;
            lblTime.text = $"Time: {budgetSeconds / 60:00}:{budgetSeconds % 60:00}";
        }

        bool isLocked = data.status == LevelStatus.Locked;

        if (btnGo != null)
        {
            btnGo.SetEnabled(!isLocked);
            btnGo.text = "Play New";
            btnGo.clicked += () => OnPlayLevel(data);
        }

        if (btnRank != null)
        {
            btnRank.SetEnabled(!isLocked);
            btnRank.clicked += () =>
            {
                if (rankBox == null) return;
                rankBox.ToggleInClassList("show");

                if (rankBox.ClassListContains("show"))
                    LoadLeaderboardIntoBox(rankBox, data);
            };
        }
    }

    private void LoadLeaderboardIntoBox(VisualElement rankBox, LevelItemData data)
    {
        rankBox.Clear();

        // --- Header ---
        var header = new Label("Top Players");
        header.AddToClassList("rk-header");
        AddTextIcon(header, "trophy");
        rankBox.Add(header);

        // --- Loading indicator ---
        var loadingLbl = new Label("Loading...");
        loadingLbl.AddToClassList("rk-msg");
        rankBox.Add(loadingLbl);

        var lb = LeaderboardManager.GetOrCreate();

        if (!lb.IsAuthenticated)
        {
            rankBox.Clear();
            rankBox.Add(header);
            var infoLbl = new Label("Sign in to view leaderboard.");
            infoLbl.AddToClassList("rk-msg");
            rankBox.Add(infoLbl);
            AppendLocalPlayerRowIfFinished(rankBox, data);
            AddRefreshButton(rankBox, data);
            return;
        }

        lb.GetTop50(
            data.levelId,
            entries =>
            {
                if (rankBox.panel == null) return;
                rankBox.Clear();
                rankBox.Add(header);

                if (entries == null || entries.Count == 0)
                {
                    var emptyLbl = new Label("No records yet. Be the first!");
                    emptyLbl.AddToClassList("rk-msg");
                    rankBox.Add(emptyLbl);
                    AppendLocalPlayerRowIfFinished(rankBox, data);
                    AddRefreshButton(rankBox, data);
                    return;
                }

                bool foundMe = false;
                // Show up to 10 entries
                int count = Mathf.Min(entries.Count, 10);
                for (int i = 0; i < count; i++)
                {
                    LeaderboardEntryData entry = entries[i];
                    if (entry.IsCurrentPlayer)
                        foundMe = true;
                    rankBox.Add(CreateRankRow(entry));
                }

                // If the current player was not in the visible top-10, fetch their record separately
                if (!foundMe)
                {
                    lb.GetPlayerRecord(
                        data.levelId,
                        myEntry =>
                        {
                            if (rankBox.panel == null) return;
                            if (myEntry != null)
                            {
                                // Add a visual separator before the "you" row
                                var sep = new VisualElement();
                                sep.AddToClassList("rk-sep");
                                rankBox.Add(sep);
                                rankBox.Add(CreateRankRow(myEntry));
                            }
                            else
                            {
                                AppendLocalPlayerRowIfFinished(rankBox, data);
                            }
                            AddRefreshButton(rankBox, data);
                        },
                        _ =>
                        {
                            if (rankBox.panel == null) return;
                            AppendLocalPlayerRowIfFinished(rankBox, data);
                            AddRefreshButton(rankBox, data);
                        }
                    );
                }
                else
                {
                    AddRefreshButton(rankBox, data);
                }
            },
            error =>
            {
                if (rankBox.panel == null) return;
                rankBox.Clear();
                rankBox.Add(header);
                string msg = string.IsNullOrEmpty(error) ? "Failed to load leaderboard." : error;
                var errLbl = new Label(msg);
                errLbl.AddToClassList("rk-msg");
                errLbl.AddToClassList("rk-error");
                rankBox.Add(errLbl);
                AppendLocalPlayerRowIfFinished(rankBox, data);
                AddRefreshButton(rankBox, data);
            }
        );
    }

    /// <summary>Adds a "Refresh" button that reloads the leaderboard for the given level.</summary>
    private void AddRefreshButton(VisualElement rankBox, LevelItemData data)
    {
        var btn = new Button(() =>
        {
            if (rankBox.panel == null) return;
            LoadLeaderboardIntoBox(rankBox, data);
        });
        btn.text = "Refresh";
        AddTextIcon(btn, "refresh");
        btn.AddToClassList("btn");
        btn.AddToClassList("rk-refresh");
        rankBox.Add(btn);
    }

    /// <summary>Shows an icon from UI/Icons/Icons.uss next to the element's own text.</summary>
    private static void AddTextIcon(VisualElement element, string iconName, bool iconOnRight = false)
    {
        element.AddToClassList("icon");
        element.AddToClassList("icon-text");
        if (iconOnRight)
            element.AddToClassList("icon-text--right");
        element.AddToClassList($"icon--{iconName}");
    }

    private VisualElement CreateRankRow(LeaderboardEntryData entry)
    {
        var row = new VisualElement();
        row.AddToClassList("rk");
        if (entry.IsCurrentPlayer)
            row.AddToClassList("me");

        bool hasMedal = entry.Rank >= 1 && entry.Rank <= 3;
        var posLbl = new Label(hasMedal ? "" : $"#{entry.Rank}");
        posLbl.AddToClassList("p");
        if (hasMedal)
        {
            posLbl.AddToClassList("icon");
            posLbl.AddToClassList($"icon--medal-{entry.Rank}");
        }

        string nameText = entry.IsCurrentPlayer ? $"{entry.DisplayName} (You)" : entry.DisplayName;
        var nameLbl = new Label(nameText);
        nameLbl.AddToClassList("nm");

        var timeLbl = new Label(LeaderboardUtils.FormatTime(entry.CompletionTime));
        timeLbl.AddToClassList("tm");

        row.Add(posLbl);
        row.Add(nameLbl);
        row.Add(timeLbl);
        return row;
    }

    private void AppendLocalPlayerRowIfFinished(VisualElement rankBox, LevelItemData data)
    {
        if (data == null || data.completionTime == "--:--" || string.IsNullOrEmpty(data.completionTime))
            return;

        string playerName = !string.IsNullOrEmpty(AuthSession.Username)
            ? AuthSession.Username
            : (UserManager.HasInstance ? UserManager.Instance.UserName : "Player");

        var row = new VisualElement();
        row.AddToClassList("rk");
        row.AddToClassList("me");

        var posLbl = new Label("-");
        posLbl.AddToClassList("p");

        var nameLbl = new Label($"{playerName} (You)");
        nameLbl.AddToClassList("nm");

        var timeLbl = new Label(data.completionTime);
        timeLbl.AddToClassList("tm");

        row.Add(posLbl);
        row.Add(nameLbl);
        row.Add(timeLbl);
        rankBox.Add(row);
    }

    void OnPlayLevel(LevelItemData data)
    {
        if (data == null || data.status == LevelStatus.Locked) return;
        if (!LevelsManager.HasInstance) return;

        LevelSO targetLevel = data.levelSO;
        if (targetLevel == null)
        {
            LevelSO[] all = LevelsManager.Instance.Levels;
            if (all != null && data.levelIndex >= 0 && data.levelIndex < all.Length)
                targetLevel = all[data.levelIndex];
        }

        if (targetLevel != null)
            LevelsManager.Instance.LoadLevel(targetLevel, false);
    }
}
