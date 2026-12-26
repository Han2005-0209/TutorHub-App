namespace TutorHub.Application.Common;

/// <summary>
/// Tham số vận hành đang có hiệu lực, dùng chung cho mọi dịch vụ.
/// Mặc định đọc từ `BookingPolicy` trong appsettings.json; giá trị quản trị viên lưu trong CSDL ghi đè lên khi khởi động và khi lưu.
/// </summary>
public sealed class BookingPolicyOptions
{
    public decimal DefaultPlatformFeePercent { get; set; } = 12m;
    public int AutoDisbursementHours { get; set; } = 24;
    public int SoTienRutToiThieu { get; set; } = 100_000;
    public int SoLanDoiLichToiDa { get; set; } = 2;
    public int SoGioDoiLichToiThieu { get; set; } = 12;
}
