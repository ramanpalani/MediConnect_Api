using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediConnect.Infrastructure.Migrations
{
    public partial class AddClinicalSoftDeletes : Migration
    {
        private static readonly string[] ClinicalTables = ["Appointments", "DeliveryRequests", "MedicalRecords", "Prescriptions"];

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var table in ClinicalTables)
            {
                migrationBuilder.AddColumn<DateTime>(
                    name: "DeletedAtUtc", table: table, type: "datetime2", nullable: true);
                migrationBuilder.AddColumn<string>(
                    name: "DeletedByUserId", table: table, type: "nvarchar(450)", maxLength: 450, nullable: true);
            }

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryRequests_PrescriptionId", table: "DeliveryRequests", column: "PrescriptionId");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(name: "IX_DeliveryRequests_PrescriptionId", table: "DeliveryRequests");

            foreach (var table in ClinicalTables)
            {
                migrationBuilder.DropColumn(name: "DeletedAtUtc", table: table);
                migrationBuilder.DropColumn(name: "DeletedByUserId", table: table);
            }
        }
    }
}
