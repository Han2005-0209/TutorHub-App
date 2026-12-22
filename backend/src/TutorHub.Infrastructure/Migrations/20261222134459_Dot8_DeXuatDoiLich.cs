using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TutorHub.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Dot8_DeXuatDoiLich : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DeXuatDoiLich",
                columns: table => new
                {
                    DonDatLichId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    NguoiDeXuatId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BatDauLucMoi = table.Column<DateTime>(type: "datetime2", nullable: false),
                    KetThucLucMoi = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LyDo = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    HetHanLuc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    TaoLuc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeXuatDoiLich", x => x.DonDatLichId);
                    table.CheckConstraint("CK_DeXuatDoiLich_ThoiGian", "[KetThucLucMoi] > [BatDauLucMoi]");
                    table.ForeignKey(
                        name: "FK_DeXuatDoiLich_DonDatLich_DonDatLichId",
                        column: x => x.DonDatLichId,
                        principalTable: "DonDatLich",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DeXuatDoiLich_NguoiDungThamGia_NguoiDeXuatId",
                        column: x => x.NguoiDeXuatId,
                        principalTable: "NguoiDungThamGia",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DeXuatDoiLich_HetHanLuc",
                table: "DeXuatDoiLich",
                column: "HetHanLuc");

            migrationBuilder.CreateIndex(
                name: "IX_DeXuatDoiLich_NguoiDeXuatId",
                table: "DeXuatDoiLich",
                column: "NguoiDeXuatId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DeXuatDoiLich");
        }
    }
}
