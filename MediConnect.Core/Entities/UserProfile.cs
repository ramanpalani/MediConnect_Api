using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MediConnect.Core.Entities
{
    [Table("UserProfile")]
    public class UserProfile
    {
        [Key]
        [ForeignKey(nameof(User))]
        public string UserId { get; set; } = string.Empty;

        public DateTime? DateOfBirth { get; set; }

        [StringLength(10)]
        public string? Gender { get; set; }

        [StringLength(250)]
        public string? Address { get; set; }

        [StringLength(100)]
        public string? City { get; set; }

        [StringLength(100)]
        public string? State { get; set; }

        [StringLength(10)]
        public string? Pincode { get; set; }

        [Phone]
        public string? EmergencyMobileNumber { get; set; }

        public string? BloodGroup { get; set; }

        public string? PhotoUrl { get; set; }

        // Navigation
        public ApplicationUser User { get; set; } = default!;
    }
}
