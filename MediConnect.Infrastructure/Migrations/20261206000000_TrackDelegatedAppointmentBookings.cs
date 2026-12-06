using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediConnect.Infrastructure.Migrations
{
    public partial class TrackDelegatedAppointmentBookings : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Clinics",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Address = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false)
                },
                constraints: table => table.PrimaryKey("PK_Clinics", x => x.Id));

            migrationBuilder.AddColumn<string>(
                name: "BookedByUserId",
                table: "Appointments",
                type: "nvarchar(450)",
                maxLength: 450,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Appointments_BookedByUserId_StartsAtUtc",
                table: "Appointments",
                columns: new[] { "BookedByUserId", "StartsAtUtc" });
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "Clinics");

            migrationBuilder.DropIndex(
                name: "IX_Appointments_BookedByUserId_StartsAtUtc",
                table: "Appointments");
            migrationBuilder.DropColumn(
                name: "BookedByUserId",
                table: "Appointments");
        }
    }
}
