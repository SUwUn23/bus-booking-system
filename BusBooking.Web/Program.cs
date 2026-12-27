using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using System.Threading.RateLimiting;
using BusBooking.Web.Controllers;
using BusBooking.Web.Data;
using BusBooking.Web.Models;
using BusBooking.Web.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);
var laDev = builder.Environment.IsDevelopment();

// ---------- Database ----------
builder.Services.AddDbContext<AppDbContext>(opt =>
    opt.UseSqlServer(
        builder.Configuration.GetConnectionString("Default"),
        sql => sql.EnableRetryOnFailure(3)));

// ---------- Options ----------
builder.Services.Configure<VnPayOptions>(builder.Configuration.GetSection("VnPay"));
builder.Services.Configure<EmailOptions>(builder.Configuration.GetSection("Email"));
builder.Services.Configure<AdminOptions>(builder.Configuration.GetSection("Admin"));
builder.Services.Configure<SupportOptions>(builder.Configuration.GetSection("Support"));

/* ---------- Reverse proxy ----------
   Sau IIS / Nginx / Azure, RemoteIpAddress là IP của proxy chứ không phải khách.
   Không đọc X-Forwarded-For thì vnp_IpAddr gửi VNPay sai và rate-limit gộp
   toàn bộ người dùng vào một IP.

   Mặc định chỉ tin proxy cùng máy (loopback). Proxy ở máy khác phải khai báo:
       "ReverseProxy": { "KnownProxies": [ "10.0.0.5" ] }
   Cố tình KHÔNG xóa KnownProxies để tránh tin header giả mạo từ Internet. */
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;

    var proxies = builder.Configuration.GetSection("ReverseProxy:KnownProxies").Get<string[]>();
    if (proxies is { Length: > 0 })
    {
        o.KnownProxies.Clear();
        o.KnownNetworks.Clear();

        foreach (var p in proxies)
            if (IPAddress.TryParse(p, out var ip))
                o.KnownProxies.Add(ip);
    }
});

/* ---------- Rate limit ----------
   Chặn dò mật khẩu / spam đăng ký / spam gửi OTP tự động.
   Vượt hạn mức trả 429 thay vì tiếp tục xử lý.

   - dang-nhap   : 5 lần / phút / IP  (khách hàng + admin)
   - dang-ky     : 6 lần / 10 phút / IP (mỗi lần có thể sinh 1 OTP)
   - doi-mat-khau: 5 lần / 15 phút / IP */
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    static string KhoaTheoIp(HttpContext ctx, string tienTo) =>
        $"{tienTo}:{ctx.Connection.RemoteIpAddress?.ToString() ?? "khong-ro-ip"}";

    o.AddPolicy("dang-nhap", ctx =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: KhoaTheoIp(ctx, "dang-nhap"),
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));

    o.AddPolicy("dang-ky", ctx =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: KhoaTheoIp(ctx, "dang-ky"),
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 6,
                Window = TimeSpan.FromMinutes(10),
                QueueLimit = 0,
                AutoReplenishment = true
            }));

    o.AddPolicy("doi-mat-khau", ctx =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: KhoaTheoIp(ctx, "doi-mat-khau"),
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(15),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
});

// ---------- Services ----------
builder.Services.AddScoped<IChuyenXeService, ChuyenXeService>();
builder.Services.AddScoped<IBookingService, BookingService>();
builder.Services.AddScoped<IPaymentService, PaymentService>();
builder.Services.AddScoped<IReportService, ReportService>();
builder.Services.AddScoped<ITaiKhoanService, TaiKhoanService>();
builder.Services.AddScoped<IDiemThuongService, DiemThuongService>();

// Nhân viên soát vé — tài khoản nội bộ, role riêng "SoatVe"
builder.Services.AddScoped<INhanVienService, NhanVienService>();

// Quy tắc xếp lịch của xe (dùng chung cho danh sách chuyến + form thêm/sửa)
builder.Services.AddScoped<ILichChayService, LichChayService>();

/* Nhật ký thao tác quản trị — cần HttpContext để lấy người thực hiện + IP */
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IAuditService, AuditService>();

/* OTP giả lập cho bước "nhận hồ sơ cũ" — mã 6 số lưu IMemoryCache 5 phút,
   in ra log + App_Data/otp để demo. Production thay bằng SMS/email thật. */
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<IOtpService, OtpService>();

// Giữ tạm dữ liệu đăng ký trong lúc chờ OTP (xem Services/DangKyTamStore.cs)
builder.Services.AddSingleton<DangKyTamStore>();

// Client gọi API merchant VNPay (hoàn tiền / truy vấn) - server-to-server
builder.Services.AddHttpClient<IVnPayClient, VnPayClient>(c =>
{
    c.Timeout = TimeSpan.FromSeconds(30);
    c.DefaultRequestHeaders.Add("Accept", "application/json");
});

builder.Services.AddSingleton<QrCodeService>();
builder.Services.AddSingleton<QrDecodeService>();   // đọc QR từ ảnh (quầy vé không có máy quét)
builder.Services.AddSingleton<IEmailQueue, EmailQueue>();
builder.Services.AddScoped<IEmailService, EmailService>();

// ---------- Background jobs ----------
builder.Services.AddHostedService<NhaGheHetHanWorker>();   // nhả ghế hết hạn giữ chỗ
builder.Services.AddHostedService<EmailWorker>();          // gửi email nền
builder.Services.AddHostedService<KhongDenWorker>();       // đánh dấu đơn thu tại xe bị bỏ

// ---------- Data Protection (bắt buộc trên free hosting) ----------
// Mặc định ASP.NET Core giữ key ring TRONG BỘ NHỚ. Mỗi lần app pool tái sinh
// (free MonsterASP idle-stop ~20 phút, hoặc provider tự restart), một key MỚI
// được sinh ra → mọi cookie "busbooking.auth" đã ký bằng key cũ KHÔNG còn giải
// mã được → hệ thống tự động đăng xuất. Đây là nguyên nhân "vào một lúc lại bị
// đăng xuất".
// Khắc phục: lưu key ring ra ổ đĩa. App_Data được IIS/MonsterASP cấp quyền ghi
// và KHÔNG bao giờ phục vụ nội dung cho trình duyệt, nên an toàn để chứa khóa.
var duongDanKhoa = Path.Combine(builder.Environment.ContentRootPath, "App_Data", "dp-keys");
builder.Services.AddDataProtection()
    .SetApplicationName("BusBooking")          // cố định purpose prefix → cookie nhất quán qua các bản deploy
    .PersistKeysToFileSystem(new DirectoryInfo(duongDanKhoa));

// ---------- Auth ----------
// Một cookie cho cả khách hàng và admin, phân quyền bằng Role:
//   [Authorize]                  -> bất kỳ ai đã đăng nhập (đặt vé)
//   [Authorize(Roles = "Admin")] -> chỉ quản trị
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/dang-nhap";

        /* Đã đăng nhập nhưng vai trò không đủ quyền -> trang báo rõ, KHÔNG đưa về
           trang đăng nhập (người dùng sẽ tưởng mình bị đăng xuất). */
        options.AccessDeniedPath = "/khong-co-quyen";
        options.ExpireTimeSpan = TimeSpan.FromDays(7);
        options.SlidingExpiration = true;
        options.Cookie.Name = "busbooking.auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;

        /* Production: cookie chỉ đi trên HTTPS (chống bắt cookie qua HTTP).
           Development: localhost chạy HTTP nên phải nới ra, nếu không đăng nhập
           sẽ "thành công" nhưng trình duyệt không gửi cookie ở request sau. */
        options.Cookie.SecurePolicy = laDev
            ? CookieSecurePolicy.SameAsRequest
            : CookieSecurePolicy.Always;

        /* Cookie sống 7 ngày: nếu tài khoản bị khóa/xóa trong thời gian đó thì
           cookie cũ vẫn hợp lệ. Kiểm tra lại trạng thái tài khoản, nhưng chỉ
           chạm database tối đa 1 lần / 5 phút / người dùng. */
        options.Events = new CookieAuthenticationEvents
        {
            /* Không cần OnRedirectToLogin riêng: cả ba vai trò dùng chung một cửa
               /dang-nhap, nên cơ chế mặc định (LoginPath + ReturnUrl) là đúng.
               Trước đây có nhánh riêng cho /soat-ve và /admin vì mỗi khu có
               trang đăng nhập riêng — nay hai trang đó chỉ còn là chuyển hướng. */

            OnValidatePrincipal = async ctx =>
            {
                // --- Nhân viên soát vé: tài khoản có thể bị quản trị khóa ---
                if (ctx.Principal?.IsInRole(VaiTro.SoatVe) == true)
                {
                    var raw = ctx.Principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                    if (!int.TryParse(raw, out var maNhanVien) || maNhanVien <= 0)
                    {
                        ctx.RejectPrincipal();
                        await ctx.HttpContext.SignOutAsync(
                            CookieAuthenticationDefaults.AuthenticationScheme);
                        return;
                    }

                    var nvSvc = ctx.HttpContext.RequestServices.GetRequiredService<INhanVienService>();

                    /* KHÔNG đệm kết quả: nhân viên ít request, mà khóa tài khoản
                       phải có hiệu lực ngay — không thể để người đã nghỉ việc
                       còn soát vé thêm 5 phút. */
                    if (!await nvSvc.ConHoatDongAsync(maNhanVien))
                    {
                        ctx.RejectPrincipal();
                        await ctx.HttpContext.SignOutAsync(
                            CookieAuthenticationDefaults.AuthenticationScheme);
                    }

                    return;
                }

                // --- Khách hàng ---
                var maKhachHang = ctx.Principal.MaKhachHang();
                if (maKhachHang is null) return;      // admin hoặc chưa đăng nhập

                var cache = ctx.HttpContext.RequestServices.GetRequiredService<IMemoryCache>();
                var khoa = $"cookie-hop-le:{maKhachHang.Value}";

                if (cache.TryGetValue(khoa, out bool daKiemTra) && daKiemTra) return;

                var db = ctx.HttpContext.RequestServices.GetRequiredService<AppDbContext>();

                var conHoatDong = await db.KhachHangs.AsNoTracking()
                    .AnyAsync(x => x.MaKhachHang == maKhachHang.Value && x.TrangThai == 1);

                if (!conHoatDong)
                {
                    ctx.RejectPrincipal();
                    await ctx.HttpContext.SignOutAsync(
                        CookieAuthenticationDefaults.AuthenticationScheme);
                    return;
                }

                cache.Set(khoa, true, TimeSpan.FromMinutes(5));
            }
        };
    });

builder.Services.AddAuthorization();

/* Sau IIS / reverse proxy, middleware chuyển hướng HTTPS thường không tự tìm ra
   cổng HTTPS và chỉ ghi warning "Failed to determine the https port for redirect"
   -> khách vào bằng http:// sẽ KHÔNG được chuyển sang https.
   Khai báo tường minh cổng 443 (chuẩn), có thể đổi bằng cấu hình "Https:Port". */
builder.Services.Configure<Microsoft.AspNetCore.HttpsPolicy.HttpsRedirectionOptions>(o =>
    o.HttpsPort = builder.Configuration.GetValue("Https:Port", 443));

builder.Services.AddControllersWithViews(o =>
{
    // 4.5 (input type=number) phải là 4,5 chứ không phải 45 theo vi-VN
    o.ModelBinderProviders.Insert(0, new InvariantDecimalModelBinderProvider());
});

/* Mặc định HtmlEncoder chỉ cho phép BasicLatin -> mọi chữ tiếng Việt do @Model sinh ra
   bị escape thành &#x1EBF;... (trang phình 3-4 lần, xấu SEO). Mở rộng sang toàn bộ
   Unicode; các ký tự nguy hiểm (<, >, &, ", ') vẫn được escape bình thường. */
builder.Services.AddSingleton<HtmlEncoder>(HtmlEncoder.Create(UnicodeRanges.All));

// Cho phép fetch() gửi token chống CSRF qua header
builder.Services.AddAntiforgery(o => o.HeaderName = "RequestVerificationToken");

var app = builder.Build();

/* Định dạng số/ngày theo vi-VN: 290.000đ thay vì 290,000đ.
   Đặt trước khi xử lý request đầu tiên. */
var viVn = new System.Globalization.CultureInfo("vi-VN");
System.Globalization.CultureInfo.DefaultThreadCurrentCulture = viVn;
System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = viVn;

/* Phải chạy TRƯỚC mọi thứ đọc IP/protocol để RemoteIpAddress và Scheme
   phản ánh đúng client khi có reverse proxy. */
app.UseForwardedHeaders();

/* Không có dòng này thì MỌI URL sai (gõ nhầm, link bị cắt khi gửi qua SMS/Zalo,
   route ràng buộc kiểu {maDatCho:int} không khớp) trả về 404 với thân RỖNG 0 byte
   — người dùng thấy màn hình trắng trơn, không logo, không lối về.
   Đặt trước UseRouting để bắt được cả 404 do routing sinh ra. */
app.UseStatusCodePagesWithReExecute("/Home/TrangLoi", "?ma={0}");

if (!laDev)
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();

    /* http -> https; proxy kết thúc TLS thì dựa vào X-Forwarded-Proto.
       TRỪ /.well-known: đây là đường dẫn Let's Encrypt dùng để xác minh sở hữu
       tên miền qua HTTP. Nếu chuyển hướng luôn sang https thì lúc chưa có
       chứng chỉ, bước xác minh thất bại và KHÔNG BAO GIỜ cấp được chứng chỉ
       (vòng luẩn quẩn: cần https để qua bước cấp https). */
    app.UseWhen(
        ctx => !ctx.Request.Path.StartsWithSegments("/.well-known"),
        nhanh => nhanh.UseHttpsRedirection());
}

/* Cảnh báo cấu hình thanh toán lúc khởi động: production mà thiếu mã cổng
   thì đơn sẽ rơi về cổng giả lập và bị đánh dấu "đã thanh toán" dù không có
   đồng tiền nào chuyển — phải nhìn thấy ngay chứ không im lặng. */
{
    var vnpay = app.Services.GetRequiredService<IOptions<VnPayOptions>>().Value;
    var log = app.Services.GetRequiredService<ILogger<Program>>();

    if (!vnpay.DaCauHinh)
    {
        if (app.Environment.IsDevelopment())
            log.LogWarning("Thanh toán: CHƯA cấu hình VnPay (TmnCode/HashSecret trống) — " +
                           "đang dùng cổng giả lập /thanh-toan/gia-lap.");
        else
            log.LogError("Thanh toán: CHƯA cấu hình VnPay nhưng đang chạy ngoài Development. " +
                         "Cổng giả lập đã bị chặn, khách sẽ không thanh toán được.");
    }
    else
    {
        log.LogInformation("Thanh toán: VNPay đã cấu hình (TmnCode {TmnCode}, {Mode}).",
            vnpay.TmnCode, vnpay.DungCongThat ? "cổng thật" : "giả lập");

        /* Cặp khóa mẫu của tài liệu VNPay. Dùng nó thì cổng luôn trả "Sai chữ ký"
           vì HashSecret không thuộc merchant nào — cảnh báo to để không mất thời
           gian dò lỗi ở chỗ khác. */
        if (vnpay.TmnCode == "EXWUKWOZ"
            || vnpay.HashSecret == "IIPKRJNJZMAYLXWRMURSZCWGRSPPYAJZ")
        {
            log.LogError("Thanh toán: đang dùng cặp khóa MẪU của tài liệu VNPay " +
                         "(TmnCode EXWUKWOZ). Cổng sẽ trả \"Sai chữ ký\" — hãy thay bằng " +
                         "vnp_TmnCode / vnp_HashSecret của merchant sandbox của bạn.");
        }
    }

    /* Khóa ký QR là bí mật: lộ khóa = giả mạo được vé hợp lệ. Khóa ngắn hoặc
       còn chứa chữ "demo" là dấu hiệu chưa đổi từ bản mẫu. */
    var email = app.Services.GetRequiredService<IOptions<EmailOptions>>().Value;
    if (string.IsNullOrWhiteSpace(email.QrSigningKey) || email.QrSigningKey.Length < 32)
        log.LogError("Email:QrSigningKey quá ngắn ({DoDai} ký tự). Dùng khóa ngẫu nhiên ≥ 32 ký tự.",
            email.QrSigningKey?.Length ?? 0);
    else if (email.QrSigningKey.Contains("demo", StringComparison.OrdinalIgnoreCase))
        log.LogWarning("Email:QrSigningKey vẫn là khóa mẫu. Hãy thay bằng khóa ngẫu nhiên dài.");

    // Tài khoản quản trị: fail-closed + không dùng mật khẩu chữ trần
    var admin = app.Services.GetRequiredService<IOptions<AdminOptions>>().Value;
    if (!admin.DaCauHinh)
        log.LogError("Admin: chưa cấu hình TenDangNhap/MatKhauHash — đăng nhập quản trị bị khóa.");
    else if (!admin.DungMatKhauHash)
        log.LogWarning("Admin: đang dùng MatKhau chữ trần. Chuyển sang Admin:MatKhauHash.");

    /* Mọi mốc thời gian nghiệp vụ (chuyến đã chạy chưa, hoàn tiền bao nhiêu)
       tính theo giờ Việt Nam, không theo múi giờ máy chủ. */
    log.LogInformation("Múi giờ nghiệp vụ: {MuiGio} · giờ hiện tại {BayGio:HH:mm dd/MM/yyyy}",
        MuiGio.TenMuiGio, MuiGio.Now);
}

/* Asset tĩnh đã có ?v= (asp-append-version) nên URL đổi mỗi khi file đổi —
   cho phép cache dài hạn. Trước đây chỉ có ETag, nên mỗi lần vào lại site
   trình duyệt vẫn phải hỏi lại máy chủ cho ~20 file. */
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        /* Có ?v=... thì URL là duy nhất cho từng phiên bản file -> cache 1 năm.
           Ảnh không có version (ảnh nhà xe lấy từ DB) chỉ cache 1 ngày, để chủ
           site thay ảnh là khách thấy ngay hôm sau. */
        var coVersion = ctx.Context.Request.Query.ContainsKey("v");
        var headers = ctx.Context.Response.Headers;

        if (!headers.ContainsKey("Cache-Control"))
        {
            headers.CacheControl = coVersion
                ? "public, max-age=31536000, immutable"
                : "public, max-age=86400";
        }
    }
});
app.UseRouting();
app.UseRateLimiter();          // phải sau UseRouting để áp policy theo endpoint
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

// Tạo sẵn thư mục lưu email (chế độ demo)
Directory.CreateDirectory(Path.Combine(app.Environment.ContentRootPath, "App_Data", "emails"));

/* Đảm bảo thư mục chứa key ring Data Protection tồn tại (PersistKeysToFileSystem
   ghi vào đây). Nếu thiếu quyền ghi, khởi động sẽ ném lỗi rõ ràng thay vì âm thầm
   quay lại lưu trong bộ nhớ. */
Directory.CreateDirectory(duongDanKhoa);
app.Services.GetRequiredService<ILogger<Program>>()
    .LogInformation("Data Protection: key ring được lưu tại {DuongDan}", duongDanKhoa);

app.Run();
