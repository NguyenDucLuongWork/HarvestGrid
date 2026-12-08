using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HarvestGrid.UI.Common
{
    /// <summary>
    /// Quản lý Alert Popup dùng chung toàn game (persistent across scenes).
    /// Hỗ trợ chống mở chồng trùng lặp, hàng đợi thông báo và tự động dựng UI nếu chưa gắn prefab.
    /// Ví dụ sử dụng: AlertManager.Show("Đăng nhập thất bại", "Tên đăng nhập hoặc mật khẩu không chính xác.");
    /// </summary>
    public class AlertManager : MonoBehaviour
    {
        private readonly struct AlertRequest
        {
            public readonly string Title;
            public readonly string Message;
            public readonly AlertType Type;
            public readonly string OkLabel;
            public readonly Action OnClosed;

            public AlertRequest(string title, string message, AlertType type, string okLabel, Action onClosed)
            {
                Title = title ?? string.Empty;
                Message = message ?? string.Empty;
                Type = type;
                OkLabel = string.IsNullOrWhiteSpace(okLabel) ? "OK" : okLabel;
                OnClosed = onClosed;
            }

            public bool IsSameContent(in AlertRequest other)
            {
                return Type == other.Type &&
                       string.Equals(Title, other.Title, StringComparison.Ordinal) &&
                       string.Equals(Message, other.Message, StringComparison.Ordinal);
            }
        }

        [Header("Popup Configuration")]
        [Tooltip("Prefab AlertPopup (tùy chọn). Nếu để trống, AlertManager sẽ tự tạo giao diện mặc định đồng bộ phong cách Harvest Grid.")]
        [SerializeField] private AlertPopup alertPopupPrefab;

        [Tooltip("Sorting Order của Canvas overlay để luôn hiển thị phía trên mọi UI khác.")]
        [SerializeField] private int canvasSortingOrder = 5000;

        private static AlertManager instance;
        private static bool isQuitting;

        private Canvas overlayCanvas;
        private AlertPopup activePopup;
        private readonly Queue<AlertRequest> pendingQueue = new Queue<AlertRequest>();
        private AlertRequest currentRequest;
        private bool hasActiveRequest;

        public static bool IsOpen => instance != null && instance.activePopup != null && instance.activePopup.IsShowing;

        private static AlertManager EnsureInstance()
        {
            if (isQuitting)
                return null;

            if (instance != null)
                return instance;

            instance = FindAnyObjectByType<AlertManager>();
            if (instance != null)
                return instance;

            var managerObject = new GameObject("AlertManager");
            instance = managerObject.AddComponent<AlertManager>();
            return instance;
        }

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }

            instance = this;
            if (transform.parent == null)
            {
                DontDestroyOnLoad(gameObject);
            }
        }

        private void OnDestroy()
        {
            if (instance == this)
            {
                instance = null;
            }
        }

        private void OnApplicationQuit()
        {
            isQuitting = true;
        }

        /// <summary>
        /// Hiển thị Alert Popup dùng chung. Tự động bỏ qua nếu cùng nội dung đang mở hoặc đã nằm trong hàng đợi.
        /// </summary>
        public static void Show(
            string title,
            string message,
            AlertType type = AlertType.Error,
            Action onClosed = null,
            string okLabel = "OK")
        {
            AlertManager manager = EnsureInstance();
            if (manager == null)
            {
                onClosed?.Invoke();
                return;
            }

            manager.EnqueueOrShow(new AlertRequest(title, message, type, okLabel, onClosed));
        }

        public static void ShowError(string title, string message, Action onClosed = null)
        {
            Show(title, message, AlertType.Error, onClosed);
        }

        public static void ShowWarning(string title, string message, Action onClosed = null)
        {
            Show(title, message, AlertType.Warning, onClosed);
        }

        public static void ShowSuccess(string title, string message, Action onClosed = null)
        {
            Show(title, message, AlertType.Success, onClosed);
        }

        public static void ShowInfo(string title, string message, Action onClosed = null)
        {
            Show(title, message, AlertType.Info, onClosed);
        }

        public static void Hide()
        {
            if (instance != null && instance.activePopup != null)
            {
                instance.activePopup.Hide();
            }
        }

        private void EnqueueOrShow(AlertRequest request)
        {
            // Chống mở nhiều popup trùng nhau cho cùng một lỗi
            if (hasActiveRequest && currentRequest.IsSameContent(request))
                return;

            foreach (AlertRequest queued in pendingQueue)
            {
                if (queued.IsSameContent(request))
                    return;
            }

            if (hasActiveRequest)
            {
                pendingQueue.Enqueue(request);
                return;
            }

            PresentRequest(request);
        }

        private void PresentRequest(AlertRequest request)
        {
            AlertPopup popup = EnsurePopupInstance();
            if (popup == null)
            {
                request.OnClosed?.Invoke();
                return;
            }

            hasActiveRequest = true;
            currentRequest = request;

            popup.Show(
                request.Title,
                request.Message,
                request.Type,
                request.OkLabel,
                () => HandlePopupClosed(request.OnClosed));
        }

        private void HandlePopupClosed(Action userOnClosed)
        {
            hasActiveRequest = false;
            userOnClosed?.Invoke();

            if (pendingQueue.Count > 0)
            {
                AlertRequest next = pendingQueue.Dequeue();
                PresentRequest(next);
            }
        }

        private AlertPopup EnsurePopupInstance()
        {
            if (activePopup != null)
                return activePopup;

            EnsureOverlayCanvas();

            if (alertPopupPrefab != null)
            {
                activePopup = Instantiate(alertPopupPrefab, overlayCanvas.transform, false);
                activePopup.name = "AlertPopup";
                activePopup.gameObject.SetActive(false);
                return activePopup;
            }

            activePopup = BuildRuntimePopup(overlayCanvas.transform);
            activePopup.gameObject.SetActive(false);
            return activePopup;
        }

        private void EnsureOverlayCanvas()
        {
            if (overlayCanvas != null)
                return;

            var canvasGo = new GameObject("AlertOverlayCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            if (transform.parent != null)
            {
                // Nếu AlertManager nằm trên Manager (DontDestroyOnLoad), canvas con sẽ tự tồn tại theo Manager
                canvasGo.transform.SetParent(transform, false);
            }

            overlayCanvas = canvasGo.GetComponent<Canvas>();
            overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            overlayCanvas.sortingOrder = canvasSortingOrder;
            overlayCanvas.overrideSorting = true;

            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
        }

        /// <summary>
        /// Fallback dựng UI chuẩn Harvest Grid tại runtime nếu chưa gắn prefab trong scene hiện tại.
        /// </summary>
        private static AlertPopup BuildRuntimePopup(Transform parent)
        {
            var root = new GameObject("AlertPopup", typeof(RectTransform), typeof(CanvasGroup), typeof(AlertPopup));
            root.transform.SetParent(parent, false);

            var rootRect = root.GetComponent<RectTransform>();
            StretchFull(rootRect);

            var rootGroup = root.GetComponent<CanvasGroup>();
            rootGroup.alpha = 0f;
            rootGroup.interactable = false;
            rootGroup.blocksRaycasts = false;

            // 1. Nền tối mờ chặn thao tác phía dưới
            var dimGo = new GameObject("DimBackground", typeof(RectTransform), typeof(Image));
            dimGo.transform.SetParent(root.transform, false);
            StretchFull(dimGo.GetComponent<RectTransform>());
            var dimImage = dimGo.GetComponent<Image>();
            dimImage.color = new Color(0.08f, 0.06f, 0.04f, 0.62f);
            dimImage.raycastTarget = true;

            // 2. Hộp thoại chính giữa màn hình (phong cách nông trại ấm áp)
            var dialogGo = new GameObject("DialogBox", typeof(RectTransform), typeof(Image));
            dialogGo.transform.SetParent(root.transform, false);
            var dialogRect = dialogGo.GetComponent<RectTransform>();
            dialogRect.anchorMin = new Vector2(0.5f, 0.5f);
            dialogRect.anchorMax = new Vector2(0.5f, 0.5f);
            dialogRect.pivot = new Vector2(0.5f, 0.5f);
            dialogRect.anchoredPosition = Vector2.zero;
            dialogRect.sizeDelta = new Vector2(760f, 430f);

            var dialogBg = dialogGo.GetComponent<Image>();
            dialogBg.color = new Color(1f, 0.97f, 0.91f, 1f); // Kem ấm
            dialogBg.raycastTarget = true;

            // 3. Thanh tiêu đề phía trên
            var headerGo = new GameObject("HeaderBar", typeof(RectTransform), typeof(Image));
            headerGo.transform.SetParent(dialogGo.transform, false);
            var headerRect = headerGo.GetComponent<RectTransform>();
            headerRect.anchorMin = new Vector2(0f, 1f);
            headerRect.anchorMax = new Vector2(1f, 1f);
            headerRect.pivot = new Vector2(0.5f, 1f);
            headerRect.anchoredPosition = Vector2.zero;
            headerRect.sizeDelta = new Vector2(0f, 96f);

            var headerImage = headerGo.GetComponent<Image>();
            headerImage.color = new Color(0.84f, 0.29f, 0.25f, 1f);

            // 4. Text tiêu đề
            var titleGo = new GameObject("TitleText", typeof(RectTransform), typeof(TextMeshProUGUI));
            titleGo.transform.SetParent(headerGo.transform, false);
            StretchFull(titleGo.GetComponent<RectTransform>(), 32f, 12f, 32f, 12f);
            var titleTmp = titleGo.GetComponent<TextMeshProUGUI>();
            titleTmp.alignment = TextAlignmentOptions.Center;
            titleTmp.fontSize = 36f;
            titleTmp.fontStyle = FontStyles.Bold;
            titleTmp.color = Color.white;
            titleTmp.textWrappingMode = TextWrappingModes.Normal;

            // 5. Text nội dung thông báo
            var messageGo = new GameObject("MessageText", typeof(RectTransform), typeof(TextMeshProUGUI));
            messageGo.transform.SetParent(dialogGo.transform, false);
            var messageRect = messageGo.GetComponent<RectTransform>();
            messageRect.anchorMin = new Vector2(0f, 0f);
            messageRect.anchorMax = new Vector2(1f, 1f);
            messageRect.offsetMin = new Vector2(44f, 124f);
            messageRect.offsetMax = new Vector2(-44f, -116f);

            var messageTmp = messageGo.GetComponent<TextMeshProUGUI>();
            messageTmp.alignment = TextAlignmentOptions.Center;
            messageTmp.fontSize = 30f;
            messageTmp.color = new Color(0.29f, 0.20f, 0.13f, 1f); // Nâu đậm dễ đọc
            messageTmp.textWrappingMode = TextWrappingModes.Normal;

            // 6. Nút OK
            var okGo = new GameObject("OkButton", typeof(RectTransform), typeof(Image), typeof(Button));
            okGo.transform.SetParent(dialogGo.transform, false);
            var okRect = okGo.GetComponent<RectTransform>();
            okRect.anchorMin = new Vector2(0.5f, 0f);
            okRect.anchorMax = new Vector2(0.5f, 0f);
            okRect.pivot = new Vector2(0.5f, 0f);
            okRect.anchoredPosition = new Vector2(0f, 32f);
            okRect.sizeDelta = new Vector2(240f, 74f);

            var okImage = okGo.GetComponent<Image>();
            okImage.color = new Color(0.84f, 0.29f, 0.25f, 1f);

            var okButton = okGo.GetComponent<Button>();
            okButton.targetGraphic = okImage;

            var okTextGo = new GameObject("OkButtonText", typeof(RectTransform), typeof(TextMeshProUGUI));
            okTextGo.transform.SetParent(okGo.transform, false);
            StretchFull(okTextGo.GetComponent<RectTransform>());
            var okTmp = okTextGo.GetComponent<TextMeshProUGUI>();
            okTmp.text = "OK";
            okTmp.alignment = TextAlignmentOptions.Center;
            okTmp.fontSize = 32f;
            okTmp.fontStyle = FontStyles.Bold;
            okTmp.color = Color.white;

            var popup = root.GetComponent<AlertPopup>();
            popup.ConfigureRuntimeReferences(
                rootGroup,
                dialogRect,
                dimImage,
                headerImage,
                titleTmp,
                messageTmp,
                okButton,
                okTmp);

            return popup;
        }

        private static void StretchFull(RectTransform rect, float left = 0f, float top = 0f, float right = 0f, float bottom = 0f)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
        }
    }
}

