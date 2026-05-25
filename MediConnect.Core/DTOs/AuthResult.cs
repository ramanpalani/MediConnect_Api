using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MediConnect.Application.DTOs
{
    public class AuthResult
    {
        public bool Succeeded { get; set; }
        public string Message { get; set; }
        public IEnumerable<string> Errors { get; set; } // Use System.Collections.Generic
        public string Token { get; set; }
        public UserResponseDto User { get; set; }
        public IEnumerable<string> Roles { get; set; }

        public AuthResult()
        {
            Errors = new List<string>();
        }
    }
}
