namespace TutorHub.Domain.Entities;

/// <summary>
/// Phiên đăng nhập có thể gia hạn. Chỉ lưu bản băm SHA-256 của refresh token;
/// mỗi token dùng đúng một lần (gia hạn xong thì xóa dòng cũ, tạo dòng mới).
/// </summary>
public sealed class PhienDangNhap
{
    public string TokenHash { get; set; } = string.Empty;
    public Guid NguoiDungId { get; set; }
    public DateTime HetHanLuc { get; set; }
    public DateTime TaoLuc { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Mã OTP gửi qua email (xác thực email / đặt lại mật khẩu). Chỉ lưu bản băm,
/// mỗi khóa chỉ có một mã còn hiệu lực.
/// </summary>
public sealed class MaOtp
{
    public string Khoa { get; set; } = string.Empty;
    public Guid NguoiDungId { get; set; }
    public string MaHash { get; set; } = string.Empty;
    public DateTime HetHanLuc { get; set; }
    public int SoLanThu { get; set; }
}
