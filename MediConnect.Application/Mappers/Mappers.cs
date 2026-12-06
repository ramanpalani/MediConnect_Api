using MediConnect.Application.DTOs;
using MediConnect.Core.Entities;

namespace MediConnect.Application.Mappers;

public static class Mappers
{
    public static ApplicationUser ToAccount(RegisterRequestDto request) => new()
    {
        Email = request.Email.Trim(),
        UserName = request.Email.Trim(),
        FirstName = request.FirstName.Trim(),
        LastName = request.LastName.Trim()
    };

    public static UserResponseDto ToResponse(ApplicationUser user) => new()
    {
        Id = user.Id,
        Email = user.Email ?? string.Empty,
        FirstName = user.FirstName,
        LastName = user.LastName,
        PhoneNumber = user.PhoneNumber ?? string.Empty,
        IsActive = user.IsActive,
        EmailConfirmed = user.EmailConfirmed
    };
}
