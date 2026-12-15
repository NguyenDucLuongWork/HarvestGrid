import os
import re
from copy import deepcopy
import docx
from docx.shared import Inches, Pt
from docx.enum.text import WD_ALIGN_PARAGRAPH
from docx.oxml import OxmlElement
from docx.oxml.ns import qn

BASE_V9 = r"C:\_Luong\Studying\GameDev\HarvestGrid_Project\TaiLieu\v8\N138_v9_BAO_CAO_KLTN_2026_2027 (1).docx"
OUT_V9 = r"C:\_Luong\Studying\GameDev\HarvestGrid_Project\TaiLieu\v8\N138_v9_BAO_CAO_KLTN_2026_2027.docx"
DIAG_V8 = r"C:\_Luong\Studying\GameDev\HarvestGrid_Project\TaiLieu\v8\Diagrams_V8"

_BM_COUNTER = 9000


def next_bm_id():
    global _BM_COUNTER
    _BM_COUNTER += 1
    return str(_BM_COUNTER)


def clear_paragraph(p):
    for child in list(p._element):
        if not child.tag.endswith("}pPr"):
            p._element.remove(child)


def remove_numpr(p):
    pPr = p._element.find(qn("w:pPr"))
    if pPr is not None:
        numPr = pPr.find(qn("w:numPr"))
        if numPr is not None:
            pPr.remove(numPr)


def set_heading_numpr(p, ilvl, num_id="11"):
    pPr = p._element.get_or_add_pPr()
    old = pPr.find(qn("w:numPr"))
    if old is not None:
        pPr.remove(old)
    numPr = OxmlElement("w:numPr")
    il = OxmlElement("w:ilvl")
    il.set(qn("w:val"), str(ilvl))
    ni = OxmlElement("w:numId")
    ni.set(qn("w:val"), str(num_id))
    numPr.append(il)
    numPr.append(ni)
    pPr.append(numPr)


def set_list_item_style(p, align=WD_ALIGN_PARAGRAPH.LEFT, left_twips=0, first_line_twips=0, before=40, after=40, line=288):
    remove_numpr(p)
    p.alignment = align
    pPr = p._element.get_or_add_pPr()
    for tag in ("w:ind", "w:spacing"):
        old = pPr.find(qn(tag))
        if old is not None:
            pPr.remove(old)
    ind = OxmlElement("w:ind")
    ind.set(qn("w:left"), str(left_twips))
    ind.set(qn("w:firstLine"), str(first_line_twips))
    pPr.append(ind)
    spc = OxmlElement("w:spacing")
    spc.set(qn("w:before"), str(before))
    spc.set(qn("w:after"), str(after))
    spc.set(qn("w:line"), str(line))
    spc.set(qn("w:lineRule"), "auto")
    pPr.append(spc)


def set_p_text(p, text, bold=None, align=None):
    clear_paragraph(p)
    if text:
        run = p.add_run(text)
        if bold is not None:
            run.bold = bold
    if align is not None:
        p.alignment = align


def remove_element(el):
    parent = el.getparent()
    if parent is not None:
        parent.remove(el)


def set_cell_text_preserve_style(cell, text):
    for extra_p in list(cell.paragraphs)[1:]:
        remove_element(extra_p._element)
    p = cell.paragraphs[0]
    first_rPr = None
    for r in p.runs:
        rPr = r._element.find(qn("w:rPr"))
        if rPr is not None:
            first_rPr = deepcopy(rPr)
            break
    clear_paragraph(p)
    r = p.add_run(text)
    if first_rPr is not None:
        r._element.insert(0, first_rPr)


def normalize_table_typography(tbl, font_name="Times New Roman", font_size_pt=9.5, center_cols=None):
    """Ensure every cell in the table has consistent font family, size, header bolding, and alignment."""
    center_cols = set(center_cols or [])
    for ri, row in enumerate(tbl.rows):
        is_header = ri == 0
        for ci, cell in enumerate(row.cells):
            for p in cell.paragraphs:
                if is_header or ci in center_cols:
                    p.alignment = WD_ALIGN_PARAGRAPH.CENTER
                else:
                    p.alignment = WD_ALIGN_PARAGRAPH.LEFT
                for r in p.runs:
                    r.font.name = font_name
                    r.font.size = Pt(font_size_pt)
                    if is_header:
                        r.bold = True
                    elif r.bold is None:
                        r.bold = False
                    # Ensure East Asian / CS font also matches Times New Roman
                    rPr = r._element.get_or_add_rPr()
                    rFonts = rPr.find(qn("w:rFonts"))
                    if rFonts is None:
                        rFonts = OxmlElement("w:rFonts")
                        rPr.insert(0, rFonts)
                    for attr in ("w:ascii", "w:hAnsi", "w:cs", "w:eastAsia"):
                        rFonts.set(qn(attr), font_name)


def insert_p_after(anchor_el, doc, text="", style=None, bold=None, align=None):
    new_p = OxmlElement("w:p")
    anchor_el.addnext(new_p)
    para = docx.text.paragraph.Paragraph(new_p, doc._body)
    if style and style in doc.styles:
        para.style = style
    if text:
        r = para.add_run(text)
        if bold is not None:
            r.bold = bold
    if align is not None:
        para.alignment = align
    return para


def insert_p_before(anchor_el, doc, text="", style=None, bold=None, align=None):
    new_p = OxmlElement("w:p")
    anchor_el.addprevious(new_p)
    para = docx.text.paragraph.Paragraph(new_p, doc._body)
    if style and style in doc.styles:
        para.style = style
    if text:
        r = para.add_run(text)
        if bold is not None:
            r.bold = bold
    if align is not None:
        para.alignment = align
    return para


def insert_bullet_after(anchor_el, doc, lead_bold, body_text, level=0):
    """Insert a crisp bullet paragraph using native indentation (clean in Word/LibreOffice)."""
    p = insert_p_after(anchor_el, doc)
    remove_numpr(p)
    pPr = p._element.get_or_add_pPr()
    ind = OxmlElement("w:ind")
    left_twips = 540 if level == 0 else 900
    ind.set(qn("w:left"), str(left_twips))
    ind.set(qn("w:hanging"), "260")
    pPr.append(ind)
    spc = OxmlElement("w:spacing")
    spc.set(qn("w:before"), "40")
    spc.set(qn("w:after"), "60")
    spc.set(qn("w:line"), "288")
    spc.set(qn("w:lineRule"), "auto")
    pPr.append(spc)

    bullet_char = "•  " if level == 0 else "◦  "
    rb = p.add_run(bullet_char)
    rb.font.name = "Times New Roman"
    rb.font.size = Pt(13)
    if lead_bold:
        rl = p.add_run(lead_bold)
        rl.bold = True
        rl.font.name = "Times New Roman"
        rl.font.size = Pt(13)
    if body_text:
        rt = p.add_run(body_text)
        rt.font.name = "Times New Roman"
        rt.font.size = Pt(13)
    return p


def insert_img_after(anchor_el, doc, img_path, width=Inches(5.8)):
    para = insert_p_after(anchor_el, doc, align=WD_ALIGN_PARAGRAPH.CENTER)
    remove_numpr(para)
    if not os.path.exists(img_path):
        raise FileNotFoundError(f"Missing image: {img_path}")
    run = para.add_run()
    run.add_picture(img_path, width=width)
    return para


def add_bookmark_to_paragraph(p, bm_name):
    for b in p._element.xpath(".//*[local-name()='bookmarkStart']"):
        if b.get(qn("w:name")) == bm_name:
            return
    bm_id = next_bm_id()
    bm_start = OxmlElement("w:bookmarkStart")
    bm_start.set(qn("w:id"), bm_id)
    bm_start.set(qn("w:name"), bm_name)
    bm_end = OxmlElement("w:bookmarkEnd")
    bm_end.set(qn("w:id"), bm_id)

    pPr = p._element.find(qn("w:pPr"))
    if pPr is not None:
        pPr.addnext(bm_start)
    else:
        p._element.insert(0, bm_start)
    p._element.append(bm_end)


def make_hyperlink_el(anchor_name, text, sz_half_pts="24", color="0563C1", underline="single", bold=False, font_name="Times New Roman"):
    hl = OxmlElement("w:hyperlink")
    hl.set(qn("w:anchor"), anchor_name)
    r = OxmlElement("w:r")
    rPr = OxmlElement("w:rPr")
    if font_name:
        rf = OxmlElement("w:rFonts")
        for attr in ("w:ascii", "w:hAnsi", "w:cs", "w:eastAsia"):
            rf.set(qn(attr), font_name)
        rPr.append(rf)
    if bold:
        rPr.append(OxmlElement("w:b"))
    c_el = OxmlElement("w:color")
    c_el.set(qn("w:val"), color)
    rPr.append(c_el)
    if sz_half_pts:
        sz = OxmlElement("w:sz")
        sz.set(qn("w:val"), sz_half_pts)
        szCs = OxmlElement("w:szCs")
        szCs.set(qn("w:val"), sz_half_pts)
        rPr.append(sz)
        rPr.append(szCs)
    if underline:
        u = OxmlElement("w:u")
        u.set(qn("w:val"), underline)
        rPr.append(u)
    t = OxmlElement("w:t")
    t.set(qn("xml:space"), "preserve")
    t.text = text
    r.append(rPr)
    r.append(t)
    hl.append(r)
    return hl


def link_citations_in_paragraph(p, ref_bookmarks):
    for child in list(p._element):
        if not child.tag.endswith("}r"):
            continue
        texts = child.xpath("./w:t")
        if not texts:
            continue
        full_txt = "".join(t.text or "" for t in texts)
        if not re.search(r"\[(\d+)\]", full_txt):
            continue

        orig_rPr = child.find(qn("w:rPr"))
        sz_val = "26"
        if orig_rPr is not None:
            sz_el = orig_rPr.find(qn("w:sz"))
            if sz_el is not None and sz_el.get(qn("w:val")):
                sz_val = sz_el.get(qn("w:val"))

        parts = re.split(r"(\[\d+\])", full_txt)
        new_nodes = []
        changed = False
        for part in parts:
            if not part:
                continue
            m = re.fullmatch(r"\[(\d+)\]", part)
            if m and int(m.group(1)) in ref_bookmarks:
                bm = ref_bookmarks[int(m.group(1))]
                new_nodes.append(make_hyperlink_el(bm, part, sz_half_pts=sz_val, color="000000", underline="single"))
                changed = True
            else:
                nr = OxmlElement("w:r")
                if orig_rPr is not None:
                    nr.append(deepcopy(orig_rPr))
                nt = OxmlElement("w:t")
                nt.set(qn("xml:space"), "preserve")
                nt.text = part
                nr.append(nt)
                new_nodes.append(nr)

        if changed:
            anchor = child
            for node in new_nodes:
                anchor.addnext(node)
                anchor = node
            p._element.remove(child)


def update_toc_entry_text_and_anchor(p_el, new_label, new_anchor=None):
    """Updates cached TOC paragraph text (preserving tab + page run/element at end if present)."""
    hl = p_el.find(qn("w:hyperlink"))
    if hl is None:
        return
    if new_anchor:
        hl.set(qn("w:anchor"), new_anchor)
    runs = hl.findall(qn("w:r"))
    if not runs:
        return
    # Word/Google Docs TOC hyperlinks may place <w:t>text</w:t><w:tab/><w:t>page</w:t>
    # inside a single <w:r> or across multiple <w:r> elements.
    tab_seen = False
    first_text_set = False
    for r in runs:
        for child in list(r):
            if child.tag == qn("w:tab"):
                tab_seen = True
                continue
            if not tab_seen and child.tag == qn("w:t"):
                if not first_text_set:
                    child.text = new_label
                    first_text_set = True
                else:
                    child.text = ""


def build_v9():
    print("Loading V9 base:", BASE_V9)
    doc = docx.Document(BASE_V9)
    P = list(doc.paragraphs)
    T = list(doc.tables)
    body = doc._body._body

    # 1. Cover version
    set_p_text(P[17], "TP. HỒ CHÍ MINH, NĂM HỌC 2026 - 2027 (PHIÊN BẢN V9)")

    # 2. Shorten 2.3.3 heading (was P[165] in base)
    set_p_text(P[165], "Ứng dụng UI Toolkit cho AI workflow")

    # =========================================================================
    # 3. TABLE CAPTIONS & UNIFORM TABLE TYPOGRAPHY (FIX 2.2, 2.3, 3.4 & ALL)
    # =========================================================================
    p_tbl11 = insert_p_before(T[0]._tbl, doc, "Bảng 1.1. Bảng tổng hợp các chức năng chính của hệ thống", bold=True)
    remove_numpr(p_tbl11)

    p_tbl21 = insert_p_before(T[1]._tbl, doc, "Bảng 2.1. So sánh chi tiết UI Toolkit và uGUI trong phát triển game Unity", bold=True)
    remove_numpr(p_tbl21)

    set_p_text(P[285], "Bảng 2.2. Các nhóm dữ liệu chính trong hệ thống", bold=True)
    set_p_text(P[287], "Bảng 2.3. Mô hình phân tầng dữ liệu (tĩnh - động)", bold=True)

    p_tbl31 = insert_p_before(T[4]._tbl, doc, "Bảng 3.1. Danh sách tác nhân (Actors) của hệ thống", bold=True)
    remove_numpr(p_tbl31)

    set_p_text(P[320], "Bảng 3.2. Danh sách các Use Case tổng quát của hệ thống", bold=True)
    set_p_text(P[321], "Bảng 3.3. Đối chiếu Use Case ↔ Subsystem / Manager ↔ UI Screen ↔ Dữ liệu liên quan:", bold=True)

    # Fix 3.4, 3.4.1, 3.4.2, 3.4.3 Heading styles and numbering!
    P[586].style = doc.styles["Heading 2"]
    set_heading_numpr(P[586], ilvl=1, num_id="11")
    set_p_text(P[586], "Thiết kế kiến trúc dữ liệu và mô hình ScriptableObject")

    P[588].style = doc.styles["Heading 3"]
    set_heading_numpr(P[588], ilvl=2, num_id="11")
    set_p_text(P[588], "Tổng quan Kiến trúc Dữ liệu")

    P[593].style = doc.styles["Heading 3"]
    set_heading_numpr(P[593], ilvl=2, num_id="11")
    set_p_text(P[593], "Dữ liệu tĩnh (Static Data - ScriptableObject)")

    # Remove duplicate P[598] / P[621] if any, ensure P[619] is clean Heading 3 (3.4.3)
    # In base V9: P[605] is Heading 3 "3.4.2. Dữ liệu tĩnh...", P[619] is Heading 3 "Dữ liệu động...", P[621] is empty Heading 3
    P[605].style = doc.styles["Heading 3"]
    set_heading_numpr(P[605], ilvl=2, num_id="11")
    set_p_text(P[605], "Dữ liệu tĩnh (Static Data - ScriptableObject)")
    # Clear duplicate P[593] if it was empty or redundant? Wait: in base V9:
    # P[598] = "Thiết kế kiến trúc dữ liệu..." -> Heading 2 (3.4)
    # P[600] = "3.4.1. Tổng quan Kiến trúc Dữ liệu" -> Heading 3 (3.4.1)
    # P[605] = "3.4.2. Dữ liệu tĩnh (Static Data - ScriptableObject)" -> Heading 3 (3.4.2)
    # P[619] = "Dữ liệu động (Dynamic Data - Runtime State)" -> Heading 3 (3.4.3)
    # P[621] = "" (empty Heading 3!) -> remove!
    # Wait: let's check P[586] vs P[598] in base V9!
    # In base V9 (from inspect_toc_headings):
    # P[586] = "Inventory & Grid System:..." (in 3.3.3), P[598] = "Thiết kế kiến trúc dữ liệu và mô hình ScriptableObject"!
    # Let's undo touching P[586]/[588]/[593] (which were in 3.3.3!) and fix P[598], P[600], P[605], P[619], P[621] instead!
    set_p_text(
        P[586],
        "Inventory & Grid System: Quản lý cấu trúc lưới kho đồ, vị trí, trạng thái và khả năng sắp xếp vật phẩm.",
    )
    P[586].style = doc.styles["normal"]
    set_heading_numpr(P[586], ilvl=0, num_id="8")
    set_p_text(P[588], "Sự kết hợp giữa các thành phần này hình thành vòng lặp gameplay, trong đó người chơi quản lý không gian kho đồ và lựa chọn vật phẩm, các vật phẩm kích hoạt hiệu ứng theo cơ chế tự động, từ đó tác động đến quá trình phát triển và thu hoạch cây trồng.")
    P[588].style = doc.styles["normal"]
    remove_numpr(P[588])
    set_p_text(P[593], "MockPaymentManager & CoinRewardManager: Quản lý luồng nạp Coin thử nghiệm (CoinShopUI, MockBankTransferUI) và đồng bộ thưởng Coin chính thức qua PlayFab CloudScript ('CN').")
    P[593].style = doc.styles["normal"]
    set_heading_numpr(P[593], ilvl=0, num_id="8")

    # Now set the REAL 3.4, 3.4.1, 3.4.2, 3.4.3 in base V9 (P[598], P[600], P[605], P[619], P[621])
    P[598].style = doc.styles["Heading 2"]
    set_heading_numpr(P[598], ilvl=1, num_id="11")
    set_p_text(P[598], "Thiết kế kiến trúc dữ liệu và mô hình ScriptableObject")

    P[600].style = doc.styles["Heading 3"]
    set_heading_numpr(P[600], ilvl=2, num_id="11")
    set_p_text(P[600], "Tổng quan Kiến trúc Dữ liệu")

    P[605].style = doc.styles["Heading 3"]
    set_heading_numpr(P[605], ilvl=2, num_id="11")
    set_p_text(P[605], "Dữ liệu tĩnh (Static Data - ScriptableObject)")

    set_p_text(P[608], "Bảng 3.4. Danh mục và đặc tả các ScriptableObject (Static Data) trong hệ thống:", bold=True)

    P[619].style = doc.styles["Heading 3"]
    set_heading_numpr(P[619], ilvl=2, num_id="11")
    set_p_text(P[619], "Dữ liệu động (Dynamic Data - Runtime State)")

    set_p_text(P[620], "Bảng 3.5. Danh mục và đặc tả các cấu trúc Dữ liệu động (Dynamic Data) trong hệ thống:", bold=True)
    remove_element(P[621]._element)  # remove empty Heading 3

    # Update Bảng 3.4 -> Bảng 3.6 in P[654]
    if "Bảng 3.4." in P[654].text:
        set_p_text(P[654], P[654].text.replace("Bảng 3.4.", "Bảng 3.6."))

    # Normalize font/size across all summary tables (especially Bảng 2.2, 2.3, 3.4!)
    for tbl_idx, c_cols in [
        (0, None),
        (1, None),
        (2, None),   # Bảng 2.2
        (3, None),   # Bảng 2.3
        (4, None),   # Bảng 3.1
        (5, {0}),    # Bảng 3.2
        (6, None),   # Bảng 3.3
        (12, None),  # Bảng 3.4
        (13, None),  # Bảng 3.5
        (14, None),  # Bảng 3.6
        (15, {0, 4}),# Bảng 4.1
    ]:
        normalize_table_typography(T[tbl_idx], font_name="Times New Roman", font_size_pt=9.5, center_cols=c_cols)

    # =========================================================================
    # 4. SPLIT SECTION 3.5 & 3.6 INTO SHORT BULLETS (NO LONG PROSE WALLS!)
    # =========================================================================
    # 3.5 Auto-Farming (P[650] in base V9? Let's locate P[647] Heading 2 'Thiết kế chi tiết Hệ thống Nông trại...')
    # In base V9: P[647] Heading 2, P[649] caption Hình 3-7, P[650] long text!
    set_p_text(
        P[650],
        "Hệ thống nông trại vận hành theo vòng lặp tự động có điều kiện (Hình 3-7) gồm 4 bước chính:",
    )
    anchor_35 = P[650]._element
    bullets_35 = [
        ("1. Khởi tạo gieo trồng: ", "Người chơi chọn Seed Item trong kho đồ để kích hoạt AddPlantUse.Apply() → FarmMono.AddPlant(), đưa Plant vào FarmSlot trống đang mở khóa (level > 0) và bắt đầu giai đoạn 1.", 0),
        ("2. Hấp thụ tài nguyên & chuyển giai đoạn: ", "Mỗi PlantStage yêu cầu bộ tài nguyên nextStageRequirement (Growth, Water, Light, Nutrients). Vật phẩm mang ProviceResourceUse gọi Plant.Absorb() để nạp tài nguyên; khi đủ định mức, cây tự chuyển sang giai đoạn tiếp theo và cập nhật Sprite.", 0),
        ("3. Thu hoạch & cộng buff cấp độ ô đất: ", "Khi cây chín (IsFullyGrown), công cụ HarvestUse gọi Plant.Harvest(efficiency) với hệ số tổng hợp effective × slot.GetEfficiencyMultiplier():", 0),
        ("Hệ số buff ô đất: ", "GetEfficiencyMultiplier() = 1.0 + (clamp(level, 1, 5) − 1) × 0.25 (tăng từ 1.0x ở Level 1 lên tối đa 2.0x ở Level 5).", 1),
        ("Sản lượng & phẩm cấp sao: ", "TotalYield = max(1, round(averageCropCount × efficiency)); BaseStar = clamp(floor(efficiency × 2), 1, 5). Nông sản thu được cộng vào Inventory.Crops và giải phóng ô đất.", 1),
        ("4. Mở khóa & nâng cấp ô đất (level 0–5): ", "Trên màn hình chính (UI_SlotUpgradePanel), ô ở level = 0 đang bị khóa; nâng lên level = 1 để mở khóa và tiếp tục nâng cấp từ level 2 đến 5 với chi phí (level + 1) × 5 Coin để tăng +25% hiệu suất thu hoạch mỗi cấp.", 0),
    ]
    for lead, body_txt, lvl in bullets_35:
        bp = insert_bullet_after(anchor_35, doc, lead, body_txt, level=lvl)
        anchor_35 = bp._element

    # 3.6 AI Systems (P[654] before Bảng 3.6, P[655] after Bảng 3.6)
    set_p_text(P[654], "Trong phiên bản V9, hệ thống AI cục bộ trên thiết bị được chia thành 3 phân hệ chính:")
    anchor_36_top = P[654]._element
    bullets_36_top = [
        ("GoalItemSuggestionManager: ", "Theo dõi mục tiêu màn chơi và trạng thái kho đồ để chiếu bóng mờ gợi ý vị trí đặt vật phẩm còn thiếu ngay trên lưới.", 0),
        ("AIHelper & ShopDecisionTree: ", "Phân tích trạng thái màn chơi bằng cây quyết định để điều chỉnh trọng số item pool trong Shop và gợi ý vật phẩm nên mua (kèm LLMComunicator viết lại câu nhắc).", 0),
        ("AIChatBox ('Snoozy'): ", "Chatbot chạy LLMAgent (LLMUnity) cục bộ, kết hợp gọi các tool Cmd (cơ chế MCP nội bộ) để tra cứu dữ liệu game theo thời gian thực.", 0),
    ]
    for lead, body_txt, lvl in bullets_36_top:
        bp = insert_bullet_after(anchor_36_top, doc, lead, body_txt, level=lvl)
        anchor_36_top = bp._element
    p_tbl36_cap = insert_p_after(anchor_36_top, doc, "Bảng 3.6. Các đặc trưng đầu vào (Input Features) của AI Goal Item Suggestion:", bold=True)
    remove_numpr(p_tbl36_cap)

    set_p_text(P[655], "Quy trình ra quyết định và xử lý của các phân hệ AI:")
    anchor_36_bot = P[655]._element
    bullets_36_bot = [
        ("Gợi ý bóng mờ (GoalItemSuggestionManager): ", "So sánh LevelSO.requiredCrops với Inventory.Crops; nếu thiếu, quét theo thứ tự ưu tiên [Seed → Watering → HarvestTool → Fertilizer], thử xoay 4 hướng (0°, 90°, 180°, 270°) theo First-Fit để đặt bóng mờ vàng (Alpha = 0.6) khi nhận sự kiện OnItemsChanged/OnCropsChanged hoặc mỗi 45 giây.", 0),
        ("Cân bằng cửa hàng (ShopDecisionTree & AIHelper): ", "Nhân xác suất xuất hiện trong Shop (ưu tiên 2.0x cho hạt giống phục vụ mục tiêu thiếu, giảm nếu vượt tiền hoặc trùng bản sao) và chấm điểm phương án mua/sắp xếp theo lượng tiền, ô trống và thời gian còn lại.", 0),
        ("Chatbot Snoozy & MCP Cmd (AIChatBox): ", "Nhận câu hỏi (hoặc lệnh bắt đầu bằng 'cli '), cho phép LLMAgent gọi tối đa 3 lượt tool JSON (get_levels, get_level_info, get_plant_catalog, get_plant_info, get_crop_catalog, get_shop_info, get_game_state) rồi tổng hợp câu trả lời ngắn 1–2 câu.", 0),
        ("Định hướng mở rộng (DDA): ", "Cơ chế tự động điều chỉnh timeBudget hoặc trọng số itemPool theo lịch sử thắng/thua vẫn thuộc định hướng phát triển tiếp theo, chưa đưa vào vòng lặp runtime.", 0),
    ]
    for lead, body_txt, lvl in bullets_36_bot:
        bp = insert_bullet_after(anchor_36_bot, doc, lead, body_txt, level=lvl)
        anchor_36_bot = bp._element

    # =========================================================================
    # 5. CHAPTER 4: CONCISE TITLES + NATURAL WRITING + IMAGES
    # =========================================================================
    h1_ch4 = P[704]
    intro_ch4 = P[694]
    remove_numpr(intro_ch4)
    set_p_text(
        intro_ch4,
        "Chương này trình bày lại quá trình nhóm cài đặt các chức năng chính của Harvest Grid trên Unity, cách nối các phần lại với nhau thành một bản chạy được trên Android, cùng với kết quả kiểm thử thực tế trên máy.",
    )
    remove_element(P[695]._element)

    P[693]._element.addnext(h1_ch4._element)
    h1_ch4._element.addnext(intro_ch4._element)

    set_p_text(P[696], "Môi trường và công cụ phát triển")
    set_p_text(P[697], "Trong quá trình làm game, nhóm sử dụng bộ công cụ chính sau:")
    set_p_text(P[698], "Game Engine: Unity 6 (6000.6.0f1), dùng pipeline 2D (URP) để chạy nhẹ trên điện thoại.")
    set_p_text(P[699], "Ngôn ngữ lập trình: C#, viết code trên Visual Studio 2022 và Visual Studio Code.")
    set_p_text(P[700], "Nền tảng chạy thử: Android (tối thiểu API Level 26, build theo chuẩn ARM64).")
    set_p_text(P[701], "Backend: Microsoft Azure PlayFab SDK cho phần đăng nhập, lưu cloud, tiền tệ 'CN' và bảng xếp hạng.")
    set_p_text(
        P[702],
        "Thư viện dùng thêm: LgTyLib (bộ module tự viết cho Singleton, lưu JSON qua [ContextData], chuyển scene và ConsoleCommand), DOTween cho hiệu ứng UI, và LLMUnity để chạy mô hình ngôn ngữ cục bộ.",
    )
    set_p_text(P[703], "Công cụ phụ trợ: Draw.io và Figma để vẽ sơ đồ kiến trúc, thiết kế màn hình và tinh chỉnh asset 2D.")

    set_p_text(P[705], "Hiện thực các phân hệ chức năng chính")

    # 4.2.1
    set_p_text(P[706], "Đăng nhập và Guest Mode")
    set_p_text(
        P[707],
        "Để người chơi có thể vào game nhanh kể cả khi không có mạng hoặc không muốn tạo tài khoản ngay, nhóm tách phần xác thực qua interface IAuthService với các nhánh xử lý rõ ràng:",
    )
    set_p_text(
        P[708],
        "PlayFabAuthService & GoogleAndroidAuthProvider: Hỗ trợ đăng nhập tài khoản PlayFab và liên kết đăng nhập Google trên Android. Đăng nhập xong, hệ thống giữ lại PlayFabId, Username và SessionTicket trong AuthSession rồi kéo bản save trên cloud về máy.",
    )
    set_p_text(
        P[709],
        "LocalAuthService (Guest Mode): Nếu chọn chơi không đăng nhập, game tự tạo token cục bộ và đọc file JSON lưu ngay trong máy. Mọi tiến trình vẫn giữ bình thường mà không cần Internet.",
    )
    p_img41 = insert_img_after(P[709]._element, doc, os.path.join(DIAG_V8, "ch4_fig_4_1.png"))
    p_cap41 = insert_p_after(p_img41._element, doc, "Hình 4-1: Giao diện đăng nhập tài khoản (PlayFab / Google) và chế độ Guest Mode", bold=True, align=WD_ALIGN_PARAGRAPH.CENTER)
    remove_numpr(p_cap41)

    # 4.2.2
    set_p_text(P[710], "Kho đồ dạng lưới (Inventory Grid)")
    set_p_text(
        P[711],
        "Túi đồ được quản lý bằng mảng 2 chiều StoringCellType[,] trong lớp StoringSpace. Mỗi vật phẩm có hình dạng riêng (Footprint) dưới dạng ma trận ô vuông. Khi người chơi kéo thả hoặc xoay 90° (Footprint.Rotate()), hệ thống kiểm tra từng ô mà vật phẩm đè lên: nếu tất cả đều nằm trong biên và còn trống (Available) thì mới cho đặt và đổi trạng thái sang Occupied, đồng thời ghi nhận tọa độ vào danh sách StoredObject của Inventory.",
    )
    p_img42 = insert_img_after(P[711]._element, doc, os.path.join(DIAG_V8, "ch4_fig_4_2.png"))
    p_cap42 = insert_p_after(p_img42._element, doc, "Hình 4-2: Giao diện sắp xếp vật phẩm trên lưới kho đồ (Inventory Grid)", bold=True, align=WD_ALIGN_PARAGRAPH.CENTER)
    remove_numpr(p_cap42)

    # 4.2.3
    set_p_text(P[712], "Nông trại tự động và nâng cấp ô đất")
    set_p_text(
        P[713],
        "Khu vực canh tác do FarmMono quản lý gồm danh sách các FarmSlot. Ở bản hiện tại, nhóm bỏ các chỉ số đất rườm rà cũ (độ ẩm, chất lượng đất) và thay bằng biến level đơn giản, dễ hiểu hơn: level = 0 là ô đang khóa chưa trồng được; level = 1 là ô đã mở khóa (hiệu suất 1.0x); từ level 2 đến 5 là ô đã nâng cấp, mỗi cấp cộng thêm +25% hiệu suất thu hoạch qua hàm GetEfficiencyMultiplier() (tối đa 2.0x ở cấp 5). Tác động từ vật phẩm trong túi lên cây được chia thành 3 nhóm rõ ràng:",
    )
    set_p_text(P[714], "AddPlantUse: Tìm ô đất trống đang mở khóa (level > 0) để gieo cây mới và đưa cây vào giai đoạn 1.")
    set_p_text(
        P[715],
        "ProviceResourceUse: Cung cấp nước, ánh sáng hoặc dinh dưỡng qua Plant.Absorb(). Khi đủ lượng tài nguyên cần thiết của giai đoạn hiện tại, cây tự lớn sang giai đoạn tiếp theo và đổi sprite.",
    )
    set_p_text(
        P[716],
        "HarvestUse: Khi cây chín hẳn, công cụ thu hoạch lấy hiệu quả gốc (effective) nhân với hệ số buff của ô đất (GetEfficiencyMultiplier()) rồi gọi Plant.Harvest() để tính số lượng nông sản và số sao, cất vào kho và dọn trống ô đất.",
    )
    p_img43 = insert_img_after(P[716]._element, doc, os.path.join(DIAG_V8, "ch4_fig_4_3.png"))
    p_cap43 = insert_p_after(p_img43._element, doc, "Hình 4-3: Giao diện nông trại tự động và nâng cấp cấp độ ô đất (UI_SlotUpgradePanel)", bold=True, align=WD_ALIGN_PARAGRAPH.CENTER)
    remove_numpr(p_cap43)

    # 4.2.4
    set_p_text(P[717], "In-game AI và sinh màn chơi")
    set_p_text(
        P[718],
        "Phần hỗ trợ trong game được nhóm chia thành 3 phần chạy hoàn toàn trên máy người chơi:\n"
        "• AI Decision Tree và hỗ trợ cửa hàng (ShopDecisionTree, AIHelper): Hệ thống phân tích các kịch bản hiện tại của tình trạng màn chơi (lượng tiền đang có, số ô đất trống, tài nguyên cây trồng đang cần, phần nông sản còn thiếu so với mục tiêu và thời gian còn lại), từ đó đánh giá từng phương án khả thi, điều chỉnh trọng số item pool trong Shop và đưa ra gợi ý phù hợp cho người chơi (kèm LLMComunicator viết lại câu gợi ý cho tự nhiên).\n"
        "• Gợi ý vị trí và tự động sắp xếp kho (GoalItemSuggestionManager, InventorySortService): GoalItemSuggestionManager theo dõi mục tiêu màn để chiếu bóng mờ vàng nhấp nháy tại vị trí trống hợp lệ cho vật phẩm còn thiếu; còn InventorySortService dùng thuật toán tham lam theo diện tích giảm dần để xếp gọn túi đồ.\n"
        "• Công cụ tự động sinh màn chơi (LevelEditorWindow): Trong Unity Editor (Tools > Level Editor), nhóm xây dựng tab Procedural Generator cho phép chọn độ khó, số ô đất (1–25), kiểu chướng ngại vật của túi đồ (CornersCut, CenterIsland, Checkerboard...) để tự sinh hàng loạt màn chơi (LevelSO) hợp lệ kèm bộ vật phẩm đủ 3 nhóm công dụng.",
    )
    p_img44 = insert_img_after(P[718]._element, doc, os.path.join(DIAG_V8, "ch4_fig_4_4.png"))
    p_cap44 = insert_p_after(p_img44._element, doc, "Hình 4-4: Gợi ý AI trong game (GoalItemSuggestionManager) và công cụ tự động sinh màn chơi (LevelEditorWindow)", bold=True, align=WD_ALIGN_PARAGRAPH.CENTER)
    remove_numpr(p_cap44)

    # 4.2.5
    set_p_text(P[719], "Cửa hàng, nâng cấp ô đất và nạp Coin")
    set_p_text(
        P[720],
        "Trong lúc chơi, ShopManager dùng tiền màn chơi (Inventory.money) để người chơi mua vật phẩm hoặc reroll shop mới. Ngoài màn hình chính, khi bấm vào một ô đất, UI_SlotUpgradePanel mở lên cho phép dùng Coin để mở khóa (từ level 0 lên 1) hoặc nâng cấp ô đất (lên tối đa level 5) với giá tăng theo cấp: (level + 1) × 5 Coin.\n"
        "Nếu thiếu Coin, người chơi bấm vào thanh số dư trên UIMetricsPanel để mở CoinShopUI. Nhóm cài đặt luồng thanh toán giả lập (MockPaymentManager + MockBankTransferUI) với 4 gói Coin để test đầy đủ trạng thái Pending, Success, Cancelled và Failed. Khi xác nhận thành công, UserManager.TryAddCoinsAndSave() cộng Coin và lưu file (tự rollback nếu lỗi). Ngoài ra, CoinRewardManager gọi PlayFab CloudScript để tặng thưởng 50 Coin khi tạo tài khoản mới, 10 Coin khi qua màn và thưởng Top 50 bảng xếp hạng.",
    )
    p_img45 = insert_img_after(P[720]._element, doc, os.path.join(DIAG_V8, "ch4_fig_4_5.png"))
    p_cap45 = insert_p_after(p_img45._element, doc, "Hình 4-5: Giao diện cửa hàng vật phẩm (ShopPanel) và luồng nạp Coin (CoinShopUI / MockBankTransferUI)", bold=True, align=WD_ALIGN_PARAGRAPH.CENTER)
    remove_numpr(p_cap45)

    # 4.2.6
    set_p_text(P[721], "Lưu dữ liệu và đồng bộ PlayFab")
    set_p_text(
        P[722],
        "Thay vì viết tay hàm parse JSON cho từng lớp, nhóm gắn attribute [ContextData] lên các trường cần lưu trong Farm, FarmSlot, Plant, Inventory và Crop. DataPersistenceManager dùng Reflection tự gom các trường này xuất thành file JSON trong Application.persistentDataPath. Khi người chơi có mạng và đã đăng nhập PlayFab, dữ liệu được đẩy lên và tải về đồng bộ qua UpdateUserData và GetUserData.",
    )
    p_img46 = insert_img_after(P[722]._element, doc, os.path.join(DIAG_V8, "ch4_fig_4_6.png"))
    p_cap46 = insert_p_after(p_img46._element, doc, "Hình 4-6: Lưu trữ dữ liệu cục bộ JSON và đồng bộ đám mây PlayFab", bold=True, align=WD_ALIGN_PARAGRAPH.CENTER)
    remove_numpr(p_cap46)

    # 4.2.7
    P[723].style = doc.styles["Heading 3"]
    set_heading_numpr(P[723], ilvl=2, num_id="11")
    set_p_text(P[723], "Chatbot Snoozy, CLI và Hướng dẫn tân thủ")
    set_p_text(
        P[724],
        "Để người chơi mới dễ làm quen và tự tra cứu thông tin khi chơi, nhóm bổ sung thêm 3 thành phần:\n"
        "• Chatbot Snoozy tích hợp MCP nội bộ (AIChatBox): Giao diện chat gắn trong UIShopPanel, dùng LLMAgent của LLMUnity chạy trực tiếp trên máy. Để chatbot không trả lời bịa đặt, nhóm khai báo các hàm gắn attribute [Command] (cơ chế tương tự MCP tool) trong Cmd gồm: get_levels, get_level_info, get_plant_catalog, get_plant_info, get_crop_catalog, get_shop_info và get_game_state. Khi người chơi hỏi, mô hình trả về JSON chọn tool cần gọi (tối đa 3 lượt/câu hỏi), lấy dữ liệu thật từ game rồi mới tổng hợp thành câu trả lời ngắn.\n"
        "• CLI và Debug Mode: Ngay trong khung chat, nếu gõ tiền tố 'cli ' (như 'cli help', 'cli get_levels'), hệ thống chạy thẳng lệnh qua ConsoleCommand (Cmd.Run) mà không cần đợi LLM. Khi nhập đúng mã dev (cli debug_mode <mã>), người chơi/tester mở thêm các lệnh debug như dev_add_coin hoặc dev_complete_all_levels để kiểm thử nhanh.\n"
        "• Hướng dẫn người chơi mới (UITutorialPanel): Tự động bật khi tài khoản có cờ beginner = true. Panel này quét các phần tử UI Toolkit đang hiển thị, khoanh vùng highlight nhấp nháy từng nút (chọn màn, mở túi, xem thông tin vật phẩm, mua đồ...) và tự chuyển trang khi người chơi bấm đúng thao tác.",
    )
    p_img47 = insert_img_after(P[724]._element, doc, os.path.join(DIAG_V8, "ch4_fig_4_7.png"))
    p_cap47 = insert_p_after(p_img47._element, doc, "Hình 4-7: Giao diện Chatbot Snoozy (AIChatBox), lệnh CLI/Debug và hướng dẫn tân thủ (UITutorialPanel)", bold=True, align=WD_ALIGN_PARAGRAPH.CENTER)
    remove_numpr(p_cap47)

    # 4.3 Testing
    set_p_text(P[725], "Kiểm thử hệ thống và đánh giá kết quả")
    set_p_text(P[726], "Nhóm chạy test trực tiếp trong Unity Editor và build file cài đặt lên 2 máy Android thật để kiểm tra:")
    set_p_text(P[727], "Thiết bị 1: Xiaomi Redmi Note 14 (MediaTek Helio G99-Ultra, RAM 6GB/8GB, Android 14).")
    set_p_text(P[728], "Thiết bị 2: Google Pixel 6 (Google Tensor G1, RAM 8GB, Android 14).")
    set_p_text(P[729], "Bảng 4.1. Các kịch bản kiểm thử chức năng chính trên thiết bị (T01 - T13):", bold=True)

    t15 = T[15]
    if len(t15.rows) > 14 and all(not c.text.strip() for c in t15.rows[-1].cells):
        remove_element(t15.rows[-1]._tr)

    p_test_note = insert_p_after(
        t15._tbl,
        doc,
        "Nhìn chung, các luồng gameplay chính (kéo thả kho đồ, trồng và thu hoạch cây, nâng cấp ô đất, mua Coin giả lập, lưu file JSON/PlayFab và hướng dẫn tân thủ) chạy ổn định ở mức 60 FPS trên cả hai máy thử nghiệm, không gặp lỗi crash hay mất dữ liệu khi mất mạng. Riêng phần Chatbot Snoozy chạy LLM trực tiếp trên điện thoại cho kết quả truy vấn đúng dữ liệu nhờ MCP tool, nhưng tốc độ phản hồi còn chậm tùy theo cấu hình máy.",
    )
    remove_numpr(p_test_note)

    # =========================================================================
    # 6. CHAPTER 5: KẾT LUẬN & HƯỚNG PHÁT TRIỂN
    # =========================================================================
    set_p_text(P[732], "Kết quả đạt được")
    set_p_text(
        P[733],
        "Đối chiếu với mục tiêu và chuẩn đầu ra lúc đăng ký đề tài, nhóm đã hoàn thành phần lớn các hạng mục chính của Harvest Grid và phát triển thêm một số công cụ hỗ trợ thực tế:",
    )
    set_p_text(
        P[734],
        "Game Android hoàn chỉnh & tài liệu đầy đủ: Xây dựng được bản game 2D chạy trên Android (Unity 6, C#) kết hợp xếp kho đồ nhiều kích thước, drafting vật phẩm và nông trại tự động theo thời gian; kèm bộ tài liệu SRS, OOAD, Test Case và báo cáo khóa luận hoàn chỉnh.",
    )
    set_p_text(
        P[735],
        "Hệ thống tự động sinh màn chơi (Procedural Generation): Cài đặt công cụ LevelEditorWindow tự động sinh cấu hình màn chơi hợp lệ (từ 20 màn chơi trở lên với nhiệm vụ, phần thưởng, lưới kho đồ và bộ vật phẩm đủ 3 công dụng).",
    )
    set_p_text(
        P[736],
        "AI Decision Tree, In-game AI, MCP, CLI và Chatbot: Xây dựng AI Decision Tree phân tích các kịch bản hiện tại của tình trạng màn chơi để đánh giá khả năng, hỗ trợ người chơi và điều chỉnh trọng số item pool trong Shop (ShopDecisionTree, AIHelper), kết hợp gợi ý bóng mờ (GoalItemSuggestionManager) và tự xếp túi đồ (InventorySortService). Ngoài phạm vi ban đầu, nhóm làm thêm Chatbot Snoozy chạy LLMUnity nối với các tool MCP nội bộ (Cmd), cùng bộ lệnh CLI / Debug Mode và hướng dẫn tân thủ (UITutorialPanel).",
    )
    set_p_text(
        P[737],
        "Đăng nhập Google, PlayFab Cloud Save & thương mại hóa: Tích hợp đăng nhập Google / PlayFab (kèm Guest Mode offline), đồng bộ Cloud Save và bảng xếp hạng qua PlayFab, luồng nạp Coin thử nghiệm và cấu hình quảng cáo Google Mobile Ads (Rewarded / Interstitial) theo định hướng phát hành trên Google Play. Riêng phần Firebase Remote Config khi đăng ký ban đầu đã được nhóm chủ động lược bỏ vì toàn bộ cấu hình màn chơi và vật phẩm đã quản lý gọn bằng ScriptableObject và PlayFab, nên thêm Firebase là không thực sự cần thiết.",
    )

    set_p_text(P[738], "Hạn chế của đồ án")
    set_p_text(P[739], "Bên cạnh những kết quả đạt được, sản phẩm vẫn còn một số điểm hạn chế:")
    set_p_text(
        P[740],
        "AI (LLM Chatbot) phản hồi còn chậm trên thiết bị di động: Do mô hình ngôn ngữ chạy trực tiếp trên điện thoại có giới hạn về CPU và RAM, mỗi câu hỏi cần gọi tool và sinh câu trả lời vẫn mất thời gian chờ đáng kể trên các máy tầm trung.",
    )
    set_p_text(
        P[741],
        "Chưa hoàn thiện kiểm thử người dùng quy mô lớn và DDA động toàn diện: Các kịch bản cân bằng mới được nhóm tự kiểm thử trên 2 thiết bị Android, chưa có đợt khảo sát diện rộng trên nhiều người chơi thật.",
    )
    set_p_text(
        P[742],
        "Cổng thanh toán thực tế chưa nối trực tiếp: Hệ thống nạp Coin hiện dừng ở bản giả lập (MockPaymentManager) để phục vụ kiểm thử đồ án trước khi chuyển sang Google Play Billing chính thức.",
    )

    set_p_text(P[743], "Hướng phát triển")
    set_p_text(P[744], "Trong giai đoạn tiếp theo khi chuẩn bị đưa game lên CH Play, nhóm hướng tới:")
    set_p_text(
        P[745],
        "Tối ưu tốc độ phản hồi AI trên mobile: Dùng các mô hình GGUF nhẹ hơn, rút gọn prompt và cache các câu hỏi thường gặp để Chatbot Snoozy trả lời nhanh hơn trên điện thoại.",
    )
    set_p_text(
        P[746],
        "Hoàn thiện DDA thời gian thực và mở rộng nội dung: Tự động tinh chỉnh thông số màn chơi theo lịch sử thắng/thua của người chơi, bổ sung thêm nhiều loại cây trồng và vật phẩm mới.",
    )
    set_p_text(
        P[747],
        "Đóng gói phát hành CH Play: Thay thế MockPaymentManager bằng Google Play Billing thật, hoàn tất bật quảng cáo Rewarded/Interstitial thực tế và chạy Closed Testing trên Google Play Console.",
    )
    set_p_text(P[748], "")

    # =========================================================================
    # 7. PHỤ LỤC A, B, C
    # =========================================================================
    t16 = T[16]
    r15 = t16.rows[15]
    set_cell_text_preserve_style(r15.cells[1], "UI Login và Guest Mode")
    set_cell_text_preserve_style(r15.cells[4], "Nguyễn Đức Lương")
    set_cell_text_preserve_style(r15.cells[5], "Màn hình Login, Register và chế độ Guest Mode")

    new_wbs_tasks = [
        ("Hướng dẫn người chơi mới", "Tuần 9", "Tuần 10", "Nguyễn Đức Lương", "Module hướng dẫn tân thủ (UITutorialPanel)"),
        ("AI Chatbot & MCP hỗ trợ người chơi tìm hiểu game", "Tuần 9", "Tuần 10", "Nguyễn Đức Lương", "Chatbot Snoozy (AIChatBox) & công cụ MCP Cmd truy vấn dữ liệu"),
        ("CLI và Debug Mode", "Tuần 9", "Tuần 10", "Nguyễn Đức Lương", "Hệ thống lệnh ConsoleCommand (Cmd), tiền tố cli và Debug Mode"),
    ]
    anchor_tr = t16.rows[14]._tr
    for name, w_start, w_end, owner, deliverable in new_wbs_tasks:
        new_tr = deepcopy(t16.rows[14]._tr)
        anchor_tr.addnext(new_tr)
        anchor_tr = new_tr
        new_row = docx.table._Row(new_tr, t16)
        set_cell_text_preserve_style(new_row.cells[1], name)
        set_cell_text_preserve_style(new_row.cells[2], w_start)
        set_cell_text_preserve_style(new_row.cells[3], w_end)
        set_cell_text_preserve_style(new_row.cells[4], owner)
        set_cell_text_preserve_style(new_row.cells[5], deliverable)

    for row in list(t16.rows)[1:]:
        if not row.cells[1].text.strip() and not row.cells[5].text.strip():
            remove_element(row._tr)

    for idx, row in enumerate(t16.rows[1:], start=1):
        set_cell_text_preserve_style(row.cells[0], str(idx))

    t17 = T[17]
    for row in t17.rows[1:]:
        c2 = row.cells[2]
        txt = c2.text
        updated = txt
        if "UI Login/Register" in updated:
            updated = updated.replace("UI Login/Register & World Map", "UI Login và Guest Mode")
            updated = updated.replace("UI Login/Register", "UI Login và Guest Mode")
        if row.cells[0].text.strip() == "9" and "Hướng dẫn người chơi mới" not in updated:
            updated = (
                "2.7 Hướng dẫn người chơi mới (Tutorial)\n"
                "2.8 AI Chatbot & MCP hỗ trợ người chơi tìm hiểu game\n"
                "2.9 CLI và Debug Mode\n"
                "3.1 UI Login và Guest Mode\n"
                "3.2 UI Inventory (kéo-thả, xoay vật phẩm)\n"
                "3.3 UI Auto Farming Grid & hiệu ứng (VFX/SFX tưới, thu hoạch)"
            )
        if updated != txt:
            set_cell_text_preserve_style(c2, updated)

    set_p_text(
        P[776],
        "Phần này trình bày kế hoạch triển khai thực tế ở mức sơ bộ dành cho một nhóm sinh viên nhỏ với mục tiêu chính là hoàn thiện và đưa Harvest Grid lên Google Play (CH Play) để người dùng Android tải về chơi miễn phí và thu thập phản hồi thực tế.",
    )
    set_p_text(
        P[778],
        "Mục tiêu ban đầu của nhóm không phải xây dựng một studio lớn mà là tạo ra một game casual giải trí nhẹ nhàng trên Android, kết hợp xếp đồ trong túi với trồng trọt tự động. Qua khảo sát nhanh các game cùng hướng trên CH Play như Backpack Hero: Merge Weapon, Bag Fight hay Idle Farming Empire, phần lớn tập trung vào đánh quái hoặc chỉ nâng cấp nông trại thụ động. Harvest Grid chọn lối chơi thân thiện hơn, không áp lực chiến đấu, có thêm hướng dẫn tân thủ và trợ lý AI nhỏ để người chơi mới dễ làm quen ngay trên điện thoại.",
    )
    set_p_text(
        P[780],
        "Vì làm với quy mô sinh viên và tận dụng các nền tảng có gói miễn phí, chi phí chuẩn bị đưa game lên CH Play trong năm đầu khá thấp, chủ yếu gồm các khoản sau:\n"
        "• Phí đăng ký tài khoản nhà phát triển Google Play Console: 25 USD (đóng một lần duy nhất, khoảng 650.000 VNĐ).\n"
        "• Công cụ và máy chủ: Unity bản Personal và PlayFab gói miễn phí (đáp ứng tốt giai đoạn đầu khi lượng người chơi dưới 100.000 tài khoản).\n"
        "• Chi phí kiểm thử và truyền thông tự nhiên: Chủ yếu tự test trên thiết bị cá nhân của nhóm và nhờ bạn bè cài đặt trải nghiệm, gần như không tốn ngân sách chạy quảng cáo trả phí ở giai đoạn đầu.\n"
        "Về hướng duy trì lâu dài sau khi phát hành: game giữ mô hình tải miễn phí (Free-to-Play); khi tích hợp Google Play Billing và quảng cáo thưởng tùy chọn (Rewarded Ads), người chơi có thể xem quảng cáo ngắn hoặc mua các gói Coin nhỏ để mở khóa/nâng cấp ô đất nhanh hơn mà không bị ép buộc.",
    )
    set_p_text(
        P[782],
        "Quá trình đưa sản phẩm lên CH Play được chia thành 3 bước gọn nhẹ:\n"
        "1. Chuẩn bị bản build và trang cửa hàng: Đóng gói file .aab (ARM64) từ Unity, chuẩn bị icon game, 4–6 ảnh chụp màn hình gameplay, mô tả ngắn gọn và trang chính sách quyền riêng tư (Privacy Policy) cho dữ liệu tài khoản PlayFab/Guest.\n"
        "2. Thử nghiệm kín (Closed Testing): Phát hành bản test kín trên Google Play Console cho nhóm 12–20 người quen (bạn học, sinh viên cùng khoa) chơi thử trong khoảng 14 ngày theo đúng quy định của Google Play đối với tài khoản cá nhân mới, vừa để đủ điều kiện duyệt vừa bắt lỗi thực tế.\n"
        "3. Phát hành công khai (Production) và cập nhật nhỏ: Sau khi được duyệt lên CH Play, chia sẻ link tải trong các cộng đồng game indie/sinh viên, theo dõi mục báo cáo lỗi (Android Vitals) và đánh giá của người chơi để sửa lỗi, cân bằng lại các màn chơi và tối ưu tốc độ Chatbot trên máy yếu.",
    )
    set_p_text(
        P[784],
        "Trong giai đoạn đầu mới lên CH Play, nhóm chỉ theo dõi một vài chỉ số đơn giản nhưng thực tế để đánh giá game có ổn hay không:\n"
        "• Chỉ số kỹ thuật trên Google Play Console: Tỷ lệ crash/ANR dưới 1–2%, dung lượng cài đặt gọn để người dùng dễ tải bằng mạng di động, và tốc độ khung hình ổn định.\n"
        "• Chỉ số người chơi cơ bản: Tổng lượt cài đặt tự nhiên, tỷ lệ người chơi quay lại vào ngày hôm sau (D1 Retention) và ngày thứ 7 (D7 Retention), cùng tỷ lệ vượt qua 5 màn đầu tiên để biết độ khó có bị gắt quá hay không.",
    )

    # =========================================================================
    # 8. UNIFORM DANH MỤC HÌNH ẢNH & DANH MỤC BẢNG BIỂU (ALIGNED + LINKED)
    # =========================================================================
    fig_targets = [
        (P[315], "bm_fig_3_1", "Hình 3-1: Sơ đồ Use Case tổng thể của hệ thống Harvest Grid (Phiên bản V8)"),
        (P[412], "bm_fig_3_2", "Hình 3-2: Sơ đồ Class Diagram các thực thể dữ liệu (Phiên bản V8)"),
        (P[565], "bm_fig_3_3", "Hình 3-3: Sơ đồ Kiến trúc Hệ thống Tổng thể của Harvest Grid (Phiên bản V8)"),
        (P[571], "bm_fig_3_4", "Hình 3-4: Sơ đồ Ranh giới Triển khai Vật lý (Android Device ↔ PlayFab Cloud - V8)"),
        (P[603], "bm_fig_3_5", "Hình 3-5: Sơ đồ Tổng quan Kiến trúc Dữ liệu của Harvest Grid (Phiên bản V8)"),
        (P[607], "bm_fig_3_6", "Hình 3-6: Sơ đồ Mô hình ScriptableObject trong Harvest Grid (Phiên bản V8)"),
        (P[649], "bm_fig_3_7", "Hình 3-7: Sơ đồ Hoạt động Vòng lặp Auto-Farming và Buff Cấp độ Ô đất (V8)"),
        (P[653], "bm_fig_3_8", "Hình 3-8: Sơ đồ Hệ thống AI và Trợ lý Chatbot Cục bộ (AI & Chatbot Pipeline - V8)"),
        (p_cap41, "bm_fig_4_1", "Hình 4-1: Giao diện đăng nhập tài khoản (PlayFab / Google) và chế độ Guest Mode"),
        (p_cap42, "bm_fig_4_2", "Hình 4-2: Giao diện sắp xếp vật phẩm trên lưới kho đồ (Inventory Grid)"),
        (p_cap43, "bm_fig_4_3", "Hình 4-3: Giao diện nông trại tự động và nâng cấp cấp độ ô đất (UI_SlotUpgradePanel)"),
        (p_cap44, "bm_fig_4_4", "Hình 4-4: Gợi ý AI trong game (GoalItemSuggestionManager) và công cụ tự động sinh màn chơi (LevelEditorWindow)"),
        (p_cap45, "bm_fig_4_5", "Hình 4-5: Giao diện cửa hàng vật phẩm (ShopPanel) và luồng nạp Coin (CoinShopUI / MockBankTransferUI)"),
        (p_cap46, "bm_fig_4_6", "Hình 4-6: Lưu trữ dữ liệu cục bộ JSON và đồng bộ đám mây PlayFab"),
        (p_cap47, "bm_fig_4_7", "Hình 4-7: Giao diện Chatbot Snoozy (AIChatBox), lệnh CLI/Debug và hướng dẫn tân thủ (UITutorialPanel)"),
    ]
    for p_cap, bm_name, _ in fig_targets:
        add_bookmark_to_paragraph(p_cap, bm_name)

    clear_paragraph(P[22])
    set_list_item_style(P[22])
    P[22]._element.append(make_hyperlink_el(fig_targets[0][1], fig_targets[0][2], sz_half_pts="24", color="0563C1", underline="single"))
    anchor_fig = P[22]._element
    for _, bm_name, label in fig_targets[1:]:
        lp = insert_p_after(anchor_fig, doc)
        set_list_item_style(lp)
        lp._element.append(make_hyperlink_el(bm_name, label, sz_half_pts="24", color="0563C1", underline="single"))
        anchor_fig = lp._element

    tbl_targets = [
        (p_tbl11, "bm_tbl_1_1", "Bảng 1.1. Bảng tổng hợp các chức năng chính của hệ thống"),
        (p_tbl21, "bm_tbl_2_1", "Bảng 2.1. So sánh chi tiết UI Toolkit và uGUI trong phát triển game Unity"),
        (P[285], "bm_tbl_2_2", "Bảng 2.2. Các nhóm dữ liệu chính trong hệ thống"),
        (P[287], "bm_tbl_2_3", "Bảng 2.3. Mô hình phân tầng dữ liệu (tĩnh - động)"),
        (p_tbl31, "bm_tbl_3_1", "Bảng 3.1. Danh sách tác nhân (Actors) của hệ thống"),
        (P[320], "bm_tbl_3_2", "Bảng 3.2. Danh sách các Use Case tổng quát của hệ thống"),
        (P[321], "bm_tbl_3_3", "Bảng 3.3. Đối chiếu Use Case ↔ Subsystem / Manager ↔ UI Screen ↔ Dữ liệu"),
        (P[608], "bm_tbl_3_4", "Bảng 3.4. Danh mục và đặc tả các ScriptableObject (Static Data)"),
        (P[620], "bm_tbl_3_5", "Bảng 3.5. Danh mục và đặc tả các cấu trúc Dữ liệu động (Dynamic Data)"),
        (p_tbl36_cap, "bm_tbl_3_6", "Bảng 3.6. Các đặc trưng đầu vào (Input Features) của AI Goal Item Suggestion"),
        (P[729], "bm_tbl_4_1", "Bảng 4.1. Các kịch bản kiểm thử chức năng chính trên thiết bị (T01 - T13)"),
        (P[771], "bm_tbl_a_1", "Bảng A.1. Kế hoạch chi tiết 15 tuần thực hiện khóa luận tốt nghiệp (WBS)"),
        (P[774], "bm_tbl_b_1", "Bảng B.1. Nhật ký làm việc định kỳ với Giảng viên hướng dẫn"),
    ]
    for p_tbl_cap, bm_name, _ in tbl_targets:
        add_bookmark_to_paragraph(p_tbl_cap, bm_name)

    clear_paragraph(P[27])
    set_list_item_style(P[27])
    P[27]._element.append(make_hyperlink_el(tbl_targets[0][1], tbl_targets[0][2], sz_half_pts="24", color="0563C1", underline="single"))
    anchor_tbl = P[27]._element
    for _, bm_name, label in tbl_targets[1:]:
        lp = insert_p_after(anchor_tbl, doc)
        set_list_item_style(lp)
        lp._element.append(make_hyperlink_el(bm_name, label, sz_half_pts="24", color="0563C1", underline="single"))
        anchor_tbl = lp._element

    # =========================================================================
    # 9. REFERENCES [1]..[14]: UNIFORM ALIGNMENT (FIX 8, 9, 10) & HYPERLINKS
    # =========================================================================
    ref_pPr_template = deepcopy(P[754]._element.find(qn("w:pPr")))
    for p_idx in range(754, 768):
        p = P[p_idx]
        old_pPr = p._element.find(qn("w:pPr"))
        if old_pPr is not None:
            p._element.remove(old_pPr)
        p._element.insert(0, deepcopy(ref_pPr_template))
        for r in p.runs:
            r.font.name = "Times New Roman"
            r.font.size = Pt(13)
            rPr = r._element.get_or_add_rPr()
            rf = rPr.find(qn("w:rFonts"))
            if rf is None:
                rf = OxmlElement("w:rFonts")
                rPr.insert(0, rf)
            for attr in ("w:ascii", "w:hAnsi", "w:cs", "w:eastAsia"):
                rf.set(qn(attr), "Times New Roman")
        # Also ensure hyperlink runs inside references (like URLs) have same 13pt Times New Roman
        for r_el in p._element.xpath(".//w:hyperlink/w:r"):
            rPr = r_el.find(qn("w:rPr"))
            if rPr is None:
                rPr = OxmlElement("w:rPr")
                r_el.insert(0, rPr)
            sz = rPr.find(qn("w:sz"))
            if sz is None:
                sz = OxmlElement("w:sz")
                rPr.append(sz)
            sz.set(qn("w:val"), "26")
            szCs = rPr.find(qn("w:szCs"))
            if szCs is None:
                szCs = OxmlElement("w:szCs")
                rPr.append(szCs)
            szCs.set(qn("w:val"), "26")

    ref_bookmarks = {
        1: "bookmark=id.pmbczpex4b75",
        2: "bookmark=id.q7ll2efpr5a2",
        3: "bookmark=id.vy01pq551squ",
        4: "bookmark=id.cbzi1qzc688a",
        5: "bookmark=id.nqqswssnaxlw",
        6: "bookmark=id.lodi2002ejor",
        7: "bookmark=id.lodi2002dam",
        8: "bookmark=ref_8",
        9: "bookmark=ref_9",
        10: "bookmark=ref_10",
        11: "bookmark=ref_11",
        12: "bookmark=ref_12",
        13: "bookmark=ref_13",
        14: "bookmark=ref_14",
    }
    for ref_num, p_idx in zip(range(8, 15), range(761, 768)):
        add_bookmark_to_paragraph(P[p_idx], ref_bookmarks[ref_num])

    for p in doc.paragraphs:
        if re.match(r"^\[\d+\]\s", p.text.strip()):
            continue
        link_citations_in_paragraph(p, ref_bookmarks)

    # =========================================================================
    # 10. CACHED TOC CLEANUP (SPLIT UC11/12/13, SHORTEN 2.3.3, SYNC 3.4 & CH4)
    # =========================================================================
    # Add bookmarks for UC11, UC12, UC13, 3.4.2, and Ch4 headings
    uc_headings = {}
    for p in doc.paragraphs:
        t = p.text.strip()
        if t == "UC11: Upgrade Slot":
            add_bookmark_to_paragraph(p, "bm_uc11")
            uc_headings["uc11"] = "bm_uc11"
        elif t == "UC12: Buy Coin":
            add_bookmark_to_paragraph(p, "bm_uc12")
            uc_headings["uc12"] = "bm_uc12"
        elif t == "UC13: Chat With Chatbot":
            add_bookmark_to_paragraph(p, "bm_uc13")
            uc_headings["uc13"] = "bm_uc13"
    add_bookmark_to_paragraph(P[165], "bm_2_3_3")
    add_bookmark_to_paragraph(P[598], "bm_3_4")
    add_bookmark_to_paragraph(P[600], "bm_3_4_1")
    add_bookmark_to_paragraph(P[605], "bm_3_4_2")
    add_bookmark_to_paragraph(P[619], "bm_3_4_3")
    add_bookmark_to_paragraph(P[696], "bm_ch4_1")
    add_bookmark_to_paragraph(P[705], "bm_ch4_2")
    add_bookmark_to_paragraph(P[706], "bm_ch4_2_1")
    add_bookmark_to_paragraph(P[710], "bm_ch4_2_2")
    add_bookmark_to_paragraph(P[712], "bm_ch4_2_3")
    add_bookmark_to_paragraph(P[717], "bm_ch4_2_4")
    add_bookmark_to_paragraph(P[719], "bm_ch4_2_5")
    add_bookmark_to_paragraph(P[721], "bm_ch4_2_6")
    add_bookmark_to_paragraph(P[723], "bm_ch4_2_7")
    add_bookmark_to_paragraph(P[725], "bm_ch4_3")

    toc_sdt = body[20]
    toc_paras = toc_sdt.xpath(".//*[local-name()='p']")
    for p_el in list(toc_paras):
        txt = "".join(p_el.itertext())
        if "2.3.3 " in txt:
            update_toc_entry_text_and_anchor(p_el, "2.3.3 Ứng dụng UI Toolkit cho AI workflow", "bm_2_3_3")
        elif "3.2.1.2.11" in txt:
            # Split into 3 separate TOC entries: UC11, UC12, UC13
            p12 = deepcopy(p_el)
            p13 = deepcopy(p_el)
            update_toc_entry_text_and_anchor(p_el, "3.2.1.2.11 UC11: Upgrade Slot", uc_headings.get("uc11"))
            update_toc_entry_text_and_anchor(p12, "3.2.1.2.12 UC12: Buy Coin", uc_headings.get("uc12"))
            update_toc_entry_text_and_anchor(p13, "3.2.1.2.13 UC13: Chat With Chatbot", uc_headings.get("uc13"))
            p_el.addnext(p12)
            p12.addnext(p13)
        elif "3.4 Kiến trúc dữ liệu" in txt:
            update_toc_entry_text_and_anchor(p_el, "3.4 Thiết kế kiến trúc dữ liệu và mô hình ScriptableObject", "bm_3_4")
        elif "3.4.1 Dữ liệu tĩnh" in txt:
            update_toc_entry_text_and_anchor(p_el, "3.4.1 Tổng quan Kiến trúc Dữ liệu", "bm_3_4_1")
        elif "3.4.2 Dữ liệu động" in txt:
            p343 = deepcopy(p_el)
            update_toc_entry_text_and_anchor(p_el, "3.4.2 Dữ liệu tĩnh (Static Data - ScriptableObject)", "bm_3_4_2")
            update_toc_entry_text_and_anchor(p343, "3.4.3 Dữ liệu động (Dynamic Data - Runtime State)", "bm_3_4_3")
            p_el.addnext(p343)
        elif "3.4.2.1 " in txt:
            update_toc_entry_text_and_anchor(p_el, "3.4.3.1 Dữ liệu trực tuyến (Cloud Save Data) – PlayFab")
        elif "3.4.2.2 " in txt:
            update_toc_entry_text_and_anchor(p_el, "3.4.3.2 Dữ liệu cục bộ (Local Save Data) – Local JSON")
        elif "3.4.2.3 " in txt:
            update_toc_entry_text_and_anchor(p_el, "3.4.3.3 Vai trò của GameplaySceneData trong quá trình chuyển Scene")
        elif "3.8 Môi trường" in txt:
            remove_element(p_el)
        elif "4.1 Hiện thực" in txt:
            p42 = deepcopy(p_el)
            update_toc_entry_text_and_anchor(p_el, "4.1 Môi trường và công cụ phát triển", "bm_ch4_1")
            update_toc_entry_text_and_anchor(p42, "4.2 Hiện thực các phân hệ chức năng chính", "bm_ch4_2")
            p_el.addnext(p42)
        elif "4.1.1 " in txt:
            update_toc_entry_text_and_anchor(p_el, "4.2.1 Đăng nhập và Guest Mode", "bm_ch4_2_1")
        elif "4.1.2 " in txt:
            update_toc_entry_text_and_anchor(p_el, "4.2.2 Kho đồ dạng lưới (Inventory Grid)", "bm_ch4_2_2")
        elif "4.1.3 " in txt:
            update_toc_entry_text_and_anchor(p_el, "4.2.3 Nông trại tự động và nâng cấp ô đất", "bm_ch4_2_3")
        elif "4.1.4 " in txt:
            update_toc_entry_text_and_anchor(p_el, "4.2.4 In-game AI và sinh màn chơi", "bm_ch4_2_4")
        elif "4.1.5 " in txt:
            update_toc_entry_text_and_anchor(p_el, "4.2.5 Cửa hàng, nâng cấp ô đất và nạp Coin", "bm_ch4_2_5")
        elif "4.1.6 " in txt:
            p427 = deepcopy(p_el)
            update_toc_entry_text_and_anchor(p_el, "4.2.6 Lưu dữ liệu và đồng bộ PlayFab", "bm_ch4_2_6")
            update_toc_entry_text_and_anchor(p427, "4.2.7 Chatbot Snoozy, CLI và Hướng dẫn tân thủ", "bm_ch4_2_7")
            p_el.addnext(p427)
        elif "4.2 Kiểm thử" in txt:
            update_toc_entry_text_and_anchor(p_el, "4.3 Kiểm thử hệ thống và đánh giá kết quả", "bm_ch4_3")

    # Mark fields dirty so Word updates TOC page numbers on open
    settings = doc.settings.element
    if settings.find(qn("w:updateFields")) is None:
        uf = OxmlElement("w:updateFields")
        uf.set(qn("w:val"), "true")
        settings.append(uf)

    doc.save(OUT_V9)
    print("Successfully built V9 DOCX with all 10 fixes:", OUT_V9)


if __name__ == "__main__":
    build_v9()
