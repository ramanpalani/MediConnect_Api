using System.Security.Claims;
using MediConnect.Application.DTOs;
using MediConnect.Core.DTOs;
using MediConnect.Core.Interfaces;
using MediConnect.Core.Entities;
using MediConnect.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MediConnect.Controllers;

[ApiController]
[Route("api/[controller]")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Authorize]
public class UsersController : ControllerBase
{
    private readonly IUserService _userService;
    private readonly UserManager<ApplicationUser> _users;
    private readonly ApplicationDbContext _db;

    public UsersController(IUserService userService, UserManager<ApplicationUser> users, ApplicationDbContext db)
    {
        _userService = userService;
        _users = users;
        _db = db;
    }

    [HttpPost]
    [Authorize(Roles = "Admin,Doctor,Nurse")]
    public async Task<ActionResult<UserResponseDto>> Create([FromBody] CreateUserDto dto)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        var role = NormalizeDirectoryRole(dto.Role);
        if (role is null) return BadRequest(new { Message = "Choose a supported account role." });
        if (!CanCreateDirectoryAccount(role)) return Forbid();

        var creatorId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(creatorId)) return Unauthorized();
        dto.Role = role;

        try
        {
            var result = await _userService.CreateUserAsync(dto, creatorId);
            return CreatedAtAction(nameof(GetById), new { id = result.Id }, result);
        }
        catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
    }

    [HttpGet]
    [Authorize(Roles = "Admin,Doctor,Nurse")]
    public async Task<ActionResult<List<UserResponseDto>>> GetAll([FromQuery] string? role = null)
    {
        if (User.IsInRole("Admin"))
            return Ok(await _userService.GetAllUsersAsync(role));

        var directoryRole = NormalizeDirectoryRole(role);
        if (directoryRole is null || !CanCreateDirectoryAccount(directoryRole)) return Forbid();

        var creatorId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(creatorId)) return Unauthorized();
        return Ok(await _userService.GetAllUsersAsync(directoryRole, creatorId));
    }

    private static string? NormalizeDirectoryRole(string? role) => role?.Trim().ToUpperInvariant() switch
    {
        "DOCTOR" => "Doctor",
        "NURSE" => "Nurse",
        "PHARMACY" => "Pharmacy",
        "USER" => "User",
        _ => null
    };

    private bool CanCreateDirectoryAccount(string role) => role switch
    {
        "Doctor" or "Pharmacy" => User.IsInRole("Admin"),
        "Nurse" => User.IsInRole("Admin") || User.IsInRole("Doctor"),
        "User" => User.IsInRole("Admin") || User.IsInRole("Doctor") || User.IsInRole("Nurse"),
        _ => false
    };

    [HttpGet("stats")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Stats(CancellationToken cancellationToken)
    {
        var totals = await (from assignment in _db.UserRoles
                            join role in _db.Roles on assignment.RoleId equals role.Id
                            where role.Name == "Doctor" || role.Name == "Nurse" || role.Name == "User" || role.Name == "Pharmacy"
                            group assignment by role.Name! into category
                            select new { Role = category.Key, Total = category.Count() })
            .ToDictionaryAsync(item => item.Role, item => item.Total, cancellationToken);

        return Ok(new
        {
            Doctors = totals.GetValueOrDefault("Doctor"),
            Nurses = totals.GetValueOrDefault("Nurse"),
            Patients = totals.GetValueOrDefault("User"),
            Pharmacies = totals.GetValueOrDefault("Pharmacy")
        });
    }

    [HttpGet("{id}")]
    [Authorize(Roles = "Admin,Doctor,Nurse")]
    public async Task<ActionResult<UserResponseDto>> GetById(string id)
    {
        if (!User.IsInRole("Admin") && await FindOwnedAccount(id) is null) return NotFound();

        var user = await _userService.GetUserByIdAsync(id);
        return user is null ? NotFound(new { Message = "User not found." }) : Ok(user);
    }

    [HttpPut("{id}")]
    [Authorize(Roles = "Admin,Doctor,Nurse")]
    public async Task<ActionResult<UserResponseDto>> Update(string id, [FromBody] UpdateUserDto dto)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        if (!User.IsInRole("Admin"))
        {
            var account = await FindOwnedAccount(id);
            if (account is null) return NotFound();
            if (dto.Email != account.Email || dto.PhoneNumber != account.PhoneNumber)
                return BadRequest(new { Message = "Only an administrator can change account sign-in details." });
        }
        try
        {
            await using var transaction = await _db.Database.BeginTransactionAsync();
            var result = await _userService.UpdateUserAsync(id, dto);
            await transaction.CommitAsync();
            return Ok(result);
        }
        catch (KeyNotFoundException ex) { return NotFound(new { Message = ex.Message }); }
        catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
    }

    private async Task<ApplicationUser?> FindOwnedAccount(string id)
    {
        var creatorId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(creatorId)) return null;

        var account = await _users.FindByIdAsync(id);
        if (account is null || account.CreatedByUserId != creatorId) return null;

        var roles = await _users.GetRolesAsync(account);
        return roles.Count == 1 && CanCreateDirectoryAccount(roles[0]) ? account : null;
    }

    [HttpDelete("{id}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Deactivate(string id)
    {
        if (string.Equals(User.FindFirstValue(ClaimTypes.NameIdentifier), id, StringComparison.Ordinal))
            return BadRequest(new { Message = "You cannot deactivate your own account." });

        try
        {
            await _userService.DeactivateUserAsync(id);
            return NoContent();
        }
        catch (KeyNotFoundException ex) { return NotFound(new { Message = ex.Message }); }
    }

    [HttpPost("{id}/activate")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Activate(string id)
    {
        try
        {
            await _userService.ActivateUserAsync(id);
            return NoContent();
        }
        catch (KeyNotFoundException ex) { return NotFound(new { Message = ex.Message }); }
    }

    [HttpGet("me")]
    public async Task<ActionResult<UserResponseDto>> Me()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(id)) return Unauthorized();
        var user = await _userService.GetUserByIdAsync(id);
        return user is null ? NotFound(new { Message = "User not found." }) : Ok(user);
    }

    [HttpPut("me")]
    public async Task<ActionResult<UserResponseDto>> UpdateMe([FromBody] UpdateUserDto dto)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        if (dto.Credentials is not null) return Forbid();
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(id)) return Unauthorized();
        try
        {
            await using var transaction = await _db.Database.BeginTransactionAsync();
            var updated = await _userService.UpdateUserAsync(id, dto);
            await transaction.CommitAsync();
            return Ok(updated);
        }
        catch (KeyNotFoundException ex) { return NotFound(new { Message = ex.Message }); }
        catch (InvalidOperationException ex) { return BadRequest(new { Message = ex.Message }); }
    }
}
