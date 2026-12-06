using System.ComponentModel.DataAnnotations;

namespace MediConnect.Core.Entities;

public sealed class ProfessionalCredential
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string UserId { get; set; } = string.Empty;
    [MaxLength(160)] public string Authority { get; set; } = string.Empty;
    [MaxLength(80)] public string Number { get; set; } = string.Empty;
    [MaxLength(80)] public string? NationalId { get; set; }
    [MaxLength(40)] public string? LicenceForm { get; set; }
    [MaxLength(300)] public string? PremisesAddress { get; set; }
}
