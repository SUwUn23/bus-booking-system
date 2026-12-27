using System.Globalization;
using System.Text;

namespace BusBooking.Web.Services;

/// <summary>
/// Lọc nội dung do khách nhập (bình luận đánh giá) trước khi lưu và trước khi
/// hiển thị công khai.
///
/// Vì sao cần: đánh giá là nội dung công khai trên trang chủ. Một bình luận
/// 5 sao kèm lời lăng mạ ("djtme the anh") vừa bôi nhọ nhà xe vừa làm hỏng
/// điểm trung bình, mà trước đây không có bước nào chặn.
///
/// Cách khớp: bỏ dấu tiếng Việt, hạ chữ thường, tách theo ranh giới từ rồi so
/// khớp TOÀN TỪ. So khớp toàn từ là bắt buộc — khớp chuỗi con sẽ bắt nhầm
/// "nguoi" (người), "buoi" (buổi), "lon" (lớn), "cac" (các).
/// </summary>
public static class NoiDungGuard
{
    /* Từ/cụm không phụ thuộc ngữ cảnh. Cố tình KHÔNG đưa vào những từ mà sau
       khi bỏ dấu trùng với từ thông dụng: cac (các), cho (cho), buoi (buổi),
       lon (lớn), me (mẹ/mê), ngu (ngủ) khi đứng một mình. */
    private static readonly string[] TuCam =
    {
        "djt", "djtme", "dcm", "dmm", "dkm", "dume", "duma",
        "vcl", "vkl", "clm", "dcmn",
        "fuck", "fucking", "shit", "bitch", "asshole"
    };

    /* Cụm nhiều từ: an toàn hơn vì chỉ khớp khi đứng cạnh nhau. */
    private static readonly string[] CumTuCam =
    {
        "thang ngu", "thg ngu", "con ngu", "do ngu", "ngu vcl",
        "suc vat", "oc cho", "con cho", "me may", "dm may", "cut di", "bien di cho"
    };

    private static readonly char[] Tach = { ' ', '\t', '\n', '\r', '.', ',', '!', '?', ';', ':',
                                            '"', '\'', '(', ')', '[', ']', '-', '_', '/', '\\',
                                            '*', '+', '=', '…', '“', '”', '‘', '’' };

    /// <summary>Bỏ dấu tiếng Việt + hạ chữ thường + gộp khoảng trắng.</summary>
    public static string ChuanHoa(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;

        var khongDau = text.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(khongDau.Length);

        foreach (var c in khongDau)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(c == 'đ' ? 'd' : c == 'Đ' ? 'D' : c);
        }

        var s = sb.ToString().Normalize(NormalizationForm.FormC).ToLowerInvariant();

        var chuanHoa = new StringBuilder(s.Length);
        var vuaTach = true;
        foreach (var c in s)
        {
            if (char.IsLetterOrDigit(c)) { chuanHoa.Append(c); vuaTach = false; }
            else if (!vuaTach) { chuanHoa.Append(' '); vuaTach = true; }
        }

        return chuanHoa.ToString().Trim();
    }

    /// <summary>True nếu nội dung chứa từ/cụm bị chặn.</summary>
    public static bool CoTuTuc(string? text)
    {
        var s = ChuanHoa(text);
        if (s.Length == 0) return false;

        var tu = s.Split(Tach, StringSplitOptions.RemoveEmptyEntries);

        foreach (var t in tu)
        {
            foreach (var cam in TuCam)
            {
                if (t == cam) return true;
            }
        }

        var coKhoangTrang = " " + s + " ";
        foreach (var cum in CumTuCam)
        {
            if (coKhoangTrang.Contains(" " + cum + " ", StringComparison.Ordinal)) return true;
        }

        return false;
    }
}
