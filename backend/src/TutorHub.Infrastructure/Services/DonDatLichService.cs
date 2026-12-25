using Microsoft.EntityFrameworkCore;
using TutorHub.Application.Common;
using TutorHub.Application.DTOs;
using TutorHub.Application.Services;
using TutorHub.Domain.Entities;
using TutorHub.Domain.Enums;
using TutorHub.Domain.Services;
using TutorHub.Infrastructure.Persistence;

namespace TutorHub.Infrastructure.Services;

/// <summary>Xử lý vòng đời đơn đặt lịch: đặt một buổi, đặt gói lặp, nhận hoặc từ chối, đổi giờ và hủy.</summary>
public sealed class DonDatLichService : IDonDatLichService
{
    public const int ThoiLuongBuoiDauPhut = 60;
    private const int SoLanDoiLichToiDa = 2;
    private const int SoGioDoiLichToiThieu = 12;
    private const int SoTuanLapToiDa = 12;
    private const string HanhDongDoiLich = "DOI_LICH_DON";
    private static readonly int[] ThoiLuongThuongHopLe = [60, 90, 120, 180];

    public static (int GiaSnapshot, int TienGiam) TinhGiaBuoiHocDauTien(HinhThucBuoiHoc hinhThuc)
    {
        if (hinhThuc != HinhThucBuoiHoc.TRUC_TUYEN)
        {
            throw new LoiUngDungException(
                "HOC_THU_CHI_ONLINE",
                "Buổi học thử miễn phí chỉ áp dụng cho hình thức học trực tuyến (Online).",
                422);
        }

        // Buổi học thử Online luôn miễn phí 100% (GiaMoiGio = 0, TienGiam = 0, cố định 60 phút)
        return (0, 0);
    }

    private readonly AppDbContext _db;
    private readonly IGiaSuVaMonHocService _giaSuService;
    private readonly IKiemDuyetNoiDungService _kiemDuyet;
    private readonly BookingPolicyOptions _policy;
    private readonly IViVaTaiChinhService _viVaTaiChinh;

    public DonDatLichService(
        AppDbContext db,
        IGiaSuVaMonHocService giaSuService,
        IKiemDuyetNoiDungService kiemDuyet,
        BookingPolicyOptions policy,
        IViVaTaiChinhService viVaTaiChinh)
    {
        _db = db;
        _giaSuService = giaSuService;
        _kiemDuyet = kiemDuyet;
        _policy = policy;
        _viVaTaiChinh = viVaTaiChinh;
    }

    /// <summary>
    /// Đặt một buổi học. Khóa lịch của gia sư và học sinh rồi mới kiểm tra trùng ca, nên hai người đặt cùng giờ
    /// thì chỉ một người thành công.
    /// </summary>
    public async Task<DonDatLichChiTietDto> TaoDonDatLichAsync(
        Guid hocSinhId,
        TaoDonDatLichYeuCauDto yeuCau,
        CancellationToken cancellationToken = default)
    {
        var hocSinh = await _db.HocSinhs
            .FirstOrDefaultAsync(h => h.Id == hocSinhId, cancellationToken)
            ?? throw new LoiUngDungException("KHONG_TIM_THAY", "Không tìm thấy tài khoản học sinh.", 404);

        if (hocSinh.TrangThai != TrangThaiNguoiDung.HOAT_DONG)
        {
            throw new LoiUngDungException("TAI_KHOAN_BI_KHOA", "Tài khoản của bạn hiện không thể đặt lịch.", 403);
        }

        if (hocSinh.XacThucEmailLuc is null)
        {
            throw new LoiUngDungException("EMAIL_CHUA_XAC_THUC", "Vui lòng xác thực email trước khi đặt lịch học.", 403);
        }

        var giaSuMonHoc = await _db.GiaSuMonHocs
            .Include(m => m.GiaSu)
            .Include(m => m.MonHoc)
            .FirstOrDefaultAsync(m => m.Id == yeuCau.GiaSuMonHocId, cancellationToken)
            ?? throw new LoiUngDungException("KHONG_TIM_THAY", "Không tìm thấy môn dạy của gia sư.", 404);

        var giaSu = giaSuMonHoc.GiaSu
            ?? throw new LoiUngDungException("KHONG_TIM_THAY", "Không tìm thấy hồ sơ gia sư.", 404);

        if (giaSu.Id == hocSinhId)
        {
            throw new LoiUngDungException("KHONG_DUOC_TU_THAO_TAC", "Bạn không thể tự đặt lịch học với chính mình.", 422);
        }

        if (giaSu.TrangThaiHoSo != TrangThaiHoSoGiaSu.DA_DUYET || giaSu.TrangThai != TrangThaiNguoiDung.HOAT_DONG)
        {
            throw new LoiUngDungException("GIA_SU_KHONG_KHA_DUNG", "Gia sư này hiện chưa sẵn sàng nhận lớp công khai.", 422);
        }

        // Kiểm tra hình thức học gia sư có nhận hay không
        if (yeuCau.HinhThuc == HinhThucBuoiHoc.TRUC_TUYEN && !giaSu.DayTrucTuyen)
        {
            throw new LoiUngDungException("HINH_THUC_KHONG_HO_TRO", "Gia sư hiện không mở hình thức học trực tuyến.", 422);
        }

        if (yeuCau.HinhThuc == HinhThucBuoiHoc.TRUC_TIEP && !giaSu.DayTrucTiep)
        {
            throw new LoiUngDungException("HINH_THUC_KHONG_HO_TRO", "Gia sư hiện không nhận dạy trực tiếp tại nhà.", 422);
        }

        string? diaChiSach = null;
        if (yeuCau.HinhThuc == HinhThucBuoiHoc.TRUC_TIEP)
        {
            diaChiSach = yeuCau.DiaChiHocSinh?.Trim();
            if (string.IsNullOrWhiteSpace(diaChiSach) || diaChiSach.Length < 5)
            {
                throw new LoiUngDungException("DU_LIEU_KHONG_HOP_LE", "Vui lòng nhập địa chỉ học trực tiếp (tối thiểu 5 ký tự).", 400);
            }
            _kiemDuyet.BatBuocNoiDungNguoiDungHopLe([("diaChiHocSinh", diaChiSach, false)]);
        }

        // Kiểm tra lead time (>= 2h), horizon (<= 60 ngày) và nằm gọn trong 1 ngày GMT+7
        var nowUtc = DateTime.UtcNow;
        var batDauUtc = yeuCau.BatDauLuc.Kind == DateTimeKind.Utc
            ? yeuCau.BatDauLuc
            : yeuCau.BatDauLuc.ToUniversalTime();
        var ketThucUtc = batDauUtc.AddMinutes(yeuCau.ThoiLuongPhut);

        if (batDauUtc < nowUtc.AddHours(2))
        {
            throw new LoiUngDungException("DAT_LICH_QUA_SAT", "Vui lòng đặt lịch trước giờ học ít nhất 2 giờ.", 422);
        }

        if (batDauUtc > nowUtc.AddDays(60))
        {
            throw new LoiUngDungException("DAT_LICH_QUA_XA", "Chỉ hỗ trợ đặt lịch trước tối đa 60 ngày.", 422);
        }

        var batDauVn = batDauUtc.AddHours(7);
        var ketThucVn = ketThucUtc.AddHours(7);
        var ngayVn = DateOnly.FromDateTime(batDauVn);
        if (DateOnly.FromDateTime(ketThucVn) != ngayVn && !(ketThucVn.Hour == 0 && ketThucVn.Minute == 0 && DateOnly.FromDateTime(ketThucVn) == ngayVn.AddDays(1)))
        {
            throw new LoiUngDungException("KHUNG_GIO_KHONG_RANH", "Buổi học phải nằm trọn trong cùng một ngày.", 422);
        }

        var maNhap = yeuCau.MaGiamGia?.Trim().ToUpperInvariant();

        // Cách 1 (Concurrency Locking): Khóa nguyên tử đồng thời theo gia sư, học sinh và mã giảm giá (nếu có) theo thứ tự tăng dần chống deadlock
        await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);
        var danhSachKhoa = new List<string> { $"gia-su:{giaSu.Id:N}", $"hoc-sinh:{hocSinhId:N}" };
        if (!string.IsNullOrWhiteSpace(maNhap))
        {
            danhSachKhoa.Add($"ma-giam-gia:{maNhap}");
        }
        await KhoaUngDungSqlHelper.KhoaTaiNguyenTrongGiaoDichAsync(_db, danhSachKhoa, cancellationToken);

        // Ưu đãi buổi học thử chỉ áp dụng cho hình thức Online (miễn phí 0 ₫, 60 phút, lần đầu học với gia sư này)
        var daTungDatVoiGiaSu = await _db.DonDatLichs
            .AsNoTracking()
            .AnyAsync(d =>
                d.HocSinhId == hocSinhId &&
                d.GiaSuMonHoc != null &&
                d.GiaSuMonHoc.GiaSuId == giaSu.Id &&
                d.TrangThai != TrangThaiDonDatLich.DA_HUY &&
                d.TrangThai != TrangThaiDonDatLich.BI_TU_CHOI &&
                d.TrangThai != TrangThaiDonDatLich.HET_HAN,
                cancellationToken);

        if (yeuCau.LaBuoiHocThu)
        {
            if (yeuCau.HinhThuc != HinhThucBuoiHoc.TRUC_TUYEN)
            {
                throw new LoiUngDungException(
                    "HOC_THU_CHI_ONLINE",
                    "Buổi học thử miễn phí chỉ áp dụng cho hình thức học trực tuyến (Online).",
                    422);
            }

            if (!giaSu.CoHocThu)
            {
                throw new LoiUngDungException("KHONG_CO_HOC_THU", "Gia sư này hiện không mở ưu đãi buổi học thử.", 422);
            }

            if (daTungDatVoiGiaSu)
            {
                throw new LoiUngDungException("DA_DUNG_HOC_THU", "Ưu đãi buổi học thử chỉ áp dụng cho lần đầu tiên đặt lịch với gia sư này.", 409);
            }
        }

        var laBuoiHocThu = yeuCau.HinhThuc == HinhThucBuoiHoc.TRUC_TUYEN && giaSu.CoHocThu && !daTungDatVoiGiaSu;

        // Kiểm tra thời lượng hợp lệ (Buổi đầu tiên cố định 60 phút; buổi thường 60/90/120/180 phút)
        if (laBuoiHocThu)
        {
            if (yeuCau.ThoiLuongPhut != ThoiLuongBuoiDauPhut)
            {
                throw new LoiUngDungException(
                    "THOI_LUONG_KHONG_HOP_LE",
                    $"Buổi học đầu tiên (học thử) có thời lượng cố định {ThoiLuongBuoiDauPhut} phút.",
                    422);
            }
        }
        else if (!ThoiLuongThuongHopLe.Contains(yeuCau.ThoiLuongPhut))
        {
            throw new LoiUngDungException("THOI_LUONG_KHONG_HOP_LE", "Thời lượng buổi học phải là 60, 90, 120 hoặc 180 phút.", 422);
        }

        // Khớp khung giờ rảnh khả dụng của gia sư
        var dsTrong = await _giaSuService.LayKhungGioTrongAsync(giaSu.Id, ngayVn, ngayVn, cancellationToken);
        var bdPhut = batDauVn.Hour * 60 + batDauVn.Minute;
        var ktPhut = DateOnly.FromDateTime(ketThucVn) > ngayVn ? 1440 : ketThucVn.Hour * 60 + ketThucVn.Minute;

        var khopKhungRanh = dsTrong.Any(slot =>
        {
            if (!TimeOnly.TryParse(slot.GioBatDau, out var sBd) || !TimeOnly.TryParse(slot.GioKetThuc, out var sKt))
                return false;
            var sBdPhut = sBd.Hour * 60 + sBd.Minute;
            var sKtPhut = sKt.Hour * 60 + sKt.Minute;
            return bdPhut >= sBdPhut && ktPhut <= sKtPhut;
        });

        if (!khopKhungRanh)
        {
            // Phân biệt trường hợp khung giờ của gia sư vừa được học sinh KHÁC đặt trước (409)
            // với trường hợp nằm ngoài lịch rảnh hoặc chính học sinh tự đặt trùng ca gia sư này (422)
            var biHocVienKhacDatTruoc = await _db.DonDatLichs
                .AsNoTracking()
                .AnyAsync(d =>
                    d.HocSinhId != hocSinhId &&
                    d.GiaSuMonHoc != null &&
                    d.GiaSuMonHoc.GiaSuId == giaSu.Id &&
                    (d.TrangThai == TrangThaiDonDatLich.CHO_XAC_NHAN ||
                     d.TrangThai == TrangThaiDonDatLich.DA_XAC_NHAN ||
                     d.TrangThai == TrangThaiDonDatLich.TRANH_CHAP) &&
                    d.BatDauLuc < ketThucUtc &&
                    d.KetThucLuc > batDauUtc,
                    cancellationToken);

            if (biHocVienKhacDatTruoc)
            {
                throw new LoiUngDungException(
                    "KHUNG_GIO_VUA_CO_NGUOI_DAT",
                    "Khung giờ này của gia sư vừa được học sinh khác đặt. Vui lòng chọn khung giờ trống khác.",
                    409);
            }

            throw new LoiUngDungException("KHUNG_GIO_KHONG_RANH", "Khung giờ bạn chọn nằm ngoài lịch trống khả dụng của gia sư.", 422);
        }

        // 1) Chống 1 học sinh đặt trùng giờ với 2 gia sư khác nhau
        var donTrungHocSinh = await _db.DonDatLichs
            .AsNoTracking()
            .Include(d => d.GiaSuMonHoc)!.ThenInclude(m => m!.GiaSu)
            .FirstOrDefaultAsync(d =>
                d.HocSinhId == hocSinhId &&
                (d.TrangThai == TrangThaiDonDatLich.CHO_XAC_NHAN ||
                 d.TrangThai == TrangThaiDonDatLich.DA_XAC_NHAN ||
                 d.TrangThai == TrangThaiDonDatLich.TRANH_CHAP) &&
                d.BatDauLuc < ketThucUtc &&
                d.KetThucLuc > batDauUtc,
                cancellationToken);

        if (donTrungHocSinh is not null)
        {
            var bdTrungVn = donTrungHocSinh.BatDauLuc.AddHours(7);
            var ktTrungVn = donTrungHocSinh.KetThucLuc.AddHours(7);
            var tenGsTrung = donTrungHocSinh.GiaSuMonHoc?.GiaSu?.HoTen ?? "gia sư khác";
            throw new LoiUngDungException(
                "HOC_SINH_TRUNG_LICH",
                $"Bạn đã có lịch học {donTrungHocSinh.MaDon} với {tenGsTrung} từ {bdTrungVn:HH:mm}–{ktTrungVn:HH:mm} ngày {bdTrungVn:dd/MM/yyyy}. Vui lòng chọn khung giờ khác.",
                409);
        }

        // 2) Kiểm tra phòng thủ gia sư trùng lịch dưới khóa giao dịch
        var trungLichGiaSu = await _db.DonDatLichs
            .AsNoTracking()
            .AnyAsync(d =>
                d.GiaSuMonHoc != null &&
                d.GiaSuMonHoc.GiaSuId == giaSu.Id &&
                (d.TrangThai == TrangThaiDonDatLich.CHO_XAC_NHAN ||
                 d.TrangThai == TrangThaiDonDatLich.DA_XAC_NHAN ||
                 d.TrangThai == TrangThaiDonDatLich.TRANH_CHAP) &&
                d.BatDauLuc < ketThucUtc &&
                d.KetThucLuc > batDauUtc,
                cancellationToken);

        if (trungLichGiaSu)
        {
            throw new LoiUngDungException(
                "KHUNG_GIO_VUA_CO_NGUOI_DAT",
                "Khung giờ này của gia sư vừa được học sinh khác đặt. Vui lòng chọn khung giờ trống khác.",
                409);
        }

        // Tính snapshot giá & ưu đãi buổi đầu / mã giảm giá
        int giaSnapshot;
        int tienGiam;
        Guid? maGiamGiaId = null;

        if (laBuoiHocThu)
        {
            (giaSnapshot, tienGiam) = TinhGiaBuoiHocDauTien(yeuCau.HinhThuc);
        }
        else
        {
            giaSnapshot = giaSuMonHoc.GiaMoiGio;
            tienGiam = 0;
            var tienGoc = Math.Max(0, (int)Math.Round(giaSnapshot * (yeuCau.ThoiLuongPhut / 60.0), MidpointRounding.AwayFromZero));

            if (!string.IsNullOrWhiteSpace(maNhap) && tienGoc > 0)
            {
                var mgg = await _db.MaGiamGias
                    .AsNoTracking()
                    .FirstOrDefaultAsync(x => x.Ma == maNhap, cancellationToken);

                var soLanDaDung = mgg is null
                    ? 0
                    : await _db.DonDatLichs
                        .AsNoTracking()
                        .CountAsync(d => d.MaGiamGiaId == mgg.Id, cancellationToken);

                if (mgg is null ||
                    !mgg.DangHoatDong ||
                    nowUtc < mgg.BatDauLuc ||
                    nowUtc > mgg.HetHanLuc ||
                    soLanDaDung >= mgg.SoLuotToiDa ||
                    tienGoc < mgg.GiaTriDonToiThieu)
                {
                    throw new LoiUngDungException("MA_GIAM_GIA_SAI", "Mã giảm giá không hợp lệ, đã hết hạn hoặc không đủ điều kiện áp dụng.", 422);
                }

                tienGiam = mgg.Loai == LoaiMaGiamGia.PHAN_TRAM
                    ? Math.Min(tienGoc, (int)Math.Round(tienGoc * (mgg.GiaTri / 100.0), MidpointRounding.AwayFromZero))
                    : Math.Min(tienGoc, Math.Max(0, mgg.GiaTri));
                maGiamGiaId = mgg.Id;
            }
        }

        // hanPhanHoi = min(now + 24h, batDauLuc)
        var han24h = nowUtc.AddHours(24);
        var hanPhanHoi = han24h < batDauUtc ? han24h : batDauUtc;

        var maDon = $"BK-{batDauVn:yyyyMMdd}-{Random.Shared.Next(1000, 9999)}";
        while (await _db.DonDatLichs.AnyAsync(d => d.MaDon == maDon, cancellationToken))
        {
            maDon = $"BK-{batDauVn:yyyyMMdd}-{Random.Shared.Next(1000, 9999)}";
        }

        var don = new DonDatLich
        {
            MaDon = maDon,
            HocSinhId = hocSinhId,
            GiaSuMonHocId = giaSuMonHoc.Id,
            MaGiamGiaId = maGiamGiaId,
            HinhThuc = yeuCau.HinhThuc,
            DiaChiHocSinh = diaChiSach,
            BatDauLuc = batDauUtc,
            KetThucLuc = ketThucUtc,
            GiaMoiGio = giaSnapshot,
            TienGiam = tienGiam,
            TrangThai = TrangThaiDonDatLich.CHO_XAC_NHAN,
            LaBuoiHocThu = laBuoiHocThu,
            HanPhanHoi = hanPhanHoi,
            TaoLuc = nowUtc
        };

        var moTaBuoi = laBuoiHocThu
            ? "buổi học thử Online miễn phí (60 phút)"
            : "buổi học";

        _db.DonDatLichs.Add(don);
        _db.ThongBaos.Add(new ThongBao
        {
            NguoiNhanId = giaSu.Id,
            Loai = LoaiThongBao.DAT_LICH_MOI,
            TieuDe = $"Yêu cầu đặt lịch mới ({maDon})",
            NoiDung = $"{hocSinh.HoTen} vừa đặt {moTaBuoi} môn {giaSuMonHoc.MonHoc?.Ten ?? "học"} lúc {batDauVn:HH:mm dd/MM/yyyy}.",
            TaoLuc = nowUtc
        });

        await _db.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);

        don.HocSinh = hocSinh;
        don.GiaSuMonHoc = giaSuMonHoc;
        return AnhXaChiTiet(don);
    }

    /// <summary>Các đơn của người đang đăng nhập, là học sinh hoặc gia sư.</summary>
    public async Task<IReadOnlyList<DonDatLichChiTietDto>> LayDsDonCuaToiAsync(
        Guid nguoiDungId,
        VaiTro vaiTro,
        CancellationToken cancellationToken = default)
    {
        var truyVan = _db.DonDatLichs
            .AsNoTracking()
            .Include(d => d.HocSinh)
            .Include(d => d.GiaSuMonHoc)!.ThenInclude(m => m!.GiaSu)
            .Include(d => d.GiaSuMonHoc)!.ThenInclude(m => m!.MonHoc)
            .Include(d => d.DsThanhToan)
            .Include(d => d.DanhGia)
            .Include(d => d.DeXuatDoiLich)
            .AsQueryable();

        truyVan = vaiTro == VaiTro.GIA_SU
            ? truyVan.Where(d => d.GiaSuMonHoc != null && d.GiaSuMonHoc.GiaSuId == nguoiDungId)
            : truyVan.Where(d => d.HocSinhId == nguoiDungId);

        var ds = await truyVan
            .OrderByDescending(d => d.TaoLuc)
            .Take(200)
            .ToListAsync(cancellationToken);

        return ds.Select(AnhXaChiTiet).ToList();
    }

    /// <summary>
    /// Gia sư nhận lớp. Chỉ nhận khi học phí đã được giữ; các đơn chờ khác trùng giờ bị từ chối và hoàn tiền.
    /// </summary>
    public async Task<DonDatLichChiTietDto> XacNhanDonAsync(
        Guid giaSuId,
        Guid donId,
        CancellationToken cancellationToken = default)
    {
        await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);
        await KhoaUngDungSqlHelper.KhoaTaiNguyenTrongGiaoDichAsync(
            _db,
            [$"don:{donId:N}", $"gia-su:{giaSuId:N}"],
            cancellationToken);

        var don = await _db.DonDatLichs
            .Include(d => d.HocSinh)
            .Include(d => d.GiaSuMonHoc)!.ThenInclude(m => m!.GiaSu)
            .Include(d => d.GiaSuMonHoc)!.ThenInclude(m => m!.MonHoc)
            .Include(d => d.DsThanhToan)
            .Include(d => d.DeXuatDoiLich)
            .FirstOrDefaultAsync(d => d.Id == donId, cancellationToken)
            ?? throw new LoiUngDungException("KHONG_TIM_THAY", "Không tìm thấy đơn đặt lịch.", 404);

        if (don.GiaSuMonHoc?.GiaSuId != giaSuId)
        {
            throw new LoiUngDungException("KHONG_CO_QUYEN", "Bạn không có quyền xác nhận đơn đặt lịch này.", 403);
        }

        if (don.TrangThai != TrangThaiDonDatLich.CHO_XAC_NHAN)
        {
            throw new LoiUngDungException("CHUYEN_TRANG_THAI_SAI", "Chỉ có thể xác nhận đơn đang chờ phản hồi.", 409);
        }

        // Quy tắc Prepaid Escrow: đơn có phí bắt buộc đã thanh toán tạm giữ (DANG_GIU) trước khi gia sư xác nhận
        if (don.TongTien > 0)
        {
            var daTamGiu = don.DsThanhToan.Any(t => t.TrangThai == TrangThaiThanhToan.DANG_GIU);
            if (!daTamGiu)
            {
                throw new LoiUngDungException(
                    "DON_CHUA_THANH_TOAN",
                    "Đơn đặt lịch có phí chỉ có thể xác nhận sau khi học sinh hoàn tất thanh toán tạm giữ (Escrow).",
                    409);
            }
        }

        // Phòng thủ 1: Chặn nếu gia sư đã có đơn DA_XAC_NHAN hoặc TRANH_CHAP trùng khung giờ
        var daCoDonXacNhanTrung = await _db.DonDatLichs
            .AsNoTracking()
            .AnyAsync(d =>
                d.Id != don.Id &&
                d.GiaSuMonHoc != null &&
                d.GiaSuMonHoc.GiaSuId == giaSuId &&
                (d.TrangThai == TrangThaiDonDatLich.DA_XAC_NHAN ||
                 d.TrangThai == TrangThaiDonDatLich.TRANH_CHAP) &&
                d.BatDauLuc < don.KetThucLuc &&
                d.KetThucLuc > don.BatDauLuc,
                cancellationToken);

        if (daCoDonXacNhanTrung)
        {
            throw new LoiUngDungException(
                "GIA_SU_TRUNG_LICH",
                "Bạn đã có buổi học khác đã xác nhận hoặc đang tranh chấp trong khung giờ này.",
                409);
        }

        // Phòng thủ 2: Nếu dữ liệu cũ/bất thường có các đơn CHO_XAC_NHAN khác trùng giờ => tự động từ chối + hoàn 100% về ví học sinh nếu đã DANG_GIU
        var dsDonChoTrung = await _db.DonDatLichs
            .Include(d => d.DsThanhToan)
            .Where(d =>
                d.Id != don.Id &&
                d.GiaSuMonHoc != null &&
                d.GiaSuMonHoc.GiaSuId == giaSuId &&
                d.TrangThai == TrangThaiDonDatLich.CHO_XAC_NHAN &&
                d.BatDauLuc < don.KetThucLuc &&
                d.KetThucLuc > don.BatDauLuc)
            .OrderBy(d => d.HocSinhId)
            .ToListAsync(cancellationToken);

        foreach (var donTrung in dsDonChoTrung)
        {
            donTrung.TrangThai = TrangThaiDonDatLich.BI_TU_CHOI;
            donTrung.LyDoHuy = "Khung giờ này đã được gia sư xác nhận cho một buổi học khác.";
            _db.ThongBaos.Add(new ThongBao
            {
                NguoiNhanId = donTrung.HocSinhId,
                Loai = LoaiThongBao.TU_CHOI_LICH,
                TieuDe = $"Đơn đặt lịch {donTrung.MaDon} chưa được nhận",
                NoiDung = $"{donTrung.LyDoHuy} Học phí đã thanh toán (nếu có) được hoàn 100% về ví.",
                TaoLuc = DateTime.UtcNow
            });

            var ttTrung = donTrung.DsThanhToan.FirstOrDefault();
            if (ttTrung is { TrangThai: TrangThaiThanhToan.DANG_GIU })
            {
                await _viVaTaiChinh.HoanToanBoVeViHocSinhTrongGiaoDichAsync(
                    ttTrung,
                    donTrung.HocSinhId,
                    $"Hoàn tiền 100% do đơn {donTrung.MaDon} tự động từ chối vì gia sư đã xác nhận ca trùng giờ",
                    cancellationToken: cancellationToken);
            }
            else if (ttTrung is { TrangThai: TrangThaiThanhToan.CHO_THANH_TOAN })
            {
                ttTrung.TrangThai = TrangThaiThanhToan.THAT_BAI;
            }
        }

        BoDeXuatDoiLich(don);
        don.TrangThai = TrangThaiDonDatLich.DA_XAC_NHAN;
        if (don.HinhThuc == HinhThucBuoiHoc.TRUC_TUYEN && string.IsNullOrWhiteSpace(don.PhongHocUrl))
        {
            don.PhongHocUrl = $"/pages/phong-hoc.html?donId={don.Id}";
        }

        var batDauVn = don.BatDauLuc.AddHours(7);
        _db.ThongBaos.Add(new ThongBao
        {
            NguoiNhanId = don.HocSinhId,
            Loai = LoaiThongBao.XAC_NHAN_LICH,
            TieuDe = $"Gia sư đã xác nhận lịch học ({don.MaDon})",
            NoiDung = $"{don.GiaSuMonHoc?.GiaSu?.HoTen ?? "Gia sư"} đã xác nhận buổi học lúc {batDauVn:HH:mm dd/MM/yyyy}.",
            TaoLuc = DateTime.UtcNow
        });

        await _db.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);
        return AnhXaChiTiet(don);
    }

    /// <summary>Gia sư từ chối đơn, học phí đang giữ được hoàn lại toàn bộ.</summary>
    public async Task<DonDatLichChiTietDto> TuChoiDonAsync(
        Guid giaSuId,
        Guid donId,
        string lyDo,
        CancellationToken cancellationToken = default)
    {
        var lyDoSach = lyDo?.Trim() ?? string.Empty;
        if (lyDoSach.Length < 3)
        {
            throw new LoiUngDungException("DU_LIEU_KHONG_HOP_LE", "Vui lòng nhập lý do từ chối (tối thiểu 3 ký tự).", 400);
        }

        await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);
        await KhoaUngDungSqlHelper.KhoaTaiNguyenTrongGiaoDichAsync(_db, [$"don:{donId:N}"], cancellationToken);

        var don = await _db.DonDatLichs
            .Include(d => d.HocSinh)
            .Include(d => d.GiaSuMonHoc)!.ThenInclude(m => m!.GiaSu)
            .Include(d => d.GiaSuMonHoc)!.ThenInclude(m => m!.MonHoc)
            .Include(d => d.DsThanhToan)
            .Include(d => d.DeXuatDoiLich)
            .FirstOrDefaultAsync(d => d.Id == donId, cancellationToken)
            ?? throw new LoiUngDungException("KHONG_TIM_THAY", "Không tìm thấy đơn đặt lịch.", 404);

        if (don.GiaSuMonHoc?.GiaSuId != giaSuId)
        {
            throw new LoiUngDungException("KHONG_CO_QUYEN", "Bạn không có quyền từ chối đơn đặt lịch này.", 403);
        }

        if (don.TrangThai != TrangThaiDonDatLich.CHO_XAC_NHAN)
        {
            throw new LoiUngDungException("CHUYEN_TRANG_THAI_SAI", "Chỉ có thể từ chối đơn đang chờ xác nhận.", 409);
        }

        BoDeXuatDoiLich(don);
        don.TrangThai = TrangThaiDonDatLich.BI_TU_CHOI;
        don.LyDoHuy = lyDoSach;

        var tt = don.DsThanhToan.FirstOrDefault();
        if (tt is { TrangThai: TrangThaiThanhToan.DANG_GIU })
        {
            await _viVaTaiChinh.HoanToanBoVeViHocSinhTrongGiaoDichAsync(
                tt,
                don.HocSinhId,
                $"Hoàn tiền 100% do gia sư từ chối đơn {don.MaDon}",
                cancellationToken: cancellationToken);
        }
        else if (tt is { TrangThai: TrangThaiThanhToan.CHO_THANH_TOAN })
        {
            tt.TrangThai = TrangThaiThanhToan.THAT_BAI;
        }

        _db.ThongBaos.Add(new ThongBao
        {
            NguoiNhanId = don.HocSinhId,
            Loai = LoaiThongBao.TU_CHOI_LICH,
            TieuDe = $"Đơn đặt lịch {don.MaDon} chưa được nhận",
            NoiDung = $"Gia sư chưa thể nhận buổi học này. Lý do: {lyDoSach}",
            TaoLuc = DateTime.UtcNow
        });

        await _db.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);
        return AnhXaChiTiet(don);
    }

    /// <summary>Hủy đơn trước giờ học, học sinh nhận lại toàn bộ học phí.</summary>
    public async Task<DonDatLichChiTietDto> HuyDonAsync(
        Guid nguoiDungId,
        VaiTro vaiTro,
        Guid donId,
        string lyDo,
        CancellationToken cancellationToken = default)
    {
        var lyDoSach = lyDo?.Trim() ?? string.Empty;
        if (lyDoSach.Length < 3)
        {
            throw new LoiUngDungException("DU_LIEU_KHONG_HOP_LE", "Vui lòng nhập lý do hủy lịch (tối thiểu 3 ký tự).", 400);
        }

        await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);
        await KhoaUngDungSqlHelper.KhoaTaiNguyenTrongGiaoDichAsync(_db, [$"don:{donId:N}"], cancellationToken);

        var don = await _db.DonDatLichs
            .Include(d => d.HocSinh)
            .Include(d => d.GiaSuMonHoc)!.ThenInclude(m => m!.GiaSu)
            .Include(d => d.GiaSuMonHoc)!.ThenInclude(m => m!.MonHoc)
            .Include(d => d.DsThanhToan)
            .Include(d => d.DeXuatDoiLich)
            .FirstOrDefaultAsync(d => d.Id == donId, cancellationToken)
            ?? throw new LoiUngDungException("KHONG_TIM_THAY", "Không tìm thấy đơn đặt lịch.", 404);

        var laChuDon = (vaiTro == VaiTro.HOC_SINH && don.HocSinhId == nguoiDungId) ||
                       (vaiTro == VaiTro.GIA_SU && don.GiaSuMonHoc?.GiaSuId == nguoiDungId);
        if (!laChuDon)
        {
            throw new LoiUngDungException("KHONG_CO_QUYEN", "Bạn không có quyền hủy đơn đặt lịch này.", 403);
        }

        if (don.TrangThai is not (TrangThaiDonDatLich.CHO_XAC_NHAN or TrangThaiDonDatLich.DA_XAC_NHAN) ||
            DateTime.UtcNow >= don.BatDauLuc)
        {
            throw new LoiUngDungException("CHUYEN_TRANG_THAI_SAI", "Đơn này không thể hủy ở trạng thái hoặc thời điểm hiện tại.", 409);
        }

        BoDeXuatDoiLich(don);
        don.TrangThai = TrangThaiDonDatLich.DA_HUY;
        don.LyDoHuy = lyDoSach;

        var daTamGiu = don.DsThanhToan.Any(t => t.TrangThai == TrangThaiThanhToan.DANG_GIU);
        _db.ThongBaos.Add(new ThongBao
        {
            NguoiNhanId = vaiTro == VaiTro.HOC_SINH ? don.GiaSuMonHoc!.GiaSuId : don.HocSinhId,
            Loai = LoaiThongBao.TU_CHOI_LICH,
            TieuDe = $"Buổi học {don.MaDon} đã bị hủy",
            NoiDung = $"{TenCuaBen(don, vaiTro)} đã hủy buổi học lúc {don.BatDauLuc.AddHours(7):HH:mm dd/MM/yyyy}. Lý do: {lyDoSach}" +
                      (vaiTro == VaiTro.GIA_SU && daTamGiu ? " Học phí đã được hoàn 100% về Ví học tập của bạn." : string.Empty),
            TaoLuc = DateTime.UtcNow
        });

        // Hoàn 100% về Ví Học sinh nếu đơn đã thanh toán tạm giữ (Escrow)
        var tt = don.DsThanhToan.FirstOrDefault();
        if (tt is { TrangThai: TrangThaiThanhToan.DANG_GIU })
        {
            await _viVaTaiChinh.HoanToanBoVeViHocSinhTrongGiaoDichAsync(
                tt,
                don.HocSinhId,
                $"Hoàn tiền 100% do hủy đơn {don.MaDon} trước giờ học",
                cancellationToken: cancellationToken);
        }
        else if (tt is { TrangThai: TrangThaiThanhToan.CHO_THANH_TOAN })
        {
            tt.TrangThai = TrangThaiThanhToan.THAT_BAI;
        }

        await _db.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);
        return AnhXaChiTiet(don);
    }

    /// <summary>
    /// Đổi giờ một buổi học. Đơn gia sư chưa nhận mà học sinh đổi thì áp dụng ngay (gia sư vẫn phải xác nhận đơn);
    /// các trường hợp còn lại chỉ tạo đề xuất và giữ nguyên giờ cũ cho tới khi bên kia đồng ý.
    /// </summary>
    public async Task<DonDatLichChiTietDto> DoiLichDonAsync(
        Guid nguoiDungId,
        VaiTro vaiTro,
        Guid donId,
        DoiLichDonYeuCauDto yeuCau,
        CancellationToken cancellationToken = default)
    {
        var lyDoSach = LamSachLyDoDoiLich(yeuCau.LyDo);
        var nowUtc = DateTime.UtcNow;
        var batDauMoiUtc = yeuCau.BatDauLucMoi.Kind == DateTimeKind.Utc
            ? yeuCau.BatDauLucMoi
            : yeuCau.BatDauLucMoi.ToUniversalTime();

        await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);
        var (don, giaSuId) = await KhoaVaNapDonDoiLichAsync(nguoiDungId, vaiTro, donId, cancellationToken);

        if (nowUtc.AddHours(SoGioDoiLichToiThieu) > don.BatDauLuc)
        {
            throw new LoiUngDungException("DOI_LICH_QUA_SAT", $"Chỉ hỗ trợ đổi lịch trước giờ học hiện tại ít nhất {SoGioDoiLichToiThieu} giờ.", 422);
        }

        var ketThucMoiUtc = await KiemTraGioMoiAsync(don, giaSuId, batDauMoiUtc, nowUtc, cancellationToken);
        var batDauMoiVn = batDauMoiUtc.AddHours(7);
        var apDungNgay = vaiTro == VaiTro.HOC_SINH && don.TrangThai == TrangThaiDonDatLich.CHO_XAC_NHAN;

        if (apDungNgay)
        {
            BoDeXuatDoiLich(don);
            ApDungDoiLich(don, nguoiDungId, batDauMoiUtc, ketThucMoiUtc, lyDoSach, nowUtc);
            GuiThongBaoDoiLich(
                giaSuId,
                $"Cập nhật khung giờ buổi học ({don.MaDon})",
                $"{TenCuaBen(don, vaiTro)} đã đổi giờ học đơn đang chờ bạn xác nhận sang {batDauMoiVn:HH:mm dd/MM/yyyy}.{ChuThichLyDo(lyDoSach)}",
                nowUtc);
        }
        else
        {
            if (don.DeXuatDoiLich is { } dangCho && dangCho.HetHanLuc > nowUtc)
            {
                throw new LoiUngDungException(
                    "DANG_CO_DE_XUAT_DOI_LICH",
                    dangCho.NguoiDeXuatId == nguoiDungId
                        ? "Bạn đã gửi một đề xuất đổi giờ đang chờ phản hồi. Hãy rút lại trước khi gửi đề xuất mới."
                        : "Bên kia đang chờ bạn phản hồi một đề xuất đổi giờ. Hãy đồng ý hoặc từ chối trước.",
                    409);
            }

            // Hết hạn sau 24 giờ, nhưng luôn trước giờ học (cũ và mới) ít nhất 2 giờ
            var hetHan = new[] { nowUtc.AddHours(24), don.BatDauLuc.AddHours(-2), batDauMoiUtc.AddHours(-2) }.Min();
            if (hetHan < nowUtc.AddMinutes(30))
            {
                throw new LoiUngDungException("DAT_LICH_QUA_SAT", "Khung giờ mới quá gần, bên kia không đủ thời gian để phản hồi.", 422);
            }

            if (don.DeXuatDoiLich is null)
            {
                don.DeXuatDoiLich = new DeXuatDoiLich { DonDatLichId = don.Id };
                _db.DeXuatDoiLichs.Add(don.DeXuatDoiLich);
            }

            don.DeXuatDoiLich.NguoiDeXuatId = nguoiDungId;
            don.DeXuatDoiLich.BatDauLucMoi = batDauMoiUtc;
            don.DeXuatDoiLich.KetThucLucMoi = ketThucMoiUtc;
            don.DeXuatDoiLich.LyDo = lyDoSach;
            don.DeXuatDoiLich.HetHanLuc = hetHan;
            don.DeXuatDoiLich.TaoLuc = nowUtc;

            GuiThongBaoDoiLich(
                vaiTro == VaiTro.HOC_SINH ? giaSuId : don.HocSinhId,
                $"Đề xuất đổi giờ cần bạn phản hồi ({don.MaDon})",
                $"{TenCuaBen(don, vaiTro)} muốn đổi buổi học từ {don.BatDauLuc.AddHours(7):HH:mm dd/MM/yyyy} sang {batDauMoiVn:HH:mm dd/MM/yyyy}.{ChuThichLyDo(lyDoSach)} Vui lòng phản hồi trước {hetHan.AddHours(7):HH:mm dd/MM/yyyy}, quá hạn sẽ giữ nguyên giờ cũ.",
                nowUtc);
        }

        await _db.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);
        return AnhXaChiTiet(don);
    }

    /// <summary>Bên nhận đồng ý thì giờ mới có hiệu lực, từ chối thì giữ giờ cũ.</summary>
    public async Task<DonDatLichChiTietDto> PhanHoiDoiLichAsync(
        Guid nguoiDungId,
        VaiTro vaiTro,
        Guid donId,
        PhanHoiDoiLichYeuCauDto yeuCau,
        CancellationToken cancellationToken = default)
    {
        var lyDoSach = LamSachLyDoDoiLich(yeuCau.LyDo);
        var nowUtc = DateTime.UtcNow;

        await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);
        var (don, giaSuId) = await KhoaVaNapDonDoiLichAsync(nguoiDungId, vaiTro, donId, cancellationToken);
        var deXuat = LayDeXuatConHieuLuc(don, nowUtc);

        if (deXuat.NguoiDeXuatId == nguoiDungId)
        {
            throw new LoiUngDungException("KHONG_DUOC_TU_THAO_TAC", "Bạn không thể tự phản hồi đề xuất do chính mình gửi.", 422);
        }

        var batDauMoiVn = deXuat.BatDauLucMoi.AddHours(7);
        if (yeuCau.DongY)
        {
            // Lịch có thể đã thay đổi từ lúc gửi đề xuất nên phải kiểm tra lại toàn bộ
            var ketThucMoiUtc = await KiemTraGioMoiAsync(don, giaSuId, deXuat.BatDauLucMoi, nowUtc, cancellationToken);
            ApDungDoiLich(don, deXuat.NguoiDeXuatId, deXuat.BatDauLucMoi, ketThucMoiUtc, deXuat.LyDo, nowUtc);
        }

        GuiThongBaoDoiLich(
            deXuat.NguoiDeXuatId,
            yeuCau.DongY ? $"Đề xuất đổi giờ được đồng ý ({don.MaDon})" : $"Đề xuất đổi giờ bị từ chối ({don.MaDon})",
            yeuCau.DongY
                ? $"{TenCuaBen(don, vaiTro)} đã đồng ý. Buổi học chuyển sang {batDauMoiVn:HH:mm dd/MM/yyyy}."
                : $"{TenCuaBen(don, vaiTro)} không đồng ý đổi giờ. Buổi học giữ nguyên lúc {don.BatDauLuc.AddHours(7):HH:mm dd/MM/yyyy}.{ChuThichLyDo(lyDoSach)}",
            nowUtc);
        BoDeXuatDoiLich(don);

        await _db.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);
        return AnhXaChiTiet(don);
    }

    /// <summary>Người gửi rút lại đề xuất khi bên kia chưa trả lời.</summary>
    public async Task<DonDatLichChiTietDto> RutLaiDoiLichAsync(
        Guid nguoiDungId,
        VaiTro vaiTro,
        Guid donId,
        CancellationToken cancellationToken = default)
    {
        var nowUtc = DateTime.UtcNow;
        await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);
        var (don, giaSuId) = await KhoaVaNapDonDoiLichAsync(nguoiDungId, vaiTro, donId, cancellationToken);
        var deXuat = LayDeXuatConHieuLuc(don, nowUtc);

        if (deXuat.NguoiDeXuatId != nguoiDungId)
        {
            throw new LoiUngDungException("KHONG_CO_QUYEN", "Chỉ người gửi đề xuất mới được rút lại.", 403);
        }

        BoDeXuatDoiLich(don);
        GuiThongBaoDoiLich(
            vaiTro == VaiTro.HOC_SINH ? giaSuId : don.HocSinhId,
            $"Đề xuất đổi giờ đã được rút lại ({don.MaDon})",
            $"{TenCuaBen(don, vaiTro)} đã rút lại đề xuất đổi giờ. Buổi học giữ nguyên lúc {don.BatDauLuc.AddHours(7):HH:mm dd/MM/yyyy}.",
            nowUtc);

        await _db.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);
        return AnhXaChiTiet(don);
    }

    /// <summary>Kiểm tra lý do không quá 300 ký tự và không chứa nội dung bị cấm.</summary>
    private string? LamSachLyDoDoiLich(string? lyDo)
    {
        if (string.IsNullOrWhiteSpace(lyDo))
        {
            return null;
        }

        var lyDoSach = lyDo.Trim();
        if (lyDoSach.Length > 300)
        {
            throw new LoiUngDungException("DU_LIEU_KHONG_HOP_LE", "Lý do tối đa 300 ký tự.", 400);
        }

        _kiemDuyet.BatBuocNoiDungNguoiDungHopLe([("lyDo", lyDoSach, false)]);
        return lyDoSach;
    }

    /// <summary>Kiểm tra quyền, khóa đơn cùng lịch hai bên rồi nạp đơn. Phải gọi bên trong giao dịch.</summary>
    private async Task<(DonDatLich Don, Guid GiaSuId)> KhoaVaNapDonDoiLichAsync(
        Guid nguoiDungId,
        VaiTro vaiTro,
        Guid donId,
        CancellationToken cancellationToken)
    {
        var chuDon = await _db.DonDatLichs
            .AsNoTracking()
            .Where(d => d.Id == donId)
            .Select(d => new { d.HocSinhId, d.GiaSuMonHoc!.GiaSuId })
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new LoiUngDungException("KHONG_TIM_THAY", "Không tìm thấy đơn đặt lịch.", 404);

        var laChuDon = (vaiTro == VaiTro.HOC_SINH && chuDon.HocSinhId == nguoiDungId) ||
                       (vaiTro == VaiTro.GIA_SU && chuDon.GiaSuId == nguoiDungId);
        if (!laChuDon)
        {
            throw new LoiUngDungException("KHONG_CO_QUYEN", "Bạn không có quyền đổi lịch đơn này.", 403);
        }

        await KhoaUngDungSqlHelper.KhoaTaiNguyenTrongGiaoDichAsync(
            _db,
            [$"don:{donId:N}", $"gia-su:{chuDon.GiaSuId:N}", $"hoc-sinh:{chuDon.HocSinhId:N}"],
            cancellationToken);

        var don = await _db.DonDatLichs
            .Include(d => d.HocSinh)
            .Include(d => d.GiaSuMonHoc)!.ThenInclude(m => m!.GiaSu)
            .Include(d => d.GiaSuMonHoc)!.ThenInclude(m => m!.MonHoc)
            .Include(d => d.DsThanhToan)
            .Include(d => d.DanhGia)
            .Include(d => d.DeXuatDoiLich)
            .FirstOrDefaultAsync(d => d.Id == donId, cancellationToken)
            ?? throw new LoiUngDungException("KHONG_TIM_THAY", "Không tìm thấy đơn đặt lịch.", 404);

        if (don.TrangThai is not (TrangThaiDonDatLich.CHO_XAC_NHAN or TrangThaiDonDatLich.DA_XAC_NHAN))
        {
            throw new LoiUngDungException("CHUYEN_TRANG_THAI_SAI", "Chỉ có thể đổi lịch cho đơn đang chờ xác nhận hoặc đã xác nhận.", 409);
        }

        return (don, chuDon.GiaSuId);
    }

    /// <summary>Lấy đề xuất đổi giờ còn hạn, không có thì báo lỗi.</summary>
    private static DeXuatDoiLich LayDeXuatConHieuLuc(DonDatLich don, DateTime nowUtc) =>
        don.DeXuatDoiLich is { } dx && dx.HetHanLuc > nowUtc
            ? dx
            : throw new LoiUngDungException("KHONG_CO_DE_XUAT_DOI_LICH", "Đề xuất đổi giờ không còn hiệu lực.", 409);

    private void BoDeXuatDoiLich(DonDatLich don)
    {
        if (don.DeXuatDoiLich is { } dx)
        {
            _db.DeXuatDoiLichs.Remove(dx);
            don.DeXuatDoiLich = null;
        }
    }

    private static string TenCuaBen(DonDatLich don, VaiTro vaiTro) => vaiTro == VaiTro.HOC_SINH
        ? (don.HocSinh?.HoTen ?? "Học sinh")
        : (don.GiaSuMonHoc?.GiaSu?.HoTen ?? "Gia sư");

    private static string ChuThichLyDo(string? lyDo) =>
        string.IsNullOrWhiteSpace(lyDo) ? string.Empty : $" Lý do: {lyDo}";

    private void GuiThongBaoDoiLich(Guid nguoiNhanId, string tieuDe, string noiDung, DateTime nowUtc) =>
        _db.ThongBaos.Add(new ThongBao
        {
            NguoiNhanId = nguoiNhanId,
            Loai = LoaiThongBao.XAC_NHAN_LICH,
            TieuDe = tieuDe,
            NoiDung = noiDung,
            TaoLuc = nowUtc
        });

    /// <summary>Ghi giờ mới vào đơn và lưu nhật ký thay đổi.</summary>
    private void ApDungDoiLich(
        DonDatLich don,
        Guid nguoiDoiId,
        DateTime batDauMoiUtc,
        DateTime ketThucMoiUtc,
        string? lyDo,
        DateTime nowUtc)
    {
        var cuJson = System.Text.Json.JsonSerializer.Serialize(new { don.BatDauLuc, don.KetThucLuc });

        don.BatDauLuc = batDauMoiUtc;
        don.KetThucLuc = ketThucMoiUtc;
        if (don.TrangThai == TrangThaiDonDatLich.CHO_XAC_NHAN)
        {
            var han24h = nowUtc.AddHours(24);
            don.HanPhanHoi = han24h < batDauMoiUtc ? han24h : batDauMoiUtc;
        }

        _db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            NguoiDungId = nguoiDoiId,
            HanhDong = HanhDongDoiLich,
            DoiTuong = $"DonDatLich:{don.Id}",
            GiaTriCuJson = cuJson,
            GiaTriMoiJson = System.Text.Json.JsonSerializer.Serialize(new { don.BatDauLuc, don.KetThucLuc, LyDo = lyDo }),
            TaoLuc = nowUtc
        });
    }

    /// <summary>Kiểm tra số lần đổi, khung giờ rảnh và trùng lịch hai bên; trả về giờ kết thúc mới.</summary>
    private async Task<DateTime> KiemTraGioMoiAsync(
        DonDatLich don,
        Guid giaSuId,
        DateTime batDauMoiUtc,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        if (batDauMoiUtc < nowUtc.AddHours(2))
        {
            throw new LoiUngDungException("DAT_LICH_QUA_SAT", "Khung giờ mới phải cách thời điểm hiện tại ít nhất 2 giờ.", 422);
        }

        if (batDauMoiUtc > nowUtc.AddDays(60))
        {
            throw new LoiUngDungException("DAT_LICH_QUA_XA", "Chỉ hỗ trợ đổi lịch trong phạm vi tối đa 60 ngày tới.", 422);
        }

        // Đếm trong giao dịch đã khóa đơn nên hai yêu cầu song song không thể cùng vượt giới hạn
        var doiTuongDon = $"DonDatLich:{don.Id}";
        var soLanDaDoi = await _db.AuditLogs
            .CountAsync(a => a.HanhDong == HanhDongDoiLich && a.DoiTuong == doiTuongDon, cancellationToken);
        if (soLanDaDoi >= SoLanDoiLichToiDa)
        {
            throw new LoiUngDungException("VUOT_SO_LAN_DOI_LICH", $"Mỗi buổi học chỉ được đổi lịch tối đa {SoLanDoiLichToiDa} lần.", 422);
        }

        var thoiLuongPhut = Math.Max(30, (int)Math.Round((don.KetThucLuc - don.BatDauLuc).TotalMinutes));
        var ketThucMoiUtc = batDauMoiUtc.AddMinutes(thoiLuongPhut);

        if (Math.Abs((batDauMoiUtc - don.BatDauLuc).TotalMinutes) < 1)
        {
            throw new LoiUngDungException("DU_LIEU_KHONG_HOP_LE", "Khung giờ mới trùng với khung giờ hiện tại của đơn.", 400);
        }

        var batDauMoiVn = batDauMoiUtc.AddHours(7);
        var ketThucMoiVn = ketThucMoiUtc.AddHours(7);
        var ngayMoiVn = DateOnly.FromDateTime(batDauMoiVn);
        if (DateOnly.FromDateTime(ketThucMoiVn) != ngayMoiVn &&
            !(ketThucMoiVn.Hour == 0 && ketThucMoiVn.Minute == 0 && DateOnly.FromDateTime(ketThucMoiVn) == ngayMoiVn.AddDays(1)))
        {
            throw new LoiUngDungException("KHUNG_GIO_KHONG_RANH", "Buổi học phải nằm trọn trong cùng một ngày.", 422);
        }

        var dsTrong = await _giaSuService.LayKhungGioTrongAsync(giaSuId, ngayMoiVn, ngayMoiVn, cancellationToken, boQuaDonId: don.Id);
        var bdPhut = batDauMoiVn.Hour * 60 + batDauMoiVn.Minute;
        var ktPhut = DateOnly.FromDateTime(ketThucMoiVn) > ngayMoiVn ? 1440 : ketThucMoiVn.Hour * 60 + ketThucMoiVn.Minute;

        var khopKhungRanh = dsTrong.Any(slot =>
        {
            if (!TimeOnly.TryParse(slot.GioBatDau, out var sBd) || !TimeOnly.TryParse(slot.GioKetThuc, out var sKt))
                return false;
            return bdPhut >= (sBd.Hour * 60 + sBd.Minute) && ktPhut <= (sKt.Hour * 60 + sKt.Minute);
        });

        if (!khopKhungRanh)
        {
            throw new LoiUngDungException("KHUNG_GIO_KHONG_RANH", "Khung giờ mới nằm ngoài lịch trống khả dụng của gia sư.", 422);
        }

        var trungHocSinh = await _db.DonDatLichs
            .AsNoTracking()
            .AnyAsync(d =>
                d.Id != don.Id &&
                d.HocSinhId == don.HocSinhId &&
                (d.TrangThai == TrangThaiDonDatLich.CHO_XAC_NHAN ||
                 d.TrangThai == TrangThaiDonDatLich.DA_XAC_NHAN ||
                 d.TrangThai == TrangThaiDonDatLich.TRANH_CHAP) &&
                d.BatDauLuc < ketThucMoiUtc &&
                d.KetThucLuc > batDauMoiUtc,
                cancellationToken);

        if (trungHocSinh)
        {
            throw new LoiUngDungException("HOC_SINH_TRUNG_LICH", "Học sinh đã có lịch học khác trùng với khung giờ mới.", 409);
        }

        var trungGiaSu = await _db.DonDatLichs
            .AsNoTracking()
            .AnyAsync(d =>
                d.Id != don.Id &&
                d.GiaSuMonHoc != null &&
                d.GiaSuMonHoc.GiaSuId == giaSuId &&
                (d.TrangThai == TrangThaiDonDatLich.CHO_XAC_NHAN ||
                 d.TrangThai == TrangThaiDonDatLich.DA_XAC_NHAN ||
                 d.TrangThai == TrangThaiDonDatLich.TRANH_CHAP) &&
                d.BatDauLuc < ketThucMoiUtc &&
                d.KetThucLuc > batDauMoiUtc,
                cancellationToken);

        if (trungGiaSu)
        {
            throw new LoiUngDungException("GIA_SU_TRUNG_LICH", "Gia sư đã có lịch dạy khác trùng với khung giờ mới.", 409);
        }

        return ketThucMoiUtc;
    }

    /// <summary>
    /// Đặt gói 2 đến 12 tuần. Mọi tuần đều phải còn trống thì mới tạo; một tuần vướng thì không tạo đơn nào.
    /// </summary>
    public async Task<KetQuaDatLichLapDto> TaoDonDatLichLapAsync(
        Guid hocSinhId,
        TaoDonDatLichLapYeuCauDto yeuCau,
        CancellationToken cancellationToken = default)
    {
        if (yeuCau.SoTuanLap < 2 || yeuCau.SoTuanLap > SoTuanLapToiDa)
        {
            throw new LoiUngDungException("SO_TUAN_LAP_KHONG_HOP_LE", $"Đặt lịch định kỳ hỗ trợ từ 2 đến {SoTuanLapToiDa} tuần liên tiếp.", 422);
        }

        if (!ThoiLuongThuongHopLe.Contains(yeuCau.ThoiLuongPhut))
        {
            throw new LoiUngDungException("THOI_LUONG_KHONG_HOP_LE", "Thời lượng mỗi buổi trong gói định kỳ phải là 60, 90, 120 hoặc 180 phút.", 422);
        }

        var hocSinh = await _db.HocSinhs
            .FirstOrDefaultAsync(h => h.Id == hocSinhId, cancellationToken)
            ?? throw new LoiUngDungException("KHONG_TIM_THAY", "Không tìm thấy tài khoản học sinh.", 404);

        if (hocSinh.TrangThai != TrangThaiNguoiDung.HOAT_DONG)
        {
            throw new LoiUngDungException("TAI_KHOAN_BI_KHOA", "Tài khoản của bạn hiện không thể đặt lịch.", 403);
        }

        if (hocSinh.XacThucEmailLuc is null)
        {
            throw new LoiUngDungException("EMAIL_CHUA_XAC_THUC", "Vui lòng xác thực email trước khi đặt lịch học.", 403);
        }

        var giaSuMonHoc = await _db.GiaSuMonHocs
            .Include(m => m.GiaSu)
            .Include(m => m.MonHoc)
            .FirstOrDefaultAsync(m => m.Id == yeuCau.GiaSuMonHocId, cancellationToken)
            ?? throw new LoiUngDungException("KHONG_TIM_THAY", "Không tìm thấy môn dạy của gia sư.", 404);

        var giaSu = giaSuMonHoc.GiaSu
            ?? throw new LoiUngDungException("KHONG_TIM_THAY", "Không tìm thấy hồ sơ gia sư.", 404);

        if (giaSu.Id == hocSinhId)
        {
            throw new LoiUngDungException("KHONG_DUOC_TU_THAO_TAC", "Bạn không thể tự đặt lịch học với chính mình.", 422);
        }

        if (giaSu.TrangThaiHoSo != TrangThaiHoSoGiaSu.DA_DUYET || giaSu.TrangThai != TrangThaiNguoiDung.HOAT_DONG)
        {
            throw new LoiUngDungException("GIA_SU_KHONG_KHA_DUNG", "Gia sư này hiện chưa sẵn sàng nhận lớp công khai.", 422);
        }

        if (yeuCau.HinhThuc == HinhThucBuoiHoc.TRUC_TUYEN && !giaSu.DayTrucTuyen)
        {
            throw new LoiUngDungException("HINH_THUC_KHONG_HO_TRO", "Gia sư hiện không mở hình thức học trực tuyến.", 422);
        }

        if (yeuCau.HinhThuc == HinhThucBuoiHoc.TRUC_TIEP && !giaSu.DayTrucTiep)
        {
            throw new LoiUngDungException("HINH_THUC_KHONG_HO_TRO", "Gia sư hiện không nhận dạy trực tiếp tại nhà.", 422);
        }

        string? diaChiSach = null;
        if (yeuCau.HinhThuc == HinhThucBuoiHoc.TRUC_TIEP)
        {
            diaChiSach = yeuCau.DiaChiHocSinh?.Trim();
            if (string.IsNullOrWhiteSpace(diaChiSach) || diaChiSach.Length < 5)
            {
                throw new LoiUngDungException("DU_LIEU_KHONG_HOP_LE", "Vui lòng nhập địa chỉ học trực tiếp (tối thiểu 5 ký tự).", 400);
            }
            _kiemDuyet.BatBuocNoiDungNguoiDungHopLe([("diaChiHocSinh", diaChiSach, false)]);
        }

        var nowUtc = DateTime.UtcNow;
        var batDauDauUtc = yeuCau.BatDauBuoiDauLuc.Kind == DateTimeKind.Utc
            ? yeuCau.BatDauBuoiDauLuc
            : yeuCau.BatDauBuoiDauLuc.ToUniversalTime();

        if (batDauDauUtc < nowUtc.AddHours(2))
        {
            throw new LoiUngDungException("DAT_LICH_QUA_SAT", "Buổi học đầu tiên phải cách thời điểm hiện tại ít nhất 2 giờ.", 422);
        }

        // Giới hạn đặt trước 60 ngày tính theo buổi đầu; độ dài chuỗi đã bị chặn bởi SoTuanLapToiDa (12 tuần = 77 ngày)
        if (batDauDauUtc > nowUtc.AddDays(60))
        {
            throw new LoiUngDungException("DAT_LICH_QUA_XA", "Buổi học đầu tiên chỉ được đặt trước tối đa 60 ngày.", 422);
        }

        var viHs = yeuCau.ThanhToanNgayBangVi
            ? await _db.TaiKhoanVis.FirstOrDefaultAsync(v => v.NguoiDungThamGiaId == hocSinhId, cancellationToken)
              ?? throw new LoiUngDungException("KHONG_TIM_THAY", "Không tìm thấy ví học sinh.", 404)
            : null;

        var maNhapLap = yeuCau.MaGiamGia?.Trim().ToUpperInvariant();
        await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);
        var locks = new List<string> { $"gia-su:{giaSu.Id:N}", $"hoc-sinh:{hocSinhId:N}" };
        if (viHs is not null)
        {
            locks.Add($"vi:{viHs.Id:N}");
        }
        if (!string.IsNullOrWhiteSpace(maNhapLap))
        {
            locks.Add($"ma-giam-gia:{maNhapLap}");
        }
        await KhoaUngDungSqlHelper.KhoaTaiNguyenTrongGiaoDichAsync(_db, locks, cancellationToken);

        var dsKhungBuoi = new List<(DateTime BatDauUtc, DateTime KetThucUtc, DateOnly NgayVn)>(yeuCau.SoTuanLap);
        for (var i = 0; i < yeuCau.SoTuanLap; i++)
        {
            var bdUtc = batDauDauUtc.AddDays(7 * i);
            var ktUtc = bdUtc.AddMinutes(yeuCau.ThoiLuongPhut);
            var bdVn = bdUtc.AddHours(7);
            var ktVn = ktUtc.AddHours(7);
            var ngayVn = DateOnly.FromDateTime(bdVn);

            if (DateOnly.FromDateTime(ktVn) != ngayVn &&
                !(ktVn.Hour == 0 && ktVn.Minute == 0 && DateOnly.FromDateTime(ktVn) == ngayVn.AddDays(1)))
            {
                throw new LoiUngDungException("KHUNG_GIO_KHONG_RANH", $"Buổi tuần {i + 1} ({ngayVn:dd/MM/yyyy}) phải nằm trọn trong cùng một ngày.", 422);
            }

            dsKhungBuoi.Add((bdUtc, ktUtc, ngayVn));
        }

        // Gộp kiểm tra trùng lịch học sinh trong 1 truy vấn SQL duy nhất thay vì N truy vấn trong vòng lặp
        var minBdUtc = dsKhungBuoi[0].BatDauUtc;
        var maxKtUtc = dsKhungBuoi[^1].KetThucUtc;
        var dsDonHsTrongKhoang = await _db.DonDatLichs
            .AsNoTracking()
            .Where(d =>
                d.HocSinhId == hocSinhId &&
                (d.TrangThai == TrangThaiDonDatLich.CHO_XAC_NHAN ||
                 d.TrangThai == TrangThaiDonDatLich.DA_XAC_NHAN ||
                 d.TrangThai == TrangThaiDonDatLich.TRANH_CHAP) &&
                d.BatDauLuc < maxKtUtc &&
                d.KetThucLuc > minBdUtc)
            .Select(d => new { d.BatDauLuc, d.KetThucLuc })
            .ToListAsync(cancellationToken);

        // Gộp tra cứu khung giờ trống theo từng cửa sổ <= 31 ngày (tối đa 3 lần thay vì 12 lần)
        var slotsTheoNgay = new Dictionary<string, List<(int BdPhut, int KtPhut)>>(StringComparer.Ordinal);
        var ngayDau = dsKhungBuoi[0].NgayVn;
        var ngayCuoi = dsKhungBuoi[^1].NgayVn;
        for (var cur = ngayDau; cur <= ngayCuoi; cur = cur.AddDays(31))
        {
            var endChunk = cur.AddDays(30) < ngayCuoi ? cur.AddDays(30) : ngayCuoi;
            var chunkSlots = await _giaSuService.LayKhungGioTrongAsync(giaSu.Id, cur, endChunk, cancellationToken);
            foreach (var slot in chunkSlots)
            {
                if (!TimeOnly.TryParse(slot.GioBatDau, out var sBd) || !TimeOnly.TryParse(slot.GioKetThuc, out var sKt))
                    continue;
                if (!slotsTheoNgay.TryGetValue(slot.Ngay, out var list))
                {
                    list = [];
                    slotsTheoNgay[slot.Ngay] = list;
                }
                list.Add((sBd.Hour * 60 + sBd.Minute, sKt.Hour * 60 + sKt.Minute));
            }
        }

        for (var i = 0; i < dsKhungBuoi.Count; i++)
        {
            var (bdUtc, ktUtc, ngayVn) = dsKhungBuoi[i];
            var bdVn = bdUtc.AddHours(7);
            var ktVn = ktUtc.AddHours(7);
            var bdPhut = bdVn.Hour * 60 + bdVn.Minute;
            var ktPhut = DateOnly.FromDateTime(ktVn) > ngayVn ? 1440 : ktVn.Hour * 60 + ktVn.Minute;

            var khop = slotsTheoNgay.TryGetValue(ngayVn.ToString("yyyy-MM-dd"), out var dsSlotNgay) &&
                       dsSlotNgay.Any(s => bdPhut >= s.BdPhut && ktPhut <= s.KtPhut);

            if (!khop)
            {
                throw new LoiUngDungException(
                    "KHUNG_GIO_KHONG_RANH",
                    $"Buổi tuần {i + 1} ngày {ngayVn:dd/MM/yyyy} ({bdVn:HH:mm}–{ktVn:HH:mm}) không nằm trong lịch trống của gia sư.",
                    422);
            }

            if (dsDonHsTrongKhoang.Any(d => d.BatDauLuc < ktUtc && d.KetThucLuc > bdUtc))
            {
                throw new LoiUngDungException(
                    "HOC_SINH_TRUNG_LICH",
                    $"Bạn đã có lịch học khác trùng với buổi tuần {i + 1} ngày {ngayVn:dd/MM/yyyy}.",
                    409);
            }
        }

        var giaSnapshot = giaSuMonHoc.GiaMoiGio;
        var tienGocMoiBuoi = Math.Max(0, (int)Math.Round(giaSnapshot * (yeuCau.ThoiLuongPhut / 60.0), MidpointRounding.AwayFromZero));
        var tienGiamMoiBuoi = 0;
        Guid? maGiamGiaId = null;

        if (!string.IsNullOrWhiteSpace(maNhapLap) && tienGocMoiBuoi > 0)
        {
            var mgg = await _db.MaGiamGias
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Ma == maNhapLap, cancellationToken);

            var soLanDaDung = mgg is null
                ? 0
                : await _db.DonDatLichs
                    .AsNoTracking()
                    .CountAsync(d => d.MaGiamGiaId == mgg.Id, cancellationToken);

            if (mgg is null ||
                !mgg.DangHoatDong ||
                nowUtc < mgg.BatDauLuc ||
                nowUtc > mgg.HetHanLuc ||
                soLanDaDung + yeuCau.SoTuanLap > mgg.SoLuotToiDa ||
                tienGocMoiBuoi < mgg.GiaTriDonToiThieu)
            {
                throw new LoiUngDungException("MA_GIAM_GIA_SAI", "Mã giảm giá không hợp lệ hoặc không đủ số lượt còn lại cho toàn bộ chuỗi buổi học.", 422);
            }

            tienGiamMoiBuoi = mgg.Loai == LoaiMaGiamGia.PHAN_TRAM
                ? Math.Min(tienGocMoiBuoi, (int)Math.Round(tienGocMoiBuoi * (mgg.GiaTri / 100.0), MidpointRounding.AwayFromZero))
                : Math.Min(tienGocMoiBuoi, Math.Max(0, mgg.GiaTri));
            maGiamGiaId = mgg.Id;
        }

        var tongMoiBuoi = Math.Max(0, tienGocMoiBuoi - tienGiamMoiBuoi);
        var tongTatCa = tongMoiBuoi * yeuCau.SoTuanLap;

        if (yeuCau.ThanhToanNgayBangVi && viHs is not null)
        {
            await _db.Entry(viHs).ReloadAsync(cancellationToken);
            if (viHs.SoDu < tongTatCa)
            {
                throw new LoiUngDungException(
                    "SO_DU_KHONG_DU",
                    $"Số dư ví ({viHs.SoDu:N0} ₫) không đủ để thanh toán tạm giữ gói {yeuCau.SoTuanLap} buổi ({tongTatCa:N0} ₫).",
                    422);
            }
        }

        var dsDonMoi = new List<DonDatLich>(yeuCau.SoTuanLap);
        var tapMaDonTam = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (bdUtc, ktUtc, ngayVn) in dsKhungBuoi)
        {
            var han24h = nowUtc.AddHours(24);
            var hanPhanHoi = han24h < bdUtc ? han24h : bdUtc;

            string maDon;
            do
            {
                maDon = $"BK-{ngayVn:yyyyMMdd}-{Random.Shared.Next(1000, 9999)}";
            } while (!tapMaDonTam.Add(maDon) || await _db.DonDatLichs.AnyAsync(d => d.MaDon == maDon, cancellationToken));

            var don = new DonDatLich
            {
                Id = Guid.NewGuid(),
                MaDon = maDon,
                HocSinhId = hocSinhId,
                GiaSuMonHocId = giaSuMonHoc.Id,
                MaGiamGiaId = maGiamGiaId,
                HinhThuc = yeuCau.HinhThuc,
                DiaChiHocSinh = diaChiSach,
                BatDauLuc = bdUtc,
                KetThucLuc = ktUtc,
                GiaMoiGio = giaSnapshot,
                TienGiam = tienGiamMoiBuoi,
                TrangThai = TrangThaiDonDatLich.CHO_XAC_NHAN,
                LaBuoiHocThu = false,
                HanPhanHoi = hanPhanHoi,
                TaoLuc = nowUtc
            };
            dsDonMoi.Add(don);
            _db.DonDatLichs.Add(don);
        }

        await _db.SaveChangesAsync(cancellationToken);

        var daThanhToan = false;
        if (yeuCau.ThanhToanNgayBangVi && viHs is not null && tongMoiBuoi > 0)
        {
            var maxStt = await _db.GiaoDichVis
                .Where(g => g.TaiKhoanViId == viHs.Id)
                .MaxAsync(g => (int?)g.SoThuTu, cancellationToken) ?? 0;

            foreach (var don in dsDonMoi)
            {
                var tt = new ThanhToan
                {
                    Id = Guid.NewGuid(),
                    DonDatLichId = don.Id,
                    SoTien = tongMoiBuoi,
                    PhuongThuc = PhuongThucThanhToan.VI_NOI_BO,
                    TrangThai = TrangThaiThanhToan.DANG_GIU,
                    ThanhToanLuc = nowUtc,
                    TienDaHoan = 0,
                    TaoLuc = nowUtc
                };
                _db.ThanhToans.Add(tt);
                don.DsThanhToan.Add(tt);

                viHs.SoDu -= tongMoiBuoi;
                maxStt++;
                _db.GiaoDichVis.Add(new GiaoDichVi
                {
                    Id = Guid.NewGuid(),
                    TaiKhoanViId = viHs.Id,
                    SoThuTu = maxStt,
                    Loai = LoaiGiaoDichVi.THANH_TOAN,
                    SoTien = -tongMoiBuoi,
                    SoDuSau = viHs.SoDu + viHs.SoDuDangXuLyRut,
                    GhiChu = $"Thanh toán gói lịch lặp đơn {don.MaDon} bằng Ví học tập",
                    ThanhToanId = tt.Id,
                    TaoLuc = nowUtc
                });
            }
            daThanhToan = true;
        }

        var bdDauVn = batDauDauUtc.AddHours(7);
        _db.ThongBaos.Add(new ThongBao
        {
            Id = Guid.NewGuid(),
            NguoiNhanId = giaSu.Id,
            Loai = LoaiThongBao.DAT_LICH_MOI,
            TieuDe = $"Gói đặt lịch định kỳ {yeuCau.SoTuanLap} tuần mới",
            NoiDung = $"{hocSinh.HoTen} vừa đặt chuỗi {yeuCau.SoTuanLap} buổi môn {giaSuMonHoc.MonHoc?.Ten ?? "học"} bắt đầu từ {bdDauVn:HH:mm dd/MM/yyyy}.",
            TaoLuc = nowUtc
        });

        await _db.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);

        foreach (var don in dsDonMoi)
        {
            don.HocSinh = hocSinh;
            don.GiaSuMonHoc = giaSuMonHoc;
        }

        return new KetQuaDatLichLapDto(
            SoBuoiTao: dsDonMoi.Count,
            TongHocPhi: tongTatCa,
            DaThanhToanTamGiu: daThanhToan,
            DsDonDatLich: dsDonMoi.Select(AnhXaChiTiet).ToList());
    }

    private DonDatLichChiTietDto AnhXaChiTiet(DonDatLich d)
    {
        var tt = d.DsThanhToan.FirstOrDefault();
        var soHocVienTra = tt is not null ? Math.Max(0, tt.SoTien - tt.TienDaHoan) : d.TongTien;
        var (_, phiNenTang, thuNhapGiaSu) = BoTinhTaiChinhDon.TinhTaiChinhDon(
            soHocVienTra,
            _policy.DefaultPlatformFeePercent);

        return new DonDatLichChiTietDto(
            Id: d.Id,
            MaDon: d.MaDon,
            TrangThai: d.TrangThai,
            HinhThuc: d.HinhThuc,
            DiaChiHocSinh: d.DiaChiHocSinh,
            BatDauLuc: d.BatDauLuc,
            KetThucLuc: d.KetThucLuc,
            GiaMoiGio: d.GiaMoiGio,
            TienGoc: d.TienGoc,
            TienGiam: d.TienGiam,
            TongTien: d.TongTien,
            PhiNenTang: phiNenTang,
            ThuNhapGiaSu: thuNhapGiaSu,
            LaBuoiHocThu: d.LaBuoiHocThu,
            PhongHocUrl: d.PhongHocUrl,
            LyDoHuy: d.LyDoHuy,
            HanPhanHoi: d.HanPhanHoi,
            TaoLuc: d.TaoLuc,
            GiaSuMonHocId: d.GiaSuMonHocId,
            MonHocId: d.GiaSuMonHoc?.MonHocId ?? Guid.Empty,
            TenMonHoc: d.GiaSuMonHoc?.MonHoc?.Ten ?? "Môn học",
            GiaSuId: d.GiaSuMonHoc?.GiaSuId ?? Guid.Empty,
            TenGiaSu: d.GiaSuMonHoc?.GiaSu?.HoTen ?? "Gia sư",
            HocSinhId: d.HocSinhId,
            TenHocSinh: d.HocSinh?.HoTen ?? "Học sinh",
            TrangThaiThanhToan: tt?.TrangThai,
            DanhGia: d.DanhGia is null
                ? null
                : new DanhGiaDonTomTatDto(
                    Id: d.DanhGia.Id,
                    Diem: d.DanhGia.Diem,
                    BinhLuan: d.DanhGia.BinhLuan,
                    PhanHoiGiaSu: d.DanhGia.PhanHoiGiaSu,
                    BiAn: d.DanhGia.BiAn,
                    LyDoAn: d.DanhGia.LyDoAn,
                    TaoLuc: d.DanhGia.TaoLuc,
                    CoTheSua: !d.DanhGia.BiAn && DateTime.UtcNow <= d.DanhGia.TaoLuc.AddHours(48)),
            DeXuatDoiLich: DeXuatDoiLichDto.TuDon(d));
    }
}
