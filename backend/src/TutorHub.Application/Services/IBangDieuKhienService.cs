using TutorHub.Application.DTOs;
using TutorHub.Domain.Enums;

namespace TutorHub.Application.Services;

/// <summary>
/// Dịch vụ Bảng điều khiển riêng theo từng vai trò (Học sinh, Gia sư, Quản trị viên)
/// và các thao tác vận hành cốt lõi của Quản trị viên.
/// </summary>
public interface IBangDieuKhienService
{
    Task<TongQuanHocSinhDto> LayTongQuanHocSinhAsync(Guid hocSinhId, CancellationToken cancellationToken = default);
    Task<TongQuanGiaSuDto> LayTongQuanGiaSuAsync(Guid giaSuId, CancellationToken cancellationToken = default);

    Task<TongQuanQuanTriDto> LayTongQuanQuanTriAsync(CancellationToken cancellationToken = default);
    Task<ThongKeChiTietQuanTriDto> LayThongKeChiTietQuanTriAsync(
        string? phamVi = "30_ngay",
        CancellationToken cancellationToken = default);
    Task<KetQuaPhanTrangDto<GiaSuQuanTriDto>> LayDsGiaSuQuanTriAsync(
        TrangThaiHoSoGiaSu? trangThai = null,
        string? tuKhoa = null,
        int trang = 1,
        int kichThuocTrang = 12,
        CancellationToken cancellationToken = default);
    Task<GiaSuQuanTriDto> DuyetHoSoGiaSuAsync(
        Guid quanTriId,
        Guid giaSuId,
        DuyetHoSoGiaSuYeuCauDto yeuCau,
        CancellationToken cancellationToken = default);
    Task<GiayToQuanTriDto> DuyetGiayToGiaSuAsync(
        Guid quanTriId,
        Guid giayToId,
        DuyetGiayToYeuCauDto yeuCau,
        CancellationToken cancellationToken = default);

    Task<KetQuaPhanTrangDto<NguoiDungQuanTriDto>> LayDsNguoiDungQuanTriAsync(
        VaiTro? vaiTro = null,
        string? tuKhoa = null,
        int trang = 1,
        int kichThuocTrang = 15,
        CancellationToken cancellationToken = default);
    Task<NguoiDungQuanTriDto> KhoaTaiKhoanAsync(
        Guid quanTriId,
        Guid nguoiDungId,
        CancellationToken cancellationToken = default);
    Task<NguoiDungQuanTriDto> MoKhoaTaiKhoanAsync(
        Guid quanTriId,
        Guid nguoiDungId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<MonHocQuanTriDto>> LayDsMonHocQuanTriAsync(CancellationToken cancellationToken = default);
    Task<MonHocQuanTriDto> TaoMonHocAsync(Guid quanTriId, TaoMonHocYeuCauDto yeuCau, CancellationToken cancellationToken = default);
    Task<MonHocQuanTriDto> CapNhatMonHocAsync(
        Guid quanTriId,
        Guid monHocId,
        CapNhatMonHocYeuCauDto yeuCau,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<MaGiamGiaQuanTriDto>> LayDsMaGiamGiaQuanTriAsync(CancellationToken cancellationToken = default);
    Task<MaGiamGiaQuanTriDto> TaoMaGiamGiaAsync(
        Guid quanTriId,
        TaoMaGiamGiaYeuCauDto yeuCau,
        CancellationToken cancellationToken = default);
    Task<MaGiamGiaQuanTriDto> CapNhatMaGiamGiaAsync(
        Guid quanTriId,
        Guid maGiamGiaId,
        CapNhatMaGiamGiaYeuCauDto yeuCau,
        CancellationToken cancellationToken = default);
}
