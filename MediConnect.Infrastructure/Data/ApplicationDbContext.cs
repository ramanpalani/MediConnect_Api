using MediConnect.Core.Entities;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using System.Text;
using System.Threading.Tasks;

namespace MediConnect.Infrastructure.Data
{
    public class ApplicationDbContext : IdentityDbContext<ApplicationUser, ApplicationRoles, string>
    {
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
            : base(options)
        {
        }
        public DbSet<UserProfile> UserProfiles { get; set; } = default!;

        // DbSets for your application-specific models.
        // These properties will be mapped to tables in your database.
        //public DbSet<Patient> Patients { get; set; } = default!; // 'default!' to suppress null warnings
        //public DbSet<Appointment> Appointments { get; set; } = default!;
        //public DbSet<Prescription> Prescriptions { get; set; } = default!;
        //public DbSet<MedicalRecord> MedicalRecords { get; set; } = default!;
        //public DbSet<Inventory> Inventory { get; set; } = default!;

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            // IMPORTANT: Call the base method to configure Identity models.
            // If you forget this, Identity tables will not be created correctly.
            base.OnModelCreating(modelBuilder);


            //modelBuilder.Entity<ApplicationUser>()
            //.HasOne(u => u.Profile)
            //.WithOne(p => p.User)
            //.HasForeignKey<UserProfile>(p => p.UserId);
            // Example for specific property mapping (already in entity with [Column(TypeName = "decimal(18, 2)")]
            // modelBuilder.Entity<Inventory>()
            //    .Property(i => i.UnitPrice)
            //    .HasColumnType("decimal(18, 2)");
        }
    }
}
