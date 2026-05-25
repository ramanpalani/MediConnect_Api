using MediConnect.Application.DTOs;
using MediConnect.Core.DTOs;
using MediConnect.Core.Entities;
using MediConnect.Core.Interfaces;
using MediConnect.Infrastructure.Interface;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MediConnect.Application.Services
{
    public class UserService : IUserService
    {
        private readonly IUserRepository _repo;

        public UserService(IUserRepository repo)
        {
            _repo = repo;
        }

        public async Task<UserResponseDto> CreateUserAsync(CreateUserDto dto)
        {
            if (await _repo.EmailExistsAsync(dto.Email))
                throw new Exception("Email already exists");

            var user = new ApplicationUser
            {
                FirstName = dto.FirstName,
                LastName = dto.LastName,
                Email = dto.Email,
                UserName = dto.Email,
                PhoneNumber = dto.PhoneNumber
            };

            user = await _repo.CreateUserAsync(user, dto.Password);

            var profile = new UserProfile
            {
                UserId = user.Id,
                DateOfBirth = dto.DateOfBirth,
                Gender = dto.Gender,
                Address = dto.Address,
                City = dto.City,
                State = dto.State,
                Pincode = dto.Pincode,
                EmergencyMobileNumber = dto.EmergencyMobileNumber
            };

            await _repo.AddProfileAsync(profile);

            await _repo.AddToRoleAsync(user, dto.Role);

            await _repo.SaveChangesAsync();

            var roles = await _repo.GetRolesAsync(user);

            return new UserResponseDto
            {
                Id = user.Id,
                Email = user.Email!,
                FirstName = user.FirstName,
                LastName = user.LastName,
                Roles = roles,
                EmailConfirmed = user.EmailConfirmed
            };
        }

        public async Task<List<UserResponseDto>> GetAllUsersAsync()
        {
            var users = await _repo.GetAllUsersAsync();
            return users;
        }
    }
}
