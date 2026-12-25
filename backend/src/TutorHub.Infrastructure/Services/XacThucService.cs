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

/// <summary>Đăng ký, đăng nhập, phiên làm việc, mã OTP và hồ sơ cá nhân.</summary>
public sealed class XacThucService : IXacThucService
{
    private const int SoLanSaiMatKhauToiDa = 5;
    private const int SoLanSaiOtpToiDa = 5;
    private const int PhutHetHanOtp = 15;
    private const int PhutHetHanPhieuDatLai = 10;
    private const string TienToPhieuDatLai = "PHIEU_DAT_LAI:";
    private const int SoNgayGiuPhien = 7;
    private const int CooldownGuiEmailGiay = 60;
    private static readonly TimeSpan ThoiGianTamKhoa = TimeSpan.FromMinutes(15);

    private static readonly ConcurrentDictionary<string, (int SoLanSai, DateTime? KhoaDenUtc)> BoDemSaiMatKhau = new(StringComparer.OrdinalIgnoreCase);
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

    /// <summary>Băm mật khẩu bằng PBKDF2 với muối riêng, lặp 100.000 vòng để việc dò mật khẩu rất chậm.</summary>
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

    /// <summary>So mật khẩu với bản băm theo thời gian cố định, tránh lộ thông tin qua thời gian trả lời.</summary>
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

    /// <summary>Mật khẩu dài 8 đến 72 ký tự, có cả chữ và số.</summary>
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

    /// <summary>
    /// Tạo tài khoản cùng ví rồi gửi mã xác thực. Gửi thư lỗi thì tài khoản vẫn được tạo, người dùng xin mã sau.
    /// </summary>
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

        // Quản trị viên cần gọi được cho gia sư khi duyệt hồ sơ; học sinh có thể bổ sung số sau
        var soDienThoai = SoDienThoaiVietNam.ChuanHoa(yeuCau.SoDienThoai, batBuoc: yeuCau.VaiTro == VaiTro.GIA_SU);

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
                SoDienThoai = soDienThoai,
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
            var maOtp = await TaoMaOtp6SoAsync(nguoiDungMoi.Id, nguoiDungMoi.Email, "XAC_THUC_EMAIL", TimeSpan.FromMinutes(PhutHetHanOtp), cancellationToken);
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

        return await TaoKetQuaDangNhapAsync(nguoiDungMoi, vi.SoDu, daGuiEmailXacThuc, cancellationToken);
    }

    /// <summary>
    /// Đăng nhập. Sai 5 lần liên tiếp thì tạm khóa email 15 phút; thông báo không cho biết sai email hay sai mật
    /// khẩu.
    /// </summary>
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

        return await TaoKetQuaDangNhapAsync(nguoiDung, soDuVi, cancellationToken: cancellationToken);
    }

    /// <summary>Đổi mã làm mới lấy phiên mới. Mỗi mã chỉ dùng một lần để mã bị lộ không dùng lại được.</summary>
    public async Task<KetQuaDangNhapDto> LamMoiTokenAsync(LamMoiTokenYeuCauDto yeuCau, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(yeuCau.RefreshToken))
        {
            throw new LoiUngDungException("TOKEN_KHONG_HOP_LE", "Refresh token không hợp lệ.", 401);
        }

        var hash = BamSha256(yeuCau.RefreshToken);
        var bayGio = DateTime.UtcNow;
        var phien = await _db.PhienDangNhaps
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.TokenHash == hash && x.HetHanLuc > bayGio, cancellationToken);

        // Xóa nguyên tử: nếu nhiều yêu cầu cùng dùng một token thì chỉ một yêu cầu xóa được dòng này
        if (phien is null ||
            await _db.PhienDangNhaps.Where(x => x.TokenHash == hash).ExecuteDeleteAsync(cancellationToken) == 0)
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

        return await TaoKetQuaDangNhapAsync(nguoiDung, soDuVi, cancellationToken: cancellationToken);
    }

    public Task DangXuatAsync(Guid nguoiDungId, CancellationToken cancellationToken = default) =>
        _db.PhienDangNhaps
            .Where(x => x.NguoiDungId == nguoiDungId)
            .ExecuteDeleteAsync(cancellationToken);

    /// <summary>Kiểm tra mã 6 chữ số và ghi nhận email đã xác thực.</summary>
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
        var mucUserId = await KiemTraVaTieuThuOtpAsync(khoa, ma, "Mã xác thực email không chính xác hoặc đã hết hạn.", cancellationToken);

        var nguoiDung = await _db.NguoiDungs
            .FirstOrDefaultAsync(x => x.Id == mucUserId, cancellationToken)
            ?? throw new LoiUngDungException("KHONG_TIM_THAY", "Không tìm thấy người dùng.", 404);

        nguoiDung.XacThucEmailLuc ??= DateTime.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);

        return await LayThongTinToiAsync(nguoiDung.Id, cancellationToken);
    }

    /// <summary>Gửi lại mã xác thực, hai lần cách nhau ít nhất 60 giây.</summary>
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

        var maOtp = await TaoMaOtp6SoAsync(nguoiDung.Id, nguoiDung.Email, "XAC_THUC_EMAIL", TimeSpan.FromMinutes(PhutHetHanOtp), cancellationToken);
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

    /// <summary>Bước 1 của quên mật khẩu: gửi mã về email đã đăng ký.</summary>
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
                "Hệ thống chưa bật gửi email. Vui lòng liên hệ quản trị viên.",
                503);
        }

        // Trang đăng ký vốn đã cho biết email nào đã dùng, nên ở đây báo rõ để người dùng không phải chờ một mã không bao giờ tới.
        var emailChuan = email.Trim().ToLowerInvariant();
        var nguoiDung = await _db.NguoiDungs
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Email == emailChuan && x.TrangThai != TrangThaiNguoiDung.DA_XOA, cancellationToken)
            ?? throw new LoiUngDungException(
                "KHONG_TIM_THAY_TAI_KHOAN",
                "Không tìm thấy tài khoản nào dùng email này. Hãy kiểm tra lại email hoặc đăng ký tài khoản mới.",
                404);

        if (nguoiDung.TrangThai == TrangThaiNguoiDung.BI_KHOA)
        {
            throw new LoiUngDungException("TAI_KHOAN_BI_KHOA", "Tài khoản này đang bị khóa bởi quản trị viên nên không thể đặt lại mật khẩu.", 403);
        }

        KiemTraCooldownGuiEmail($"DAT_LAI_MAT_KHAU:{emailChuan}");

        var maOtp = await TaoMaOtp6SoAsync(nguoiDung.Id, emailChuan, "DAT_LAI_MAT_KHAU", TimeSpan.FromMinutes(PhutHetHanOtp), cancellationToken);
        await _emailService.GuiEmailDatLaiMatKhauAsync(
            nguoiDung.Email,
            nguoiDung.HoTen,
            maOtp,
            PhutHetHanOtp,
            cancellationToken);
        KhoCooldownGuiEmail[$"DAT_LAI_MAT_KHAU:{emailChuan}"] = DateTime.UtcNow;

        return new KetQuaGuiEmailOtpDto(
            DaGui: true,
            DaGuiEmailThat: true,
            ThongBao: $"Đã gửi mã 6 chữ số tới {CheEmail(nguoiDung.Email)}. Mã có hiệu lực {PhutHetHanOtp} phút.",
            ThoiGianHetHanPhut: PhutHetHanOtp,
            CooldownGiay: CooldownGuiEmailGiay);
    }

    /// <summary>Bước 2: mã đúng thì cấp phiếu dùng một lần, có hạn 10 phút.</summary>
    public async Task<PhieuDatLaiMatKhauDto> KiemTraMaDatLaiAsync(KiemTraMaDatLaiYeuCauDto yeuCau, CancellationToken cancellationToken = default)
    {
        var email = (yeuCau.Email ?? string.Empty).Trim().ToLowerInvariant();
        var ma = (yeuCau.Ma ?? string.Empty).Trim();
        if (!email.Contains('@') || ma.Length == 0)
        {
            throw new LoiUngDungException("DU_LIEU_KHONG_HOP_LE", "Vui lòng nhập mã 6 chữ số trong email.", 400);
        }

        var nguoiDungId = await KiemTraVaTieuThuOtpAsync(
            $"DAT_LAI_MAT_KHAU:{email}", ma, "Mã không đúng hoặc đã hết hạn.", cancellationToken);

        // Mã đã dùng xong; từ đây chỉ phiếu này mới đặt được mật khẩu mới. CSDL chỉ giữ bản băm của phiếu.
        var phieu = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var phieuBam = BamSha256(phieu);
        _db.MaOtps.Add(new MaOtp
        {
            Khoa = TienToPhieuDatLai + phieuBam,
            NguoiDungId = nguoiDungId,
            MaHash = phieuBam,
            HetHanLuc = DateTime.UtcNow.AddMinutes(PhutHetHanPhieuDatLai)
        });
        await _db.SaveChangesAsync(cancellationToken);

        return new PhieuDatLaiMatKhauDto(phieu, PhutHetHanPhieuDatLai);
    }

    /// <summary>Bước 3: đổi mật khẩu bằng phiếu rồi thu hồi mọi phiên cũ.</summary>
    public async Task DatLaiMatKhauAsync(DatLaiMatKhauYeuCauDto yeuCau, CancellationToken cancellationToken = default)
    {
        KiemTraDoManhMatKhau(yeuCau.MatKhauMoi);

        var khoa = TienToPhieuDatLai + BamSha256((yeuCau.Token ?? string.Empty).Trim());
        var bayGio = DateTime.UtcNow;
        var nguoiDungId = await _db.MaOtps
            .Where(x => x.Khoa == khoa && x.HetHanLuc > bayGio)
            .Select(x => (Guid?)x.NguoiDungId)
            .FirstOrDefaultAsync(cancellationToken);

        // Phiếu chỉ dùng được một lần, kể cả khi hai yêu cầu đến cùng lúc
        if (nguoiDungId is null
            || await _db.MaOtps.Where(x => x.Khoa == khoa).ExecuteDeleteAsync(cancellationToken) == 0)
        {
            throw new LoiUngDungException("PHIEN_DAT_LAI_HET_HAN", "Phiên đặt lại mật khẩu đã hết hạn. Vui lòng lấy mã mới.", 400);
        }

        var nguoiDung = await _db.NguoiDungs
            .FirstOrDefaultAsync(x => x.Id == nguoiDungId && x.TrangThai == TrangThaiNguoiDung.HOAT_DONG, cancellationToken)
            ?? throw new LoiUngDungException("KHONG_TIM_THAY", "Tài khoản này hiện không thể đặt lại mật khẩu.", 404);

        nguoiDung.DoiMatKhau(BamMatKhau(yeuCau.MatKhauMoi));
        await _db.SaveChangesAsync(cancellationToken);
        await _db.MaOtps
            .Where(x => x.NguoiDungId == nguoiDung.Id && x.Khoa.StartsWith(TienToPhieuDatLai))
            .ExecuteDeleteAsync(cancellationToken);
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

        var soDienThoai = SoDienThoaiVietNam.ChuanHoa(yeuCau.SoDienThoai, batBuoc: nguoiDung is GiaSu);
        nguoiDung.CapNhatHoSo(yeuCau.HoTen, soDienThoai, yeuCau.KhuVuc);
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

    /// <summary>Đổi mật khẩu khi biết mật khẩu cũ, các thiết bị khác phải đăng nhập lại.</summary>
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

    /// <summary>Tự vô hiệu hóa tài khoản; còn đơn đang mở hoặc đang tranh chấp thì không cho.</summary>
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

    /// <summary>Kiểm tra ở mỗi yêu cầu để tài khoản vừa bị khóa mất quyền ngay, không chờ mã hết hạn.</summary>
    public Task<bool> TaiKhoanDangHoatDongAsync(Guid nguoiDungId, CancellationToken cancellationToken = default) =>
        _db.NguoiDungs
            .AsNoTracking()
            .AnyAsync(x => x.Id == nguoiDungId && x.TrangThai == TrangThaiNguoiDung.HOAT_DONG, cancellationToken);

    /// <summary>Tạo mã truy cập 60 phút và mã làm mới 7 ngày; CSDL chỉ lưu bản băm của mã làm mới.</summary>
    private async Task<KetQuaDangNhapDto> TaoKetQuaDangNhapAsync(
        NguoiDung nguoiDung,
        int? soDuVi,
        bool daGuiEmailXacThuc = false,
        CancellationToken cancellationToken = default)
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
        var bayGio = DateTime.UtcNow;
        await _db.PhienDangNhaps.Where(x => x.HetHanLuc <= bayGio).ExecuteDeleteAsync(cancellationToken);
        _db.PhienDangNhaps.Add(new PhienDangNhap
        {
            TokenHash = BamSha256(refreshToken),
            NguoiDungId = nguoiDung.Id,
            HetHanLuc = bayGio.AddDays(SoNgayGiuPhien),
            TaoLuc = bayGio
        });
        await _db.SaveChangesAsync(cancellationToken);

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

    /// <summary>Đếm số lần sai theo email để tạm khóa.</summary>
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

    /// <summary>Tạo mã 6 chữ số, chỉ lưu bản băm. Mã mới thay mã cũ.</summary>
    private async Task<string> TaoMaOtp6SoAsync(
        Guid nguoiDungId,
        string email,
        string loai,
        TimeSpan thoiHan,
        CancellationToken cancellationToken)
    {
        var maOtp = RandomNumberGenerator.GetInt32(100_000, 1_000_000).ToString();
        var khoa = loai == "XAC_THUC_EMAIL"
            ? $"XAC_THUC_EMAIL:{nguoiDungId:N}"
            : $"DAT_LAI_MAT_KHAU:{email.Trim().ToLowerInvariant()}";
        var maHash = BamSha256($"{khoa}|{maOtp}");
        var bayGio = DateTime.UtcNow;
        var hetHanLuc = bayGio.Add(thoiHan);

        await _db.MaOtps.Where(x => x.HetHanLuc <= bayGio).ExecuteDeleteAsync(cancellationToken);
        if (await GhiDeAsync() == 0)
        {
            var otpMoi = new MaOtp { Khoa = khoa, NguoiDungId = nguoiDungId, MaHash = maHash, HetHanLuc = hetHanLuc };
            _db.MaOtps.Add(otpMoi);
            try
            {
                await _db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
            {
                // Một yêu cầu song song vừa tạo mã cho cùng khóa: mã mới nhất thắng
                await GhiDeAsync();
            }
            finally
            {
                _db.Entry(otpMoi).State = EntityState.Detached;
            }
        }

        return maOtp;

        Task<int> GhiDeAsync() => _db.MaOtps
            .Where(x => x.Khoa == khoa)
            .ExecuteUpdateAsync(
                x => x.SetProperty(o => o.NguoiDungId, nguoiDungId)
                    .SetProperty(o => o.MaHash, maHash)
                    .SetProperty(o => o.HetHanLuc, hetHanLuc)
                    .SetProperty(o => o.SoLanThu, 0),
                cancellationToken);
    }

    /// <summary>Đối chiếu mã; đúng thì xóa để không dùng lại, sai đủ 5 lần thì hủy mã.</summary>
    private async Task<Guid> KiemTraVaTieuThuOtpAsync(
        string khoa,
        string maOtp,
        string thongBaoLoi,
        CancellationToken cancellationToken)
    {
        // Giành lượt thử trước khi so mã, nên gửi song song cũng không vượt được giới hạn số lần thử
        var bayGio = DateTime.UtcNow;
        var giuDuocLuot = await _db.MaOtps
            .Where(x => x.Khoa == khoa && x.HetHanLuc > bayGio && x.SoLanThu < SoLanSaiOtpToiDa)
            .ExecuteUpdateAsync(x => x.SetProperty(o => o.SoLanThu, o => o.SoLanThu + 1), cancellationToken);
        var otp = giuDuocLuot == 0
            ? null
            : await _db.MaOtps.AsNoTracking().FirstOrDefaultAsync(x => x.Khoa == khoa, cancellationToken);
        if (otp is null)
        {
            throw new LoiUngDungException("TOKEN_KHONG_HOP_LE", thongBaoLoi, 400);
        }

        var hashNhap = BamSha256($"{khoa}|{maOtp}");
        if (!CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(hashNhap),
                Encoding.UTF8.GetBytes(otp.MaHash)))
        {
            if (otp.SoLanThu >= SoLanSaiOtpToiDa)
            {
                throw new LoiUngDungException(
                    "TOKEN_BI_VO_HIEU",
                    "Bạn đã nhập sai mã OTP quá 5 lần. Vui lòng yêu cầu gửi mã mới.",
                    400);
            }

            throw new LoiUngDungException(
                "TOKEN_KHONG_HOP_LE",
                $"{thongBaoLoi} Còn {SoLanSaiOtpToiDa - otp.SoLanThu} lần thử.",
                400);
        }

        // Mã chỉ dùng được một lần, kể cả khi hai yêu cầu đúng đến cùng lúc
        if (await _db.MaOtps
                .Where(x => x.Khoa == khoa && x.MaHash == hashNhap)
                .ExecuteDeleteAsync(cancellationToken) == 0)
        {
            throw new LoiUngDungException("TOKEN_KHONG_HOP_LE", thongBaoLoi, 400);
        }

        return otp.NguoiDungId;
    }

    private static void DonDepBoNhoTamNeuCan()
    {
        var now = DateTime.UtcNow;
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

    /// <summary>Chặn việc xin mã liên tục.</summary>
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

    /// <summary>Che bớt địa chỉ email khi hiện lại cho người dùng.</summary>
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
