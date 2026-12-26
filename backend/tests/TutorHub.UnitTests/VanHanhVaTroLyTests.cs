using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Primitives;
using TutorHub.Application.Common;
using TutorHub.Application.DTOs;
using TutorHub.Application.Services;
using TutorHub.Domain.Entities;
using TutorHub.Domain.Enums;
using TutorHub.Infrastructure;
using TutorHub.Infrastructure.Persistence;
using TutorHub.Infrastructure.Services;
using Xunit;

namespace TutorHub.UnitTests;

/// <summary>Hoàn tiền thủ công, hóa đơn, báo cáo đánh giá, quản trị viên, nhật ký, tham số và trợ lý hỏi đáp.</summary>
public sealed class VanHanhVaTroLyTests : IDisposable
{
    private const string MatKhau = "KiemThu#2026a";
    private const int HocPhi = 200_000;

    private readonly ServiceProvider _sp;
    private readonly IServiceScope _scope;
    private readonly AppDbContext _db;
    private readonly Guid _admin = Guid.NewGuid();
    private readonly Guid _hocSinh = Guid.NewGuid();
    private readonly Guid _hocSinhKhac = Guid.NewGuid();
    private readonly Guid _giaSu = Guid.NewGuid();
    private readonly Guid _monDay = Guid.NewGuid();

    public VanHanhVaTroLyTests()
    {
        var may = Environment.GetEnvironmentVariable("TEST_SQL_SERVER") ?? "localhost";
        var config = new CauHinhBoNho(new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["ConnectionStrings:DefaultConnection"] =
                $"Server={may};Database=TutorHub_VanHanh_{Guid.NewGuid():N};Trusted_Connection=True;TrustServerCertificate=True;",
            ["Jobs:Enabled"] = "false"
        });
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(config);
        services.AddInfrastructure(config);
        _sp = services.BuildServiceProvider();
        _scope = _sp.CreateScope();
        _db = Lay<AppDbContext>();
        _db.Database.EnsureCreated();

        var hash = XacThucService.BamMatKhau(MatKhau);
        var now = DateTime.UtcNow;
        var mon = new MonHoc { Ten = "Toán học", DangHoatDong = true };
        _db.QuanTriViens.Add(new QuanTriVien { Id = _admin, Email = "admin@test.vn", HoTen = "Admin Gốc", MatKhauHash = hash, XacThucEmailLuc = now });
        _db.HocSinhs.Add(new HocSinh { Id = _hocSinh, Email = "hs@test.vn", HoTen = "Học sinh A", MatKhauHash = hash, XacThucEmailLuc = now, TaiKhoanVi = new TaiKhoanVi() });
        _db.HocSinhs.Add(new HocSinh { Id = _hocSinhKhac, Email = "hs2@test.vn", HoTen = "Học sinh B", MatKhauHash = hash, XacThucEmailLuc = now, TaiKhoanVi = new TaiKhoanVi() });
        _db.GiaSus.Add(new GiaSu
        {
            Id = _giaSu, Email = "gs@test.vn", HoTen = "Gia sư C", MatKhauHash = hash, TieuDe = "Gia sư Toán", HocVan = "Đại học",
            KhuVuc = "Ninh Kiều, Cần Thơ", TrangThaiHoSo = TrangThaiHoSoGiaSu.DA_DUYET, XacThucEmailLuc = now, TaiKhoanVi = new TaiKhoanVi()
        });
        _db.MonHocs.Add(mon);
        _db.GiaSuMonHocs.Add(new GiaSuMonHoc { Id = _monDay, GiaSuId = _giaSu, MonHocId = mon.Id, GiaMoiGio = HocPhi });
        _db.SaveChanges();
        _db.ChangeTracker.Clear();
    }

    public void Dispose()
    {
        _db.Database.EnsureDeleted();
        _scope.Dispose();
        _sp.Dispose();
    }

    private T Lay<T>() where T : notnull => _scope.ServiceProvider.GetRequiredService<T>();

    private async Task<(Guid DonId, Guid ThanhToanId)> TaoDonDaTraAsync(
        TrangThaiDonDatLich trangThai, double gioBatDau, TrangThaiThanhToan trangThaiTt = TrangThaiThanhToan.DANG_GIU)
    {
        var batDau = DateTime.UtcNow.AddHours(gioBatDau);
        var don = new DonDatLich
        {
            MaDon = $"BK-{Guid.NewGuid():N}"[..16], HocSinhId = _hocSinh, GiaSuMonHocId = _monDay, HinhThuc = HinhThucBuoiHoc.TRUC_TUYEN,
            BatDauLuc = batDau, KetThucLuc = batDau.AddHours(1), GiaMoiGio = HocPhi, TrangThai = trangThai, HanPhanHoi = batDau
        };
        var tt = new ThanhToan
        {
            DonDatLichId = don.Id, SoTien = HocPhi, PhuongThuc = PhuongThucThanhToan.VI_NOI_BO, TrangThai = trangThaiTt, ThanhToanLuc = DateTime.UtcNow
        };
        _db.AddRange(don, tt);
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
        return (don.Id, tt.Id);
    }

    private Task<int> SoDuAsync(Guid nguoiId) =>
        _db.TaiKhoanVis.AsNoTracking().Where(v => v.NguoiDungThamGiaId == nguoiId).Select(v => v.SoDu).SingleAsync();

    private static async Task CoLoiAsync(string ma, Func<Task> viec) =>
        Assert.Equal(ma, (await Assert.ThrowsAsync<LoiUngDungException>(viec)).MaLoi);

    [Fact]
    public async Task HoanTienThuCong_HoanDu_HuyDonVaKhongHoanLanHai()
    {
        var (donId, ttId) = await TaoDonDaTraAsync(TrangThaiDonDatLich.DA_XAC_NHAN, 24);
        var svc = Lay<IViVaTaiChinhService>();

        await CoLoiAsync("MAT_KHAU_SAI", () => svc.HoanTienThuCongAsync(_admin, ttId, new(HocPhi, "Gia sư báo bận", "sai")));
        await CoLoiAsync("CHUA_THE_HOAN_MOT_PHAN", () => svc.HoanTienThuCongAsync(_admin, ttId, new(50_000, "Gia sư báo bận", MatKhau)));
        await CoLoiAsync("TIEN_HOAN_VUOT_QUA", () => svc.HoanTienThuCongAsync(_admin, ttId, new(HocPhi + 1, "Gia sư báo bận", MatKhau)));
        Assert.Equal(0, await SoDuAsync(_hocSinh));

        _db.ChangeTracker.Clear();
        var kq = await svc.HoanTienThuCongAsync(_admin, ttId, new(HocPhi, "Gia sư báo bận", MatKhau));

        Assert.Equal(TrangThaiThanhToan.DA_HOAN, kq.TrangThai);
        Assert.False(kq.CoTheHoan);
        Assert.Equal(HocPhi, await SoDuAsync(_hocSinh));
        Assert.Equal(0, await SoDuAsync(_giaSu));
        Assert.Equal(TrangThaiDonDatLich.DA_HUY, (await _db.DonDatLichs.AsNoTracking().SingleAsync(d => d.Id == donId)).TrangThai);
        Assert.True(await _db.AuditLogs.AnyAsync(a => a.HanhDong == "HOAN_TIEN_THU_CONG" && a.NguoiDungId == _admin));

        _db.ChangeTracker.Clear();
        await CoLoiAsync("CHUYEN_TRANG_THAI_SAI", () => svc.HoanTienThuCongAsync(_admin, ttId, new(HocPhi, "Hoàn lần hai", MatKhau)));
        Assert.Equal(HocPhi, await SoDuAsync(_hocSinh));
    }

    [Fact]
    public async Task HoanTienThuCong_MotPhanSauBuoiHoc_PhanConLaiGiaiNganChoGiaSu()
    {
        var (donId, ttId) = await TaoDonDaTraAsync(TrangThaiDonDatLich.DA_XAC_NHAN, -3);
        await Lay<IViVaTaiChinhService>().HoanTienThuCongAsync(_admin, ttId, new(50_000, "Lớp bắt đầu trễ", MatKhau));

        // Còn 150.000 ₫, trừ phí 12% là 132.000 ₫
        Assert.Equal(50_000, await SoDuAsync(_hocSinh));
        Assert.Equal(132_000, await SoDuAsync(_giaSu));
        Assert.Equal(TrangThaiDonDatLich.HOAN_THANH, (await _db.DonDatLichs.AsNoTracking().SingleAsync(d => d.Id == donId)).TrangThai);
        Assert.Equal(TrangThaiThanhToan.DA_GIAI_NGAN, (await _db.ThanhToans.AsNoTracking().SingleAsync(t => t.Id == ttId)).TrangThai);
    }

    [Theory]
    [InlineData(TrangThaiDonDatLich.TRANH_CHAP, TrangThaiThanhToan.DANG_GIU, "DANG_KHIEU_NAI")]
    [InlineData(TrangThaiDonDatLich.HOAN_THANH, TrangThaiThanhToan.DA_GIAI_NGAN, "CHUYEN_TRANG_THAI_SAI")]
    public async Task HoanTienThuCong_DonDangKhieuNaiHoacDaGiaiNgan_BiChan(TrangThaiDonDatLich don, TrangThaiThanhToan tt, string ma)
    {
        var (_, ttId) = await TaoDonDaTraAsync(don, -3, tt);
        await CoLoiAsync(ma, () => Lay<IViVaTaiChinhService>().HoanTienThuCongAsync(_admin, ttId, new(HocPhi, "Hoàn thử nghiệm", MatKhau)));
        Assert.Equal(0, await SoDuAsync(_hocSinh));
    }

    [Fact]
    public async Task DanhSachGiaoDich_LocTheoTrangThaiVaTuKhoa()
    {
        await TaoDonDaTraAsync(TrangThaiDonDatLich.DA_XAC_NHAN, 24);
        await TaoDonDaTraAsync(TrangThaiDonDatLich.HOAN_THANH, -50, TrangThaiThanhToan.DA_GIAI_NGAN);
        var svc = Lay<IViVaTaiChinhService>();

        Assert.Equal(2, (await svc.LayDsThanhToanQuanTriAsync()).Tong);
        Assert.True(Assert.Single((await svc.LayDsThanhToanQuanTriAsync(TrangThaiThanhToan.DANG_GIU, "Học sinh A")).DuLieu).CoTheHoan);
        Assert.Equal(0, (await svc.LayDsThanhToanQuanTriAsync(tuKhoa: "không có ai")).Tong);
    }

    [Fact]
    public async Task HoaDon_ChiHaiBenVaQuanTriXemDuoc()
    {
        var (donId, _) = await TaoDonDaTraAsync(TrangThaiDonDatLich.DA_XAC_NHAN, 24);
        var (chuaTra, _) = await TaoDonDaTraAsync(TrangThaiDonDatLich.CHO_XAC_NHAN, 48, TrangThaiThanhToan.CHO_THANH_TOAN);
        var svc = Lay<IViVaTaiChinhService>();

        var hd = await svc.LayHoaDonAsync(_hocSinh, VaiTro.HOC_SINH, donId);
        Assert.Equal((HocPhi, HocPhi, 0), (hd.TienGoc, hd.ThucTra, hd.SoTienDaHoan));
        Assert.Equal("hs@test.vn", hd.EmailHocSinh);
        Assert.Empty((await svc.LayHoaDonAsync(_giaSu, VaiTro.GIA_SU, donId)).EmailHocSinh);
        Assert.Equal(hd.SoHoaDon, (await svc.LayHoaDonAsync(_admin, VaiTro.QUAN_TRI, donId)).SoHoaDon);
        await CoLoiAsync("KHONG_CO_QUYEN", () => svc.LayHoaDonAsync(_hocSinhKhac, VaiTro.HOC_SINH, donId));
        await CoLoiAsync("CHUA_THANH_TOAN", () => svc.LayHoaDonAsync(_hocSinh, VaiTro.HOC_SINH, chuaTra));
    }

    [Fact]
    public async Task BaoCaoDanhGia_GuiMotLan_QuanTriAnHoacBoQuaThiDong()
    {
        var (donId, _) = await TaoDonDaTraAsync(TrangThaiDonDatLich.HOAN_THANH, -50, TrangThaiThanhToan.DA_GIAI_NGAN);
        var dg = new DanhGia { DonDatLichId = donId, Diem = 1, BinhLuan = "Nội dung xúc phạm" };
        _db.DanhGias.Add(dg);
        await _db.SaveChangesAsync();
        var svc = Lay<IDanhGiaService>();

        await CoLoiAsync("KHONG_DUOC_TU_THAO_TAC", () => svc.BaoCaoDanhGiaAsync(_hocSinh, dg.Id, new("Tự báo cáo mình")));
        await svc.BaoCaoDanhGiaAsync(_giaSu, dg.Id, new("Lời lẽ xúc phạm"));
        await CoLoiAsync("DA_BAO_CAO", () => svc.BaoCaoDanhGiaAsync(_giaSu, dg.Id, new("Báo cáo lần hai")));
        Assert.True(Assert.Single((await svc.LayDsDanhGiaCuaGiaSuAsync(_giaSu)).DuLieu).DaBaoCao);

        var cho = Assert.Single((await svc.LayDsDanhGiaQuanTriAsync(chiBiBaoCao: true)).DuLieu);
        Assert.Equal("Lời lẽ xúc phạm", Assert.Single(cho.DsBaoCaoCho!).LyDo);

        await svc.BoQuaBaoCaoAsync(_admin, dg.Id);
        Assert.Empty((await svc.LayDsDanhGiaQuanTriAsync(chiBiBaoCao: true)).DuLieu);
        await CoLoiAsync("DA_XU_LY", () => svc.BoQuaBaoCaoAsync(_admin, dg.Id));

        await svc.BaoCaoDanhGiaAsync(_hocSinhKhac, dg.Id, new("Đánh giá sai sự thật"));
        await svc.KiemDuyetDanhGiaAsync(_admin, dg.Id, new(true, "Vi phạm quy định"));
        Assert.False(await _db.BaoCaoDanhGias.AnyAsync(b => b.XuLyLuc == null));
        Assert.True(await _db.ThongBaos.AnyAsync(t => t.NguoiNhanId == _hocSinhKhac));
    }

    [Fact]
    public async Task QuanTriVien_TaoKhoaMoKhoa_KhongTuKhoaDuoc()
    {
        var svc = Lay<IVanHanhService>();
        await CoLoiAsync("MAT_KHAU_SAI", () => svc.TaoQuanTriVienAsync(_admin, new("Admin Hai", "admin2@test.vn", MatKhau, "sai"), null));
        await CoLoiAsync("EMAIL_DA_TON_TAI", () => svc.TaoQuanTriVienAsync(_admin, new("Admin Hai", "HS@test.vn", MatKhau, MatKhau), null));
        await CoLoiAsync("DU_LIEU_KHONG_HOP_LE", () => svc.TaoQuanTriVienAsync(_admin, new("Admin Hai", "khong-phai-email", MatKhau, MatKhau), null));

        var moi = await svc.TaoQuanTriVienAsync(_admin, new("Admin Hai", "Admin2@test.vn", MatKhau, MatKhau), "127.0.0.1");
        Assert.Equal("admin2@test.vn", moi.Email);
        await CoLoiAsync("KHONG_DUOC_TU_THAO_TAC", () => svc.DoiTrangThaiQuanTriVienAsync(_admin, _admin, new(true, MatKhau), null));

        Assert.Equal(TrangThaiNguoiDung.BI_KHOA, (await svc.DoiTrangThaiQuanTriVienAsync(_admin, moi.Id, new(true, MatKhau), null)).TrangThai);
        await CoLoiAsync("KHONG_CO_QUYEN", () => svc.DoiTrangThaiQuanTriVienAsync(moi.Id, _admin, new(true, MatKhau), null));
        Assert.Equal(TrangThaiNguoiDung.HOAT_DONG, (await svc.DoiTrangThaiQuanTriVienAsync(_admin, moi.Id, new(false, MatKhau), null)).TrangThai);
        Assert.Equal(2, (await svc.LayDsQuanTriVienAsync(_admin)).Count);

        var nhatKy = await svc.LayNhatKyAsync("TAO_QUAN_TRI_VIEN", "Admin Gốc", null, null, 1, 20);
        var dong = Assert.Single(nhatKy.DuLieu);
        Assert.Equal("127.0.0.1", dong.DiaChiIp);
        Assert.DoesNotContain(MatKhau, dong.GiaTriMoiJson!);
        Assert.Contains("MO_KHOA_QUAN_TRI_VIEN", await svc.LayDsHanhDongNhatKyAsync());
        Assert.Equal(0, (await svc.LayNhatKyAsync(null, null, null, new DateOnly(2020, 1, 1), 1, 20)).Tong);
    }

    [Fact]
    public async Task ThamSo_CapNhatCoHieuLucNgayVaGiuSauKhiKhoiDongLai()
    {
        var svc = Lay<IVanHanhService>();
        await CoLoiAsync("DU_LIEU_KHONG_HOP_LE", () => svc.CapNhatThamSoAsync(_admin, new(new Dictionary<string, decimal> { ["PHI_NEN_TANG"] = 51 }, MatKhau), null));
        await CoLoiAsync("DU_LIEU_KHONG_HOP_LE", () => svc.CapNhatThamSoAsync(_admin, new(new Dictionary<string, decimal> { ["GIO_GIAI_NGAN"] = 1.5m }, MatKhau), null));
        await CoLoiAsync("KHONG_CO_THAY_DOI", () => svc.CapNhatThamSoAsync(_admin, new(new Dictionary<string, decimal> { ["PHI_NEN_TANG"] = 12 }, MatKhau), null));

        await svc.CapNhatThamSoAsync(_admin, new(new Dictionary<string, decimal> { ["PHI_NEN_TANG"] = 10, ["RUT_TIEN_TOI_THIEU"] = 50_000 }, MatKhau), null);
        var (donId, _) = await TaoDonDaTraAsync(TrangThaiDonDatLich.DA_XAC_NHAN, -3);
        await Lay<IViVaTaiChinhService>().XacNhanHoanThanhSomAsync(_hocSinh, donId);
        Assert.Equal(180_000, await SoDuAsync(_giaSu));

        // Giả lập khởi động lại: bộ nhớ về mặc định rồi đọc lại từ CSDL
        var policy = Lay<BookingPolicyOptions>();
        (policy.DefaultPlatformFeePercent, policy.SoTienRutToiThieu) = (12, 100_000);
        await svc.NapThamSoAsync();
        Assert.Equal((10m, 50_000), (svc.LayThamSoCongKhai().PhanTramPhiNenTang, svc.LayThamSoCongKhai().SoTienRutToiThieu));
    }

    [Fact]
    public async Task TroLy_TimGiaSuNhoTieuChiTruocVaTraLoiTheoThamSo()
    {
        var svc = Lay<ITroLyService>();
        var lan1 = await svc.TraLoiAsync(new("Mình cần tìm gia sư toán ở Cần Thơ cho lớp 12"));
        Assert.Equal("Gia sư C", Assert.Single(lan1.DsGiaSu).HoTen);
        Assert.Equal(("Toán học", "Cần Thơ", (int?)null), (lan1.TieuChi!.TenMonHoc, lan1.TieuChi.KhuVuc, lan1.TieuChi.GiaToiDa));

        var lan2 = await svc.TraLoiAsync(new("dưới 150k thôi", lan1.TieuChi));
        Assert.Contains("Nếu bỏ điều kiện mức giá", lan2.TraLoi);
        Assert.Single(lan2.DsGiaSu);

        Lay<BookingPolicyOptions>().DefaultPlatformFeePercent = 10;
        Assert.Contains("10% học phí", (await svc.TraLoiAsync(new("Phí nền tảng là bao nhiêu?"))).TraLoi);
        Assert.Contains("hoàn 100%", (await svc.TraLoiAsync(new("Hủy buổi học có được hoàn tiền không?"))).TraLoi);
        Assert.Contains("chưa hiểu", (await svc.TraLoiAsync(new("Thời tiết hôm nay ra sao"))).TraLoi);
        await CoLoiAsync("DU_LIEU_KHONG_HOP_LE", () => svc.TraLoiAsync(new("  ")));
    }

    private sealed class CauHinhBoNho(IReadOnlyDictionary<string, string?> data, string prefix = "") : IConfigurationSection
    {
        public string? this[string key]
        {
            get => data.TryGetValue(string.IsNullOrEmpty(prefix) ? key : $"{prefix}:{key}", out var v) ? v : null;
            set => throw new NotSupportedException();
        }
        public string Key => prefix.Contains(':') ? prefix[(prefix.LastIndexOf(':') + 1)..] : prefix;
        public string Path => prefix;
        public string? Value
        {
            get => data.TryGetValue(prefix, out var v) ? v : null;
            set => throw new NotSupportedException();
        }
        public IEnumerable<IConfigurationSection> GetChildren() => [];
        public IChangeToken GetReloadToken() => NullChangeToken.Instance;
        public IConfigurationSection GetSection(string key) => new CauHinhBoNho(data, string.IsNullOrEmpty(prefix) ? key : $"{prefix}:{key}");
        private sealed class NullChangeToken : IChangeToken
        {
            public static readonly NullChangeToken Instance = new();
            public bool HasChanged => false;
            public bool ActiveChangeCallbacks => false;
            public IDisposable RegisterChangeCallback(Action<object?> callback, object? state) => EmptyDisposable.Instance;
            private sealed class EmptyDisposable : IDisposable { public static readonly EmptyDisposable Instance = new(); public void Dispose() { } }
        }
    }
}
