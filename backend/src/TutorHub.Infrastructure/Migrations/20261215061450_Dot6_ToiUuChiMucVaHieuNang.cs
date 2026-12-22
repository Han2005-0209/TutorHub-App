using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TutorHub.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Dot6_ToiUuChiMucVaHieuNang : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_YeuCauRutTien_GiaSuId",
                table: "YeuCauRutTien");

            migrationBuilder.DropIndex(
                name: "IX_TinNhan_HoiThoaiId",
                table: "TinNhan");

            migrationBuilder.DropIndex(
                name: "IX_ThongBao_NguoiNhanId",
                table: "ThongBao");

            migrationBuilder.DropIndex(
                name: "IX_GiayToGiaSu_GiaSuId",
                table: "GiayToGiaSu");

            migrationBuilder.CreateIndex(
                name: "IX_YeuCauRutTien_GiaSuId_TrangThai",
                table: "YeuCauRutTien",
                columns: new[] { "GiaSuId", "TrangThai" });

            migrationBuilder.CreateIndex(
                name: "IX_YeuCauRutTien_TrangThai_TaoLuc",
                table: "YeuCauRutTien",
                columns: new[] { "TrangThai", "TaoLuc" });

            migrationBuilder.CreateIndex(
                name: "IX_TinNhan_HoiThoaiId_TaoLuc",
                table: "TinNhan",
                columns: new[] { "HoiThoaiId", "TaoLuc" });

            migrationBuilder.CreateIndex(
                name: "IX_ThongBao_NguoiNhanId_TaoLuc",
                table: "ThongBao",
                columns: new[] { "NguoiNhanId", "TaoLuc" });

            migrationBuilder.CreateIndex(
                name: "IX_ThanhToan_TrangThai_ThanhToanLuc",
                table: "ThanhToan",
                columns: new[] { "TrangThai", "ThanhToanLuc" });

            migrationBuilder.CreateIndex(
                name: "IX_KhieuNai_TrangThai_TaoLuc",
                table: "KhieuNai",
                columns: new[] { "TrangThai", "TaoLuc" });

            migrationBuilder.CreateIndex(
                name: "IX_GiayToGiaSu_GiaSuId_TrangThai_Loai",
                table: "GiayToGiaSu",
                columns: new[] { "GiaSuId", "TrangThai", "Loai" });

            migrationBuilder.CreateIndex(
                name: "IX_GiayToGiaSu_TrangThai",
                table: "GiayToGiaSu",
                column: "TrangThai");

            migrationBuilder.CreateIndex(
                name: "IX_GiaSu_TrangThaiHoSo",
                table: "GiaSu",
                column: "TrangThaiHoSo");

            migrationBuilder.CreateIndex(
                name: "IX_GiaoDichVi_Loai_TaoLuc",
                table: "GiaoDichVi",
                columns: new[] { "Loai", "TaoLuc" });

            migrationBuilder.CreateIndex(
                name: "IX_DonDatLich_GiaSuMonHocId_TrangThai",
                table: "DonDatLich",
                columns: new[] { "GiaSuMonHocId", "TrangThai" });

            migrationBuilder.CreateIndex(
                name: "IX_DonDatLich_TaoLuc",
                table: "DonDatLich",
                column: "TaoLuc");

            migrationBuilder.CreateIndex(
                name: "IX_DonDatLich_TrangThai_BatDauLuc_KetThucLuc",
                table: "DonDatLich",
                columns: new[] { "TrangThai", "BatDauLuc", "KetThucLuc" });

            migrationBuilder.CreateIndex(
                name: "IX_DanhGia_DonDatLichId_NguoiKiemDuyetId_Diem",
                table: "DanhGia",
                columns: new[] { "DonDatLichId", "NguoiKiemDuyetId", "Diem" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_YeuCauRutTien_GiaSuId_TrangThai",
                table: "YeuCauRutTien");

            migrationBuilder.DropIndex(
                name: "IX_YeuCauRutTien_TrangThai_TaoLuc",
                table: "YeuCauRutTien");

            migrationBuilder.DropIndex(
                name: "IX_TinNhan_HoiThoaiId_TaoLuc",
                table: "TinNhan");

            migrationBuilder.DropIndex(
                name: "IX_ThongBao_NguoiNhanId_TaoLuc",
                table: "ThongBao");

            migrationBuilder.DropIndex(
                name: "IX_ThanhToan_TrangThai_ThanhToanLuc",
                table: "ThanhToan");

            migrationBuilder.DropIndex(
                name: "IX_KhieuNai_TrangThai_TaoLuc",
                table: "KhieuNai");

            migrationBuilder.DropIndex(
                name: "IX_GiayToGiaSu_GiaSuId_TrangThai_Loai",
                table: "GiayToGiaSu");

            migrationBuilder.DropIndex(
                name: "IX_GiayToGiaSu_TrangThai",
                table: "GiayToGiaSu");

            migrationBuilder.DropIndex(
                name: "IX_GiaSu_TrangThaiHoSo",
                table: "GiaSu");

            migrationBuilder.DropIndex(
                name: "IX_GiaoDichVi_Loai_TaoLuc",
                table: "GiaoDichVi");

            migrationBuilder.DropIndex(
                name: "IX_DonDatLich_GiaSuMonHocId_TrangThai",
                table: "DonDatLich");

            migrationBuilder.DropIndex(
                name: "IX_DonDatLich_TaoLuc",
                table: "DonDatLich");

            migrationBuilder.DropIndex(
                name: "IX_DonDatLich_TrangThai_BatDauLuc_KetThucLuc",
                table: "DonDatLich");

            migrationBuilder.DropIndex(
                name: "IX_DanhGia_DonDatLichId_NguoiKiemDuyetId_Diem",
                table: "DanhGia");

            migrationBuilder.CreateIndex(
                name: "IX_YeuCauRutTien_GiaSuId",
                table: "YeuCauRutTien",
                column: "GiaSuId");

            migrationBuilder.CreateIndex(
                name: "IX_TinNhan_HoiThoaiId",
                table: "TinNhan",
                column: "HoiThoaiId");

            migrationBuilder.CreateIndex(
                name: "IX_ThongBao_NguoiNhanId",
                table: "ThongBao",
                column: "NguoiNhanId");

            migrationBuilder.CreateIndex(
                name: "IX_GiayToGiaSu_GiaSuId",
                table: "GiayToGiaSu",
                column: "GiaSuId");
        }
    }
}
