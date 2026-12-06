using MediConnect.Application.DTOs;
using MediConnect.Core.DTOs;

namespace MediConnect.Core.Interfaces;

public interface IUserService
{
    Task<UserResponseDto> CreateUserAsync(CreateUserDto dto, string creatorId);
    Task<List<UserResponseDto>> GetAllUsersAsync(string? role = null, string? creatorId = null);
    Task<UserResponseDto?> GetUserByIdAsync(string id);
    Task<UserResponseDto> UpdateUserAsync(string id, UpdateUserDto dto);
    Task DeactivateUserAsync(string id);
    Task ActivateUserAsync(string id);
}
