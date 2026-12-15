import os
import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
import matplotlib.patches as patches

OUT_DIR = r"C:\_Luong\Studying\GameDev\HarvestGrid_Project\TaiLieu\v8\Diagrams_V8"
os.makedirs(OUT_DIR, exist_ok=True)
plt.rcParams["font.sans-serif"] = ["DejaVu Sans", "Arial", "Segoe UI"]

PLACEHOLDERS = [
    ("ch4_fig_4_1.png", "Hình 4-1 (Ảnh minh họa tạm thời)", "Giao diện Đăng nhập (PlayFab / Google) & Guest Mode", "Thay thế bằng ảnh chụp màn hình LoginScene / HomePanel"),
    ("ch4_fig_4_2.png", "Hình 4-2 (Ảnh minh họa tạm thời)", "Giao diện Kho đồ dạng lưới (Inventory Grid)", "Thay thế bằng ảnh chụp thao tác kéo-thả & xoay vật phẩm"),
    ("ch4_fig_4_3.png", "Hình 4-3 (Ảnh minh họa tạm thời)", "Nông trại tự động & Nâng cấp ô đất (UI_SlotUpgradePanel)", "Thay thế bằng ảnh chụp FarmSlot level 0/1/2..5"),
    ("ch4_fig_4_4.png", "Hình 4-4 (Ảnh minh họa tạm thời)", "AI Gợi ý trong màn & Công cụ sinh màn (LevelEditorWindow)", "Thay thế bằng ảnh chụp bóng mờ AI & tab Procedural Generator"),
    ("ch4_fig_4_5.png", "Hình 4-5 (Ảnh minh họa tạm thời)", "Cửa hàng (ShopPanel) & Nạp Coin (CoinShopUI)", "Thay thế bằng ảnh chụp ShopPanel & MockBankTransferUI"),
    ("ch4_fig_4_6.png", "Hình 4-6 (Ảnh minh họa tạm thời)", "Lưu trữ Local JSON & Đồng bộ PlayFab Cloud Save", "Thay thế bằng ảnh chụp cấu trúc JSON / PlayFab Title Data"),
    ("ch4_fig_4_7.png", "Hình 4-7 (Ảnh minh họa tạm thời)", "Chatbot Snoozy (AIChatBox), CLI/Debug & Hướng dẫn tân thủ", "Thay thế bằng ảnh chụp khung chat Snoozy & UITutorialPanel"),
]

for fname, badge, title, hint in PLACEHOLDERS:
    fig, ax = plt.subplots(figsize=(11, 5.6), dpi=180)
    ax.set_xlim(0, 100)
    ax.set_ylim(0, 100)
    ax.axis("off")

    bg = patches.FancyBboxPatch((3, 6), 94, 88, boxstyle="round,pad=2", fc="#F8FAFC", ec="#64748B", lw=2, ls="--")
    ax.add_patch(bg)

    pill = patches.FancyBboxPatch((32, 74), 36, 10, boxstyle="round,pad=1", fc="#E0F2FE", ec="#0284C7", lw=1.5)
    ax.add_patch(pill)
    ax.text(50, 79, badge, ha="center", va="center", fontsize=11, fontweight="bold", color="#0369A1")

    ax.text(50, 52, title, ha="center", va="center", fontsize=14, fontweight="bold", color="#0F172A")
    ax.text(50, 32, hint, ha="center", va="center", fontsize=10.5, fontstyle="italic", color="#475569")

    plt.tight_layout()
    fig.savefig(os.path.join(OUT_DIR, fname), dpi=180)
    plt.close()

print("Rendered 7 Chapter 4 placeholders.")
