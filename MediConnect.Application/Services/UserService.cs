using MediConnect.Application.DTOs;
using MediConnect.Core.DTOs;
using MediConnect.Core.Entities;
using MediConnect.Core.Interfaces;
using MediConnect.Infrastructure.Interface;

namespace MediConnect.Application.Services;

public class UserService : IUserService
{
    private readonly IUserRepository _repo;

    public UserService(IUserRepository repo) => _repo = repo;

    public async Task<UserResponseDto> CreateUserAsync(CreateUserDto dto, string creatorId)
    {
        if (await _repo.EmailExistsAsync(dto.Email.Trim()))
            throw new InvalidOperationException("An account with this email already exists.");

        var user = new ApplicationUser
        {
            FirstName = dto.FirstName.Trim(), LastName = dto.LastName.Trim(), Email = dto.Email.Trim(),
            UserName = dto.Email.Trim(), PhoneNumber = dto.PhoneNumber.Trim(), CreatedByUserId = creatorId,
        };
        var profile = CreateProfile(user.Id, dto.DateOfBirth, dto.Gender, dto.Address, dto.City, dto.State, dto.Pincode, dto.EmergencyMobileNumber);
        var credentials = ValidateCredentials(user.Id, dto.Role, dto.Credentials ?? [], required: true);
        await _repo.CreateAccountAsync(user, profile, dto.Role, credentials);
        return await GetRequiredUserAsync(user.Id);
    }

    public Task<List<UserResponseDto>> GetAllUsersAsync(string? role = null, string? creatorId = null) => _repo.GetAllUsersAsync(role, creatorId);

    public async Task<UserResponseDto?> GetUserByIdAsync(string id)
    {
        var user = await _repo.GetUserByIdAsync(id);
        return user is null ? null : await GetRequiredUserAsync(id);
    }

    public async Task<UserResponseDto> UpdateUserAsync(string id, UpdateUserDto dto)
    {
        var user = await _repo.GetUserByIdAsync(id) ?? throw new KeyNotFoundException("User not found.");
        List<ProfessionalCredential>? credentials = null;
        if (dto.Credentials is not null)
        {
            var roles = await _repo.GetRolesAsync(user);
            var role = roles.Count == 1 ? roles[0] : null;
            var hadCredentials = dto.Credentials.Count == 0 && (await _repo.GetCredentialsAsync(id)).Count > 0;
            credentials = ValidateCredentials(id, role, dto.Credentials, required: hadCredentials);
        }

        var email = dto.Email?.Trim();
        if (string.IsNullOrEmpty(email) && !string.IsNullOrEmpty(user.Email))
            throw new InvalidOperationException("Enter a valid email address.");
        if (!string.IsNullOrEmpty(email) && !string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase) &&
            await _repo.EmailExistsAsync(email))
            throw new InvalidOperationException("An account with this email already exists.");

        user.FirstName = dto.FirstName.Trim();
        user.LastName = dto.LastName.Trim();
        var phoneNumber = dto.PhoneNumber.Trim();
        if (string.IsNullOrEmpty(email) && user.PhoneNumber != phoneNumber)
            throw new InvalidOperationException("Add an email address before changing the sign-in phone number.");
        if (!string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase))
            user.EmailConfirmed = false;
        if (user.PhoneNumber != phoneNumber)
            user.PhoneNumberConfirmed = false;
        if (!string.IsNullOrEmpty(email))
        {
            user.Email = email;
            user.UserName = email;
        }
        user.PhoneNumber = phoneNumber;
        user.UpdatedAt = DateTime.UtcNow;
        await _repo.UpdateUserAsync(user);

        var profile = await _repo.GetProfileAsync(id);
        if (profile is null)
        {
            await _repo.AddProfileAsync(CreateProfile(id, dto.DateOfBirth, dto.Gender, dto.Address, dto.City, dto.State, dto.Pincode, dto.EmergencyMobileNumber));
        }
        else
        {
            profile.DateOfBirth = dto.DateOfBirth;
            profile.Gender = dto.Gender;
            profile.Address = dto.Address;
            profile.City = dto.City;
            profile.State = dto.State;
            profile.Pincode = dto.Pincode;
            profile.EmergencyMobileNumber = dto.EmergencyMobileNumber;
        }

        if (credentials is not null) await _repo.ReplaceCredentialsAsync(id, credentials);
        await _repo.SaveChangesAsync();
        return await GetRequiredUserAsync(id);
    }

    public async Task DeactivateUserAsync(string id)
    {
        var user = await _repo.GetUserByIdAsync(id) ?? throw new KeyNotFoundException("User not found.");
        user.IsActive = false;
        user.UpdatedAt = DateTime.UtcNow;
        await _repo.UpdateUserAsync(user);
    }

    public async Task ActivateUserAsync(string id)
    {
        var user = await _repo.GetUserByIdAsync(id) ?? throw new KeyNotFoundException("User not found.");
        user.IsActive = true;
        user.UpdatedAt = DateTime.UtcNow;
        await _repo.UpdateUserAsync(user);
    }

    private async Task<UserResponseDto> GetRequiredUserAsync(string id)
    {
        var user = await _repo.GetUserByIdAsync(id) ?? throw new KeyNotFoundException("User not found.");
        var roles = await _repo.GetRolesAsync(user);
        var profile = await _repo.GetProfileAsync(id);
        return new UserResponseDto
        {
            Id = user.Id, FirstName = user.FirstName, LastName = user.LastName, Email = user.Email ?? string.Empty,
            PhoneNumber = user.PhoneNumber ?? string.Empty, Roles = roles, EmailConfirmed = user.EmailConfirmed, IsActive = user.IsActive,
            Credentials = (await _repo.GetCredentialsAsync(id)).Select(item =>
                new ProfessionalCredentialDto(item.Authority, item.Number, item.NationalId, item.LicenceForm, item.PremisesAddress)).ToList(),
            DateOfBirth = profile?.DateOfBirth, Gender = profile?.Gender, Address = profile?.Address, City = profile?.City,
            State = profile?.State, Pincode = profile?.Pincode, EmergencyMobileNumber = profile?.EmergencyMobileNumber,
        };
    }

    private static List<ProfessionalCredential> ValidateCredentials(
        string userId, string? role, IReadOnlyList<ProfessionalCredentialDto> input, bool required)
    {
        if (role is not ("Doctor" or "Nurse" or "Pharmacy"))
        {
            if (input.Count != 0) throw new InvalidOperationException("This account type does not use professional credentials.");
            return [];
        }

        if (input.Count == 0)
        {
            if (required) throw new InvalidOperationException("Enter at least one professional credential.");
            return [];
        }

        var pharmacy = role == "Pharmacy";
        if (input.Count > 10) throw new InvalidOperationException("Enter up to ten professional credentials.");
        if (!pharmacy && input.Count != 1)
            throw new InvalidOperationException("Enter one council registration for this account.");

        var credentials = new List<ProfessionalCredential>();
        foreach (var entry in input)
        {
            if (entry is null || string.IsNullOrWhiteSpace(entry.Authority) || string.IsNullOrWhiteSpace(entry.Number))
                throw new InvalidOperationException("Enter the issuing authority and registration or licence number.");

            if (pharmacy && (string.IsNullOrWhiteSpace(entry.LicenceForm) || string.IsNullOrWhiteSpace(entry.PremisesAddress)))
                throw new InvalidOperationException("Enter the form type and licensed premises address for each pharmacy licence.");

            credentials.Add(new ProfessionalCredential
            {
                UserId = userId,
                Authority = entry.Authority.Trim(),
                Number = entry.Number.Trim(),
                NationalId = pharmacy ? null : Clean(entry.NationalId),
                LicenceForm = pharmacy ? Clean(entry.LicenceForm) : null,
                PremisesAddress = pharmacy ? Clean(entry.PremisesAddress) : null
            });
        }

        if (credentials.Select(item => (item.Authority.ToUpperInvariant(), item.Number.ToUpperInvariant(), item.LicenceForm?.ToUpperInvariant()))
            .Distinct().Count() != credentials.Count)
            throw new InvalidOperationException("Remove duplicate licence entries.");

        return credentials;
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static UserProfile CreateProfile(string userId, DateTime? dateOfBirth, string? gender, string? address, string? city, string? state, string? pincode, string? emergencyMobileNumber) => new()
    {
        UserId = userId, DateOfBirth = dateOfBirth, Gender = gender, Address = address, City = city, State = state,
        Pincode = pincode, EmergencyMobileNumber = emergencyMobileNumber,
    };
}
