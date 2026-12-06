using MediConnect.Application.DTOs;
using MediConnect.Core.Entities;

namespace MediConnect.Infrastructure.Interface;

public interface IUserRepository
{
    Task<bool> EmailExistsAsync(string email);
    Task CreateAccountAsync(ApplicationUser user, UserProfile profile, string role, IReadOnlyList<ProfessionalCredential> credentials);
    Task<List<ProfessionalCredential>> GetCredentialsAsync(string userId);
    Task ReplaceCredentialsAsync(string userId, IReadOnlyList<ProfessionalCredential> credentials);
    Task<ApplicationUser?> GetUserByIdAsync(string id);
    Task AddProfileAsync(UserProfile profile);
    Task<UserProfile?> GetProfileAsync(string userId);
    Task UpdateUserAsync(ApplicationUser user);
    Task<List<string>> GetRolesAsync(ApplicationUser user);
    Task<List<UserResponseDto>> GetAllUsersAsync(string? role = null, string? creatorId = null);
    Task SaveChangesAsync();
}
