using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediConnect.Infrastructure.Migrations
{
    public partial class LinkPrescriptionsToAppointments : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "AppointmentId", table: "Prescriptions", type: "uniqueidentifier", nullable: true);

            migrationBuilder.Sql("""
                UPDATE prescription
                SET AppointmentId = appointment.Id
                FROM dbo.Prescriptions AS prescription
                INNER JOIN dbo.MedicalRecords AS record ON record.Id = prescription.MedicalRecordId
                    AND record.PatientId = prescription.PatientId
                INNER JOIN dbo.Appointments AS appointment ON appointment.Id = record.AppointmentId
                    AND appointment.PatientId = prescription.PatientId;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_Prescriptions_AppointmentId", table: "Prescriptions", column: "AppointmentId");

            migrationBuilder.AddForeignKey(
                name: "FK_Prescriptions_Appointments_AppointmentId",
                table: "Prescriptions", column: "AppointmentId", principalTable: "Appointments", principalColumn: "Id");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(name: "FK_Prescriptions_Appointments_AppointmentId", table: "Prescriptions");
            migrationBuilder.DropIndex(name: "IX_Prescriptions_AppointmentId", table: "Prescriptions");
            migrationBuilder.DropColumn(name: "AppointmentId", table: "Prescriptions");
        }
    }
}
