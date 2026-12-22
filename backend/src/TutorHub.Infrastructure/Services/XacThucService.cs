using System.Collections.Concurrent;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using TutorHub.Application.Common;
using TutorHub.Application.DTOs;
using TutorHub.Application.Services;
using TutorHub.Domain.Entities;
using TutorHub.Domain.Enums;
using TutorHub.Infrastructure.Persistence;

namespace TutorHub.Infrastructure.Services;

public sealed class XacThucService : IXacThucService
{
    private const int SoLanSaiMatKhauToiDa = 5;
    private const int SoLanSaiOtpToiDa = 5;
    private const int PhutHetHanOtp = 15;
    private const int CooldownGuiEmailGiay = 60;
    private static readonly TimeSpan ThoiGianTamKhoa = TimeSpan.FromMinutes(15);

    private sealed record PhienOtpNoiBo(
        Guid NguoiDungId,
        string Email,
        string Loai,
        string MaOtpHash,
        DateTime HetHanUtc,
        DateTime TaoLucUtc,
        int SoLanThuSai);

    private static readonly ConcurrentDictionary<string, (int SoLanSai, DateTime? KhoaDenUtc)> BoDemSaiMatKhau = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, (Guid NguoiDungId, DateTime HetHanUtc, bool DaThuHoi)> KhoRefreshToken = new();
    private static readonly ConcurrentDictionary<string, PhienOtpNoiBo> KhoOtpTheoKhoa = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, DateTime> KhoCooldownGuiEmail = new(StringComparer.OrdinalIgnoreCase);

    private readonly AppDbContext _db;
    private readonly IConfiguration _config;
    private readonly IKiemDuyetNoiDungService _kiemDuyet;
    private readonly IGuiEmailService _emailService;
    private readonly ILogger<XacThucService> _logger;

    public XacThucService(
        AppDbContext db,
        IConfiguration config,
        IKiemDuyetNoiDungService kiemDuyet,
        IGuiEmailService emailService,
        ILogger<XacThucService> logger)
    {
        _db = db;
        _config = config;
        _kiemDuyet = kiemDuyet;
        _emailService = emailService;
        _logger = logger;
    }

    public static string BamMatKhau(string matKhau)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(matKhau),
            salt,
            100_000,
            HashAlgorithmName.SHA256,
            32);

        return $"PBKDF2$100000${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    public static bool XacMinhMatKhau(string matKhau, string matKhauHash)
    {
        if (string.IsNullOrWhiteSpace(matKhau) || string.IsNullOrWhiteSpace(matKhauHash))
        {
            return false;
        }

        var parts = matKhauHash.Split('$');
        if (parts.Length != 4 || parts[0] != "PBKDF2" || !int.TryParse(parts[1], out var iterations))
        {
            return false;
        }

        try
        {
            var salt = Convert.FromBase64String(parts[2]);
            var expectedHash = Convert.FromBase64String(parts[3]);
            var actualHash = Rfc2898DeriveBytes.Pbkdf2(
                Encoding.UTF8.GetBytes(matKhau),
                salt,
                iterations,
                HashAlgorithmName.SHA256,
                expectedHash.Length);

            return CryptographicOperations.FixedTimeEquals(actualHash, expectedHash);
        }
        catch
        {
            return false;
        }
    }

    public static void KiemTraDoManhMatKhau(string? matKhau)
    {
        if (string.IsNullOrWhiteSpace(matKhau) ||
            matKhau.Length < 8 ||
            matKhau.Length > 72 ||
            !Regex.IsMatch(matKhau, "[A-Za-z]") ||
            !Regex.IsMatch(matKhau, "\\d"))
        {
            throw new LoiUngDungException(
                "MAT_KHAU_YEU",
                "Mật khẩu phải từ 8 đến 72 ký tự, bao gồm ít nhất 1 chữ cái và 1 chữ số.",
                400);
        }
    }

    public async Task<KetQuaDangNhapDto> DangKyAsync(DangKyYeuCauDto yeuCau, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(yeuCau.Email) || !yeuCau.Email.Contains('@'))
        {
            throw new LoiUngDungException("DU_LIEU_KHONG_HOP_LE", "Địa chỉ email không hợp lệ.", 400);
        }

        if (string.IsNullOrWhiteSpace(yeuCau.HoTen) || yeuCau.HoTen.Trim().Length < 2)
        {
            throw new LoiUngDungException("DU_LIEU_KHONG_HOP_LE", "Họ tên phải có ít nhất 2 ký tự.", 400);
        }

        _kiemDuyet.BatBuocNoiDungNguoiDungHopLe([("hoTen", yeuCau.HoTen, true)]);

        if (yeuCau.VaiTro is not (VaiTro.HOC_SINH or VaiTro.GIA_SU))
        {
            throw new LoiUngDungException("DU_LIEU_KHONG_HOP_LE", "Chỉ cho phép đăng ký vai trò Học sinh hoặc Gia sư.", 400);
        }

        KiemTraDoManhMatKhau(yeuCau.MatKhau);

        var emailChuan = yeuCau.Email.Trim().ToLowerInvariant();
        var taiKhoanTrungEmail = await _db.NguoiDungs
            .FirstOrDefaultAsync(x => x.Email == emailChuan, cancellationToken);

        if (taiKhoanTrungEmail is not null && taiKhoanTrungEmail.TrangThai != TrangThaiNguoiDung.DA_XOA)
        {
            throw new LoiUngDungException("EMAIL_DA_DUOC_DUNG", "Email này đã được đăng ký trên hệ thống.", 409);
        }

        var now = DateTime.UtcNow;
        var hash = BamMatKhau(yeuCau.MatKhau);
        NguoiDungThamGia nguoiDungMoi;

        if (yeuCau.VaiTro == VaiTro.GIA_SU)
        {
            nguoiDungMoi = new GiaSu
            {
                Id = Guid.NewGuid(),
                Email = emailChuan,
                MatKhauHash = hash,
                HoTen = yeuCau.HoTen.Trim(),
                SoDienThoai = string.IsNullOrWhiteSpace(yeuCau.SoDienThoai) ? null : yeuCau.SoDienThoai.Trim(),
                KhuVuc = string.IsNullOrWhiteSpace(yeuCau.KhuVuc) ? null : yeuCau.KhuVuc.Trim(),
                TrangThai = TrangThaiNguoiDung.HOAT_DONG,
                XacThucEmailLuc = null,
                TaoLuc = now,
                TieuDe = string.Empty,
                GioiThieu = string.Empty,
                HocVan = string.Empty,
                SoNamKinhNghiem = 0,
                DayTrucTuyen = true,
                DayTrucTiep = false,
                TrangThaiHoSo = TrangThaiHoSoGiaSu.NHAP,
                BanKinhPhucVuKm = 10
            };
        }
        else
        {
            nguoiDungMoi = new HocSinh
            {
                Id = Guid.NewGuid(),
                Email = emailChuan,
                MatKhauHash = hash,
                HoTen = yeuCau.HoTen.Trim(),
                SoDienThoai = string.IsNullOrWhiteSpace(yeuCau.SoDienThoai) ? null : yeuCau.SoDienThoai.Trim(),
                KhuVuc = string.IsNullOrWhiteSpace(yeuCau.KhuVuc) ? null : yeuCau.KhuVuc.Trim(),
                TrangThai = TrangThaiNguoiDung.HOAT_DONG,
                XacThucEmailLuc = null,
                TaoLuc = now
            };
        }

        var vi = new TaiKhoanVi
        {
            Id = Guid.NewGuid(),
            NguoiDungThamGiaId = nguoiDungMoi.Id,
            SoDu = 0,
            TaoLuc = now
        };
        nguoiDungMoi.TaiKhoanVi = vi;

        await using (var tx = await _db.Database.BeginTransactionAsync(cancellationToken))
        {
            try
            {
                if (taiKhoanTrungEmail is not null)
                {
                    // Giải phóng email của tài khoản đã xóa để giữ UNIQUE(Email); lịch sử đơn và ví vẫn gắn với Id cũ
                    _db.AuditLogs.Add(new AuditLog
                    {
                        NguoiDungId = taiKhoanTrungEmail.Id,
                        HanhDong = "GIAI_PHONG_EMAIL",
                        DoiTuong = $"NguoiDung:{taiKhoanTrungEmail.Id}",
                        GiaTriCuJson = System.Text.Json.JsonSerializer.Serialize(new { email = emailChuan }),
                        TaoLuc = now
                    });
                    taiKhoanTrungEmail.Email = $"da-xoa-{taiKhoanTrungEmail.Id:N}@tutorhub.invalid";
                    await _db.SaveChangesAsync(cancellationToken);
                }

                _db.NguoiDungThamGias.Add(nguoiDungMoi);
                await _db.SaveChangesAsync(cancellationToken);
                await tx.CommitAsync(cancellationToken);
            }
            catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
            {
                // Hai yêu cầu đăng ký cùng email chạy song song: yêu cầu đến sau vi phạm UNIQUE(Email)
                throw new LoiUngDungException("EMAIL_DA_DUOC_DUNG", "Email này đã được đăng ký trên hệ thống.", 409);
            }
        }

        var daGuiEmailXacThuc = false;
        if (_emailService.DaCauHinhGuiEmailThat)
        {
            var maOtp = TaoMaOtp6So(nguoiDungMoi.Id, nguoiDungMoi.Email, "XAC_THUC_EMAIL", TimeSpan.FromMinutes(PhutHetHanOtp));
            try
            {
                await _emailService.GuiEmailXacThucAsync(
                    nguoiDungMoi.Email,
                    nguoiDungMoi.HoTen,
                    maOtp,
                    PhutHetHanOtp,
                    cancellationToken);
                KhoCooldownGuiEmail[$"XAC_THUC_EMAIL:{nguoiDungMoi.Id:N}"] = DateTime.UtcNow;
                daGuiEmailXacThuc = true;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Đăng ký tài khoản {Email} thành công nhưng gửi email xác thực ban đầu thất bại.", nguoiDungMoi.Email);
            }
        }

        return TaoKetQuaDangNhap(nguoiDungMoi, vi.SoDu, daGuiEmailXacThuc);
    }

    public async Task<KetQuaDangNhapDto> DangNhapAsync(DangNhapYeuCauDto yeuCau, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(yeuCau.Email) || string.IsNullOrWhiteSpace(yeuCau.MatKhau))
        {
            throw new LoiUngDungException("SAI_THONG_TIN_DANG_NHAP", "Email hoặc mật khẩu không chính xác.", 401);
        }

        var emailChuan = yeuCau.Email.Trim().ToLowerInvariant();
        if (BoDemSaiMatKhau.TryGetValue(emailChuan, out var trangThaiKhoa) &&
            trangThaiKhoa.KhoaDenUtc.HasValue &&
            trangThaiKhoa.KhoaDenUtc.Value > DateTime.UtcNow)
        {
            var soPhutConLai = Math.Max(1, (int)Math.Ceiling((trangThaiKhoa.KhoaDenUtc.Value - DateTime.UtcNow).TotalMinutes));
            throw new LoiUngDungException(
                "TAI_KHOAN_TAM_KHOA",
                $"Tài khoản tạm thời bị khóa do nhập sai mật khẩu 5 lần. Vui lòng thử lại sau {soPhutConLai} phút.",
                423);
        }

        var nguoiDung = await _db.NguoiDungs
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Email == emailChuan, cancellationToken);

        if (nguoiDung is null || nguoiDung.TrangThai == TrangThaiNguoiDung.DA_XOA)
        {
            GhiNhanSaiMatKhau(emailChuan);
            throw new LoiUngDungException("SAI_THONG_TIN_DANG_NHAP", "Email hoặc mật khẩu không chính xác.", 401);
        }

        if (nguoiDung.TrangThai == TrangThaiNguoiDung.BI_KHOA)
        {
            throw new LoiUngDungException("TAI_KHOAN_BI_KHOA", "Tài khoản của bạn đã bị khóa bởi quản trị viên.", 403);
        }

        if (!XacMinhMatKhau(yeuCau.MatKhau, nguoiDung.MatKhauHash))
        {
            GhiNhanSaiMatKhau(emailChuan);
            throw new LoiUngDungException("SAI_THONG_TIN_DANG_NHAP", "Email hoặc mật khẩu không chính xác.", 401);
        }

        BoDemSaiMatKhau.TryRemove(emailChuan, out _);

        int? soDuVi = null;
        if (nguoiDung is NguoiDungThamGia)
        {
            soDuVi = await _db.TaiKhoanVis
                .Where(v => v.NguoiDungThamGiaId == nguoiDung.Id)
                .Select(v => (int?)v.SoDu)
                .FirstOrDefaultAsync(cancellationToken) ?? 0;
        }

        return TaoKetQuaDangNhap(nguoiDung, soDuVi);
    }

    public async Task<KetQuaDangNhapDto> LamMoiTokenAsync(LamMoiTokenYeuCauDto yeuCau, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(yeuCau.RefreshToken))
        {
            throw new LoiUngDungException("TOKEN_KHONG_HOP_LE", "Refresh token không hợp lệ.", 401);
        }

        var hash = BamSha256(yeuCau.RefreshToken);
        if (!KhoRefreshToken.TryGetValue(hash, out var phien) ||
            phien.DaThuHoi ||
            phien.HetHanUtc <= DateTime.UtcNow)
        {
            throw new LoiUngDungException("TOKEN_KHONG_HOP_LE", "Phiên đăng nhập đã hết hạn hoặc bị thu hồi.", 401);
        }

        // Thu hồi nguyên tử (compare-and-swap) chống tấn công phát lại song song (Refresh Token Replay TOCTOU)
        var phienDaThuHoi = (phien.NguoiDungId, phien.HetHanUtc, true);
        if (!KhoRefreshToken.TryUpdate(hash, phienDaThuHoi, phien))
        {
            throw new LoiUngDungException("TOKEN_KHONG_HOP_LE", "Phiên đăng nhập đã hết hạn hoặc bị thu hồi.", 401);
        }

        var nguoiDung = await _db.NguoiDungs
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == phien.NguoiDungId, cancellationToken);

        if (nguoiDung is null || nguoiDung.TrangThai != TrangThaiNguoiDung.HOAT_DONG)
        {
            throw new LoiUngDungException("TOKEN_KHONG_HOP_LE", "Tài khoản không còn hoạt động.", 401);
        }

        int? soDuVi = null;
        if (nguoiDung is NguoiDungThamGia)
        {
            soDuVi = await _db.TaiKhoanVis
                .Where(v => v.NguoiDungThamGiaId == nguoiDung.Id)
                .Select(v => (int?)v.SoDu)
                .FirstOrDefaultAsync(cancellationToken) ?? 0;
        }

        return TaoKetQuaDangNhap(nguoiDung, soDuVi);
    }

    public Task DangXuatAsync(Guid nguoiDungId, CancellationToken cancellationToken = default)
    {
        foreach (var kvp in KhoRefreshToken)
        {
            if (kvp.Value.NguoiDungId == nguoiDungId)
            {
                KhoRefreshToken[kvp.Key] = (kvp.Value.NguoiDungId, kvp.Value.HetHanUtc, true);
            }
        }

        return Task.CompletedTask;
    }

    public async Task<NguoiDungHienTaiDto> XacThucEmailAsync(
        Guid? nguoiDungId,
        string token,
        CancellationToken cancellationToken = default)
    {
        var ma = (token ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(ma))
        {
            throw new LoiUngDungException("TOKEN_KHONG_HOP_LE", "Vui lòng nhập mã xác thực email gồm 6 chữ số.", 400);
        }

        if (!nguoiDungId.HasValue)
        {
            throw new LoiUngDungException("CHUA_DANG_NHAP", "Vui lòng đăng nhập để xác thực địa chỉ email.", 401);
        }

        var khoa = $"XAC_THUC_EMAIL:{nguoiDungId.Value:N}";
        var mucUserId = KiemTraVaTieuThuOtp(khoa, ma, "Mã xác thực email không chính xác hoặc đã hết hạn.");

        var nguoiDung = await _db.NguoiDungs
            .FirstOrDefaultAsync(x => x.Id == mucUserId, cancellationToken)
            ?? throw new LoiUngDungException("KHONG_TIM_THAY", "Không tìm thấy người dùng.", 404);

        nguoiDung.XacThucEmailLuc ??= DateTime.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);

        return await LayThongTinToiAsync(nguoiDung.Id, cancellationToken);
    }

    public async Task<KetQuaGuiEmailOtpDto> GuiLaiXacThucEmailAsync(Guid nguoiDungId, CancellationToken cancellationToken = default)
    {
        var nguoiDung = await _db.NguoiDungs
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == nguoiDungId, cancellationToken)
            ?? throw new LoiUngDungException("KHONG_TIM_THAY", "Không tìm thấy người dùng.", 404);

        if (nguoiDung.XacThucEmailLuc.HasValue)
        {
            return new KetQuaGuiEmailOtpDto(
                DaGui: false,
                DaGuiEmailThat: false,
                ThongBao: "Địa chỉ email tài khoản của bạn đã được xác thực trước đó.",
                ThoiGianHetHanPhut: 0,
                CooldownGiay: 0);
        }

        KiemTraCooldownGuiEmail($"XAC_THUC_EMAIL:{nguoiDung.Id:N}");

        var maOtp = TaoMaOtp6So(nguoiDung.Id, nguoiDung.Email, "XAC_THUC_EMAIL", TimeSpan.FromMinutes(PhutHetHanOtp));
        await _emailService.GuiEmailXacThucAsync(
            nguoiDung.Email,
            nguoiDung.HoTen,
            maOtp,
            PhutHetHanOtp,
            cancellationToken);

        KhoCooldownGuiEmail[$"XAC_THUC_EMAIL:{nguoiDung.Id:N}"] = DateTime.UtcNow;

        return new KetQuaGuiEmailOtpDto(
            DaGui: true,
            DaGuiEmailThat: true,
            ThongBao: $"Đã gửi mã xác thực 6 chữ số tới {CheEmail(nguoiDung.Email)}. Vui lòng kiểm tra hộp thư (kể cả mục Thư rác).",
            ThoiGianHetHanPhut: PhutHetHanOtp,
            CooldownGiay: CooldownGuiEmailGiay);
    }

    public async Task<KetQuaGuiEmailOtpDto> QuenMatKhauAsync(string email, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@'))
        {
            throw new LoiUngDungException("DU_LIEU_KHONG_HOP_LE", "Vui lòng nhập địa chỉ email hợp lệ.", 400);
        }

        if (!_emailService.DaCauHinhGuiEmailThat)
        {
            throw new LoiUngDungException(
                "CHUA_CAU_HINH_EMAIL",
                "Hệ thống chưa cấu hình máy chủ gửi email thật (RESEND_API_KEY hoặc SMTP_HOST/SMTP_USER/SMTP_PASSWORD). Vui lòng liên hệ quản trị viên.",
                503);
        }

        var emailChuan = email.Trim().ToLowerInvariant();
        KiemTraCooldownGuiEmail($"DAT_LAI_MAT_KHAU:{emailChuan}");

        var nguoiDung = await _db.NguoiDungs
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Email == emailChuan && x.TrangThai == TrangThaiNguoiDung.HOAT_DONG, cancellationToken);

        if (nguoiDung is not null)
        {
            var maOtp = TaoMaOtp6So(nguoiDung.Id, emailChuan, "DAT_LAI_MAT_KHAU", TimeSpan.FromMinutes(PhutHetHanOtp));
            await _emailService.GuiEmailDatLaiMatKhauAsync(
                nguoiDung.Email,
                nguoiDung.HoTen,
                maOtp,
                PhutHetHanOtp,
                cancellationToken);
        }

        KhoCooldownGuiEmail[$"DAT_LAI_MAT_KHAU:{emailChuan}"] = DateTime.UtcNow;

        return new KetQuaGuiEmailOtpDto(
            DaGui: true,
            DaGuiEmailThat: true,
            ThongBao: "Nếu email tồn tại trên hệ thống, mã khôi phục gồm 6 chữ số đã được gửi tới hộp thư của bạn (hiệu lực 15 phút).",
            ThoiGianHetHanPhut: PhutHetHanOtp,
            CooldownGiay: CooldownGuiEmailGiay);
    }

    public async Task DatLaiMatKhauAsync(DatLaiMatKhauYeuCauDto yeuCau, CancellationToken cancellationToken = default)
    {
        KiemTraDoManhMatKhau(yeuCau.MatKhauMoi);

        var ma = (yeuCau.Token ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(ma))
        {
            throw new LoiUngDungException("TOKEN_KHONG_HOP_LE", "Vui lòng nhập mã khôi phục 6 chữ số từ hộp thư.", 400);
        }

        if (string.IsNullOrWhiteSpace(yeuCau.Email) || !yeuCau.Email.Contains('@'))
        {
            throw new LoiUngDungException("DU_LIEU_KHONG_HOP_LE", "Vui lòng nhập địa chỉ email tài khoản cần đặt lại mật khẩu.", 400);
        }

        var khoa = $"DAT_LAI_MAT_KHAU:{yeuCau.Email.Trim().ToLowerInvariant()}";
        var userId = KiemTraVaTieuThuOtp(khoa, ma, "Mã khôi phục mật khẩu không chính xác hoặc đã hết hạn.");

        var nguoiDung = await _db.NguoiDungs
            .FirstOrDefaultAsync(x => x.Id == userId, cancellationToken)
            ?? throw new LoiUngDungException("KHONG_TIM_THAY", "Không tìm thấy người dùng.", 404);

        nguoiDung.DoiMatKhau(BamMatKhau(yeuCau.MatKhauMoi));
        await _db.SaveChangesAsync(cancellationToken);
        await DangXuatAsync(nguoiDung.Id, cancellationToken);
    }

    public async Task<NguoiDungHienTaiDto> LayThongTinToiAsync(Guid nguoiDungId, CancellationToken cancellationToken = default)
    {
        var nguoiDung = await _db.NguoiDungs
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == nguoiDungId, cancellationToken)
            ?? throw new LoiUngDungException("KHONG_TIM_THAY", "Không tìm thấy thông tin người dùng.", 404);

        int? soDuVi = null;
        if (nguoiDung is NguoiDungThamGia)
        {
            soDuVi = await _db.TaiKhoanVis
                .AsNoTracking()
                .Where(v => v.NguoiDungThamGiaId == nguoiDung.Id)
                .Select(v => (int?)v.SoDu)
                .FirstOrDefaultAsync(cancellationToken) ?? 0;
        }

        return AnhXaNguoiDungDto(nguoiDung, soDuVi);
    }

    public async Task<NguoiDungHienTaiDto> CapNhatHoSoToiAsync(
        Guid nguoiDungId,
        CapNhatHoSoNguoiDungDto yeuCau,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(yeuCau.HoTen) || yeuCau.HoTen.Trim().Length < 2)
        {
            throw new LoiUngDungException("DU_LIEU_KHONG_HOP_LE", "Họ tên phải có ít nhất 2 ký tự.", 400);
        }

        _kiemDuyet.BatBuocNoiDungNguoiDungHopLe([("hoTen", yeuCau.HoTen, true)]);

        var nguoiDung = await _db.NguoiDungs
            .FirstOrDefaultAsync(x => x.Id == nguoiDungId, cancellationToken)
            ?? throw new LoiUngDungException("KHONG_TIM_THAY", "Không tìm thấy người dùng.", 404);

        nguoiDung.CapNhatHoSo(yeuCau.HoTen, yeuCau.SoDienThoai, yeuCau.KhuVuc);
        await _db.SaveChangesAsync(cancellationToken);

        return await LayThongTinToiAsync(nguoiDungId, cancellationToken);
    }

    public async Task<NguoiDungHienTaiDto> CapNhatAnhDaiDienAsync(
        Guid nguoiDungId,
        string anhDaiDienUrl,
        CancellationToken cancellationToken = default)
    {
        var nguoiDung = await _db.NguoiDungs
            .FirstOrDefaultAsync(x => x.Id == nguoiDungId, cancellationToken)
            ?? throw new LoiUngDungException("KHONG_TIM_THAY", "Không tìm thấy người dùng.", 404);

        nguoiDung.AnhDaiDienUrl = anhDaiDienUrl;
        await _db.SaveChangesAsync(cancellationToken);

        return await LayThongTinToiAsync(nguoiDungId, cancellationToken);
    }

    public async Task DoiMatKhauAsync(
        Guid nguoiDungId,
        DoiMatKhauYeuCauDto yeuCau,
        CancellationToken cancellationToken = default)
    {
        KiemTraDoManhMatKhau(yeuCau.MatKhauMoi);

        var nguoiDung = await _db.NguoiDungs
            .FirstOrDefaultAsync(x => x.Id == nguoiDungId, cancellationToken)
            ?? throw new LoiUngDungException("KHONG_TIM_THAY", "Không tìm thấy người dùng.", 404);

        if (!XacMinhMatKhau(yeuCau.MatKhauCu, nguoiDung.MatKhauHash))
        {
            throw new LoiUngDungException("SAI_THONG_TIN_DANG_NHAP", "Mật khẩu hiện tại không chính xác.", 401);
        }

        nguoiDung.DoiMatKhau(BamMatKhau(yeuCau.MatKhauMoi));
        await _db.SaveChangesAsync(cancellationToken);
        await DangXuatAsync(nguoiDungId, cancellationToken);
    }

    public async Task VoHieuHoaTaiKhoanAsync(Guid nguoiDungId, CancellationToken cancellationToken = default)
    {
        var nguoiDung = await _db.NguoiDungs
            .FirstOrDefaultAsync(x => x.Id == nguoiDungId, cancellationToken)
            ?? throw new LoiUngDungException("KHONG_TIM_THAY", "Không tìm thấy người dùng.", 404);

        var coDonDangMo = await _db.DonDatLichs
            .Include(d => d.GiaSuMonHoc)
            .AnyAsync(
                d => (d.HocSinhId == nguoiDungId || (d.GiaSuMonHoc != null && d.GiaSuMonHoc.GiaSuId == nguoiDungId)) &&
                     (d.TrangThai == TrangThaiDonDatLich.CHO_XAC_NHAN ||
                      d.TrangThai == TrangThaiDonDatLich.DA_XAC_NHAN ||
                      d.TrangThai == TrangThaiDonDatLich.TRANH_CHAP),
                cancellationToken);

        if (coDonDangMo)
        {
            throw new LoiUngDungException(
                "CHUYEN_TRANG_THAI_SAI",
                "Không thể vô hiệu hóa tài khoản khi vẫn còn đơn đặt lịch đang mở hoặc tranh chấp.",
                409);
        }

        nguoiDung.VoHieuHoaTaiKhoan();
        await _db.SaveChangesAsync(cancellationToken);
        await DangXuatAsync(nguoiDungId, cancellationToken);
    }

    public Task<bool> TaiKhoanDangHoatDongAsync(Guid nguoiDungId, CancellationToken cancellationToken = default) =>
        _db.NguoiDungs
            .AsNoTracking()
            .AnyAsync(x => x.Id == nguoiDungId && x.TrangThai == TrangThaiNguoiDung.HOAT_DONG, cancellationToken);

    private KetQuaDangNhapDto TaoKetQuaDangNhap(NguoiDung nguoiDung, int? soDuVi, bool daGuiEmailXacThuc = false)
    {
        var issuer = _config["Jwt:Issuer"] ?? "TutorHub.Api";
        var audience = _config["Jwt:Audience"] ?? "TutorHub.Client";
        var secretKey = _config["Jwt:SecretKey"];
        if (string.IsNullOrWhiteSpace(secretKey) || secretKey.Length < 32)
        {
            var env = _config["ASPNETCORE_ENVIRONMENT"] ?? Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT");
            if (string.Equals(env, "Production", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Thiếu cấu hình bảo mật 'Jwt:SecretKey' (tối thiểu 32 ký tự) trong môi trường Production.");
            }

            secretKey = "TutorHub-Local-Dev-Jwt-Secret-Key-2026-Min32Chars!";
        }
        var accessMinutes = int.TryParse(_config["Jwt:AccessTokenMinutes"], out var m) && m > 0 ? m : 120;
        var hetHanLuc = DateTime.UtcNow.AddMinutes(accessMinutes);

        DonDepBoNhoTamNeuCan();

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, nguoiDung.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.Email, nguoiDung.Email),
            new Claim("hoTen", nguoiDung.HoTen),
            new Claim("vaiTro", nguoiDung.VaiTro.ToString()),
            new Claim(ClaimTypes.Role, nguoiDung.VaiTro.ToString())
        };

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            notBefore: DateTime.UtcNow,
            expires: hetHanLuc,
            signingCredentials: creds);

        var accessToken = new JwtSecurityTokenHandler().WriteToken(token);
        var refreshToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        KhoRefreshToken[BamSha256(refreshToken)] = (nguoiDung.Id, DateTime.UtcNow.AddDays(7), false);

        return new KetQuaDangNhapDto(
            AccessToken: accessToken,
            RefreshToken: refreshToken,
            HetHanLuc: hetHanLuc,
            NguoiDung: AnhXaNguoiDungDto(nguoiDung, soDuVi),
            DaGuiEmailXacThuc: daGuiEmailXacThuc);
    }

    private static NguoiDungHienTaiDto AnhXaNguoiDungDto(NguoiDung nguoiDung, int? soDuVi) =>
        new(
            Id: nguoiDung.Id,
            Email: nguoiDung.Email,
            HoTen: nguoiDung.HoTen,
            VaiTro: nguoiDung.VaiTro,
            SoDienThoai: nguoiDung.SoDienThoai,
            AnhDaiDienUrl: nguoiDung.AnhDaiDienUrl,
            KhuVuc: nguoiDung.KhuVuc,
            TrangThai: nguoiDung.TrangThai,
            DaXacThucEmail: nguoiDung.XacThucEmailLuc.HasValue,
            XacThucEmailLuc: nguoiDung.XacThucEmailLuc,
            SoDuVi: soDuVi,
            TaoLuc: nguoiDung.TaoLuc);

    private static void GhiNhanSaiMatKhau(string emailChuan)
    {
        BoDemSaiMatKhau.AddOrUpdate(
            emailChuan,
            _ => (1, null),
            (_, cu) =>
            {
                var soLanMoi = cu.SoLanSai + 1;
                var khoaDen = soLanMoi >= SoLanSaiMatKhauToiDa
                    ? DateTime.UtcNow.Add(ThoiGianTamKhoa)
                    : (DateTime?)null;
                return (soLanMoi, khoaDen);
            });
    }

    private static string TaoMaOtp6So(Guid nguoiDungId, string email, string loai, TimeSpan thoiHan)
    {
        var maOtp = RandomNumberGenerator.GetInt32(100_000, 1_000_000).ToString();
        var khoa = loai == "XAC_THUC_EMAIL"
            ? $"XAC_THUC_EMAIL:{nguoiDungId:N}"
            : $"DAT_LAI_MAT_KHAU:{email.Trim().ToLowerInvariant()}";

        var now = DateTime.UtcNow;
        KhoOtpTheoKhoa[khoa] = new PhienOtpNoiBo(
            NguoiDungId: nguoiDungId,
            Email: email.Trim().ToLowerInvariant(),
            Loai: loai,
            MaOtpHash: BamSha256($"{khoa}|{maOtp}"),
            HetHanUtc: now.Add(thoiHan),
            TaoLucUtc: now,
            SoLanThuSai: 0);

        return maOtp;
    }

    private static Guid KiemTraVaTieuThuOtp(string khoa, string maOtp, string thongBaoLoi)
    {
        if (!KhoOtpTheoKhoa.TryGetValue(khoa, out var phien) || phien.HetHanUtc <= DateTime.UtcNow)
        {
            KhoOtpTheoKhoa.TryRemove(khoa, out _);
            throw new LoiUngDungException("TOKEN_KHONG_HOP_LE", thongBaoLoi, 400);
        }

        var hashNhap = BamSha256($"{khoa}|{maOtp}");
        if (!CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(hashNhap),
                Encoding.UTF8.GetBytes(phien.MaOtpHash)))
        {
            var lanSaiMoi = phien.SoLanThuSai + 1;
            if (lanSaiMoi >= SoLanSaiOtpToiDa)
            {
                KhoOtpTheoKhoa.TryRemove(khoa, out _);
                throw new LoiUngDungException(
                    "TOKEN_BI_VO_HIEU",
                    "Bạn đã nhập sai mã OTP quá 5 lần. Vui lòng yêu cầu gửi mã mới.",
                    400);
            }

            KhoOtpTheoKhoa[khoa] = phien with { SoLanThuSai = lanSaiMoi };
            throw new LoiUngDungException(
                "TOKEN_KHONG_HOP_LE",
                $"{thongBaoLoi} (Còn {SoLanSaiOtpToiDa - lanSaiMoi} lần thử).",
                400);
        }

        KhoOtpTheoKhoa.TryRemove(khoa, out _);
        return phien.NguoiDungId;
    }

    private static void DonDepBoNhoTamNeuCan()
    {
        var now = DateTime.UtcNow;
        if (KhoRefreshToken.Count > 500)
        {
            foreach (var kv in KhoRefreshToken)
            {
                if (kv.Value.DaThuHoi || kv.Value.HetHanUtc <= now)
                {
                    KhoRefreshToken.TryRemove(kv.Key, out _);
                }
            }
        }

        if (KhoOtpTheoKhoa.Count > 500)
        {
            foreach (var kv in KhoOtpTheoKhoa)
            {
                if (kv.Value.HetHanUtc <= now)
                {
                    KhoOtpTheoKhoa.TryRemove(kv.Key, out _);
                }
            }
        }

        if (BoDemSaiMatKhau.Count > 1000)
        {
            foreach (var kv in BoDemSaiMatKhau)
            {
                if (kv.Value.KhoaDenUtc.HasValue && kv.Value.KhoaDenUtc.Value <= now)
                {
                    BoDemSaiMatKhau.TryRemove(kv.Key, out _);
                }
            }
        }

        if (KhoCooldownGuiEmail.Count > 1000)
        {
            var mocCu = now.AddSeconds(-CooldownGuiEmailGiay);
            foreach (var kv in KhoCooldownGuiEmail)
            {
                if (kv.Value <= mocCu)
                {
                    KhoCooldownGuiEmail.TryRemove(kv.Key, out _);
                }
            }
        }
    }

    private static void KiemTraCooldownGuiEmail(string khoa)
    {
        if (KhoCooldownGuiEmail.TryGetValue(khoa, out var lanCuoi))
        {
            var conLai = CooldownGuiEmailGiay - (int)Math.Floor((DateTime.UtcNow - lanCuoi).TotalSeconds);
            if (conLai > 0)
            {
                throw new LoiUngDungException(
                    "GUI_QUA_NHANH",
                    $"Vui lòng chờ {conLai} giây trước khi yêu cầu gửi lại mã OTP.",
                    429);
            }
        }
    }

    private static string CheEmail(string email)
    {
        var parts = email.Split('@');
        if (parts.Length != 2) return email;
        var ten = parts[0];
        var hienthi = ten.Length <= 2 ? ten[..1] + "***" : ten[..2] + "***";
        return $"{hienthi}@{parts[1]}";
    }

    private static string BamSha256(string input)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}
