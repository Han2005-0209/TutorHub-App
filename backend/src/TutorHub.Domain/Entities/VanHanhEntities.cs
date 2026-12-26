namespace TutorHub.Domain.Entities;

/// <summary>Báo cáo một đánh giá vi phạm. Mỗi người báo cáo một đánh giá tối đa một lần.</summary>
public sealed class BaoCaoDanhGia : ThucTheGoc
{
    public Guid DanhGiaId { get; set; }
    public DanhGia? DanhGia { get; set; }

    public Guid NguoiBaoCaoId { get; set; }
    public NguoiDungThamGia? NguoiBaoCao { get; set; }

    public string LyDo { get; set; } = string.Empty;
    public DateTime TaoLuc { get; set; } = DateTime.UtcNow;

    /// <summary>Rỗng khi quản trị viên chưa xem xét.</summary>
    public DateTime? XuLyLuc { get; set; }
}

/// <summary>Một tham số vận hành do quản trị viên chỉnh. Tham số chưa chỉnh thì không có dòng nào, hệ thống dùng mặc định.</summary>
public sealed class CauHinhHeThong
{
    public string Khoa { get; set; } = string.Empty;
    public decimal GiaTri { get; set; }
    public DateTime CapNhatLuc { get; set; } = DateTime.UtcNow;

    public Guid NguoiCapNhatId { get; set; }
    public QuanTriVien? NguoiCapNhat { get; set; }
}
