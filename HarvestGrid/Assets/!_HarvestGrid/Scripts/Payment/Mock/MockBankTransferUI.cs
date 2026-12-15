using System;
using HarvestGrid.UI.Common;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HarvestGrid.Payment.Mock
{
    /// <summary>
    /// Giao diện chuyển khoản ngân hàng giả lập (MOCK PAYMENT – TEST ONLY).
    /// Hiển thị thông tin ngân hàng mô phỏng, trạng thái Pending và hai nút Confirm / Cancel.
    /// </summary>
    public class MockBankTransferUI : MonoBehaviour
    {
        private TextMeshProUGUI bankNameText;
        private TextMeshProUGUI detailsText;
        private TextMeshProUGUI amountCoinsText;
        private TextMeshProUGUI statusText;
        private Button confirmButton;
        private Button cancelButton;

        private string currentTransactionId;
        private Action<string> onConfirmCallback;
        private Action<string> onCancelCallback;

        public bool IsOpen => gameObject.activeSelf;

        private void OnDestroy()
        {
            if (confirmButton != null)
                confirmButton.onClick.RemoveListener(HandleConfirmClicked);

            if (cancelButton != null)
                cancelButton.onClick.RemoveListener(HandleCancelClicked);
        }

        public void Show(
            MockTransactionData transaction,
            Action<string> onConfirm,
            Action<string> onCancel)
        {
            if (transaction == null)
                return;

            currentTransactionId = transaction.transactionId;
            onConfirmCallback = onConfirm;
            onCancelCallback = onCancel;

            if (bankNameText != null)
                bankNameText.text = transaction.bankName;

            if (detailsText != null)
            {
                detailsText.text =
                    $"<b>Recipient:</b> {transaction.recipientName}\n" +
                    $"<b>Account Number:</b> {transaction.accountNumber}\n" +
                    $"<b>Transfer Content:</b> {transaction.transferContent}\n" +
                    $"<b>Transaction ID:</b> {transaction.transactionId}";
            }

            if (amountCoinsText != null)
            {
                amountCoinsText.text =
                    $"<b>Amount:</b> {transaction.FormattedAmountVnd}\n" +
                    $"<b>You will receive:</b> {transaction.coinAmount:N0} Coins";
            }

            UpdateStatus(transaction.status);
            SetButtonsInteractable(transaction.status == MockTransactionStatus.Pending);

            gameObject.SetActive(true);
            transform.SetAsLastSibling();
        }

        public void Hide()
        {
            currentTransactionId = null;
            gameObject.SetActive(false);
        }

        public void UpdateStatus(MockTransactionStatus status)
        {
            if (statusText == null)
                return;

            switch (status)
            {
                case MockTransactionStatus.Success:
                    statusText.text = "Status: SUCCESS";
                    statusText.color = new Color(0.20f, 0.56f, 0.22f, 1f);
                    break;
                case MockTransactionStatus.Cancelled:
                    statusText.text = "Status: CANCELLED";
                    statusText.color = new Color(0.45f, 0.45f, 0.45f, 1f);
                    break;
                case MockTransactionStatus.Failed:
                    statusText.text = "Status: FAILED";
                    statusText.color = new Color(0.82f, 0.22f, 0.20f, 1f);
                    break;
                default:
                    statusText.text = "Status: PENDING";
                    statusText.color = new Color(0.82f, 0.48f, 0.08f, 1f);
                    break;
            }
        }

        public void SetButtonsInteractable(bool interactable)
        {
            if (confirmButton != null)
                confirmButton.interactable = interactable;

            if (cancelButton != null)
                cancelButton.interactable = interactable;
        }

        private void HandleConfirmClicked()
        {
            if (string.IsNullOrEmpty(currentTransactionId))
                return;

            onConfirmCallback?.Invoke(currentTransactionId);
        }

        private void HandleCancelClicked()
        {
            onCancelCallback?.Invoke(currentTransactionId);
        }

        public static MockBankTransferUI CreateRuntimePanel(Transform parent)
        {
            var root = new GameObject("MockBankTransferPanel", typeof(RectTransform), typeof(MockBankTransferUI));
            root.transform.SetParent(parent, false);
            StretchFull(root.GetComponent<RectTransform>());

            // Dim background chặn click xuyên
            var dimGo = new GameObject("DimBackground", typeof(RectTransform), typeof(Image));
            dimGo.transform.SetParent(root.transform, false);
            StretchFull(dimGo.GetComponent<RectTransform>());
            var dimImg = dimGo.GetComponent<Image>();
            dimImg.color = new Color(0.05f, 0.04f, 0.02f, 0.72f);
            dimImg.raycastTarget = true;

            var safeGo = new GameObject("SafeArea", typeof(RectTransform), typeof(SafeAreaFitter));
            safeGo.transform.SetParent(root.transform, false);
            StretchFull(safeGo.GetComponent<RectTransform>());

            // Khung viền gỗ nâu
            var borderGo = new GameObject("TransferCardBorder", typeof(RectTransform), typeof(Image));
            borderGo.transform.SetParent(safeGo.transform, false);
            var borderRect = borderGo.GetComponent<RectTransform>();
            borderRect.anchorMin = new Vector2(0.5f, 0.5f);
            borderRect.anchorMax = new Vector2(0.5f, 0.5f);
            borderRect.pivot = new Vector2(0.5f, 0.5f);
            borderRect.sizeDelta = new Vector2(820f, 920f);
            borderGo.GetComponent<Image>().color = new Color(0.478f, 0.290f, 0.141f, 1f);

            // Thân card kem ấm
            var cardGo = new GameObject("TransferCard", typeof(RectTransform), typeof(Image));
            cardGo.transform.SetParent(borderGo.transform, false);
            StretchFull(cardGo.GetComponent<RectTransform>(), 8f, 8f, 8f, 8f);
            cardGo.GetComponent<Image>().color = new Color(1f, 0.965f, 0.875f, 1f);

            // Header HARVEST BANK
            var headerGo = new GameObject("Header", typeof(RectTransform), typeof(Image));
            headerGo.transform.SetParent(cardGo.transform, false);
            var headerRect = headerGo.GetComponent<RectTransform>();
            headerRect.anchorMin = new Vector2(0f, 1f);
            headerRect.anchorMax = new Vector2(1f, 1f);
            headerRect.pivot = new Vector2(0.5f, 1f);
            headerRect.sizeDelta = new Vector2(0f, 102f);
            headerGo.GetComponent<Image>().color = new Color(0.478f, 0.290f, 0.141f, 1f);

            var bankTmp = CreateTmp(headerGo.transform, "BankName", "HARVEST BANK", 40f, FontStyles.Bold, new Color(1f, 0.95f, 0.82f, 1f), TextAlignmentOptions.Center);
            StretchFull(bankTmp.rectTransform);

            // Banner cảnh báo rõ MOCK PAYMENT – TEST ONLY
            var warnGo = new GameObject("MockWarningBanner", typeof(RectTransform), typeof(Image));
            warnGo.transform.SetParent(cardGo.transform, false);
            var warnRect = warnGo.GetComponent<RectTransform>();
            warnRect.anchorMin = new Vector2(0f, 1f);
            warnRect.anchorMax = new Vector2(1f, 1f);
            warnRect.pivot = new Vector2(0.5f, 1f);
            warnRect.anchoredPosition = new Vector2(0f, -118f);
            warnRect.sizeDelta = new Vector2(-56f, 54f);
            warnGo.GetComponent<Image>().color = new Color(0.84f, 0.29f, 0.25f, 1f);

            var warnTmp = CreateTmp(warnGo.transform, "WarningText", "MOCK PAYMENT – TEST ONLY", 24f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            StretchFull(warnTmp.rectTransform);

            // Khối thông tin tài khoản chuyển khoản
            var infoBox = new GameObject("TransferInfoBox", typeof(RectTransform), typeof(Image));
            infoBox.transform.SetParent(cardGo.transform, false);
            var infoRect = infoBox.GetComponent<RectTransform>();
            infoRect.anchorMin = new Vector2(0f, 1f);
            infoRect.anchorMax = new Vector2(1f, 1f);
            infoRect.pivot = new Vector2(0.5f, 1f);
            infoRect.anchoredPosition = new Vector2(0f, -190f);
            infoRect.sizeDelta = new Vector2(-56f, 240f);
            infoBox.GetComponent<Image>().color = new Color(1f, 0.99f, 0.96f, 1f);

            var detailsTmp = CreateTmp(infoBox.transform, "DetailsText", string.Empty, 24f, FontStyles.Normal, new Color(0.23f, 0.14f, 0.06f, 1f), TextAlignmentOptions.Left);
            StretchFull(detailsTmp.rectTransform, 26f, 18f, 26f, 18f);
            detailsTmp.lineSpacing = 14f;

            // Khối số tiền & số Coins nhận
            var summaryBox = new GameObject("AmountSummaryBox", typeof(RectTransform), typeof(Image));
            summaryBox.transform.SetParent(cardGo.transform, false);
            var sumRect = summaryBox.GetComponent<RectTransform>();
            sumRect.anchorMin = new Vector2(0f, 1f);
            sumRect.anchorMax = new Vector2(1f, 1f);
            sumRect.pivot = new Vector2(0.5f, 1f);
            sumRect.anchoredPosition = new Vector2(0f, -448f);
            sumRect.sizeDelta = new Vector2(-56f, 128f);
            summaryBox.GetComponent<Image>().color = new Color(1f, 0.86f, 0.45f, 0.40f);

            var amountTmp = CreateTmp(summaryBox.transform, "AmountCoinsText", string.Empty, 27f, FontStyles.Normal, new Color(0.23f, 0.14f, 0.06f, 1f), TextAlignmentOptions.Center);
            StretchFull(amountTmp.rectTransform, 20f, 12f, 20f, 12f);
            amountTmp.lineSpacing = 12f;

            // Trạng thái giao dịch (Status: PENDING)
            var statusTmp = CreateTmp(cardGo.transform, "StatusText", "Status: PENDING", 28f, FontStyles.Bold, new Color(0.82f, 0.48f, 0.08f, 1f), TextAlignmentOptions.Center);
            statusTmp.rectTransform.anchorMin = new Vector2(0f, 1f);
            statusTmp.rectTransform.anchorMax = new Vector2(1f, 1f);
            statusTmp.rectTransform.pivot = new Vector2(0.5f, 1f);
            statusTmp.rectTransform.anchoredPosition = new Vector2(0f, -596f);
            statusTmp.rectTransform.sizeDelta = new Vector2(-56f, 48f);

            // Nút Simulate Successful Transfer (xanh lá)
            var confirmGo = new GameObject("SimulateSuccessButton", typeof(RectTransform), typeof(Image), typeof(Button));
            confirmGo.transform.SetParent(cardGo.transform, false);
            var confirmRect = confirmGo.GetComponent<RectTransform>();
            confirmRect.anchorMin = new Vector2(0f, 0f);
            confirmRect.anchorMax = new Vector2(1f, 0f);
            confirmRect.pivot = new Vector2(0.5f, 0f);
            confirmRect.anchoredPosition = new Vector2(0f, 128f);
            confirmRect.sizeDelta = new Vector2(-72f, 82f);

            var confirmImg = confirmGo.GetComponent<Image>();
            confirmImg.color = new Color(0.30f, 0.62f, 0.26f, 1f);
            var confirmBtn = confirmGo.GetComponent<Button>();
            confirmBtn.targetGraphic = confirmImg;

            var confirmLabel = CreateTmp(confirmGo.transform, "Label", "Simulate Successful Transfer", 28f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            StretchFull(confirmLabel.rectTransform);

            // Nút Cancel Transaction
            var cancelGo = new GameObject("CancelTransactionButton", typeof(RectTransform), typeof(Image), typeof(Button));
            cancelGo.transform.SetParent(cardGo.transform, false);
            var cancelRect = cancelGo.GetComponent<RectTransform>();
            cancelRect.anchorMin = new Vector2(0f, 0f);
            cancelRect.anchorMax = new Vector2(1f, 0f);
            cancelRect.pivot = new Vector2(0.5f, 0f);
            cancelRect.anchoredPosition = new Vector2(0f, 34f);
            cancelRect.sizeDelta = new Vector2(-72f, 74f);

            var cancelImg = cancelGo.GetComponent<Image>();
            cancelImg.color = new Color(0.86f, 0.78f, 0.66f, 1f);
            var cancelBtn = cancelGo.GetComponent<Button>();
            cancelBtn.targetGraphic = cancelImg;

            var cancelLabel = CreateTmp(cancelGo.transform, "Label", "Cancel Transaction", 26f, FontStyles.Bold, new Color(0.29f, 0.19f, 0.11f, 1f), TextAlignmentOptions.Center);
            StretchFull(cancelLabel.rectTransform);

            var ui = root.GetComponent<MockBankTransferUI>();
            ui.bankNameText = bankTmp;
            ui.detailsText = detailsTmp;
            ui.amountCoinsText = amountTmp;
            ui.statusText = statusTmp;
            ui.confirmButton = confirmBtn;
            ui.cancelButton = cancelBtn;

            confirmBtn.onClick.AddListener(ui.HandleConfirmClicked);
            cancelBtn.onClick.AddListener(ui.HandleCancelClicked);

            return ui;
        }

        private static TextMeshProUGUI CreateTmp(
            Transform parent,
            string name,
            string text,
            float fontSize,
            FontStyles style,
            Color color,
            TextAlignmentOptions alignment)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.fontStyle = style;
            tmp.color = color;
            tmp.alignment = alignment;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.raycastTarget = false;
            return tmp;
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

