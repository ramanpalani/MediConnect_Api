using System.ComponentModel.DataAnnotations;

namespace MediConnect.Core.DTOs;

public record CreateAppointmentDto([Required] string DoctorId, Guid? ClinicId, DateTime StartsAtUtc, [Required, StringLength(500)] string Reason, string? PatientId = null);
public record EditAppointmentDto(DateTime? StartsAtUtc, [Required, StringLength(500)] string Reason, [StringLength(450)] string? DoctorId = null);
public record UpdateAppointmentStatusDto([Required, StringLength(30)] string Status, [StringLength(1000)] string? Notes);
public record CreateMedicalRecordDto([Required] string PatientId, Guid? AppointmentId, [Required, StringLength(200)] string Title, [Required, StringLength(8000)] string ClinicalNotes);
public record EditMedicalRecordDto([Required, StringLength(200)] string Title, [Required, StringLength(8000)] string ClinicalNotes);
public record CreatePrescriptionDto([Required] string PatientId, Guid? MedicalRecordId, [Required, StringLength(300)] string Medication, [Required, StringLength(150)] string Dosage, [Required, StringLength(1000)] string Instructions, Guid? AppointmentId = null);
public record EditPrescriptionDto([Required, StringLength(300)] string Medication, [Required, StringLength(150)] string Dosage, [Required, StringLength(1000)] string Instructions, Guid? AppointmentId = null);
public record CreateDeliveryRequestDto(Guid PrescriptionId, [Required] string PharmacyId, [Required, StringLength(500)] string DeliveryAddress);
public record EditDeliveryDto([Required, StringLength(500)] string DeliveryAddress);
public record UpdateDeliveryStatusDto([Required, StringLength(30)] string Status);
public record CreateClinicDto([Required, StringLength(160)] string Name, [StringLength(300)] string? Address);
public record AssignClinicStaffDto([Required] string UserId, [Required, StringLength(30)] string AccessLevel);
