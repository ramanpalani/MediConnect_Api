using System.ComponentModel.DataAnnotations;

namespace MediConnect.Core.DTOs;

public record ProfessionalCredentialDto(
    [Required, StringLength(160)] string Authority,
    [Required, StringLength(80)] string Number,
    [StringLength(80)] string? NationalId,
    [StringLength(40)] string? LicenceForm,
    [StringLength(300)] string? PremisesAddress);
