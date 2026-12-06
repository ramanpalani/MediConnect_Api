using MediConnect.Application.DTOs;
using MediConnect.Core.Entities;
using MediConnect.Infrastructure.Data;
using MediConnect.Infrastructure.Interface;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MediConnect.Infrastructure.Repositories;

public class UserRepository : IUserRepository
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<ApplicationRoles> _roleManager;
    private readonly ApplicationDbContext _context;

    public UserRepository(UserManager<ApplicationUser> userManager, RoleManager<ApplicationRoles> roleManager, ApplicationDbContext context)
    {
        _userManager = userManager;
        _roleManager = roleManager;
        _context = context;
    }

    public async Task<bool> EmailExistsAsync(string email) => await _userManager.FindByEmailAsync(email) is not null;

    public async Task CreateAccountAsync(ApplicationUser user, UserProfile profile, string role, IReadOnlyList<ProfessionalCredential> credentials)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync();
        var result = await _userManager.CreateAsync(user);
        if (!result.Succeeded)
            throw new InvalidOperationException(string.Join(", ", result.Errors.Select(error => error.Description)));

        await AddToRoleAsync(user, role);
        profile.UserId = user.Id;
        await AddProfileAsync(profile);
        _context.ProfessionalCredentials.AddRange(credentials);
        await SaveChangesAsync();
        await transaction.CommitAsync();
    }

    public Task<List<ProfessionalCredential>> GetCredentialsAsync(string userId) =>
        _context.ProfessionalCredentials.AsNoTracking().Where(item => item.UserId == userId)
            .OrderBy(item => item.Authority).ThenBy(item => item.Number).ThenBy(item => item.LicenceForm).ToListAsync();

    public async Task ReplaceCredentialsAsync(string userId, IReadOnlyList<ProfessionalCredential> credentials)
    {
        await _context.ProfessionalCredentials.Where(item => item.UserId == userId).ExecuteDeleteAsync();
        _context.ProfessionalCredentials.AddRange(credentials);
    }

    public Task<ApplicationUser?> GetUserByIdAsync(string id) => _userManager.FindByIdAsync(id);

    public async Task AddProfileAsync(UserProfile profile) => await _context.UserProfiles.AddAsync(profile);

    public Task<UserProfile?> GetProfileAsync(string userId) => _context.UserProfiles.FirstOrDefaultAsync(profile => profile.UserId == userId);

    public async Task UpdateUserAsync(ApplicationUser user)
    {
        var result = await _userManager.UpdateAsync(user);
        if (!result.Succeeded)
            throw new InvalidOperationException(string.Join(", ", result.Errors.Select(error => error.Description)));
    }

    private async Task AddToRoleAsync(ApplicationUser user, string role)
    {
        if (!await _roleManager.RoleExistsAsync(role))
        {
            var createRoleResult = await _roleManager.CreateAsync(new ApplicationRoles { Name = role });
            if (!createRoleResult.Succeeded)
                throw new InvalidOperationException(string.Join(", ", createRoleResult.Errors.Select(error => error.Description)));
        }

        var addRoleResult = await _userManager.AddToRoleAsync(user, role);
        if (!addRoleResult.Succeeded)
            throw new InvalidOperationException(string.Join(", ", addRoleResult.Errors.Select(error => error.Description)));
    }

    public async Task<List<string>> GetRolesAsync(ApplicationUser user) => (await _userManager.GetRolesAsync(user)).ToList();

    public async Task<List<UserResponseDto>> GetAllUsersAsync(string? role = null, string? creatorId = null)
    {
        var query = _userManager.Users.AsNoTracking();
        if (creatorId is not null)
            query = query.Where(user => user.CreatedByUserId == creatorId);

        if (!string.IsNullOrWhiteSpace(role))
        {
            var normalizedRole = _roleManager.NormalizeKey(role);
            var members = from assignment in _context.UserRoles
                          join accountRole in _context.Roles on assignment.RoleId equals accountRole.Id
                          where accountRole.NormalizedName == normalizedRole
                          select assignment.UserId;
            query = query.Where(user => members.Contains(user.Id));
        }

        var profiles = _context.UserProfiles.AsNoTracking().Where(profile => creatorId == null);
        return await (from user in query
                      join profile in profiles on user.Id equals profile.UserId into userProfiles
                      from profile in userProfiles.DefaultIfEmpty()
                      orderby user.FirstName, user.LastName, user.Id
                      select new UserResponseDto
                      {
                          Id = user.Id,
                          FirstName = user.FirstName,
                          LastName = user.LastName,
                          Email = user.Email ?? string.Empty,
                          PhoneNumber = user.PhoneNumber ?? string.Empty,
                          Roles = (from assignment in _context.UserRoles
                                   join accountRole in _context.Roles on assignment.RoleId equals accountRole.Id
                                   where assignment.UserId == user.Id
                                   orderby accountRole.Name
                                   select accountRole.Name!).ToList(),
                          EmailConfirmed = user.EmailConfirmed,
                          IsActive = user.IsActive,
                          DateOfBirth = profile == null ? null : profile.DateOfBirth,
                          Gender = profile == null ? null : profile.Gender,
                          Address = profile == null ? null : profile.Address,
                          City = profile == null ? null : profile.City,
                          State = profile == null ? null : profile.State,
                          Pincode = profile == null ? null : profile.Pincode,
                          EmergencyMobileNumber = profile == null ? null : profile.EmergencyMobileNumber
                      }).ToListAsync();
    }

    public Task SaveChangesAsync() => _context.SaveChangesAsync();

}
