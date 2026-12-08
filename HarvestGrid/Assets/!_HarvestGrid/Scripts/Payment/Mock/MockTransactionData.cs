using System;

namespace HarvestGrid.Payment.Mock
{
    public enum MockTransactionStatus
    {
        Pending,
        Success,
        Cancelled,
        Failed
    }

    /// <summary>
    /// Dữ liệu một giao dịch chuyển khoản giả lập (MOCK PAYMENT - TEST ONLY).
    /// KHÔNG phải hệ thống thanh toán bảo mật cho production.
    /// </summary>
    [Serializable]
    public class MockTransactionData
    {
        public string transactionId;
        public string playerId;
        public string coinPackageId;
        public string packageName;
        public int coinAmount;
        public int amountVnd;
        public string bankName;
        public string recipientName;
        public string accountNumber;
        public string transferContent;
        public MockTransactionStatus status;
        public string createdAtUtc;
        public string processedAtUtc;
        public bool isProcessed;

        public string FormattedAmountVnd => $"{amountVnd:N0} VND".Replace(',', '.');
    }
}

