# BẢNG TỔNG HỢP CẢI TIẾN NGHIÊN CỨU (RESEARCH IMPROVEMENT LOG)

> Đối chiếu giữa: (1) Bài báo tiếng Anh gốc (`Harvest_Grid_AI_Research_Paper.md` & `Harvest_Grid_Research_Paper.docx.pdf`), (2) Mã nguồn thực tế trong Unity (`Assets/!_HarvestGrid/Scripts`), và (3) Bài báo tiếng Việt đã nâng cấp (`Harvest_Grid_Research_Paper_Vietnamese.md` & `.docx`).

---

## 1. Đánh giá tổng thể các hạn chế khoa học của bài báo gốc (Bước 2)

| Vấn đề | Nội dung hiện tại (Bài báo tiếng Anh gốc) | Hạn chế khoa học | Hướng cải tiến đã thực hiện |
|---|---|---|---|
| **1. Chứng minh hiệu quả gợi ý** | Chỉ chứng minh `GoalItemSuggestionManager` hoạt động đúng chức năng qua bảng kiểm thử T01–T10. | Chưa chứng minh gợi ý giúp người chơi hoàn thành mục tiêu tốt hơn so với không có gợi ý hoặc dùng baseline khác; trộn lẫn kiểm thử phần mềm với đánh giá thuật toán. | Định nghĩa rõ mục tiêu tối ưu, tách bạch Bảng IV (kiểm thử chức năng đã chạy) và Thiết kế thực nghiệm đối chứng (Mục VI.B–E) với 4 baseline, 8 kịch bản, 12 metric định lượng. |
| **2. Thuật toán gợi ý thứ tự cố định** | Duyệt cứng `Seed → Watering → HarvestTool → Fertilizer` dựa trên việc người chơi đã sở hữu item đó trong `Inventory` hay chưa. | Không xét trạng thái cây (`IsFullyGrown`, `NextStageRequirement`), số ô đất trống, tiền (`Money`), giá item (`Price`) hoặc thời gian còn lại (`RemainingTime`). | Đề xuất mô hình chấm điểm theo ngữ cảnh $\text{ItemScore}(i, S)$ với 6 thành phần chuẩn hóa (`GoalNeed`, `FarmNeed`, `Utility`, `FitFeasibility`, `CostPenalty`, `RedundancyPenalty`), quy tắc phá vỡ đồng điểm 4 cấp và cơ chế Fallback (`RollShop`, `SellThenBuy`, `Wait`). |
| **3. Thuật toán bố trí First-Fit** | Dùng `First-Fit` 4 hướng xoay trong `GoalItemSuggestionManager`, lấy vị trí hợp lệ đầu tiên tìm thấy. | Dễ tạo các khe trống cô lập ("ô chết"), gây phân mảnh không gian `StoringSpace` và cản trở các vật phẩm đa giác lớn ở lượt sau. | Phân tích hạn chế toán học của `First-Fit`, đối chiếu với `Best-Fit Compactness` (`InventorySortService.cs`) và đề xuất $\text{PlaceScore}(i, p, r, G)$ bổ sung `FragmentationPenalty` và `FutureFitRatio` (Look-ahead $\mathcal{F}_{\text{next}}$), không tuyên bố tối ưu toàn cục. |
| **4. Mối quan hệ Item Recommendation vs. Placement** | Gộp chung quy trình tìm item thiếu và đặt ghost trong một hàm `RecalculateSuggestion` tuyến tính. | Có thể gợi ý item giá trị cao nhưng không vừa kho, hoặc đặt vừa ở vị trí gây kẹt item tiếp theo. Đồng thời bản PDF gốc bị lệch pha giữa Hình 4 (vẽ kiến trúc `AIHelper` + `LLM`) với lời văn Mục IV (chỉ nói về `GoalItemSuggestionManager`). | Tách bạch hai bài toán con trong pipeline 6 bước thống nhất (Hình 2): `Gameplay State → Feature Extraction → Item Scoring → Item Selection → Placement Evaluation → Recommendation Output`, đồng bộ kiến trúc `AIHelper` & `InventorySortService` thực tế có trong mã nguồn. |
| **5. Độ chính xác kỹ thuật so với mã nguồn** | Bản PDF gốc ghi: Unity `2022.3 LTS`; `Resource` là `{Water, Fertilizer, Sunlight}`; và mục VI.B tuyên bố profiler `0.42 ms` & cấp phát bộ nhớ `strictly zero bytes` không có bằng chứng log. | Không khớp mã nguồn thực tế (`ProjectVersion.txt` là Unity `6000.6.0f1`; `Resource.cs` là `{Growth, Water, Light, Nutrients}`; `RecalculateSuggestion` có cấp phát `new HashSet`, `new List`, `new bool[,]`, `.ToList()`); thiếu bằng chứng cho số liệu `0.42 ms`. | Hiệu chỉnh toàn bộ tên phiên bản Unity (`6000.6.0f1`), enum `Resource`, tích hợp mô tả chính xác `AIHelper.cs`, `InventorySortService.cs`, `AIMessage.cs`/`LLMTester.cs`. **Loại bỏ** các số liệu/tuyên bố chưa có bằng chứng kiểm chứng (`0.42 ms`, `zero bytes`) và ghi rõ vào `Missing_Experimental_Evidence.md`. |
| **6. Tính xác thực của Tài liệu tham khảo** | Trích dẫn `[3]` (Stankovic et al., 2019), `[6]` (Smith et al. với DOI `10.1145/1581073.1581098`), và `[10]`/`[11]` (Jiang et al., 2019 với DOI `10.1109/ACCESS.2019.2938263`). | Qua kiểm tra trực tuyến: `[3]` không tồn tại bài báo khớp tên/tác giả; DOI của `[6]` thuộc bài của Mazalek et al.; DOI của `[10]`/`[11]` thực chất là bài báo mạng quang 5G Laser Diode! | Xác minh toàn bộ qua tra cứu học thuật: loại bỏ các nguồn giả/sai, sửa đúng DOI của Smith et al. (`10.1145/1536513.1536548`), bổ sung 10+ bài báo thật có DOI xác thực về Context-Aware Recommender Systems (Adomavicius, Bertens, De Simone), Game Inventory (Cmentowski, Bateman), và 2D Packing (Lodi, Chazelle, Burke, López-Camacho, Christensen, Guo). |
| **7. Thiếu thực nghiệm đối chứng** | Không có baseline so sánh, không có metric đo phân mảnh/tỷ lệ thắng, không có kịch bản đối chứng. | Chưa chứng minh được tính hiệu quả định lượng của phương pháp. | Thiết kế đầy đủ thực nghiệm đối chứng trong Mục VI và tài liệu riêng `Research_Method_And_Experiment_Design.docx` (giữ nguyên nguyên tắc không bịa số liệu). |

---

## 2. Những nội dung giá trị từ bài báo gốc được giữ lại và nâng cấp

- **Giữ lại và chuẩn hóa thuật ngữ sang tiếng Việt:**
  - Mô hình sinh trưởng cây theo tài nguyên `Farm → FarmSlot → Plant → PlantStage` và công thức thu hoạch `Plant.Harvest(efficiency)` cùng công thức tính giá theo sao `Crop.GetSellPrice()`.
  - Mẫu thiết kế Factory `ItemUse` (`AddPlantUse`, `HarvestUse`, `ProviceResourceUse`) và `ItemUseFactory`.
  - Phân tách dữ liệu tĩnh `ScriptableObject` (`LevelSO`, `CropSO`, `ItemSO`, `ItemFootprintSO`, `StoringSpaceSO`, `PlantPrototype`, `CropItemRegistry`) và dữ liệu động `[ContextData]` JSON + PlayFab Cloud (`Title ID: 14B566`).
  - Lập trường rõ ràng về ranh giới giữa hệ thống gợi ý hỗ trợ (Guidance Aid) và điều chỉnh độ khó động (DDA).
  - Bảng kiểm thử chức năng `T01–T10` (chuyển thành Bảng IV và định danh rõ là *kiểm thử chức năng*, không đồng nhất với *đánh giá hiệu quả thuật toán*).

---

## 3. Danh mục tài liệu bàn giao mới

1. `Harvest_Grid_Research_Paper_Vietnamese.md` — Mã nguồn Markdown đầy đủ của bài báo khoa học tiếng Việt đã nâng cấp.
2. `Harvest_Grid_Research_Paper_Vietnamese.docx` — Bản thảo Word định dạng học thuật kèm 4 hình sơ đồ trực quan mới vẽ (`Diagrams_Paper_VN/fig1..fig4`).
3. `Research_Method_And_Experiment_Design.docx` — Tài liệu chuyên sâu về phương pháp cải tiến, công thức, baseline, 8 kịch bản, 12 metric và quy trình thực nghiệm đối chứng.
4. `Research_Improvement_Log.md` — Tài liệu nhật ký rà soát và đối chiếu cải tiến (file này).
5. `Missing_Experimental_Evidence.md` — Danh sách dữ liệu thực nghiệm còn thiếu và kế hoạch thu thập để hoàn thiện chứng minh khoa học.

