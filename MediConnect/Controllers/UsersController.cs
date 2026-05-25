using MediConnect.Core.DTOs;
using MediConnect.Core.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace MediConnect.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class UsersController : ControllerBase
    {
        private readonly IUserService _userService;

        public UsersController(IUserService userService)
        {
            this._userService = userService;
        }

        [HttpPost]
        public async Task<IActionResult> Create(CreateUserDto dto)
        {
            var result = await _userService.CreateUserAsync(dto);
            return Ok(result);
        }


        [Route("api/users")]
        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            var result = await _userService.GetAllUsersAsync();
            return Ok(result);
        }


        //// ✅ Get User by Id
        //// GET: api/users/{id}
        //[HttpGet("{id}")]
        //public async Task<IActionResult> GetById(string id)
        //{
        //    var result = await _userService.GetUserByIdAsync(id);

        //    if (result == null)
        //        return NotFound("User not found");

        //    return Ok(result);
        //}


        //// ✅ Update User
        //// PUT: api/users/{id}
        //[HttpPut("{id}")]
        //public async Task<IActionResult> Update(string id, UpdateUserDto dto)
        //{
        //    await _userService.UpdateUserAsync(id, dto);
        //    return Ok("User updated successfully");
        //}


        //// ✅ Soft Delete (Deactivate)
        //// DELETE: api/users/{id}
        //[HttpDelete("{id}")]
        //public async Task<IActionResult> Delete(string id)
        //{
        //    await _userService.DeleteUserAsync(id);
        //    return Ok("User deactivated successfully");
        //}
    }
}
