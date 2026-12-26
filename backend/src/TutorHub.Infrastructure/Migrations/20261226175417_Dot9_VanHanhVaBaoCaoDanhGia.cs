using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TutorHub.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Dot9_VanHanhVaBaoCaoDanhGia : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "BaoCaoDanhGia",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DanhGiaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    NguoiBaoCaoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LyDo = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    TaoLuc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    XuLyLuc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BaoCaoDanhGia", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BaoCaoDanhGia_DanhGia_DanhGiaId",
                        column: x => x.DanhGiaId,
                        principalTable: "DanhGia",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BaoCaoDanhGia_NguoiDungThamGia_NguoiBaoCaoId",
                        column: x => x.NguoiBaoCaoId,
                        principalTable: "NguoiDungThamGia",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CauHinhHeThong",
                columns: table => new
                {
                    Khoa = table.Column<string>(type: "varchar(60)", unicode: false, maxLength: 60, nullable: false),
                    GiaTri = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CapNhatLuc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    NguoiCapNhatId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CauHinhHeThong", x => x.Khoa);
                    table.CheckConstraint("CK_CauHinhHeThong_GiaTri", "[GiaTri] >= 0");
                    table.ForeignKey(
                        name: "FK_CauHinhHeThong_QuanTriVien_NguoiCapNhatId",
                        column: x => x.NguoiCapNhatId,
                        principalTable: "QuanTriVien",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AuditLog_TaoLuc",
                table: "AuditLog",
                column: "TaoLuc");

            migrationBuilder.CreateIndex(
                name: "IX_BaoCaoDanhGia_DanhGiaId_NguoiBaoCaoId",
                table: "BaoCaoDanhGia",
                columns: new[] { "DanhGiaId", "NguoiBaoCaoId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BaoCaoDanhGia_NguoiBaoCaoId",
                table: "BaoCaoDanhGia",
                column: "NguoiBaoCaoId");

            migrationBuilder.CreateIndex(
                name: "IX_BaoCaoDanhGia_XuLyLuc",
                table: "BaoCaoDanhGia",
                column: "XuLyLuc");

            migrationBuilder.CreateIndex(
                name: "IX_CauHinhHeThong_NguoiCapNhatId",
                table: "CauHinhHeThong",
                column: "NguoiCapNhatId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BaoCaoDanhGia");

            migrationBuilder.DropTable(
                name: "CauHinhHeThong");

            migrationBuilder.DropIndex(
                name: "IX_AuditLog_TaoLuc",
                table: "AuditLog");
        }
    }
}
