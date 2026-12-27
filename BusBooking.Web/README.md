# BusBooking.Web — ứng dụng chạy được

ASP.NET Core MVC 8 + EF Core 8 + SQL Server. Đây là **bản duy nhất** dùng để chạy
và nộp. Hướng dẫn cài đặt đầy đủ ở [`../README.md`](../README.md).

## Cấu trúc

```
Controllers/     9 controller — Admin, ChuyenXe, DatVe, HoSo, Home,
                 Payment, SoatVe, TaiKhoan, Ve
Services/        Nghiệp vụ: BookingService (giữ chỗ + chống trùng),
                 PaymentService (VNPay + hoàn tiền), EmailService (hàng đợi),
                 QrCodeService / QrDecodeService, ReportService,
                 LichChayService, DiemThuongService, ...
Models/          Entities (18 bảng) + ViewModels
Data/            AppDbContext
Views/           Razor, dùng chung _Layout (khách) và _AdminLayout (quản trị)
wwwroot/         CSS, JS, ảnh
```

## Đường dẫn chính

| Đường dẫn | Vai trò |
|---|---|
| `/` `/chuyen-xe` | Tìm chuyến (công khai) |
| `/dang-nhap` `/dang-ky` | Một cửa đăng nhập cho cả 3 vai trò |
| `/dat-ve/thanh-toan/{id}` | Trang thanh toán (VNPay hoặc trả tại xe) |
| `/thanh-toan/vnpay-return` `/vnpay-ipn` | VNPay gọi về |
| `/tai-khoan` | Hồ sơ, đơn hàng, điểm thưởng (chỉ khách) |
| `/ve/xac-thuc/{raw}?sig=` | Đích của mã QR trên vé |
| `/admin` | Khu quản trị |
| `/soat-ve` | Khu soát vé |

## Cấu hình

`appsettings.json` (không commit) — copy từ `appsettings.example.json`.
`appsettings.Development.json` giữ địa chỉ localhost và **không được publish**.

| Khóa | Thiếu thì |
|---|---|
| `ConnectionStrings:Default` | Không khởi động được |
| `Admin:TenDangNhap` + `MatKhauHash` | `/admin` bị khoá (cố ý, không có mật khẩu mặc định) |
| `VnPay:TmnCode` + `HashSecret` | Rơi về cổng giả lập, chỉ chạy ở Development |
| `Email:QrSigningKey` ≥ 32 ký tự | Vé QR có thể bị giả mạo |
| `Email:PublicUrl` | Mã QR in ra địa chỉ sai — khách quét không mở được |

## Vài điểm cần biết khi sửa code

- **Thời gian**: luôn dùng `MuiGio.Now`, không dùng `DateTime.Now`. Máy chủ hosting
  có thể ở múi giờ khác Việt Nam.
- **Chống trùng ghế**: ba lớp — `UPDATE` có điều kiện nguyên tử trong
  `BookingService.DatVeAsync`, trigger `TR_Ve_ChanDatTrungGhe`, và unique index
  `UX_Ve_Chuyen_Ghe_ConSong`. Đừng bỏ lớp nào.
- **Mã khách hàng** luôn lấy từ cookie (`User.MaKhachHang()`), không bao giờ lấy
  từ body request.
- **Cổng thanh toán giả lập** tự tắt ngoài môi trường Development
  (`PaymentController.GiaLap` trả 404).
- **Transaction** phải chạy trong `CreateExecutionStrategy()` vì DbContext bật
  `EnableRetryOnFailure`.

## Kiểm thử

```bash
dotnet test ../BusBooking.Tests
```

## Triển khai

Xem `../BusBooking/HUONG_DAN_DEPLOY_MONSTERASP.md`.
