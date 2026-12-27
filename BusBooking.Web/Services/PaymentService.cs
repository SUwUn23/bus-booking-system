using BusBooking.Web.Data;
using BusBooking.Web.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BusBooking.Web.Services;

public interface IPaymentService
{
    /// <summary>Tạo bản ghi thanh toán và trả về URL để redirect (VNPay hoặc cổng giả lập).</summary>
    /// <param name="maKhachHang">Chủ đơn đang đăng nhập - dùng để chặn thanh toán hộ đơn người khác.</param>
    Task<(bool Ok, string? Url, string? Loi)> TaoUrlThanhToanAsync(
        int maDatCho, int maKhachHang, string ip, CancellationToken ct = default);

    /// <summary>Xử lý kết quả VNPay trả về (dùng chung cho ReturnUrl và IPN).</summary>
    /// <param name="ip">IP khách, dùng nếu phải tự hoàn tiền khi ghế đã bị nhả.</param>
    Task<KetQuaThanhToanVm> XuLyKetQuaVnPayAsync(
        IReadOnlyDictionary<string, string> query, CancellationToken ct = default,
        string? ip = null);

    /// <summary>Cổng thanh toán giả lập (khi chưa có tài khoản VNPay sandbox).</summary>
    Task<KetQuaThanhToanVm> GiaLapAsync(string maGiaoDich, bool thanhCong,
                                        CancellationToken ct = default, string? ip = null);

    Task<KetQuaThanhToanVm> KetQuaTheoDonAsync(int maDatCho, CancellationToken ct = default);
    Task GuiEmailVeAsync(int maDatCho, CancellationToken ct = default);

    /// <summary>
    /// Hoàn tiền qua cổng thanh toán cho một đơn đã thu tiền.
    /// Gọi API hoàn tiền của VNPay; chỉ khi cổng xác nhận mới đánh dấu
    /// giao dịch là "đã hoàn" trong CSDL.
    /// </summary>
    Task<KetQuaCongThanhToan> HoanTienAsync(int maDatCho, string ip,
                                            CancellationToken ct = default);
}

public sealed class PaymentService : IPaymentService
{
    /// <summary>
    /// Nội dung đánh dấu giao dịch bị huỷ vì khách tạo link thanh toán mới.
    /// Là hằng số (không phải chuỗi rải rác) vì <see cref="CapNhatAsync"/> phải
    /// đọc lại đúng giá trị này để phân biệt "huỷ do link mới" với "VNPay báo
    /// thất bại" — hai thứ cùng dùng TrangThai = 2.
    /// </summary>
    private const string ThongDiepHuyLinkMoi = "Hủy do tạo link thanh toán mới";

    private readonly AppDbContext _db;
    private readonly VnPayOptions _vnpay;
    private readonly EmailOptions _emailOpt;
    private readonly IEmailQueue _emailQueue;
    private readonly QrCodeService _qr;
    private readonly IVnPayClient _vnpayClient;
    private readonly ILogger<PaymentService> _log;

    public PaymentService(AppDbContext db, IOptions<VnPayOptions> vnpay,
                          IOptions<EmailOptions> emailOpt, IEmailQueue emailQueue,
                          QrCodeService qr, IVnPayClient vnpayClient,
                          ILogger<PaymentService> log)
    {
        _db = db;
        _vnpay = vnpay.Value;
        _emailOpt = emailOpt.Value;
        _emailQueue = emailQueue;
        _qr = qr;
        _vnpayClient = vnpayClient;
        _log = log;
    }

    /* =====================================================================
       BƯỚC 1: TẠO URL THANH TOÁN
       ===================================================================== */
    public async Task<(bool Ok, string? Url, string? Loi)> TaoUrlThanhToanAsync(
        int maDatCho, int maKhachHang, string ip, CancellationToken ct = default)
    {
        // Lọc theo cả MaKhachHang: người khác không thể thanh toán / xem đơn này
        var don = await _db.DatChos.AsNoTracking()
            .FirstOrDefaultAsync(x => x.MaDatCho == maDatCho && x.MaKhachHang == maKhachHang, ct);

        if (don is null) return (false, null, "Không tìm thấy đơn hàng của bạn.");
        if (don.TrangThai == 1) return (false, null, "Đơn hàng đã được thanh toán.");
        if (don.TrangThai is 2 or 3) return (false, null, "Đơn hàng đã bị hủy hoặc hết hạn.");
        if (don.HetHanThanhToan is not null && don.HetHanThanhToan < MuiGio.Now)
            return (false, null, "Đơn hàng đã hết hạn giữ chỗ. Vui lòng đặt lại.");

        /* Chỉ để một link thanh toán sống tại một thời điểm: các link cũ còn
           treo bị hủy, tránh việc khách dùng link cũ (số tiền cũ) sau khi đổi mã. */
        await _db.ThanhToans
            .Where(t => t.MaDatCho == don.MaDatCho && t.TrangThai == 0)
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.TrangThai, (byte)2)
                .SetProperty(t => t.ThongDiep, ThongDiepHuyLinkMoi), ct);

        // Mỗi lần thanh toán phải có mã giao dịch mới (vnp_TxnRef là duy nhất)
        var txnRef = $"{don.MaCode}_{MuiGio.Now:yyyyMMddHHmmssfff}";

        _db.ThanhToans.Add(new ThanhToan
        {
            MaDatCho = don.MaDatCho,
            PhuongThuc = "VNPAY",
            SoTien = don.TongTien,
            MaGiaoDich = txnRef,
            TrangThai = 0,
            ThoiGianTao = MuiGio.Now
        });
        await _db.SaveChangesAsync(ct);

        // Chưa cấu hình cổng thật -> dùng cổng giả lập để luồng vẫn chạy được end-to-end
        if (!_vnpay.DungCongThat)
            return (true, $"/thanh-toan/gia-lap?ref={Uri.EscapeDataString(txnRef)}", null);

        var vnpay = new VnPayLibrary();
        vnpay.AddRequestData("vnp_Version", _vnpay.Version);
        vnpay.AddRequestData("vnp_Command", "pay");
        vnpay.AddRequestData("vnp_TmnCode", _vnpay.TmnCode);

        // BẮT BUỘC nhân 100
        vnpay.AddRequestData("vnp_Amount", ((long)(don.TongTien * 100)).ToString());

        // Link thanh toán không được sống lâu hơn thời gian giữ ghế, nếu không
        // khách trả tiền xong thì ghế đã bị nhả từ trước.
        var hetHan = don.HetHanThanhToan is { } h && h > MuiGio.Now
            ? h
            : MuiGio.Now.AddMinutes(_vnpay.ExpireMinutes);

        vnpay.AddRequestData("vnp_CreateDate", MuiGio.Now.ToString("yyyyMMddHHmmss"));
        vnpay.AddRequestData("vnp_ExpireDate", hetHan.ToString("yyyyMMddHHmmss"));
        vnpay.AddRequestData("vnp_CurrCode", _vnpay.CurrCode);
        vnpay.AddRequestData("vnp_IpAddr", ip);
        vnpay.AddRequestData("vnp_Locale", _vnpay.Locale);

        // VNPay từ chối OrderInfo có dấu tiếng Việt -> bỏ dấu trước khi ký
        vnpay.AddRequestData("vnp_OrderInfo", VnPayLibrary.BoDau($"Thanh toan ve xe don {don.MaCode}"));

        vnpay.AddRequestData("vnp_OrderType", "other");
        vnpay.AddRequestData("vnp_ReturnUrl", _vnpay.ReturnUrl);
        vnpay.AddRequestData("vnp_TxnRef", txnRef);

        var url = vnpay.CreateRequestUrl(_vnpay.BaseUrl, _vnpay.HashSecret);

        /* Log URL đầy đủ (đã ký) ở mức Debug: khi VNPay trả "Sai chữ ký" thì đây
           là thứ duy nhất giúp đối chiếu — xem đúng TmnCode, đúng tham số, đúng
           chuỗi đã ký hay không. Không chứa HashSecret nên an toàn để ghi log. */
        _log.LogInformation("Chuyển hướng VNPay đơn {MaDon} (TmnCode {TmnCode})",
            don.MaCode, _vnpay.TmnCode);
        _log.LogDebug("URL thanh toán đơn {MaDon}: {Url}", don.MaCode, url);

        return (true, url, null);
    }

    /* =====================================================================
       BƯỚC 2: XỬ LÝ KẾT QUẢ
       ===================================================================== */
    public async Task<KetQuaThanhToanVm> XuLyKetQuaVnPayAsync(
        IReadOnlyDictionary<string, string> query, CancellationToken ct = default,
        string? ip = null)
    {
        if (!VnPayLibrary.ValidateSignature(query, _vnpay.HashSecret, out var loi))
        {
            _log.LogWarning("VNPay: {Loi}", loi);
            return new KetQuaThanhToanVm(false, "Chữ ký không hợp lệ. Giao dịch bị từ chối.",
                null, 0, null);
        }

        var txnRef = query.GetValueOrDefault("vnp_TxnRef") ?? "";
        var responseCode = query.GetValueOrDefault("vnp_ResponseCode") ?? "99";
        var transStatus = query.GetValueOrDefault("vnp_TransactionStatus") ?? responseCode;

        var tt = await _db.ThanhToans.Include(x => x.DatCho)
            .FirstOrDefaultAsync(x => x.MaGiaoDich == txnRef, ct);

        if (tt is null)
            return new KetQuaThanhToanVm(false, "Không tìm thấy giao dịch.", null, 0, txnRef);

        /* Đối chiếu số tiền với CẢ bản ghi thanh toán VÀ tổng tiền hiện tại của đơn.
           Nếu khách đổi/bỏ mã giảm giá sau khi tạo link, TongTien đã khác
           vnp_Amount của link cũ -> từ chối, tránh trả thiếu tiền. */
        var vnpAmount = long.TryParse(query.GetValueOrDefault("vnp_Amount"), out var a) ? a / 100 : -1;
        if (vnpAmount != (long)tt.SoTien || vnpAmount != (long)tt.DatCho.TongTien)
        {
            _log.LogWarning("Lệch số tiền đơn {TxnRef}: VNPay {Vnp}, ThanhToan {Tt}, Don {Don}",
                txnRef, vnpAmount, tt.SoTien, tt.DatCho.TongTien);
            return new KetQuaThanhToanVm(false,
                "Số tiền không khớp với đơn hàng hiện tại. Giao dịch bị từ chối.",
                tt.DatCho.MaCode, tt.SoTien, txnRef);
        }

        var raw = string.Join("&", query.Select(kv => $"{kv.Key}={kv.Value}"));

        return await CapNhatAsync(tt,
            thanhCong: responseCode == "00" && transStatus == "00",
            maPhanHoi: responseCode,
            maGiaoDichNH: query.GetValueOrDefault("vnp_TransactionNo"),
            nganHang: query.GetValueOrDefault("vnp_BankCode"),
            raw: raw, ct: ct, ip: ip);
    }

    public async Task<KetQuaThanhToanVm> GiaLapAsync(string maGiaoDich, bool thanhCong,
                                                     CancellationToken ct = default,
                                                     string? ip = null)
    {
        var tt = await _db.ThanhToans.Include(x => x.DatCho)
            .FirstOrDefaultAsync(x => x.MaGiaoDich == maGiaoDich, ct);

        if (tt is null)
            return new KetQuaThanhToanVm(false, "Không tìm thấy giao dịch.", null, 0, maGiaoDich);

        return await CapNhatAsync(tt, thanhCong,
            maPhanHoi: thanhCong ? "00" : "24",
            maGiaoDichNH: thanhCong ? "DEMO" + MuiGio.Now.ToString("HHmmss") : null,
            nganHang: "DEMO",
            raw: $"demo=1&txnRef={maGiaoDich}&ketQua={(thanhCong ? "success" : "cancel")}",
            ct: ct, ip: ip);
    }

    /// <summary>
    /// Cập nhật CÓ ĐIỀU KIỆN (idempotent). ReturnUrl và IPN có thể về cùng lúc:
    /// chỉ một bên nhận affected = 1, bên còn lại đọc lại kết quả.
    /// Trigger TR_ThanhToan_CapNhatDonHang sẽ tự chuyển đơn + vé.
    /// </summary>
    private async Task<KetQuaThanhToanVm> CapNhatAsync(
        ThanhToan tt, bool thanhCong, string maPhanHoi, string? maGiaoDichNH,
        string? nganHang, string raw, CancellationToken ct, string? ip)
    {
        var maDon = tt.DatCho.MaCode;
        var maDatCho = tt.MaDatCho;
        var soTien = tt.SoTien;
        var maGiaoDich = tt.MaGiaoDich;

        /* Giao dịch đã chốt từ trước. Nhưng "đã huỷ" có hai nguồn gốc khác nhau:
             (a) VNPay báo thất bại  -> không có đồng nào, bỏ qua;
             (b) hệ thống tự huỷ vì khách bấm thanh toán lần nữa và tạo link mới.

           Với (b), link CŨ VẪN SỐNG ở phía VNPay — mình huỷ bản ghi trong CSDL
           chứ không thu hồi được link đã phát hành. Khách hoàn toàn có thể trả
           tiền qua link đó. Nếu bỏ qua, tiền vào mà không có vé và cũng không
           ai biết để hoàn — đúng loại lỗi mất tiền âm thầm.

           Điều kiện nhận: số tiền đã khớp (kiểm ở XuLyKetQuaVnPayAsync, so với
           cả bản ghi thanh toán lẫn tổng tiền đơn) và đơn còn giữ đủ ghế (kiểm
           ngay dưới). Không đủ ghế thì rơi vào nhánh ghi nhận + hoàn tiền. */
        var biHuyDoLinkMoi = tt.TrangThai == 2
                             && string.Equals(tt.ThongDiep, ThongDiepHuyLinkMoi,
                                              StringComparison.Ordinal);

        if (tt.TrangThai != 0 && !(thanhCong && biHuyDoLinkMoi))
        {
            return new KetQuaThanhToanVm(
                tt.TrangThai == 1,
                tt.TrangThai == 1 ? "Giao dịch đã được xác nhận trước đó." : "Giao dịch đã thất bại trước đó.",
                maDon, soTien, maGiaoDich, DaXuLy: true);
        }

        if (thanhCong && biHuyDoLinkMoi)
        {
            _log.LogWarning(
                "Đơn {MaDon}: khách trả tiền qua link CŨ đã bị thay thế ({TxnRef}) — kiểm ghế rồi xử lý.",
                maDon, maGiaoDich);
        }

        /* ---- CHỐT CHẶN: thu tiền nhưng không còn ghế ----
           Đơn có thể đã hết hạn giữ chỗ và bị job nhả ghế trước khi VNPay báo
           thành công. Nếu vẫn đánh dấu "đã thanh toán" thì khách mất tiền mà
           không có vé. Kiểm tra ghế TRƯỚC khi cập nhật thanh toán:
             - Còn giữ đủ ghế -> xác nhận bình thường.
             - Không còn giữ  -> chốt đơn ở trạng thái hết hạn (để trigger
               không phục hồi đơn), ghi nhận tiền đã thu, rồi hoàn tiền ngay. */
        var gheConGiu = !thanhCong || await DonConGiuDuGheAsync(maDatCho, ct);

        if (thanhCong && !gheConGiu)
        {
            await _db.DatChos
                .Where(x => x.MaDatCho == maDatCho && x.TrangThai == 0)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.TrangThai, (byte)3)
                    .SetProperty(x => x.NgayCapNhat, MuiGio.Now), ct);

            _log.LogWarning("Đơn {MaDon}: thanh toán đến sau khi ghế đã bị nhả — sẽ hoàn tiền.", maDon);
        }

        var affected = await _db.ThanhToans
            .Where(x => x.MaThanhToan == tt.MaThanhToan
                        && (biHuyDoLinkMoi ? x.TrangThai == 2 : x.TrangThai == 0))
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.TrangThai, thanhCong ? (byte)1 : (byte)2)
                .SetProperty(x => x.MaPhanHoi, maPhanHoi)
                .SetProperty(x => x.MaGiaoDichNH, maGiaoDichNH)
                .SetProperty(x => x.MaNganHang, nganHang)
                .SetProperty(x => x.ThoiGianTT, thanhCong ? MuiGio.Now : (DateTime?)null)
                .SetProperty(x => x.ThongDiep, VnPayResponseCode.MoTa(maPhanHoi))
                .SetProperty(x => x.DuLieuTho, raw), ct);

        if (affected == 0)
        {
            var lai = await _db.ThanhToans.AsNoTracking()
                .FirstAsync(x => x.MaThanhToan == tt.MaThanhToan, ct);

            return new KetQuaThanhToanVm(lai.TrangThai == 1,
                lai.TrangThai == 1 ? "Giao dịch đã được xác nhận." : "Giao dịch không thành công.",
                maDon, lai.SoTien, maGiaoDich, DaXuLy: true);
        }

        if (thanhCong && !gheConGiu)
        {
            /* Tiền đã vào: hoàn ngay toàn bộ. HoanTienAsync đọc lại CSDL nên
               phải xóa change tracker để không thấy trạng thái cũ. */
            _db.ChangeTracker.Clear();

            var hoan = await HoanTienAsync(maDatCho, ip ?? "127.0.0.1", ct);

            _log.LogWarning("Hoàn tiền tự động đơn {MaDon}: Ok={Ok} - {Msg}",
                maDon, hoan.Ok, hoan.ThongDiep);

            return new KetQuaThanhToanVm(false,
                "Thanh toán đã được ghi nhận nhưng ghế không còn giữ được vì đơn đã hết hạn. " +
                (hoan.Ok
                    ? $"Hệ thống đã tự động hoàn lại {soTien:N0}đ."
                    : "Hệ thống sẽ hoàn tiền cho bạn trong 3–5 ngày làm việc."),
                maDon, soTien, maGiaoDich, DaXuLy: true);
        }

        if (thanhCong)
        {
            /* Nhận tiền qua link CŨ thì phải huỷ các link còn treo của cùng đơn.
               Không huỷ thì khách mở link mới (vẫn đang chờ) và trả thêm lần nữa
               — mất tiền hai lần cho một chỗ ngồi. */
            if (biHuyDoLinkMoi)
            {
                var daHuy = await _db.ThanhToans
                    .Where(x => x.MaDatCho == maDatCho && x.TrangThai == 0
                                && x.MaThanhToan != tt.MaThanhToan)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(x => x.TrangThai, (byte)2)
                        .SetProperty(x => x.ThongDiep, "Hủy do đơn đã được trả qua link khác"), ct);

                if (daHuy > 0)
                    _log.LogInformation("Đơn {MaDon}: huỷ {So} link thanh toán còn treo sau khi nhận tiền qua link cũ.",
                        maDon, daHuy);
            }

            _log.LogInformation("Thanh toán THÀNH CÔNG đơn {MaDon} - {SoTien:N0} đ", maDon, soTien);
            await GuiEmailVeAsync(maDatCho, ct);
        }
        else
        {
            _log.LogInformation("Thanh toán THẤT BẠI đơn {MaDon}: {Code}", maDon, maPhanHoi);
        }

        return new KetQuaThanhToanVm(thanhCong,
            // Vé được đẩy vào hàng đợi nên chưa gửi xong tại thời điểm trả về.
            thanhCong ? "Thanh toán thành công! Vé điện tử sẽ được gửi tới email của bạn."
                      : VnPayResponseCode.MoTa(maPhanHoi),
            maDon, soTien, maGiaoDich);
    }

    /// <summary>
    /// Đơn còn giữ đủ ghế để phục vụ hay không: mọi vé chờ thanh toán phải
    /// đang ứng với một ghế TrangThai = 1, chưa quá hạn giữ và chưa bị đơn khác giữ.
    /// </summary>
    private async Task<bool> DonConGiuDuGheAsync(int maDatCho, CancellationToken ct)
    {
        var don = await _db.DatChos.AsNoTracking()
            .FirstOrDefaultAsync(x => x.MaDatCho == maDatCho, ct);

        if (don is null) return false;
        if (don.TrangThai is 2 or 3) return false;      // đã hủy / hết hạn

        var dsVe = await _db.Ves.AsNoTracking()
            .Where(v => v.MaDatCho == maDatCho && v.TrangThai == 0)
            .Select(v => new { v.MaChuyen, v.MaGhe })
            .ToListAsync(ct);

        if (dsVe.Count == 0) return false;              // không còn vé chờ thanh toán

        var now = MuiGio.Now;

        foreach (var ve in dsVe)
        {
            var ghe = await _db.ChuyenXeGhes.AsNoTracking()
                .FirstOrDefaultAsync(x => x.MaChuyen == ve.MaChuyen && x.MaGhe == ve.MaGhe, ct);

            if (ghe is null || ghe.TrangThai != 1) return false;                 // đã bị nhả/bán
            if (ghe.MaDatChoGiu is { } giu && giu != maDatCho) return false;     // người khác giữ
            if (ghe.HetHanGiu is { } hetHan && hetHan < now) return false;       // quá hạn giữ
        }

        return true;
    }

    public async Task<KetQuaThanhToanVm> KetQuaTheoDonAsync(int maDatCho, CancellationToken ct = default)
    {
        var don = await _db.DatChos.AsNoTracking()
            .FirstOrDefaultAsync(x => x.MaDatCho == maDatCho, ct);

        if (don is null) return new KetQuaThanhToanVm(false, "Không tìm thấy đơn hàng.", null, 0, null);

        return new KetQuaThanhToanVm(
            // Đơn thu tại xe vẫn là đơn thành công (khách chắc chắn có chỗ), chỉ chưa thu tiền
            don.TrangThai is TrangThaiDon.DaThanhToan or TrangThaiDon.ChoThuTaiXe,
            don.TrangThai switch
            {
                TrangThaiDon.DaThanhToan => "Đơn hàng đã được thanh toán.",
                TrangThaiDon.DaHuy => "Đơn hàng đã bị hủy.",
                TrangThaiDon.HetHan => "Đơn hàng đã hết hạn giữ chỗ.",
                TrangThaiDon.ChoThuTaiXe =>
                    $"Đặt chỗ thành công. Vui lòng trả {don.TongTien:N0}đ cho nhân viên khi lên xe.",
                TrangThaiDon.KhongDen => "Đơn hàng đã bị đánh dấu khách không đến.",
                _ => "Đơn hàng đang chờ thanh toán."
            },
            don.MaCode, don.TongTien, null, DaXuLy: don.TrangThai != TrangThaiDon.ChoThanhToan);
    }

    /* =====================================================================
       HOÀN TIỀN — gọi API cổng thanh toán rồi mới ghi nhận
       ===================================================================== */
    public async Task<KetQuaCongThanhToan> HoanTienAsync(int maDatCho, string ip,
                                                         CancellationToken ct = default)
    {
        var don = await _db.DatChos.AsNoTracking()
            .FirstOrDefaultAsync(x => x.MaDatCho == maDatCho, ct);

        if (don is null)
            return new KetQuaCongThanhToan(false, "01", "Không tìm thấy đơn hàng.");

        var tt = await _db.ThanhToans
            .Where(x => x.MaDatCho == maDatCho && (x.TrangThai == 1 || x.TrangThai == 3))
            .OrderByDescending(x => x.MaThanhToan)
            .FirstOrDefaultAsync(ct);

        // Chưa thu được đồng nào -> không có gì để hoàn
        if (tt is null)
            return new KetQuaCongThanhToan(true, "00", "Đơn chưa được thu tiền, không cần hoàn.");

        // Đã hoàn rồi -> không gọi cổng lần hai
        if (tt.TrangThai == 3)
            return new KetQuaCongThanhToan(true, "94", "Giao dịch này đã được hoàn tiền trước đó.",
                tt.MaGiaoDichHoan);

        var soTienHoan = don.SoTienHoan ?? don.TongTien;
        if (soTienHoan <= 0)
            return new KetQuaCongThanhToan(true, "00", "Số tiền hoàn bằng 0, không cần gọi cổng.");

        var hoanToanPhan = soTienHoan >= don.TongTien;
        var thoiGianGoc = tt.ThoiGianTT ?? tt.ThoiGianTao;

        /* GIÀNH QUYỀN HOÀN TIỀN trước khi gọi cổng.
           Đọc-rồi-ghi không nguyên tử: hai yêu cầu hoàn tiền cùng lúc đều thấy
           TrangThai = 1 và đều gọi cổng -> cổng hoàn hai lần, mất tiền thật.
           Câu UPDATE có điều kiện dưới đây chỉ cho MỘT luồng đặt ThoiGianHoan;
           luồng còn lại nhận 0 dòng và dừng trước khi chạm tới cổng. */
        var now = MuiGio.Now;

        var daGianh = await _db.ThanhToans
            .Where(x => x.MaThanhToan == tt.MaThanhToan
                        && x.TrangThai == 1
                        && x.ThoiGianHoan == null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.ThoiGianHoan, now)
                .SetProperty(x => x.MaPhanHoiHoan, "DANG_HOAN"), ct);

        if (daGianh == 0)
            return new KetQuaCongThanhToan(false, "94",
                "Giao dịch này đang được hoàn tiền bởi một yêu cầu khác.",
                tt.MaGiaoDichHoan);

        KetQuaCongThanhToan kq;
        try
        {
            /* Chế độ giả lập: không có cổng thật để gọi, coi như hoàn thành công
               để luồng demo vẫn đi hết. Mã hoàn tiền phải duy nhất cho từng lần
               vì CSDL có unique index chống hoàn trùng. */
            kq = _vnpay.DungCongThat
                ? await _vnpayClient.HoanTienAsync(tt.MaGiaoDich, soTienHoan, hoanToanPhan,
                                                   tt.MaGiaoDichNH, thoiGianGoc, ip, ct)
                : new KetQuaCongThanhToan(true, "00", "Hoàn tiền (chế độ giả lập).",
                    $"DEMO-RF-{tt.MaThanhToan}-{now:HHmmss}");
        }
        catch (Exception ex)
        {
            /* Lỗi kết nối/timeout: nhả quyền để lần sau còn thử lại được, thay vì
               để giao dịch kẹt ở trạng thái "đang hoàn" vĩnh viễn. */
            await _db.ThanhToans
                .Where(x => x.MaThanhToan == tt.MaThanhToan && x.TrangThai == 1)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.ThoiGianHoan, (DateTime?)null)
                    .SetProperty(x => x.MaPhanHoiHoan, "LOI_KET_NOI"), ct);

            _log.LogError(ex, "Hoàn tiền đơn {MaDon} lỗi khi gọi cổng", don.MaCode);
            throw;
        }

        await _db.ThanhToans
            .Where(x => x.MaThanhToan == tt.MaThanhToan)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.SoTienHoan, soTienHoan)
                .SetProperty(x => x.MaGiaoDichHoan, kq.MaGiaoDichCong)
                .SetProperty(x => x.ThoiGianHoan, kq.Ok ? now : (DateTime?)null)
                .SetProperty(x => x.MaPhanHoiHoan, kq.MaPhanHoi)
                // Chỉ chuyển sang 3 (hoàn tiền) khi cổng đã xác nhận
                .SetProperty(x => x.TrangThai, kq.Ok ? (byte)3 : (byte)1), ct);

        if (kq.Ok)
            _log.LogInformation("Hoàn tiền THÀNH CÔNG đơn {MaDon}: {SoTien:N0}đ ({Loai})",
                don.MaCode, soTienHoan, hoanToanPhan ? "toàn phần" : "một phần");
        else
            _log.LogWarning("Hoàn tiền THẤT BẠI đơn {MaDon}: {Code} - {Msg}",
                don.MaCode, kq.MaPhanHoi, kq.ThongDiep);

        return kq;
    }

    /* =====================================================================
       GỬI EMAIL - sau khi đã commit, đẩy vào hàng đợi (không chặn request)
       ===================================================================== */
    public async Task GuiEmailVeAsync(int maDatCho, CancellationToken ct = default)
    {
        var don = await _db.DatChos.AsNoTracking()
            .Include(x => x.KhachHang)
            .Include(x => x.Chuyen).ThenInclude(c => c.Tuyen).ThenInclude(t => t.BenDi)
            .Include(x => x.Chuyen).ThenInclude(c => c.Tuyen).ThenInclude(t => t.BenDen)
            .Include(x => x.Chuyen).ThenInclude(c => c.Xe)
            .Include(x => x.DsVe).ThenInclude(v => v.Ghe)
            .FirstOrDefaultAsync(x => x.MaDatCho == maDatCho, ct);

        if (don is null || string.IsNullOrWhiteSpace(don.KhachHang.Email)) return;

        var veDau = don.DsVe.OrderBy(v => v.Ghe.ViTri).FirstOrDefault();
        if (veDau is null) return;

        var soGhe = string.Join(", ", don.DsVe.OrderBy(v => v.Ghe.ViTri).Select(v => v.Ghe.SoGhe));

        await _emailQueue.EnqueueAsync(new VeEmailModel
        {
            MaVeDienTu = veDau.MaVeDienTu,
            MaDon = don.MaCode,
            TenKhachHang = don.KhachHang.HoTen,
            Email = don.KhachHang.Email!,
            TenTuyen = don.Chuyen.Tuyen.TenTuyen,
            DiemDi = don.Chuyen.Tuyen.BenDi.TenBen,
            DiemDen = don.Chuyen.Tuyen.BenDen.TenBen,
            NgayDi = don.Chuyen.NgayDi,
            GioKhoiHanh = don.Chuyen.GioKhoiHanh,
            SoGhe = soGhe,
            LoaiXe = don.Chuyen.Xe.LoaiXe,
            BienSo = don.Chuyen.Xe.BienSo,
            GiaVe = don.TongTien,
            // Đơn thu tại xe: email phải ghi rõ còn phải trả bao nhiêu
            SoTienChuaThu = don.TrangThai == TrangThaiDon.ChoThuTaiXe ? don.TongTien : 0m,
            MaQrPayload = _qr.TaoPayloadVe(veDau.MaVeDienTu, don.MaCode,
                                           _emailOpt.PublicUrl, _emailOpt.QrSigningKey)
        }, ct);
    }
}
