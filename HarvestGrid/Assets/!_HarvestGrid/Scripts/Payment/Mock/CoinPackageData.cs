using System;
using UnityEngine;

namespace HarvestGrid.Payment.Mock
{
    /// <summary>
    /// Cấu hình một gói nạp Coins giả lập (Test Only).
    /// Có thể chỉnh sửa trực tiếp trên Inspector của MockPaymentManager hoặc ScriptableObject.
    /// </summary>
    [Serializable]
    public class CoinPackageData
    {
        [Tooltip("Mã gói duy nhất, ví dụ: pack_small")]
        public string packageId;

        [Tooltip("Tên gói hiển thị trong Coin Shop")]
        public string displayName;

        [Tooltip("Số lượng Coins người chơi nhận được")]
        public int coinAmount;

        [Tooltip("Giá hiển thị giả lập (VND) - chỉ dùng cho mục đích test")]
        public int priceVnd;

        [Tooltip("Nhãn phụ nổi bật (tùy chọn, ví dụ: Popular, Best Value)")]
        public string badgeText;

        public string FormattedPriceVnd => $"{priceVnd:N0} VND".Replace(',', '.');
        public string FormattedCoinAmount => $"{coinAmount:N0} Coins";
    }
}

