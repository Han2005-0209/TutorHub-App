using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TutorHub.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Dot7_LuuPhienVaOtp : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MaOtp",
                columns: table => new
                {
                    Khoa = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    NguoiDungId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MaHash = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    HetHanLuc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    SoLanThu = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MaOtp", x => x.Khoa);
                });

            migrationBuilder.CreateTable(
                name: "PhienDangNhap",
                columns: table => new
                {
                    TokenHash = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    NguoiDungId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    HetHanLuc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    TaoLuc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PhienDangNhap", x => x.TokenHash);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MaOtp_HetHanLuc",
                table: "MaOtp",
                column: "HetHanLuc");

            migrationBuilder.CreateIndex(
                name: "IX_PhienDangNhap_HetHanLuc",
                table: "PhienDangNhap",
                column: "HetHanLuc");

            migrationBuilder.CreateIndex(
                name: "IX_PhienDangNhap_NguoiDungId",
                table: "PhienDangNhap",
                column: "NguoiDungId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MaOtp");

            migrationBuilder.DropTable(
                name: "PhienDangNhap");
        }
    }
}
