# AI Helper Decision Tree (`AIHelper`)

Tài liệu mô tả luồng xử lý và logic cây quyết định của [`AIHelper`](AIHelper.cs) trong màn chơi (in-level advisor).

---

## 1. Mục đích & Điểm tích hợp

`AIHelper` là bộ phân tích cục bộ (chạy tức thì, không cần gọi LLM để suy luận trạng thái game) nhằm đưa ra **1 khuyến nghị hành động tối ưu nhất** tại thời điểm hiện tại cho người chơi.

- **Điểm gọi chính**:
  - `AIHelper.Instance.Analyse()` → trả về `AIRecommendation` gồm `action` (`AIActionType`), `summary` (câu gợi ý) và `scenario` (`AIScenario` kèm dữ liệu chi tiết như `buyItem`, `sellStoredObject`, `repackMoves`, `rollTargets`).
  - **UI Trợ lý Mèo trong màn chơi**: `AIMessage.GetHelp()` gọi `AIHelper.Instance.Analyse()` để lấy câu gợi ý gốc (sau đó có thể truyền qua `LLMComunicator.HumanizeHintAsync()` để viết lại tự nhiên hơn).
  - **AIChatBox (chế độ Quick)**: `BuildSmartNextMoveSummary()` kết hợp trạng thái nông trại với `AIHelper.Instance.Analyse()`.

- **Tham số Inspector trên `AIHelper`**:
  - `targetResourceTypes` (mặc định `3`): số loại `Resource` mục tiêu tối thiểu cần phủ trong túi (`Growth`, `Water`, `Light`, `Nutrients`).
  - `rerollCost` (mặc định `5`): chi phí vàng cho 1 lần roll shop.

---

## 2. Thu thập ngữ cảnh (`BuildContext`)

Trước khi chạy cây quyết định, `AIHelper` dựng một `DecisionContext` từ dữ liệu live trong scene:

| Thành phần | Hàm | Dữ liệu thu thập |
| --- | --- | --- |
| **Tiền & Thời gian** | `BuildContext()` | `money` từ `Inventory.Money` (fallback `InventoryViewSO.Data.Money`), `timeRemaining`, `timeRemainingRatio`. |
| **Kho lưu trữ (Grid)** | `BuildStorageContext()` | Ma trận `StoringCellType[,]` từ `StoringSpaceManager`, lưới ô trống `freeGrid` và tổng số ô trống `freeCells`. |
| **Item đang sở hữu** | `BuildInventoryContext()` | Quét cả **`placedItems`** (đã đặt trên lưới `Inventory.Items`) và **`holderItems`** (nằm ở khay chờ `InventoryViewSO.Data.BagItems`). Ghi nhận: loại hạt giống đã có (`ownedSeedItemCropIds`, `ownedSeedCounts`), các loại `Resource` đã phủ (`ownedResources`, `ownedResourceCounts`), số lượng công cụ thu hoạch (`scytheCount`), và giá bán hoàn lại (`Price / 2`). |
| **Nông trại** | `BuildFarmContext()` | Đếm `activeFarmSlots` (`slot.level > 0`), `emptyFarmSlots`, `growingPlants`, `harvestablePlants`, tổng nhu cầu tài nguyên giai đoạn kế tiếp (`farmResourceDemands`), và tính **`maxAchievableStar`** từ `GetEfficiencyMultiplier()` cao nhất của các ô đất đã mở khóa. |
| **Mục tiêu màn chơi** | `BuildGoalContext()` | Với mỗi yêu cầu trong `LevelSO.requiringCrops`: tính `owned` (đã thu hoạch đủ sao), `pending` (cây đang trồng trên ruộng), `remainingToHarvest = required - owned`, `missingAfterPending = required - owned - pending`. Nếu `missingAfterPending > 0` mà chưa có item seed tương ứng → thêm vào `missingSeedCropIds`. Nếu `activeFarmSlots == 0` hoặc `maxAchievableStar < required.Stars` → bật `hasUnachievableStarGoal`. |
| **Shop & Pool** | `BuildShopAndPoolContext()` | `shopItems`: chỉ lấy các item **chưa mua** (`!IsOwned` và `!ShopManager.IsItemBought(i)`). `poolItems`: toàn bộ item hợp lệ (`chance > 0`) trong `LevelSO.itemAndChancePool`. |

---

## 3. Luồng quyết định tổng quan

```mermaid
flowchart TD
    A["Analyse() -> BuildContext()"] --> B{"Còn goal và (activeFarmSlots == 0 hoặc không đủ sao)?"}
    B -- "Có" --> R5A["Rule 5: BuyFarmSlot (Khuyên mở/nâng cấp ô farm ở Home)"]
    B -- "Không" --> C{"Trong khay chờ (BagItems) có item cần thiết chưa đặt?"}
    C -- "Có, đặt được / Sort được / Bán bớt để đặt" --> H["Ưu tiên xử lý BagItems (Place / Sort / SellThenBuy)"]
    C -- "Không" --> D["Rule 1: Quét Shop hiện tại theo thứ tự Seed > Resource > Scythe"]
    D --> E{"Tìm thấy item ưu tiên trong Shop?"}
    E -- "Có & không cần giữ tiền cho Seed thiếu" --> F{"Mua trực tiếp / Sort rồi mua / Bán đồ thừa để mua?"}
    F -- "Khả thi" --> R13["Trả về Buy / ReorganizeThenBuy / SellThenBuy"]
    E -- "Không có hoặc giữ tiền cho Seed" --> G{"Vẫn còn nhu cầu ưu tiên (Seed / Resource < 3 / Scythe)?"}
    F -- "Không khả thi" --> G
    G -- "Có" --> P["Rule 2 & Rule 3: Kiểm tra Shop hiện tại vs Pool màn chơi"]
    P --> P1{"Item ưu tiên đang ở trong Shop nhưng thiếu tiền?"}
    P1 -- "Có & Farm kiếm được tiền" --> W1["Wait (Chờ thu hoạch kiếm tiền mua)"]
    P1 -- "Không" --> P2{"Có item khớp trong Pool?"}
    P2 -- "Có chỗ trống trực tiếp + đủ tiền Roll" --> R2["Rule 2: RollShop"]
    P2 -- "Kho đầy/rối + SimulateRepack vừa + đủ tiền Roll" --> R3A["Rule 3: ReorganizeThenBuy (Sort rồi Roll)"]
    P2 -- "Kho đầy + bán đồ thừa giải phóng chỗ/tiền" --> R3B["Rule 3: SellThenBuy"]
    P2 -- "Chưa đủ tiền Roll nhưng Farm kiếm được tiền" --> W2["Wait (Chờ kiếm tiền Roll)"]
    G -- "Không còn thiếu 1a/1b/1c" --> S{"IsSetupStableAndViable?"}
    P2 -- "Không đường nào khả thi" --> S
    S -- "Ổn định & kịp tiến độ" --> R4["Rule 4: Wait (Chờ cây lớn / thu hoạch)"]
    S -- "Bế tắc (hết chỗ, hết giờ, hết đường hồi phục)" --> R5B["Rule 5: BuyFarmSlot (Khuyên nâng cấp farm ở Home)"]
```

---

## 4. Chi tiết logic từng tầng ưu tiên

### Bước 0: Kiểm tra bất khả thi sớm & Item ở khay chờ (`BagItems`)
1. **Kiểm tra Farm bất khả thi sớm**:
   - Nếu vẫn còn crop mục tiêu chưa thu đủ (`hasRemainingGoal`) mà `activeFarmSlots == 0` (chưa mở ô đất nào) hoặc `maxAchievableStar < required.Stars` (cấp ô farm không thể ra được cây đủ số sao yêu cầu) → trả về ngay `AIActionType.BuyFarmSlot`.
2. **Kiểm tra `BagItems` (`EvaluateHolderItems`)**:
   - Nếu người chơi đã mua một item thuộc nhóm ưu tiên (Seed đang thiếu / Resource giúp phủ thêm loại / Scythe khi chưa đặt Scythe nào lên lưới) nhưng đang để trong khay chờ chưa kéo vào lưới:
     - Đặt được ngay → nhắc đặt vào lưới.
     - Kẹt ô rời rạc nhưng `TrySimulateRepack` vừa → khuyên sort lưới để đặt.
     - Kho đầy nhưng bán bớt item thừa là vừa → khuyên bán bớt để đặt item đang có.

---

### Quy tắc 1: Mua item còn thiếu (`NeedTier` & Scoring)

`AIHelper` phân loại item thành 3 bậc ưu tiên nghiêm ngặt (`NeedTier`):

1. **`NeedTier.Seed` (1a — Ưu tiên cao nhất)**:
   - Item có `AddPlantUse` tạo ra `CropID` nằm trong `missingSeedCropIds` (goal còn thiếu sau khi trừ `owned + pending`, và người chơi chưa có item seed loại đó trong túi/khay chờ).
   - Điểm cơ bản:
     ```text
     score = 300 + min(seedDeficit, 10) × 8 - item.Price × 0.5
     ```
2. **`NeedTier.Resource` (1b — Ưu tiên thứ hai)**:
   - Kích hoạt khi số loại resource khác nhau đã sở hữu `< targetResourceTypes` (mặc định `< 3`).
   - Chỉ tính những `Resource` mà người chơi **chưa có** trong `ownedResources` (ví dụ đã có Water thì sẽ bỏ qua item chỉ cho Water và ưu tiên tìm Light/Growth/Nutrients).
   - Cộng thêm thưởng nếu loại resource đó đang nằm trong `farmResourceDemands` (cây trên ruộng đang cần ngay).
   - Điểm cơ bản:
     ```text
     score = 200 + newResourceCount × 25 + demandedNewResourceCount × 15 - item.Price × 0.5
     ```
3. **`NeedTier.Scythe` (1c — Ưu tiên thứ ba)**:
   - Kích hoạt khi `scytheCount <= 0` (chưa sở hữu item nào có `HarvestUse`).
   - Điểm cơ bản:
     ```text
     score = 100 + harvestPower × 12 + (harvestablePlants > 0 ? 30 : 0) - item.Price × 0.5
     ```

**So sánh chọn ứng viên (`IsBetterNeed`)**: luôn ưu tiên bậc `NeedTier` nhỏ hơn trước (`Seed` > `Resource` > `Scythe`); chỉ khi cùng bậc mới so sánh `score`.

**Cơ chế bảo vệ tiền cho Seed (`ShouldHoldResourcesForSeed`)**:
- Nếu người chơi đang thiếu seed yêu cầu (`NeedsSeed`), trên farm/túi chưa có bất kỳ nguồn sản xuất nào (`ownedSeedItemCropIds == 0 && growingPlants == 0 && harvestablePlants == 0`), trong pool có seed thiếu, và shop hiện tại chỉ có item bậc 2/3 mà mua xong sẽ không còn đủ vàng để roll tìm seed → AI sẽ **giữ tiền không khuyên mua item phụ**, chuyển xuống bước Roll ở Quy tắc 2.

**Xử lý mua (`EvaluateCandidateAcquisition`)**:
- Đủ tiền + đặt trực tiếp vừa (`CanPlaceDirectly` thử cả 4 góc xoay) → `AIActionType.Buy`.
- Đủ tiền + không đặt trực tiếp được nhưng `InventorySortService.SimulateRepack` xếp lại vừa → `AIActionType.ReorganizeThenBuy`.
- Kho đầy hoặc thiếu nhẹ tiền → tìm item thừa để bán (`TryFindExcessItemToSell`) → `AIActionType.SellThenBuy`.

---

### Quy tắc 2: Roll Shop (`EvaluateRollOrSpaceForMissingNeeds`)

Khi vẫn còn nhu cầu ưu tiên (`HasAnyPriorityNeed`) nhưng không mua được trực tiếp từ shop hiện tại:
1. Xác định bậc thiếu cao nhất (`GetHighestMissingTier`: `Seed` → `Resource` → `Scythe`) và lọc danh sách mục tiêu khả dĩ trong `LevelSO.itemAndChancePool` (`FindMissingPoolTargets`).
2. Nếu item ưu tiên **đang nằm trong shop** nhưng thiếu tiền:
   - Nếu farm có thể tạo vàng (`CanEarnGoldOnFarm`: có cây chín hoặc cây đang lớn kèm Scythe) → khuyên `AIActionType.Wait` để thu hoạch kiếm tiền mua.
   - Ngược lại không xử lý được → rơi xuống Quy tắc 4/5.
3. Nếu item ưu tiên **chưa có trong shop**:
   - Kiểm tra xem trong các item mục tiêu từ pool có item nào **đặt vừa trực tiếp** vào `freeGrid` hiện tại không (`anyPoolTargetFitsDirectly`).
   - Kiểm tra tiền khả dụng sau khi tính hoàn tiền khay chờ (`canAffordRoll`: `money + holderRefund >= rerollCost`, và `effectiveMoneyAfterRoll >= cheapestTargetPrice` hoặc `CanEarnGoldOnFarm`).
   - Nếu cả 2 thỏa mãn → trả về **`AIActionType.RollShop`**, đính kèm danh sách `rollTargets`.

---

### Quy tắc 3: Kho đầy hoặc phân mảnh — Xếp lại / Bán bớt đồ thừa

Khi cần mua item ở shop (Quy tắc 1) hoặc cần mở chỗ để roll tìm item ở pool (Quy tắc 2) mà kho không đặt trực tiếp được:

1. **Mô phỏng sắp xếp (`TrySimulateRepack`)**:
   - Gom tất cả footprint của `placedItems` hiện tại cộng thêm footprint của item mục tiêu, gọi `InventorySortService.SimulateRepack(footprints, context.cells)` (dùng chung thuật toán với nút Sort thật của UI).
   - Nếu `repack.Success == true` → đề xuất **`AIActionType.ReorganizeThenBuy`** kèm `repackMoves` chi tiết (pivot và góc xoay mới cho từng item).

2. **Tìm item thừa để bán (`TryFindExcessItemToSell` + `IsItemExcessOrLowerPriority`)**:
   - Duyệt từng item đang đặt trong `placedItems` thoả mãn `sellRefund >= additionalGoldNeeded`:
     - Loại bỏ item đó khỏi danh sách footprint, thêm item mục tiêu vào và chạy `SimulateRepack`.
     - Chấm độ ưu tiên giữ lại (`keepImportance` — càng nhỏ càng dễ bị chọn bán trước):
       - `0`: Item không có `Uses`.
       - `1`: Seed **không** thuộc mục tiêu level (`isUnneededSeed && !hasAnyGoalSeed`).
       - `5`: Item **trùng lặp** (`isDuplicate`: seed goal có > 1 bản, resource có > 1 bản cùng loại, hoặc có > 1 Scythe).
       - `50`: Item không trùng lặp nhưng không phải seed mục tiêu, chỉ hy sinh khi mục tiêu cần mua/tìm là `NeedTier.Seed` (1a).
       - Không bao giờ bán một seed mục tiêu duy nhất (`!isDuplicate && hasAnyGoalSeed`).
   - Nếu tìm được phương án bán + xếp vừa → đề xuất **`AIActionType.SellThenBuy`**.

---

### Quy tắc 4: Khuyên chờ (`IsSetupStableAndViable` → `AIActionType.Wait`)

AI khuyên chờ khi:
- Đã thỏa mãn cả 3 trụ cột (`!HasAnyPriorityNeed`: đủ loại seed mục tiêu, phủ đủ `targetResourceTypes`, đã có Scythe), **và**:
  - Không bị deadlock không còn cây nào để trồng/thu hoạch khi vẫn thiếu goal (`!(hasRemainingGoal && emptyFarmSlots == 0 && growingPlants == 0 && harvestablePlants == 0)`).
  - Không rơi vào tình huống cạn giờ không thể kịp (`!IsTimeImpossible`: không phải lúc còn `< 10s` và `< 8%` `timeBudget` mà vẫn còn `missingAfterPending > 0`).
- Hoặc đang có item mục tiêu trong shop nhưng chưa đủ tiền và farm vẫn đang tạo được thu nhập (`CanEarnGoldOnFarm`).

---

### Quy tắc 5: Khuyên nâng cấp Farm (`BuildFailureReason` → `AIActionType.BuyFarmSlot`)

Khi mọi hướng mua, roll, sắp xếp, bán bớt và chờ đợi đều không khả thi, AI trả về `AIActionType.BuyFarmSlot` kèm lý do cụ thể:
1. Chưa mở khóa ô đất nào (`activeFarmSlots == 0`).
2. Cấp sao của mục tiêu level cao hơn mức sao tối đa ô farm hiện tại có thể thu hoạch (`hasUnachievableStarGoal`).
3. Thời gian sắp hết mà vẫn còn cây chưa trồng xong (`IsTimeImpossible`).
4. Kho quá chật toàn item thiết yếu (`HasAnyPriorityNeed && freeCells < 4`), cần farm mạnh hơn để hoàn thành level với ít item hơn.
5. Thiếu vàng lẫn khả năng hồi phục trên farm trong lượt chơi hiện tại.

---

## 5. Bảng tổng hợp `AIActionType`

| `AIActionType` | Ý nghĩa hành động |
| --- | --- |
| `Buy` | Mua ngay item phù hợp đang có trong shop. |
| `RollShop` | Roll shop tìm item ưu tiên còn thiếu (`rollTargets`). |
| `ReorganizeThenBuy` | Sắp xếp lại túi đồ (`repackMoves` / đặt item từ `BagItems`) để đủ chỗ mua hoặc roll. |
| `SellThenBuy` | Bán item thừa (`sellStoredObject`) để lấy chỗ trống / vàng cho item cần thiết. |
| `Wait` | Giữ nguyên setup hiện tại, chờ thu hoạch / cây lớn / gom vàng từ farm. |
| `BuyFarmSlot` | Khuyên quay về Home mở khóa hoặc nâng cấp các ô đất farm. |
