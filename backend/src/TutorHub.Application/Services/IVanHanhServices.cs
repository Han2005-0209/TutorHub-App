using TutorHub.Application.DTOs;

namespace TutorHub.Application.Services;

/// <summary>Quản lý tài khoản quản trị viên, nhật ký kiểm toán và tham số hệ thống.</summary>
public interface IVanHanhService
{
    Task<IReadOnlyList<QuanTriVienDto>> LayDsQuanTriVienAsync(Guid quanTriId, CancellationToken cancellationToken = default);

    Task<QuanTriVienDto> TaoQuanTriVienAsync(
        Guid quanTriId, TaoQuanTriVienYeuCauDto yeuCau, string? diaChiIp, CancellationToken cancellationToken = default);

    Task<QuanTriVienDto> DoiTrangThaiQuanTriVienAsync(
        Guid quanTriId, Guid taiKhoanId, DoiTrangThaiQuanTriVienYeuCauDto yeuCau, string? diaChiIp, CancellationToken cancellationToken = default);

    Task<KetQuaPhanTrangDto<NhatKyKiemToanDto>> LayNhatKyAsync(
        string? hanhDong, string? tuKhoa, DateOnly? tuNgay, DateOnly? denNgay, int trang, int kichThuocTrang, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<string>> LayDsHanhDongNhatKyAsync(CancellationToken cancellationToken = default);

    ThamSoCongKhaiDto LayThamSoCongKhai();

    Task<IReadOnlyList<ThamSoHeThongDto>> LayDsThamSoAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ThamSoHeThongDto>> CapNhatThamSoAsync(
        Guid quanTriId, CapNhatThamSoYeuCauDto yeuCau, string? diaChiIp, CancellationToken cancellationToken = default);

    /// <summary>Đọc tham số đã lưu trong CSDL vào bộ nhớ. Gọi khi khởi động và mỗi lượt tác vụ nền.</summary>
    Task NapThamSoAsync(CancellationToken cancellationToken = default);
}

/// <summary>Trợ lý trả lời theo luật: tìm gia sư từ câu hỏi tự nhiên và giải thích cách dùng TutorHub.</summary>
public interface ITroLyService
{
    Task<TraLoiTroLyDto> TraLoiAsync(HoiTroLyYeuCauDto yeuCau, CancellationToken cancellationToken = default);
}
