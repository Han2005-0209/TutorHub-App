using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TutorHub.Api.Common;
using TutorHub.Api.Contracts;
using TutorHub.Application.DTOs;
using TutorHub.Application.Services;
using TutorHub.Domain.Enums;

namespace TutorHub.Api.Controllers;

/// <summary>
/// Vận hành hệ thống dành cho quản trị viên: giao dịch và hoàn tiền thủ công, tài khoản quản trị, nhật ký, tham số.
/// </summary>
[ApiController]
[Route("api/quan-tri")]
[Authorize(Roles = "QUAN_TRI")]
public sealed class VanHanhController : ControllerBase
{
    private readonly IVanHanhService _vanHanh;
    private readonly IViVaTaiChinhService _viVaTaiChinh;
    private readonly IDanhGiaService _danhGia;

    public VanHanhController(IVanHanhService vanHanh, IViVaTaiChinhService viVaTaiChinh, IDanhGiaService danhGia)
    {
        _vanHanh = vanHanh;
        _viVaTaiChinh = viVaTaiChinh;
        _danhGia = danhGia;
    }

    private string? DiaChiIp => HttpContext.Connection.RemoteIpAddress?.ToString();

    [HttpGet("giao-dich")]
    public async Task<ActionResult<PhanHoiApi<IReadOnlyList<ThanhToanQuanTriDto>>>> LayDsGiaoDich(
        [FromQuery] TrangThaiThanhToan? trangThai,
        [FromQuery] string? tuKhoa,
        [FromQuery] int trang = 1,
        [FromQuery] int kichThuocTrang = 15,
        CancellationToken cancellationToken = default)
    {
        var kq = await _viVaTaiChinh.LayDsThanhToanQuanTriAsync(trangThai, tuKhoa, trang, kichThuocTrang, cancellationToken);
        return Ok(new PhanHoiApi<IReadOnlyList<ThanhToanQuanTriDto>>(
            kq.DuLieu, new MetaPhanTrangDto(kq.Trang, kq.KichThuocTrang, kq.Tong, kq.TongTrang)));
    }

    [HttpPost("giao-dich/{id:guid}/hoan-tien")]
    public async Task<ActionResult<PhanHoiApi<ThanhToanQuanTriDto>>> HoanTien(
        Guid id, [FromBody] HoanTienThuCongYeuCauDto yeuCau, CancellationToken cancellationToken)
    {
        var dto = await _viVaTaiChinh.HoanTienThuCongAsync(User.LayNguoiDungId(), id, yeuCau, DiaChiIp, cancellationToken);
        return Ok(new PhanHoiApi<ThanhToanQuanTriDto>(dto));
    }

    [HttpPost("danh-gia/{id:guid}/bo-qua-bao-cao")]
    public async Task<IActionResult> BoQuaBaoCao(Guid id, CancellationToken cancellationToken)
    {
        await _danhGia.BoQuaBaoCaoAsync(User.LayNguoiDungId(), id, cancellationToken);
        return NoContent();
    }

    [HttpGet("quan-tri-vien")]
    public async Task<ActionResult<PhanHoiApi<IReadOnlyList<QuanTriVienDto>>>> LayDsQuanTriVien(CancellationToken cancellationToken) =>
        Ok(new PhanHoiApi<IReadOnlyList<QuanTriVienDto>>(await _vanHanh.LayDsQuanTriVienAsync(User.LayNguoiDungId(), cancellationToken)));

    [HttpPost("quan-tri-vien")]
    public async Task<ActionResult<PhanHoiApi<QuanTriVienDto>>> TaoQuanTriVien(
        [FromBody] TaoQuanTriVienYeuCauDto yeuCau, CancellationToken cancellationToken)
    {
        var dto = await _vanHanh.TaoQuanTriVienAsync(User.LayNguoiDungId(), yeuCau, DiaChiIp, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, new PhanHoiApi<QuanTriVienDto>(dto));
    }

    [HttpPost("quan-tri-vien/{id:guid}/trang-thai")]
    public async Task<ActionResult<PhanHoiApi<QuanTriVienDto>>> DoiTrangThaiQuanTriVien(
        Guid id, [FromBody] DoiTrangThaiQuanTriVienYeuCauDto yeuCau, CancellationToken cancellationToken)
    {
        var dto = await _vanHanh.DoiTrangThaiQuanTriVienAsync(User.LayNguoiDungId(), id, yeuCau, DiaChiIp, cancellationToken);
        return Ok(new PhanHoiApi<QuanTriVienDto>(dto));
    }

    [HttpGet("nhat-ky")]
    public async Task<ActionResult<PhanHoiApi<IReadOnlyList<NhatKyKiemToanDto>>>> LayNhatKy(
        [FromQuery] string? hanhDong,
        [FromQuery] string? tuKhoa,
        [FromQuery] DateOnly? tuNgay,
        [FromQuery] DateOnly? denNgay,
        [FromQuery] int trang = 1,
        [FromQuery] int kichThuocTrang = 20,
        CancellationToken cancellationToken = default)
    {
        var kq = await _vanHanh.LayNhatKyAsync(hanhDong, tuKhoa, tuNgay, denNgay, trang, kichThuocTrang, cancellationToken);
        return Ok(new PhanHoiApi<IReadOnlyList<NhatKyKiemToanDto>>(
            kq.DuLieu, new MetaPhanTrangDto(kq.Trang, kq.KichThuocTrang, kq.Tong, kq.TongTrang)));
    }

    [HttpGet("nhat-ky/hanh-dong")]
    public async Task<ActionResult<PhanHoiApi<IReadOnlyList<string>>>> LayDsHanhDong(CancellationToken cancellationToken) =>
        Ok(new PhanHoiApi<IReadOnlyList<string>>(await _vanHanh.LayDsHanhDongNhatKyAsync(cancellationToken)));

    [HttpGet("tham-so")]
    public async Task<ActionResult<PhanHoiApi<IReadOnlyList<ThamSoHeThongDto>>>> LayDsThamSo(CancellationToken cancellationToken) =>
        Ok(new PhanHoiApi<IReadOnlyList<ThamSoHeThongDto>>(await _vanHanh.LayDsThamSoAsync(cancellationToken)));

    [HttpPut("tham-so")]
    public async Task<ActionResult<PhanHoiApi<IReadOnlyList<ThamSoHeThongDto>>>> CapNhatThamSo(
        [FromBody] CapNhatThamSoYeuCauDto yeuCau, CancellationToken cancellationToken)
    {
        var ds = await _vanHanh.CapNhatThamSoAsync(User.LayNguoiDungId(), yeuCau, DiaChiIp, cancellationToken);
        return Ok(new PhanHoiApi<IReadOnlyList<ThamSoHeThongDto>>(ds));
    }
}

/// <summary>Hóa đơn buổi học và tham số công khai mà giao diện cần hiển thị.</summary>
[ApiController]
[Route("api")]
public sealed class HoaDonVaThamSoController : ControllerBase
{
    private readonly IViVaTaiChinhService _viVaTaiChinh;
    private readonly IVanHanhService _vanHanh;

    public HoaDonVaThamSoController(IViVaTaiChinhService viVaTaiChinh, IVanHanhService vanHanh)
    {
        _viVaTaiChinh = viVaTaiChinh;
        _vanHanh = vanHanh;
    }

    [HttpGet("don-dat-lich/{id:guid}/hoa-don")]
    [Authorize]
    public async Task<ActionResult<PhanHoiApi<HoaDonDto>>> LayHoaDon(Guid id, CancellationToken cancellationToken) =>
        Ok(new PhanHoiApi<HoaDonDto>(await _viVaTaiChinh.LayHoaDonAsync(User.LayNguoiDungId(), User.LayVaiTro(), id, cancellationToken)));

    [HttpGet("cau-hinh/tham-so")]
    [AllowAnonymous]
    public ActionResult<PhanHoiApi<ThamSoCongKhaiDto>> LayThamSo() =>
        Ok(new PhanHoiApi<ThamSoCongKhaiDto>(_vanHanh.LayThamSoCongKhai()));
}

/// <summary>Trợ lý hỏi đáp, ai cũng dùng được kể cả khi chưa đăng nhập.</summary>
[ApiController]
[Route("api/chatbot")]
public sealed class ChatbotController : ControllerBase
{
    private readonly ITroLyService _troLy;

    public ChatbotController(ITroLyService troLy)
    {
        _troLy = troLy;
    }

    [HttpPost("tin-nhan")]
    [AllowAnonymous]
    public async Task<ActionResult<PhanHoiApi<TraLoiTroLyDto>>> Hoi(
        [FromBody] HoiTroLyYeuCauDto yeuCau, CancellationToken cancellationToken) =>
        Ok(new PhanHoiApi<TraLoiTroLyDto>(await _troLy.TraLoiAsync(yeuCau, cancellationToken)));
}
