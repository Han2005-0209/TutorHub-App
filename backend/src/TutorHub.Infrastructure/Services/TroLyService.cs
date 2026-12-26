using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using TutorHub.Application.Common;
using TutorHub.Application.DTOs;
using TutorHub.Application.Services;
using TutorHub.Domain.Enums;

namespace TutorHub.Infrastructure.Services;

/// <summary>
/// Trợ lý hỏi đáp theo luật. Câu hỏi về cách dùng web được trả lời bằng tham số đang có hiệu lực;
/// câu tìm gia sư được tách môn, hình thức, khu vực, mức giá rồi tìm trong CSDL.
/// </summary>
public sealed class TroLyService : ITroLyService
{
    private sealed record ChuDe(string[] TuKhoa, string TraLoi, LienKetTroLyDto[] LienKet, string[] GoiY);

    // Cách gọi thường gặp của các môn; tên môn đầy đủ trong CSDL vẫn được so trước
    private static readonly (string TuKhoa, string Mon)[] TenGoiMon =
    [
        ("toan", "toan"), ("tieng anh", "tieng anh"), ("anh van", "tieng anh"), ("ielts", "ielts"), ("toeic", "toeic"),
        ("ngu van", "ngu van"), ("mon van", "ngu van"), ("gia su van", "ngu van"), ("vat ly", "vat ly"), ("vat li", "vat ly"), ("mon ly", "vat ly"), ("gia su ly", "vat ly"),
        ("hoa hoc", "hoa hoc"), ("mon hoa", "hoa hoc"), ("gia su hoa", "hoa hoc"), ("sinh hoc", "sinh hoc"), ("lich su", "lich su"), ("mon su", "lich su"),
        ("dia ly", "dia ly"), ("dia li", "dia ly"), ("tin hoc", "tin hoc"), ("lap trinh", "lap trinh"), ("python", "python"),
        ("tieng nhat", "tieng nhat"), ("tieng han", "tieng han"), ("tieng trung", "tieng trung"), ("tieng phap", "tieng phap"),
        ("piano", "piano"), ("guitar", "guitar"), ("boi loi", "boi loi"), ("co vua", "co vua")
    ];

    private static readonly (string TuKhoa, string KhuVuc)[] DsKhuVuc =
    [
        ("ha noi", "Hà Nội"), ("cau giay", "Cầu Giấy"), ("dong da", "Đống Đa"), ("ha dong", "Hà Đông"),
        ("ho chi minh", "Hồ Chí Minh"), ("tphcm", "Hồ Chí Minh"), ("tp hcm", "Hồ Chí Minh"), ("hcm", "Hồ Chí Minh"), ("sai gon", "Hồ Chí Minh"),
        ("thu duc", "Thủ Đức"), ("binh thanh", "Bình Thạnh"), ("ninh kieu", "Ninh Kiều"), ("binh thuy", "Bình Thủy"), ("cai rang", "Cái Răng"),
        ("can tho", "Cần Thơ"), ("da nang", "Đà Nẵng"), ("hai phong", "Hải Phòng"), ("vinh long", "Vĩnh Long"), ("an giang", "An Giang"),
        ("dong thap", "Đồng Tháp"), ("hau giang", "Hậu Giang"), ("soc trang", "Sóc Trăng"), ("dong nai", "Đồng Nai"), ("binh duong", "Bình Dương")
    ];

    private static readonly string[] GoiYMacDinh =
        ["Tìm gia sư Toán học trực tuyến", "Hủy buổi học có được hoàn tiền không?", "Nạp tiền vào ví thế nào?"];

    private static readonly LienKetTroLyDto TimGiaSu = new("Tìm gia sư", "/pages/tim-kiem-gia-su.html");

    private readonly IGiaSuVaMonHocService _giaSu;
    private readonly BookingPolicyOptions _policy;

    public TroLyService(IGiaSuVaMonHocService giaSu, BookingPolicyOptions policy)
    {
        _giaSu = giaSu;
        _policy = policy;
    }

    public async Task<TraLoiTroLyDto> TraLoiAsync(HoiTroLyYeuCauDto yeuCau, CancellationToken cancellationToken = default)
    {
        var noiDung = yeuCau.NoiDung?.Trim() ?? string.Empty;
        if (noiDung.Length is < 1 or > 500)
        {
            throw new LoiUngDungException("DU_LIEU_KHONG_HOP_LE", "Câu hỏi cần từ 1 đến 500 ký tự.", 400);
        }

        var cau = ChuanHoa(noiDung);
        var chuDe = TaoDsChuDe()
            .Select(c => (ChuDe: c, Diem: c.TuKhoa.Where(t => CoTu(cau, t)).Sum(t => t.Length)))
            .MaxBy(x => x.Diem);
        if (chuDe.Diem > 0)
        {
            return new TraLoiTroLyDto(chuDe.ChuDe.TraLoi, [], chuDe.ChuDe.GoiY, chuDe.ChuDe.LienKet, yeuCau.TieuChiTruoc);
        }

        var tachDuoc = await TachTieuChiAsync(cau, cancellationToken);
        var coTieuChiMoi = tachDuoc != new TieuChiTimGiaSuDto();
        if (coTieuChiMoi || CoTu(cau, "gia su") || CoTu(cau, "tim thay") || CoTu(cau, "tim co"))
        {
            return await TimGiaSuAsync(GopTieuChi(yeuCau.TieuChiTruoc, tachDuoc), cancellationToken);
        }

        if (new[] { "chao", "hello", "hi", "alo", "xin chao" }.Any(t => CoTu(cau, t)))
        {
            return new TraLoiTroLyDto(
                "Chào bạn! Mình giúp bạn tìm gia sư và giải đáp cách dùng TutorHub. Bạn cần học môn gì, học trực tuyến hay tại nhà?",
                [], GoiYMacDinh, [], null);
        }

        return new TraLoiTroLyDto(
            "Mình chưa hiểu câu này. Mình trả lời được về tìm gia sư, đặt lịch, học phí, nạp và rút tiền, hủy buổi, khiếu nại. Bạn thử hỏi lại theo các gợi ý dưới đây nhé.",
            [], GoiYMacDinh, [TimGiaSu], yeuCau.TieuChiTruoc);
    }

    private async Task<TraLoiTroLyDto> TimGiaSuAsync(TieuChiTimGiaSuDto tieuChi, CancellationToken cancellationToken)
    {
        if (tieuChi.MonHocId is null && tieuChi.KhuVuc is null)
        {
            return new TraLoiTroLyDto(
                "Bạn cần học môn gì? Cho mình biết thêm khu vực hoặc học trực tuyến để tìm đúng hơn.",
                [], ["Tìm gia sư Toán học", "Tìm gia sư Tiếng Anh trực tuyến", "Tìm gia sư Ngữ văn dưới 200k"], [TimGiaSu], tieuChi);
        }

        var ketQua = await TimAsync(tieuChi, cancellationToken);
        var moTa = MoTa(tieuChi);
        if (ketQua.Tong > 0)
        {
            return new TraLoiTroLyDto(
                $"Có {ketQua.Tong} gia sư {moTa}. Đây là những người phù hợp nhất:",
                ketQua.DuLieu, GoiYTiep(tieuChi), [LienKetTimKiem(tieuChi)], tieuChi);
        }

        // Không có ai khớp hết: bỏ mức giá trước, rồi khu vực và hình thức, và nói rõ đã bỏ gì
        foreach (var (noiLong, daBo) in new[]
                 {
                     (tieuChi with { GiaToiDa = null }, "mức giá"),
                     (tieuChi with { GiaToiDa = null, KhuVuc = null, HinhThuc = null }, "khu vực, hình thức và mức giá")
                 })
        {
            if (noiLong == tieuChi || (noiLong.MonHocId is null && noiLong.KhuVuc is null))
            {
                continue;
            }

            var ketQuaNoiLong = await TimAsync(noiLong, cancellationToken);
            if (ketQuaNoiLong.Tong > 0)
            {
                return new TraLoiTroLyDto(
                    $"Chưa có gia sư {moTa}. Nếu bỏ điều kiện {daBo} thì có {ketQuaNoiLong.Tong} người, bạn xem thử:",
                    ketQuaNoiLong.DuLieu, GoiYTiep(noiLong), [LienKetTimKiem(noiLong)], noiLong);
            }
        }

        return new TraLoiTroLyDto(
            $"Hiện chưa có gia sư {moTa}. Bạn thử môn khác hoặc xem toàn bộ danh sách nhé.", [], GoiYMacDinh, [TimGiaSu], null);
    }

    private Task<KetQuaPhanTrangDto<ThongTinGiaSuTomTatDto>> TimAsync(TieuChiTimGiaSuDto t, CancellationToken cancellationToken) =>
        _giaSu.TimKiemGiaSuAsync(
            new BoLocTimKiemGiaSuDto(MonHocId: t.MonHocId, HinhThuc: t.HinhThuc, KhuVuc: t.KhuVuc, GiaToiDa: t.GiaToiDa, KichThuocTrang: 3),
            null,
            cancellationToken);

    private async Task<TieuChiTimGiaSuDto> TachTieuChiAsync(string cau, CancellationToken cancellationToken)
    {
        var dsMon = (await _giaSu.LayDsMonHocAsync(cancellationToken))
            .Select(m => (m.Id, m.Ten, Chuan: ChuanHoa(m.Ten)))
            .ToList();
        var mon = dsMon.Where(m => m.Chuan.Length > 2 && CoTu(cau, m.Chuan)).OrderByDescending(m => m.Chuan.Length).FirstOrDefault();
        if (mon.Ten is null)
        {
            var tenGoi = TenGoiMon.FirstOrDefault(t => CoTu(cau, t.TuKhoa));
            if (tenGoi.Mon is not null)
            {
                mon = dsMon.Where(m => CoTu(m.Chuan, tenGoi.Mon)).OrderBy(m => m.Chuan.Length).FirstOrDefault();
            }
        }

        HinhThucBuoiHoc? hinhThuc =
            CoTu(cau, "truc tuyen") || CoTu(cau, "online") || CoTu(cau, "tu xa") ? HinhThucBuoiHoc.TRUC_TUYEN
            : CoTu(cau, "tai nha") || CoTu(cau, "truc tiep") || CoTu(cau, "offline") ? HinhThucBuoiHoc.TRUC_TIEP
            : null;

        return new TieuChiTimGiaSuDto(
            mon.Ten is null ? null : mon.Id,
            mon.Ten,
            hinhThuc,
            DsKhuVuc.FirstOrDefault(k => CoTu(cau, k.TuKhoa)).KhuVuc,
            TachGiaToiDa(cau));
    }

    /// <summary>Hiểu "dưới 200k", "tối đa 200.000", "khoảng 200 nghìn"; bỏ qua số lớp như "lớp 12".</summary>
    internal static int? TachGiaToiDa(string cau)
    {
        var khop = Regex.Match(cau, @"(?<so>\d{1,3}(?:[.,]\d{3})+|\d{2,7}) ?(?<dv>k|nghin|ngan|dong|d|vnd)?(?![a-z0-9])");
        for (; khop.Success; khop = khop.NextMatch())
        {
            var so = int.Parse(khop.Groups["so"].Value.Replace(".", "").Replace(",", ""), CultureInfo.InvariantCulture);
            var gia = khop.Groups["dv"].Value is "k" or "nghin" or "ngan" ? (long)so * 1000 : so;
            if (gia is >= 10_000 and <= 5_000_000)
            {
                return (int)gia;
            }
        }

        return null;
    }

    private static TieuChiTimGiaSuDto GopTieuChi(TieuChiTimGiaSuDto? truoc, TieuChiTimGiaSuDto moi) =>
        truoc is null
            ? moi
            : new TieuChiTimGiaSuDto(
                moi.MonHocId ?? truoc.MonHocId,
                moi.TenMonHoc ?? truoc.TenMonHoc,
                moi.HinhThuc ?? truoc.HinhThuc,
                moi.HinhThuc == HinhThucBuoiHoc.TRUC_TUYEN ? moi.KhuVuc : moi.KhuVuc ?? truoc.KhuVuc,
                moi.GiaToiDa ?? truoc.GiaToiDa);

    private static string MoTa(TieuChiTimGiaSuDto t)
    {
        var s = new StringBuilder(t.TenMonHoc is null ? "phù hợp" : $"môn {t.TenMonHoc}");
        if (t.HinhThuc is { } h) s.Append(h == HinhThucBuoiHoc.TRUC_TUYEN ? " dạy trực tuyến" : " dạy tại nhà");
        if (t.KhuVuc is not null) s.Append($" ở {t.KhuVuc}");
        if (t.GiaToiDa is { } gia) s.Append(CultureInfo.GetCultureInfo("vi-VN"), $" không quá {gia:N0} ₫/giờ");
        return s.ToString();
    }

    private static string[] GoiYTiep(TieuChiTimGiaSuDto t) =>
        new[]
        {
            t.HinhThuc is null ? "Chỉ học trực tuyến" : null,
            t.GiaToiDa is null ? "Dưới 200k một giờ" : null,
            "Đặt lịch học thế nào?"
        }.OfType<string>().ToArray();

    private static LienKetTroLyDto LienKetTimKiem(TieuChiTimGiaSuDto t)
    {
        var ds = new List<string>();
        if (t.MonHocId is { } mon) ds.Add($"monHocId={mon}");
        if (t.HinhThuc is { } h) ds.Add($"hinhThuc={h}");
        if (t.KhuVuc is not null) ds.Add($"khuVuc={Uri.EscapeDataString(t.KhuVuc)}");
        if (t.GiaToiDa is { } gia) ds.Add($"giaToiDa={gia}");
        return new LienKetTroLyDto("Xem tất cả", $"{TimGiaSu.DuongDan}?{string.Join('&', ds)}");
    }

    private ChuDe[] TaoDsChuDe()
    {
        var gio = _policy.AutoDisbursementHours;
        var vi = new LienKetTroLyDto("Mở ví học tập", "/pages/hoc-sinh-tong-quan.html?tab=tab-tai-khoan");
        var lichHoc = new LienKetTroLyDto("Lịch học của tôi", "/pages/hoc-sinh-tong-quan.html?tab=tab-lich-hoc");
        var phi = _policy.DefaultPlatformFeePercent.ToString("0.##", CultureInfo.GetCultureInfo("vi-VN"));
        var rut = _policy.SoTienRutToiThieu.ToString("N0", CultureInfo.GetCultureInfo("vi-VN"));
        return
        [
            new(["nap tien", "nap vi", "vietqr", "payos", "quet ma"],
                "Vào mục Tài khoản & Ví, bấm Nạp tiền VietQR, chọn số tiền rồi quét mã bằng app ngân hàng. Mã có hạn 15 phút, tiền vào ví ngay khi ngân hàng báo.",
                [vi], ["Đặt lịch học thế nào?", "Hủy buổi học có được hoàn tiền không?"]),
            new(["huy buoi", "huy lich", "huy don", "hoan tien", "tra lai tien"],
                "Hủy trước giờ học thì học phí được hoàn 100% về ví. Gia sư từ chối, hủy buổi hoặc không trả lời kịp hạn cũng hoàn 100%.",
                [lichHoc], ["Đổi giờ học được không?", "Khiếu nại buổi học thế nào?"]),
            new(["doi lich", "doi gio", "doi buoi"],
                _policy.SoLanDoiLichToiDa == 0
                    ? "Hiện TutorHub tạm không nhận đổi giờ buổi học. Bạn có thể hủy trước giờ học để được hoàn 100% rồi đặt giờ khác."
                    : $"Mỗi buổi đổi được tối đa {_policy.SoLanDoiLichToiDa} lần, trước giờ học ít nhất {_policy.SoGioDoiLichToiThieu} giờ. Nếu gia sư đã nhận lớp thì giờ mới chỉ có hiệu lực khi bên kia đồng ý.",
                [lichHoc], ["Hủy buổi học có được hoàn tiền không?"]),
            new(["khieu nai", "tranh chap", "gia su khong day", "gia su khong den"],
                $"Từ khi buổi học bắt đầu đến {gio} giờ sau khi kết thúc, bạn bấm Khiếu nại ở buổi học đó và gửi bằng chứng. Tiền được giữ lại cho tới khi quản trị viên giải quyết.",
                [lichHoc], ["Khi nào gia sư nhận được tiền?"]),
            new(["rut tien", "rut ve ngan hang"],
                $"Gia sư vào mục Ví & Thu nhập, thêm tài khoản ngân hàng rồi tạo yêu cầu rút, tối thiểu {rut} ₫. Quản trị viên kiểm tra và chuyển khoản.",
                [new("Cổng gia sư", "/pages/quan-ly-gia-su.html")], ["Phí nền tảng là bao nhiêu?"]),
            new(["phi nen tang", "hoa hong", "thu phi", "khi nao gia su nhan", "gia su nhan duoc tien", "giai ngan"],
                $"Phí nền tảng là {phi}% học phí, trừ khi trả tiền cho gia sư. Tiền vào ví gia sư khi học sinh xác nhận đã học xong, hoặc tự động sau {gio} giờ nếu không có khiếu nại. Học sinh không trả thêm phí.",
                [], ["Rút tiền về ngân hàng thế nào?"]),
            new(["dat lich", "dat buoi", "cach dat", "lich lap", "hang tuan"],
                "Mở hồ sơ gia sư, chọn môn, hình thức và khung giờ trống rồi xác nhận. Có thể đặt lặp hằng tuần. Học phí được TutorHub giữ hộ, chỉ trả cho gia sư sau buổi học.",
                [TimGiaSu], ["Có được học thử không?", "Hủy buổi học có được hoàn tiền không?"]),
            new(["hoc phi bao nhieu", "gia bao nhieu", "bao nhieu tien", "muc hoc phi", "hoc phi the nao"],
                "Mỗi gia sư tự đặt học phí theo giờ và ghi rõ trên hồ sơ. Bạn cho mình biết môn học và mức tối đa, ví dụ \"Toán dưới 200k\", mình tìm giúp.",
                [TimGiaSu], ["Tìm gia sư Toán học dưới 200k", "Có được học thử không?"]),
            new(["buoi hoc thu", "co hoc thu", "duoc hoc thu", "hoc thu khong", "hoc thu mien phi", "mien phi"],
                "Gia sư nào bật học thử thì bạn được học một buổi trực tuyến 60 phút miễn phí với người đó.",
                [TimGiaSu], ["Đặt lịch học thế nào?"]),
            new(["lam gia su", "tro thanh gia su", "dang ky gia su", "dang ky day", "di day"],
                "Bấm Trở thành gia sư, điền hồ sơ, môn dạy, giá và tải bằng cấp. Quản trị viên duyệt xong thì hồ sơ hiện trên trang tìm kiếm.",
                [new("Đăng ký làm gia sư", "/pages/tro-thanh-gia-su.html")], ["Phí nền tảng là bao nhiêu?"]),
            new(["phong hoc", "vao lop", "hoc online the nao", "camera", "micro"],
                "Buổi học trực tuyến diễn ra ngay trên TutorHub, không cần cài thêm gì. Gần đến giờ, bạn mở Lịch học và bấm Vào phòng học, rồi cho phép dùng camera và micro.",
                [lichHoc], ["Đổi giờ học được không?"]),
            new(["quen mat khau", "doi mat khau", "ma otp", "khong dang nhap duoc"],
                "Ở trang đăng nhập, bấm Quên mật khẩu, nhập email và mã OTP được gửi về hộp thư để đặt mật khẩu mới. Nhớ xem cả mục Thư rác.",
                [new("Quên mật khẩu", "/pages/quen-mat-khau.html")], []),
            new(["ma giam gia", "khuyen mai", "voucher"],
                "Nếu có mã giảm giá, bạn nhập ở bước xác nhận đặt lịch. Hệ thống báo ngay số tiền được giảm hoặc lý do mã không dùng được.",
                [TimGiaSu], ["Đặt lịch học thế nào?"]),
            new(["hoa don", "bien lai"],
                "Buổi học đã thanh toán có nút Hóa đơn trong Lịch học. Bạn mở ra để in hoặc lưu thành PDF.",
                [lichHoc], [])
        ];
    }

    /// <summary>Khớp nguyên từ để "hi" không trùng với "nhiều".</summary>
    private static bool CoTu(string cau, string tu) => $" {cau} ".Contains($" {tu} ", StringComparison.Ordinal);

    /// <summary>Chữ thường, bỏ dấu tiếng Việt, đổi ký tự lạ thành khoảng trắng (giữ dấu chấm, phẩy giữa hai chữ số).</summary>
    internal static string ChuanHoa(string s)
    {
        var khongDau = new StringBuilder();
        foreach (var c in s.ToLowerInvariant().Replace('đ', 'd').Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                khongDau.Append(c);
            }
        }

        return Regex.Replace(Regex.Replace(khongDau.ToString(), @"(?<!\d)[.,]|[.,](?!\d)|[^a-z0-9.,]", " "), @"\s+", " ").Trim();
    }
}
