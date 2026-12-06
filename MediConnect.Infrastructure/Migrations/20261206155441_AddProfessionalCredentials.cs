using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediConnect.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddProfessionalCredentials : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ProfessionalCredentials",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    Authority = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    Number = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    NationalId = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true),
                    LicenceForm = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    PremisesAddress = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProfessionalCredentials", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProfessionalCredentials_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ProfessionalCredentials_UserId",
                table: "ProfessionalCredentials",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ProfessionalCredentials");
        }
    }
}
