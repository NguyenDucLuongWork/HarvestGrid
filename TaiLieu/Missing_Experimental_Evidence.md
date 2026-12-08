# DANH SÁCH BẰNG CHỨNG THỰC NGHIỆM CÒN THIẾU (MISSING EXPERIMENTAL EVIDENCE)

> Tuân thủ nguyên tắc liêm chính khoa học: **Tuyệt đối không tự tạo kết quả thực nghiệm hoặc sao chép số liệu chưa có log đo đạc thực tế.** Tài liệu này liệt kê toàn bộ các bằng chứng thực nghiệm còn thiếu cần thu thập để hoàn tất bài báo trước khi nộp tạp chí/hội nghị.

---

## 1. Các tuyên bố chưa có bằng chứng đã bị gỡ khỏi bài báo nâng cấp

Trong bản nháp tiếng Anh (`Harvest_Grid_Research_Paper.docx.pdf`, Mục VI.B) trước đây có nêu hai số liệu nhưng **không tồn tại file log profiler hoặc dữ liệu đo đạc kiểm chứng trong kho lưu trữ**:
1. **Thời gian CPU trung bình `0.42 ms` (độ lệch chuẩn `0.08 ms`) trên Samsung Galaxy S21 và Google Pixel 6:** Chưa tìm thấy file xuất từ Unity Profiler (`.raw` / `.data`) hoặc kịch bản benchmark lặp 100 chu kỳ trong project.
2. **Tuyên bố cấp phát bộ nhớ `strictly zero bytes` mỗi chu kỳ gợi ý:** Khi đối chiếu trực tiếp `GoalItemSuggestionManager.cs` (các dòng 109–110, 174, 209, 272), mỗi lần gọi `RecalculateSuggestion()` và `ProcessSuggestionForItem()` đều khởi tạo mới `HashSet<string>`, `List<ItemPrototype>`, mảng `bool[gridWidth, gridHeight]`, `List<string>` và `.ToList()`, do đó phát sinh cấp phát bộ nhớ trên heap (GC Allocation). Tuyên bố "0 byte" là **không chính xác** so với mã nguồn hiện hành và đã được loại bỏ.

---

## 2. Danh sách dữ liệu thực nghiệm bắt buộc cần thu thập thêm

### Nhóm A: Thực nghiệm mô phỏng tự động đối chứng (Simulation Harness trong Unity Test Runner)
Cần viết một lớp chạy mô phỏng không phụ thuộc UI (headless simulation trên `LevelSO` 1–5 và 8 kịch bản S1–S8) chạy với ít nhất **$N_{\text{seed}} = 30$ hạt giống ngẫu nhiên (random seeds)** cho mỗi cặp cấu hình $(B_m, L_n)$:

- [ ] **Dữ liệu Bảng VII — Các tổ hợp cần đo:**
  - `B1 + L1` (Random Selection + First-Fit)
  - `B2 + L1` (Fixed Priority trong `GoalItemSuggestionManager` + First-Fit)
  - `B3 + L2` (Rule-based tĩnh + Best-Fit trong `InventorySortService`)
  - `P1 + L3` (Proposed State-Aware Scoring + Context-Aware Placement)
  - *(Khuyến nghị thêm tổ hợp tách biến `Ablation`: `P1 + L1` và `B2 + L3` để cô lập đóng góp riêng của bộ chấm điểm vật phẩm và bộ đặt vị trí lưới!)*
- [ ] **Số liệu Gameplay & Kho đồ cần thu thập ở mỗi lượt chạy:**
  - `Level Completion Rate (LCR)`: Thắng/Thua ở mỗi màn với từng seed.
  - `Completion Time (ACT)`: Thời gian hoàn thành (giây) từ `GameplayScene.PassedTime`.
  - `Goal Progress (GP)`: Tiến độ % nông sản mục tiêu khi kết thúc.
  - `Space Utilization (SU)`, `Placement Success Rate (PSR)`, `Future Placement Feasibility (FPF)`, `Fragmentation Index (FI)` sau mỗi bước mua/đặt vật phẩm.
- [ ] **Số liệu Thuật toán:**
  - `Optimal Role Match Rate (ORMR)`: Độ khớp so với nhãn chuẩn trên bộ test tĩnh cho 8 kịch bản trạng thái S1–S8.
  - `Collision Check Count (CCC)`: Bộ đếm số lần gọi `CanPlace()` mỗi chu kỳ.
  - `Recommendation Consistency (RC)`: Tỷ lệ ổn định gợi ý qua các bước không thay đổi nút thắt.

### Nhóm B: Đo đạc hiệu năng thực tế trên thiết bị Android (Unity Profiler Capture)
- [ ] **Hồ sơ CPU & Memory thật trên thiết bị đích:** Chạy Unity Profiler (Deep Profile hoặc ProfilerMarkers xung quanh `RecalculateSuggestion`, `AIHelper.Analyse`, `SimulateRepack`, `PlaceScore`) qua 100 chu kỳ liên tiếp trên thiết bị Android thật (ghi rõ model, chipset, OS, kích thước lưới $W \times H$ và số item $N_{\text{held}}$), lưu lại file `.data` hoặc CSV làm bằng chứng.
- [ ] **Đo đạc độ trễ LLM cục bộ (nếu bật `AIMessage` + `LLMTester`):** Đo thời gian suy luận `llm.AskAsync()` (ms/tokens-per-second) và mức tiêu thụ RAM của mô hình GGUF trên Android để xác định xem có phù hợp chạy thời gian thực trên điện thoại tầm trung hay không.

### Nhóm C: Thử nghiệm có kiểm soát trên người chơi thật (User Study / A-B Testing)
- [ ] **Thiết kế 2–3 nhóm đối chứng người chơi thật** ($N \ge 20$–$30$ người tham gia chia nhóm cân bằng theo kinh nghiệm chơi game chiến thuật/nông trại):
  - Nhóm A (Không có gợi ý — Control)
  - Nhóm B (Gợi ý cố định + First-Fit hiện tại)
  - Nhóm C (Gợi ý theo ngữ cảnh + Context-Aware Placement)
- [ ] **Dữ liệu cần ghi nhận (Telemetry qua PlayFab hoặc log cục bộ):**
  - Thời gian hoàn thành mỗi màn (Level 1–5), tỷ lệ qua màn, số lần phải mua/bán lại nhầm vật phẩm, số lần phải mở `SortAllItems()`.
  - Khảo sát tải nhận thức và mức độ hài lòng sau chơi (ví dụ: NASA-TLX rút gọn hoặc thang đo Likert 5 mức về độ hữu ích của ghost overlay).

### Nhóm D: Hiệu chỉnh bộ trọng số Heuristic (Sensitivity & Calibration Study)
- [ ] **Chứng minh cơ sở chọn trọng số $(w_1 \dots w_6)$ và $(\alpha_1 \dots \alpha_4)$:** Hiện tại các giá trị trọng số được thiết lập dựa trên kinh nghiệm thiết kế (`AISettings` trong `AIHelper.cs` và `InventorySortService.cs`). Cần chạy quét tham số (grid search / ablation) trên tập kịch bản mô phỏng để chứng minh tính ổn định của bộ trọng số và phân tích độ nhạy khi thay đổi tham số.

### Nhóm E: Thông tin kiểm chứng bổ sung trong dự án
- [ ] **Xác nhận cơ chế nâng cấp Farm Slot (`SlotUpgradePanel`):** Cần kiểm tra và ghi nhận chi phí/công thức nâng cấp `FarmSlot.level` cụ thể trong cấu hình Scene/Script để `AIHelper.EvaluateFarmSlot()` sử dụng đúng giá `farmSlotPrice` thực tế (hiện mặc định `0` nếu chưa gán trong Inspector).
- [ ] **Xác nhận giá `rollCost` thực tế của Shop:** Trong `AISettings`, `rollCost = 0` và `shopSlotsOverride = 0`; cần xác nhận thông số chính thức trên prefab `GameplayScene` trước khi chạy mô phỏng.

