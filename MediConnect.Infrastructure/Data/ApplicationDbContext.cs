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
        public DbSet<Clinic> Clinics { get; set; } = default!;
        public DbSet<ProfessionalCredential> ProfessionalCredentials { get; set; } = default!;
        public DbSet<Appointment> Appointments { get; set; } = default!;
        public DbSet<MedicalRecord> MedicalRecords { get; set; } = default!;
        public DbSet<Prescription> Prescriptions { get; set; } = default!;
        public DbSet<DeliveryRequest> DeliveryRequests { get; set; } = default!;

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
            modelBuilder.Entity<ProfessionalCredential>().HasOne<ApplicationUser>().WithMany()
                .HasForeignKey(item => item.UserId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<ApplicationUser>().HasIndex(user => user.CreatedByUserId);
            modelBuilder.Entity<ClinicStaffAccess>().HasIndex(x => new { x.ClinicId, x.UserId }).IsUnique();
            modelBuilder.Entity<Appointment>().HasIndex(x => new { x.PatientId, x.StartsAtUtc });
            modelBuilder.Entity<Appointment>().HasIndex(x => new { x.BookedByUserId, x.StartsAtUtc });
            modelBuilder.Entity<Appointment>().HasIndex(x => new { x.DoctorId, x.StartsAtUtc });
            modelBuilder.Entity<MedicalRecord>().HasIndex(x => new { x.PatientId, x.CreatedAtUtc });
            modelBuilder.Entity<Prescription>().HasIndex(x => new { x.PatientId, x.IssuedAtUtc });
            modelBuilder.Entity<Prescription>().HasOne<Appointment>().WithMany()
                .HasForeignKey(prescription => prescription.AppointmentId).OnDelete(DeleteBehavior.NoAction);
            modelBuilder.Entity<DeliveryRequest>().HasIndex(x => new { x.PharmacyId, x.Status });
            modelBuilder.Entity<DeliveryRequest>().HasIndex(x => x.PrescriptionId);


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
