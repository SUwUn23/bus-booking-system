# BusBooking.Web — bản tách riêng để làm việc

Thư mục này là **bản sao phần mã nguồn** của đồ án BusBooking (website đặt vé xe
khách liên tỉnh), tách ra để mở một task riêng. Không chứa báo cáo, slide, tài
liệu tham khảo hay bản publish.

Bản đang chạy: <https://busbooking2026.runasp.net>

## Cấu trúc

```
BusBooking.slnx        Solution gộp 2 project — build/test từ thư mục gốc
BusBooking.Web/        Ứng dụng ASP.NET Core MVC 8 (Controllers, Services, Views)
BusBooking.Tests/      Kiểm thử xUnit (94 test)
01-database/           Script tạo CSDL, dữ liệu mẫu, migration
tools/                 Sinh hash mật khẩu, gộp script SQL
```

Đường dẫn tương đối giữ nguyên như bản gốc, nên `ProjectReference` giữa hai
project và các lệnh trong tài liệu vẫn dùng được — chỉ khác `BusBooking/01-database`
đã thành `01-database`.

## Chạy trên máy

### 1. Tạo cơ sở dữ liệu

Tạo database trống tên `BusBooking`, rồi chạy **một** script gộp:

```bash
sqlcmd -S .\SQLEXPRESS -d BusBooking -E -C -I -f 65001 -i 01-database/00_deploy_all.sql
```

Script tạo 18 bảng, 5 trigger, stored procedure và dữ liệu mẫu. Chạy **một lần**
trên database trắng — chạy đè sẽ báo "already exists" (vô hại nhưng ồn).

### 2. Cấu hình

`appsettings.json` đã có sẵn trong bản copy này (chép từ máy gốc, chứa thông tin
thật). Nếu cần làm lại từ đầu:

```bash
cp BusBooking.Web/appsettings.example.json BusBooking.Web/appsettings.json
```

| Khóa | Ghi chú |
|---|---|
| `ConnectionStrings:Default` | Chuỗi kết nối SQL Server |
| `VnPay:TmnCode`, `VnPay:HashSecret` | Merchant sandbox VNPay |
| `Email:Host/User/Password` | Gmail + App Password nếu muốn gửi vé thật |
| `Email:QrSigningKey` | Chuỗi ngẫu nhiên ≥ 32 ký tự |
| `Admin:TenDangNhap`, `Admin:MatKhauHash` | Bắt buộc, sinh bằng `tools/tao-mat-khau-hash.cmd` |

Không điền `Admin:MatKhauHash` thì không đăng nhập được `/admin` — hệ thống cố ý
khoá, không có mật khẩu mặc định.

### 3. Chạy

```bash
dotnet run --project BusBooking.Web
```

Mở <http://localhost:5080>. Đăng nhập tại `/dang-nhap` — một cửa dùng chung cho
cả ba vai trò. Chưa cấu hình VNPay thì ở Development sẽ dùng cổng giả lập
(`/thanh-toan/gia-lap`), tự tắt khi chạy Production.

## Kiểm thử

```bash
dotnet test BusBooking.slnx
```

94 test, không cần cơ sở dữ liệu. Riêng test tranh chấp ghế cần database test
riêng (phải giữ trigger và unique index, nên tạo bằng backup/restore):

```bash
sqlcmd -S .\SQLEXPRESS -i 01-database/_tao_db_test.sql
export BUSBOOKING_TEST_CONN="Server=.\SQLEXPRESS;Database=BusBooking_Test;Trusted_Connection=True;Encrypt=False"
dotnet test BusBooking.slnx --filter FullyQualifiedName~GiuChoDongThoi
```

Test bắn 8 yêu cầu đồng thời vào cùng một ghế, kiểm tra trực tiếp trong CSDL:
đúng 1 yêu cầu thắng, 1 vé còn sống, 1 đơn được tạo.

## Khác gì bản gốc

| Mục | Bản gốc | Bản này |
|---|---|---|
| Tài liệu báo cáo, sơ đồ, ảnh chụp báo cáo | có | không |
| `BusBooking/02-booking` … `06-admin` (code cũ tham khảo) | có | không |
| `bin/`, `obj/`, `publish/` | có | không — build lại |
| `App_Data/` (khoá Data Protection, dữ liệu sinh lúc chạy) | có | không — tự sinh khoá mới |
| `appsettings.json` | có | có (chép nguyên) |
| Git | repo `SUwUn23/BusBooking` | chưa init |

## Ghi chú

- `appsettings.json` **không** commit (chứa mật khẩu CSDL, HashSecret VNPay, mật
  khẩu SMTP, hash admin) — `.gitignore` đã chặn.
- Mọi mốc thời gian nghiệp vụ tính theo giờ Việt Nam (`MuiGio`), không theo múi
  giờ máy chủ.
- Chống bán trùng ghế dùng ba lớp: cập nhật có điều kiện nguyên tử, trigger CSDL,
  và unique index `UX_Ve_Chuyen_Ghe_ConSong`.
