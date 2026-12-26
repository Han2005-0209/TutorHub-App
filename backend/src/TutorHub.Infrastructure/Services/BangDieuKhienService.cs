using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using TutorHub.Application.Common;
using TutorHub.Application.DTOs;
using TutorHub.Application.Services;
using TutorHub.Domain.Entities;
using TutorHub.Domain.Enums;
using TutorHub.Domain.Services;
using TutorHub.Infrastructure.Persistence;

namespace TutorHub.Infrastructure.Services;

/// <summary>Số liệu tổng quan của ba vai trò và các thao tác của quản trị viên.</summary>
public sealed class BangDieuKhienService : IBangDieuKhienService
{
    private readonly AppDbContext _db;
    private readonly IKiemDuyetNoiDungService _kiemDuyet;
    private readonly BookingPolicyOptions _policy;
    private readonly IMemoryCache? _cache;

    public BangDieuKhienService(
        AppDbContext db,
        IKiemDuyetNoiDungService kiemDuyet,
        BookingPolicyOptions policy,
        IMemoryCache? cache = null)
    {
        _db = db;
        _kiemDuyet = kiemDuyet;
        _policy = policy;
        _cache = cache;
    }

    public async Task<TongQuanHocSinhDto> LayTongQuanHocSinhAsync(
        Guid hocSinhId,
        CancellationToken cancellationToken = default)
    {
        var hocSinh = await _db.HocSinhs
            .AsNoTracking()
            .Where(h => h.Id == hocSinhId)
            .Select(h => new
            {
                h.Id,
                h.HoTen,
                h.Email,
                h.KhuVuc,
                SoDuVi = h.TaiKhoanVi != null ? h.TaiKhoanVi.SoDu : 0,
                SoGiaSuYeuThich = h.DsMucYeuThich.Count(),
                SoBuoiHoanThanh = h.DsDonDatLich.Count(d => d.TrangThai == TrangThaiDonDatLich.HOAN_THANH),
                SoBuoiSapToi = h.DsDonDatLich.Count(d =>
                    d.TrangThai == TrangThaiDonDatLich.DA_XAC_NHAN ||
                    d.TrangThai == TrangThaiDonDatLich.CHO_XAC_NHAN)
            })
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new LoiUngDungException("KHONG_TIM_THAY", "Không tìm thấy hồ sơ học sinh.", 404);

        var dsDon = await _db.DonDatLichs
            .AsNoTracking()
            .Where(d => d.HocSinhId == hocSinhId)
            .Include(d => d.GiaSuMonHoc)!.ThenInclude(m => m!.GiaSu)
            .Include(d => d.GiaSuMonHoc)!.ThenInclude(m => m!.MonHoc)
            .Include(d => d.DsThanhToan)
            .OrderByDescending(d => d.BatDauLuc)
            .Take(12)
            .ToListAsync(cancellationToken);

        var dsDonDto = dsDon.Select(d => AnhXaDonDatLichTomTat(d, choGiaSu: false, thuNhapTheoThanhToan: null)).ToList();

        // Truy vấn riêng: học sinh có nhiều buổi tương lai thì buổi gần nhất không nằm trong 12 buổi xa nhất ở trên
        var bayGio = DateTime.UtcNow;
        var donSapToi = await _db.DonDatLichs
            .AsNoTracking()
            .Where(d => d.HocSinhId == hocSinhId &&
                        d.KetThucLuc > bayGio &&
                        (d.TrangThai == TrangThaiDonDatLich.DA_XAC_NHAN || d.TrangThai == TrangThaiDonDatLich.CHO_XAC_NHAN))
            .Include(d => d.GiaSuMonHoc)!.ThenInclude(m => m!.GiaSu)
            .Include(d => d.GiaSuMonHoc)!.ThenInclude(m => m!.MonHoc)
            .Include(d => d.DsThanhToan)
            .OrderBy(d => d.BatDauLuc)
            .FirstOrDefaultAsync(cancellationToken);
        var buoiSapToiGanNhat = donSapToi is null
            ? null
            : AnhXaDonDatLichTomTat(donSapToi, choGiaSu: false, thuNhapTheoThanhToan: null);

        return new TongQuanHocSinhDto(
            HocSinhId: hocSinh.Id,
            HoTen: hocSinh.HoTen,
            Email: hocSinh.Email,
            KhuVuc: hocSinh.KhuVuc,
            SoDuVi: hocSinh.SoDuVi,
            SoBuoiSapToi: hocSinh.SoBuoiSapToi,
            SoBuoiHoanThanh: hocSinh.SoBuoiHoanThanh,
            SoGiaSuYeuThich: hocSinh.SoGiaSuYeuThich,
            BuoiHocSapToiGanNhat: buoiSapToiGanNhat,
            DsDonDatLichGanDay: dsDonDto.Take(8).ToList());
    }

    public async Task<TongQuanGiaSuDto> LayTongQuanGiaSuAsync(
        Guid giaSuId,
        CancellationToken cancellationToken = default)
    {
        // Chiếu toàn bộ chỉ số tổng hợp của Gia sư trong 1 truy vấn SQL gọn (loại bỏ Cartesian explosion từ 7 Include)
        var thongTin = await _db.GiaSus
            .AsNoTracking()
            .Where(g => g.Id == giaSuId)
            .Select(g => new
            {
                g.Id,
                g.HoTen,
                g.Email,
                g.KhuVuc,
                g.TrangThaiHoSo,
                g.DayTrucTuyen,
                g.DayTrucTiep,
                g.BanKinhPhucVuKm,
                g.ThoiGianDemPhut,
                SoDuVi = g.TaiKhoanVi != null ? g.TaiKhoanVi.SoDu : 0,
                ViId = g.TaiKhoanVi != null ? (Guid?)g.TaiKhoanVi.Id : null,
                DaXacMinh = g.DsGiayTo.Any(gt =>
                    gt.TrangThai == TrangThaiGiayTo.DA_DUYET &&
                    (gt.Loai == LoaiGiayTo.BANG_CAP || gt.Loai == LoaiGiayTo.CHUNG_CHI)),
                SoMonDay = g.DsMonDay.Count(),
                SoGiayTo = g.DsGiayTo.Count(),
                SoBuoiSapToi = g.DsMonDay.SelectMany(m => m.DsDonDatLich)
                    .Count(d => d.TrangThai == TrangThaiDonDatLich.DA_XAC_NHAN || d.TrangThai == TrangThaiDonDatLich.CHO_XAC_NHAN),
                SoBuoiHoanThanh = g.DsMonDay.SelectMany(m => m.DsDonDatLich)
                    .Count(d => d.TrangThai == TrangThaiDonDatLich.HOAN_THANH),
                SoLuotDanhGia = g.DsMonDay.SelectMany(m => m.DsDonDatLich)
                    .Count(d => d.DanhGia != null && d.DanhGia.NguoiKiemDuyetId == null),
                TongDiemDanhGia = g.DsMonDay.SelectMany(m => m.DsDonDatLich)
                    .Where(d => d.DanhGia != null && d.DanhGia.NguoiKiemDuyetId == null)
                    .Sum(d => (int?)d.DanhGia!.Diem) ?? 0
            })
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new LoiUngDungException("KHONG_TIM_THAY", "Không tìm thấy hồ sơ gia sư.", 404);

        var soLichHangTuan = await _db.LichLapHangTuans
            .AsNoTracking()
            .CountAsync(l => l.GiaSuId == giaSuId, cancellationToken);

        // Tính tổng thu nhập đã hoàn thành từ danh sách gọn các đơn HOAN_THANH (ưu tiên số thực nhận đã ghi sổ cái THU_NHAP, giữ nguyên ngữ nghĩa kể cả dữ liệu chưa ghi sổ)
        var dsDonHoanThanhNhe = await _db.DonDatLichs
            .AsNoTracking()
            .Where(d => d.TrangThai == TrangThaiDonDatLich.HOAN_THANH &&
                        d.GiaSuMonHoc != null &&
                        d.GiaSuMonHoc.GiaSuId == giaSuId)
            .Select(d => new
            {
                d.GiaMoiGio,
                d.TienGiam,
                d.LaBuoiHocThu,
                d.BatDauLuc,
                d.KetThucLuc,
                ThanhToan = d.DsThanhToan
                    .Select(t => new { t.Id, t.SoTien, t.TienDaHoan, t.TrangThai })
                    .FirstOrDefault()
            })
            .ToListAsync(cancellationToken);

        var dsTtGiaiNganIds = dsDonHoanThanhNhe
            .Where(x => x.ThanhToan is { TrangThai: TrangThaiThanhToan.DA_GIAI_NGAN })
            .Select(x => x.ThanhToan!.Id)
            .Distinct()
            .ToList();

        var mapThuNhapHoanThanh = dsTtGiaiNganIds.Count == 0
            ? new Dictionary<Guid, int>()
            : await _db.GiaoDichVis
                .AsNoTracking()
                .Where(g => g.Loai == LoaiGiaoDichVi.THU_NHAP &&
                            g.ThanhToanId.HasValue &&
                            dsTtGiaiNganIds.Contains(g.ThanhToanId.Value))
                .ToDictionaryAsync(g => g.ThanhToanId!.Value, g => g.SoTien, cancellationToken);

        var tongThuNhap = 0;
        foreach (var d in dsDonHoanThanhNhe)
        {
            if (d.ThanhToan is { TrangThai: TrangThaiThanhToan.DA_GIAI_NGAN } &&
                mapThuNhapHoanThanh.TryGetValue(d.ThanhToan.Id, out var thucNhanLichSu))
            {
                tongThuNhap += thucNhanLichSu;
                continue;
            }

            var tienGoc = d.LaBuoiHocThu
                ? Math.Max(0, d.GiaMoiGio)
                : Math.Max(0, (int)Math.Round(d.GiaMoiGio * Math.Max(0.0, (d.KetThucLuc - d.BatDauLuc).TotalMinutes) / 60.0, MidpointRounding.AwayFromZero));
            var tongTien = Math.Max(0, tienGoc - Math.Max(0, d.TienGiam));
            var soHvTra = d.ThanhToan is not null ? Math.Max(0, d.ThanhToan.SoTien - d.ThanhToan.TienDaHoan) : tongTien;
            tongThuNhap += BoTinhTaiChinhDon.TinhTaiChinhDon(soHvTra, _policy.DefaultPlatformFeePercent).ThucNhan;
        }

        // Việc còn phải xử lý (chờ nhận, sắp dạy, tranh chấp) luôn hiện đủ, gần nhất trước; sau đó là 8 buổi đã xong gần đây
        var truyVanDon = _db.DonDatLichs
            .AsNoTracking()
            .Where(d => d.GiaSuMonHoc != null && d.GiaSuMonHoc.GiaSuId == giaSuId)
            .Include(d => d.HocSinh)
            .Include(d => d.GiaSuMonHoc)!.ThenInclude(m => m!.MonHoc)
            .Include(d => d.DsThanhToan)
            .Include(d => d.DeXuatDoiLich);

        var dsDonGanDay = await truyVanDon
            .Where(d => d.TrangThai == TrangThaiDonDatLich.CHO_XAC_NHAN ||
                        d.TrangThai == TrangThaiDonDatLich.DA_XAC_NHAN ||
                        d.TrangThai == TrangThaiDonDatLich.TRANH_CHAP)
            .OrderBy(d => d.BatDauLuc)
            .Take(200)
            .ToListAsync(cancellationToken);

        dsDonGanDay.AddRange(await truyVanDon
            .Where(d => d.TrangThai != TrangThaiDonDatLich.CHO_XAC_NHAN &&
                        d.TrangThai != TrangThaiDonDatLich.DA_XAC_NHAN &&
                        d.TrangThai != TrangThaiDonDatLich.TRANH_CHAP)
            .OrderByDescending(d => d.BatDauLuc)
            .Take(8)
            .ToListAsync(cancellationToken));

        // Đơn đã hủy / bị từ chối / hết hạn không chiếm thời gian di chuyển của gia sư
        var donTheoThoiGian = dsDonGanDay
            .Where(d => d.TrangThai is not (TrangThaiDonDatLich.DA_HUY or TrangThaiDonDatLich.BI_TU_CHOI or TrangThaiDonDatLich.HET_HAN))
            .OrderBy(d => d.BatDauLuc)
            .ToList();
        var mapDonLienKe = new Dictionary<Guid, DonDatLich>();
        for (int i = 1; i < donTheoThoiGian.Count; i++)
        {
            var prev = donTheoThoiGian[i - 1];
            var cur = donTheoThoiGian[i];
            if (DateOnly.FromDateTime(prev.BatDauLuc.AddHours(7)) == DateOnly.FromDateTime(cur.BatDauLuc.AddHours(7)))
            {
                mapDonLienKe[cur.Id] = prev;
            }
        }

        var dsThanhToanIdDaGiaiNgan = dsDonGanDay
            .SelectMany(d => d.DsThanhToan)
            .Where(t => t.TrangThai == TrangThaiThanhToan.DA_GIAI_NGAN)
            .Select(t => t.Id)
            .Distinct()
            .ToList();

        var thuNhapTheoThanhToan = dsThanhToanIdDaGiaiNgan.Count == 0
            ? new Dictionary<Guid, int>()
            : await _db.GiaoDichVis
                .AsNoTracking()
                .Where(g => g.Loai == LoaiGiaoDichVi.THU_NHAP &&
                            g.ThanhToanId.HasValue &&
                            dsThanhToanIdDaGiaiNgan.Contains(g.ThanhToanId.Value))
                .ToDictionaryAsync(g => g.ThanhToanId!.Value, g => g.SoTien, cancellationToken);

        var giaSuAo = new GiaSu
        {
            Id = thongTin.Id,
            KhuVuc = thongTin.KhuVuc,
            ThoiGianDemPhut = thongTin.ThoiGianDemPhut
        };

        var dsDonDto = dsDonGanDay
            .Select(d =>
            {
                mapDonLienKe.TryGetValue(d.Id, out var donTruoc);
                return AnhXaDonDatLichTomTat(d, choGiaSu: true, thuNhapTheoThanhToan, donTruoc, giaSuAo);
            })
            .ToList();

        var diemTb = thongTin.SoLuotDanhGia == 0
            ? 0.0
            : Math.Round((double)thongTin.TongDiemDanhGia / thongTin.SoLuotDanhGia, 2, MidpointRounding.AwayFromZero);

        return new TongQuanGiaSuDto(
            GiaSuId: thongTin.Id,
            HoTen: thongTin.HoTen,
            Email: thongTin.Email,
            KhuVuc: thongTin.KhuVuc,
            TrangThaiHoSo: thongTin.TrangThaiHoSo,
            DaXacMinh: thongTin.DaXacMinh,
            DayTrucTuyen: thongTin.DayTrucTuyen,
            DayTrucTiep: thongTin.DayTrucTiep,
            BanKinhPhucVuKm: thongTin.DayTrucTiep ? thongTin.BanKinhPhucVuKm : 0,
            SoDuVi: thongTin.SoDuVi,
            TongThuNhapDaHoanThanh: tongThuNhap,
            SoBuoiSapToi: thongTin.SoBuoiSapToi,
            SoBuoiHoanThanh: thongTin.SoBuoiHoanThanh,
            DiemDanhGiaTrungBinh: diemTb,
            SoLuotDanhGia: thongTin.SoLuotDanhGia,
            SoMonDay: thongTin.SoMonDay,
            SoKhungGioHangTuan: soLichHangTuan,
            SoGiayTo: thongTin.SoGiayTo,
            DsLichDayGanDay: dsDonDto);
    }

    public async Task<TongQuanQuanTriDto> LayTongQuanQuanTriAsync(CancellationToken cancellationToken = default)
    {
        // Gom 12 câu lệnh COUNT/SUM rời rạc thành 1 lượt truy vấn SQL duy nhất (giảm 12x round-trip)
        const string sql = """
            SELECT
                (SELECT COUNT(*) FROM NguoiDung) AS TongNguoiDung,
                (SELECT COUNT(*) FROM HocSinh) AS TongHocSinh,
                (SELECT COUNT(*) FROM GiaSu) AS TongGiaSu,
                (SELECT COUNT(*) FROM GiaSu WHERE TrangThaiHoSo = 'CHO_DUYET') AS GiaSuChoDuyet,
                (SELECT COUNT(*) FROM GiaSu WHERE TrangThaiHoSo = 'DA_DUYET') AS GiaSuDaDuyet,
                (SELECT COUNT(*) FROM GiayToGiaSu WHERE TrangThai = 'CHO_DUYET') AS GiayToChoDuyet,
                (SELECT COUNT(*) FROM MonHoc) AS TongMonHoc,
                (SELECT COUNT(*) FROM DonDatLich) AS TongDonDatLich,
                (SELECT COUNT(*) FROM DonDatLich WHERE TrangThai = 'HOAN_THANH') AS DonHoanThanh,
                (SELECT COUNT(*) FROM KhieuNai WHERE TrangThai = 'MO') AS KhieuNaiDangMo,
                (SELECT COUNT(*) FROM YeuCauRutTien WHERE TrangThai = 'CHO_XU_LY') AS YeuCauRutTienChoXuLy,
                ISNULL((SELECT SUM(SoTien) FROM ThanhToan WHERE TrangThai IN ('DANG_GIU', 'DA_GIAI_NGAN')), 0) AS TongGiaTriGiaoDich
            """;

        var row = await _db.Database
            .SqlQueryRaw<TongQuanQuanTriDto>(sql)
            .FirstAsync(cancellationToken);

        return row;
    }

    /// <summary>Thống kê doanh thu, thu nhập, phí nền tảng và trạng thái đơn theo khoảng thời gian đã chọn.</summary>
    public async Task<ThongKeChiTietQuanTriDto> LayThongKeChiTietQuanTriAsync(
        string? phamVi = "30_ngay",
        CancellationToken cancellationToken = default)
    {
        var phamViChuan = (phamVi ?? "30_ngay").Trim().ToLowerInvariant();
        if (phamViChuan is not ("7_ngay" or "30_ngay" or "6_thang" or "12_thang"))
        {
            phamViChuan = "30_ngay";
        }

        // Múi giờ Việt Nam (UTC+7) để gom nhóm ngày/tháng khớp thực tế kinh doanh
        var nowVn = DateTime.UtcNow.AddHours(7);
        var todayVn = nowVn.Date;
        var theoThang = phamViChuan is "6_thang" or "12_thang";
        var donViThoiGian = theoThang ? "THANG" : "NGAY";
        var nhanPhamVi = phamViChuan switch
        {
            "7_ngay" => "7 ngày qua",
            "30_ngay" => "30 ngày qua",
            "6_thang" => "6 tháng qua",
            "12_thang" => "12 tháng qua",
            _ => "30 ngày qua"
        };

        DateTime startVn;
        DateTime endExclusiveVn;
        DateTime prevStartVn;
        var danhSachKhoa = new List<(string Khoa, string Nhan)>();

        if (!theoThang)
        {
            var soNgay = phamViChuan == "7_ngay" ? 7 : 30;
            startVn = todayVn.AddDays(-(soNgay - 1));
            endExclusiveVn = todayVn.AddDays(1);
            prevStartVn = startVn.AddDays(-soNgay);

            for (int i = 0; i < soNgay; i++)
            {
                var d = startVn.AddDays(i);
                danhSachKhoa.Add((d.ToString("yyyy-MM-dd"), d.ToString("dd/MM")));
            }
        }
        else
        {
            var soThang = phamViChuan == "6_thang" ? 6 : 12;
            var thangHienTai = new DateTime(todayVn.Year, todayVn.Month, 1);
            startVn = thangHienTai.AddMonths(-(soThang - 1));
            endExclusiveVn = thangHienTai.AddMonths(1);
            prevStartVn = startVn.AddMonths(-soThang);

            for (int i = 0; i < soThang; i++)
            {
                var m = startVn.AddMonths(i);
                danhSachKhoa.Add((m.ToString("yyyy-MM"), $"T{m.Month:00}/{m.Year}"));
            }
        }

        var startUtc = DateTime.SpecifyKind(startVn.AddHours(-7), DateTimeKind.Utc);
        var endExclusiveUtc = DateTime.SpecifyKind(endExclusiveVn.AddHours(-7), DateTimeKind.Utc);
        var prevStartUtc = DateTime.SpecifyKind(prevStartVn.AddHours(-7), DateTimeKind.Utc);

        string LayKhoaThoiGian(DateTime utc)
        {
            var vn = utc.AddHours(7);
            return theoThang ? vn.ToString("yyyy-MM") : vn.ToString("yyyy-MM-dd");
        }

        var buckets = danhSachKhoa.ToDictionary(
            x => x.Khoa,
            x => new BoDemThoiGianNoiBo(x.Nhan, x.Khoa));

        // 1. Truy vấn các thanh toán trong 2 kỳ liên tiếp (biểu thức SARGABLE để SQL Server dùng Index Seek)
        var dsThanhToan = await _db.ThanhToans
            .AsNoTracking()
            .Where(t =>
                t.TrangThai != TrangThaiThanhToan.THAT_BAI &&
                ((t.ThanhToanLuc != null && t.ThanhToanLuc >= prevStartUtc && t.ThanhToanLuc < endExclusiveUtc) ||
                 (t.ThanhToanLuc == null && t.TaoLuc >= prevStartUtc && t.TaoLuc < endExclusiveUtc)))
            .Select(t => new
            {
                t.Id,
                t.DonDatLichId,
                t.SoTien,
                t.TienDaHoan,
                t.TrangThai,
                ThoiDiem = t.ThanhToanLuc ?? t.TaoLuc
            })
            .ToListAsync(cancellationToken);

        var dsThanhToanIdDaGiaiNgan = dsThanhToan
            .Where(t => t.TrangThai == TrangThaiThanhToan.DA_GIAI_NGAN)
            .Select(t => t.Id)
            .Distinct()
            .ToList();

        var thuNhapTheoThanhToan = dsThanhToanIdDaGiaiNgan.Count == 0
            ? new Dictionary<Guid, int>()
            : await _db.GiaoDichVis
                .AsNoTracking()
                .Where(g => g.Loai == LoaiGiaoDichVi.THU_NHAP &&
                            g.ThanhToanId.HasValue &&
                            dsThanhToanIdDaGiaiNgan.Contains(g.ThanhToanId.Value))
                .ToDictionaryAsync(g => g.ThanhToanId!.Value, g => g.SoTien, cancellationToken);

        (int Net, int Phi, int ThuNhap) TinhTaiChinhThanhToan(Guid id, int soTien, int tienDaHoan, TrangThaiThanhToan trangThai)
        {
            if (trangThai == TrangThaiThanhToan.CHO_THANH_TOAN)
            {
                return (0, 0, 0);
            }

            var net = Math.Max(0, soTien - tienDaHoan);
            if (net == 0)
            {
                return (0, 0, 0);
            }

            if (trangThai == TrangThaiThanhToan.DA_GIAI_NGAN &&
                thuNhapTheoThanhToan.TryGetValue(id, out var thucNhanLichSu))
            {
                var thuNhap = Math.Clamp(thucNhanLichSu, 0, net);
                return (net, Math.Max(0, net - thuNhap), thuNhap);
            }

            var (_, phi, thuNhapTinh) = BoTinhTaiChinhDon.TinhTaiChinhDon(net, _policy.DefaultPlatformFeePercent);
            return (net, phi, thuNhapTinh);
        }

        int tongDoanhThuKyNay = 0;
        int tongPhiKyNay = 0;
        int tongThuNhapKyNay = 0;
        int tongDoanhThuKyTruoc = 0;
        int tongPhiKyTruoc = 0;
        int soThanhToanCoGiaTriKyNay = 0;

        var doanhThuTheoDonIdKyNay = new Dictionary<Guid, (int DoanhThu, int ThuNhap)>();
        var trangThaiTtMap = new Dictionary<string, (string Nhan, int SoLuong, int GiaTri)>();

        void CongTrangThaiTt(string ma, string nhan, int giaTri)
        {
            if (giaTri <= 0) return;
            if (trangThaiTtMap.TryGetValue(ma, out var cur))
            {
                trangThaiTtMap[ma] = (nhan, cur.SoLuong + 1, cur.GiaTri + giaTri);
            }
            else
            {
                trangThaiTtMap[ma] = (nhan, 1, giaTri);
            }
        }

        foreach (var tt in dsThanhToan)
        {
            var (net, phi, thuNhap) = TinhTaiChinhThanhToan(tt.Id, tt.SoTien, tt.TienDaHoan, tt.TrangThai);
            if (tt.ThoiDiem >= startUtc)
            {
                // Phân bổ tình trạng xử lý học phí (giải ngân, tạm giữ, hoàn tiền, chờ thanh toán)
                if (tt.TrangThai == TrangThaiThanhToan.CHO_THANH_TOAN)
                {
                    CongTrangThaiTt("CHO_THANH_TOAN", "Chờ thanh toán", tt.SoTien);
                }
                else
                {
                    if (tt.TrangThai == TrangThaiThanhToan.DA_GIAI_NGAN && net > 0)
                    {
                        CongTrangThaiTt("DA_GIAI_NGAN", "Đã giải ngân cho gia sư", net);
                    }
                    else if (tt.TrangThai == TrangThaiThanhToan.DANG_GIU && net > 0)
                    {
                        CongTrangThaiTt("DANG_GIU", "Đang tạm giữ chờ buổi học", net);
                    }

                    if (tt.TienDaHoan > 0)
                    {
                        CongTrangThaiTt("DA_HOAN", "Đã hoàn về ví học sinh", tt.TienDaHoan);
                    }
                }

                if (net > 0)
                {
                    tongDoanhThuKyNay += net;
                    tongPhiKyNay += phi;
                    tongThuNhapKyNay += thuNhap;
                    soThanhToanCoGiaTriKyNay++;

                    if (doanhThuTheoDonIdKyNay.TryGetValue(tt.DonDatLichId, out var curDon))
                    {
                        doanhThuTheoDonIdKyNay[tt.DonDatLichId] = (curDon.DoanhThu + net, curDon.ThuNhap + thuNhap);
                    }
                    else
                    {
                        doanhThuTheoDonIdKyNay[tt.DonDatLichId] = (net, thuNhap);
                    }

                    var khoa = LayKhoaThoiGian(tt.ThoiDiem);
                    if (buckets.TryGetValue(khoa, out var b))
                    {
                        b.TongDoanhThu += net;
                        b.PhiNenTang += phi;
                        b.ThuNhapGiaSu += thuNhap;
                    }
                }
            }
            else if (net > 0)
            {
                tongDoanhThuKyTruoc += net;
                tongPhiKyTruoc += phi;
            }
        }

        // 2. Dòng tiền ví (Nạp ví, Chi trả rút tiền, Hoàn tiền) trong kỳ
        var dsGiaoDichVi = await _db.GiaoDichVis
            .AsNoTracking()
            .Where(g =>
                g.TaoLuc >= startUtc &&
                g.TaoLuc < endExclusiveUtc &&
                (g.Loai == LoaiGiaoDichVi.NAP_TIEN ||
                 g.Loai == LoaiGiaoDichVi.RUT_TIEN ||
                 g.Loai == LoaiGiaoDichVi.HOAN_TIEN))
            .Select(g => new { g.Loai, g.SoTien, g.TaoLuc })
            .ToListAsync(cancellationToken);

        int tongNapViKyNay = 0;
        int tongRutTienKyNay = 0;
        int tongHoanTienKyNay = 0;

        foreach (var gd in dsGiaoDichVi)
        {
            var giaTri = Math.Abs(gd.SoTien);
            var khoa = LayKhoaThoiGian(gd.TaoLuc);
            buckets.TryGetValue(khoa, out var b);

            switch (gd.Loai)
            {
                case LoaiGiaoDichVi.NAP_TIEN:
                    tongNapViKyNay += giaTri;
                    if (b is not null) b.TongNapVi += giaTri;
                    break;
                case LoaiGiaoDichVi.RUT_TIEN:
                    tongRutTienKyNay += giaTri;
                    if (b is not null) b.TongRutTien += giaTri;
                    break;
                case LoaiGiaoDichVi.HOAN_TIEN:
                    tongHoanTienKyNay += giaTri;
                    if (b is not null) b.TongHoanTien += giaTri;
                    break;
            }
        }

        // 3. Đơn đặt lịch (biến động theo ngày/tháng, phân bổ trạng thái, môn học, hình thức, top gia sư)
        var dsDon = await _db.DonDatLichs
            .AsNoTracking()
            .Where(d => d.TaoLuc >= prevStartUtc && d.TaoLuc < endExclusiveUtc)
            .Select(d => new
            {
                d.Id,
                d.TaoLuc,
                d.BatDauLuc,
                d.KetThucLuc,
                d.GiaMoiGio,
                d.TienGiam,
                d.LaBuoiHocThu,
                d.TrangThai,
                d.HinhThuc,
                MonHocId = d.GiaSuMonHoc != null ? d.GiaSuMonHoc.MonHocId : Guid.Empty,
                TenMonHoc = d.GiaSuMonHoc != null && d.GiaSuMonHoc.MonHoc != null ? d.GiaSuMonHoc.MonHoc.Ten : "Môn học khác",
                GiaSuId = d.GiaSuMonHoc != null ? d.GiaSuMonHoc.GiaSuId : Guid.Empty,
                TenGiaSu = d.GiaSuMonHoc != null && d.GiaSuMonHoc.GiaSu != null ? d.GiaSuMonHoc.GiaSu.HoTen : "Gia sư",
                KhuVucGiaSu = d.GiaSuMonHoc != null && d.GiaSuMonHoc.GiaSu != null ? d.GiaSuMonHoc.GiaSu.KhuVuc : null
            })
            .ToListAsync(cancellationToken);

        var donKyNay = dsDon.Where(d => d.TaoLuc >= startUtc).ToList();
        var soDonKyNay = donKyNay.Count;
        var soDonKyTruoc = dsDon.Count - soDonKyNay;
        var soDonHoanThanhKyNay = donKyNay.Count(d => d.TrangThai == TrangThaiDonDatLich.HOAN_THANH);
        var tyLeHoanThanh = soDonKyNay == 0
            ? 0.0
            : Math.Round(soDonHoanThanhKyNay * 100.0 / soDonKyNay, 1);

        static int TinhTongTienDon(bool laBuoiHocThu, int giaMoiGio, int tienGiam, DateTime batDau, DateTime ketThuc)
        {
            var tienGoc = laBuoiHocThu
                ? Math.Max(0, giaMoiGio)
                : Math.Max(0, (int)Math.Round(giaMoiGio * Math.Max(0.0, (ketThuc - batDau).TotalMinutes) / 60.0, MidpointRounding.AwayFromZero));
            return Math.Max(0, tienGoc - Math.Max(0, tienGiam));
        }

        foreach (var d in donKyNay)
        {
            var khoaTao = LayKhoaThoiGian(d.TaoLuc);
            if (buckets.TryGetValue(khoaTao, out var bTao))
            {
                bTao.SoDonDatMoi++;
            }

            if (d.TrangThai == TrangThaiDonDatLich.HOAN_THANH)
            {
                var khoaHoanThanh = LayKhoaThoiGian(d.KetThucLuc <= endExclusiveUtc && d.KetThucLuc >= startUtc ? d.KetThucLuc : d.TaoLuc);
                if (buckets.TryGetValue(khoaHoanThanh, out var bHt))
                {
                    bHt.SoBuoiHoanThanh++;
                }
            }
        }

        // Phân bổ trạng thái đơn
        var thuTuTrangThai = new (TrangThaiDonDatLich Ma, string Nhan)[]
        {
            (TrangThaiDonDatLich.HOAN_THANH, "Hoàn thành"),
            (TrangThaiDonDatLich.DA_XAC_NHAN, "Đã xác nhận"),
            (TrangThaiDonDatLich.CHO_XAC_NHAN, "Chờ xác nhận"),
            (TrangThaiDonDatLich.DA_HUY, "Đã hủy"),
            (TrangThaiDonDatLich.TRANH_CHAP, "Tranh chấp"),
            (TrangThaiDonDatLich.BI_TU_CHOI, "Từ chối"),
            (TrangThaiDonDatLich.HET_HAN, "Hết hạn")
        };

        var phanBoTrangThaiDon = thuTuTrangThai
            .Select(tt =>
            {
                var nhom = donKyNay.Where(d => d.TrangThai == tt.Ma).ToList();
                var giaTri = nhom.Sum(d =>
                    doanhThuTheoDonIdKyNay.TryGetValue(d.Id, out var rev)
                        ? rev.DoanhThu
                        : TinhTongTienDon(d.LaBuoiHocThu, d.GiaMoiGio, d.TienGiam, d.BatDauLuc, d.KetThucLuc));
                var tyLe = soDonKyNay == 0 ? 0.0 : Math.Round(nhom.Count * 100.0 / soDonKyNay, 1);
                return new ThongKePhanBoMucDto(tt.Ma.ToString(), tt.Nhan, nhom.Count, giaTri, tyLe);
            })
            .Where(x => x.SoLuong > 0)
            .ToList();

        // Top 8 môn học theo doanh thu & số buổi
        var tongDoanhThuMon = 0;
        var monHocRaw = donKyNay
            .GroupBy(d => new { d.MonHocId, d.TenMonHoc })
            .Select(g =>
            {
                var doanhThu = g.Sum(d =>
                    doanhThuTheoDonIdKyNay.TryGetValue(d.Id, out var rev)
                        ? rev.DoanhThu
                        : (d.TrangThai is TrangThaiDonDatLich.HOAN_THANH or TrangThaiDonDatLich.DA_XAC_NHAN
                            ? TinhTongTienDon(d.LaBuoiHocThu, d.GiaMoiGio, d.TienGiam, d.BatDauLuc, d.KetThucLuc)
                            : 0));
                return new
                {
                    Ma = g.Key.MonHocId.ToString(),
                    Nhan = g.Key.TenMonHoc,
                    SoLuong = g.Count(),
                    GiaTri = doanhThu
                };
            })
            .OrderByDescending(x => x.GiaTri)
            .ThenByDescending(x => x.SoLuong)
            .Take(8)
            .ToList();

        tongDoanhThuMon = monHocRaw.Sum(x => x.GiaTri);
        var topMonHoc = monHocRaw
            .Select(x => new ThongKePhanBoMucDto(
                x.Ma,
                x.Nhan,
                x.SoLuong,
                x.GiaTri,
                tongDoanhThuMon == 0 ? 0.0 : Math.Round(x.GiaTri * 100.0 / tongDoanhThuMon, 1)))
            .ToList();

        // Phân bổ hình thức học (Online vs Tại nhà)
        var phanBoHinhThuc = new[]
        {
            (HinhThucBuoiHoc.TRUC_TUYEN, "Học trực tuyến (Online 1-1)"),
            (HinhThucBuoiHoc.TRUC_TIEP, "Học trực tiếp (Tại nhà)")
        }
        .Select(ht =>
        {
            var nhom = donKyNay.Where(d => d.HinhThuc == ht.Item1).ToList();
            var giaTri = nhom.Sum(d =>
                doanhThuTheoDonIdKyNay.TryGetValue(d.Id, out var rev)
                    ? rev.DoanhThu
                    : (d.TrangThai is TrangThaiDonDatLich.HOAN_THANH or TrangThaiDonDatLich.DA_XAC_NHAN
                        ? TinhTongTienDon(d.LaBuoiHocThu, d.GiaMoiGio, d.TienGiam, d.BatDauLuc, d.KetThucLuc)
                        : 0));
            var tyLe = soDonKyNay == 0 ? 0.0 : Math.Round(nhom.Count * 100.0 / soDonKyNay, 1);
            return new ThongKePhanBoMucDto(ht.Item1.ToString(), ht.Item2, nhom.Count, giaTri, tyLe);
        })
        .ToList();

        // Phân bổ tình trạng xử lý học phí (Đã giải ngân, Đang tạm giữ, Đã hoàn tiền, Chờ thanh toán)
        var thuTuTrangThaiTt = new[] { "DA_GIAI_NGAN", "DANG_GIU", "DA_HOAN", "CHO_THANH_TOAN" };
        var tongGiaTriTt = trangThaiTtMap.Values.Sum(v => v.GiaTri);
        var phanBoTrangThaiTt = thuTuTrangThaiTt
            .Where(ma => trangThaiTtMap.ContainsKey(ma))
            .Select(ma =>
            {
                var v = trangThaiTtMap[ma];
                return new ThongKePhanBoMucDto(
                    ma,
                    v.Nhan,
                    v.SoLuong,
                    v.GiaTri,
                    tongGiaTriTt == 0 ? 0.0 : Math.Round(v.GiaTri * 100.0 / tongGiaTriTt, 1));
            })
            .ToList();

        // 4. Tăng trưởng người dùng mới (Học sinh & Gia sư)
        var dsHocSinhMoi = await _db.HocSinhs
            .AsNoTracking()
            .Where(h => h.TaoLuc >= prevStartUtc && h.TaoLuc < endExclusiveUtc)
            .Select(h => h.TaoLuc)
            .ToListAsync(cancellationToken);

        var dsGiaSuMoi = await _db.GiaSus
            .AsNoTracking()
            .Where(g => g.TaoLuc >= prevStartUtc && g.TaoLuc < endExclusiveUtc)
            .Select(g => g.TaoLuc)
            .ToListAsync(cancellationToken);

        int nguoiDungMoiKyNay = 0;
        int nguoiDungMoiKyTruoc = 0;

        foreach (var t in dsHocSinhMoi)
        {
            if (t >= startUtc)
            {
                nguoiDungMoiKyNay++;
                var khoa = LayKhoaThoiGian(t);
                if (buckets.TryGetValue(khoa, out var b)) b.HocSinhMoi++;
            }
            else
            {
                nguoiDungMoiKyTruoc++;
            }
        }

        foreach (var t in dsGiaSuMoi)
        {
            if (t >= startUtc)
            {
                nguoiDungMoiKyNay++;
                var khoa = LayKhoaThoiGian(t);
                if (buckets.TryGetValue(khoa, out var b)) b.GiaSuMoi++;
            }
            else
            {
                nguoiDungMoiKyTruoc++;
            }
        }

        // 5. Top 5 gia sư có doanh thu cao nhất trong kỳ
        var topGiaSuNhom = donKyNay
            .Where(d => d.GiaSuId != Guid.Empty)
            .GroupBy(d => new { d.GiaSuId, d.TenGiaSu, d.KhuVucGiaSu })
            .Select(g =>
            {
                int doanhThu = 0;
                int thuNhap = 0;
                foreach (var d in g)
                {
                    if (doanhThuTheoDonIdKyNay.TryGetValue(d.Id, out var rev))
                    {
                        doanhThu += rev.DoanhThu;
                        thuNhap += rev.ThuNhap;
                    }
                    else if (d.TrangThai is TrangThaiDonDatLich.HOAN_THANH or TrangThaiDonDatLich.DA_XAC_NHAN)
                    {
                        var tong = TinhTongTienDon(d.LaBuoiHocThu, d.GiaMoiGio, d.TienGiam, d.BatDauLuc, d.KetThucLuc);
                        var (_, _, thucNhan) = BoTinhTaiChinhDon.TinhTaiChinhDon(tong, _policy.DefaultPlatformFeePercent);
                        doanhThu += tong;
                        thuNhap += thucNhan;
                    }
                }

                return new
                {
                    g.Key.GiaSuId,
                    g.Key.TenGiaSu,
                    g.Key.KhuVucGiaSu,
                    SoBuoiHoanThanh = g.Count(x => x.TrangThai == TrangThaiDonDatLich.HOAN_THANH),
                    TongDoanhThu = doanhThu,
                    ThuNhapGiaSu = thuNhap
                };
            })
            .Where(x => x.TongDoanhThu > 0 || x.SoBuoiHoanThanh > 0)
            .OrderByDescending(x => x.TongDoanhThu)
            .ThenByDescending(x => x.SoBuoiHoanThanh)
            .Take(5)
            .ToList();

        var topGiaSuIds = topGiaSuNhom.Select(x => x.GiaSuId).ToList();
        var tapGiaSuDaXacMinh = topGiaSuIds.Count == 0
            ? new HashSet<Guid>()
            : (await _db.GiayToGiaSus
                .AsNoTracking()
                .Where(gt =>
                    topGiaSuIds.Contains(gt.GiaSuId) &&
                    gt.TrangThai == TrangThaiGiayTo.DA_DUYET &&
                    (gt.Loai == LoaiGiayTo.BANG_CAP || gt.Loai == LoaiGiayTo.CHUNG_CHI))
                .Select(gt => gt.GiaSuId)
                .Distinct()
                .ToListAsync(cancellationToken))
                .ToHashSet();

        var danhGiaTheoGiaSu = topGiaSuIds.Count == 0
            ? new Dictionary<Guid, (double DiemTb, int SoLuot)>()
            : (await _db.DanhGias
                .AsNoTracking()
                .Where(dg =>
                    dg.NguoiKiemDuyetId == null &&
                    dg.DonDatLich != null &&
                    dg.DonDatLich.GiaSuMonHoc != null &&
                    topGiaSuIds.Contains(dg.DonDatLich.GiaSuMonHoc.GiaSuId))
                .GroupBy(dg => dg.DonDatLich!.GiaSuMonHoc!.GiaSuId)
                .Select(g => new
                {
                    GiaSuId = g.Key,
                    DiemTb = g.Average(x => (double)x.Diem),
                    SoLuot = g.Count()
                })
                .ToListAsync(cancellationToken))
                .ToDictionary(x => x.GiaSuId, x => (DiemTb: Math.Round(x.DiemTb, 1), x.SoLuot));

        var topGiaSu = topGiaSuNhom
            .Select(x =>
            {
                danhGiaTheoGiaSu.TryGetValue(x.GiaSuId, out var dg);
                return new TopGiaSuThongKeDto(
                    GiaSuId: x.GiaSuId,
                    HoTen: x.TenGiaSu,
                    KhuVuc: x.KhuVucGiaSu,
                    DaXacMinh: tapGiaSuDaXacMinh.Contains(x.GiaSuId),
                    SoBuoiHoanThanh: x.SoBuoiHoanThanh,
                    TongDoanhThu: x.TongDoanhThu,
                    ThuNhapGiaSu: x.ThuNhapGiaSu,
                    DiemDanhGiaTrungBinh: dg.DiemTb,
                    SoLuotDanhGia: dg.SoLuot);
            })
            .ToList();

        // 6. Số dư tổng toàn hệ thống & học phí đang tạm giữ theo thời gian thực
        var tongSoDuViHeThong = await _db.TaiKhoanVis
            .AsNoTracking()
            .SumAsync(v => (int?)v.SoDu, cancellationToken) ?? 0;

        var tongTienDangTamGiu = await _db.ThanhToans
            .AsNoTracking()
            .Where(t => t.TrangThai == TrangThaiThanhToan.DANG_GIU)
            .SumAsync(t => (int?)(t.SoTien - t.TienDaHoan), cancellationToken) ?? 0;

        static double? TinhTangTruong(int kyNay, int kyTruoc)
        {
            if (kyTruoc == 0)
            {
                return kyNay == 0 ? 0.0 : null;
            }

            return Math.Round((kyNay - kyTruoc) * 100.0 / kyTruoc, 1);
        }

        var giaTriDonTrungBinh = soThanhToanCoGiaTriKyNay == 0
            ? 0
            : (int)Math.Round(tongDoanhThuKyNay / (double)soThanhToanCoGiaTriKyNay, MidpointRounding.AwayFromZero);

        var bieuDoTheoThoiGian = danhSachKhoa
            .Select(k =>
            {
                var b = buckets[k.Khoa];
                return new DiemBieuDoThoiGianDto(
                    Nhan: b.Nhan,
                    KhoaThoiGian: b.KhoaThoiGian,
                    TongDoanhThu: b.TongDoanhThu,
                    PhiNenTang: b.PhiNenTang,
                    ThuNhapGiaSu: b.ThuNhapGiaSu,
                    TongNapVi: b.TongNapVi,
                    TongRutTien: b.TongRutTien,
                    TongHoanTien: b.TongHoanTien,
                    SoDonDatMoi: b.SoDonDatMoi,
                    SoBuoiHoanThanh: b.SoBuoiHoanThanh,
                    HocSinhMoi: b.HocSinhMoi,
                    GiaSuMoi: b.GiaSuMoi);
            })
            .ToList();

        return new ThongKeChiTietQuanTriDto(
            PhamVi: phamViChuan,
            NhanPhamVi: nhanPhamVi,
            DonViThoiGian: donViThoiGian,
            TuNgay: startUtc,
            DenNgay: endExclusiveUtc.AddSeconds(-1),
            TongDoanhThuTrongKy: tongDoanhThuKyNay,
            TangTruongDoanhThuPhanTram: TinhTangTruong(tongDoanhThuKyNay, tongDoanhThuKyTruoc),
            TongPhiNenTangTrongKy: tongPhiKyNay,
            TangTruongPhiPhanTram: TinhTangTruong(tongPhiKyNay, tongPhiKyTruoc),
            TongThuNhapGiaSuTrongKy: tongThuNhapKyNay,
            TongNapViTrongKy: tongNapViKyNay,
            TongRutTienDaChiTraTrongKy: tongRutTienKyNay,
            TongHoanTienTrongKy: tongHoanTienKyNay,
            SoDonDatTrongKy: soDonKyNay,
            TangTruongDonPhanTram: TinhTangTruong(soDonKyNay, soDonKyTruoc),
            SoDonHoanThanhTrongKy: soDonHoanThanhKyNay,
            TyLeHoanThanhPhanTram: tyLeHoanThanh,
            GiaTriDonTrungBinh: giaTriDonTrungBinh,
            NguoiDungMoiTrongKy: nguoiDungMoiKyNay,
            TangTruongNguoiDungPhanTram: TinhTangTruong(nguoiDungMoiKyNay, nguoiDungMoiKyTruoc),
            TongSoDuViHeThong: Math.Max(0, tongSoDuViHeThong),
            TongTienDangTamGiu: Math.Max(0, tongTienDangTamGiu),
            BieuDoTheoThoiGian: bieuDoTheoThoiGian,
            PhanBoTrangThaiDon: phanBoTrangThaiDon,
            TopMonHocTheoDoanhThu: topMonHoc,
            PhanBoHinhThucHoc: phanBoHinhThuc,
            PhanBoTrangThaiThanhToan: phanBoTrangThaiTt,
            TopGiaSu: topGiaSu);
    }

    private sealed class BoDemThoiGianNoiBo(string nhan, string khoaThoiGian)
    {
        public string Nhan { get; } = nhan;
        public string KhoaThoiGian { get; } = khoaThoiGian;
        public int TongDoanhThu { get; set; }
        public int PhiNenTang { get; set; }
        public int ThuNhapGiaSu { get; set; }
        public int TongNapVi { get; set; }
        public int TongRutTien { get; set; }
        public int TongHoanTien { get; set; }
        public int SoDonDatMoi { get; set; }
        public int SoBuoiHoanThanh { get; set; }
        public int HocSinhMoi { get; set; }
        public int GiaSuMoi { get; set; }
    }

    public async Task<KetQuaPhanTrangDto<GiaSuQuanTriDto>> LayDsGiaSuQuanTriAsync(
        TrangThaiHoSoGiaSu? trangThai = null,
        string? tuKhoa = null,
        int trang = 1,
        int kichThuocTrang = 12,
        CancellationToken cancellationToken = default)
    {
        var trangChuan = Math.Max(1, trang);
        var kichThuocChuan = Math.Clamp(kichThuocTrang, 1, 50);

        var truyVan = _db.GiaSus.AsNoTracking().AsQueryable();

        if (trangThai.HasValue)
        {
            truyVan = truyVan.Where(g => g.TrangThaiHoSo == trangThai.Value);
        }

        if (!string.IsNullOrWhiteSpace(tuKhoa))
        {
            var tk = tuKhoa.Trim();
            truyVan = truyVan.Where(g =>
                g.HoTen.Contains(tk) ||
                g.Email.Contains(tk) ||
                g.TieuDe.Contains(tk) ||
                (g.KhuVuc != null && g.KhuVuc.Contains(tk)));
        }

        var tong = await truyVan.CountAsync(cancellationToken);
        var tongTrang = tong == 0 ? 0 : (int)Math.Ceiling(tong / (double)kichThuocChuan);

        var ds = await truyVan
            .Include(g => g.NguoiDuyet)
            .Include(g => g.DsGiayTo).ThenInclude(gt => gt.NguoiDuyet)
            .Include(g => g.DsMonDay)
            .AsSplitQuery()
            .OrderBy(g => g.TrangThaiHoSo == TrangThaiHoSoGiaSu.CHO_DUYET ? 0 : 1)
            .ThenByDescending(g => g.TaoLuc)
            .Skip((trangChuan - 1) * kichThuocChuan)
            .Take(kichThuocChuan)
            .ToListAsync(cancellationToken);

        return new KetQuaPhanTrangDto<GiaSuQuanTriDto>(
            DuLieu: ds.Select(AnhXaGiaSuQuanTri).ToList(),
            Trang: trangChuan,
            KichThuocTrang: kichThuocChuan,
            Tong: tong,
            TongTrang: tongTrang);
    }

    /// <summary>Duyệt hoặc từ chối hồ sơ; chỉ hồ sơ đã duyệt mới hiện trên trang tìm kiếm.</summary>
    public async Task<GiaSuQuanTriDto> DuyetHoSoGiaSuAsync(
        Guid quanTriId,
        Guid giaSuId,
        DuyetHoSoGiaSuYeuCauDto yeuCau,
        CancellationToken cancellationToken = default)
    {
        var giaSu = await _db.GiaSus
            .Include(g => g.DsGiayTo).ThenInclude(gt => gt.NguoiDuyet)
            .Include(g => g.DsMonDay)
            .FirstOrDefaultAsync(g => g.Id == giaSuId, cancellationToken)
            ?? throw new LoiUngDungException("KHONG_TIM_THAY", "Không tìm thấy hồ sơ gia sư cần xét duyệt.", 404);

        if (!yeuCau.PheDuyet)
        {
            var lyDo = yeuCau.LyDoTuChoi?.Trim();
            if (string.IsNullOrWhiteSpace(lyDo))
            {
                throw new LoiUngDungException("DU_LIEU_KHONG_HOP_LE", "Vui lòng nhập lý do khi từ chối hồ sơ gia sư.", 400);
            }

            _kiemDuyet.BatBuocNoiDungNguoiDungHopLe([("lyDoTuChoi", lyDo, false)]);
            giaSu.TrangThaiHoSo = TrangThaiHoSoGiaSu.TU_CHOI;
            giaSu.LyDoTuChoi = lyDo;
        }
        else
        {
            giaSu.TrangThaiHoSo = TrangThaiHoSoGiaSu.DA_DUYET;
            giaSu.LyDoTuChoi = null;
        }

        giaSu.NguoiDuyetId = quanTriId;
        _db.ThongBaos.Add(new ThongBao
        {
            NguoiNhanId = giaSu.Id,
            Loai = LoaiThongBao.HE_THONG,
            TieuDe = yeuCau.PheDuyet ? "Hồ sơ gia sư đã được duyệt" : "Hồ sơ gia sư cần chỉnh sửa",
            NoiDung = yeuCau.PheDuyet
                ? "Hồ sơ của bạn đã hiển thị công khai. Hãy mở lịch rảnh để học sinh đặt lịch."
                : $"Hồ sơ chưa được duyệt. Lý do: {giaSu.LyDoTuChoi} Bạn có thể chỉnh sửa rồi gửi duyệt lại.",
            TaoLuc = DateTime.UtcNow
        });
        GhiNhatKy(quanTriId, yeuCau.PheDuyet ? "DUYET_HO_SO_GIA_SU" : "TU_CHOI_HO_SO_GIA_SU", $"GiaSu:{giaSu.Id}", new { giaSu.HoTen, LyDoTuChoi = NhatKyJson.Cat(giaSu.LyDoTuChoi) });
        await _db.SaveChangesAsync(cancellationToken);

        giaSu.NguoiDuyet = await _db.QuanTriViens.FirstOrDefaultAsync(q => q.Id == quanTriId, cancellationToken);
        return AnhXaGiaSuQuanTri(giaSu);
    }

    /// <summary>Duyệt từng giấy tờ. Huy hiệu xác minh dựa vào bằng cấp hoặc chứng chỉ đã duyệt.</summary>
    public async Task<GiayToQuanTriDto> DuyetGiayToGiaSuAsync(
        Guid quanTriId,
        Guid giayToId,
        DuyetGiayToYeuCauDto yeuCau,
        CancellationToken cancellationToken = default)
    {
        var giayTo = await _db.GiayToGiaSus
            .FirstOrDefaultAsync(g => g.Id == giayToId, cancellationToken)
            ?? throw new LoiUngDungException("KHONG_TIM_THAY", "Không tìm thấy giấy tờ cần duyệt.", 404);

        giayTo.TrangThai = yeuCau.PheDuyet ? TrangThaiGiayTo.DA_DUYET : TrangThaiGiayTo.TU_CHOI;
        giayTo.NguoiDuyetId = quanTriId;
        giayTo.DuyetLuc = DateTime.UtcNow;
        _db.ThongBaos.Add(new ThongBao
        {
            NguoiNhanId = giayTo.GiaSuId,
            Loai = LoaiThongBao.HE_THONG,
            TieuDe = yeuCau.PheDuyet ? "Giấy tờ đã được xác minh" : "Giấy tờ chưa được chấp nhận",
            NoiDung = yeuCau.PheDuyet
                ? $"Tệp \"{giayTo.TenTepGoc}\" đã được quản trị viên xác minh."
                : $"Tệp \"{giayTo.TenTepGoc}\" không được chấp nhận. Vui lòng tải lên bản khác rõ ràng, đúng loại.",
            TaoLuc = DateTime.UtcNow
        });
        GhiNhatKy(quanTriId, yeuCau.PheDuyet ? "DUYET_GIAY_TO" : "TU_CHOI_GIAY_TO", $"GiayToGiaSu:{giayTo.Id}", new { giayTo.TenTepGoc, giayTo.GiaSuId });

        await _db.SaveChangesAsync(cancellationToken);

        var quanTri = await _db.QuanTriViens.AsNoTracking().FirstOrDefaultAsync(q => q.Id == quanTriId, cancellationToken);
        return new GiayToQuanTriDto(
            giayTo.Id,
            giayTo.Loai,
            giayTo.TenTepGoc,
            giayTo.TrangThai,
            giayTo.DuyetLuc,
            quanTri?.HoTen,
            quanTri?.Email);
    }

    public async Task<KetQuaPhanTrangDto<NguoiDungQuanTriDto>> LayDsNguoiDungQuanTriAsync(
        VaiTro? vaiTro = null,
        string? tuKhoa = null,
        int trang = 1,
        int kichThuocTrang = 15,
        CancellationToken cancellationToken = default)
    {
        var trangChuan = Math.Max(1, trang);
        var kichThuocChuan = Math.Clamp(kichThuocTrang, 1, 50);

        IQueryable<NguoiDung> truyVan = vaiTro switch
        {
            VaiTro.HOC_SINH => _db.HocSinhs.AsNoTracking(),
            VaiTro.GIA_SU => _db.GiaSus.AsNoTracking(),
            VaiTro.QUAN_TRI => _db.QuanTriViens.AsNoTracking(),
            _ => _db.NguoiDungs.AsNoTracking()
        };

        if (!string.IsNullOrWhiteSpace(tuKhoa))
        {
            var tk = tuKhoa.Trim();
            truyVan = truyVan.Where(u =>
                u.HoTen.Contains(tk) ||
                u.Email.Contains(tk) ||
                (u.KhuVuc != null && u.KhuVuc.Contains(tk)));
        }

        var tong = await truyVan.CountAsync(cancellationToken);
        var tongTrang = tong == 0 ? 0 : (int)Math.Ceiling(tong / (double)kichThuocChuan);

        var ds = await truyVan
            .OrderByDescending(u => u.TaoLuc)
            .Skip((trangChuan - 1) * kichThuocChuan)
            .Take(kichThuocChuan)
            .ToListAsync(cancellationToken);

        var dsIds = ds.Select(u => u.Id).ToList();
        var dsVi = dsIds.Count == 0
            ? new Dictionary<Guid, int>()
            : await _db.TaiKhoanVis
                .AsNoTracking()
                .Where(v => dsIds.Contains(v.NguoiDungThamGiaId))
                .ToDictionaryAsync(v => v.NguoiDungThamGiaId, v => v.SoDu, cancellationToken);

        var duLieu = ds.Select(u => new NguoiDungQuanTriDto(
            Id: u.Id,
            HoTen: u.HoTen,
            Email: u.Email,
            SoDienThoai: u.SoDienThoai,
            KhuVuc: u.KhuVuc,
            VaiTro: u.VaiTro,
            TrangThai: u.TrangThai,
            SoDuVi: dsVi.TryGetValue(u.Id, out var soDu) ? soDu : null,
            TaoLuc: u.TaoLuc)).ToList();

        return new KetQuaPhanTrangDto<NguoiDungQuanTriDto>(
            DuLieu: duLieu,
            Trang: trangChuan,
            KichThuocTrang: kichThuocChuan,
            Tong: tong,
            TongTrang: tongTrang);
    }

    /// <summary>Khóa tài khoản và thu hồi phiên. Không khóa được chính mình hoặc quản trị viên khác.</summary>
    public async Task<NguoiDungQuanTriDto> KhoaTaiKhoanAsync(
        Guid quanTriId,
        Guid nguoiDungId,
        CancellationToken cancellationToken = default)
    {
        if (quanTriId == nguoiDungId)
        {
            throw new LoiUngDungException(
                "KHONG_THE_TU_KHOA",
                "Quản trị viên không thể tự khóa tài khoản đang đăng nhập.",
                400);
        }

        var user = await _db.NguoiDungs.FirstOrDefaultAsync(u => u.Id == nguoiDungId, cancellationToken)
            ?? throw new LoiUngDungException("KHONG_TIM_THAY", "Không tìm thấy người dùng.", 404);

        if (user.TrangThai == TrangThaiNguoiDung.DA_XOA)
        {
            throw new LoiUngDungException("TAI_KHOAN_DA_XOA", "Tài khoản đã bị xóa, không thể khóa hoặc mở khóa.", 409);
        }

        if (user.VaiTro == VaiTro.QUAN_TRI)
        {
            throw new LoiUngDungException("KHONG_DUOC_PHEP", "Không thể khóa tài khoản quản trị viên khác.", 403);
        }

        user.TrangThai = TrangThaiNguoiDung.BI_KHOA;
        GhiNhatKy(quanTriId, "KHOA_TAI_KHOAN", $"NguoiDung:{user.Id}", new { user.HoTen });
        await _db.SaveChangesAsync(cancellationToken);

        var soDu = await _db.TaiKhoanVis.AsNoTracking()
            .Where(v => v.NguoiDungThamGiaId == user.Id)
            .Select(v => (int?)v.SoDu)
            .FirstOrDefaultAsync(cancellationToken);

        return new NguoiDungQuanTriDto(
            user.Id, user.HoTen, user.Email, user.SoDienThoai, user.KhuVuc,
            user.VaiTro, user.TrangThai, soDu, user.TaoLuc);
    }

    public async Task<NguoiDungQuanTriDto> MoKhoaTaiKhoanAsync(
        Guid quanTriId,
        Guid nguoiDungId,
        CancellationToken cancellationToken = default)
    {
        var user = await _db.NguoiDungs.FirstOrDefaultAsync(u => u.Id == nguoiDungId, cancellationToken)
            ?? throw new LoiUngDungException("KHONG_TIM_THAY", "Không tìm thấy người dùng.", 404);

        if (user.TrangThai == TrangThaiNguoiDung.DA_XOA)
        {
            throw new LoiUngDungException("TAI_KHOAN_DA_XOA", "Tài khoản đã bị xóa, không thể khóa hoặc mở khóa.", 409);
        }

        if (user.VaiTro == VaiTro.QUAN_TRI)
        {
            throw new LoiUngDungException("KHONG_DUOC_PHEP", "Hãy mở khóa quản trị viên ở mục Tài khoản quản trị.", 403);
        }

        user.TrangThai = TrangThaiNguoiDung.HOAT_DONG;
        GhiNhatKy(quanTriId, "MO_KHOA_TAI_KHOAN", $"NguoiDung:{user.Id}", new { user.HoTen });
        await _db.SaveChangesAsync(cancellationToken);

        var soDu = await _db.TaiKhoanVis.AsNoTracking()
            .Where(v => v.NguoiDungThamGiaId == user.Id)
            .Select(v => (int?)v.SoDu)
            .FirstOrDefaultAsync(cancellationToken);

        return new NguoiDungQuanTriDto(
            user.Id, user.HoTen, user.Email, user.SoDienThoai, user.KhuVuc,
            user.VaiTro, user.TrangThai, soDu, user.TaoLuc);
    }

    public async Task<IReadOnlyList<MonHocQuanTriDto>> LayDsMonHocQuanTriAsync(CancellationToken cancellationToken = default)
    {
        var ds = await _db.MonHocs
            .AsNoTracking()
            .OrderBy(m => m.Ten)
            .Select(m => new
            {
                m.Id,
                m.Ten,
                m.DangHoatDong,
                SoGiaSuDangDay = m.DsGiaSuMonHoc.Select(x => x.GiaSuId).Distinct().Count()
            })
            .ToListAsync(cancellationToken);

        return ds.Select(m => new MonHocQuanTriDto(
            Id: m.Id,
            Ten: m.Ten,
            Slug: MonHoc.TaoSlug(m.Ten),
            DangHoatDong: m.DangHoatDong,
            SoGiaSuDangDay: m.SoGiaSuDangDay)).ToList();
    }

    public async Task<MonHocQuanTriDto> TaoMonHocAsync(
        Guid quanTriId,
        TaoMonHocYeuCauDto yeuCau,
        CancellationToken cancellationToken = default)
    {
        var ten = yeuCau.Ten?.Trim() ?? string.Empty;
        if (ten.Length < 2 || ten.Length > 100)
        {
            throw new LoiUngDungException("DU_LIEU_KHONG_HOP_LE", "Tên môn học cần từ 2 đến 100 ký tự.", 400);
        }

        _kiemDuyet.BatBuocNoiDungNguoiDungHopLe([("ten", ten, false)]);

        var daTonTai = await _db.MonHocs.AnyAsync(m => m.Ten.ToLower() == ten.ToLower(), cancellationToken);
        if (daTonTai)
        {
            throw new LoiUngDungException("MON_HOC_DA_TON_TAI", "Môn học này đã có trong danh mục.", 409);
        }

        var mon = new MonHoc { Ten = ten, DangHoatDong = true };
        _db.MonHocs.Add(mon);
        GhiNhatKy(quanTriId, "TAO_MON_HOC", $"MonHoc:{mon.Id}", new { mon.Ten });
        await _db.SaveChangesAsync(cancellationToken);
        _cache?.Remove(GiaSuVaMonHocService.CacheKeyDsMonHoc);

        return new MonHocQuanTriDto(mon.Id, mon.Ten, mon.Slug, mon.DangHoatDong, 0);
    }

    /// <summary>Sửa tên hoặc tạm ẩn môn học.</summary>
    public async Task<MonHocQuanTriDto> CapNhatMonHocAsync(
        Guid quanTriId,
        Guid monHocId,
        CapNhatMonHocYeuCauDto yeuCau,
        CancellationToken cancellationToken = default)
    {
        var mon = await _db.MonHocs
            .Include(m => m.DsGiaSuMonHoc)
            .FirstOrDefaultAsync(m => m.Id == monHocId, cancellationToken)
            ?? throw new LoiUngDungException("KHONG_TIM_THAY", "Không tìm thấy môn học.", 404);

        var ten = yeuCau.Ten?.Trim() ?? string.Empty;
        if (ten.Length < 2 || ten.Length > 100)
        {
            throw new LoiUngDungException("DU_LIEU_KHONG_HOP_LE", "Tên môn học cần từ 2 đến 100 ký tự.", 400);
        }

        _kiemDuyet.BatBuocNoiDungNguoiDungHopLe([("ten", ten, false)]);

        var trungTen = await _db.MonHocs.AnyAsync(
            m => m.Id != monHocId && m.Ten.ToLower() == ten.ToLower(),
            cancellationToken);
        if (trungTen)
        {
            throw new LoiUngDungException("MON_HOC_DA_TON_TAI", "Tên môn học đã trùng với môn khác.", 409);
        }

        mon.Ten = ten;
        mon.DangHoatDong = yeuCau.DangHoatDong;
        GhiNhatKy(quanTriId, "CAP_NHAT_MON_HOC", $"MonHoc:{mon.Id}", new { mon.Ten, mon.DangHoatDong });
        await _db.SaveChangesAsync(cancellationToken);
        _cache?.Remove(GiaSuVaMonHocService.CacheKeyDsMonHoc);

        return new MonHocQuanTriDto(
            mon.Id,
            mon.Ten,
            mon.Slug,
            mon.DangHoatDong,
            mon.DsGiaSuMonHoc.Select(x => x.GiaSuId).Distinct().Count());
    }

    public async Task<IReadOnlyList<MaGiamGiaQuanTriDto>> LayDsMaGiamGiaQuanTriAsync(CancellationToken cancellationToken = default)
    {
        return await _db.MaGiamGias
            .AsNoTracking()
            .OrderByDescending(m => m.DangHoatDong)
            .ThenByDescending(m => m.HetHanLuc)
            .Select(m => new MaGiamGiaQuanTriDto(
                m.Id,
                m.Ma,
                m.Loai,
                m.GiaTri,
                m.GiaTriDonToiThieu,
                m.SoLuotToiDa,
                m.DsDonDatLich.Count(),
                m.BatDauLuc,
                m.HetHanLuc,
                m.DangHoatDong))
            .ToListAsync(cancellationToken);
    }

    public async Task<MaGiamGiaQuanTriDto> TaoMaGiamGiaAsync(
        Guid quanTriId,
        TaoMaGiamGiaYeuCauDto yeuCau,
        CancellationToken cancellationToken = default)
    {
        var ma = (yeuCau.Ma ?? string.Empty).Trim().ToUpperInvariant();
        if (!System.Text.RegularExpressions.Regex.IsMatch(ma, "^[A-Z0-9_]{3,32}$"))
        {
            throw new LoiUngDungException(
                "DU_LIEU_KHONG_HOP_LE",
                "Mã giảm giá phải gồm 3 đến 32 ký tự chữ in hoa, chữ số hoặc dấu gạch dưới.",
                400);
        }

        KiemTraThongSoMaGiamGia(yeuCau.Loai, yeuCau.GiaTri, yeuCau.GiaTriDonToiThieu, yeuCau.SoLuotToiDa, yeuCau.BatDauLuc, yeuCau.HetHanLuc);

        var daTonTai = await _db.MaGiamGias.AnyAsync(m => m.Ma == ma, cancellationToken);
        if (daTonTai)
        {
            throw new LoiUngDungException("MA_GIAM_GIA_DA_TON_TAI", "Mã giảm giá này đã tồn tại trên hệ thống.", 409);
        }

        var batDauUtc = yeuCau.BatDauLuc.Kind == DateTimeKind.Utc ? yeuCau.BatDauLuc : yeuCau.BatDauLuc.ToUniversalTime();
        var hetHanUtc = yeuCau.HetHanLuc.Kind == DateTimeKind.Utc ? yeuCau.HetHanLuc : yeuCau.HetHanLuc.ToUniversalTime();

        var mgg = new MaGiamGia
        {
            Id = Guid.NewGuid(),
            Ma = ma,
            Loai = yeuCau.Loai,
            GiaTri = yeuCau.GiaTri,
            GiaTriDonToiThieu = yeuCau.GiaTriDonToiThieu,
            SoLuotToiDa = yeuCau.SoLuotToiDa,
            BatDauLuc = batDauUtc,
            HetHanLuc = hetHanUtc,
            DangHoatDong = yeuCau.DangHoatDong
        };

        _db.MaGiamGias.Add(mgg);
        _db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            NguoiDungId = quanTriId,
            HanhDong = "TAO_MA_GIAM_GIA",
            DoiTuong = $"MaGiamGia:{mgg.Id}",
            GiaTriMoiJson = System.Text.Json.JsonSerializer.Serialize(new
            {
                mgg.Ma,
                Loai = mgg.Loai.ToString(),
                mgg.GiaTri,
                mgg.GiaTriDonToiThieu,
                mgg.SoLuotToiDa,
                mgg.BatDauLuc,
                mgg.HetHanLuc,
                mgg.DangHoatDong
            }),
            TaoLuc = DateTime.UtcNow
        });

        await _db.SaveChangesAsync(cancellationToken);
        return AnhXaMaGiamGiaQuanTri(mgg);
    }

    public async Task<MaGiamGiaQuanTriDto> CapNhatMaGiamGiaAsync(
        Guid quanTriId,
        Guid maGiamGiaId,
        CapNhatMaGiamGiaYeuCauDto yeuCau,
        CancellationToken cancellationToken = default)
    {
        var mgg = await _db.MaGiamGias
            .Include(m => m.DsDonDatLich)
            .FirstOrDefaultAsync(m => m.Id == maGiamGiaId, cancellationToken)
            ?? throw new LoiUngDungException("KHONG_TIM_THAY", "Không tìm thấy mã giảm giá.", 404);

        KiemTraThongSoMaGiamGia(yeuCau.Loai, yeuCau.GiaTri, yeuCau.GiaTriDonToiThieu, yeuCau.SoLuotToiDa, yeuCau.BatDauLuc, yeuCau.HetHanLuc);

        if (yeuCau.SoLuotToiDa < mgg.SoLanSuDung)
        {
            throw new LoiUngDungException(
                "DU_LIEU_KHONG_HOP_LE",
                $"Số lượt tối đa không được nhỏ hơn số lượt đã sử dụng ({mgg.SoLanSuDung}).",
                422);
        }

        var cuJson = System.Text.Json.JsonSerializer.Serialize(new
        {
            mgg.Ma,
            Loai = mgg.Loai.ToString(),
            mgg.GiaTri,
            mgg.GiaTriDonToiThieu,
            mgg.SoLuotToiDa,
            mgg.BatDauLuc,
            mgg.HetHanLuc,
            mgg.DangHoatDong
        });

        mgg.Loai = yeuCau.Loai;
        mgg.GiaTri = yeuCau.GiaTri;
        mgg.GiaTriDonToiThieu = yeuCau.GiaTriDonToiThieu;
        mgg.SoLuotToiDa = yeuCau.SoLuotToiDa;
        mgg.BatDauLuc = yeuCau.BatDauLuc.Kind == DateTimeKind.Utc ? yeuCau.BatDauLuc : yeuCau.BatDauLuc.ToUniversalTime();
        mgg.HetHanLuc = yeuCau.HetHanLuc.Kind == DateTimeKind.Utc ? yeuCau.HetHanLuc : yeuCau.HetHanLuc.ToUniversalTime();
        mgg.DangHoatDong = yeuCau.DangHoatDong;

        _db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            NguoiDungId = quanTriId,
            HanhDong = "CAP_NHAT_MA_GIAM_GIA",
            DoiTuong = $"MaGiamGia:{mgg.Id}",
            GiaTriCuJson = cuJson,
            GiaTriMoiJson = System.Text.Json.JsonSerializer.Serialize(new
            {
                mgg.Ma,
                Loai = mgg.Loai.ToString(),
                mgg.GiaTri,
                mgg.GiaTriDonToiThieu,
                mgg.SoLuotToiDa,
                mgg.BatDauLuc,
                mgg.HetHanLuc,
                mgg.DangHoatDong
            }),
            TaoLuc = DateTime.UtcNow
        });

        await _db.SaveChangesAsync(cancellationToken);
        return AnhXaMaGiamGiaQuanTri(mgg);
    }

    private void GhiNhatKy(Guid quanTriId, string hanhDong, string doiTuong, object giaTriMoi) =>
        _db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            NguoiDungId = quanTriId,
            HanhDong = hanhDong,
            DoiTuong = doiTuong,
            GiaTriMoiJson = NhatKyJson.Tao(giaTriMoi)
        });

    /// <summary>Kiểm tra mức giảm, số lượt và thời hạn của mã trước khi lưu.</summary>
    private static void KiemTraThongSoMaGiamGia(
        LoaiMaGiamGia loai,
        int giaTri,
        int giaTriDonToiThieu,
        int soLuotToiDa,
        DateTime batDauLuc,
        DateTime hetHanLuc)
    {
        if (loai == LoaiMaGiamGia.PHAN_TRAM && (giaTri < 1 || giaTri > 100))
        {
            throw new LoiUngDungException("DU_LIEU_KHONG_HOP_LE", "Mức giảm theo phần trăm phải từ 1% đến 100%.", 400);
        }

        if (loai == LoaiMaGiamGia.SO_TIEN_CO_DINH && (giaTri < 1_000 || giaTri > 5_000_000))
        {
            throw new LoiUngDungException("DU_LIEU_KHONG_HOP_LE", "Mức giảm số tiền cố định phải từ 1.000đ đến 5.000.000đ.", 400);
        }

        if (giaTriDonToiThieu < 0 || giaTriDonToiThieu > 50_000_000)
        {
            throw new LoiUngDungException("DU_LIEU_KHONG_HOP_LE", "Giá trị đơn tối thiểu không hợp lệ.", 400);
        }

        if (soLuotToiDa < 1 || soLuotToiDa > 100_000)
        {
            throw new LoiUngDungException("DU_LIEU_KHONG_HOP_LE", "Số lượt sử dụng tối đa phải từ 1 đến 100.000.", 400);
        }

        var bd = batDauLuc.Kind == DateTimeKind.Utc ? batDauLuc : batDauLuc.ToUniversalTime();
        var kt = hetHanLuc.Kind == DateTimeKind.Utc ? hetHanLuc : hetHanLuc.ToUniversalTime();
        if (kt <= bd)
        {
            throw new LoiUngDungException("DU_LIEU_KHONG_HOP_LE", "Thời điểm hết hạn phải sau thời điểm bắt đầu hiệu lực.", 400);
        }
    }

    private static MaGiamGiaQuanTriDto AnhXaMaGiamGiaQuanTri(MaGiamGia m) =>
        new(
            Id: m.Id,
            Ma: m.Ma,
            Loai: m.Loai,
            GiaTri: m.GiaTri,
            GiaTriDonToiThieu: m.GiaTriDonToiThieu,
            SoLuotToiDa: m.SoLuotToiDa,
            SoLanSuDung: m.SoLanSuDung,
            BatDauLuc: m.BatDauLuc,
            HetHanLuc: m.HetHanLuc,
            DangHoatDong: m.DangHoatDong);

    private DonDatLichTomTatDto AnhXaDonDatLichTomTat(
        DonDatLich don,
        bool choGiaSu,
        IReadOnlyDictionary<Guid, int>? thuNhapTheoThanhToan,
        DonDatLich? donLienKeTruoc = null,
        GiaSu? giaSu = null)
    {
        var doiTacId = choGiaSu ? don.HocSinhId : (don.GiaSuMonHoc?.GiaSuId ?? Guid.Empty);
        var tenDoiTac = choGiaSu
            ? (don.HocSinh?.HoTen ?? "Học sinh")
            : (don.GiaSuMonHoc?.GiaSu?.HoTen ?? "Gia sư");

        var thanhToanMoiNhat = don.DsThanhToan
            .OrderByDescending(t => t.TaoLuc)
            .FirstOrDefault();

        int phiNenTang;
        int thuNhapGiaSu;
        if (thanhToanMoiNhat is { TrangThai: TrangThaiThanhToan.DA_GIAI_NGAN } ttGiaiNgan &&
            thuNhapTheoThanhToan is not null &&
            thuNhapTheoThanhToan.TryGetValue(ttGiaiNgan.Id, out var thucNhanLichSu))
        {
            var soHocVienTra = Math.Max(0, ttGiaiNgan.SoTien - ttGiaiNgan.TienDaHoan);
            thuNhapGiaSu = thucNhanLichSu;
            phiNenTang = Math.Max(0, soHocVienTra - thucNhanLichSu);
        }
        else
        {
            var soHocVienTra = thanhToanMoiNhat is not null
                ? Math.Max(0, thanhToanMoiNhat.SoTien - thanhToanMoiNhat.TienDaHoan)
                : don.TongTien;
            (_, phiNenTang, thuNhapGiaSu) = BoTinhTaiChinhDon.TinhTaiChinhDon(
                soHocVienTra,
                _policy.DefaultPlatformFeePercent);
        }

        UocTinhDiChuyenDto? uocTinh = null;
        if (choGiaSu && don.HinhThuc == HinhThucBuoiHoc.TRUC_TIEP)
        {
            uocTinh = DichVuUocTinhDiChuyen.PhanTichLoTrinhDiChuyen(don, donLienKeTruoc, giaSu);
        }

        return new DonDatLichTomTatDto(
            Id: don.Id,
            MaDon: don.MaDon,
            DoiTacId: doiTacId,
            TenDoiTac: tenDoiTac,
            TenMonHoc: don.GiaSuMonHoc?.MonHoc?.Ten ?? "Môn học",
            HinhThuc: don.HinhThuc,
            BatDauLuc: don.BatDauLuc,
            KetThucLuc: don.KetThucLuc,
            TrangThai: don.TrangThai,
            LaBuoiHocThu: don.LaBuoiHocThu,
            TongTien: don.TongTien,
            ThuNhapGiaSu: thuNhapGiaSu,
            PhongHocUrl: don.PhongHocUrl,
            TrangThaiThanhToan: thanhToanMoiNhat?.TrangThai,
            DiaChiHocSinh: don.DiaChiHocSinh,
            UocTinhDiChuyen: uocTinh,
            PhiNenTang: phiNenTang,
            DeXuatDoiLich: DeXuatDoiLichDto.TuDon(don));
    }

    private static GiaSuQuanTriDto AnhXaGiaSuQuanTri(GiaSu g) =>
        new(
            Id: g.Id,
            HoTen: g.HoTen,
            Email: g.Email,
            KhuVuc: g.KhuVuc,
            TieuDe: g.TieuDe,
            HocVan: g.HocVan,
            SoNamKinhNghiem: g.SoNamKinhNghiem,
            DayTrucTuyen: g.DayTrucTuyen,
            DayTrucTiep: g.DayTrucTiep,
            BanKinhPhucVuKm: g.DayTrucTiep ? g.BanKinhPhucVuKm : 0,
            TrangThaiHoSo: g.TrangThaiHoSo,
            LyDoTuChoi: g.LyDoTuChoi,
            DaXacMinh: g.DaXacMinh,
            TrangThaiTaiKhoan: g.TrangThai,
            SoMonDay: g.DsMonDay.Count,
            TaoLuc: g.TaoLuc,
            DsGiayTo: g.DsGiayTo
                .OrderByDescending(x => x.DuyetLuc)
                .Select(x => new GiayToQuanTriDto(
                    x.Id,
                    x.Loai,
                    x.TenTepGoc,
                    x.TrangThai,
                    x.DuyetLuc,
                    x.NguoiDuyet?.HoTen,
                    x.NguoiDuyet?.Email))
                .ToList(),
            TenNguoiDuyet: g.NguoiDuyet?.HoTen,
            EmailNguoiDuyet: g.NguoiDuyet?.Email);
}
