# LgTyLib.Modules.ConsoleCommand

Viết một lần, dùng ở mọi nơi: đánh dấu method bằng `[Command]`, rồi gọi được từ **code (Mono)**, **CLI** và **MCP** (AI).

```csharp
[Command("Heal the player")]
static string Heal(int amount = 10) { /* ... */ return "done"; }
```
```
ucmd heal 20
```

## Cài đặt

1. Copy thư mục `ConsoleCommand` vào project (3 file: `CommandAttribute.cs`, `Cmd.cs`, `CommandServer.cs`).
2. Cần `System.Text.Json` (Unity 6.5 trở lên có sẵn trong editor).
3. Thêm component **CommandServer** vào một GameObject trong scene.
4. Bấm Play. Console hiện: `[CommandServer] listening on http://127.0.0.1:8765/`.

`CommandServer` chỉ chạy trong **Editor** và **Development Build**, và chỉ nghe trên `127.0.0.1` (máy khác không vào được).

## Viết command

```csharp
using LgTyLib.Modules.ConsoleCommand;

public class Player : MonoBehaviour
{
    void OnEnable()  => Cmd.Register(this);   // chỉ cần cho method không static
    void OnDisable() => Cmd.Unregister(this);

    [Command("Heal the player")]
    void Heal(int amount = 10) { }

    [Command("Teleport")]
    static string Tp(Vector3 pos, Quaternion rot) { /* ... */ return "done"; }
}
```

| Quy tắc | Chi tiết |
|---|---|
| Tên lệnh | Mặc định là tên method, không phân biệt hoa thường. Đổi tên: `[Command("mô tả", Name = "hp")]` |
| Tham số | Có giá trị mặc định thì là tùy chọn (`[amount]`), không có thì bắt buộc (`<name>`) |
| Kết quả | Giá trị trả về được in ra. `void` in `ok`. Lỗi in `error: ...` |
| Method không static | Chạy trên object đã `Cmd.Register(this)`, hoặc object đầu tiên tìm thấy trong scene |
| Kiểu tham số | Mọi kiểu `System.Text.Json` đọc được: số, bool, string, enum, mảng, list, `Vector3`, `Quaternion`, class... |

Mẹo: lệnh gõ nhiều thì dùng tham số phẳng cho ngắn, ví dụ `Tp(float x, float y, float z)` gọi bằng `ucmd tp 1 2 3`.

## Cách gõ tham số

Tham số là **JSON**. Chuỗi và enum có thể gõ trần, chuỗi có dấu cách thì đặt trong dấu nháy kép.

```
ucmd heal 20
ucmd sayhi "Luong Nguyen"
ucmd spawn Orc 3 {"x":1,"y":0,"z":2}
ucmd tp {"x":1,"y":2,"z":3} {"x":0,"y":0.7071,"z":0,"w":0.7071}
```

`Quaternion` là `x,y,z,w` thô. Muốn xoay theo độ thì nhận `Vector3 euler` rồi gọi `Quaternion.Euler(euler)` trong lệnh.

## Gọi lệnh

### Từ code (main thread)

```csharp
Cmd.Run("heal 25");        // chuỗi lệnh, không ném lỗi, trả về kết quả hoặc "error: ..."
Cmd.Call("heal", "25");    // theo tên, ném exception khi lỗi
```

### CLI

Khi bấm Play, server ghi `ucmd.cmd` (Windows) và `ucmd` (mac/linux) vào thư mục gốc project, đã gắn sẵn port. Từ thư mục project:

```
ucmd help          danh sách lệnh
ucmd status        kiểm tra kết nối + trạng thái game
ucmd heal 20
```

- PowerShell: `.\ucmd status`. mac/linux: `chmod +x ucmd` một lần rồi `./ucmd status`.
- Unity chưa chạy: `ucmd` in `cannot reach Unity at ...` và trả exit code 1.
- Không dùng launcher: `curl -d "heal 20" http://127.0.0.1:8765/run`. Trong `cmd`, JSON phải escape `\"`.

### MCP (AI gọi lệnh)

Server ghi `.mcp.json` vào thư mục gốc project (giữ nguyên các server khác):

```json
{ "mcpServers": { "unity": { "type": "http", "url": "http://127.0.0.1:8765/mcp" } } }
```

Mở project bằng Claude Code là thấy server `unity`; mỗi `[Command]` là một tool. Đăng ký tay:

```
claude mcp add --transport http unity http://127.0.0.1:8765/mcp
claude mcp list
```

## Kiểm tra kết nối

```
ucmd status                           ok | Realm Front | Unity 6000.6.0f1 | scene ... | playing True | 8 commands
curl http://127.0.0.1:8765/status     không cần launcher
```

MCP ping (trong `cmd`):
```
curl -s -X POST http://127.0.0.1:8765/mcp -H "Content-Type: application/json" -d "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"}"
```

## Cấu hình (CommandServer)

| Trường | Mặc định | Ý nghĩa |
|---|---|---|
| `port` | 8765 | Đổi khi mở hai project cùng lúc |
| `writeProjectFiles` | bật | Editor: ghi `ucmd`, `ucmd.cmd`, `.mcp.json` vào thư mục gốc project |

Gợi ý Git: commit `.mcp.json`, thêm `ucmd` và `ucmd.cmd` vào `.gitignore` (tự sinh lại).

## Điện thoại

- Game tự gọi lệnh của nó: dùng thẳng `Cmd.Run("...")`, không cần port.
- PC gọi vào game trên Android: `adb forward tcp:8765 tcp:8765`, sau đó `ucmd` và MCP chạy như bình thường.
- Android: Player Settings, **Internet Access = Require**. Build phải bật **Development Build**.
- App xuống nền thì không phản hồi; để game ở foreground khi test.

## Xử lý sự cố

| Triệu chứng | Nguyên nhân thường gặp |
|---|---|
| `cannot reach Unity` | Chưa bấm Play, chưa có `CommandServer` trên GameObject đang bật, sai port |
| Console: `cannot listen on port ...` | Port đang bị chương trình khác dùng, đổi `port` |
| `unknown command 'x'` | Tên sai, hoặc script chưa compile xong. Gõ `ucmd help` |
| `no instance of X` | Lệnh không static: thêm `Cmd.Register(this)` hoặc đặt object vào scene |
| `bad Vector3 '...'` | JSON sai (thiếu dấu nháy kép ở khóa). Dùng `{"x":1,"y":2,"z":3}` |
| Compile/reload chậm | Dừng Play trước khi sửa code; tách assembly bằng `.asmdef` |

## Cấu trúc

- `CommandAttribute.cs`: attribute `[Command]`.
- `Cmd.cs`: quét lệnh, parse tham số, chạy lệnh, lệnh có sẵn `help` và `status`.
- `CommandServer.cs`: HTTP server cho CLI (`/run`, `/status`) và MCP (`/mcp`), tự ghi `ucmd` và `.mcp.json`.
