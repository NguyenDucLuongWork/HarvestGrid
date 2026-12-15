using System.Threading.Tasks;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class AIMessage : MonoBehaviour
{
    [Header("UI")]
    [SerializeField] private TextMeshProUGUI message;
    [SerializeField] private Image relatedStuffIcon;
    [SerializeField] private RectTransform messageContainer;

    [Header("LLM")]
    [SerializeField] private LLMComunicator llm;

    [Header("Animation")]
    [SerializeField, Min(0f)] private float fadeDuration = 0.3f;
    [SerializeField, Min(0f)] private float visibleDuration = 3f;

    private CanvasGroup canvasGroup;
    private Sequence messageSequence;
    private int requestId; // used to ignore outdated LLM replies

    private void Awake()
    {
        canvasGroup = messageContainer.GetComponent<CanvasGroup>();

        if (canvasGroup == null)
            canvasGroup = messageContainer.gameObject.AddComponent<CanvasGroup>();

        canvasGroup.alpha = 0f;
        messageContainer.gameObject.SetActive(false);
    }

    public async void GetHelp()
    {
        AIRecommendation recommendation = AIHelper.HasInstance ? AIHelper.Instance.Analyse() : null;
        string original = recommendation?.scenario?.description;
        if (string.IsNullOrWhiteSpace(original))
            original = "Keep farming and check the shop for useful items.";

        int myRequest = ++requestId;

        // Show the local decision immediately; the LLM only polishes this short sentence.
        SetContent(original, null);
        string naturalized = llm != null ? await llm.HumanizeHintAsync(original) : original;

        // Object destroyed, or a newer request started while waiting.
        if (this == null || myRequest != requestId || !messageContainer.gameObject.activeSelf)
            return;

        if (!string.IsNullOrWhiteSpace(naturalized) && naturalized != original)
            SetContent(naturalized, null);
    }

    public void SetContent(string content, Sprite image, bool autoHide = true)
    {
        message.text = content;

        if (image != null)
        {
            relatedStuffIcon.gameObject.SetActive(true);
            relatedStuffIcon.sprite = image;
        }
        else
        {
            relatedStuffIcon.gameObject.SetActive(false);
        }

        ShowMessage(autoHide);
    }

    private void ShowMessage(bool autoHide)
    {
        // Cancel the previous animation and timer.
        messageSequence?.Kill();

        messageContainer.gameObject.SetActive(true);
        canvasGroup.alpha = 0f;

        messageSequence = DOTween.Sequence().Append(canvasGroup.DOFade(1f, fadeDuration));

        if (autoHide)
        {
            messageSequence
                .AppendInterval(visibleDuration)
                .Append(canvasGroup.DOFade(0f, fadeDuration))
                .OnComplete(() => messageContainer.gameObject.SetActive(false));
        }
    }

    private void OnDestroy()
    {
        messageSequence?.Kill();
    }
}
