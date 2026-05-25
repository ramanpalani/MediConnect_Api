using MediConnect.Application.DTOs;
using MediConnect.Core.Entities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MediConnect.Infrastructure.Interface
{
    public interface IUserRepository
    {
        Task<bool> EmailExistsAsync(string email);

        Task<ApplicationUser> CreateUserAsync(ApplicationUser user, string password);

        Task AddProfileAsync(UserProfile profile);

        Task AddToRoleAsync(ApplicationUser user, string role);

        Task<List<string>> GetRolesAsync(ApplicationUser user);
        Task<List<UserResponseDto>> GetAllUsersAsync();

        Task SaveChangesAsync();
    }
}
