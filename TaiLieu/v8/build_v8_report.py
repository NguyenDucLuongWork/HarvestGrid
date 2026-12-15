import os
from copy import deepcopy
import docx
from docx.shared import Inches, Pt
from docx.enum.text import WD_ALIGN_PARAGRAPH
from docx.enum.table import WD_TABLE_ALIGNMENT
from docx.oxml import OxmlElement
from docx.oxml.ns import qn

BASE_DOCX = r"C:\_Luong\Studying\GameDev\HarvestGrid_Project\TaiLieu\v8\N138_v7_BAO_CAO_KLTN_2026_2027 (1).docx"
OUT_DOCX = r"C:\_Luong\Studying\GameDev\HarvestGrid_Project\TaiLieu\v8\N138_v8_BAO_CAO_KLTN_2026_2027.docx"
V8_DIR = r"C:\_Luong\Studying\GameDev\HarvestGrid_Project\TaiLieu\v8"
DIAG_V8 = os.path.join(V8_DIR, "Diagrams_V8")


def set_cell_background(cell, fill_hex):
    tcPr = cell._tc.get_or_add_tcPr()
    for existing in tcPr.findall(qn("w:shd")):
        tcPr.remove(existing)
    shd = OxmlElement("w:shd")
    shd.set(qn("w:val"), "clear")
    shd.set(qn("w:color"), "auto")
    shd.set(qn("w:fill"), fill_hex)
    tcPr.append(shd)


def set_cell_margins(cell, top=60, bottom=60, left=80, right=80):
    tcPr = cell._tc.get_or_add_tcPr()
    for existing in tcPr.findall(qn("w:tcMar")):
        tcPr.remove(existing)
    tcMar = OxmlElement("w:tcMar")
    for m, val in [("w:top", top), ("w:bottom", bottom), ("w:left", left), ("w:right", right)]:
        node = OxmlElement(m)
        node.set(qn("w:w"), str(val))
        node.set(qn("w:type"), "dxa")
        tcMar.append(node)
    tcPr.append(tcMar)


def clear_paragraph(p):
    for child in list(p._element):
        if not child.tag.endswith("}pPr"):
            p._element.remove(child)


def set_paragraph_text(p, text, bold=None, font_size=None, align=None):
    clear_paragraph(p)
    if text:
        run = p.add_run(text)
        if bold is not None:
            run.bold = bold
        if font_size is not None:
            run.font.size = Pt(font_size)
    if align is not None:
        p.alignment = align


def set_paragraph_image(p, img_path, width=Inches(6.2)):
    clear_paragraph(p)
    p.alignment = WD_ALIGN_PARAGRAPH.CENTER
    if os.path.exists(img_path):
        run = p.add_run()
        run.add_picture(img_path, width=width)
    else:
        raise FileNotFoundError(f"Missing image: {img_path}")


def insert_p_after(anchor_el, doc, text="", style=None, bold=None, align=None, font_size=None):
    new_p = OxmlElement("w:p")
    anchor_el.addnext(new_p)
    para = docx.text.paragraph.Paragraph(new_p, doc._body)
    if style and style in doc.styles:
        para.style = style
    if text:
        r = para.add_run(text)
        if bold is not None:
            r.bold = bold
        if font_size is not None:
            r.font.size = Pt(font_size)
    if align is not None:
        para.alignment = align
    return para


def insert_img_after(anchor_el, doc, img_path, width=Inches(6.0)):
    para = insert_p_after(anchor_el, doc, align=WD_ALIGN_PARAGRAPH.CENTER)
    set_paragraph_image(para, img_path, width=width)
    return para


def insert_styled_table_after(anchor_el, doc, rows_data, col_widths=None, center_cols=None):
    tbl = doc.add_table(rows=len(rows_data), cols=len(rows_data[0]))
    tbl.alignment = WD_TABLE_ALIGNMENT.CENTER
    # Apply simple clean grid borders
    tblPr = tbl._tbl.tblPr
    borders = OxmlElement("w:tblBorders")
    for side in ("top", "left", "bottom", "right", "insideH", "insideV"):
        b = OxmlElement(f"w:{side}")
        b.set(qn("w:val"), "single")
        b.set(qn("w:sz"), "4")
        b.set(qn("w:space"), "0")
        b.set(qn("w:color"), "808080")
        borders.append(b)
    tblPr.append(borders)

    anchor_el.addnext(tbl._tbl)
    center_cols = set(center_cols or [])

    for r_idx, row_vals in enumerate(rows_data):
        for c_idx, val in enumerate(row_vals):
            cell = tbl.cell(r_idx, c_idx)
            cell.text = val
            if col_widths and c_idx < len(col_widths):
                cell.width = Inches(col_widths[c_idx])
            if r_idx == 0:
                set_cell_background(cell, "D9D9D9")
            set_cell_margins(cell, 60, 60, 80, 80)
            p = cell.paragraphs[0]
            if r_idx == 0 or c_idx in center_cols:
                p.alignment = WD_ALIGN_PARAGRAPH.CENTER
            else:
                p.alignment = WD_ALIGN_PARAGRAPH.LEFT
            for r in p.runs:
                r.font.name = "Times New Roman"
                r.font.size = Pt(8.5)
                if r_idx == 0:
                    r.font.bold = True
    return tbl


def set_cell_text(cell, text, bold=False, align=WD_ALIGN_PARAGRAPH.LEFT, fill_hex=None):
    for extra_p in list(cell.paragraphs)[1:]:
        remove_element(extra_p._element)
    p = cell.paragraphs[0]
    clear_paragraph(p)
    p.alignment = align
    r = p.add_run(text)
    r.bold = bold
    r.font.name = "Times New Roman"
    r.font.size = Pt(9.5)
    if fill_hex:
        set_cell_background(cell, fill_hex)


def insert_uc_spec_table_after(anchor_el, doc, uc_name, desc, actor, precond, postcond, main_flow, alt_flow):
    """Creates a 2-column Use Case specification table matching UC01..UC10 style."""
    total_rows = 8 + len(main_flow) + 1 + len(alt_flow)
    tbl = doc.add_table(rows=total_rows, cols=2)
    tbl.alignment = WD_TABLE_ALIGNMENT.CENTER
    tblPr = tbl._tbl.tblPr
    borders = OxmlElement("w:tblBorders")
    for side in ("top", "left", "bottom", "right", "insideH", "insideV"):
        b = OxmlElement(f"w:{side}")
        b.set(qn("w:val"), "single")
        b.set(qn("w:sz"), "4")
        b.set(qn("w:space"), "0")
        b.set(qn("w:color"), "808080")
        borders.append(b)
    tblPr.append(borders)
    anchor_el.addnext(tbl._tbl)

    meta = [
        ("Thuộc tính", "Mô tả", True),
        ("Tên usecase:", uc_name, False),
        ("Mô tả:", desc, False),
        ("Tác nhân:", actor, False),
        ("Điều kiện trước:", precond, False),
        ("Điều kiện sau:", postcond, False),
    ]
    for idx, (k, v, is_hdr) in enumerate(meta):
        c0, c1 = tbl.cell(idx, 0), tbl.cell(idx, 1)
        c0.width = Inches(1.8)
        c1.width = Inches(4.5)
        set_cell_margins(c0, 50, 50, 80, 80)
        set_cell_margins(c1, 50, 50, 80, 80)
        if is_hdr:
            set_cell_text(c0, k, bold=True, align=WD_ALIGN_PARAGRAPH.CENTER, fill_hex="D9D9D9")
            set_cell_text(c1, v, bold=True, align=WD_ALIGN_PARAGRAPH.CENTER, fill_hex="D9D9D9")
        else:
            set_cell_text(c0, k, bold=True)
            set_cell_text(c1, v, bold=False)

    # Row 6: Luồng sự kiện chính (merged)
    r6_c0, r6_c1 = tbl.cell(6, 0), tbl.cell(6, 1)
    r6_c0.merge(r6_c1)
    set_cell_margins(r6_c0, 50, 50, 80, 80)
    set_cell_text(r6_c0, "Luồng sự kiện chính:", bold=True, fill_hex="F2F2F2")

    # Row 7: Người chơi | Hệ thống
    r7_c0, r7_c1 = tbl.cell(7, 0), tbl.cell(7, 1)
    r7_c0.width = Inches(3.15)
    r7_c1.width = Inches(3.15)
    set_cell_margins(r7_c0, 50, 50, 80, 80)
    set_cell_margins(r7_c1, 50, 50, 80, 80)
    set_cell_text(r7_c0, "Người chơi", bold=True, align=WD_ALIGN_PARAGRAPH.CENTER)
    set_cell_text(r7_c1, "Hệ thống", bold=True, align=WD_ALIGN_PARAGRAPH.CENTER)

    row_cursor = 8
    for left_txt, right_txt in main_flow:
        c0, c1 = tbl.cell(row_cursor, 0), tbl.cell(row_cursor, 1)
        c0.width = Inches(3.15)
        c1.width = Inches(3.15)
        set_cell_margins(c0, 45, 45, 80, 80)
        set_cell_margins(c1, 45, 45, 80, 80)
        set_cell_text(c0, left_txt)
        set_cell_text(c1, right_txt)
        row_cursor += 1

    # Luồng sự kiện thay thế (merged)
    ra_c0, ra_c1 = tbl.cell(row_cursor, 0), tbl.cell(row_cursor, 1)
    ra_c0.merge(ra_c1)
    set_cell_margins(ra_c0, 50, 50, 80, 80)
    set_cell_text(ra_c0, "Luồng sự kiện thay thế:", bold=True, fill_hex="F2F2F2")
    row_cursor += 1

    for left_txt, right_txt in alt_flow:
        c0, c1 = tbl.cell(row_cursor, 0), tbl.cell(row_cursor, 1)
        c0.width = Inches(3.15)
        c1.width = Inches(3.15)
        set_cell_margins(c0, 45, 45, 80, 80)
        set_cell_margins(c1, 45, 45, 80, 80)
        set_cell_text(c0, left_txt)
        set_cell_text(c1, right_txt)
        row_cursor += 1

    return tbl


def insert_uc_block(anchor_el, doc, title, spec_args, act_img, seq_img):
    h = insert_p_after(anchor_el, doc, title, style="Heading 5")
    lbl_spec = insert_p_after(h._element, doc, "Đặc tả usecase:", bold=True)
    tbl = insert_uc_spec_table_after(lbl_spec._element, doc, *spec_args)
    lbl_act = insert_p_after(tbl._tbl, doc, "Activity:", bold=True)
    p_act = insert_img_after(lbl_act._element, doc, act_img, width=Inches(6.0))
    lbl_seq = insert_p_after(p_act._element, doc, "Sequences:", bold=True)
    p_seq = insert_img_after(lbl_seq._element, doc, seq_img, width=Inches(6.0))
    return p_seq


def remove_element(el):
    parent = el.getparent()
    if parent is not None:
        parent.remove(el)


def build_v8():
    print("Loading base document:", BASE_DOCX)
    doc = docx.Document(BASE_DOCX)
    P = list(doc.paragraphs)
    T = list(doc.tables)
    body = doc._body._body

    # Grab SDT for UC11 (B416) before body changes
    uc11_sdt = body[416]

    # =========================================================================
    # 1. COVER & FRONT MATTER
    # =========================================================================
    set_paragraph_text(P[17], "TP. HỒ CHÍ MINH, NĂM HỌC 2026 - 2027 (PHIÊN BẢN V8)")

    set_paragraph_text(
        P[22],
        "\n".join(
            [
                "Hình 3-1 Sơ đồ Use Case tổng thể của hệ thống Harvest Grid (Phiên bản V8)",
                "Hình 3-2 Sơ đồ Class Diagram các thực thể dữ liệu (Phiên bản V8)",
                "Hình 3-3 Sơ đồ Kiến trúc Hệ thống Tổng thể của Harvest Grid (Phiên bản V8)",
                "Hình 3-4 Sơ đồ Ranh giới Triển khai Vật lý (Physical Deployment Architecture - V8)",
                "Hình 3-5 Sơ đồ Tổng quan Kiến trúc Dữ liệu (Data Architecture Overview - V8)",
                "Hình 3-6 Sơ đồ Mô hình ScriptableObject (Static Data Model - V8)",
                "Hình 3-7 Sơ đồ Hoạt động Vòng lặp Auto-Farming và Buff Cấp độ Ô đất (V8)",
                "Hình 3-8 Sơ đồ Hệ thống AI và Trợ lý Chatbot Cục bộ (AI & Chatbot Pipeline - V8)",
            ]
        ),
    )

    set_paragraph_text(
        P[27],
        "\n".join(
            [
                "Bảng 1.1. Bảng tổng hợp các chức năng chính của hệ thống",
                "Bảng 2.1. So sánh chi tiết UI Toolkit và uGUI trong phát triển game Unity",
                "Bảng 2.2. Các nhóm dữ liệu chính trong hệ thống",
                "Bảng 2.3. Mô hình phân tầng dữ liệu (tĩnh - động)",
                "Bảng 3.1. Đối chiếu Use Case ↔ Subsystem / Manager ↔ UI Screen ↔ Dữ liệu",
                "Bảng 3.2. Danh mục và đặc tả các ScriptableObject (Static Data)",
                "Bảng 3.3. Danh mục và đặc tả các cấu trúc Dữ liệu động (Dynamic Data)",
                "Bảng 3.4. Các đặc trưng đầu vào (Input Features) của AI Goal Item Suggestion",
                "Bảng 4.1. Bảng kịch bản kiểm thử chức năng thực tế (T01 - T13)",
            ]
        ),
    )

    # =========================================================================
    # 2. CHAPTER 1 UPDATES (Remove Cosmetics / CurrencyType; add Slot Level, Buy Coin, Chatbot)
    # =========================================================================
    set_paragraph_text(
        P[54],
        "Thiết kế hệ thống nâng cấp ô đất canh tác theo cấp độ (FarmSlot Level: cấp 0 khóa, cấp 1 mở khóa, cấp 2–5 tăng buff hiệu suất thu hoạch), hệ thống tiền tệ thống nhất (Money trong màn chơi và Coin tích lũy), cửa hàng nạp Coin (Coin Shop) và trợ lý AI Chatbot (Snoozy) tích hợp LLMUnity.",
    )
    set_paragraph_text(P[75], "PlayFab (User Data, Virtual Currency, Player Statistics).")
    set_paragraph_text(P[76], "ScriptableObject cho dữ liệu tĩnh (Item, Crop, Level, StoringSpace, SlotUpgradeViewSO...).")
    set_paragraph_text(
        P[93],
        "Hệ thống nâng cấp ô đất theo cấp độ (FarmSlot Level 0–5), tiền tệ thống nhất (Money/Coin), cửa hàng nạp Coin (Mock Payment) và Chatbot AI (Snoozy).",
    )
    set_paragraph_text(
        P[103],
        "Harvest Grid là game 2D trong đó người chơi quản lý kho đồ, lựa chọn và sắp xếp vật phẩm để tác động đến hiệu quả của nông trại tự động. Hệ thống cung cấp các chức năng chính gồm xác thực và quản lý dữ liệu người chơi, quản lý inventory kết hợp AI/Thuật toán hỗ trợ khi người chơi có nhu cầu, vận hành nông trại, lựa chọn và chơi màn, mở khóa và nâng cấp ô đất canh tác, mua Coin qua Coin Shop, trò chuyện với trợ lý Chatbot AI (Snoozy), nhận thưởng và lưu trữ dữ liệu.",
    )
    set_paragraph_text(
        P[115],
        "Nhận phần thưởng Coin, mở khóa/nâng cấp ô đất canh tác (FarmSlot Level), mua thêm Coin tại Coin Shop và hỏi đáp với Chatbot AI.",
    )

    # Table 0 (System Features Overview)
    t0 = T[0]
    set_cell_text(t0.cell(5, 2), "Nhận vật phẩm, tiền trong màn hoặc thưởng Coin (Register/Level/Top 50) qua PlayFab.")
    set_cell_text(t0.cell(6, 1), "Nâng cấp ô đất & Coin Shop")
    set_cell_text(
        t0.cell(6, 2),
        "Mở khóa (level 0 -> 1) và nâng cấp cấp độ FarmSlot (level 2–5 tăng buff hiệu suất) bằng Coin; nạp thêm Coin qua Coin Shop (Mock Payment).",
    )
    # Add row for Chatbot
    r_chat = t0.add_row()
    set_cell_text(r_chat.cells[0], "Người chơi")
    set_cell_text(r_chat.cells[1], "Trợ lý AI Chatbot (Snoozy)")
    set_cell_text(
        r_chat.cells[2],
        "Hỏi đáp thông tin màn chơi, cây trồng, nông sản, cửa hàng và trạng thái hiện tại qua LLMAgent (LLMUnity) kết hợp gọi tool Cmd.",
    )

    # =========================================================================
    # 3. CHAPTER 2 UPDATES (Remove Cosmetics, update Tables 2 & 3)
    # =========================================================================
    set_paragraph_text(
        P[145],
        "Trong Harvest Grid, Factory pattern được áp dụng để sinh vật phẩm và hành vi sử dụng vật phẩm (ItemUseFactory: AddPlantUse, ProviceResourceUse, HarvestUse) cũng như khi Shop xác định danh sách vật phẩm hiển thị trong cửa hàng: mỗi nhóm vật phẩm (hạt giống, công cụ thu hoạch, vật phẩm cung cấp tài nguyên) được khởi tạo dựa trên cấu hình lưu trong ScriptableObject, nhờ đó việc bổ sung loại vật phẩm mới trong tương lai không làm ảnh hưởng đến logic sinh vật phẩm đã có.",
    )
    set_paragraph_text(
        P[207],
        "Một trong những giá trị chính của ScriptableObject là khả năng tập trung và dùng chung dữ liệu. Khi nhiều đối tượng cần sử dụng cùng một tập dữ liệu tĩnh, việc lưu dữ liệu trong một ScriptableObject và tham chiếu đến asset này giúp tránh phải tạo nhiều bản sao dữ liệu trong từng đối tượng. Unity cũng hỗ trợ tạo các instance của lớp ScriptableObject thông qua CreateInstance và lưu chúng thành asset để sử dụng trong quá trình chạy game [2]. Trong đề tài Harvest Grid, ScriptableObject được sử dụng để lưu cấu hình tĩnh cho Item, Crop, Level, Plant và StoringSpace; các dữ liệu này đóng vai trò nguồn cấu hình cho System Layer và được designer chỉnh sửa trực tiếp trong Unity Editor.",
    )

    t2 = T[2]
    set_cell_text(t2.cell(2, 0), "Người dùng & Tiến trình")
    set_cell_text(t2.cell(2, 1), "PlayerProfile (UserData)")
    set_cell_text(
        t2.cell(2, 2),
        "Lưu thông tin tài khoản (userID, displayName), số dư Coin, cấp độ các ô đất (slotsLevels) và tiến trình màn chơi (finishedLevels).",
    )

    t3 = T[3]
    set_cell_text(t3.cell(1, 0), "Cấu hình Item / Crop / Level / StoringSpace")
    set_cell_text(t3.cell(5, 0), "Số dư Coin & Cấp độ ô đất (coin, slotsLevels)")
    set_cell_text(t3.cell(5, 1), "PlayFab Virtual Currency ('CN') & Local JSON")
    set_cell_text(t3.cell(5, 2), "Int / JSON")
    set_cell_text(
        t3.cell(5, 3),
        "Đồng bộ số dư Coin chính thức qua CoinRewardManager và lưu cấp độ từng FarmSlot (0: khóa, 1: mở khóa, 2–5: buff hiệu suất).",
    )

    # =========================================================================
    # 4. CHAPTER 3: FUNCTIONAL REQUIREMENTS & USE CASES
    # =========================================================================
    set_paragraph_text(
        P[299],
        "Nâng cấp ô đất & Coin Shop: FarmSlot quản lý trạng thái khóa/mở khóa và hệ số buff theo cấp độ (level = 0 là khóa, level = 1 là mở khóa cơ bản 1.0x, level = 2–5 tăng buff hiệu suất thu hoạch thêm +25%/cấp lên tối đa 2.0x). Giao diện UI_SlotUpgradePanel cho phép chi trả Coin để mở khóa hoặc nâng cấp ô đất; CoinShopUI (MockPaymentManager) cho phép mua thêm Coin qua chuyển khoản giả lập; và AIChatBox (Snoozy) cho phép người chơi hỏi đáp trực tiếp với trợ lý AI chạy cục bộ.",
    )
    set_paragraph_text(
        P[307],
        "Khả năng mở rộng: cấu hình ScriptableObject cho Item/Crop/Level/StoringSpace cho phép bổ sung nội dung mới mà không cần sửa mã nguồn lõi (System Layer tách biệt khỏi Data Layer).",
    )

    # Update Use Case Diagram (Hình 3-1)
    set_paragraph_image(P[315], os.path.join(V8_DIR, "New Usecase.drawio.png"), width=Inches(6.2))
    set_paragraph_text(P[316], "Hình 3-1: Sơ đồ Use Case tổng thể của hệ thống Harvest Grid (Phiên bản V8)", bold=True)

    set_paragraph_text(
        P[318],
        "1. Người chơi (Player): Là người dùng trực tiếp điều khiển trò chơi trên thiết bị di động. Người chơi thực hiện các nhóm chức năng chính: (1) Play game (quản lý kho đồ: Arrange/View/Add/Delete/Toggle Item; mua bán/làm mới Shop: Buy Item, Reroll shop, View Item Info, Sell Item/Crop; nhận hỗ trợ: Choose Help Sort Item, Choose Suggestion); (2) Manage Progress (View Level Tree, Select Level); (3) Shopping (mở khóa/nâng cấp ô đất Upgrade Slot và nạp xu Buy Coin); (4) Chat With Chatbot (hỏi đáp với trợ lý Snoozy); và (5) Login/register, Logout.\n"
        "2. Hệ thống tự động (System / Auto): Thực thi các tiến trình chạy ngầm định kỳ hoặc theo sự kiện: mô phỏng sinh trưởng cây trồng (ProgressTimer, Plant.Absorb), tự động tính toán và hiển thị bóng mờ gợi ý vật phẩm còn thiếu (GoalItemSuggestionManager), chấm điểm cửa hàng (ShopDecisionTree / AIHelper), thực thi suy diễn LLM cục bộ cho Chatbot (AIChatBox / LLMAgent), và lưu trữ/đồng bộ dữ liệu cục bộ và PlayFab.",
    )

    # Update Table 4 (Actors table)
    t4 = T[4]
    set_cell_text(t4.cell(1, 0), "Người chơi (Player)")
    set_cell_text(
        t4.cell(1, 1),
        "Người dùng chơi thông qua tài khoản PlayFab hoặc chế độ ngoại tuyến (Guest). Thực hiện Play game, Manage Progress, Shopping (Upgrade Slot, Buy Coin), Chat With Chatbot và Login/Logout.",
    )
    set_cell_text(t4.cell(1, 2), "Hỗ trợ cả PlayFab Auth & Guest Mode")
    r_sys = t4.add_row()
    set_cell_text(r_sys.cells[0], "Hệ thống tự động (System)")
    set_cell_text(
        r_sys.cells[1],
        "Tác nhân nền điều phối Auto-Farming, gợi ý AI (GoalItemSuggestionManager, AIHelper), suy diễn Chatbot cục bộ (LLMUnity) và đồng bộ lưu trữ.",
    )
    set_cell_text(r_sys.cells[2], "Chạy tự động trên runtime")

    # Update Table 5 (Danh sách Use Case)
    t5 = T[5]
    # Row 11 was UC11 Buy Cosmetics -> replace with UC11 Upgrade Slot
    set_cell_text(t5.cell(11, 0), "UC11", align=WD_ALIGN_PARAGRAPH.CENTER)
    set_cell_text(t5.cell(11, 1), "Upgrade Slot")
    set_cell_text(
        t5.cell(11, 2),
        "Cho phép người chơi mở khóa ô đất (level 0 -> 1) hoặc nâng cấp cấp độ ô đất (level 2–5) bằng Coin để nhận buff hiệu suất thu hoạch",
    )
    set_cell_text(t5.cell(11, 3), "UI_SlotUpgradePanel, FarmSlot.level (0: khóa, 1: mở, >1: buff)")

    # Add UC12 Buy Coin, UC13 Chat With Chatbot, UC14 View Level Tree & Logout note
    r_uc12 = t5.add_row()
    set_cell_text(r_uc12.cells[0], "UC12", align=WD_ALIGN_PARAGRAPH.CENTER)
    set_cell_text(r_uc12.cells[1], "Buy Coin")
    set_cell_text(
        r_uc12.cells[2],
        "Cho phép người chơi nạp thêm Coin thông qua Coin Shop và quy trình chuyển khoản giả lập (Mock Payment)",
    )
    set_cell_text(r_uc12.cells[3], "CoinShopUI, MockBankTransferUI, MockPaymentManager")

    r_uc13 = t5.add_row()
    set_cell_text(r_uc13.cells[0], "UC13", align=WD_ALIGN_PARAGRAPH.CENTER)
    set_cell_text(r_uc13.cells[1], "Chat With Chatbot")
    set_cell_text(
        r_uc13.cells[2],
        "Cho phép người chơi trò chuyện với trợ lý ảo Snoozy để tra cứu thông tin màn chơi, cây trồng, nông sản, shop và trạng thái game",
    )
    set_cell_text(r_uc13.cells[3], "AIChatBox, LLMAgent (LLMUnity), Cmd tools & CLI")

    # Insert Table 3.1 (Đối chiếu Use Case <-> Manager <-> UI <-> Data) right after TBL5
    p_tbl31_intro = insert_p_after(
        t5._tbl,
        doc,
        "Bảng 3.1. Đối chiếu Use Case ↔ Subsystem / Manager ↔ UI Screen ↔ Dữ liệu liên quan:",
        bold=True,
    )
    uc_map_rows = [
        ["Use Case", "Manager / Hệ thống", "Màn hình giao diện", "Dữ liệu tĩnh (SO)", "Dữ liệu động (Dynamic)"],
        ["Login / Register / Logout", "AuthManager, PlayFabAuthService, LocalAuthService", "LoginScene / HomePanel", "—", "UserData, AuthSession"],
        ["View Level Tree & Select Level", "LevelsManager, LevelGroup, LevelTreeUI", "HomePanel (LevelTree)", "LevelSO[]", "UserData.finishedLevels"],
        ["Manage Inventory (Arrange/View/Add/Delete/Toggle)", "InventoryManager, StoringSpaceManager, StoringSpace", "GameplayScene (Grid)", "ItemFootprintSO, StoringSpaceSO", "Inventory.storedItems"],
        ["Auto-Farming (AddPlant / ProvideResource / Harvest)", "FarmMono, ItemUseFactory, ProgressTimer", "GameplayScene (Farm)", "PlantPrototype, ItemPrototype", "Farm, FarmSlot (level), Plant"],
        ["Shop Gameplay Items (Buy / Reroll / View Info / Sell)", "ShopManager, ShopDecisionTree, ItemManager", "GameplayScene (ShopPanel)", "LevelSO.itemPool, CropSO", "Inventory.money, crops, storedItems"],
        ["Get Help (Help Sort Item & Suggestion)", "InventorySortService, GoalItemSuggestionManager, AIHelper", "Overlay trên InventoryGrid / Hint", "LevelSO.requiredCrops", "Inventory, StoringSpace.Cells"],
        ["Upgrade Slot (level 0 -> 1 -> 2..5)", "FarmSlotMono, UserManager", "UI_SlotUpgradePanel", "SlotUpgradeViewSO", "FarmSlot.level, UserData.coin"],
        ["Buy Coin (Mock Coin Shop)", "MockPaymentManager, UserManager", "CoinShopUI, MockBankTransferUI", "CoinPackageData[]", "UserData.coin, MockTransactionData"],
        ["Chat With Chatbot (Snoozy)", "AIChatBox, LLMAgent (LLMUnity), Cmd", "UIShopPanel (Chat UI)", "LevelSO, PlantPrototype, CropSO", "ShopManager, Inventory, Farm"],
        ["Settings & Profile & Leaderboard", "GraphicsSettingsManager, UserManager, LeaderboardManager", "SettingPanel, UserProfilePopup, LeaderboardUI", "—", "Settings, UserData, PlayFab Leaderboard"],
        ["Lưu / Tải / Nhận thưởng Coin", "DataPersistenceManager, CoinRewardManager", "Chạy ngầm / Popup thưởng", "LevelSO.coinReward", "UserData, GameData, PlayFab VC ('CN')"],
    ]
    insert_styled_table_after(
        p_tbl31_intro._element,
        doc,
        uc_map_rows,
        col_widths=[1.4, 1.4, 1.2, 1.1, 1.4],
    )

    # Remove old UC11: Buy Cosmetics (P390..P396 and uc11_sdt) and insert UC11 (Upgrade Slot), UC12 (Buy Coin), UC13 (Chat With Chatbot)
    anchor_before_uc11 = P[389]._element  # P389 is Sequences image of UC10
    for el in [P[390]._element, P[391]._element, uc11_sdt, P[392]._element, P[393]._element, P[394]._element, P[395]._element, P[396]._element]:
        remove_element(el)

    p_after_uc11 = insert_uc_block(
        anchor_before_uc11,
        doc,
        "UC11: Upgrade Slot",
        (
            "Upgrade Slot",
            "Cho phép người chơi mở khóa ô đất canh tác mới (từ level 0 lên level 1) hoặc nâng cấp cấp độ ô đất hiện có (level 2 đến tối đa level 5) bằng Coin để nhận buff tăng hệ số hiệu suất thu hoạch.",
            "Người chơi",
            "Người chơi đang ở màn hình chính (Home); ô đất chưa đạt cấp tối đa (level < 5).",
            "Nếu thành công: số dư Coin của người chơi bị trừ theo giá (level + 1) × 5 Coin, cấp độ FarmSlot.level tăng thêm 1, giao diện và dữ liệu UserData được lưu lại. Nếu thất bại: số dư Coin và cấp độ ô đất giữ nguyên.",
            [
                ("1. Người chơi nhấn vào một ô đất (FarmSlot) trên màn hình chính.", ""),
                ("", "2. Hệ thống đọc cấp độ hiện tại (FarmSlot.level) và tính giá mở khóa/nâng cấp: (level + 1) × 5 Coin."),
                ("", "3. Hệ thống mở UI_SlotUpgradePanel, hiển thị tiêu đề tương ứng ('Mua ô đất' nếu level = 0, 'Nâng cấp ô đất' nếu level >= 1), giá và số dư Coin hiện có."),
                ("4. Người chơi nhấn nút xác nhận (Yes).", ""),
                ("", "5. Hệ thống kiểm tra điều kiện chưa đạt cấp tối đa (!IsMaxLevel) và đủ Coin (CanAfford)."),
                ("", "6. Hệ thống trừ Coin qua UserManager.AddMoney(-price), tăng FarmSlot.level + 1, cập nhật Sprite ô đất (ApplyLevelSprite) và lưu dữ liệu."),
                ("", "7. Hệ thống cập nhật UIMetricsPanel, đóng UI_SlotUpgradePanel và kết thúc."),
            ],
            [
                ("", "3.1 Ô đất đã đạt cấp tối đa (level = 5): Hệ thống hiển thị 'Ô đất cấp tối đa', thông báo đạt cấp tối đa và vô hiệu hóa nút xác nhận."),
                ("", "5.1 Người chơi không đủ Coin (playerMoney < price): Hệ thống hiển thị cảnh báo 'Không đủ xu!' và vô hiệu hóa nút xác nhận; dữ liệu không thay đổi."),
                ("4.1 Người chơi nhấn nút Hủy (No).", "4.1.1 Hệ thống đóng UI_SlotUpgradePanel và giữ nguyên trạng thái ô đất."),
            ],
        ),
        os.path.join(DIAG_V8, "uc11_upgrade_slot_activity.png"),
        os.path.join(DIAG_V8, "uc11_upgrade_slot_sequence.png"),
    )

    p_after_uc12 = insert_uc_block(
        p_after_uc11._element,
        doc,
        "UC12: Buy Coin",
        (
            "Buy Coin",
            "Cho phép người chơi mua thêm Coin thông qua cửa hàng Coin Shop và quy trình chuyển khoản ngân hàng giả lập (Mock Payment - Test Only) để dùng cho việc mở khóa/nâng cấp ô đất.",
            "Người chơi",
            "Người chơi đang ở màn hình chính và có thể tương tác với thanh chỉ số người chơi (UIMetricsPanel).",
            "Nếu giao dịch thành công và lưu dữ liệu an toàn: số dư Coin trong UserData được cộng thêm lượng Coin của gói đã chọn và lưu lịch sử giao dịch cục bộ. Nếu hủy hoặc lưu lỗi: số dư Coin không thay đổi.",
            [
                ("1. Người chơi nhấn nút nạp xu (Top Up) trên UIMetricsPanel.", ""),
                ("", "2. Hệ thống gọi MockPaymentManager.OpenCoinShop(), hiển thị CoinShopUI với số dư hiện tại và danh sách 4 gói CoinPackageData (Small, Medium, Large, Mega)."),
                ("3. Người chơi chọn một gói Coin muốn mua (nhấn BUY).", ""),
                ("", "4. Hệ thống tạo giao dịch MockTransactionData ở trạng thái Pending với mã giao dịch và nội dung chuyển khoản riêng, sau đó mở MockBankTransferUI."),
                ("5. Người chơi kiểm tra thông tin chuyển khoản giả lập và nhấn 'Simulate Successful Transfer'.", ""),
                ("", "6. Hệ thống gọi UserManager.TryAddCoinsAndSave(coinAmount) để cộng Coin và lưu UserData qua DataPersistenceManager."),
                ("", "7. Khi lưu thành công, hệ thống chốt giao dịch Success, cập nhật số dư trên CoinShopUI/UIMetricsPanel qua sự kiện OnCoinsChanged và hiển thị thông báo thành công."),
            ],
            [
                ("5.1 Người chơi nhấn 'Cancel Transaction'.", "5.1.1 Hệ thống đánh dấu giao dịch là Cancelled, lưu vào lịch sử cục bộ và quay lại CoinShopUI mà không thay đổi số Coin."),
                ("", "6.1 Quá trình lưu UserData thất bại: UserManager tự động rollback số dư Coin về giá trị cũ, đánh dấu giao dịch Failed và hiển thị thông báo lỗi."),
            ],
        ),
        os.path.join(DIAG_V8, "uc12_buy_coin_activity.png"),
        os.path.join(DIAG_V8, "uc12_buy_coin_sequence.png"),
    )

    insert_uc_block(
        p_after_uc12._element,
        doc,
        "UC13: Chat With Chatbot",
        (
            "Chat With Chatbot",
            "Cho phép người chơi đặt câu hỏi bằng ngôn ngữ tự nhiên (hoặc nhập lệnh cli) cho trợ lý AI Snoozy để tra cứu thông tin màn chơi, cây trồng, nông sản, cửa hàng và trạng thái gameplay hiện tại ngay trên thiết bị.",
            "Người chơi",
            "Giao diện trò chuyện (AIChatBox) đã được gắn kết (BindChatUI) và mô hình LLMUnity (LLMAgent) đã sẵn sàng.",
            "Người chơi nhận được câu trả lời ngắn gọn, thân thiện từ Snoozy dựa trên dữ liệu thực tế của trò chơi (hoặc kết quả thực thi lệnh CLI).",
            [
                ("1. Người chơi mở khung chat Snoozy, nhập câu hỏi vào ô chat-input và nhấn Gửi (Send/Enter).", ""),
                ("", "2. AIChatBox hiển thị tin nhắn của người chơi và dòng trạng thái 'Thinking...' lên chat-transcript."),
                ("", "3. Hệ thống đóng gói câu hỏi cùng danh sách các công cụ Cmd đã đăng ký (get_levels, get_level_info, get_plant_catalog, get_plant_info, get_crop_catalog, get_shop_info, get_game_state) gửi tới LLMAgent."),
                ("", "4. Nếu LLMAgent trả về JSON yêu cầu gọi công cụ ({\"tool\":..., \"arguments\":...}), AIChatBox thực thi Cmd.Call() tối đa 3 vòng và phản hồi kết quả dữ liệu lại cho LLMAgent."),
                ("", "5. LLMAgent tổng hợp kết quả công cụ thành câu trả lời ngắn gọn bằng ngôn ngữ tự nhiên ({\"answer\":...})."),
                ("", "6. AIChatBox thay thế dòng 'Thinking...' bằng câu trả lời hoàn chỉnh và cuộn xuống cuối khung chat."),
            ],
            [
                ("1.1 Người chơi nhập chuỗi bắt đầu bằng 'cli ' (ví dụ: cli help hoặc cli debug_mode <code>).", "1.1.1 AIChatBox bỏ qua LLM và gọi trực tiếp Cmd.Run(), hiển thị kết quả lệnh ngay lập tức."),
                ("", "3.1 LLMAgent chưa sẵn sàng hoặc gặp lỗi suy diễn: Hệ thống hiển thị thông báo lỗi thân thiện và giải phóng cờ isSending."),
            ],
        ),
        os.path.join(DIAG_V8, "uc13_chatbot_activity.png"),
        os.path.join(DIAG_V8, "uc13_chatbot_sequence.png"),
    )

    # =========================================================================
    # 5. CHAPTER 3: CLASS DIAGRAM & ENTITY DESCRIPTIONS
    # =========================================================================
    set_paragraph_image(P[399], os.path.join(V8_DIR, "NewUML.drawio.png"), width=Inches(6.2))
    set_paragraph_text(P[400], "Hình 3-2: Sơ đồ Class Diagram các thực thể dữ liệu (Phiên bản V8)", bold=True)

    # Inventory (P471..P478)
    set_paragraph_text(
        P[472],
        "Inventory đại diện cho kho chứa nông sản, danh sách vật phẩm đã đặt trên lưới và ví tiền trong màn chơi (money) của người chơi.",
    )
    set_paragraph_text(P[474], "money: int - số tiền hiện có trong màn chơi (dùng để mua/làm mới vật phẩm tại ShopPanel).")
    set_paragraph_text(
        P[478],
        "Lưu ý V8: Kiểu enum đa tiền tệ CurrencyType (Money, Gold, Diamond) đã được loại bỏ. Trò chơi sử dụng thống nhất money (trong Inventory cho từng màn chơi) và coin (trong PlayerProfile/UserData cho tiến trình tài khoản).",
    )

    # FarmSlot (P489..P501)
    set_paragraph_text(
        P[493],
        "level: int - cấp độ của ô đất (level = 0 là bị khóa chưa thể gieo trồng; level = 1 là đã mở khóa với hiệu suất chuẩn 1.0x; level từ 2 đến 5 là đã nâng cấp để nhận buff tăng hiệu suất thu hoạch).",
    )
    set_paragraph_text(P[494], "")  # removed soilMoisture
    set_paragraph_text(P[495], "plant: Plant - cây trồng hiện có trên ô đất (tối đa một cây, null nếu trống).")
    set_paragraph_text(
        P[500],
        "Phương thức bổ sung & quy ước chỉ số: GetEfficiencyMultiplier(): float trả về hệ số hiệu suất theo cấp độ (Level 1 = 1.0, Level 2 = 1.25, Level 3 = 1.5, Level 4 = 1.75, Level 5 = 2.0). Các yếu tố cũ như SoilQuality và SoilMoisture đã được loại bỏ hoàn toàn.",
    )

    # Replace CosmeticData section (P535..P548) with Level & PlayerProfile
    set_paragraph_text(P[535], "Nhóm lớp tiến trình và hồ sơ người chơi")
    set_paragraph_text(P[536], "Lớp Level")
    set_paragraph_text(P[537], "Level đại diện cho cấu hình và thông số cốt lõi của một màn chơi trong hệ thống.")
    set_paragraph_text(P[538], "Thuộc tính:")
    set_paragraph_text(P[539], "id: int - mã định danh màn chơi (tương ứng levelID trong LevelSO).")
    set_paragraph_text(P[540], "timeBudget: float - ngân sách thời gian giới hạn của màn chơi.")
    set_paragraph_text(P[541], "coinReward: int - phần thưởng Coin nhận được khi hoàn thành màn chơi.")
    set_paragraph_text(P[542], "Lớp PlayerProfile (UserData)")
    set_paragraph_text(P[543], "PlayerProfile lưu trữ thông tin hồ sơ người chơi, tài nguyên Coin tích lũy và liên kết tới nông trại cùng các màn chơi.")
    set_paragraph_text(P[544], "Thuộc tính:")
    set_paragraph_text(P[545], "userID: string - mã định danh duy nhất của tài khoản/thiết bị người chơi.")
    set_paragraph_text(P[546], "displayName: string - tên hiển thị của người chơi.")
    set_paragraph_text(P[547], "coin: int - số dư Coin hiện có (dùng để mở khóa/nâng cấp FarmSlot; nhận từ thưởng và Coin Shop).")
    set_paragraph_text(P[548], "Liên kết: PlayerProfile liên kết với Farm (quản lý danh sách FarmSlot theo level) và hệ thống Level.")

    # P550: Class diagram summary
    set_paragraph_text(
        P[550],
        "Biểu đồ lớp V8 thể hiện ba nhóm thành phần chính: nhóm vật phẩm và kho đồ (StoringSpace, Footprint, StoredObject, Item, lớp trừu tượng ItemUse cùng các lớp kế thừa HarvestUse/AddPlantUse/ProviceResourceUse, ProgressTimer, Inventory) quản lý việc sắp xếp không gian, tiền tệ màn chơi và công dụng vật phẩm; nhóm nông trại (Farm, FarmSlot với thuộc tính level quy định trạng thái khóa/mở/buff hiệu suất, Crop, Plant, PlantStage) hiện thực cơ chế Auto-Farming; và nhóm tiến trình & hồ sơ (Level, PlayerProfile) quản lý cấp độ màn chơi, phần thưởng và số dư Coin. Toàn bộ các thành phần cũ gồm CosmeticData, CosmeticsType, CurrencyType, SoilQuality và SoilMoisture đã được loại bỏ để tinh gọn kiến trúc và tập trung vào chiều sâu gameplay.",
    )

    # =========================================================================
    # 6. CHAPTER 3: SYSTEM ARCHITECTURE, DEPLOYMENT & DATA ARCHITECTURE
    # =========================================================================
    set_paragraph_image(P[552], os.path.join(DIAG_V8, "diagram_system_arch_v8.png"), width=Inches(6.2))
    set_paragraph_text(P[553], "Hình 3-3: Sơ đồ Kiến trúc Hệ thống Tổng thể của Harvest Grid (Phiên bản V8)", bold=True)

    set_paragraph_text(
        P[555],
        "Về tổng thể, kiến trúc hệ thống của Harvest Grid phiên bản V8 (Hình 3-3) được tổ chức thành ba phân hệ chính gắn kết chặt chẽ:\n"
        "1. Hệ thống trò chơi (Game System): Bao gồm hai Scene chính: Main Menu (Home) Scene (quản lý hồ sơ Player Profile, quản lý ô đất Farm Management với cấp độ level 0..5, cửa hàng nạp xu Coin Shop, trợ lý AI Chatbot Snoozy, thiết lập Settings, cây cấp độ Level Tree và xác thực Authentication) và Gameplay Scene (thực thi vòng lặp canh tác tự động Auto-Farming Simulation, hỗ trợ quản lý không gian Space Management Helper / InventorySortService, hệ thống gợi ý GoalItemSuggestionManager & AIHelper, bộ máy trọng số cửa hàng ShopDecisionTree, thực thể Item, hệ thống kho đồ dạng lưới Inventory & Grid System và hiệu ứng DOTween). Các Manager cốt lõi (GameManager, AuthManager, LevelsManager, UserManager, ItemManager, ShopManager, FarmMono, InventoryManager, MockPaymentManager, CoinRewardManager, DataPersistenceManager, AIChatBox) điều phối nghiệp vụ xuyên suốt.\n"
        "2. Hệ thống dữ liệu (Data System): Phân định rõ rệt thành Dữ liệu tĩnh (Static Data - ScriptableObject: LevelSO, ItemPrototype/ItemSO, PlantPrototype/PlantSO, CropSO, StoringSpaceSO, SlotUpgradeViewSO, GameplaySceneDataSO) và Dữ liệu động (Dynamic Data: PlayFab Cloud Save / Virtual Currency 'CN' / Leaderboard và Local JSON lưu UserData, GameData, Settings, lịch sử MockTransactionData).\n"
        "3. Triển khai và phân phối (Deployment & Distribution): Quản lý mã nguồn qua GitHub -> biên dịch Unity Build (.aab) -> Google Play Console -> phân phối đến thiết bị Android của người chơi.",
    )

    set_paragraph_image(P[558], os.path.join(DIAG_V8, "diagram_deployment_arch_v8.png"), width=Inches(6.2))
    set_paragraph_text(P[559], "Hình 3-4: Sơ đồ Ranh giới Triển khai Vật lý (Android Device ↔ PlayFab Cloud - V8)", bold=True)

    set_paragraph_text(
        P[560],
        "Sơ đồ Hình 3-4 chi tiết hóa ranh giới vật lý của hệ thống V8:\n"
        "• Thiết bị di động (Android Device Runtime): Toàn bộ mã nguồn Unity Game Engine, logic mô phỏng nông trại (FarmMono với FarmSlot level 0..5), thuật toán sắp xếp kho đồ (InventorySortService), bộ máy gợi ý (GoalItemSuggestionManager, AIHelper, ShopDecisionTree), trợ lý Chatbot Snoozy (AIChatBox + LLMUnity suy diễn mô hình GGUF trực tiếp trên thiết bị), hệ thống Coin Shop giả lập (MockPaymentManager), Static Data (ScriptableObjects đóng gói trong APK) và bộ nhớ cục bộ Local JSON đều nằm trọn vẹn và thực thi 100% trên thiết bị của người chơi.\n"
        "• Dịch vụ Đám mây (Microsoft Azure PlayFab Cloud): Đóng vai trò backend từ xa khi có kết nối Internet nhằm phục vụ: (1) Xác thực người dùng (PlayFab Auth); (2) Đồng bộ số dư Virtual Currency 'CN' và nhận thưởng qua CloudScript (CoinRewardManager); (3) Sao lưu tiến trình (Cloud Save JSON); và (4) Bảng xếp hạng toàn cầu (PlayFab Leaderboard).",
    )

    set_paragraph_text(P[564], "Player Profile (UserProfilePopup): Quản lý thông tin hồ sơ (userID, displayName), số dư Coin và lịch sử màn chơi.")
    set_paragraph_text(P[565], "Farm Management (Slot Upgrade): Cho phép người chơi mở khóa ô đất từ level 0 lên level 1 và nâng cấp từ level 2 đến level 5 để tăng hệ số buff hiệu suất thu hoạch.")
    set_paragraph_text(P[566], "Coin Shop & AI Chatbot: Cung cấp chức năng mua thêm Coin qua giao diện CoinShopUI / MockBankTransferUI và trò chuyện tra cứu dữ liệu game cùng trợ lý Snoozy (AIChatBox).")
    set_paragraph_text(P[575], "Shop AI & AI Helper: ShopDecisionTree điều chỉnh trọng số xuất hiện của vật phẩm trong cửa hàng dựa trên tiền, số bản sao và mục tiêu còn thiếu; AIHelper kết hợp LLMComunicator đưa ra gợi ý chiến thuật.")
    set_paragraph_text(P[581], "MockPaymentManager & CoinRewardManager: Quản lý luồng nạp Coin thử nghiệm (CoinShopUI, MockBankTransferUI) và đồng bộ thưởng Coin chính thức qua PlayFab CloudScript ('CN').")

    # Fix broken Section 3.4 Data Architecture ordering (P586..P654)
    # First, inspect what P587..P635 currently do and cleanly reorganize:
    # P586: "Thiết kế kiến trúc dữ liệu và mô hình ScriptableObject"
    # P587: clear stray line ("GameplaySceneManager...") - GameplaySceneManager is part of Managers list, let's put it cleanly in P585!
    set_paragraph_text(
        P[585],
        "ItemManager & ShopManager & GameplayPageController: Điều phối vật phẩm, cửa hàng trong màn chơi và vòng đời điều khiển GameplayScene.",
    )
    set_paragraph_text(P[587], "")
    set_paragraph_text(P[588], "3.4.1. Tổng quan Kiến trúc Dữ liệu")
    # Clear old P589..P599 scrambled labels and rebuild cleanly around P588..P634!
    set_paragraph_text(P[589], "")
    set_paragraph_image(P[590], os.path.join(DIAG_V8, "diagram_data_arch_v8.png"), width=Inches(6.2))
    set_paragraph_text(P[591], "Hình 3-5: Sơ đồ Tổng quan Kiến trúc Dữ liệu của Harvest Grid (Phiên bản V8)", bold=True)
    set_paragraph_text(
        P[592],
        "Kiến trúc dữ liệu của Harvest Grid thiết lập luồng vận hành khép kín và phân tầng rõ rệt giữa Dữ liệu tĩnh và Dữ liệu động:\n"
        "1. Dữ liệu tĩnh (Static Data - ScriptableObjects) cung cấp định nghĩa luật chơi, quy cách vật phẩm, thông số cây trồng, cấu hình nâng cấp ô đất và điều kiện màn chơi cho Runtime Systems khi Scene khởi động.\n"
        "2. Trong quá trình chơi, tương tác với kho đồ, nông trại (FarmSlot.level), cửa hàng và Coin Shop làm thay đổi trạng thái Dữ liệu động (Dynamic Data - UserData, Farm, Inventory, MockTransactionData).\n"
        "3. DataPersistenceManager tuần tự hóa Dữ liệu động thành JSON lưu cục bộ và đồng bộ lên PlayFab Cloud khi đăng nhập trực tuyến.\n"
        "4. Hệ thống AI (GoalItemSuggestionManager, AIHelper, ShopDecisionTree) và Chatbot Snoozy (AIChatBox thông qua Cmd tools) đọc trực tiếp Static Data và Dynamic Data để gợi ý và giải đáp tức thời cho người chơi.",
    )
    set_paragraph_text(P[593], "3.4.2. Dữ liệu tĩnh (Static Data - ScriptableObject)")
    # Move/keep TBL9 (Table 3.2) after a new SO diagram inserted at P594!
    set_paragraph_image(P[594], os.path.join(DIAG_V8, "diagram_scriptable_objects_v8.png"), width=Inches(6.2))
    set_paragraph_text(P[595], "Hình 3-6: Sơ đồ Mô hình ScriptableObject trong Harvest Grid (Phiên bản V8)", bold=True)
    set_paragraph_text(P[596], "Bảng 3.2. Danh mục và đặc tả các ScriptableObject (Static Data) trong hệ thống:", bold=True)
    # Remove duplicate old P598 ("Dữ liệu tĩnh...") and P599 ("Bảng 3.3...")? Wait: TBL9 is right before P593 in XML, and TBL10 is right after P599!
    # Let's check exact XML order of TBL9 and TBL10! Wait: earlier inspect_v7 showed:
    # B615 P590 IMG -> B616 P591 -> B617 P592 -> B618 TBL9 -> B619 P593 -> B620 P594 -> B621 P595 -> B622 P596 -> B623 P597 -> B624 P598 -> B625 P599 -> B626 TBL10!
    # So TBL9 is physically located between P592 and P593!
    # Let's respect the physical positions of TBL9 and TBL10 so everything reads in exact top-to-bottom order without needing to move tables!
    # Look how clean that becomes if we map:
    # P588: "3.4.1. Tổng quan Kiến trúc Dữ liệu"
    # P590: IMG -> diagram_data_arch_v8.png (Hình 3-5)
    # P591: "Hình 3-5: Sơ đồ Tổng quan Kiến trúc Dữ liệu của Harvest Grid (Phiên bản V8)"
    # P592: Data Architecture 4-step description + "3.4.2. Dữ liệu tĩnh (Static Data - ScriptableObject)" + "Bảng 3.2. Danh mục..."
    # [TBL9 sits right here!]
    # P593: IMG -> diagram_scriptable_objects_v8.png (Hình 3-6)
    # P594: "Hình 3-6: Sơ đồ Mô hình ScriptableObject trong Harvest Grid (Phiên bản V8)"
    # P595: "" (clear)
    # P596: "" (clear)
    # P597: "Tương tự cơ chế phân tầng dữ liệu..."
    # P598: "3.4.3. Dữ liệu động (Dynamic Data - Runtime State)"
    # P599: "Bảng 3.3. Danh mục và đặc tả các cấu trúc Dữ liệu động (Dynamic Data) trong hệ thống:"
    # [TBL10 sits right here!]

    set_paragraph_text(
        P[592],
        "Kiến trúc dữ liệu của Harvest Grid thiết lập luồng vận hành khép kín và phân tầng rõ rệt giữa Dữ liệu tĩnh và Dữ liệu động:\n"
        "1. Dữ liệu tĩnh (Static Data - ScriptableObjects) cung cấp định nghĩa luật chơi, quy cách vật phẩm, thông số cây trồng, cấu hình nâng cấp ô đất và điều kiện màn chơi cho Runtime Systems.\n"
        "2. Trong quá trình chơi, tương tác với kho đồ, nông trại (FarmSlot.level), cửa hàng và Coin Shop làm thay đổi trạng thái Dữ liệu động.\n"
        "3. DataPersistenceManager tuần tự hóa Dữ liệu động thành JSON lưu cục bộ và đồng bộ lên PlayFab Cloud khi đăng nhập trực tuyến.\n"
        "4. Hệ thống AI (GoalItemSuggestionManager, AIHelper, ShopDecisionTree) và Chatbot Snoozy (AIChatBox thông qua Cmd tools) đọc trực tiếp hai tầng dữ liệu để hỗ trợ người chơi.",
    )
    set_paragraph_text(P[593], "3.4.2. Dữ liệu tĩnh (Static Data - ScriptableObject)")
    P[593].style = doc.styles["Heading 3"]
    set_paragraph_image(P[594], os.path.join(DIAG_V8, "diagram_scriptable_objects_v8.png"), width=Inches(6.2))
    set_paragraph_text(P[595], "Hình 3-6: Sơ đồ Mô hình ScriptableObject trong Harvest Grid (Phiên bản V8)", bold=True)
    P[596].style = doc.styles["normal"]
    set_paragraph_text(P[596], "Bảng 3.2. Danh mục và đặc tả các ScriptableObject (Static Data) trong hệ thống:", bold=True)
    # Ensure TBL9 sits after P596, and P598/P599/TBL10 sit after P608 (Static Data prose)
    P[596]._element.addnext(T[9]._tbl)
    P[598].style = doc.styles["Heading 3"]
    set_paragraph_text(P[598], "3.4.3. Dữ liệu động (Dynamic Data - Runtime State)")
    set_paragraph_text(P[599], "Bảng 3.3. Danh mục và đặc tả các cấu trúc Dữ liệu động (Dynamic Data) trong hệ thống:", bold=True)
    P[608]._element.addnext(P[598]._element)
    P[598]._element.addnext(P[599]._element)
    P[599]._element.addnext(T[10]._tbl)
    set_paragraph_text(P[609], "")  # remove duplicate 'Dữ liệu động (Dynamic Data)' heading

    # Update TBL9 (Table 3.2 - ScriptableObjects)
    t9 = T[9]
    set_cell_text(t9.cell(1, 3), "levelID, timeBudget, coinReward, requiredCrops (List<CropRequirement>), itemPool (List<ItemChanceEntry>), storingSpaceSO, farmMono")
    set_cell_text(t9.cell(4, 3), "Id, Name, Rarity, Price, Icon, Footprint, Uses[] (AddPlantUse / ProviceResourceUse / HarvestUse), ProgressTimer")
    r_so_up = t9.add_row()
    set_cell_text(r_so_up.cells[0], "SlotUpgradeViewSO")
    set_cell_text(r_so_up.cells[1], "1 asset cấu hình view")
    set_cell_text(r_so_up.cells[2], "Quản lý dữ liệu hiển thị và quy tắc giá/cấp độ tối đa cho UI_SlotUpgradePanel")
    set_cell_text(r_so_up.cells[3], "MaxLevel (5), CostPerLevel (5), slotIndex, slotLevel, price, playerMoney, warning")

    # Update TBL10 (Table 3.3 - Dynamic Data)
    t10 = T[10]
    set_cell_text(t10.cell(1, 1), "userId, username, displayName, coin, slotsLevels, finishedLevels")
    set_cell_text(t10.cell(1, 4), "Lưu thông tin hồ sơ người chơi, số dư Coin, cấp độ từng ô đất và các màn đã hoàn thành")
    set_cell_text(t10.cell(4, 1), "slotID, plant, level, beingEffected")
    set_cell_text(t10.cell(4, 4), "Lưu trạng thái từng ô đất và cấp độ (0: khóa, 1: mở khóa, 2–5: buff hiệu suất thu hoạch)")
    r_tx = t10.add_row()
    set_cell_text(r_tx.cells[0], "MockTransactionData")
    set_cell_text(r_tx.cells[1], "transactionId, coinPackageId, coinAmount, amountVnd, status, isProcessed")
    set_cell_text(r_tx.cells[2], "Local JSON (mock_payment_history_test_only.json)")
    set_cell_text(r_tx.cells[3], "MockPaymentManager")
    set_cell_text(r_tx.cells[4], "Lưu lịch sử giao dịch nạp Coin giả lập (Pending / Success / Cancelled / Failed)")

    # Remove Cosmetics/Currency mentions in P606, P631
    set_paragraph_text(P[606], "Other Assets: Các tài nguyên dùng chung như Resource (Growth, Water, Light, Nutrients), Audio và Icon.")
    set_paragraph_text(P[631], "SlotsLevels & FinishedLevels: Danh sách cấp độ từng ô đất (FarmSlot.level) và kỷ lục hoàn thành các màn chơi.")

    # Merge the split GameplaySceneData paragraphs cleanly at P634, and clear P644..P653!
    set_paragraph_text(
        P[634],
        "Trong Unity, việc chuyển Scene có thể dẫn đến việc các đối tượng thuộc Scene hiện tại bị hủy và các đối tượng của Scene mới được khởi tạo. Để giải quyết vấn đề này, GameplaySceneDataSO đóng vai trò vùng dữ liệu trung gian trong bộ nhớ, tiếp nhận cấu hình LevelSO và trạng thái cần thiết từ Main Menu Scene để GameplayPageController khởi tạo kho đồ, nông trại và trạng thái ban đầu cho Gameplay Scene mà không thay thế hệ thống lưu trữ lâu dài DataPersistenceManager.",
    )
    for idx in range(644, 654):
        set_paragraph_text(P[idx], "")

    # Section 3.5: Auto-Farming Loop & FarmSlot Level Buff
    set_paragraph_image(P[636], os.path.join(DIAG_V8, "diagram_autofarming_loop_v8.png"), width=Inches(6.2))
    set_paragraph_text(P[637], "Hình 3-7: Sơ đồ Hoạt động Vòng lặp Auto-Farming và Buff Cấp độ Ô đất (V8)", bold=True)
    set_paragraph_text(
        P[638],
        "Hệ thống nông trại của Harvest Grid vận hành theo mô hình tự động hóa có điều kiện (Conditional Auto-Farming) thông qua tương tác gián tiếp bằng vật phẩm kết hợp chỉ số cấp độ ô đất. Quy trình diễn ra qua 4 bước chính như minh họa trên Hình 3-7:\n"
        "1. Khởi tạo gieo trồng: Người chơi chọn vật phẩm hạt giống (Seed Item) từ kho đồ. Thao tác kích hoạt gọi AddPlantUse.Apply() -> FarmMono.Instance.AddPlant(), đưa đối tượng Plant nhân bản vào một FarmSlot đang mở khóa (slot.level > 0) và còn trống (IsEmpty()). Plant bắt đầu chu trình sinh trưởng (BeginGrow) và tiến vào giai đoạn 1 (Stage 1).\n"
        "2. Hấp thụ tài nguyên và sinh trưởng: Mỗi cây duy trì danh sách các giai đoạn PlantStage. Tại mỗi giai đoạn, cây yêu cầu tập tài nguyên nextStageRequirement (thuộc enum Resource: Growth, Water, Light, Nutrients). Người chơi sử dụng các vật phẩm bổ trợ mang ProviceResourceUse để cung cấp tài nguyên qua Plant.Absorb(resource, amount). Khi toàn bộ tài nguyên yêu cầu được thỏa mãn, cây tự động kích hoạt GrowToNextStage(), cập nhật Sprite hiển thị và chuyển sang giai đoạn kế tiếp.\n"
        "3. Thu hoạch, buff hiệu suất ô đất và đánh giá phẩm cấp: Khi cây chín hoàn toàn (IsFullyGrown == true), công cụ thu hoạch mang HarvestUse gọi Plant.Harvest(efficiency) với hệ số tổng hợp bằng effective × slot.GetEfficiencyMultiplier():\n"
        "   - Hệ số buff của ô đất: GetEfficiencyMultiplier() = 1.0 + (clamp(level, 1, 5) - 1) × 0.25 (Level 1 = 1.0x, Level 2 = 1.25x, Level 3 = 1.50x, Level 4 = 1.75x, Level 5 = 2.00x).\n"
        "   - Sản lượng: TotalYield = max(1, round(averageCropCount × efficiency))\n"
        "   - Phẩm cấp sao chính: BaseStar = clamp(floor(efficiency × 2), 1, 5); Phẩm cấp phụ: SecondStar = (BaseStar < 5) ? BaseStar + 1 : BaseStar - 1\n"
        "   Nông sản sau thu hoạch được cộng dồn trực tiếp vào Inventory.Crops, đồng thời FarmSlot được giải phóng cho chu kỳ mới.\n"
        "4. Mở khóa và nâng cấp ô canh tác (FarmSlot Level 0..5): Thông qua giao diện UI_SlotUpgradePanel trên màn hình chính, các ô đất ở trạng thái level = 0 đang bị khóa (không thể gieo trồng); nâng lên level = 1 để mở khóa ô đất; và tiếp tục nâng cấp từ level 2 đến level 5 (chi phí (level + 1) × 5 Coin) để nhận buff tăng +25% hiệu suất thu hoạch mỗi cấp.",
    )

    # Section 3.6: AI Systems & Chatbot Snoozy
    set_paragraph_text(P[639], "3.6. Thiết kế chi tiết Hệ thống Trí tuệ Nhân tạo (AI Suggestion, Shop AI & Chatbot Snoozy)")
    set_paragraph_image(P[640], os.path.join(DIAG_V8, "diagram_ai_pipeline_v8.png"), width=Inches(6.2))
    set_paragraph_text(P[641], "Hình 3-8: Sơ đồ Hệ thống AI và Trợ lý Chatbot Cục bộ (AI & Chatbot Pipeline - V8)", bold=True)
    set_paragraph_text(
        P[642],
        "Trong phiên bản V8, phân hệ trí tuệ nhân tạo của Harvest Grid được tổ chức thành ba thành phần chạy 100% cục bộ trên thiết bị người chơi:\n"
        "• GoalItemSuggestionManager: Hệ thống hỗ trợ quyết định dựa trên tập luật (Rule-Based) đối chiếu mục tiêu màn chơi với kho đồ hiện tại để chiếu bóng mờ gợi ý (Visual Ghost Overlay) trên lưới.\n"
        "• AIHelper & ShopDecisionTree: Bộ đánh giá heuristic chấm điểm các vật phẩm trong cửa hàng (Buy / ReorganizeThenBuy / Wait), kết hợp LLMComunicator viết lại lời khuyên ngắn gọn tự nhiên.\n"
        "• AIChatBox ('Snoozy'): Giao diện trò chuyện tích hợp LLMAgent (LLMUnity chạy mô hình GGUF cục bộ) cho phép người chơi đặt câu hỏi tự do và tự động gọi các công cụ Cmd nội bộ để tra cứu dữ liệu game theo thời gian thực.\n"
        "Bảng 3.4. Các đặc trưng đầu vào (Input Features) của AI Goal Item Suggestion:",
    )
    set_paragraph_text(
        P[643],
        "Quy trình ra quyết định của GoalItemSuggestionManager & Chatbot Snoozy:\n"
        "1. Đánh giá mục tiêu & gợi ý Ghost Overlay: GoalItemSuggestionManager duyệt levelSO.requiredCrops so với Inventory.Crops. Nếu còn thiếu, hệ thống quét theo ưu tiên [Seed -> Watering -> HarvestTool -> Fertilizer] qua CropItemRegistry, áp dụng First-Fit 4 góc xoay (0°, 90°, 180°, 270°) trên StoringSpace.Cells và tạo bóng mờ vàng bán trong suốt (Alpha = 0.6, GhostPulseAnimation, raycastTarget = false). Hệ thống phản ứng theo sự kiện OnItemsChanged, OnCropsChanged và chu kỳ 45 giây.\n"
        "2. Trọng số cửa hàng (ShopDecisionTree) & Gợi ý AIHelper: ShopManager nhân xác suất itemPool với hệ số từ ShopDecisionTree (ưu tiên 2.0x cho hạt giống hỗ trợ mục tiêu chưa hoàn thành, giảm trọng số nếu vượt tiền hoặc đã sở hữu nhiều bản sao). AIHelper chấm điểm từng vật phẩm cửa hàng dựa trên mức thiếu hụt mục tiêu, tài nguyên cây đang cần, số ô đất trống và tỷ lệ thời gian còn lại.\n"
        "3. Trợ lý Chatbot Snoozy (AIChatBox): Tiếp nhận câu hỏi từ người chơi (hoặc lệnh trực tiếp bắt đầu bằng 'cli '), gửi prompt kèm danh sách công cụ Cmd cho LLMAgent. Trong vòng lặp tối đa 3 lượt (MaxToolCallsPerMessage = 3), LLM có thể gọi các hàm tra cứu như get_levels, get_level_info, get_plant_catalog, get_plant_info, get_crop_catalog, get_shop_info, get_game_state (và các lệnh debug được bảo vệ bởi developerAccessCode) dưới dạng JSON {\"tool\":..., \"arguments\":...}, sau đó tổng hợp thành câu trả lời 1–2 câu tiếng Anh thân thiện cho người chơi.\n\n"
        "Định hướng mở rộng Dynamic Difficulty Adjustment (DDA):\n"
        "Cơ chế DDA tự động điều chỉnh timeBudget hoặc trọng số itemPool theo lịch sử người chơi vẫn là định hướng phát triển tiếp theo, chưa tích hợp vào vòng lặp runtime hiện tại.",
    )

    # =========================================================================
    # 7. CHAPTER 4: IMPLEMENTATION & TESTING UPDATES
    # =========================================================================
    set_paragraph_text(
        P[713],
        "Phân hệ nông trại được hiện thực bằng lớp FarmMono quản lý danh sách FarmSlot. Trong phiên bản V8, mỗi FarmSlot loại bỏ các thuộc tính đất cũ (soilQuality, soilMoisture) và sử dụng trường level (0: ô bị khóa không thể trồng, 1: mở khóa với hiệu suất 1.0x, 2–5: nâng cấp tăng buff hiệu suất qua GetEfficiencyMultiplier() từ 1.25x đến 2.0x). Các hành vi tác động lên nông trại được đóng gói bằng Factory Pattern qua lớp trừu tượng ItemUse:",
    )
    set_paragraph_text(
        P[716],
        "HarvestUse: Lấy hệ số buff của ô đất qua ctx.TargetSlot.GetEfficiencyMultiplier() nhân với effective của công cụ để truyền vào Plant.Harvest(efficiency) trên cây đã chín hoàn toàn, tự động tính toán sản lượng và chất lượng sao, đưa nông sản vào kho đồ và giải phóng ô đất.",
    )
    set_paragraph_text(P[719], "Phân hệ Cửa hàng, Nâng cấp Ô đất và Nạp Coin (Shop, Slot Upgrade & Coin Shop)")
    set_paragraph_text(
        P[720],
        "Cửa hàng trong màn chơi được điều phối bởi ShopManager (kết hợp ShopDecisionTree) dựa trên cấu hình itemPool trong LevelSO. Người chơi sử dụng tiền trong màn (Inventory.money) để mua vật phẩm hoặc làm mới (Reroll) cửa hàng.\n"
        "Trên màn hình chính, giao diện UI_SlotUpgradePanel (gắn với SlotUpgradeViewSO, MaxLevel = 5, CostPerLevel = 5) cho phép người chơi chi trả Coin (chi phí (level + 1) × 5 Coin) để mở khóa ô đất từ level 0 lên level 1 hoặc nâng cấp lên level 2–5 nhằm nhận buff hiệu suất thu hoạch.\n"
        "Để bổ sung Coin, người chơi nhấn nút nạp xu trên UIMetricsPanel để mở CoinShopUI (do MockPaymentManager điều phối). Người chơi chọn 1 trong 4 gói CoinPackageData (Small 100 Coins, Medium 500 Coins, Large 1.200 Coins, Mega 3.000 Coins), hệ thống tạo giao dịch Pending và mở MockBankTransferUI. Khi xác nhận thành công, UserManager.TryAddCoinsAndSave() cộng Coin và lưu dữ liệu (tự động rollback nếu ghi đĩa thất bại); ngoài ra CoinRewardManager hỗ trợ nhận thưởng đăng ký mới (50 Coins), hoàn thành màn (10 Coins) và Top 50 Leaderboard qua PlayFab CloudScript ('CN').",
    )

    # Add 4.2.7 Chatbot Snoozy right after P722 (End of 4.2.6)
    p_chat_title = insert_p_after(
        P[722]._element,
        doc,
        "4.2.7. Phân hệ Trợ lý Chatbot AI (AIChatBox - Snoozy)",
        style="Heading 3",
    )
    insert_p_after(
        p_chat_title._element,
        doc,
        "Phân hệ Chatbot được hiện thực trong lớp AIChatBox.cs và liên kết với giao diện UI Toolkit thông qua UIShopPanel.OnBound(). Khi người chơi gửi câu hỏi, AIChatBox đóng gói prompt cùng lược đồ các công cụ nội bộ (Cmd) và gửi tới LLMAgent của thư viện LLMUnity chạy cục bộ trên thiết bị. Mô hình hỗ trợ tối đa 3 lượt gọi công cụ (MaxToolCallsPerMessage = 3) để truy vấn chính xác dữ liệu tĩnh và động gồm: get_levels, get_level_info, get_plant_catalog, get_plant_info, get_crop_catalog, get_shop_info và get_game_state. Ngoài ra, hộp chat còn hỗ trợ thực thi lệnh trực tiếp bằng tiền tố 'cli ' và chế độ Debug Mode được bảo vệ bằng mã truy cập (developerAccessCode) cho các lệnh kiểm thử như dev_add_coin hoặc dev_complete_all_levels.",
    )

    # Update Table 12 (Testing Table 4.1 -> T01..T13)
    set_paragraph_text(P[727], "Bảng 4.1. Bảng kịch bản kiểm thử chức năng thực tế (T01 - T13):", bold=True)
    t12 = T[12]
    new_tests = [
        (
            "T11",
            "Nhấn vào ô đất level = 0 để mở khóa lên 1, sau đó nâng cấp lên level > 1 qua UI_SlotUpgradePanel",
            "Level 0 bị khóa không thể gieo trồng; nâng lên level 1 mở khóa (1.0x); level 2..5 trừ (level+1)*5 Coin và tăng hệ số buff hiệu suất thu hoạch",
            "Farm.GetEmptySlot() bỏ qua level=0; Slot nâng cấp đúng chi phí, GetEfficiencyMultiplier() tăng +25%/cấp và lưu UserData",
            "Đạt (Pass)",
        ),
        (
            "T12",
            "Mở CoinShopUI từ UIMetricsPanel, chọn gói Coin và xác nhận/hủy trên MockBankTransferUI",
            "Xác nhận thành công cộng đúng CoinPackageData.coinAmount và phát OnCoinsChanged; Hủy giữ nguyên số dư",
            "Số dư Coin cập nhật tức thời trên HUD, giao dịch ghi nhận đúng trạng thái Success/Cancelled vào lịch sử JSON",
            "Đạt (Pass)",
        ),
        (
            "T13",
            "Đặt câu hỏi về màn chơi/cây trồng hoặc nhập lệnh 'cli get_levels' trên AIChatBox (Snoozy)",
            "LLMAgent gọi đúng Cmd tool tra cứu dữ liệu thực tế và trả lời ngắn gọn; lệnh cli trả kết quả trực tiếp",
            "Snoozy trả lời đúng thông số LevelSO/Plant/Shop/GameState mà không hiển thị JSON thô",
            "Đạt (Pass)",
        ),
    ]
    for tid, scen, exp, act, st in new_tests:
        row = t12.add_row()
        for ci, val in enumerate([tid, scen, exp, act, st]):
            al = WD_ALIGN_PARAGRAPH.CENTER if ci in (0, 4) else WD_ALIGN_PARAGRAPH.LEFT
            set_cell_text(row.cells[ci], val, bold=(ci == 4), align=al)

    # =========================================================================
    # 8. CHAPTER 5 & APPENDIX CLEANUP
    # =========================================================================
    set_paragraph_text(
        P[745],
        "Mở rộng và tối ưu hóa hệ thống Chatbot Snoozy & LLMComunicator (đã tích hợp LLMUnity): nghiên cứu tinh chỉnh hoặc lượng tử hóa các mô hình GGUF nhỏ gọn hơn nhằm giảm thời gian phản hồi trên thiết bị di động cấu hình trung bình, đồng thời bổ sung khả năng ghi nhớ ngữ cảnh hội thoại nhiều lượt.",
    )
    set_paragraph_text(
        P[746],
        "Mở rộng nội dung gameplay và thương mại: bổ sung thêm nhiều chủng loại cây trồng, công cụ thu hoạch diện rộng, mở rộng các cấp độ nâng cấp ô đất (FarmSlot level) với chỉ số buff đa dạng, và tích hợp cổng thanh toán trực tuyến thực tế (như Google Play Billing) thay thế cho luồng thử nghiệm MockPaymentManager.",
    )

    # Appendix T13 & T14: remove Gold, Gem
    t13 = T[13]
    set_cell_text(t13.cell(18, 1), "UI Shop (mua/reroll) & HUD (Coin, Money, Goal tracker)")
    set_cell_text(t13.cell(18, 5), "Giao diện Shop (mua/reroll) & HUD (Coin, Money, Goal tracker)")
    t14 = T[14]
    for r in t14.rows:
        for c in r.cells:
            if "Gold, Gem" in c.text:
                set_cell_text(c, c.text.replace("Gold, Gem", "Coin, Money"))

    # Update cached TOC text in B020 so previews match V8 even before Word field refresh
    toc_sdt = body[20]
    toc_replacements = {
        "UC11: Buy Cosmetics": "UC11: Upgrade Slot / UC12: Buy Coin / UC13: Chatbot",
        "Nhóm lớp trang phục": "Nhóm lớp tiến trình và hồ sơ người chơi",
        "Lớp CosmeticData": "Lớp Level & PlayerProfile",
    }
    for t_el in toc_sdt.xpath(".//*[local-name()='t']"):
        if t_el.text:
            for old_s, new_s in toc_replacements.items():
                if old_s in t_el.text:
                    t_el.text = t_el.text.replace(old_s, new_s)

    # Mark TOC dirty so Word updates page numbers when opened
    settings = doc.settings.element
    if settings.find(qn("w:updateFields")) is None:
        uf = OxmlElement("w:updateFields")
        uf.set(qn("w:val"), "true")
        settings.append(uf)

    doc.save(OUT_DOCX)
    print("Successfully generated V8 Report DOCX:", OUT_DOCX)


if __name__ == "__main__":
    build_v8()
