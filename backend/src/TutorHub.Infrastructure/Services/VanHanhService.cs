using System.Net.Mail;
using Microsoft.EntityFrameworkCore;
using TutorHub.Application.Common;
using TutorHub.Application.DTOs;
using TutorHub.Application.Services;
using TutorHub.Domain.Entities;
using TutorHub.Domain.Enums;
using TutorHub.Infrastructure.Persistence;

namespace TutorHub.Infrastructure.Services;

/// <summary>Tài khoản quản trị viên, nhật ký kiểm toán và tham số hệ thống.</summary>
public sealed class VanHanhService : IVanHanhService
{
    private sealed record ThamSo(
        string Khoa,
        string Ten,
        string MoTa,
        string DonVi,
        decimal ToiThieu,
        decimal ToiDa,
        bool SoNguyen,
        Func<BookingPolicyOptions, decimal> Doc,
        Action<BookingPolicyOptions, decimal> Ghi);

    private static readonly ThamSo[] DsThamSo =
    [
        new("PHI_NEN_TANG", "Phí nền tảng", "Trừ vào học phí khi giải ngân cho gia sư. Áp dụng cho các buổi giải ngân sau khi lưu.",
            "%", 0, 50, false, p => p.DefaultPlatformFeePercent, (p, v) => p.DefaultPlatformFeePercent = v),
        new("GIO_GIAI_NGAN", "Thời gian chờ giải ngân", "Số giờ sau buổi học để học sinh khiếu nại. Hết thời gian này hệ thống tự trả tiền cho gia sư.",
            "giờ", 1, 168, true, p => p.AutoDisbursementHours, (p, v) => p.AutoDisbursementHours = (int)v),
        new("RUT_TIEN_TOI_THIEU", "Số tiền rút tối thiểu", "Gia sư không tạo được yêu cầu rút thấp hơn mức này.",
            "₫", 10_000, 10_000_000, true, p => p.SoTienRutToiThieu, (p, v) => p.SoTienRutToiThieu = (int)v),
        new("SO_LAN_DOI_LICH", "Số lần đổi lịch tối đa", "Số lần được đổi giờ cho mỗi buổi học.",
            "lần", 0, 10, true, p => p.SoLanDoiLichToiDa, (p, v) => p.SoLanDoiLichToiDa = (int)v),
        new("GIO_DOI_LICH", "Hạn đổi lịch trước giờ học", "Phải đổi trước giờ học ít nhất chừng này.",
            "giờ", 2, 72, true, p => p.SoGioDoiLichToiThieu, (p, v) => p.SoGioDoiLichToiThieu = (int)v)
    ];

    private readonly AppDbContext _db;
    private readonly BookingPolicyOptions _policy;

    public VanHanhService(AppDbContext db, BookingPolicyOptions policy)
    {
        _db = db;
        _policy = policy;
    }

    public async Task<IReadOnlyList<QuanTriVienDto>> LayDsQuanTriVienAsync(Guid quanTriId, CancellationToken cancellationToken = default)
    {
        var ds = await _db.QuanTriViens.AsNoTracking().OrderBy(q => q.TaoLuc).ToListAsync(cancellationToken);
        return ds.Select(q => AnhXa(q, quanTriId)).ToList();
    }

    public async Task<QuanTriVienDto> TaoQuanTriVienAsync(
        Guid quanTriId, TaoQuanTriVienYeuCauDto yeuCau, string? diaChiIp, CancellationToken cancellationToken = default)
    {
        var hoTen = yeuCau.HoTen?.Trim() ?? string.Empty;
        var email = yeuCau.Email?.Trim().ToLowerInvariant() ?? string.Empty;
        if (hoTen.Length < 2 || hoTen.Length > 100)
        {
            throw new LoiUngDungException("DU_LIEU_KHONG_HOP_LE", "Họ tên cần từ 2 đến 100 ký tự.", 400);
        }

        if (email.Length > 200 || !MailAddress.TryCreate(email, out var diaChi) || diaChi.Address != email)
        {
            throw new LoiUngDungException("DU_LIEU_KHONG_HOP_LE", "Email không đúng định dạng.", 400);
        }

        XacThucService.KiemTraDoManhMatKhau(yeuCau.MatKhau);
        await XacNhanQuanTriAsync(quanTriId, yeuCau.MatKhauXacNhan, diaChiIp, cancellationToken);

        if (await _db.NguoiDungs.AnyAsync(u => u.Email == email, cancellationToken))
        {
            throw new LoiUngDungException("EMAIL_DA_TON_TAI", "Email này đã có tài khoản.", 409);
        }

        var moi = new QuanTriVien
        {
            HoTen = hoTen,
            Email = email,
            MatKhauHash = XacThucService.BamMatKhau(yeuCau.MatKhau),
            XacThucEmailLuc = DateTime.UtcNow
        };
        _db.QuanTriViens.Add(moi);
        GhiNhatKy(quanTriId, "TAO_QUAN_TRI_VIEN", $"NguoiDung:{moi.Id}", null, new { moi.HoTen, moi.Email }, diaChiIp);
        await _db.SaveChangesAsync(cancellationToken);
        return AnhXa(moi, quanTriId);
    }

    /// <summary>Khóa hoặc mở khóa quản trị viên khác. Không tự khóa được nên luôn còn ít nhất một người hoạt động.</summary>
    public async Task<QuanTriVienDto> DoiTrangThaiQuanTriVienAsync(
        Guid quanTriId, Guid taiKhoanId, DoiTrangThaiQuanTriVienYeuCauDto yeuCau, string? diaChiIp, CancellationToken cancellationToken = default)
    {
        if (quanTriId == taiKhoanId)
        {
            throw new LoiUngDungException("KHONG_DUOC_TU_THAO_TAC", "Bạn không thể tự khóa tài khoản đang đăng nhập.", 422);
        }

        await XacNhanQuanTriAsync(quanTriId, yeuCau.MatKhauXacNhan, diaChiIp, cancellationToken);

        await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);
        await KhoaUngDungSqlHelper.KhoaTaiNguyenTrongGiaoDichAsync(_db, ["quan-tri-vien"], cancellationToken);

        // Hai người khóa nhau cùng lúc: người bị khóa trước không được khóa tiếp
        if (!await _db.QuanTriViens.AnyAsync(q => q.Id == quanTriId && q.TrangThai == TrangThaiNguoiDung.HOAT_DONG, cancellationToken))
        {
            throw new LoiUngDungException("KHONG_CO_QUYEN", "Tài khoản quản trị của bạn không còn hoạt động.", 403);
        }

        var taiKhoan = await _db.QuanTriViens.FirstOrDefaultAsync(q => q.Id == taiKhoanId, cancellationToken)
            ?? throw new LoiUngDungException("KHONG_TIM_THAY", "Không tìm thấy quản trị viên.", 404);
        if (taiKhoan.TrangThai == TrangThaiNguoiDung.DA_XOA)
        {
            throw new LoiUngDungException("TAI_KHOAN_DA_XOA", "Tài khoản đã bị vô hiệu hóa, không thể khóa hoặc mở khóa.", 409);
        }

        taiKhoan.TrangThai = yeuCau.Khoa ? TrangThaiNguoiDung.BI_KHOA : TrangThaiNguoiDung.HOAT_DONG;
        GhiNhatKy(
            quanTriId,
            yeuCau.Khoa ? "KHOA_QUAN_TRI_VIEN" : "MO_KHOA_QUAN_TRI_VIEN",
            $"NguoiDung:{taiKhoan.Id}",
            null,
            new { taiKhoan.HoTen, taiKhoan.Email },
            diaChiIp);
        await _db.SaveChangesAsync(cancellationToken);
        if (yeuCau.Khoa)
        {
            await _db.PhienDangNhaps.Where(p => p.NguoiDungId == taiKhoan.Id).ExecuteDeleteAsync(cancellationToken);
        }

        await tx.CommitAsync(cancellationToken);
        return AnhXa(taiKhoan, quanTriId);
    }

    public async Task<KetQuaPhanTrangDto<NhatKyKiemToanDto>> LayNhatKyAsync(
        string? hanhDong, string? tuKhoa, DateOnly? tuNgay, DateOnly? denNgay, int trang, int kichThuocTrang, CancellationToken cancellationToken = default)
    {
        var trangChuan = Math.Max(1, trang);
        var kichThuocChuan = Math.Clamp(kichThuocTrang, 1, 100);

        var truyVan =
            from a in _db.AuditLogs.AsNoTracking()
            join u in _db.NguoiDungs.AsNoTracking() on a.NguoiDungId equals (Guid?)u.Id into nhom
            from u in nhom.DefaultIfEmpty()
            select new { NhatKy = a, HoTen = u == null ? null : u.HoTen, Email = u == null ? null : u.Email };

        if (!string.IsNullOrWhiteSpace(hanhDong))
        {
            truyVan = truyVan.Where(x => x.NhatKy.HanhDong == hanhDong);
        }

        // Người dùng chọn ngày theo giờ Việt Nam, CSDL lưu giờ UTC
        if (tuNgay is { } tu)
        {
            var moc = tu.ToDateTime(TimeOnly.MinValue).AddHours(-7);
            truyVan = truyVan.Where(x => x.NhatKy.TaoLuc >= moc);
        }

        if (denNgay is { } den && den < DateOnly.MaxValue)
        {
            var moc = den.AddDays(1).ToDateTime(TimeOnly.MinValue).AddHours(-7);
            truyVan = truyVan.Where(x => x.NhatKy.TaoLuc < moc);
        }

        if (!string.IsNullOrWhiteSpace(tuKhoa))
        {
            var tk = tuKhoa.Trim();
            truyVan = truyVan.Where(x =>
                x.NhatKy.DoiTuong.Contains(tk) ||
                (x.NhatKy.GiaTriMoiJson != null && x.NhatKy.GiaTriMoiJson.Contains(tk)) ||
                (x.HoTen != null && x.HoTen.Contains(tk)) ||
                (x.Email != null && x.Email.Contains(tk)));
        }

        var tong = await truyVan.CountAsync(cancellationToken);
        var ds = await truyVan
            .OrderByDescending(x => x.NhatKy.TaoLuc)
            .ThenBy(x => x.NhatKy.Id)
            .Skip((trangChuan - 1) * kichThuocChuan)
            .Take(kichThuocChuan)
            .ToListAsync(cancellationToken);

        return new KetQuaPhanTrangDto<NhatKyKiemToanDto>(
            ds.Select(x => new NhatKyKiemToanDto(
                x.NhatKy.Id,
                x.HoTen,
                x.Email,
                x.NhatKy.HanhDong,
                x.NhatKy.DoiTuong,
                x.NhatKy.GiaTriCuJson,
                x.NhatKy.GiaTriMoiJson,
                x.NhatKy.DiaChiIp,
                x.NhatKy.TaoLuc)).ToList(),
            trangChuan,
            kichThuocChuan,
            tong,
            (int)Math.Ceiling(tong / (double)kichThuocChuan));
    }

    public async Task<IReadOnlyList<string>> LayDsHanhDongNhatKyAsync(CancellationToken cancellationToken = default) =>
        await _db.AuditLogs.AsNoTracking().Select(a => a.HanhDong).Distinct().OrderBy(h => h).ToListAsync(cancellationToken);

    public ThamSoCongKhaiDto LayThamSoCongKhai() => new(
        _policy.DefaultPlatformFeePercent,
        _policy.AutoDisbursementHours,
        _policy.SoTienRutToiThieu,
        _policy.SoLanDoiLichToiDa,
        _policy.SoGioDoiLichToiThieu);

    public async Task<IReadOnlyList<ThamSoHeThongDto>> LayDsThamSoAsync(CancellationToken cancellationToken = default)
    {
        var daLuu = await _db.CauHinhHeThongs
            .AsNoTracking()
            .Include(c => c.NguoiCapNhat)
            .ToDictionaryAsync(c => c.Khoa, cancellationToken);

        return DsThamSo.Select(t =>
        {
            var dong = daLuu.GetValueOrDefault(t.Khoa);
            return new ThamSoHeThongDto(
                t.Khoa, t.Ten, t.MoTa, t.DonVi, t.Doc(_policy), t.ToiThieu, t.ToiDa, dong?.CapNhatLuc, dong?.NguoiCapNhat?.HoTen);
        }).ToList();
    }

    public async Task<IReadOnlyList<ThamSoHeThongDto>> CapNhatThamSoAsync(
        Guid quanTriId, CapNhatThamSoYeuCauDto yeuCau, string? diaChiIp, CancellationToken cancellationToken = default)
    {
        var dsDoi = new List<(ThamSo ThamSo, decimal GiaTri)>();
        foreach (var (khoa, giaTri) in yeuCau.DsGiaTri ?? new Dictionary<string, decimal>())
        {
            var thamSo = Array.Find(DsThamSo, t => t.Khoa == khoa)
                ?? throw new LoiUngDungException("DU_LIEU_KHONG_HOP_LE", "Có tham số không tồn tại.", 400);
            if (giaTri < thamSo.ToiThieu || giaTri > thamSo.ToiDa)
            {
                throw new LoiUngDungException(
                    "DU_LIEU_KHONG_HOP_LE", $"{thamSo.Ten} phải từ {thamSo.ToiThieu:N0} đến {thamSo.ToiDa:N0} {thamSo.DonVi}.", 400);
            }

            if (thamSo.SoNguyen ? giaTri != decimal.Truncate(giaTri) : giaTri != Math.Round(giaTri, 2))
            {
                throw new LoiUngDungException(
                    "DU_LIEU_KHONG_HOP_LE", thamSo.SoNguyen ? $"{thamSo.Ten} phải là số nguyên." : $"{thamSo.Ten} chỉ nhận tối đa 2 chữ số thập phân.", 400);
            }

            if (giaTri != thamSo.Doc(_policy))
            {
                dsDoi.Add((thamSo, giaTri));
            }
        }

        if (dsDoi.Count == 0)
        {
            throw new LoiUngDungException("KHONG_CO_THAY_DOI", "Chưa có tham số nào thay đổi.", 400);
        }

        await XacNhanQuanTriAsync(quanTriId, yeuCau.MatKhauXacNhan, diaChiIp, cancellationToken);

        var now = DateTime.UtcNow;
        foreach (var (thamSo, giaTri) in dsDoi)
        {
            var dong = await _db.CauHinhHeThongs.FirstOrDefaultAsync(c => c.Khoa == thamSo.Khoa, cancellationToken);
            if (dong is null)
            {
                dong = new CauHinhHeThong { Khoa = thamSo.Khoa };
                _db.CauHinhHeThongs.Add(dong);
            }

            dong.GiaTri = giaTri;
            dong.CapNhatLuc = now;
            dong.NguoiCapNhatId = quanTriId;
        }

        GhiNhatKy(
            quanTriId,
            "CAP_NHAT_THAM_SO",
            "CauHinhHeThong",
            dsDoi.ToDictionary(x => x.ThamSo.Ten, x => x.ThamSo.Doc(_policy)),
            dsDoi.ToDictionary(x => x.ThamSo.Ten, x => x.GiaTri),
            diaChiIp);
        await _db.SaveChangesAsync(cancellationToken);

        foreach (var (thamSo, giaTri) in dsDoi)
        {
            thamSo.Ghi(_policy, giaTri);
        }

        return await LayDsThamSoAsync(cancellationToken);
    }

    public async Task NapThamSoAsync(CancellationToken cancellationToken = default)
    {
        var daLuu = await _db.CauHinhHeThongs.AsNoTracking().ToListAsync(cancellationToken);
        foreach (var dong in daLuu)
        {
            var thamSo = Array.Find(DsThamSo, t => t.Khoa == dong.Khoa);
            if (thamSo is not null && dong.GiaTri >= thamSo.ToiThieu && dong.GiaTri <= thamSo.ToiDa)
            {
                thamSo.Ghi(_policy, dong.GiaTri);
            }
        }
    }

    private async Task XacNhanQuanTriAsync(Guid quanTriId, string? matKhau, string? diaChiIp, CancellationToken cancellationToken)
    {
        var quanTri = await _db.QuanTriViens.AsNoTracking().FirstOrDefaultAsync(q => q.Id == quanTriId, cancellationToken);
        if (quanTri is not { TrangThai: TrangThaiNguoiDung.HOAT_DONG })
        {
            throw new LoiUngDungException("KHONG_CO_QUYEN", "Tài khoản quản trị của bạn không còn hoạt động.", 403);
        }

        await ViVaTaiChinhService.XacNhanMatKhauNhayCamAsync(_db, quanTri, matKhau, "QuanTri", diaChiIp, cancellationToken);
    }

    private void GhiNhatKy(Guid quanTriId, string hanhDong, string doiTuong, object? cu, object moi, string? diaChiIp) =>
        _db.AuditLogs.Add(new AuditLog
        {
            NguoiDungId = quanTriId,
            HanhDong = hanhDong,
            DoiTuong = doiTuong,
            GiaTriCuJson = cu is null ? null : NhatKyJson.Tao(cu),
            GiaTriMoiJson = NhatKyJson.Tao(moi),
            DiaChiIp = diaChiIp
        });

    private static QuanTriVienDto AnhXa(QuanTriVien q, Guid toiId) =>
        new(q.Id, q.HoTen, q.Email, q.TrangThai, q.TaoLuc, q.Id == toiId);
}
