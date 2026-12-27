using System.Threading.Channels;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;
using MimeKit.Utils;

namespace BusBooking.Web.Services;

public sealed class EmailOptions
{
    public string Host { get; set; } = "";
    public int Port { get; set; } = 587;
    public string User { get; set; } = "";
    public string Password { get; set; } = "";
    public string SenderName { get; set; } = "BusBooking";
    public string SenderEmail { get; set; } = "no-reply@busbooking.vn";
    public string PublicUrl { get; set; } = "http://localhost:5080";
    public string QrSigningKey { get; set; } = "busbooking-demo-signing-key";
    /// <summary>Thư mục lưu email khi chưa cấu hình SMTP (chế độ demo).</summary>
    public string ThuMucLuu { get; set; } = "App_Data/emails";

    public bool BatSmtp => !string.IsNullOrWhiteSpace(Host);
}

public sealed class VeEmailModel
{
    public required Guid MaVeDienTu { get; init; }
    public required string MaDon { get; init; }
    public required string TenKhachHang { get; init; }
    public required string Email { get; init; }
    public required string TenTuyen { get; init; }
    public required string DiemDi { get; init; }
    public required string DiemDen { get; init; }
    public required DateOnly NgayDi { get; init; }
    public required TimeOnly GioKhoiHanh { get; init; }
    public required string SoGhe { get; init; }
    public required string LoaiXe { get; init; }
    public required string BienSo { get; init; }
    public required decimal GiaVe { get; init; }
    public required string MaQrPayload { get; init; }

    /// <summary>
    /// Số tiền khách còn phải trả cho nhân viên khi lên xe.
    /// 0 = đã thanh toán trực tuyến.
    /// </summary>
    public decimal SoTienChuaThu { get; init; }

    public bool ChuaThanhToan => SoTienChuaThu > 0;
}

/// <summary>Email báo đơn đã bị hủy và số tiền sẽ hoàn.</summary>
public sealed record HuyEmailModel(string Email, string TenKhachHang, string MaDon,
                                   decimal SoTienHoan, string LyDo);

/// <summary>Một việc gửi mail trong hàng đợi: vé điện tử hoặc thông báo hủy.</summary>
public abstract record EmailJob
{
    public sealed record Ve(VeEmailModel Model) : EmailJob;
    public sealed record Huy(HuyEmailModel Model) : EmailJob;
}

/* --------------------------------------------------------------------------- */

public interface IEmailQueue
{
    ValueTask EnqueueAsync(VeEmailModel model, CancellationToken ct = default);
    ValueTask EnqueueHuyAsync(HuyEmailModel model, CancellationToken ct = default);
    ValueTask<EmailJob> DequeueAsync(CancellationToken ct);
}

public sealed class EmailQueue : IEmailQueue
{
    private readonly Channel<EmailJob> _channel =
        Channel.CreateBounded<EmailJob>(new BoundedChannelOptions(500)
        {
            FullMode = BoundedChannelFullMode.Wait
        });

    public ValueTask EnqueueAsync(VeEmailModel model, CancellationToken ct = default)
        => _channel.Writer.WriteAsync(new EmailJob.Ve(model), ct);

    public ValueTask EnqueueHuyAsync(HuyEmailModel model, CancellationToken ct = default)
        => _channel.Writer.WriteAsync(new EmailJob.Huy(model), ct);

    public ValueTask<EmailJob> DequeueAsync(CancellationToken ct)
        => _channel.Reader.ReadAsync(ct);
}

/* --------------------------------------------------------------------------- */

public interface IEmailService
{
    Task<string?> GuiVeDienTuAsync(VeEmailModel model, CancellationToken ct = default);

    /// <summary>Báo khách đơn đã bị hủy và số tiền sẽ hoàn.</summary>
    Task GuiEmailHuyAsync(string email, string tenKhachHang, string maDon,
                          decimal soTienHoan, string lyDo, CancellationToken ct = default);
}

public sealed class EmailService : IEmailService
{
    private readonly EmailOptions _opt;
    private readonly QrCodeService _qr;
    private readonly IWebHostEnvironment _env;
    private readonly ILogger<EmailService> _log;

    public EmailService(IOptions<EmailOptions> opt, QrCodeService qr,
                        IWebHostEnvironment env, ILogger<EmailService> log)
    {
        _opt = opt.Value;
        _qr = qr;
        _env = env;
        _log = log;
    }

    /// <returns>Đường dẫn file nếu lưu xuống đĩa (chế độ demo), null nếu đã gửi SMTP.</returns>
    public async Task<string?> GuiVeDienTuAsync(VeEmailModel m, CancellationToken ct = default)
    {
        var qrBytes = _qr.TaoPng(m.MaQrPayload);
        var cid = $"qr-{Guid.NewGuid():N}@busbooking";
        var html = TaoHtml(m, $"cid:{cid}");

        if (!_opt.BatSmtp)
        {
            // ---- CHẾ ĐỘ DEMO: lưu email ra file để xem được ngay ----
            var thuMuc = Path.Combine(_env.ContentRootPath, _opt.ThuMucLuu);
            Directory.CreateDirectory(thuMuc);

            var htmlFile = Path.Combine(thuMuc, $"{m.MaDon}.html");
            await File.WriteAllTextAsync(htmlFile,
                html.Replace($"cid:{cid}", $"data:image/png;base64,{Convert.ToBase64String(qrBytes)}"),
                ct);

            await File.WriteAllBytesAsync(Path.Combine(thuMuc, $"{m.MaDon}-qr.png"), qrBytes, ct);

            _log.LogInformation("Chưa cấu hình SMTP - đã lưu email vé {MaDon} vào {File}", m.MaDon, htmlFile);
            return htmlFile;
        }

        if (string.IsNullOrWhiteSpace(m.Email))
        {
            _log.LogWarning("Vé {MaDon} không có email - bỏ qua", m.MaDon);
            return null;
        }

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(_opt.SenderName, _opt.SenderEmail));
        message.To.Add(new MailboxAddress(m.TenKhachHang, m.Email));
        message.Subject = $"[BusBooking] Vé điện tử {m.MaDon} - {m.TenTuyen}";
        message.MessageId = MimeUtils.GenerateMessageId();

        var builder = new BodyBuilder { HtmlBody = html };

        // Nhúng QR bằng linked resource (cid:) - không bị chặn ảnh, không lộ vé ra Internet
        var qrPart = builder.LinkedResources.Add("qr-ve.png", qrBytes, new ContentType("image", "png"));
        qrPart.ContentId = cid;
        builder.Attachments.Add($"Ve-{m.MaDon}.png", qrBytes, new ContentType("image", "png"));

        message.Body = builder.ToMessageBody();

        using var smtp = new SmtpClient();
        await smtp.ConnectAsync(_opt.Host, _opt.Port, SecureSocketOptions.StartTls, ct);
        await smtp.AuthenticateAsync(_opt.User, _opt.Password, ct);
        await smtp.SendAsync(message, ct);
        await smtp.DisconnectAsync(true, ct);

        _log.LogInformation("Đã gửi vé {MaDon} tới {Email}", m.MaDon, m.Email);
        return null;
    }

    public async Task GuiEmailHuyAsync(string email, string tenKhachHang, string maDon,
                                       decimal soTienHoan, string lyDo,
                                       CancellationToken ct = default)
    {
        var html = TaoHtmlHuy(tenKhachHang, maDon, soTienHoan, lyDo);

        if (!_opt.BatSmtp)
        {
            var thuMuc = Path.Combine(_env.ContentRootPath, _opt.ThuMucLuu);
            Directory.CreateDirectory(thuMuc);
            await File.WriteAllTextAsync(Path.Combine(thuMuc, $"{maDon}-huy.html"), html, ct);
            _log.LogInformation("Chưa cấu hình SMTP - đã lưu email hủy đơn {MaDon}", maDon);
            return;
        }

        if (string.IsNullOrWhiteSpace(email))
        {
            _log.LogWarning("Đơn {MaDon} không có email - bỏ qua email hủy", maDon);
            return;
        }

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(_opt.SenderName, _opt.SenderEmail));
        message.To.Add(new MailboxAddress(tenKhachHang, email));
        message.Subject = $"[BusBooking] Đã hủy đơn {maDon}";
        message.MessageId = MimeUtils.GenerateMessageId();
        message.Body = new BodyBuilder { HtmlBody = html }.ToMessageBody();

        using var smtp = new SmtpClient();
        await smtp.ConnectAsync(_opt.Host, _opt.Port, SecureSocketOptions.StartTls, ct);
        await smtp.AuthenticateAsync(_opt.User, _opt.Password, ct);
        await smtp.SendAsync(message, ct);
        await smtp.DisconnectAsync(true, ct);

        _log.LogInformation("Đã gửi email hủy đơn {MaDon} tới {Email}", maDon, email);
    }

    /// <summary>
    /// Encode trước khi chèn vào HTML email. Tên khách và lý do hủy do người
    /// dùng nhập; không encode thì một cái tên chứa thẻ HTML sẽ được render
    /// trong email (và trong trang xem email ở chế độ demo).
    /// </summary>
    private static string Ma(string? s) => System.Net.WebUtility.HtmlEncode(s ?? "");

    private static string TaoHtmlHuy(string tenKhachHang, string maDon,
                                     decimal soTienHoan, string lyDo) => $"""
        <!DOCTYPE html>
        <html lang="vi"><head><meta charset="utf-8" /></head>
        <body style="margin:0;padding:24px;background:#eef2f7;
                     font-family:'Segoe UI',Roboto,Arial,sans-serif;color:#0f172a;">
          <table role="presentation" width="100%" cellpadding="0" cellspacing="0">
            <tr><td align="center">
              <table role="presentation" width="600" cellpadding="0" cellspacing="0"
                     style="background:#fff;border-radius:18px;overflow:hidden;
                            box-shadow:0 10px 40px rgba(15,23,42,.10);">
                <tr><td style="background:#0f2c4d;padding:28px 34px;">
                  <div style="color:#fff;font-size:19px;font-weight:700;">BusBooking</div>
                  <div style="color:#8fb3d9;font-size:13px;margin-top:4px;">Thông báo hủy đơn</div>
                </td></tr>
                <tr><td style="padding:30px 34px 10px;">
                  <p style="font-size:16px;margin:0 0 10px;">Xin chào <b>{Ma(tenKhachHang)}</b>,</p>
                  <p style="font-size:14px;color:#475569;line-height:1.7;margin:0;">
                    Đơn <b>{maDon}</b> đã được hủy. Lý do: {Ma(lyDo)}.</p>
                </td></tr>
                <tr><td style="padding:10px 34px 30px;">
                  <div style="background:#fff7ed;border:1px solid #fed7aa;border-radius:12px;
                              padding:16px 18px;font-size:14px;color:#9a3412;">
                    Số tiền hoàn dự kiến: <b>{soTienHoan:N0} đ</b><br />
                    <span style="font-size:12.5px;color:#7c2d12;">
                      Tiền về tài khoản thanh toán trong 3–5 ngày làm việc.</span>
                  </div>
                </td></tr>
                <tr><td style="background:#f8fafc;padding:18px 34px;border-top:1px solid #e2e8f0;">
                  <p style="font-size:12px;color:#64748b;margin:0;">
                    Nếu cần hỗ trợ, vui lòng trả lời email này kèm mã đơn ở trên.</p>
                </td></tr>
              </table>
            </td></tr>
          </table>
        </body></html>
        """;

    private static string TaoHtml(VeEmailModel m, string qrSrc)
    {
        // Đơn trả tiền tại xe: đổi lời chào và chèn khung nhắc trả tiền
        var tieuDePhu = m.ChuaThanhToan ? "Xác nhận giữ chỗ" : "Xác nhận đặt vé thành công";

        var loiChao = m.ChuaThanhToan
            ? $"""
              <p style="font-size:16px;margin:0 0 10px;">Xin chào <b>{Ma(m.TenKhachHang)}</b>,</p>
              <p style="font-size:14px;color:#475569;line-height:1.7;margin:0;">
                Chỗ của bạn đã được giữ. <b>Bạn chưa thanh toán</b> — vui lòng trả
                <b style="color:#b45309;">{m.SoTienChuaThu:N0} đ</b> cho nhân viên khi lên xe
                và xuất trình mã QR dưới đây.</p>
              """
            : $"""
              <p style="font-size:16px;margin:0 0 10px;">Xin chào <b>{Ma(m.TenKhachHang)}</b>,</p>
              <p style="font-size:14px;color:#475569;line-height:1.7;margin:0;">
                Thanh toán của bạn đã được xác nhận. Vui lòng xuất trình mã QR dưới đây
                khi lên xe. Chúc bạn có chuyến đi tốt đẹp.</p>
              """;

        var khungChuaThu = m.ChuaThanhToan
            ? $"""
                <tr><td style="padding:0 34px 6px;">
                  <div style="background:#fffbeb;border:1px solid #fcd34d;border-radius:12px;
                              padding:14px 18px;font-size:13.5px;color:#92400e;line-height:1.6;">
                    <b>CHƯA THANH TOÁN</b> · cần trả <b>{m.SoTienChuaThu:N0} đ</b> khi lên xe.
                    Vé chỉ có hiệu lực sau khi nhân viên thu đủ tiền.
                  </div>
                </td></tr>
              """
            : "";

        var nhanTongTien = m.ChuaThanhToan ? "Cần trả khi lên xe" : "Tổng tiền";

        return $"""
        <!DOCTYPE html>
        <html lang="vi"><head><meta charset="utf-8" /></head>
        <body style="margin:0;padding:24px;background:#eef2f7;
                     font-family:'Segoe UI',Roboto,Arial,sans-serif;color:#0f172a;">
          <table role="presentation" width="100%" cellpadding="0" cellspacing="0">
            <tr><td align="center">
              <table role="presentation" width="600" cellpadding="0" cellspacing="0"
                     style="background:#fff;border-radius:18px;overflow:hidden;
                            box-shadow:0 10px 40px rgba(15,23,42,.10);">

                <tr><td style="background:#0f2c4d;padding:28px 34px;">
                  <div style="color:#fff;font-size:19px;font-weight:700;letter-spacing:-.01em;">
                    BusBooking</div>
                  <div style="color:#8fb3d9;font-size:13px;margin-top:4px;">
                    {tieuDePhu}</div>
                </td></tr>

                <tr><td style="padding:30px 34px 6px;">
                  {loiChao}
                </td></tr>

                {khungChuaThu}

                <tr><td style="padding:20px 34px;">
                  <table role="presentation" width="100%" cellpadding="0" cellspacing="0"
                         style="border:1px solid #e2e8f0;border-radius:14px;">
                    <tr><td style="padding:16px 20px;border-bottom:1px dashed #e2e8f0;
                                   background:#f8fafc;">
                      <span style="font-size:11px;color:#64748b;letter-spacing:.08em;">MÃ ĐƠN</span><br />
                      <b style="font-size:17px;letter-spacing:.05em;color:#0f2c4d;">{m.MaDon}</b>
                    </td></tr>
                    <tr><td style="padding:18px 20px;">
                      <table role="presentation" width="100%" cellpadding="0" cellspacing="0"
                             style="font-size:14px;line-height:1.95;">
                        <tr><td style="color:#64748b;width:120px;">Tuyến</td>
                            <td><b>{m.TenTuyen}</b></td></tr>
                        <tr><td style="color:#64748b;">Khởi hành</td>
                            <td><b>{m.GioKhoiHanh:HH\:mm} · {m.NgayDi:dd/MM/yyyy}</b></td></tr>
                        <tr><td style="color:#64748b;">Điểm đi</td><td>{m.DiemDi}</td></tr>
                        <tr><td style="color:#64748b;">Điểm đến</td><td>{m.DiemDen}</td></tr>
                        <tr><td style="color:#64748b;">Ghế</td>
                            <td><b style="color:#d63f1b;font-size:16px;">{m.SoGhe}</b></td></tr>
                        <tr><td style="color:#64748b;">Xe</td><td>{m.LoaiXe} · {m.BienSo}</td></tr>
                        <tr><td style="color:#64748b;">{nhanTongTien}</td>
                            <td><b>{m.GiaVe:N0} đ</b></td></tr>
                      </table>
                    </td></tr>
                  </table>
                </td></tr>

                <tr><td align="center" style="padding:6px 34px 26px;">
                  <img src="{qrSrc}" width="180" height="180" alt="Mã QR vé điện tử"
                       style="display:block;border:8px solid #f8fafc;border-radius:14px;" />
                  <div style="font-size:12px;color:#64748b;margin-top:12px;">
                    Quét mã tại quầy hoặc khi lên xe để soát vé</div>
                </td></tr>

                <tr><td style="background:#f8fafc;padding:18px 34px;border-top:1px solid #e2e8f0;">
                  <p style="font-size:12px;color:#64748b;line-height:1.7;margin:0;">
                    Vui lòng có mặt tại bến trước giờ khởi hành 15 phút.
                    Vé đã thanh toán không hoàn lại sau khi xe xuất bến.</p>
                </td></tr>

              </table>
            </td></tr>
          </table>
        </body></html>
        """;
    }
}

/* --------------------------------------------------------------------------- */

public sealed class EmailWorker : BackgroundService
{
    private readonly IEmailQueue _queue;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<EmailWorker> _log;

    public EmailWorker(IEmailQueue queue, IServiceScopeFactory scopeFactory,
                       ILogger<EmailWorker> log)
    {
        _queue = queue;
        _scopeFactory = scopeFactory;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            EmailJob job;
            try { job = await _queue.DequeueAsync(stoppingToken); }
            catch (OperationCanceledException) { break; }

            var moTa = job switch
            {
                EmailJob.Ve v => $"vé {v.Model.MaDon}",
                EmailJob.Huy h => $"hủy đơn {h.Model.MaDon}",
                _ => "?"
            };

            for (var lan = 1; lan <= 3; lan++)
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var email = scope.ServiceProvider.GetRequiredService<IEmailService>();

                    switch (job)
                    {
                        case EmailJob.Ve v:
                            await email.GuiVeDienTuAsync(v.Model, stoppingToken);
                            break;

                        case EmailJob.Huy h:
                            await email.GuiEmailHuyAsync(h.Model.Email, h.Model.TenKhachHang,
                                h.Model.MaDon, h.Model.SoTienHoan, h.Model.LyDo, stoppingToken);
                            break;
                    }

                    break;
                }
                catch (Exception ex) when (lan < 3)
                {
                    _log.LogWarning(ex, "Gửi mail {MoTa} thất bại (lần {Lan})", moTa, lan);
                    await Task.Delay(TimeSpan.FromSeconds(Math.Pow(3, lan)), stoppingToken);
                }
                catch (Exception ex)
                {
                    _log.LogError(ex, "KHÔNG gửi được mail {MoTa}", moTa);
                }
            }
        }
    }
}
