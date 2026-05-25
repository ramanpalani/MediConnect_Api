using MediConnect.Application.DTOs;
using MediConnect.Core.Entities;
using System;
using AutoMapper;

namespace MediConnect.Application.Mappers
{
    public class Mappers : Profile
    {
        // Add a public constructor here:
        public Mappers()
        {
            // --- DTO to Entity Mappings ---
            // Example: Mapping RegisterRequestDto to ApplicationUser
            CreateMap<RegisterRequestDto, ApplicationUser>()
                .ForMember(dest => dest.UserName, opt => opt.MapFrom(src => src.Email)); // Map Email to UserName

            // --- Entity to DTO Mappings ---0
            // Example: Mapping Users to UserResponseDto
            // Assuming 'Users' is your ApplicationUser class, replace if different
            // Also, ensure UserResponseDto and the 'Roles' property exist if you're mapping them
            // CreateMap<Users, UserResponseDto>().ForMember(dest => dest.Roles, opt => opt.Ignore());
            // Assuming your user class is ApplicationUser and your DTO is UserResponseDto:
            CreateMap<ApplicationUser, UserResponseDto>(); // If no special mapping for Roles, this is fine
        }
    }

    // You still need to define RegisterRequestDto, ApplicationUser, and UserResponseDto
    // in their respective files and ensure correct 'using' directives.
}