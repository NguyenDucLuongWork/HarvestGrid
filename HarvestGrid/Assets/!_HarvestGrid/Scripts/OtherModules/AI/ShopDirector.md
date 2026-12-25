# Shop Director thích ứng

## Mục đích

Shop Director điều chỉnh **trọng số tương đối** của item trong pool shop của level hiện tại. Hệ thống ước lượng tình trạng hoàn thành mục tiêu và khả năng cung cấp tài nguyên, rồi tăng hoặc giảm cơ hội xuất hiện của item hữu ích để hướng trạng thái đó về target win rate.

Director không thay đổi mục tiêu level, giá item hay trọng số gốc được thiết kế trong Level. Nó không đảm bảo người chơi sẽ thắng đúng theo phần trăm target. Con số “win rate” ở đây là **heuristic để điều phối shop**, chưa phải xác suất thắng được hiệu chuẩn từ dữ liệu chơi thực tế.

## Thiết lập và xem thông số trong Inspector

Chọn GameObject có component `ShopManager` trong Unity Inspector. Các trường nằm trong nhóm **Adaptive Shop Director**:

| Thông số | Mặc định | Tác dụng |
| --- | ---: | --- |
| Adaptive Director Enabled | Bật | Bật/tắt phần điều chỉnh thích ứng. Khi tắt, các trọng số cũ về tiền, item trùng và mục tiêu crop vẫn hoạt động. |
| Target Win Rate | 0.65 | Trạng thái heuristic mong muốn, từ 0 đến 1. `0.65` tương ứng 65%. |
| Win Rate Dead Zone | 0.05 | Sai lệch nhỏ quanh target bị bỏ qua để shop không đổi odds vì dao động nhỏ. |
| Response Strength | 1.25 | Độ mạnh của thay đổi trọng số item có ích khi trạng thái lệch target. |
| Minimum Director Multiplier | 0.55 | Mức thấp nhất Director có thể nhân vào trọng số item. |
| Maximum Director Multiplier | 1.8 | Mức cao nhất Director có thể nhân vào trọng số item. |

Các giá trị trên là **điểm khởi đầu để cân bằng**, không phải kết quả thống kê hay hằng số bắt buộc. Khoảng giá trị cho phép trong Inspector giúp tránh điều chỉnh quá cực đoan: multiplier tối đa 3, tối thiểu không thấp hơn 0.1, response strength không vượt 3.

Nhóm **Runtime Diagnostics (last shop roll)** hiển thị kết quả của lần roll shop thành công gần nhất:

- `Last Estimated Win Rate`: ước lượng trạng thái hiện tại.
- `Last Target Win Rate`: target đang áp dụng. Khi Director bị tắt, trường này bằng ước lượng hiện tại.
- `Last Item Odds`: mở từng phần tử để xem tên item, trọng số gốc, multiplier từ quyết định shop cũ, độ hữu ích, multiplier của Director, trọng số cuối và phần trăm cuối.

Diagnostics được cập nhật khi `ShopManager.RerollShop()` có pool item hợp lệ. Xem trong Play Mode khi đang chọn GameObject `ShopManager`.

## Cách tính ước lượng win rate

```text
ước lượng = 0.70 × tiến độ mục tiêu crop + 0.30 × độ phủ tài nguyên
```

### Tiến độ mục tiêu crop

Với mỗi crop yêu cầu, số lượng đã có trong inventory được tính đủ giá trị. Sản lượng dự kiến từ cây đang trồng được tính một nửa:

```text
tiến độ crop = min(số cần, số trong inventory + 0.5 × sản lượng dự kiến) / số cần
```

Giá trị `0.5` là mức chiết khấu rủi ro cho crop còn trên ruộng: cây có thể chưa kịp lớn, người chơi còn phải dùng item thu hoạch, và sản lượng dự kiến chưa phải crop đã nhận được. Nó giúp director không coi một cây đang trồng như mục tiêu đã hoàn thành.

### Độ phủ tài nguyên

Tổng nhu cầu được lấy từ các bước phát triển tiếp theo của cây hiện có; nguồn cung lấy từ item tài nguyên trong inventory. Nguồn và nhu cầu chỉ được ghép khi cùng loại tài nguyên:

```text
độ phủ = tổng min(nhu cầu từng loại, nguồn cung cùng loại) / tổng nhu cầu
```

Nếu level không có yêu cầu crop hợp lệ hoặc hiện không có nhu cầu tài nguyên, tín hiệu tương ứng trả về `0.5` thay vì `0` hoặc `1`. `0.5` được dùng làm giá trị trung tính để thiếu dữ liệu của một tín hiệu không tự động bị hiểu là thất bại hay thành công.

### Vì sao dùng trọng số 70% / 30%?

Mục tiêu crop là điều kiện thắng trực tiếp và phản ánh tiến độ level, nên được ưu tiên hơn. Tài nguyên là điều kiện hỗ trợ cho cây đang lớn, nhưng chỉ nhìn nhu cầu hiện tại sẽ bỏ sót chiến lược và nhu cầu phát sinh sau đó. Vì vậy mặc định crop chiếm `70%`, tài nguyên `30%`.

Đây là lựa chọn thiết kế ban đầu để tiến độ mục tiêu dẫn dắt quyết định, còn tài nguyên điều chỉnh mức độ sẵn sàng. Tỉ lệ này nên được kiểm chứng bằng playtest trên các level đại diện; nếu shop phản ứng quá mạnh với tài nguyên hoặc quá chậm với mục tiêu, có thể cân lại hai hệ số. Tổng hiện tại bằng 1 để hai tín hiệu tạo thành trung bình có trọng số trên cùng thang 0–1.

## Độ hữu ích của từng item

Director xác định một mức helpfulness trong khoảng 0–1 bằng cách xét các tác dụng của item; nếu item có nhiều tác dụng khớp, lấy mức cao nhất:

| Trường hợp | Helpfulness | Lý do |
| --- | ---: | --- |
| Hạt giống crop còn thiếu trong mục tiêu level | 1.0 | Trợ giúp trực tiếp điều kiện thắng, nên dùng mức chuẩn cao nhất. |
| Hạt giống không thiếu cho mục tiêu nhưng còn ô farm trống | 0.2 | Vẫn có ích cho farm nhưng liên hệ yếu hơn với mục tiêu thắng hiện tại. |
| Item tài nguyên có thể bù nhu cầu chưa được đáp ứng | 0.75 | Hỗ trợ cây đang phát triển, nhưng chưa trực tiếp tạo crop mục tiêu ngay lập tức. |
| Item thu hoạch khi có cây chín | 0.65 | Có thể chuyển sản lượng đang chờ thành crop trong inventory, nhưng chỉ hữu ích khi đã có cây chín. |
| Không khớp tình trạng hiện tại | 0.0 | Không có bằng chứng item sẽ giúp ở thời điểm roll, nên Director không điều chỉnh trọng số của nó. |

Các mức `0.2`, `0.65`, `0.75`, `1.0` biểu diễn thứ tự ưu tiên, không phải xác suất item thành công. Hạt giống mục tiêu được lấy làm mốc `1.0`; các hỗ trợ gián tiếp dùng mức thấp hơn để Director không lấn át trọng số gốc quá nhanh.

## Dead zone và multiplier

Đầu tiên tính độ lệch có dead zone:

```text
sai lệch = target - ước lượng
nếu |sai lệch| <= dead zone: hiệu chỉnh = 0
còn lại: hiệu chỉnh = sai lệch - dấu(sai lệch) × dead zone
```

Mặc định dead zone `0.05` tương đương bỏ qua chênh lệch nhỏ hơn hoặc bằng 5 điểm phần trăm. Đây là vùng đệm để giảm việc odds đổi vì biến động nhỏ, đồng thời vẫn bắt đầu phản ứng khi lệch target rõ rệt.

Multiplier Director cho mỗi item:

```text
multiplier = clamp(
    1 + hiệu chỉnh × helpfulness × response strength,
    minimum multiplier,
    maximum multiplier)
```

Với mặc định `response strength = 1.25`, nếu ước lượng là `0.40`, target `0.65`, dead zone `0.05`:

```text
hiệu chỉnh = (0.65 - 0.40) - 0.05 = 0.20
hạt giống mục tiêu: 1 + 0.20 × 1.0 × 1.25 = 1.25
item tài nguyên thiếu: 1 + 0.20 × 0.75 × 1.25 = 1.1875
item thu hoạch hữu ích: 1 + 0.20 × 0.65 × 1.25 = 1.1625
```

Khi tiến độ dưới target, các item hữu ích được tăng trọng số. Khi tiến độ trên target, hiệu chỉnh âm làm giảm trọng số những item đó. Item có helpfulness bằng `0` giữ multiplier bằng `1`, nên phần Director không đổi odds của nó.

`1.25` được chọn làm response khởi điểm vừa phải: với sai lệch `0.20`, item hữu ích nhất tăng 25%, chưa tăng gấp đôi. Giới hạn multiplier `0.55–1.8` chặn mức tác động khi sai lệch lớn; item có trọng số gốc dương không bị loại hẳn chỉ bởi Director. Nếu muốn cân bằng mạnh hơn hoặc nhẹ hơn, hãy điều chỉnh response và giới hạn rồi xem lại `Last Item Odds`.

## Trọng số cuối và phần trăm xuất hiện

Director được nhân với chính sách shop hiện có:

```text
trọng số cuối = trọng số gốc level × multiplier shop hiện có × multiplier Director
phần trăm = trọng số cuối / tổng trọng số cuối của pool × 100
```

Multiplier shop hiện có vẫn xét:

- Không đủ tiền hoặc giá vượt số tiền: nhân `0.45`. Mức này giảm mạnh khả năng hiện item khó mua, nhưng không đặt về 0 để giữ nó trong pool.
- Item giá trên 65% số tiền nhưng vẫn mua được: nhân thêm `0.7`. Ngưỡng 65% nhận diện món chiếm phần lớn ngân sách hiện tại; giảm 30% để shop bớt lặp item đắt mà vẫn cho xuất hiện.
- Có ít hơn 60 tiền và item giá không quá 20% số tiền: nhân thêm `1.15`. `60` là ngưỡng thiết kế để nhận diện trạng thái ít tiền; `20%` chọn món rẻ so với ngân sách; boost 15% chỉ là ưu tiên nhẹ.
- Mỗi bản sao đã sở hữu: nhân thêm `0.75`; ví dụ hai bản sao cho hệ số `0.75²`. Mỗi bản sao giảm 25% trọng số tiếp theo để hạn chế lặp dần, thay vì cấm mua thêm.
- Hạt giống hỗ trợ mục tiêu crop còn thiếu: nhân thêm `2.0` để ưu tiên rõ món hỗ trợ điều kiện thắng. Nếu mục tiêu tương ứng đã đủ trong inventory thì nhân `0.65`, tức giảm 35% ưu tiên cho hạt giống không còn cấp thiết.

Các mức `0.45`, `0.7`, `1.15`, `0.75`, `2.0`, `0.65` cùng các ngưỡng tiền là heuristic của chính sách shop hiện có, không được suy ra từ mô hình xác suất đã hiệu chuẩn. Chúng là các mức điều chỉnh tương đối: giảm mạnh món khó mua, giảm vừa món đắt hoặc trùng, boost nhẹ món rẻ lúc ít tiền, và boost rõ item giúp mục tiêu. Nên kiểm tra chúng cùng Director qua playtest, vì các multiplier được nhân liên tiếp nên hiệu ứng tổng có thể lớn hơn từng hệ số riêng lẻ.

Các hệ số này là chính sách shop có trước Director. Chúng nhân với nhau để vừa tôn trọng nội dung Level đã cấu hình, vừa tính hoàn cảnh người chơi. Sau khi tính odds, mỗi ô shop được roll độc lập; cùng một item có thể xuất hiện nhiều lần.

Nếu tổng trọng số sau tính toán bằng 0, shop chuyển sang trọng số đều nhau để không bị trống. `Last Item Odds` sẽ phản ánh trọng số đều đã dùng trong trường hợp fallback.

## Cách vận hành và tinh chỉnh

1. Cấu hình item và trọng số gốc của level như bình thường.
2. Chạy game, chọn `ShopManager` trong Inspector và kiểm tra `Last Estimated Win Rate` cùng `Last Item Odds` sau lần roll.
3. Nếu shop ít hỗ trợ khi tiến độ thấp, tăng target hoặc response strength một ít; nếu shop hỗ trợ quá thường xuyên, giảm target hoặc strength.
4. Nếu odds đổi vì chênh lệch nhỏ, tăng dead zone. Nếu mọi lần hiệu chỉnh quá mạnh, giảm response strength hoặc thu hẹp khoảng multiplier.
5. So sánh vài trạng thái khác nhau: đầu màn chưa có cây, giữa màn có cây/tài nguyên thiếu, và gần hoàn thành mục tiêu.

Gợi ý bắt đầu: giữ mặc định `65% / 5% / 1.25 / 0.55–1.8`, sau đó điều chỉnh bằng playtest. Muốn tắt điều phối mà vẫn giữ hành vi shop cũ thì bỏ chọn **Adaptive Director Enabled**. Khi tắt, Inspector ghi target bằng ước lượng hiện tại và multiplier Director là `1` cho mọi item.

## Giới hạn hiện tại

Ước lượng chỉ dùng crop trong inventory, cây đang trồng và item tài nguyên đang cất. Nó không mô hình hóa kỹ năng người chơi, thời gian lớn chính xác, hành động tương lai, quyết định roll lại shop, hay mọi cách chơi. Target là nút cân bằng tỉ lệ cung cấp item, không phải cam kết về phần trăm thắng thực. Các thông số hiện áp dụng toàn cục từ `ShopManager`, chưa có target riêng cho từng level.
