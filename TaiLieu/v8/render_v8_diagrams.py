import os
import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
import matplotlib.patches as patches

OUT_DIR = r"C:\_Luong\Studying\GameDev\HarvestGrid_Project\TaiLieu\v8\Diagrams_V8"
os.makedirs(OUT_DIR, exist_ok=True)

plt.rcParams["font.sans-serif"] = ["DejaVu Sans", "Arial", "Segoe UI"]
plt.rcParams["axes.unicode_minus"] = False


def setup_fig(w=12.5, h=8.5, dpi=220):
    fig, ax = plt.subplots(figsize=(w, h), dpi=dpi)
    ax.set_xlim(0, 100)
    ax.set_ylim(0, 100)
    ax.axis("off")
    return fig, ax


def draw_box(
    ax,
    x,
    y,
    w,
    h,
    title="",
    subtitle="",
    color="#E3F2FD",
    border="#1565C0",
    lw=1.5,
    rx=1.4,
    title_color="#0D47A1",
    sub_color="#37474F",
    title_size=9.5,
    sub_size=8.0,
):
    p = patches.FancyBboxPatch(
        (x, y), w, h, boxstyle=f"round,pad={rx}", fc=color, ec=border, lw=lw, zorder=2
    )
    ax.add_patch(p)
    if title and subtitle:
        ax.text(
            x + w / 2,
            y + h * 0.72,
            title,
            ha="center",
            va="center",
            fontsize=title_size,
            fontweight="bold",
            color=title_color,
            zorder=3,
        )
        ax.text(
            x + w / 2,
            y + h * 0.33,
            subtitle,
            ha="center",
            va="center",
            fontsize=sub_size,
            color=sub_color,
            zorder=3,
        )
    elif title:
        ax.text(
            x + w / 2,
            y + h / 2,
            title,
            ha="center",
            va="center",
            fontsize=title_size,
            fontweight="bold",
            color=title_color,
            zorder=3,
        )


def draw_arrow(
    ax,
    x1,
    y1,
    x2,
    y2,
    label="",
    color="#37474F",
    lw=1.5,
    ls="-",
    label_offset=(0, 2),
    label_color=None,
    label_size=7.5,
    rad=0.0,
):
    if label_color is None:
        label_color = color
    connectionstyle = f"arc3,rad={rad}" if rad != 0.0 else "arc3,rad=0"
    ax.annotate(
        "",
        xy=(x2, y2),
        xytext=(x1, y1),
        arrowprops=dict(
            arrowstyle="-|>",
            color=color,
            lw=lw,
            linestyle=ls,
            mutation_scale=13,
            connectionstyle=connectionstyle,
        ),
        zorder=4,
    )
    if label:
        mx = (x1 + x2) / 2 + label_offset[0]
        my = (y1 + y2) / 2 + label_offset[1]
        ax.text(
            mx,
            my,
            label,
            ha="center",
            va="center",
            fontsize=label_size,
            color=label_color,
            fontweight="bold",
            bbox=dict(boxstyle="round,pad=0.22", fc="white", ec=color, lw=0.7, alpha=0.94),
            zorder=5,
        )


def draw_diamond(ax, cx, cy, hw, hh, text, fc="#FFF9C4", ec="#1565C0", fontsize=7.5):
    pts = [[cx, cy + hh], [cx + hw, cy], [cx, cy - hh], [cx - hw, cy]]
    poly = patches.Polygon(pts, closed=True, fc=fc, ec=ec, lw=1.5, zorder=2)
    ax.add_patch(poly)
    ax.text(cx, cy, text, ha="center", va="center", fontsize=fontsize, fontweight="bold", color="#0D47A1", zorder=3)


def draw_swimlanes(ax, left_label="Người chơi", right_label="Hệ thống", split_x=34):
    ax.add_patch(patches.Rectangle((2, 3), 96, 93, fill=False, ec="#263238", lw=1.8, zorder=1))
    ax.plot([2, 98], [91, 91], color="#263238", lw=1.5, zorder=1)
    ax.plot([split_x, split_x], [3, 96], color="#263238", lw=1.5, zorder=1)
    ax.text(2 + (split_x - 2) / 2, 93.5, left_label, ha="center", va="center", fontsize=10, fontweight="bold", color="#1A237E")
    ax.text(split_x + (98 - split_x) / 2, 93.5, right_label, ha="center", va="center", fontsize=10, fontweight="bold", color="#1A237E")


def draw_start_node(ax, cx, cy):
    ax.add_patch(patches.Circle((cx, cy), 1.6, fc="#111111", ec="#111111", zorder=3))


def draw_end_node(ax, cx, cy):
    ax.add_patch(patches.Circle((cx, cy), 2.0, fc="white", ec="#111111", lw=1.6, zorder=3))
    ax.add_patch(patches.Circle((cx, cy), 1.2, fc="#111111", ec="#111111", zorder=4))


def draw_act_step(ax, cx, cy, w, h, text, fc="#90CAF9", ec="#1565C0", fontsize=8.0):
    draw_box(ax, cx - w / 2, cy - h / 2, w, h, title=text, color=fc, border=ec, lw=1.3, rx=1.8, title_color="#0D1B2A", title_size=fontsize)


def draw_seq_actor(ax, cx, top_y, label):
    # Stick figure
    ax.add_patch(patches.Circle((cx, top_y + 2.5), 1.1, fc="#E3F2FD", ec="#1565C0", lw=1.4, zorder=3))
    ax.plot([cx, cx], [top_y + 1.4, top_y - 0.8], color="#1565C0", lw=1.4, zorder=3)
    ax.plot([cx - 1.3, cx + 1.3], [top_y + 0.6, top_y + 0.6], color="#1565C0", lw=1.4, zorder=3)
    ax.plot([cx, cx - 1.0], [top_y - 0.8, top_y - 2.3], color="#1565C0", lw=1.4, zorder=3)
    ax.plot([cx, cx + 1.0], [top_y - 0.8, top_y - 2.3], color="#1565C0", lw=1.4, zorder=3)
    ax.text(cx, top_y - 4.0, label, ha="center", va="center", fontsize=8.5, fontweight="bold", color="#0D47A1")


def draw_seq_lifeline(ax, cx, top_y, bot_y, label, is_actor=False):
    if is_actor:
        draw_seq_actor(ax, cx, top_y, label)
        line_top = top_y - 5.2
    else:
        draw_box(ax, cx - 7.5, top_y - 2.2, 15, 4.4, title=label, color="#E1F5FE", border="#0277BD", lw=1.3, rx=0.8, title_color="#01579B", title_size=8.0)
        line_top = top_y - 2.8
    ax.plot([cx, cx], [line_top, bot_y], color="#546E7A", lw=1.2, ls="--", zorder=1)


def draw_seq_msg(ax, x1, x2, y, label, dashed=False, label_size=7.5):
    ls = "--" if dashed else "-"
    ax.annotate(
        "",
        xy=(x2, y),
        xytext=(x1, y),
        arrowprops=dict(arrowstyle="-|>", color="#1E293B", lw=1.3, linestyle=ls, mutation_scale=11),
        zorder=4,
    )
    ax.text(
        (x1 + x2) / 2,
        y + 1.3,
        label,
        ha="center",
        va="bottom",
        fontsize=label_size,
        color="#0F172A",
        bbox=dict(boxstyle="round,pad=0.12", fc="white", ec="none", alpha=0.88),
        zorder=5,
    )


def draw_activation(ax, cx, y_top, y_bot):
    ax.add_patch(patches.Rectangle((cx - 0.8, y_bot), 1.6, y_top - y_bot, fc="#81D4FA", ec="#0277BD", lw=1.0, zorder=2))


# ==============================================================================
# UC11: UPGRADE SLOT - ACTIVITY & SEQUENCE
# ==============================================================================
def render_uc11_upgrade_slot():
    # Activity
    fig, ax = setup_fig(12.5, 8.2)
    draw_swimlanes(ax)
    draw_start_node(ax, 18, 86)
    draw_act_step(ax, 18, 77, 25, 6.5, "1. Nhấn vào ô đất (FarmSlot)\ntrên màn hình chính (Home)")
    draw_act_step(ax, 53, 77, 29, 7.5, "2. Đọc cấp độ hiện tại (level 0..5)\nvà tính giá: (level + 1) x 5 Coin")
    draw_act_step(ax, 53, 63, 29, 7.5, "3. Mở UI_SlotUpgradePanel:\nhiển thị Mua (level=0) / Nâng cấp / Tối đa")
    draw_diamond(ax, 53, 49, 11, 5.5, "level >= 5\n(MaxLevel)?")
    draw_act_step(ax, 84, 49, 22, 7.0, "Hiển thị 'Đã đạt cấp tối đa'\nvà vô hiệu hóa nút xác nhận", fc="#FFECB3", ec="#F57F17")
    draw_act_step(ax, 18, 49, 25, 6.5, "4. Nhấn nút xác nhận (Yes)\nđể mở khóa / nâng cấp")
    draw_diamond(ax, 53, 33, 11, 5.5, "Đủ Coin\n(CanAfford)?")
    draw_act_step(ax, 84, 33, 22, 7.0, "Hiển thị cảnh báo 'Không đủ xu!'\nvà giữ nguyên level ô đất", fc="#FFCDD2", ec="#C62828")
    draw_act_step(ax, 53, 19, 31, 8.0, "5. Trừ Coin, tăng FarmSlot.level +1,\ncập nhật sprite & hệ số buff, lưu UserData")
    draw_end_node(ax, 53, 7.5)

    draw_arrow(ax, 18, 84.4, 18, 80.5)
    draw_arrow(ax, 30.5, 77, 38.5, 77)
    draw_arrow(ax, 53, 73.2, 53, 66.8)
    draw_arrow(ax, 53, 59.2, 53, 54.5)
    draw_arrow(ax, 64, 49, 73, 49, "Có (level = 5)", label_offset=(0, 2.5))
    draw_arrow(ax, 42, 49, 30.5, 49, "Chưa", label_offset=(0, 2.5))
    draw_arrow(ax, 18, 45.7, 18, 33)
    draw_arrow(ax, 18, 33, 42, 33)
    draw_arrow(ax, 64, 33, 73, 33, "Không đủ", label_offset=(0, 2.5))
    draw_arrow(ax, 53, 27.5, 53, 23.0, "Đủ Coin", label_offset=(6, 0))
    draw_arrow(ax, 53, 15.0, 53, 9.5)
    # Route orange box (MaxLevel) exit cleanly along right edge to end node
    ax.plot([84, 96.5, 96.5], [45.5, 45.5, 7.5], color="#37474F", lw=1.5, zorder=4)
    draw_arrow(ax, 96.5, 7.5, 55, 7.5)
    # Route red box (Not enough coins) exit to join right edge
    ax.plot([84, 84, 96.5], [29.5, 25.0, 25.0], color="#37474F", lw=1.5, zorder=4)

    plt.tight_layout()
    fig.savefig(os.path.join(OUT_DIR, "uc11_upgrade_slot_activity.png"), dpi=220)
    plt.close()

    # Sequence
    fig, ax = setup_fig(12.5, 8.2)
    xs = [10, 31, 54, 74, 91]
    labels = ["Player", "FarmSlotMono", "UI_SlotUpgradePanel", "UserManager", "UserData / Save"]
    for i, (cx, lbl) in enumerate(zip(xs, labels)):
        draw_seq_lifeline(ax, cx, 92, 6, lbl, is_actor=(i == 0))

    draw_activation(ax, xs[1], 83, 69)
    draw_activation(ax, xs[2], 78, 14)
    draw_activation(ax, xs[3], 49, 25)
    draw_activation(ax, xs[4], 33, 26)

    draw_seq_msg(ax, xs[0], xs[1], 82, "1: OnSlotClicked() trên Home")
    draw_seq_msg(ax, xs[1], xs[2], 75, "2: Open(farmSlotMono)")
    draw_seq_msg(ax, xs[2], xs[3], 68, "3: Đọc userData.coin & SlotUpgradeView.GetUpgradeCost(level)")
    draw_seq_msg(ax, xs[2], xs[0], 61, "4: Hiển thị cấp hiện tại, giá nâng cấp & nút Yes/No", dashed=True)
    draw_seq_msg(ax, xs[0], xs[2], 54, "5: OnYesClicked()")

    # alt frame
    ax.add_patch(patches.Rectangle((4, 15), 92, 35, fill=False, ec="#37474F", lw=1.3, zorder=3))
    ax.add_patch(patches.Rectangle((4, 47), 7, 3, fc="#ECEFF1", ec="#37474F", lw=1.0, zorder=4))
    ax.text(7.5, 48.5, "alt", ha="center", va="center", fontsize=8, fontweight="bold")
    ax.text(13, 48.5, "[!IsMaxLevel && CanAfford]", ha="left", va="center", fontsize=7.5, fontweight="bold", color="#1B5E20")
    draw_seq_msg(ax, xs[2], xs[3], 42, "6: AddMoney(-price) & OnCoinsChanged")
    draw_seq_msg(ax, xs[2], xs[1], 36, "7: SetLevel(level + 1) -> ApplyLevelSprite()")
    draw_seq_msg(ax, xs[3], xs[4], 30, "8: Save() -> DataPersistenceManager")
    draw_seq_msg(ax, xs[2], xs[0], 24, "9: Đóng panel & cập nhật UIMetricsPanel", dashed=True)
    ax.plot([4, 96], [21, 21], color="#37474F", lw=1.0, ls="--", zorder=3)
    ax.text(13, 18.5, "[IsMaxLevel || !CanAfford]  Từ chối giao dịch / giữ nguyên level", ha="left", va="center", fontsize=7.5, color="#B71C1C")

    plt.tight_layout()
    fig.savefig(os.path.join(OUT_DIR, "uc11_upgrade_slot_sequence.png"), dpi=220)
    plt.close()


# ==============================================================================
# UC12: BUY COIN - ACTIVITY & SEQUENCE
# ==============================================================================
def render_uc12_buy_coin():
    fig, ax = setup_fig(12.5, 8.2)
    draw_swimlanes(ax)
    draw_start_node(ax, 18, 86)
    draw_act_step(ax, 18, 77, 25, 6.5, "1. Nhấn nút Top Up (+) trên\nUIMetricsPanel")
    draw_act_step(ax, 54, 77, 31, 7.0, "2. Mở CoinShopUI, hiển thị số dư hiện tại\nvà danh sách 4 gói CoinPackageData")
    draw_act_step(ax, 18, 63, 25, 6.5, "3. Chọn gói Coin muốn mua\n(Small / Medium / Large / Mega)")
    draw_act_step(ax, 54, 63, 31, 7.5, "4. Tạo MockTransactionData (Pending)\nvà mở MockBankTransferUI")
    draw_act_step(ax, 18, 48, 25, 7.0, "5. Nhấn 'Simulate Successful Transfer'\nhoặc 'Cancel Transaction'")
    draw_diamond(ax, 54, 48, 11, 5.5, "Người chơi\nxác nhận?")
    draw_act_step(ax, 84, 48, 22, 7.5, "Đánh dấu Cancelled,\nlưu lịch sử & quay lại CoinShop", fc="#ECEFF1", ec="#546E7A")
    draw_act_step(ax, 54, 33, 31, 7.5, "6. Gọi UserManager.TryAddCoinsAndSave\nvà kiểm tra lưu đĩa thành công")
    draw_diamond(ax, 54, 20, 11, 5.0, "Lưu dữ liệu\nthành công?")
    draw_act_step(ax, 84, 20, 22, 7.5, "Rollback coin về cũ,\nđánh dấu Failed & báo lỗi", fc="#FFCDD2", ec="#C62828")
    draw_act_step(ax, 54, 8.5, 31, 6.5, "7. Chốt Success, phát OnCoinsChanged\nvà hiển thị thông báo thành công")
    draw_end_node(ax, 18, 8.5)

    draw_arrow(ax, 18, 84.4, 18, 80.5)
    draw_arrow(ax, 30.5, 77, 38.5, 77)
    draw_arrow(ax, 54, 73.5, 54, 69, "")
    draw_arrow(ax, 54, 69, 18, 69)
    draw_arrow(ax, 18, 69, 18, 66.5)
    draw_arrow(ax, 30.5, 63, 38.5, 63)
    draw_arrow(ax, 54, 59.2, 54, 55.5)
    draw_arrow(ax, 54, 55.5, 18, 55.5)
    draw_arrow(ax, 18, 55.5, 18, 51.5)
    draw_arrow(ax, 30.5, 48, 43, 48)
    draw_arrow(ax, 65, 48, 73, 48, "Hủy", label_offset=(0, 2.3))
    draw_arrow(ax, 54, 42.5, 54, 36.8, "Xác nhận", label_offset=(6.5, 0))
    draw_arrow(ax, 54, 29.2, 54, 25.0)
    draw_arrow(ax, 65, 20, 73, 20, "Thất bại", label_offset=(0, 2.3))
    draw_arrow(ax, 54, 15.0, 54, 11.8, "Thành công", label_offset=(7.5, 0))
    draw_arrow(ax, 38.5, 8.5, 20, 8.5)

    plt.tight_layout()
    fig.savefig(os.path.join(OUT_DIR, "uc12_buy_coin_activity.png"), dpi=220)
    plt.close()

    # Sequence
    fig, ax = setup_fig(12.5, 8.2)
    xs = [9, 26, 46, 67, 89]
    labels = ["Player", "UIMetrics / CoinShopUI", "MockPaymentManager", "MockBankTransferUI", "UserManager"]
    for i, (cx, lbl) in enumerate(zip(xs, labels)):
        draw_seq_lifeline(ax, cx, 92, 6, lbl, is_actor=(i == 0))

    draw_activation(ax, xs[1], 84, 15)
    draw_activation(ax, xs[2], 80, 15)
    draw_activation(ax, xs[3], 64, 22)
    draw_activation(ax, xs[4], 42, 27)

    draw_seq_msg(ax, xs[0], xs[1], 83, "1: OnTopUpClicked()")
    draw_seq_msg(ax, xs[1], xs[2], 78, "2: OpenCoinShop()")
    draw_seq_msg(ax, xs[2], xs[1], 73, "3: Show(coinPackages, currentCoins)", dashed=True)
    draw_seq_msg(ax, xs[0], xs[1], 68, "4: Chọn gói CoinPackageData")
    draw_seq_msg(ax, xs[1], xs[2], 64, "5: HandlePackageSelected(package)")
    draw_seq_msg(ax, xs[2], xs[3], 59, "6: CreatePendingTransaction() -> Show(tx)")
    draw_seq_msg(ax, xs[0], xs[3], 53, "7: Click 'Simulate Successful Transfer'")
    draw_seq_msg(ax, xs[3], xs[2], 48, "8: HandleConfirmTransferClicked(txId)")

    ax.add_patch(patches.Rectangle((4, 13), 92, 32, fill=False, ec="#37474F", lw=1.3, zorder=3))
    ax.add_patch(patches.Rectangle((4, 42), 7, 3, fc="#ECEFF1", ec="#37474F", lw=1.0, zorder=4))
    ax.text(7.5, 43.5, "alt", ha="center", va="center", fontsize=8, fontweight="bold")
    ax.text(13, 43.5, "[TryAddCoinsAndSave thành công]", ha="left", va="center", fontsize=7.5, fontweight="bold", color="#1B5E20")
    draw_seq_msg(ax, xs[2], xs[4], 38, "9: TryAddCoinsAndSave(coinAmount)")
    draw_seq_msg(ax, xs[4], xs[2], 32, "10: return true + OnCoinsChanged(newCoins)", dashed=True)
    draw_seq_msg(ax, xs[2], xs[1], 26, "11: UpdateBalanceDisplay() & AlertManager.ShowSuccess()", dashed=True)
    ax.plot([4, 96], [22, 22], color="#37474F", lw=1.0, ls="--", zorder=3)
    ax.text(13, 18.0, "[Lưu thất bại hoặc Cancel]  Rollback số dư (nếu lỗi) -> Giữ nguyên Coin & lưu lịch sử MockTransactionData", ha="left", va="center", fontsize=7.5, color="#B71C1C")

    plt.tight_layout()
    fig.savefig(os.path.join(OUT_DIR, "uc12_buy_coin_sequence.png"), dpi=220)
    plt.close()


# ==============================================================================
# UC13: CHAT WITH CHATBOT - ACTIVITY & SEQUENCE
# ==============================================================================
def render_uc13_chatbot():
    fig, ax = setup_fig(12.5, 8.2)
    draw_swimlanes(ax)
    draw_start_node(ax, 18, 86)
    draw_act_step(ax, 18, 77, 25, 6.5, "1. Mở giao diện Chatbot Snoozy\nvà nhập câu hỏi / lệnh cli")
    draw_act_step(ax, 54, 77, 31, 7.0, "2. AIChatBox nhận input,\nhiển thị tin nhắn người chơi & 'Thinking...'")
    draw_diamond(ax, 54, 63, 11, 5.5, "Bắt đầu\nbằng 'cli '?")
    draw_act_step(ax, 84, 63, 22, 7.5, "Thực thi Cmd.Run(commandLine)\nvà trả kết quả ngay", fc="#E8F5E9", ec="#2E7D32")
    draw_act_step(ax, 54, 48, 32, 7.5, "3. Đóng gói danh sách Cmd tools + câu hỏi\ngửi tới LLMAgent (LLMUnity - Local GGUF)")
    draw_diamond(ax, 54, 34, 12, 5.5, "LLM yêu cầu\ngọi Tool?")
    draw_act_step(ax, 84, 34, 22, 8.0, "4. Cmd.Call(tool, args)\n(get_levels, get_plant_info,\nget_shop_info, get_game_state...)", fc="#FFF9C4", ec="#F57F17")
    draw_act_step(ax, 54, 19, 32, 7.5, "5. Tổng hợp kết quả Tool (tối đa 3 vòng)\n-> Sinh câu trả lời ngắn gọn tự nhiên")
    draw_act_step(ax, 18, 19, 25, 6.5, "6. Đọc câu trả lời của Snoozy\ntrên Chat Transcript")
    draw_end_node(ax, 18, 8.0)

    draw_arrow(ax, 18, 84.4, 18, 80.5)
    draw_arrow(ax, 30.5, 77, 38.5, 77)
    draw_arrow(ax, 54, 73.5, 54, 68.5)
    draw_arrow(ax, 65, 63, 73, 63, "Có", label_offset=(0, 2.3))
    draw_arrow(ax, 54, 57.5, 54, 51.8, "Không", label_offset=(5, 0))
    draw_arrow(ax, 54, 44.2, 54, 39.5)
    draw_arrow(ax, 66, 34, 73, 34, "Có (<=3)", label_offset=(0, 2.5))
    draw_arrow(ax, 84, 38.0, 84, 48)
    draw_arrow(ax, 84, 48, 70, 48, "Tool result", label_offset=(0, 2.3))
    draw_arrow(ax, 54, 28.5, 54, 22.8, "Trả lời JSON", label_offset=(7.5, 0))
    draw_arrow(ax, 38.0, 19, 30.5, 19)
    draw_arrow(ax, 18, 15.7, 18, 10.0)
    # Route CLI direct execution cleanly along right edge to end node
    ax.plot([84, 96.5, 96.5], [59.2, 59.2, 8.0], color="#37474F", lw=1.5, zorder=4)
    draw_arrow(ax, 96.5, 8.0, 20, 8.0)

    plt.tight_layout()
    fig.savefig(os.path.join(OUT_DIR, "uc13_chatbot_activity.png"), dpi=220)
    plt.close()

    # Sequence
    fig, ax = setup_fig(12.5, 8.2)
    xs = [9, 29, 53, 74, 91]
    labels = ["Player", "AIChatBox (UI)", "LLMAgent (LLMUnity)", "Cmd (Tools)", "Managers / Data"]
    for i, (cx, lbl) in enumerate(zip(xs, labels)):
        draw_seq_lifeline(ax, cx, 92, 6, lbl, is_actor=(i == 0))

    draw_activation(ax, xs[1], 84, 12)
    draw_activation(ax, xs[2], 74, 24)
    draw_activation(ax, xs[3], 56, 36)
    draw_activation(ax, xs[4], 51, 41)

    draw_seq_msg(ax, xs[0], xs[1], 83, "1: Nhập câu hỏi & nhấn Send")
    draw_seq_msg(ax, xs[1], xs[0], 78, "2: Render 'Thinking...' lên chat-transcript", dashed=True)
    draw_seq_msg(ax, xs[1], xs[2], 72, "3: Chat(prompt + toolList, addToHistory=false)")
    draw_seq_msg(ax, xs[2], xs[1], 65, "4: JSON {\"tool\": \"get_level_info\", \"arguments\": ...}", dashed=True)

    ax.add_patch(patches.Rectangle((22, 34), 74, 26, fill=False, ec="#37474F", lw=1.3, zorder=3))
    ax.add_patch(patches.Rectangle((22, 57), 24, 3, fc="#ECEFF1", ec="#37474F", lw=1.0, zorder=4))
    ax.text(34, 58.5, "loop [tối đa 3 lượt gọi tool]", ha="center", va="center", fontsize=7.5, fontweight="bold")
    draw_seq_msg(ax, xs[1], xs[3], 54, "5: Cmd.Call(toolName, args)")
    draw_seq_msg(ax, xs[3], xs[4], 49, "6: Đọc LevelsManager / AssetManager / Shop / Inventory")
    draw_seq_msg(ax, xs[4], xs[3], 43, "7: JSON dữ liệu game", dashed=True)
    draw_seq_msg(ax, xs[3], xs[1], 38, "8: toolResults", dashed=True)

    draw_seq_msg(ax, xs[1], xs[2], 30, "9: Chat(prompt + toolResults)")
    draw_seq_msg(ax, xs[2], xs[1], 24, "10: JSON {\"answer\": \"...\" }", dashed=True)
    draw_seq_msg(ax, xs[1], xs[0], 16, "11: SetAnswer() -> Hiển thị câu trả lời của Snoozy", dashed=True)

    plt.tight_layout()
    fig.savefig(os.path.join(OUT_DIR, "uc13_chatbot_sequence.png"), dpi=220)
    plt.close()


# ==============================================================================
# V8 SYSTEM ARCHITECTURE (Hình 3-3)
# ==============================================================================
def render_system_arch_v8():
    fig, ax = setup_fig(13.2, 8.8)
    ax.set_title("Kiến Trúc Hệ Thống Tổng Thể Harvest Grid (Phiên Bản V8)", fontsize=14, fontweight="bold", pad=16, color="#0D47A1")

    # Left: Client
    draw_box(ax, 2, 42, 13, 24, "CLIENT / USERS", "Players (Mobile)\nAndroid 8.0+\nTouch Input", color="#FFF3E0", border="#E65100", lw=1.6, title_color="#BF360C", sub_size=7.5)

    # Game System Container
    gs = patches.FancyBboxPatch((17.5, 32), 51.5, 62, boxstyle="round,pad=1.5", fc="#E3F2FD", ec="#1565C0", lw=2.0, zorder=1)
    ax.add_patch(gs)
    ax.text(43.2, 91.5, "GAME SYSTEM (Unity Engine)", ha="center", fontsize=11, fontweight="bold", color="#0D47A1")

    # Gameplay Scene
    draw_box(ax, 19.5, 64, 28, 24, "Gameplay Scene", "Auto-Farming (FarmSlot level 0..5)\nInventory & Grid (StoringSpace)\nShop AI (ShopDecisionTree) & AIHelper\nGoalItemSuggestionManager (Ghost)\nInventorySortService & DOTween", color="#EDE7F6", border="#5E35B1", lw=1.4, title_color="#311B92", sub_size=7.4)

    # Main Menu Scene
    draw_box(ax, 19.5, 35, 28, 25, "Main Menu (Home) Scene", "Player Profile (UserProfilePopup)\nFarm Management (Slot Level 0..5)\nCoin Shop (MockPaymentManager)\nAI Chatbot Snoozy (AIChatBox)\nLevel Tree & Settings & Auth", color="#E8EAF6", border="#3949AB", lw=1.4, title_color="#1A237E", sub_size=7.4)

    # Managers column inside Game System
    draw_box(ax, 52.0, 35, 15.5, 53, "Core Managers", "GameManager\nAuthManager\nLevelsManager\nUserManager\nItemManager\nShopManager\nFarmMono\nInventoryManager\nMockPaymentManager\nCoinRewardManager\nDataPersistenceMgr\nAIChatBox / LLM", color="white", border="#2E7D32", lw=1.4, title_color="#1B5E20", sub_size=7.3)

    # Static Data
    draw_box(ax, 17.5, 4, 51.5, 24, "STATIC DATA (ScriptableObjects)", "LevelSO (id, timeBudget, coinReward, requiredCrops, itemPool)  |  StoringSpaceSO\nItemPrototype / ItemSO (Id, Name, Rarity, Price, Footprint, ItemUse)  |  ItemFootprintSO\nPlantPrototype / PlantSO (PlantID, averageCropCount, PlantStage[])  |  CropSO\nSlotUpgradeViewSO (MaxLevel=5, CostPerLevel=5)  |  GameplaySceneDataSO", color="#E8F5E9", border="#2E7D32", lw=1.8, title_color="#1B5E20", sub_size=7.6)

    # Dynamic Data (Right)
    dyn = patches.FancyBboxPatch((72, 32), 26, 62, boxstyle="round,pad=1.5", fc="#F1F8E9", ec="#558B2F", lw=1.8, zorder=1)
    ax.add_patch(dyn)
    ax.text(85, 91.5, "DYNAMIC DATA", ha="center", fontsize=11, fontweight="bold", color="#33691E")

    draw_box(ax, 74, 65, 22, 23, "PlayFab Cloud (Online)", "PlayFab Auth & Title Data\nVirtual Currency ('CN' Coins)\nUserData Backup (JSON)\nGlobal Leaderboard", color="white", border="#7B1FA2", lw=1.4, title_color="#4A148C", sub_size=7.5)
    draw_box(ax, 74, 35, 22, 26, "Local JSON Storage", "UserData (userId, displayName,\ncoin, slotsLevels, finishedLevels)\nGameData (Inventory, Farm,\nFarmSlot.level, Plant, Timer)\nMockPayment History & Settings", color="white", border="#0277BD", lw=1.4, title_color="#01579B", sub_size=7.4)

    # Deployment (Bottom Right)
    draw_box(ax, 72, 4, 26, 24, "DEPLOYMENT & DISTRIBUTION", "GitHub Repo -> Unity Build (.aab)\n-> Google Play Console\n-> Android Devices\n(Offline Guest + Cloud Sync)", color="#ECEFF1", border="#455A64", lw=1.6, title_color="#263238", sub_size=7.6)

    draw_arrow(ax, 15, 54, 17.5, 54, "", color="#E65100", lw=1.8)
    draw_arrow(ax, 43, 28, 43, 32, "Config", color="#2E7D32", lw=1.8, label_offset=(5, 0))
    draw_arrow(ax, 67.5, 76, 74, 76, "Cloud Sync", color="#7B1FA2", lw=1.8, label_offset=(0, 2.5))
    draw_arrow(ax, 67.5, 48, 74, 48, "Local JSON", color="#0277BD", lw=1.8, label_offset=(0, 2.5))

    plt.tight_layout()
    fig.savefig(os.path.join(OUT_DIR, "diagram_system_arch_v8.png"), dpi=220)
    plt.close()


# ==============================================================================
# V8 PHYSICAL DEPLOYMENT, DATA ARCH, SO MODEL, AUTO-FARMING, AI PIPELINE
# ==============================================================================
def render_deployment_arch_v8():
    fig, ax = setup_fig(13.0, 8.5)
    ax.set_title("Kiến Trúc Triển Khai Vật Lý (Physical Deployment Architecture - V8)", fontsize=13.5, fontweight="bold", pad=16, color="#1A237E")

    draw_box(ax, 2, 35, 15, 30, "Người Chơi\n(Player)", "Mobile Touch Device\n• Chạm & Kéo thả\n• Mua xu / Nâng cấp Slot\n• Chat với Snoozy AI", color="#E1F5FE", border="#0288D1", lw=1.8, title_color="#01579B")

    android_box = patches.FancyBboxPatch((23, 6), 49, 88, boxstyle="round,pad=1.8", fc="#F1F8E9", ec="#33691E", lw=2.2, zorder=1)
    ax.add_patch(android_box)
    ax.text(47.5, 90.5, "Thiết Bị Người Dùng (Android Device Runtime)", ha="center", fontsize=11.5, fontweight="bold", color="#1B5E20")

    draw_box(ax, 25, 74, 45, 12, "Giao Diện Người Dùng (UI Layer)", "UI Toolkit (UXML/USS: SlotUpgradePanel, Chat) & uGUI (CoinShopUI, Shop, Grid)", color="white", border="#558B2F", lw=1.2, title_color="#2E7D32")
    draw_box(ax, 25, 56, 45, 15, "Unity Game Engine Runtime (Local C#)", "FarmMono (Slot Level 0..5), InventoryManager, ShopManager, MockPaymentManager\nAuto-Farming Timers & InventorySortService (Greedy Best-Fit Decreasing)", color="white", border="#558B2F", lw=1.2, title_color="#2E7D32")
    draw_box(ax, 25, 38, 45, 15, "Local AI Engine & Chatbot (On-Device)", "AIChatBox ('Snoozy') + LLMUnity (GGUF Model) + MCP-style Cmd Tools\nAIHelper, ShopDecisionTree & GoalItemSuggestionManager (Ghost Overlays)", color="white", border="#558B2F", lw=1.2, title_color="#2E7D32")
    draw_box(ax, 25, 10, 21.5, 24, "Static Data\n(SO Assets)", "Đóng gói trong APK/AAB:\n• LevelSO, ItemSO\n• PlantPrototype, CropSO\n• StoringSpaceSO\n• SlotUpgradeViewSO", color="white", border="#558B2F", lw=1.2, title_color="#2E7D32")
    draw_box(ax, 48.5, 10, 21.5, 24, "Local Storage\n(JSON Save)", "persistentDataPath:\n• UserData.json\n• GameData.json\n• mock_payment_history\n(Guest Mode & Cache)", color="white", border="#558B2F", lw=1.2, title_color="#2E7D32")

    cloud_box = patches.FancyBboxPatch((80, 14), 18, 70, boxstyle="round,pad=1.8", fc="#EDE7F6", ec="#4A148C", lw=2.2, zorder=1)
    ax.add_patch(cloud_box)
    ax.text(89, 80.5, "PlayFab Cloud\n(Microsoft Azure)", ha="center", fontsize=11, fontweight="bold", color="#4A148C")

    draw_box(ax, 82, 62, 14, 13, "PlayFab Auth", "Login / Register\nSessionTicket", color="white", border="#7B1FA2", lw=1.2, title_color="#4A148C", title_size=9, sub_size=7.5)
    draw_box(ax, 82, 46, 14, 13, "Leaderboard", "Global Ranking\nBest Time Record", color="white", border="#7B1FA2", lw=1.2, title_color="#4A148C", title_size=9, sub_size=7.5)
    draw_box(ax, 82, 30, 14, 13, "CloudScript & VC", "Virtual Currency 'CN'\nCoinRewardManager", color="white", border="#7B1FA2", lw=1.2, title_color="#4A148C", title_size=9, sub_size=7.5)
    draw_box(ax, 82, 15, 14, 12, "Player Data", "Cloud JSON Backup\nProfile & Progress", color="white", border="#7B1FA2", lw=1.2, title_color="#4A148C", title_size=9, sub_size=7.5)

    draw_arrow(ax, 17, 50, 25, 76, "Touch Events", color="#0288D1", lw=1.8, label_offset=(-0.5, 3.5), rad=-0.1)
    draw_arrow(ax, 25, 73, 17, 47, "Visual Feedback", color="#0288D1", lw=1.4, ls="--", label_offset=(0, -2.5), rad=-0.1)
    draw_arrow(ax, 70, 68.5, 82, 68.5, "Auth", color="#6A1B9A", lw=1.7, label_offset=(0, 2.2))
    draw_arrow(ax, 70, 52.5, 82, 52.5, "Score", color="#6A1B9A", lw=1.7, label_offset=(0, 2.2))
    draw_arrow(ax, 70, 36.5, 82, 36.5, "Coins ('CN')", color="#6A1B9A", lw=1.7, label_offset=(0, 2.2))
    draw_arrow(ax, 70, 21.0, 82, 21.0, "Cloud Save", color="#6A1B9A", lw=1.7, label_offset=(0, 2.2))

    plt.tight_layout()
    fig.savefig(os.path.join(OUT_DIR, "diagram_deployment_arch_v8.png"), dpi=220)
    plt.close()


def render_data_arch_v8():
    fig, ax = setup_fig(12.5, 8.5)
    ax.set_title("Kiến Trúc Dữ Liệu Tổng Thể (Data Architecture Overview - V8)", fontsize=14, fontweight="bold", pad=16, color="#BF360C")

    draw_box(ax, 3, 54, 28, 36, "DỮ LIỆU TĨNH (Static Data)", "ScriptableObject đóng gói cùng ứng dụng:\n\n• ItemPrototype: vật phẩm, footprint, uses\n• PlantPrototype: các stage, tài nguyên\n• CropSO: nông sản, giá bán, sao\n• LevelSO: mục tiêu, itemPool, coinReward\n• StoringSpaceSO & SlotUpgradeViewSO", color="#FFF3E0", border="#E65100", lw=1.8, title_color="#BF360C")
    draw_box(ax, 3, 8, 28, 38, "DỮ LIỆU ĐỘNG (Dynamic Data)", "Trạng thái người chơi (JSON / Runtime):\n\n• PlayerProfile (UserData): userId,\n  displayName, coin, slotsLevels, finishedLevels\n• Inventory: money, crops, storedItems\n• Farm: FarmSlot (slotID, level, plant)\n• MockTransactionData & Settings", color="#FBE9E7", border="#D84315", lw=1.8, title_color="#BF360C")
    draw_box(ax, 37, 18, 28, 64, "RUNTIME GAMEPLAY SYSTEMS", "Khởi Tạo & Vận Hành Trong RAM:\n\n1. Đọc Static Data để cấu hình màn chơi\n2. Nạp Dynamic Data (UserData, Farm, Inv)\n3. Mở khóa/Nâng cấp FarmSlot (level 0..5)\n4. Auto-Farming & Inventory Grid\n5. Mua Coin (MockPaymentManager)\n6. AI Suggestion & Chatbot Snoozy\n7. Lưu cục bộ & đồng bộ PlayFab", color="#EFEBE9", border="#4E342E", lw=2.0, title_color="#3E2723")
    draw_box(ax, 71, 54, 26, 36, "HỆ THỐNG AI & CHATBOT", "• GoalItemSuggestionManager:\n  Gợi ý vị trí đặt item thiếu (Ghost)\n• AIHelper & ShopDecisionTree:\n  Đánh giá danh mục & trọng số Shop\n• AIChatBox (Snoozy + LLMUnity):\n  Gọi Cmd tools đọc Level/Plant/State", color="#EDE7F6", border="#512DA8", lw=1.8, title_color="#311B92")
    draw_box(ax, 71, 8, 26, 38, "TẦNG LƯU TRỮ (Persistence)", "[Guest Mode / Local]:\n• UserData & GameData JSON\n• mock_payment_history_test_only.json\n\n[PlayFab Cloud Mode]:\n• Cloud Save (User Data)\n• Virtual Currency ('CN' Coins)\n• PlayFab Leaderboard", color="#E8EAF6", border="#283593", lw=1.8, title_color="#1A237E")

    draw_arrow(ax, 31, 72, 37, 72, "Templates Config", color="#E65100", lw=1.8, label_offset=(0, 2.5))
    draw_arrow(ax, 31, 27, 37, 27, "Restore State", color="#D84315", lw=1.8, label_offset=(0, 2.5))
    draw_arrow(ax, 37, 20, 31, 20, "Serialize Save", color="#4E342E", lw=1.5, ls="--", label_offset=(0, -2.5))
    draw_arrow(ax, 65, 72, 71, 72, "Game State / Cmd", color="#512DA8", lw=1.8, label_offset=(0, 2.5))
    draw_arrow(ax, 71, 62, 65, 62, "Hint / Reply", color="#512DA8", lw=1.5, ls="--", label_offset=(0, -2.5))
    draw_arrow(ax, 65, 27, 71, 27, "Save & Sync", color="#283593", lw=1.8, label_offset=(0, 2.5))

    plt.tight_layout()
    fig.savefig(os.path.join(OUT_DIR, "diagram_data_arch_v8.png"), dpi=220)
    plt.close()


def render_scriptable_objects_v8():
    fig, ax = setup_fig(12.5, 8.5)
    ax.set_title("Mô Hình Cấu Trúc ScriptableObject (Static Data Configuration - V8)", fontsize=14, fontweight="bold", pad=16, color="#1565C0")

    draw_box(ax, 35, 71, 30, 19, "LevelSO", "levelID: int, timeBudget: float\ncoinReward: int\nrequiredCrops: List<CropRequirement>\nitemPool: List<ItemChanceEntry>\nstoringSpaceSO, farmMono", color="#E3F2FD", border="#0D47A1", lw=2.0, title_color="#0D47A1")
    draw_box(ax, 4, 44, 27, 19, "ItemPrototype / ItemSO", "item: Item (id, name, icon,\nrarity, price, uses[], progressTimer)\nfootprintSO: ItemFootprintSO", color="#E8F5E9", border="#1B5E20", lw=1.8, title_color="#1B5E20")
    draw_box(ax, 4, 11, 27, 19, "ItemFootprintSO", "width: int, height: int\nrequiringFlat: bool[]\nfootprint: Footprint\nRotate(): void", color="#E8F5E9", border="#1B5E20", lw=1.8, title_color="#1B5E20")
    draw_box(ax, 69, 44, 27, 19, "PlantPrototype / PlantSO", "plant: Plant (plantID, plantName,\naverageCropCount, stages[], crop)", color="#FFF3E0", border="#E65100", lw=1.8, title_color="#E65100")
    draw_box(ax, 69, 11, 27, 19, "CropSO", "crop: Crop (cropID, name, icon,\nstars, baseSellPrice)\nGetSellPrice(): int", color="#FFF3E0", border="#E65100", lw=1.8, title_color="#E65100")
    draw_box(ax, 36.5, 42, 27, 16, "StoringSpaceSO", "width: int, height: int\ncellsFlat: StoringCellType[]\n(Unavailable/Available/Occupied)", color="#F3E5F5", border="#4A148C", lw=1.8, title_color="#4A148C")
    draw_box(ax, 36.5, 11, 27, 19, "SlotUpgradeViewSO", "MaxLevel = 5, CostPerLevel = 5\nslotIndex, slotLevel, price, playerMoney\nGetUpgradeCost(level): int", color="#E0F2F1", border="#00695C", lw=1.8, title_color="#004D40")

    draw_arrow(ax, 35, 78, 20, 63, "itemPool", color="#0D47A1", lw=1.8, label_offset=(-2, 2.5), rad=0.1)
    draw_arrow(ax, 65, 78, 80, 63, "requiredCrops", color="#0D47A1", lw=1.8, label_offset=(2, 2.5), rad=-0.1)
    draw_arrow(ax, 50, 71, 50, 58, "storingSpaceSO", color="#4A148C", lw=1.8, label_offset=(7.5, 0))
    draw_arrow(ax, 17.5, 44, 17.5, 30, "footprintSO", color="#1B5E20", lw=1.8, label_offset=(6.5, 0))
    draw_arrow(ax, 82.5, 44, 82.5, 30, "produces Crop", color="#E65100", lw=1.8, label_offset=(7.5, 0))

    plt.tight_layout()
    fig.savefig(os.path.join(OUT_DIR, "diagram_scriptable_objects_v8.png"), dpi=220)
    plt.close()


def render_autofarming_loop_v8():
    fig, ax = setup_fig(12.5, 8.2)
    ax.set_title("Luồng Hoạt Động Canh Tác Tự Động & Buff Level Ô Đất (Auto-Farming - V8)", fontsize=13.5, fontweight="bold", pad=16, color="#1B5E20")

    draw_box(ax, 4, 56, 26, 32, "1. Chuẩn Bị Ô Đất & Kho Đồ", "• FarmSlot.level = 0: Bị khóa\n• level = 1: Mở khóa (1.0x)\n• level 2..5: Buff hiệu suất (+25%/cấp)\n• Xếp Seed, Buff, Harvest vào lưới\n  StoringSpace", color="#E8F5E9", border="#2E7D32", lw=1.8, title_color="#1B5E20")
    draw_box(ax, 37, 56, 26, 32, "2. Đếm Nhịp (ProgressTimer)", "Mỗi vật phẩm chạy ProgressTimer:\n• Cập nhật progress theo Tick(dt)\n• Khi hoàn tất -> Item.Use()\n• Tìm FarmSlot hợp lệ (level > 0)\n  và tạo ItemUseContext", color="#E1F5FE", border="#0288D1", lw=1.8, title_color="#01579B")
    draw_box(ax, 70, 56, 26, 32, "3. Thực Thi Tác Vụ (ItemUse)", "• AddPlantUse: Gieo vào slot trống\n  (slot.level > 0 && IsEmpty())\n• ProviceResourceUse: Cung cấp\n  Growth/Water/Light/Nutrients\n• HarvestUse: Thu hoạch cây chín", color="#FFF8E1", border="#F57F17", lw=1.8, title_color="#E65100")
    draw_box(ax, 70, 10, 26, 34, "4. Sinh Trưởng (Plant Growth)", "• Plant.Absorb(resource, amount)\n• Đáp ứng nextStageRequirement\n• GrowToNextStage() -> cập nhật\n  PlantStage & Sprite qua các nấc\n• Tới khi IsFullyGrown == true", color="#E0F2F1", border="#00796B", lw=1.8, title_color="#004D40")
    draw_box(ax, 37, 10, 26, 34, "5. Thu Hoạch & Buff Level", "• slotEff = slot.GetEfficiencyMultiplier()\n  (Lv1=1.0, Lv2=1.25 ... Lv5=2.0)\n• HarvestUse truyền effective * slotEff\n• Plant.Harvest() tính sản lượng & sao\n• Cộng Crop vào Inventory.crops", color="#FCE4EC", border="#C2185B", lw=1.8, title_color="#880E4F")
    draw_box(ax, 4, 10, 26, 34, "6. Hoàn Thành Mục Tiêu & Coin", "• Đối chiếu Inventory.Crops vs LevelSO\n• Thắng màn -> Nhận coinReward\n• Lưu PlayFab Leaderboard & Local\n• Dùng Coin mở khóa/nâng cấp\n  FarmSlot.level trên Home", color="#F3E5F5", border="#7B1FA2", lw=1.8, title_color="#4A148C")

    draw_arrow(ax, 30, 72, 37, 72, "Kích hoạt Item", color="#2E7D32", lw=1.8, label_offset=(0, 2.8))
    draw_arrow(ax, 63, 72, 70, 72, "ItemUse.Apply()", color="#0288D1", lw=1.8, label_offset=(0, 2.8))
    draw_arrow(ax, 83, 56, 83, 44, "Gieo / Bổ sung", color="#E65100", lw=1.8, label_offset=(0, 0))
    draw_arrow(ax, 70, 27, 63, 27, "IsFullyGrown", color="#00796B", lw=1.8, label_offset=(0, 2.8))
    draw_arrow(ax, 37, 27, 30, 27, "AddCrop()", color="#C2185B", lw=1.8, label_offset=(0, 2.8))
    draw_arrow(ax, 17, 44, 17, 56, "Nâng cấp Slot", color="#7B1FA2", lw=1.8, label_offset=(0, 0))

    plt.tight_layout()
    fig.savefig(os.path.join(OUT_DIR, "diagram_autofarming_loop_v8.png"), dpi=220)
    plt.close()


def render_ai_pipeline_v8():
    fig, ax = setup_fig(12.5, 8.6)
    ax.set_title("Hệ Thống AI & Trợ Lý Chatbot Cục Bộ (AI & Chatbot Pipeline - V8)", fontsize=14, fontweight="bold", pad=16, color="#311B92")

    # Top row: 3 AI engines running locally
    draw_box(ax, 3, 54, 29, 34, "1. GoalItemSuggestionManager\n(Rule-Based Ghost Hint)", "Đầu vào: LevelSO.requiredCrops,\nInventory.Crops, StoringSpace.Cells\n• Ưu tiên: Seed->Water->Harvest->Fert\n• First-Fit 4 góc xoay Footprint\n• Hiển thị bóng mờ vàng nhấp nháy", color="#FFFDE7", border="#FBC02D", lw=1.8, title_color="#F57F17")
    draw_box(ax, 35.5, 54, 29, 34, "2. AIHelper & ShopDecisionTree\n(Heuristic Decision Tree)", "• AIHelper.Analyse(): đánh giá các item\n  trong Shop (Buy / Reorganize / Wait)\n• ShopDecisionTree: nhân trọng số\n  theo tiền, bản sao & mục tiêu thiếu\n• LLMComunicator: viết lại hint ấm áp", color="#EDE7F6", border="#4A148C", lw=1.8, title_color="#311B92")
    draw_box(ax, 68, 54, 29, 34, "3. AIChatBox 'Snoozy'\n(Local LLM + Tool Calling)", "• Binding UI Toolkit qua UIShopPanel\n• Tích hợp LLMAgent (LLMUnity GGUF)\n• Vòng lặp tối đa 3 tool calls JSON:\n  {\"tool\":..., \"arguments\":...}\n• Hỗ trợ lệnh 'cli' & debug_mode", color="#E8EAF6", border="#283593", lw=1.8, title_color="#1A237E")

    # Bottom row: Data/Tools & Outputs
    draw_box(ax, 3, 12, 43, 30, "Dữ Liệu & Công Cụ Truy Vấn Nội Bộ (Cmd Tools - On-Device)", "• Query Level & Shop: get_levels, get_level_info, get_shop_info\n• Query Danh mục: get_plant_catalog, get_plant_info, get_crop_catalog\n• Query Runtime State: get_game_state (tiền, item, nông sản, cây trồng)\n• Debug Commands (cần mã): debug_mode, dev_add_coin, dev_complete_all_levels", color="#E0F2F1", border="#00695C", lw=1.6, title_color="#004D40")
    draw_box(ax, 54, 12, 43, 30, "Phản Hồi Cho Người Chơi (Player Experience)", "• Ghost Overlay trực tiếp trên Inventory Grid (Alpha=0.6, raycastTarget=false)\n• Shop hiển thị item phù hợp tiến độ hiện tại\n• Bong bóng gợi ý chiến thuật từ AIHelper / LLMComunicator\n• Hội thoại hỏi đáp tức thời 100% cục bộ với Snoozy về cây/màn/kho đồ", color="#E8F5E9", border="#2E7D32", lw=1.6, title_color="#1B5E20")

    draw_arrow(ax, 17.5, 54, 65, 42, "Ghost Overlay", color="#F57F17", lw=1.6, label_offset=(-8, 1.5), rad=0.1)
    draw_arrow(ax, 50, 54, 70, 42, "Hint & Shop Pool", color="#4A148C", lw=1.6, label_offset=(0, 1.5))
    draw_arrow(ax, 82.5, 54, 34, 42, "Cmd.Call()", color="#00695C", lw=1.7, label_offset=(6, 1.5), rad=-0.08)
    draw_arrow(ax, 82.5, 54, 82.5, 42, "Câu trả lời Snoozy", color="#283593", lw=1.7, label_offset=(9, 0))

    ax.text(50, 4.5, "[LƯU Ý]: Toàn bộ gợi ý, cây quyết định và suy diễn LLMUnity đều chạy LOCAL trên thiết bị; cơ chế DDA vẫn thuộc định hướng mở rộng.", ha="center", fontsize=8.3, fontstyle="italic", color="#C62828", bbox=dict(boxstyle="round,pad=0.35", fc="#FFEBEE", ec="#C62828", lw=1))

    plt.tight_layout()
    fig.savefig(os.path.join(OUT_DIR, "diagram_ai_pipeline_v8.png"), dpi=220)
    plt.close()


if __name__ == "__main__":
    render_uc11_upgrade_slot()
    render_uc12_buy_coin()
    render_uc13_chatbot()
    render_system_arch_v8()
    render_deployment_arch_v8()
    render_data_arch_v8()
    render_scriptable_objects_v8()
    render_autofarming_loop_v8()
    render_ai_pipeline_v8()
    print("ALL V8 DIAGRAMS RENDERED:", sorted(os.listdir(OUT_DIR)))
