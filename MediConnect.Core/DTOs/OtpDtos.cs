using System.ComponentModel.DataAnnotations;

namespace MediConnect.Application.DTOs;

public sealed class OtpRequest
{
    [Required, Phone] public string PhoneNumber { get; set; } = string.Empty;
}

public sealed class OtpVerifyRequest
{
    [Required, Phone] public string PhoneNumber { get; set; } = string.Empty;
    [Required, StringLength(10, MinimumLength = 4)] public string Code { get; set; } = string.Empty;
    [StringLength(100)] public string? FirstName { get; set; }
    [StringLength(100)] public string? LastName { get; set; }
}
