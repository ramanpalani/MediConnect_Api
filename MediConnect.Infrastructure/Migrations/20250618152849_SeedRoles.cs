using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediConnect.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SeedRoles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
                INSERT INTO AspNetRoles (Id, Name, NormalizedName, ConcurrencyStamp)
                VALUES
                    (NEWID(), 'Admin', 'ADMIN', NEWID()),
                    (NEWID(), 'Doctor', 'DOCTOR', NEWID()),
                    (NEWID(), 'Pharmacy', 'PHARMACY', NEWID()),
                    (NEWID(), 'User', 'USER', NEWID()),
                    (NEWID(), 'Nurse', 'NURSE', NEWID());
            ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
                DELETE FROM AspNetRoles
                WHERE NormalizedName IN ('ADMIN', 'DOCTOR', 'PHARMACY', 'USER', 'NURSE');
            ");
        }
    }
}
