using System;
using System.Collections.Generic;
using HarvestGrid.UI.Common;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HarvestGrid.Payment.Mock
{
    /// <summary>
    /// Giao diện Coin Shop theo phong cách Cozy Farming của Harvest Grid.
    /// Tái sử dụng cùng panel (không tạo duplicate UI hay duplicate listener khi đóng/mở nhiều lần).
    /// </summary>
    public class CoinShopUI : MonoBehaviour
    {
        private TextMeshProUGUI balanceText;
        private Button closeButton;
        private Transform packageListContainer;

        private readonly List<GameObject> spawnedRows = new List<GameObject>();
        private Action<CoinPackageData> onPackageSelected;
        private Action onCloseRequested;

        public bool IsOpen => gameObject.activeSelf;

        private void OnEnable()
        {
            UserManager.OnCoinsChanged += HandleCoinsChanged;
        }

        private void OnDisable()
        {
            UserManager.OnCoinsChanged -= HandleCoinsChanged;
        }

        private void OnDestroy()
        {
            UserManager.OnCoinsChanged -= HandleCoinsChanged;
            if (closeButton != null)
                closeButton.onClick.RemoveListener(HandleCloseClicked);
        }

        public void Show(
            IReadOnlyList<CoinPackageData> packages,
            int currentCoins,
            Action<CoinPackageData> onSelectPackage,
            Action onClose)
        {
            onPackageSelected = onSelectPackage;
            onCloseRequested = onClose;

            UpdateBalanceDisplay(currentCoins);
            RebuildPackageList(packages);

            gameObject.SetActive(true);
            transform.SetAsLastSibling();
        }

        public void Hide()
        {
            gameObject.SetActive(false);
        }

        public void UpdateBalanceDisplay(int coins)
        {
            if (balanceText != null)
                balanceText.text = $"Current Coins: {coins:N0}";
        }

        private void HandleCoinsChanged(int newCoins)
        {
            UpdateBalanceDisplay(newCoins);
        }

        private void HandleCloseClicked()
        {
            onCloseRequested?.Invoke();
        }

        private void RebuildPackageList(IReadOnlyList<CoinPackageData> packages)
        {
            if (packageListContainer == null)
                return;

            for (int i = 0; i < spawnedRows.Count; i++)
            {
                if (spawnedRows[i] != null)
                    Destroy(spawnedRows[i]);
            }
            spawnedRows.Clear();

            if (packages == null)
                return;

            for (int i = 0; i < packages.Count; i++)
            {
                CoinPackageData pkg = packages[i];
                if (pkg == null) continue;
                spawnedRows.Add(CreatePackageRow(packageListContainer, pkg));
            }
        }

        private GameObject CreatePackageRow(Transform parent, CoinPackageData pkg)
        {
            var rowGo = new GameObject($"Pack_{pkg.packageId}", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            rowGo.transform.SetParent(parent, false);

            var layoutElem = rowGo.GetComponent<LayoutElement>();
            layoutElem.preferredHeight = 132f;
            layoutElem.flexibleWidth = 1f;

            var rowBg = rowGo.GetComponent<Image>();
            rowBg.color = new Color(1f, 0.985f, 0.94f, 1f);

            // Badge góc trái trên (nếu có: POPULAR / BEST VALUE)
            if (!string.IsNullOrWhiteSpace(pkg.badgeText))
            {
                var badgeGo = new GameObject("Badge", typeof(RectTransform), typeof(Image));
                badgeGo.transform.SetParent(rowGo.transform, false);
                var badgeRect = badgeGo.GetComponent<RectTransform>();
                badgeRect.anchorMin = new Vector2(0f, 1f);
                badgeRect.anchorMax = new Vector2(0f, 1f);
                badgeRect.pivot = new Vector2(0f, 1f);
                badgeRect.anchoredPosition = new Vector2(20f, 10f);
                badgeRect.sizeDelta = new Vector2(150f, 30f);

                badgeGo.GetComponent<Image>().color = new Color(0.93f, 0.59f, 0.24f, 1f);

                var badgeText = CreateTmp(badgeGo.transform, "BadgeText", pkg.badgeText, 16f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
                StretchFull(badgeText.rectTransform);
            }

            // Coin icon circle (vàng ấm đồng bộ HUD)
            var iconGo = new GameObject("CoinIcon", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(rowGo.transform, false);
            var iconRect = iconGo.GetComponent<RectTransform>();
            iconRect.anchorMin = new Vector2(0f, 0.5f);
            iconRect.anchorMax = new Vector2(0f, 0.5f);
            iconRect.pivot = new Vector2(0f, 0.5f);
            iconRect.anchoredPosition = new Vector2(24f, 0f);
            iconRect.sizeDelta = new Vector2(76f, 76f);
            iconGo.GetComponent<Image>().color = new Color(1f, 0.78f, 0.10f, 1f);

            var coinSymbol = CreateTmp(iconGo.transform, "Symbol", "C", 38f, FontStyles.Bold, new Color(0.48f, 0.29f, 0.14f, 1f), TextAlignmentOptions.Center);
            StretchFull(coinSymbol.rectTransform);

            // Tên gói + số Coins
            var nameTmp = CreateTmp(rowGo.transform, "PackName", pkg.displayName, 26f, FontStyles.Bold, new Color(0.23f, 0.14f, 0.06f, 1f), TextAlignmentOptions.Left);
            nameTmp.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            nameTmp.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            nameTmp.rectTransform.offsetMin = new Vector2(120f, 6f);
            nameTmp.rectTransform.offsetMax = new Vector2(-240f, 44f);

            var coinsTmp = CreateTmp(rowGo.transform, "CoinAmount", $"{pkg.FormattedCoinAmount}  •  {pkg.FormattedPriceVnd}", 22f, FontStyles.Normal, new Color(0.48f, 0.32f, 0.16f, 1f), TextAlignmentOptions.Left);
            coinsTmp.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            coinsTmp.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            coinsTmp.rectTransform.offsetMin = new Vector2(120f, -38f);
            coinsTmp.rectTransform.offsetMax = new Vector2(-240f, 2f);

            // Nút Buy (xanh lá nông trại)
            var buyGo = new GameObject("BuyButton", typeof(RectTransform), typeof(Image), typeof(Button));
            buyGo.transform.SetParent(rowGo.transform, false);
            var buyRect = buyGo.GetComponent<RectTransform>();
            buyRect.anchorMin = new Vector2(1f, 0.5f);
            buyRect.anchorMax = new Vector2(1f, 0.5f);
            buyRect.pivot = new Vector2(1f, 0.5f);
            buyRect.anchoredPosition = new Vector2(-22f, 0f);
            buyRect.sizeDelta = new Vector2(190f, 68f);

            var buyImg = buyGo.GetComponent<Image>();
            buyImg.color = new Color(0.30f, 0.62f, 0.26f, 1f);

            var buyBtn = buyGo.GetComponent<Button>();
            buyBtn.targetGraphic = buyImg;
            buyBtn.onClick.AddListener(() => onPackageSelected?.Invoke(pkg));

            var buyLabel = CreateTmp(buyGo.transform, "BuyLabel", "BUY", 26f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            StretchFull(buyLabel.rectTransform);

            return rowGo;
        }

        public static CoinShopUI CreateRuntimePanel(Transform parent)
        {
            var root = new GameObject("CoinShopPanel", typeof(RectTransform), typeof(CoinShopUI));
            root.transform.SetParent(parent, false);
            StretchFull(root.GetComponent<RectTransform>());

            // Dim background chặn thao tác phía sau
            var dimGo = new GameObject("DimBackground", typeof(RectTransform), typeof(Image));
            dimGo.transform.SetParent(root.transform, false);
            StretchFull(dimGo.GetComponent<RectTransform>());
            var dimImg = dimGo.GetComponent<Image>();
            dimImg.color = new Color(0.08f, 0.05f, 0.03f, 0.65f);
            dimImg.raycastTarget = true;

            // Safe area wrapper
            var safeGo = new GameObject("SafeArea", typeof(RectTransform), typeof(SafeAreaFitter));
            safeGo.transform.SetParent(root.transform, false);
            StretchFull(safeGo.GetComponent<RectTransform>());

            // Khung viền gỗ nâu ấm (#7A4A24)
            var borderGo = new GameObject("ShopCardBorder", typeof(RectTransform), typeof(Image));
            borderGo.transform.SetParent(safeGo.transform, false);
            var borderRect = borderGo.GetComponent<RectTransform>();
            borderRect.anchorMin = new Vector2(0.5f, 0.5f);
            borderRect.anchorMax = new Vector2(0.5f, 0.5f);
            borderRect.pivot = new Vector2(0.5f, 0.5f);
            borderRect.sizeDelta = new Vector2(840f, 940f);
            borderGo.GetComponent<Image>().color = new Color(0.478f, 0.290f, 0.141f, 1f);

            // Thân card kem ấm (#FFF3D1) đồng bộ HUD
            var cardGo = new GameObject("ShopCard", typeof(RectTransform), typeof(Image));
            cardGo.transform.SetParent(borderGo.transform, false);
            StretchFull(cardGo.GetComponent<RectTransform>(), 8f, 8f, 8f, 8f);
            cardGo.GetComponent<Image>().color = new Color(1f, 0.953f, 0.820f, 1f);

            // Header bar
            var headerGo = new GameObject("Header", typeof(RectTransform), typeof(Image));
            headerGo.transform.SetParent(cardGo.transform, false);
            var headerRect = headerGo.GetComponent<RectTransform>();
            headerRect.anchorMin = new Vector2(0f, 1f);
            headerRect.anchorMax = new Vector2(1f, 1f);
            headerRect.pivot = new Vector2(0.5f, 1f);
            headerRect.sizeDelta = new Vector2(0f, 108f);
            headerGo.GetComponent<Image>().color = new Color(0.478f, 0.290f, 0.141f, 1f);

            var titleTmp = CreateTmp(headerGo.transform, "Title", "COIN SHOP", 42f, FontStyles.Bold, new Color(1f, 0.95f, 0.82f, 1f), TextAlignmentOptions.Center);
            StretchFull(titleTmp.rectTransform, 90f, 8f, 90f, 8f);

            // Close button (X)
            var closeGo = new GameObject("CloseButton", typeof(RectTransform), typeof(Image), typeof(Button));
            closeGo.transform.SetParent(headerGo.transform, false);
            var closeRect = closeGo.GetComponent<RectTransform>();
            closeRect.anchorMin = new Vector2(1f, 0.5f);
            closeRect.anchorMax = new Vector2(1f, 0.5f);
            closeRect.pivot = new Vector2(1f, 0.5f);
            closeRect.anchoredPosition = new Vector2(-18f, 0f);
            closeRect.sizeDelta = new Vector2(68f, 68f);

            var closeImg = closeGo.GetComponent<Image>();
            closeImg.color = new Color(0.84f, 0.29f, 0.25f, 1f);
            var closeBtn = closeGo.GetComponent<Button>();
            closeBtn.targetGraphic = closeImg;

            var closeLabel = CreateTmp(closeGo.transform, "X", "X", 34f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            StretchFull(closeLabel.rectTransform);

            // Current balance pill
            var balGo = new GameObject("BalanceBar", typeof(RectTransform), typeof(Image));
            balGo.transform.SetParent(cardGo.transform, false);
            var balRect = balGo.GetComponent<RectTransform>();
            balRect.anchorMin = new Vector2(0f, 1f);
            balRect.anchorMax = new Vector2(1f, 1f);
            balRect.pivot = new Vector2(0.5f, 1f);
            balRect.anchoredPosition = new Vector2(0f, -124f);
            balRect.sizeDelta = new Vector2(-56f, 66f);
            balGo.GetComponent<Image>().color = new Color(1f, 0.86f, 0.45f, 0.45f);

            var balTmp = CreateTmp(balGo.transform, "BalanceText", "Current Coins: 0", 28f, FontStyles.Bold, new Color(0.23f, 0.14f, 0.06f, 1f), TextAlignmentOptions.Center);
            StretchFull(balTmp.rectTransform);

            // Package list container (VerticalLayoutGroup)
            var listGo = new GameObject("PackageList", typeof(RectTransform), typeof(VerticalLayoutGroup));
            listGo.transform.SetParent(cardGo.transform, false);
            var listRect = listGo.GetComponent<RectTransform>();
            listRect.anchorMin = new Vector2(0f, 0f);
            listRect.anchorMax = new Vector2(1f, 1f);
            listRect.offsetMin = new Vector2(28f, 76f);
            listRect.offsetMax = new Vector2(-28f, -210f);

            var vlg = listGo.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 18f;
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            // Footer notice (TEST ONLY)
            var footerTmp = CreateTmp(cardGo.transform, "TestNotice", "MOCK PAYMENT – TEST ONLY (No real money is charged)", 20f, FontStyles.Italic, new Color(0.58f, 0.25f, 0.18f, 1f), TextAlignmentOptions.Center);
            footerTmp.rectTransform.anchorMin = new Vector2(0f, 0f);
            footerTmp.rectTransform.anchorMax = new Vector2(1f, 0f);
            footerTmp.rectTransform.pivot = new Vector2(0.5f, 0f);
            footerTmp.rectTransform.anchoredPosition = new Vector2(0f, 18f);
            footerTmp.rectTransform.sizeDelta = new Vector2(-40f, 40f);

            var ui = root.GetComponent<CoinShopUI>();
            ui.balanceText = balTmp;
            ui.closeButton = closeBtn;
            ui.packageListContainer = listGo.transform;
            closeBtn.onClick.AddListener(ui.HandleCloseClicked);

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

