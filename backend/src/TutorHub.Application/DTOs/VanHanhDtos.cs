using TutorHub.Domain.Enums;

namespace TutorHub.Application.DTOs;

// Hóa đơn buổi học
public sealed record HoaDonDto(
    string SoHoaDon,
    Guid DonDatLichId,
    string MaDon,
    DateTime ThanhToanLuc,
    string TenHocSinh,
    string EmailHocSinh,
    string TenGiaSu,
    string TenMonHoc,
    HinhThucBuoiHoc HinhThuc,
    DateTime BatDauLuc,
    DateTime KetThucLuc,
    int GiaMoiGio,
    int TienGoc,
    int TienGiam,
    int SoTienDaTra,
    int SoTienDaHoan,
    int ThucTra,
    PhuongThucThanhToan PhuongThuc,
    TrangThaiThanhToan TrangThaiThanhToan);

// Giao dịch thanh toán và hoàn tiền thủ công
public sealed record ThanhToanQuanTriDto(
    Guid Id,
    Guid DonDatLichId,
    string MaDon,
    TrangThaiDonDatLich TrangThaiDon,
    string TenHocSinh,
    string EmailHocSinh,
    string TenGiaSu,
    string TenMonHoc,
    DateTime BatDauLuc,
    DateTime KetThucLuc,
    int SoTien,
    int TienDaHoan,
    PhuongThucThanhToan PhuongThuc,
    TrangThaiThanhToan TrangThai,
    DateTime? ThanhToanLuc,
    DateTime? GiaiNganLuc,
    bool CoTheHoan,
    bool CoTheHoanMotPhan);

public sealed record HoanTienThuCongYeuCauDto(int SoTienHoan, string LyDo, string MatKhauXacNhan);

// Tài khoản quản trị viên
public sealed record QuanTriVienDto(
    Guid Id,
    string HoTen,
    string Email,
    TrangThaiNguoiDung TrangThai,
    DateTime TaoLuc,
    bool LaToi);

public sealed record TaoQuanTriVienYeuCauDto(string HoTen, string Email, string MatKhau, string MatKhauXacNhan);

public sealed record DoiTrangThaiQuanTriVienYeuCauDto(bool Khoa, string MatKhauXacNhan);

// Nhật ký kiểm toán
public sealed record NhatKyKiemToanDto(
    Guid Id,
    string? TenNguoiThucHien,
    string? EmailNguoiThucHien,
    string HanhDong,
    string DoiTuong,
    string? GiaTriCuJson,
    string? GiaTriMoiJson,
    string? DiaChiIp,
    DateTime TaoLuc);

// Tham số hệ thống
public sealed record ThamSoCongKhaiDto(
    decimal PhanTramPhiNenTang,
    int SoGioGiaiNganVaKhieuNai,
    int SoTienRutToiThieu,
    int SoLanDoiLichToiDa,
    int SoGioDoiLichToiThieu);

public sealed record ThamSoHeThongDto(
    string Khoa,
    string Ten,
    string MoTa,
    string DonVi,
    decimal GiaTri,
    decimal ToiThieu,
    decimal ToiDa,
    DateTime? CapNhatLuc,
    string? TenNguoiCapNhat);

public sealed record CapNhatThamSoYeuCauDto(IReadOnlyDictionary<string, decimal> DsGiaTri, string MatKhauXacNhan);

// Báo cáo đánh giá vi phạm
public sealed record BaoCaoDanhGiaYeuCauDto(string LyDo);

public sealed record BaoCaoDanhGiaDto(string TenNguoiBaoCao, VaiTro VaiTro, string LyDo, DateTime TaoLuc);

// Trợ lý hỏi đáp
public sealed record TieuChiTimGiaSuDto(
    Guid? MonHocId = null,
    string? TenMonHoc = null,
    HinhThucBuoiHoc? HinhThuc = null,
    string? KhuVuc = null,
    int? GiaToiDa = null);

public sealed record HoiTroLyYeuCauDto(string NoiDung, TieuChiTimGiaSuDto? TieuChiTruoc = null);

public sealed record LienKetTroLyDto(string Nhan, string DuongDan);

public sealed record TraLoiTroLyDto(
    string TraLoi,
    IReadOnlyList<ThongTinGiaSuTomTatDto> DsGiaSu,
    IReadOnlyList<string> CauHoiGoiY,
    IReadOnlyList<LienKetTroLyDto> DsLienKet,
    TieuChiTimGiaSuDto? TieuChi);
