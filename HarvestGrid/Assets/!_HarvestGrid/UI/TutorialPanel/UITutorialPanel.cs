using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

[RequireComponent(typeof(UIDocument))]
public class UITutorialPanel : MonoBehaviour
{
    private const string HiddenClass = "hidden";

    [Header("UGUI Arrows (1 per page, on Canvas)")]
    [SerializeField] private List<RectTransform> arrows = new();

    private UIDocument uiDocument;
    private VisualElement root;
    private readonly List<VisualElement> pages = new();
    private int currentPage;

    private void Awake()
    {
        uiDocument = GetComponent<UIDocument>();
    }

    private void OnEnable()
    {
        Bind();
    }

    private void Bind()
    {
        if (uiDocument == null || uiDocument.rootVisualElement == null)
            return;

        root = uiDocument.rootVisualElement.Q<VisualElement>("tutorial-root");
        if (root == null)
            return;

        pages.Clear();
        root.Query<VisualElement>(className: "tutorial-page").ForEach(p => pages.Add(p));

        root.Query<Button>(className: "btn-close").ForEach(btn =>
        {
            btn.clicked -= Hide;
            btn.clicked += Hide;
        });

        root.Query<Button>(className: "btn-next").ForEach(btn =>
        {
            btn.clicked -= NextPage;
            btn.clicked += NextPage;
        });
    }

    [ContextMenu("Show")]
    public void Show()
    {
        if (root == null)
            Bind();

        if (root == null)
            return;

        root.RemoveFromClassList(HiddenClass);
        ShowPage(0);
    }

    [ContextMenu("Hide")]
    public void Hide()
    {
        if (root != null)
            root.AddToClassList(HiddenClass);

        SetAllArrowsActive(false);
    }

    public void NextPage()
    {
        if (currentPage + 1 >= pages.Count)
        {
            Hide();
            return;
        }

        ShowPage(currentPage + 1);
    }

    private void ShowPage(int index)
    {
        if (pages.Count == 0)
            return;

        currentPage = Mathf.Clamp(index, 0, pages.Count - 1);

        for (int i = 0; i < pages.Count; i++)
        {
            if (i == currentPage)
                pages[i].RemoveFromClassList(HiddenClass);
            else
                pages[i].AddToClassList(HiddenClass);
        }

        for (int i = 0; i < arrows.Count; i++)
        {
            if (arrows[i] != null)
                arrows[i].gameObject.SetActive(i == currentPage);
        }
    }

    private void SetAllArrowsActive(bool active)
    {
        for (int i = 0; i < arrows.Count; i++)
        {
            if (arrows[i] != null)
                arrows[i].gameObject.SetActive(active);
        }
    }
}
