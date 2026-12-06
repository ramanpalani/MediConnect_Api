using System.Data;
using System.Security.Claims;
using Microsoft.Data.SqlClient;
using MediConnect.Core.DTOs;
using MediConnect.Core.Entities;
using MediConnect.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MediConnect.Controllers;

[ApiController]
[Route("api/clinical")]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class ClinicalController(ApplicationDbContext db, UserManager<ApplicationUser> users, IWebHostEnvironment environment) : ControllerBase
{
    private static readonly Dictionary<string, string> AttachmentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".pdf"] = "application/pdf",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png",
        [".webp"] = "image/webp"
    };

    private string AttachmentDirectory => Path.Combine(environment.ContentRootPath, "private", "prescriptions");
    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new UnauthorizedAccessException();
    private bool Is(params string[] roles) => roles.Any(User.IsInRole);
    private const string PatientRoles = "Admin,Doctor,Nurse,User";
    private const string BookingRoles = "Admin,Doctor,Nurse";

    private IQueryable<Appointment> ActiveAppointments => db.Appointments.Where(item => item.DeletedAtUtc == null);
    private IQueryable<MedicalRecord> ActiveRecords => db.MedicalRecords.Where(item => item.DeletedAtUtc == null);
    private IQueryable<Prescription> ActivePrescriptions => db.Prescriptions.Where(item => item.DeletedAtUtc == null);
    private IQueryable<DeliveryRequest> ActiveDeliveries => db.DeliveryRequests.Where(item => item.DeletedAtUtc == null);

    private bool ManagesAppointment(Appointment item) => Is("Admin") || (Is("Doctor") && item.DoctorId == UserId);
    private bool OwnsBooking(Appointment item) => item.PatientId == UserId ||
        (Is("Doctor", "Nurse") && item.BookedByUserId == UserId);

    private static bool CanReschedule(Appointment item, DateTime now) =>
        item.StartsAtUtc > now && item.Status is ("Requested" or "Confirmed");

    private async Task<bool> CanChangeRecord(MedicalRecord record) => Is("Admin") ||
        (record.DoctorId == UserId && (record.PatientId == UserId ||
            await CompletedVisitPatientIds(DateTime.UtcNow).ContainsAsync(record.PatientId)));

    private IQueryable<Guid> MyClinicIds => db.Set<ClinicStaffAccess>()
        .Where(access => access.UserId == UserId).Select(access => access.ClinicId);

    private IQueryable<ApplicationUser> PatientAccounts =>
        from user in users.Users
        where user.IsActive
        where db.UserRoles.Any(assignment => assignment.UserId == user.Id &&
            db.Roles.Any(role => role.Id == assignment.RoleId &&
                (role.Name == "Admin" || role.Name == "Doctor" || role.Name == "Nurse" || role.Name == "User")))
        where !db.UserRoles.Any(assignment => assignment.UserId == user.Id &&
            db.Roles.Any(role => role.Id == assignment.RoleId && role.Name == "Pharmacy"))
        select user;

    private IQueryable<string> ClinicalPatientIds(DateTime now) => db.Appointments
        .Where(item => item.DoctorId == UserId && item.StartsAtUtc <= now &&
            (item.Status == "Completed" || (item.Status == "Confirmed" && item.DeletedAtUtc == null)))
        .Select(item => item.PatientId);

    private async Task<IActionResult?> ValidateClinicalPatient(string patientId)
    {
        if (!await PatientAccounts.AnyAsync(patient => patient.Id == patientId))
            return BadRequest(new { Message = "Choose an active patient account." });

        if (!Is("Admin") && !await ClinicalPatientIds(DateTime.UtcNow).ContainsAsync(patientId))
            return Forbid();

        return null;
    }

    [HttpGet("patients")]
    [Authorize(Roles = BookingRoles)]
    public async Task<IActionResult> FindPatients([FromQuery] string? search, [FromQuery] bool forClinical = false)
    {
        var value = search?.Trim();
        if (value is null || value.Length is < 2 or > 256)
            return BadRequest(new { Message = "Enter a full email address or at least two letters of the patient's name." });

        var email = users.NormalizeEmail(value);
        var name = string.Join(" ", value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();
        var candidates = PatientAccounts;
        if (forClinical && !Is("Admin"))
        {
            if (!Is("Doctor")) return Forbid();
            var patientIds = ClinicalPatientIds(DateTime.UtcNow);
            candidates = candidates.Where(patient => patientIds.Contains(patient.Id));
        }

        var matches = await candidates
            .Where(patient => patient.NormalizedEmail == email || patient.PhoneNumber == value ||
                (patient.FirstName + " " + patient.LastName).ToUpper().Contains(name))
            .OrderByDescending(patient => patient.NormalizedEmail == email)
            .ThenBy(patient => patient.FirstName).ThenBy(patient => patient.LastName).ThenBy(patient => patient.Id)
            .Select(patient => new { patient.Id, patient.FirstName, patient.LastName, patient.Email, patient.PhoneNumber })
            .Take(20).ToListAsync();
        return Ok(matches);
    }

    [HttpGet("clinics")]
    [Authorize(Roles = PatientRoles)]
    public async Task<IActionResult> Clinics()
    {
        var clinics = db.Set<Clinic>().Where(clinic => clinic.IsActive);
        if (Is("Nurse") && !Is("Admin", "Doctor"))
            clinics = clinics.Where(clinic => MyClinicIds.Contains(clinic.Id));
        return Ok(await clinics.OrderBy(clinic => clinic.Name)
            .Select(clinic => new { clinic.Id, clinic.Name }).ToListAsync());
    }

    [HttpGet("doctors")]
    [Authorize(Roles = PatientRoles)]
    public async Task<IActionResult> Doctors() => Ok((await users.GetUsersInRoleAsync("Doctor"))
        .Where(x => x.IsActive).Select(x => new { x.Id, x.FirstName, x.LastName, x.Email, x.PhoneNumber }));

    [HttpGet("pharmacies")]
    [Authorize(Roles = PatientRoles)]
    public async Task<IActionResult> Pharmacies() => Ok((await users.GetUsersInRoleAsync("Pharmacy"))
        .Where(x => x.IsActive).Select(x => new { x.Id, x.FirstName, x.LastName, x.Email, x.PhoneNumber }));

    [HttpGet("operations/summary")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> OperationsSummary(CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var weekStart = now.AddDays(-7);

        var appointmentTotals = await ActiveAppointments
            .Where(appointment => appointment.Status == "Requested" ||
                (appointment.Status == "Confirmed" && appointment.StartsAtUtc > now) ||
                (appointment.Status == "Completed" && appointment.StartsAtUtc >= weekStart && appointment.StartsAtUtc <= now))
            .GroupBy(appointment => appointment.Status)
            .Select(group => new { Status = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.Status, item => item.Count, cancellationToken);

        var prescriptionsLast7Days = await ActivePrescriptions.CountAsync(
            prescription => prescription.IssuedAtUtc >= weekStart && prescription.IssuedAtUtc <= now,
            cancellationToken);

        var deliveryTotals = await ActiveDeliveries
            .Where(delivery => delivery.Status == "Requested" || delivery.Status == "Accepted" ||
                delivery.Status == "Preparing" || delivery.Status == "OutForDelivery")
            .GroupBy(delivery => delivery.Status)
            .Select(group => new { Status = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.Status, item => item.Count, cancellationToken);

        var activeClinics = await db.Clinics.CountAsync(clinic => clinic.IsActive, cancellationToken);

        return Ok(new
        {
            AppointmentsAwaitingConfirmation = appointmentTotals.GetValueOrDefault("Requested"),
            UpcomingConfirmedAppointments = appointmentTotals.GetValueOrDefault("Confirmed"),
            CompletedVisitsLast7Days = appointmentTotals.GetValueOrDefault("Completed"),
            PrescriptionsLast7Days = prescriptionsLast7Days,
            DeliveriesAwaitingPharmacy = deliveryTotals.GetValueOrDefault("Requested"),
            DeliveriesInProgress = deliveryTotals.GetValueOrDefault("Accepted") +
                deliveryTotals.GetValueOrDefault("Preparing") + deliveryTotals.GetValueOrDefault("OutForDelivery"),
            ActiveClinics = activeClinics
        });
    }

    [HttpGet("me/summary")]
    [Authorize(Roles = PatientRoles)]
    public async Task<IActionResult> MySummary()
    {
        var now = DateTime.UtcNow;
        var nextAppointment = await ActiveAppointments.Where(item =>
                item.PatientId == UserId && item.StartsAtUtc > now && (item.Status == "Requested" || item.Status == "Confirmed"))
            .OrderBy(item => item.StartsAtUtc)
            .Select(item => new
            {
                item.Reason, item.Status, StartsAtUtc = DateTime.SpecifyKind(item.StartsAtUtc, DateTimeKind.Utc)
            }).FirstOrDefaultAsync();
        var recordCount = await ActiveRecords.CountAsync(item => item.PatientId == UserId);
        return Ok(new { NextAppointment = nextAppointment, RecordCount = recordCount });
    }

    [HttpGet("appointments")]
    [Authorize(Roles = PatientRoles)]
    public async Task<IActionResult> Appointments()
    {
        var query = ActiveAppointments;
        if (!Is("Admin"))
        {
            var isDoctor = Is("Doctor");
            var isNurse = Is("Nurse");
            query = query.Where(appointment => appointment.PatientId == UserId ||
                ((isDoctor || isNurse) && appointment.BookedByUserId == UserId) ||
                (isDoctor && appointment.DoctorId == UserId) ||
                (isNurse && appointment.ClinicId.HasValue && MyClinicIds.Contains(appointment.ClinicId.Value)));
        }

        var appointments = from appointment in query
                           join patient in users.Users on appointment.PatientId equals patient.Id into patients
                           from patient in patients.DefaultIfEmpty()
                           join doctor in users.Users on appointment.DoctorId equals doctor.Id into doctors
                           from doctor in doctors.DefaultIfEmpty()
                           orderby appointment.StartsAtUtc
                           select new
                           {
                               appointment.Id, appointment.PatientId, appointment.DoctorId, appointment.ClinicId,
                               StartsAtUtc = DateTime.SpecifyKind(appointment.StartsAtUtc, DateTimeKind.Utc),
                               appointment.Reason, appointment.Status, appointment.Notes, appointment.BookedByUserId,
                               CreatedAtUtc = DateTime.SpecifyKind(appointment.CreatedAtUtc, DateTimeKind.Utc),
                               PatientName = patient == null ? null : patient.FirstName + " " + patient.LastName,
                               DoctorName = doctor == null ? null : doctor.FirstName + " " + doctor.LastName
                           };
        return Ok(await appointments.ToListAsync());
    }

    private static DateTime AsUtc(DateTime value) => value.Kind == DateTimeKind.Unspecified
        ? DateTime.SpecifyKind(value, DateTimeKind.Utc)
        : value.ToUniversalTime();

    private Task<bool> DoctorSlotTaken(string doctorId, DateTime startsAtUtc, Guid excludedId)
    {
        var earliest = startsAtUtc.AddMinutes(-30);
        var latest = startsAtUtc.AddMinutes(30);
        return ActiveAppointments.AnyAsync(item => item.DoctorId == doctorId && item.Id != excludedId &&
            item.Status != "Cancelled" && item.StartsAtUtc > earliest && item.StartsAtUtc < latest);
    }

    private static bool IsDeadlock(Exception error) => error is SqlException { Number: 1205 } ||
        error is DbUpdateException { InnerException: SqlException { Number: 1205 } };

    private IQueryable<string> CompletedVisitPatientIds(DateTime now) => db.Appointments
        .Where(appointment => appointment.DoctorId == UserId && appointment.Status == "Completed" && appointment.StartsAtUtc <= now)
        .Select(appointment => appointment.PatientId);

    [HttpPost("appointments")]
    [Authorize(Roles = PatientRoles)]
    public async Task<IActionResult> Book(CreateAppointmentDto dto)
    {
        var patientId = string.IsNullOrWhiteSpace(dto.PatientId) ? UserId : dto.PatientId.Trim();
        var bookingForPatient = patientId != UserId;
        if (bookingForPatient && !Is("Admin", "Doctor", "Nurse")) return Forbid();
        if (!await PatientAccounts.AnyAsync(patient => patient.Id == patientId))
            return BadRequest(new { Message = "Choose an active patient account." });

        var startsAtUtc = AsUtc(dto.StartsAtUtc);
        if (startsAtUtc <= DateTime.UtcNow || startsAtUtc > DateTime.MaxValue.AddMinutes(-30))
            return BadRequest(new { Message = "Choose a valid appointment time in the future." });
        var doctor = await users.FindByIdAsync(dto.DoctorId);
        if (doctor is null || !doctor.IsActive || !await users.IsInRoleAsync(doctor, "Doctor")) return BadRequest(new { Message = "Choose an active doctor." });
        if (dto.ClinicId is { } clinicId)
        {
            if (!await db.Set<Clinic>().AnyAsync(clinic => clinic.Id == clinicId && clinic.IsActive))
                return BadRequest(new { Message = "Clinic not found." });
            if (Is("Nurse") && !Is("Admin", "Doctor") && !await MyClinicIds.ContainsAsync(clinicId))
                return Forbid();
        }

        var appointment = new Appointment
        {
            PatientId = patientId,
            BookedByUserId = bookingForPatient ? UserId : null,
            DoctorId = dto.DoctorId,
            ClinicId = dto.ClinicId,
            StartsAtUtc = startsAtUtc,
            Reason = dto.Reason.Trim()
        };
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            if (await DoctorSlotTaken(dto.DoctorId, startsAtUtc, appointment.Id))
                return Conflict(new { Message = "This doctor is already booked for the selected time." });

            db.Appointments.Add(appointment);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch (Exception error) when (IsDeadlock(error))
        {
            return Conflict(new { Message = "The appointment schedule changed. Please try again." });
        }
        return Created($"/api/clinical/appointments/{appointment.Id}", appointment);
    }

    [HttpPut("appointments/{id:guid}")]
    [Authorize(Roles = PatientRoles)]
    public async Task<IActionResult> EditAppointment(Guid id, EditAppointmentDto dto)
    {
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var appointment = await ActiveAppointments.FirstOrDefaultAsync(item => item.Id == id);
            if (appointment is null) return NotFound();
            var canManage = ManagesAppointment(appointment);
            if (!canManage && !OwnsBooking(appointment)) return Forbid();
            if (appointment.Status is "Completed" or "Cancelled")
                return Conflict(new { Message = "Completed or cancelled appointments cannot be edited." });

            var now = DateTime.UtcNow;
            var canReschedule = CanReschedule(appointment, now);
            if (!canReschedule && !canManage)
                return Conflict(new { Message = "Only the treating doctor or an administrator can correct the reason after a visit starts or is closed." });

            var startsAtUtc = dto.StartsAtUtc is { } proposedTime ? AsUtc(proposedTime) : appointment.StartsAtUtc;
            var doctorId = dto.DoctorId?.Trim() ?? appointment.DoctorId;
            var doctorChanged = doctorId != appointment.DoctorId;
            if (doctorChanged || startsAtUtc != appointment.StartsAtUtc)
            {
                if (!canReschedule)
                    return Conflict(new { Message = "Only the reason can be edited for a visit that has started or is closed." });
                if (startsAtUtc <= now || startsAtUtc > DateTime.MaxValue.AddMinutes(-30))
                    return BadRequest(new { Message = "Choose a valid appointment time in the future." });

                if (doctorChanged)
                {
                    var doctor = await users.FindByIdAsync(doctorId);
                    if (doctor is null || !doctor.IsActive || !await users.IsInRoleAsync(doctor, "Doctor"))
                        return BadRequest(new { Message = "Choose an active doctor." });
                }
                if (await DoctorSlotTaken(doctorId, startsAtUtc, id))
                    return Conflict(new { Message = "This doctor is already booked for the selected time." });

                appointment.DoctorId = doctorId;
                appointment.StartsAtUtc = startsAtUtc;
                if (doctorChanged || !canManage) appointment.Status = "Requested";
            }

            appointment.Reason = dto.Reason.Trim();
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            return NoContent();
        }
        catch (Exception error) when (IsDeadlock(error))
        {
            return Conflict(new { Message = "The appointment schedule changed. Please try again." });
        }
    }

    [HttpPatch("appointments/{id:guid}/status")]
    [Authorize(Roles = PatientRoles)]
    public async Task<IActionResult> UpdateAppointment(Guid id, UpdateAppointmentStatusDto dto)
    {
        var appointment = await ActiveAppointments.FirstOrDefaultAsync(item => item.Id == id);
        if (appointment is null) return NotFound();
        var canManage = ManagesAppointment(appointment);
        if (!canManage)
        {
            if (!OwnsBooking(appointment)) return Forbid();
            if (dto.Status != "Cancelled") return BadRequest(new { Message = "Only the assigned doctor or an administrator can change this status." });
        }
        if (!new[] { "Requested", "Confirmed", "Completed", "Cancelled" }.Contains(dto.Status)) return BadRequest(new { Message = "Invalid appointment status." });
        if (appointment.Status is "Completed" or "Cancelled")
        {
            if (appointment.Status == dto.Status) return Ok(appointment);
            return Conflict(new { Message = "A completed or cancelled visit cannot be changed to another status." });
        }
        if (appointment.Status != dto.Status && (appointment.Status, dto.Status) is not
            (("Requested", "Confirmed") or ("Requested", "Cancelled") or ("Confirmed", "Completed") or ("Confirmed", "Cancelled")))
            return Conflict(new { Message = "This appointment status change is not allowed." });
        if (dto.Status == "Completed" && appointment.StartsAtUtc > DateTime.UtcNow)
            return BadRequest(new { Message = "Only appointments that have started can be marked completed." });

        var previousStatus = appointment.Status;
        var notes = canManage ? dto.Notes?.Trim() : null;
        var updated = await ActiveAppointments.Where(item => item.Id == id && item.Status == previousStatus &&
            item.StartsAtUtc == appointment.StartsAtUtc && item.DoctorId == appointment.DoctorId)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(item => item.Status, dto.Status)
                .SetProperty(item => item.Notes, item => notes ?? item.Notes));
        if (updated == 0)
            return Conflict(new { Message = "The appointment status changed. Refresh and try again." });

        appointment.Status = dto.Status;
        if (notes is not null) appointment.Notes = notes;
        return Ok(appointment);
    }

    [HttpDelete("appointments/{id:guid}")]
    [Authorize(Roles = PatientRoles)]
    public async Task<IActionResult> DeleteAppointment(Guid id)
    {
        var appointment = await ActiveAppointments.FirstOrDefaultAsync(item => item.Id == id);
        if (appointment is null) return NotFound();
        var now = DateTime.UtcNow;
        var canManage = ManagesAppointment(appointment);
        if (!canManage && !OwnsBooking(appointment)) return Forbid();
        if (appointment.Status is "Completed" or "Cancelled")
            return Conflict(new { Message = "Completed or cancelled appointments cannot be deleted." });
        if (!canManage && !CanReschedule(appointment, now)) return Forbid();

        var actorId = UserId;
        var updated = await ActiveAppointments.Where(item => item.Id == id && item.Status == appointment.Status &&
            item.DoctorId == appointment.DoctorId && item.StartsAtUtc == appointment.StartsAtUtc)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(item => item.DeletedAtUtc, now)
                .SetProperty(item => item.DeletedByUserId, actorId));
        return updated == 0 ? Conflict(new { Message = "The appointment changed. Refresh and try again." }) : NoContent();
    }

    [HttpGet("records")]
    [Authorize(Roles = PatientRoles)]
    public async Task<IActionResult> Records()
    {
        var query = ActiveRecords;
        if (!Is("Admin"))
        {
            var isDoctor = Is("Doctor");
            var isNurse = Is("Nurse");
            var now = DateTime.UtcNow;
            var doctorPatients = CompletedVisitPatientIds(now);
            var nurseAppointments = db.Appointments.Where(appointment =>
                appointment.BookedByUserId == UserId ||
                (appointment.ClinicId.HasValue && MyClinicIds.Contains(appointment.ClinicId.Value)))
                .Select(appointment => appointment.Id);

            query = query.Where(record => record.PatientId == UserId ||
                (isDoctor && doctorPatients.Contains(record.PatientId)) ||
                (isNurse && record.AppointmentId.HasValue && nurseAppointments.Contains(record.AppointmentId.Value)));
        }

        var records = from record in query
                      join patient in users.Users on record.PatientId equals patient.Id into patients
                      from patient in patients.DefaultIfEmpty()
                      orderby record.CreatedAtUtc descending
                      select new
                      {
                          record.Id, record.PatientId, record.DoctorId, record.AppointmentId, record.Title,
                          record.ClinicalNotes, record.CreatedAtUtc,
                          PatientName = patient == null ? null : patient.FirstName + " " + patient.LastName
                      };
        return Ok(await records.ToListAsync());
    }

    [HttpPost("records")]
    [Authorize(Roles = "Doctor,Admin")]
    public async Task<IActionResult> CreateRecord(CreateMedicalRecordDto dto)
    {
        var validation = await ValidateClinicalPatient(dto.PatientId);
        if (validation is not null) return validation;

        if (dto.AppointmentId is not null)
        {
            var appointment = await ActiveAppointments.FirstOrDefaultAsync(item => item.Id == dto.AppointmentId);
            if (appointment is null || appointment.PatientId != dto.PatientId) return BadRequest(new { Message = "Appointment does not belong to this patient." });
            if (!ManagesAppointment(appointment)) return Forbid();
            if (appointment.Status is not ("Confirmed" or "Completed") || appointment.StartsAtUtc > DateTime.UtcNow)
                return Conflict(new { Message = "Choose a completed appointment or a confirmed appointment that has started." });
        }
        var record = new MedicalRecord { PatientId = dto.PatientId, DoctorId = UserId, AppointmentId = dto.AppointmentId, Title = dto.Title.Trim(), ClinicalNotes = dto.ClinicalNotes.Trim() };
        db.MedicalRecords.Add(record); await db.SaveChangesAsync(); return Created($"api/clinical/records/{record.Id}", record);
    }

    [HttpPut("records/{id:guid}")]
    [Authorize(Roles = "Doctor,Admin")]
    public async Task<IActionResult> EditRecord(Guid id, EditMedicalRecordDto dto)
    {
        var record = await ActiveRecords.FirstOrDefaultAsync(item => item.Id == id);
        if (record is null) return NotFound();
        if (!await CanChangeRecord(record)) return Forbid();

        var title = dto.Title.Trim();
        var notes = dto.ClinicalNotes.Trim();
        var updated = await ActiveRecords.Where(item => item.Id == id).ExecuteUpdateAsync(setters => setters
            .SetProperty(item => item.Title, title)
            .SetProperty(item => item.ClinicalNotes, notes));
        return updated == 0 ? NotFound() : NoContent();
    }

    [HttpDelete("records/{id:guid}")]
    [Authorize(Roles = "Doctor,Admin")]
    public async Task<IActionResult> DeleteRecord(Guid id)
    {
        var record = await ActiveRecords.FirstOrDefaultAsync(item => item.Id == id);
        if (record is null) return NotFound();
        if (!await CanChangeRecord(record)) return Forbid();

        var now = DateTime.UtcNow;
        var actorId = UserId;
        var updated = await ActiveRecords.Where(item => item.Id == id).ExecuteUpdateAsync(setters => setters
            .SetProperty(item => item.DeletedAtUtc, now)
            .SetProperty(item => item.DeletedByUserId, actorId));
        return updated == 0 ? NotFound() : NoContent();
    }

    private IQueryable<Prescription> VisiblePrescriptions()
    {
        var query = ActivePrescriptions;
        if (!Is("Admin"))
        {
            var isDoctor = Is("Doctor");
            var isNurse = Is("Nurse");
            var clinicAppointments = db.Appointments.Where(appointment =>
                appointment.ClinicId.HasValue && MyClinicIds.Contains(appointment.ClinicId.Value)).Select(appointment => appointment.Id);
            var clinicRecords = db.MedicalRecords.Where(record =>
                record.AppointmentId.HasValue && clinicAppointments.Contains(record.AppointmentId.Value)).Select(record => record.Id);
            query = query.Where(prescription => prescription.PatientId == UserId ||
                (isDoctor && prescription.DoctorId == UserId) ||
                (isNurse && ((prescription.AppointmentId.HasValue && clinicAppointments.Contains(prescription.AppointmentId.Value)) ||
                    (!prescription.AppointmentId.HasValue && prescription.MedicalRecordId.HasValue && clinicRecords.Contains(prescription.MedicalRecordId.Value)))));
        }
        return query;
    }

    [HttpGet("prescriptions")]
    [Authorize(Roles = PatientRoles)]
    public async Task<IActionResult> Prescriptions()
    {
        var isAdmin = Is("Admin");
        var doctor = Is("Doctor");
        return Ok(await VisiblePrescriptions().OrderByDescending(prescription => prescription.IssuedAtUtc)
            .Select(prescription => new
            {
                prescription.Id, prescription.PatientId, prescription.DoctorId, prescription.MedicalRecordId, prescription.AppointmentId,
                prescription.Medication, prescription.Dosage, prescription.Instructions, prescription.AttachmentPath,
                prescription.IssuedAtUtc,
                CanEdit = (isAdmin || (doctor && prescription.DoctorId == UserId)) &&
                    !db.DeliveryRequests.Any(request => request.PrescriptionId == prescription.Id),
                CanDelete = (isAdmin || (doctor && prescription.DoctorId == UserId)) &&
                    !ActiveDeliveries.Any(request => request.PrescriptionId == prescription.Id &&
                        request.Status != "Cancelled" && request.Status != "Delivered")
            }).ToListAsync());
    }

    [HttpGet("prescriptions/{id:guid}/attachment")]
    [Authorize(Roles = PatientRoles)]
    public async Task<IActionResult> PrescriptionAttachment(Guid id)
    {
        var storedPath = await VisiblePrescriptions().Where(item => item.Id == id)
            .Select(item => item.AttachmentPath).FirstOrDefaultAsync();
        if (string.IsNullOrEmpty(storedPath)) return NotFound();

        var filename = Path.GetFileName(storedPath);
        var extension = Path.GetExtension(filename);
        if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(filename), "N", out _) ||
            !AttachmentTypes.TryGetValue(extension, out var contentType))
            return NotFound();

        var fullPath = Path.Combine(AttachmentDirectory, filename);
        if (!System.IO.File.Exists(fullPath))
        {
            // Earlier uploads used the application's original upload directory.
            var webRoot = environment.WebRootPath ?? Path.Combine(environment.ContentRootPath, "wwwroot");
            fullPath = Path.Combine(webRoot, "uploads", "prescriptions", filename);
        }
        if (!System.IO.File.Exists(fullPath)) return NotFound();

        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return PhysicalFile(fullPath, contentType, "prescription" + extension);
    }

    private async Task<IActionResult?> ValidatePrescriptionAppointment(Guid id, string patientId)
    {
        var appointment = await ActiveAppointments.FirstOrDefaultAsync(item => item.Id == id && item.PatientId == patientId);
        if (appointment is null)
            return BadRequest(new { Message = "Choose an appointment for this patient." });
        if (!ManagesAppointment(appointment)) return Forbid();
        if (appointment.Status != "Completed")
            return Conflict(new { Message = "Complete the appointment before linking a prescription." });

        return null;
    }

    [HttpPost("prescriptions")]
    [Authorize(Roles = "Doctor,Admin")]
    public async Task<IActionResult> CreatePrescription([FromForm] CreatePrescriptionDto dto, IFormFile? attachment)
    {
        var validation = await ValidateClinicalPatient(dto.PatientId);
        if (validation is not null) return validation;

        var appointmentId = dto.AppointmentId;
        if (appointmentId is { } selectedAppointment)
        {
            var error = await ValidatePrescriptionAppointment(selectedAppointment, dto.PatientId);
            if (error is not null) return error;
        }

        if (dto.MedicalRecordId is not null)
        {
            var record = await ActiveRecords.FirstOrDefaultAsync(item => item.Id == dto.MedicalRecordId);
            if (record is null || record.PatientId != dto.PatientId || (!Is("Admin") && record.DoctorId != UserId))
                return BadRequest(new { Message = "Invalid medical record." });
            if (record.AppointmentId is { } recordAppointment)
            {
                if (appointmentId.HasValue && appointmentId.Value != recordAppointment)
                    return BadRequest(new { Message = "The medical record belongs to a different appointment." });

                // Preserve the relationship for older clients that send only a medical record ID.
                if (!appointmentId.HasValue && await db.Appointments.AnyAsync(item =>
                    item.Id == recordAppointment && item.PatientId == dto.PatientId))
                    appointmentId = recordAppointment;
            }
        }
        string? filename = null;
        if (attachment is not null)
        {
            var extension = Path.GetExtension(attachment.FileName).ToLowerInvariant();
            if (attachment.Length is 0 or > 5 * 1024 * 1024 ||
                !AttachmentTypes.TryGetValue(extension, out var mimeType) ||
                !string.Equals(mimeType, attachment.ContentType, StringComparison.OrdinalIgnoreCase))
                return BadRequest(new { Message = "Attach a PDF or image up to 5 MB." });

            filename = $"{Guid.NewGuid():N}{extension}";
        }

        var prescription = new Prescription
        {
            PatientId = dto.PatientId, DoctorId = UserId, MedicalRecordId = dto.MedicalRecordId,
            AppointmentId = appointmentId, Medication = dto.Medication.Trim(), Dosage = dto.Dosage.Trim(),
            Instructions = dto.Instructions.Trim(), AttachmentPath = filename
        };
        string? writtenPath = null;
        try
        {
            if (attachment is not null && filename is not null)
            {
                Directory.CreateDirectory(AttachmentDirectory);
                writtenPath = Path.Combine(AttachmentDirectory, filename);
                await using var stream = new FileStream(writtenPath, FileMode.CreateNew, FileAccess.Write);
                await attachment.CopyToAsync(stream, HttpContext.RequestAborted);
            }
            db.Prescriptions.Add(prescription);
            await db.SaveChangesAsync();
        }
        catch
        {
            if (writtenPath is not null) System.IO.File.Delete(writtenPath);
            throw;
        }
        return Created($"/api/clinical/prescriptions/{prescription.Id}", prescription);
    }

    [HttpPut("prescriptions/{id:guid}")]
    [Authorize(Roles = "Doctor,Admin")]
    public async Task<IActionResult> EditPrescription(Guid id, EditPrescriptionDto dto)
    {
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var prescription = await ActivePrescriptions.FirstOrDefaultAsync(item => item.Id == id);
            if (prescription is null) return NotFound();
            if (!Is("Admin") && prescription.DoctorId != UserId) return Forbid();
            if (await db.DeliveryRequests.AnyAsync(order => order.PrescriptionId == id))
                return Conflict(new { Message = "This prescription already has a medicine order." });

            if (dto.AppointmentId is { } selectedAppointment && selectedAppointment != prescription.AppointmentId)
            {
                if (prescription.AppointmentId.HasValue)
                    return Conflict(new { Message = "This prescription is already linked to a visit." });

                var error = await ValidatePrescriptionAppointment(selectedAppointment, prescription.PatientId);
                if (error is not null) return error;
                if (await db.MedicalRecords.AnyAsync(record => record.Id == prescription.MedicalRecordId &&
                    record.AppointmentId.HasValue && record.AppointmentId.Value != selectedAppointment))
                    return BadRequest(new { Message = "The medical record belongs to a different appointment." });

                prescription.AppointmentId = selectedAppointment;
            }

            prescription.Medication = dto.Medication.Trim();
            prescription.Dosage = dto.Dosage.Trim();
            prescription.Instructions = dto.Instructions.Trim();
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            return NoContent();
        }
        catch (Exception error) when (IsDeadlock(error))
        {
            return Conflict(new { Message = "The prescription or an order changed. Refresh and try again." });
        }
    }

    [HttpDelete("prescriptions/{id:guid}")]
    [Authorize(Roles = "Doctor,Admin")]
    public async Task<IActionResult> DeletePrescription(Guid id)
    {
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var prescription = await ActivePrescriptions.FirstOrDefaultAsync(item => item.Id == id);
            if (prescription is null) return NotFound();
            if (!Is("Admin") && prescription.DoctorId != UserId) return Forbid();
            if (await ActiveDeliveries.AnyAsync(order => order.PrescriptionId == id &&
                order.Status != "Cancelled" && order.Status != "Delivered"))
                return Conflict(new { Message = "Finish or cancel the active orders before deleting this prescription." });

            prescription.DeletedAtUtc = DateTime.UtcNow;
            prescription.DeletedByUserId = UserId;
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            return NoContent();
        }
        catch (Exception error) when (IsDeadlock(error))
        {
            return Conflict(new { Message = "The prescription or an order changed. Refresh and try again." });
        }
    }

    [HttpPost("deliveries")]
    [Authorize(Roles = PatientRoles)]
    public async Task<IActionResult> RequestDelivery(CreateDeliveryRequestDto dto)
    {
        var pharmacy = await users.FindByIdAsync(dto.PharmacyId);
        if (pharmacy is null || !pharmacy.IsActive || !await users.IsInRoleAsync(pharmacy, "Pharmacy")) return BadRequest(new { Message = "Choose an active pharmacy." });
        var request = new DeliveryRequest { PrescriptionId = dto.PrescriptionId, PatientId = UserId, PharmacyId = dto.PharmacyId, DeliveryAddress = dto.DeliveryAddress.Trim() };
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead);
            if (!await ActivePrescriptions.AnyAsync(item => item.Id == dto.PrescriptionId && item.PatientId == UserId))
                return NotFound(new { Message = "Prescription not found." });
            db.DeliveryRequests.Add(request);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            return Created($"api/clinical/deliveries/{request.Id}", request);
        }
        catch (Exception error) when (IsDeadlock(error))
        {
            return Conflict(new { Message = "The prescription or an order changed. Refresh and try again." });
        }
    }

    [HttpGet("deliveries")]
    [Authorize(Roles = PatientRoles + ",Pharmacy")]
    public async Task<IActionResult> Deliveries()
    {
        var query = ActiveDeliveries;
        if (Is("Pharmacy")) query = query.Where(request => request.PharmacyId == UserId);
        else if (!Is("Admin")) query = query.Where(request => request.PatientId == UserId);

        var deliveries = from request in query
                         join prescription in db.Prescriptions on request.PrescriptionId equals prescription.Id into prescriptions
                         from prescription in prescriptions.DefaultIfEmpty()
                         orderby request.CreatedAtUtc descending
                         select new
                         {
                             request.Id, request.PrescriptionId, request.PatientId, request.PharmacyId,
                             request.DeliveryAddress, request.Status, request.CreatedAtUtc,
                             Medication = prescription == null ? null : prescription.Medication,
                             Dosage = prescription == null ? null : prescription.Dosage
                         };
        return Ok(await deliveries.ToListAsync());
    }

    [HttpPut("deliveries/{id:guid}")]
    [Authorize(Roles = PatientRoles)]
    public async Task<IActionResult> EditDelivery(Guid id, EditDeliveryDto dto)
    {
        var request = await ActiveDeliveries.FirstOrDefaultAsync(item => item.Id == id);
        if (request is null) return NotFound();
        if (!Is("Admin") && request.PatientId != UserId) return Forbid();

        var address = dto.DeliveryAddress.Trim();
        var updated = await ActiveDeliveries.Where(item => item.Id == id && item.Status == "Requested")
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.DeliveryAddress, address));
        return updated == 0 ? Conflict(new { Message = "Only pending delivery requests can be edited." }) : NoContent();
    }

    [HttpDelete("deliveries/{id:guid}")]
    [Authorize(Roles = PatientRoles)]
    public async Task<IActionResult> DeleteDelivery(Guid id)
    {
        var request = await ActiveDeliveries.FirstOrDefaultAsync(item => item.Id == id);
        if (request is null) return NotFound();
        if (!Is("Admin") && request.PatientId != UserId) return Forbid();
        if (request.Status is not ("Requested" or "Cancelled" or "Delivered"))
            return Conflict(new { Message = "Delivery requests in progress cannot be deleted." });

        var now = DateTime.UtcNow;
        var actorId = UserId;
        var updated = await ActiveDeliveries.Where(item => item.Id == id && item.Status == request.Status)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(item => item.DeletedAtUtc, now)
                .SetProperty(item => item.DeletedByUserId, actorId));
        return updated == 0 ? Conflict(new { Message = "The delivery request changed. Refresh and try again." }) : NoContent();
    }

    [HttpPatch("deliveries/{id:guid}/status")]
    [Authorize(Roles = "Pharmacy,Admin")]
    public async Task<IActionResult> UpdateDelivery(Guid id, UpdateDeliveryStatusDto dto)
    {
        var request = await ActiveDeliveries.FirstOrDefaultAsync(item => item.Id == id);
        if (request is null) return NotFound();
        if (Is("Pharmacy") && request.PharmacyId != UserId) return Forbid();
        var statuses = new[] { "Accepted", "Preparing", "OutForDelivery", "Delivered", "Cancelled" };
        if (!statuses.Contains(dto.Status)) return BadRequest(new { Message = "Invalid delivery status." });
        if (request.Status == dto.Status) return Ok(request);
        if (request.Status is "Delivered" or "Cancelled")
            return Conflict(new { Message = "Completed or cancelled orders cannot be reopened." });
        if (dto.Status != "Cancelled" && (request.Status, dto.Status) is not
            (("Requested", "Accepted") or ("Accepted", "Preparing") or ("Preparing", "OutForDelivery") or ("OutForDelivery", "Delivered")))
            return Conflict(new { Message = "Update the delivery to its next stage." });

        var updated = await ActiveDeliveries.Where(item => item.Id == id && item.Status == request.Status)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Status, dto.Status));
        if (updated == 0)
            return Conflict(new { Message = "The delivery request changed. Refresh and try again." });

        request.Status = dto.Status;
        return Ok(request);
    }

    [HttpPost("clinics")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> CreateClinic(CreateClinicDto dto) { var clinic = new Clinic { Name = dto.Name.Trim(), Address = dto.Address?.Trim() }; db.Set<Clinic>().Add(clinic); await db.SaveChangesAsync(); return Ok(clinic); }

    [HttpGet("clinics/{id:guid}/staff")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> ClinicStaff(Guid id)
    {
        if (!await db.Clinics.AnyAsync(clinic => clinic.Id == id)) return NotFound();

        var staff = from access in db.Set<ClinicStaffAccess>()
                    join nurse in users.Users on access.UserId equals nurse.Id
                    where access.ClinicId == id
                    orderby nurse.FirstName, nurse.LastName
                    select new { nurse.Id, nurse.FirstName, nurse.LastName, nurse.IsActive };
        return Ok(await staff.ToListAsync());
    }

    [HttpPost("clinics/{id:guid}/staff")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> AssignStaff(Guid id, AssignClinicStaffDto dto)
    {
        if (!await db.Clinics.AnyAsync(clinic => clinic.Id == id && clinic.IsActive)) return NotFound();
        if (dto.AccessLevel != "Read") return BadRequest(new { Message = "Choose read access for clinic history." });
        var nurse = await users.FindByIdAsync(dto.UserId);
        if (nurse is null || !nurse.IsActive || !await users.IsInRoleAsync(nurse, "Nurse"))
            return BadRequest(new { Message = "Choose an active nurse." });

        if (await db.Set<ClinicStaffAccess>().AnyAsync(item => item.ClinicId == id && item.UserId == nurse.Id))
            return NoContent();

        db.Set<ClinicStaffAccess>().Add(new ClinicStaffAccess { ClinicId = id, UserId = nurse.Id, AccessLevel = "Read" });
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException error) when (error.InnerException is SqlException { Number: 2601 or 2627 })
        {
            return NoContent();
        }
        return NoContent();
    }

    [HttpDelete("clinics/{id:guid}/staff/{userId}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> RevokeStaff(Guid id, string userId)
    {
        await db.Set<ClinicStaffAccess>().Where(item => item.ClinicId == id && item.UserId == userId)
            .ExecuteDeleteAsync();
        return NoContent();
    }
}
