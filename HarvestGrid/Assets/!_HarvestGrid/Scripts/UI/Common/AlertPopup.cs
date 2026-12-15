using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace HarvestGrid.UI.Common
{
    public enum AlertType
    {
        Info,
        Success,
        Warning,
        Error
    }

    /// <summary>
    /// Modal Alert Popup tái sử dụng cho toàn bộ game (Login, Register, Home, Gameplay).
    /// Hỗ trợ nền tối mờ chặn thao tác phía dưới, tiêu đề, nội dung, nút OK và hiệu ứng Fade In/Out.
    /// </summary>
    public class AlertPopup : MonoBehaviour
    {
        [Header("Core References")]
        [SerializeField] private CanvasGroup rootCanvasGroup;
        [SerializeField] private RectTransform dialogContainer;
        [SerializeField] private Image dimBackground;
        [SerializeField] private Image headerAccentBar;

        [Header("Text & Button References")]
        [SerializeField] private TextMeshProUGUI titleText;
        [SerializeField] private TextMeshProUGUI messageText;
        [SerializeField] private Button okButton;
        [SerializeField] private TextMeshProUGUI okButtonText;

        [Header("Animation")]
        [SerializeField] private float fadeDuration = 0.18f;
        [SerializeField] private float hiddenScale = 0.92f;

        private static readonly Color ErrorAccentColor = new Color(0.84f, 0.29f, 0.25f, 1f);
        private static readonly Color WarningAccentColor = new Color(0.86f, 0.56f, 0.16f, 1f);
        private static readonly Color SuccessAccentColor = new Color(0.28f, 0.62f, 0.30f, 1f);
        private static readonly Color InfoAccentColor = new Color(0.24f, 0.52f, 0.72f, 1f);

        private Coroutine transitionCoroutine;
        private Action onClosedCallback;
        private bool isClosing;

        public bool IsShowing { get; private set; }

        private void Awake()
        {
            if (okButton != null)
            {
                okButton.onClick.RemoveListener(HandleOkClicked);
                okButton.onClick.AddListener(HandleOkClicked);
            }

            if (rootCanvasGroup != null && !IsShowing)
            {
                rootCanvasGroup.alpha = 0f;
                rootCanvasGroup.interactable = false;
                rootCanvasGroup.blocksRaycasts = false;
            }
        }

        private void OnDestroy()
        {
            if (okButton != null)
            {
                okButton.onClick.RemoveListener(HandleOkClicked);
            }
        }

        private void Update()
        {
            if (!IsShowing || isClosing)
                return;

            if (WasDismissKeyPressed())
            {
                HandleOkClicked();
            }
        }

        private static bool WasDismissKeyPressed()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null &&
                (kb.escapeKey.wasPressedThisFrame ||
                 kb.enterKey.wasPressedThisFrame ||
                 kb.numpadEnterKey.wasPressedThisFrame))
            {
                return true;
            }
            return false;
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKeyDown(KeyCode.Escape) ||
                   Input.GetKeyDown(KeyCode.Return) ||
                   Input.GetKeyDown(KeyCode.KeypadEnter);
#else
            return false;
#endif
        }

        public void ConfigureRuntimeReferences(
            CanvasGroup canvasGroup,
            RectTransform container,
            Image overlay,
            Image accentBar,
            TextMeshProUGUI title,
            TextMeshProUGUI message,
            Button button,
            TextMeshProUGUI buttonText)
        {
            rootCanvasGroup = canvasGroup;
            dialogContainer = container;
            dimBackground = overlay;
            headerAccentBar = accentBar;
            titleText = title;
            messageText = message;
            okButton = button;
            okButtonText = buttonText;

            if (okButton != null)
            {
                okButton.onClick.RemoveListener(HandleOkClicked);
                okButton.onClick.AddListener(HandleOkClicked);
            }
        }

        public void Show(
            string title,
            string message,
            AlertType type = AlertType.Error,
            string okLabel = "OK",
            Action onClosed = null)
        {
            onClosedCallback = onClosed;
            isClosing = false;
            IsShowing = true;

            if (titleText != null)
                titleText.text = string.IsNullOrWhiteSpace(title) ? GetDefaultTitle(type) : title;

            if (messageText != null)
                messageText.text = string.IsNullOrWhiteSpace(message)
                    ? "Something went wrong. Please try again later."
                    : message;

            if (okButtonText != null)
                okButtonText.text = string.IsNullOrWhiteSpace(okLabel) ? "OK" : okLabel;

            ApplyVisualStyle(type);

            if (!gameObject.activeSelf)
                gameObject.SetActive(true);

            if (rootCanvasGroup != null)
            {
                rootCanvasGroup.interactable = true;
                rootCanvasGroup.blocksRaycasts = true;
            }

            if (transitionCoroutine != null)
                StopCoroutine(transitionCoroutine);

            transitionCoroutine = StartCoroutine(AnimateVisibility(show: true));
        }

        public void Hide()
        {
            if (!IsShowing || isClosing)
                return;

            isClosing = true;

            if (rootCanvasGroup != null)
            {
                rootCanvasGroup.interactable = false;
            }

            if (!gameObject.activeInHierarchy)
            {
                FinalizeClose();
                return;
            }

            if (transitionCoroutine != null)
                StopCoroutine(transitionCoroutine);

            transitionCoroutine = StartCoroutine(AnimateVisibility(show: false));
        }

        private void HandleOkClicked()
        {
            Hide();
        }

        private IEnumerator AnimateVisibility(bool show)
        {
            float duration = Mathf.Max(0.01f, fadeDuration);
            float startAlpha = rootCanvasGroup != null ? rootCanvasGroup.alpha : (show ? 0f : 1f);
            float targetAlpha = show ? 1f : 0f;

            Vector3 startScale = dialogContainer != null
                ? (show ? Vector3.one * hiddenScale : dialogContainer.localScale)
                : Vector3.one;
            Vector3 targetScale = show ? Vector3.one : Vector3.one * hiddenScale;

            if (dialogContainer != null && show)
                dialogContainer.localScale = startScale;

            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float eased = 1f - Mathf.Pow(1f - t, 3f);

                if (rootCanvasGroup != null)
                    rootCanvasGroup.alpha = Mathf.Lerp(startAlpha, targetAlpha, eased);

                if (dialogContainer != null)
                    dialogContainer.localScale = Vector3.Lerp(startScale, targetScale, eased);

                yield return null;
            }

            if (rootCanvasGroup != null)
                rootCanvasGroup.alpha = targetAlpha;

            if (dialogContainer != null)
                dialogContainer.localScale = targetScale;

            transitionCoroutine = null;

            if (!show)
            {
                FinalizeClose();
            }
        }

        private void FinalizeClose()
        {
            IsShowing = false;
            isClosing = false;

            if (rootCanvasGroup != null)
            {
                rootCanvasGroup.alpha = 0f;
                rootCanvasGroup.interactable = false;
                rootCanvasGroup.blocksRaycasts = false;
            }

            gameObject.SetActive(false);

            Action callback = onClosedCallback;
            onClosedCallback = null;
            callback?.Invoke();
        }

        private void ApplyVisualStyle(AlertType type)
        {
            Color accent = GetAccentColor(type);

            if (headerAccentBar != null)
                headerAccentBar.color = accent;

            if (okButton != null && okButton.targetGraphic != null)
                okButton.targetGraphic.color = accent;
        }

        private static Color GetAccentColor(AlertType type)
        {
            return type switch
            {
                AlertType.Success => SuccessAccentColor,
                AlertType.Warning => WarningAccentColor,
                AlertType.Info => InfoAccentColor,
                _ => ErrorAccentColor
            };
        }

        private static string GetDefaultTitle(AlertType type)
        {
            return type switch
            {
                AlertType.Success => "Success",
                AlertType.Warning => "Warning",
                AlertType.Info => "Notice",
                _ => "Error"
            };
        }
    }
}

