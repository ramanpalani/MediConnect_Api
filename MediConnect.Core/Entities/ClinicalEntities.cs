using System.ComponentModel.DataAnnotations;

namespace MediConnect.Core.Entities;

public class Clinic
{
    public Guid Id { get; set; } = Guid.NewGuid();
    [Required, StringLength(160)] public string Name { get; set; } = string.Empty;
    [StringLength(300)] public string? Address { get; set; }
    public bool IsActive { get; set; } = true;
}

public class ClinicStaffAccess
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ClinicId { get; set; }
    [Required] public string UserId { get; set; } = string.Empty;
    [Required, StringLength(30)] public string AccessLevel { get; set; } = "Read";
}

public class Appointment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime? DeletedAtUtc { get; set; }
    [StringLength(450)] public string? DeletedByUserId { get; set; }
    [Required] public string PatientId { get; set; } = string.Empty;
    [StringLength(450)] public string? BookedByUserId { get; set; }
    [Required] public string DoctorId { get; set; } = string.Empty;
    public Guid? ClinicId { get; set; }
    public DateTime StartsAtUtc { get; set; }
    [Required, StringLength(500)] public string Reason { get; set; } = string.Empty;
    [Required, StringLength(30)] public string Status { get; set; } = "Requested";
    [StringLength(1000)] public string? Notes { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public class MedicalRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime? DeletedAtUtc { get; set; }
    [StringLength(450)] public string? DeletedByUserId { get; set; }
    [Required] public string PatientId { get; set; } = string.Empty;
    [Required] public string DoctorId { get; set; } = string.Empty;
    public Guid? AppointmentId { get; set; }
    [Required, StringLength(200)] public string Title { get; set; } = string.Empty;
    [Required, StringLength(8000)] public string ClinicalNotes { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public class Prescription
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime? DeletedAtUtc { get; set; }
    [StringLength(450)] public string? DeletedByUserId { get; set; }
    [Required] public string PatientId { get; set; } = string.Empty;
    [Required] public string DoctorId { get; set; } = string.Empty;
    public Guid? MedicalRecordId { get; set; }
    public Guid? AppointmentId { get; set; }
    [Required, StringLength(300)] public string Medication { get; set; } = string.Empty;
    [Required, StringLength(150)] public string Dosage { get; set; } = string.Empty;
    [Required, StringLength(1000)] public string Instructions { get; set; } = string.Empty;
    [StringLength(500)] public string? AttachmentPath { get; set; }
    public DateTime IssuedAtUtc { get; set; } = DateTime.UtcNow;
}

public class DeliveryRequest
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime? DeletedAtUtc { get; set; }
    [StringLength(450)] public string? DeletedByUserId { get; set; }
    [Required] public Guid PrescriptionId { get; set; }
    [Required] public string PatientId { get; set; } = string.Empty;
    [Required] public string PharmacyId { get; set; } = string.Empty;
    [Required, StringLength(500)] public string DeliveryAddress { get; set; } = string.Empty;
    [Required, StringLength(30)] public string Status { get; set; } = "Requested";
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
