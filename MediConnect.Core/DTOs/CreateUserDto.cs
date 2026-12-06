using System.ComponentModel.DataAnnotations;

namespace MediConnect.Core.DTOs;

public class CreateUserDto
{
    [Required, StringLength(100)]
    public string FirstName { get; set; } = string.Empty;

    [Required, StringLength(100)]
    public string LastName { get; set; } = string.Empty;

    [Required, EmailAddress, StringLength(256)]
    public string Email { get; set; } = string.Empty;

    [Required]
    public string PhoneNumber { get; set; } = string.Empty;

    [Required, StringLength(50)]
    public string Role { get; set; } = string.Empty;

    public DateTime? DateOfBirth { get; set; }
    [StringLength(10)]
    public string? Gender { get; set; }
    [StringLength(250)]
    public string? Address { get; set; }
    [StringLength(100)]
    public string? City { get; set; }
    [StringLength(100)]
    public string? State { get; set; }
    [StringLength(10)]
    public string? Pincode { get; set; }
    public string? EmergencyMobileNumber { get; set; }
    public List<ProfessionalCredentialDto>? Credentials { get; set; }
}
