using System;
using System.Collections.Generic;
using System.IO;
using HarvestGrid.UI;
using HarvestGrid.UI.Common;
using UnityEngine;
using UnityEngine.UI;

namespace HarvestGrid.Payment.Mock
{
    /// <summary>
    /// Quản lý luồng nạp Coins chuyển khoản giả lập (MOCK PAYMENT - TEST ONLY).
    /// LƯU Ý: Chỉ phục vụ kiểm thử nội bộ; KHÔNG sử dụng cho thanh toán thật trên production.
    /// </summary>
    public class MockPaymentManager : MonoBehaviour
    {
        [Serializable]
        private class MockTransactionHistoryWrapper
        {
            public List<MockTransactionData> transactions = new List<MockTransactionData>();
        }

        [Header("Mock Bank Info (Test Only)")]
        [SerializeField] private string mockBankName = "HARVEST BANK";
        [SerializeField] private string mockRecipientName = "HARVEST GRID";
        [SerializeField] private string mockAccountNumber = "0123456789";

        [Header("Coin Packages (Configurable)")]
        [SerializeField] private List<CoinPackageData> coinPackages = new List<CoinPackageData>
        {
            new CoinPackageData { packageId = "pack_small",  displayName = "Small Pack",  coinAmount = 100,  priceVnd = 10000,  badgeText = string.Empty },
            new CoinPackageData { packageId = "pack_medium", displayName = "Medium Pack", coinAmount = 500,  priceVnd = 50000,  badgeText = "POPULAR" },
            new CoinPackageData { packageId = "pack_large",  displayName = "Large Pack",  coinAmount = 1200, priceVnd = 100000, badgeText = string.Empty },
            new CoinPackageData { packageId = "pack_mega",   displayName = "Mega Pack",   coinAmount = 3000, priceVnd = 200000, badgeText = "BEST VALUE" }
        };

        [Header("Optional UI References (Auto-created if empty)")]
        [SerializeField] private CoinShopUI coinShopUI;
        [SerializeField] private MockBankTransferUI bankTransferUI;
        [SerializeField] private int canvasSortingOrder = 4000;

        private const string MockHistoryFileName = "mock_payment_history_test_only.json";

        private static MockPaymentManager instance;
        private static bool isQuitting;

        private Canvas paymentOverlayCanvas;
        private MockTransactionData activeTransaction;
        private readonly HashSet<string> processedTransactionIds = new HashSet<string>();
        private readonly List<MockTransactionData> transactionHistory = new List<MockTransactionData>();
        private int transactionSequence;
        private bool isConfirming;

        public static MockPaymentManager Instance => EnsureInstance();
        public IReadOnlyList<CoinPackageData> CoinPackages => coinPackages;
        public MockTransactionData ActiveTransaction => activeTransaction;

        public event Action<MockTransactionData> OnTransactionCompleted;

        private static MockPaymentManager EnsureInstance()
        {
            if (isQuitting)
                return null;

            if (instance != null)
                return instance;

            instance = FindAnyObjectByType<MockPaymentManager>();
            if (instance != null)
                return instance;

            var go = new GameObject("MockPaymentManager");
            instance = go.AddComponent<MockPaymentManager>();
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

            EnsureDefaultPackages();
            LoadLocalMockHistory();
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

        public static void OpenCoinShop()
        {
            MockPaymentManager mgr = EnsureInstance();
            if (mgr == null) return;
            mgr.ShowCoinShopInternal();
        }

        public void ShowCoinShopInternal()
        {
            EnsureUiPanels();
            if (bankTransferUI != null && bankTransferUI.IsOpen)
            {
                bankTransferUI.Hide();
            }

            coinShopUI.Show(coinPackages, GetCurrentCoins(), HandlePackageSelected, CloseAllPanels);
        }

        public void CloseAllPanels()
        {
            if (bankTransferUI != null)
                bankTransferUI.Hide();

            if (coinShopUI != null)
                coinShopUI.Hide();
        }

        private void HandlePackageSelected(CoinPackageData package)
        {
            if (package == null || package.coinAmount <= 0 || package.priceVnd <= 0)
            {
                AlertManager.ShowError("Invalid Package", "The selected coin package is invalid.");
                return;
            }

            if (isConfirming)
                return;

            // Tạo giao dịch trạng thái Pending — KHÔNG cộng Coins tại bước này.
            activeTransaction = CreatePendingTransaction(package);

            EnsureUiPanels();
            bankTransferUI.Show(
                activeTransaction,
                HandleConfirmTransferClicked,
                HandleCancelTransferClicked);
        }

        private void HandleConfirmTransferClicked(string transactionId)
        {
            if (isConfirming)
                return;

            if (activeTransaction == null ||
                string.IsNullOrEmpty(transactionId) ||
                !string.Equals(activeTransaction.transactionId, transactionId, StringComparison.Ordinal))
            {
                AlertManager.ShowError("Invalid Transaction", "No matching pending transaction was found.");
                return;
            }

            // Chống xử lý lặp cho giao dịch đã Success hoặc đã xử lý trước đó
            if (activeTransaction.isProcessed ||
                activeTransaction.status != MockTransactionStatus.Pending ||
                processedTransactionIds.Contains(activeTransaction.transactionId))
            {
                AlertManager.ShowWarning("Already Processed", "This transaction has already been processed.");
                return;
            }

            if (!UserManager.HasInstance)
            {
                activeTransaction.status = MockTransactionStatus.Failed;
                AlertManager.ShowError("Payment Failed", "Player profile manager is unavailable. No coins were added.");
                return;
            }

            isConfirming = true;
            if (bankTransferUI != null)
                bankTransferUI.SetButtonsInteractable(false);

            try
            {
                int coinsToAdd = activeTransaction.coinAmount;

                // Đánh dấu trước để chống race/double-click; nếu save lỗi sẽ hoàn tác hợp lý
                bool saved = UserManager.Instance.TryAddCoinsAndSave(coinsToAdd, out string saveError);

                if (!saved)
                {
                    activeTransaction.status = MockTransactionStatus.Failed;
                    activeTransaction.processedAtUtc = DateTime.UtcNow.ToString("o");
                    RecordTransaction(activeTransaction);

                    if (bankTransferUI != null)
                    {
                        bankTransferUI.UpdateStatus(MockTransactionStatus.Failed);
                        bankTransferUI.SetButtonsInteractable(true);
                    }

                    AlertManager.ShowError(
                        "Payment Failed",
                        string.IsNullOrWhiteSpace(saveError)
                            ? "Could not save your coin balance. No coins were added."
                            : $"{saveError} No coins were added.");
                    return;
                }

                // Lưu thành công -> chốt Success & khóa giao dịch vĩnh viễn
                activeTransaction.status = MockTransactionStatus.Success;
                activeTransaction.isProcessed = true;
                activeTransaction.processedAtUtc = DateTime.UtcNow.ToString("o");
                processedTransactionIds.Add(activeTransaction.transactionId);
                RecordTransaction(activeTransaction);

                MockTransactionData completed = activeTransaction;
                activeTransaction = null;

                if (bankTransferUI != null)
                    bankTransferUI.Hide();

                if (coinShopUI != null && coinShopUI.IsOpen)
                    coinShopUI.UpdateBalanceDisplay(GetCurrentCoins());

                OnTransactionCompleted?.Invoke(completed);

                Debug.Log($"[MockPayment] TEST transaction {completed.transactionId} succeeded (+{completed.coinAmount} Coins).");

                AlertManager.ShowSuccess(
                    "Payment Successful!",
                    $"You received {completed.coinAmount:N0} Coins.");
            }
            catch (Exception ex)
            {
                Debug.LogError($"[MockPayment] Exception during mock transfer confirmation: {ex}");
                if (activeTransaction != null)
                {
                    activeTransaction.status = MockTransactionStatus.Failed;
                }
                AlertManager.ShowError("Payment Failed", "An unexpected error occurred. Please try again.");
            }
            finally
            {
                isConfirming = false;
            }
        }

        private void HandleCancelTransferClicked(string transactionId)
        {
            if (isConfirming)
                return;

            if (activeTransaction != null &&
                string.Equals(activeTransaction.transactionId, transactionId, StringComparison.Ordinal) &&
                activeTransaction.status == MockTransactionStatus.Pending)
            {
                activeTransaction.status = MockTransactionStatus.Cancelled;
                activeTransaction.processedAtUtc = DateTime.UtcNow.ToString("o");
                RecordTransaction(activeTransaction);
                Debug.Log($"[MockPayment] TEST transaction {activeTransaction.transactionId} cancelled by user.");
            }

            activeTransaction = null;

            if (bankTransferUI != null)
                bankTransferUI.Hide();

            // Quay lại Coin Shop mà không thay đổi số Coins
            if (coinShopUI != null && coinShopUI.IsOpen)
                coinShopUI.UpdateBalanceDisplay(GetCurrentCoins());
        }

        private MockTransactionData CreatePendingTransaction(CoinPackageData package)
        {
            transactionSequence++;
            int randomCode = UnityEngine.Random.Range(1000, 9999);
            string seqPart = $"TRX{transactionSequence:D3}";
            string uniqueId = $"MOCK-{DateTime.UtcNow:yyyyMMddHHmmss}-{seqPart}-{randomCode}";
            string transferContent = $"HG-{randomCode}-{seqPart}";

            string playerId = !string.IsNullOrEmpty(AuthSession.UserId)
                ? AuthSession.UserId
                : (UserManager.HasInstance && UserManager.Instance.userData != null
                    ? UserManager.Instance.userData.userId
                    : "LOCAL_TEST_PLAYER");

            return new MockTransactionData
            {
                transactionId = uniqueId,
                playerId = playerId,
                coinPackageId = package.packageId,
                packageName = package.displayName,
                coinAmount = package.coinAmount,
                amountVnd = package.priceVnd,
                bankName = mockBankName,
                recipientName = mockRecipientName,
                accountNumber = mockAccountNumber,
                transferContent = transferContent,
                status = MockTransactionStatus.Pending,
                createdAtUtc = DateTime.UtcNow.ToString("o"),
                processedAtUtc = string.Empty,
                isProcessed = false
            };
        }

        private static int GetCurrentCoins()
        {
            return UserManager.HasInstance ? UserManager.Instance.CurrentCoins : 0;
        }

        private void EnsureDefaultPackages()
        {
            if (coinPackages != null && coinPackages.Count > 0)
                return;

            coinPackages = new List<CoinPackageData>
            {
                new CoinPackageData { packageId = "pack_small",  displayName = "Small Pack",  coinAmount = 100,  priceVnd = 10000,  badgeText = string.Empty },
                new CoinPackageData { packageId = "pack_medium", displayName = "Medium Pack", coinAmount = 500,  priceVnd = 50000,  badgeText = "POPULAR" },
                new CoinPackageData { packageId = "pack_large",  displayName = "Large Pack",  coinAmount = 1200, priceVnd = 100000, badgeText = string.Empty },
                new CoinPackageData { packageId = "pack_mega",   displayName = "Mega Pack",   coinAmount = 3000, priceVnd = 200000, badgeText = "BEST VALUE" }
            };
        }

        private void EnsureUiPanels()
        {
            EnsureOverlayCanvas();

            if (coinShopUI == null)
            {
                coinShopUI = CoinShopUI.CreateRuntimePanel(paymentOverlayCanvas.transform);
                coinShopUI.Hide();
            }

            if (bankTransferUI == null)
            {
                bankTransferUI = MockBankTransferUI.CreateRuntimePanel(paymentOverlayCanvas.transform);
                bankTransferUI.Hide();
            }
        }

        private void EnsureOverlayCanvas()
        {
            if (paymentOverlayCanvas != null)
                return;

            var canvasGo = new GameObject(
                "MockPaymentOverlayCanvas",
                typeof(RectTransform),
                typeof(Canvas),
                typeof(CanvasScaler),
                typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);

            paymentOverlayCanvas = canvasGo.GetComponent<Canvas>();
            paymentOverlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            paymentOverlayCanvas.sortingOrder = canvasSortingOrder;
            paymentOverlayCanvas.overrideSorting = true;

            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
        }

        // --- Local Test-Only Transaction History (NOT production-safe) ---

        private void RecordTransaction(MockTransactionData tx)
        {
            if (tx == null) return;
            transactionHistory.Add(tx);
            SaveLocalMockHistory();
        }

        private void LoadLocalMockHistory()
        {
            try
            {
                string path = Path.Combine(Application.persistentDataPath, MockHistoryFileName);
                if (!File.Exists(path))
                    return;

                string json = File.ReadAllText(path);
                var wrapper = JsonUtility.FromJson<MockTransactionHistoryWrapper>(json);
                if (wrapper?.transactions == null)
                    return;

                transactionHistory.Clear();
                transactionHistory.AddRange(wrapper.transactions);
                transactionSequence = transactionHistory.Count;

                foreach (var tx in transactionHistory)
                {
                    if (tx != null && tx.isProcessed && !string.IsNullOrEmpty(tx.transactionId))
                        processedTransactionIds.Add(tx.transactionId);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[MockPayment] Could not load local test transaction history: {ex.Message}");
            }
        }

        private void SaveLocalMockHistory()
        {
            try
            {
                string path = Path.Combine(Application.persistentDataPath, MockHistoryFileName);
                var wrapper = new MockTransactionHistoryWrapper { transactions = transactionHistory };
                File.WriteAllText(path, JsonUtility.ToJson(wrapper, true));
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[MockPayment] Could not save local test transaction history: {ex.Message}");
            }
        }
    }
}

