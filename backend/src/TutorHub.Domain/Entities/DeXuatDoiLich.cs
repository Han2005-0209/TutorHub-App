namespace TutorHub.Domain.Entities;

/// <summary>
/// Đề xuất đổi giờ đang chờ bên kia đồng ý. Mỗi đơn chỉ có tối đa một đề xuất;
/// được xử lý xong (đồng ý / từ chối / rút lại / hết hạn) thì xóa dòng, lịch sử nằm ở AuditLog.
/// </summary>
public sealed class DeXuatDoiLich
{
    public Guid DonDatLichId { get; set; }
    public Guid NguoiDeXuatId { get; set; }
    public DateTime BatDauLucMoi { get; set; }
    public DateTime KetThucLucMoi { get; set; }
    public string? LyDo { get; set; }
    public DateTime HetHanLuc { get; set; }
    public DateTime TaoLuc { get; set; } = DateTime.UtcNow;
}
