namespace TutorHub.Domain.Entities;

/// <summary>
/// Nhật ký kiểm toán bảo mật (append-only).
/// Ghi mọi thao tác làm thay đổi dữ liệu của quản trị viên, việc đổi ngân hàng (che STK)
/// và các lần nhập sai mật khẩu xác nhận. Không ghi mật khẩu hay khóa bí mật.
/// </summary>
public sealed class AuditLog : ThucTheGoc
{
    public Guid? NguoiDungId { get; set; }
    public string HanhDong { get; set; } = string.Empty;
    public string DoiTuong { get; set; } = string.Empty;
    public string? GiaTriCuJson { get; set; }
    public string? GiaTriMoiJson { get; set; }
    public string? DiaChiIp { get; set; }
    public DateTime TaoLuc { get; set; } = DateTime.UtcNow;
}
