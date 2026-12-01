
using System;
using System.ComponentModel.DataAnnotations;

namespace DubaiJobs.Models
{
    public class CandidateProfile
    {
        public int Id { get; set; }

        [Required]
        [StringLength(450)]
        public string UserId { get; set; } = string.Empty;

        [StringLength(100)]
        public string FirstName { get; set; } = string.Empty;

        [StringLength(100)]
        public string LastName { get; set; } = string.Empty;

        [Required]
        [EmailAddress]
        [StringLength(256)]
        public string Email { get; set; } = string.Empty;

        [Phone]
        [StringLength(30)]
        public string? Phone { get; set; }

        [StringLength(2000)]
        public string? CoverLetter { get; set; }

        // Store only the generated filename.
        public string? ResumePath { get; set; }

        [StringLength(255)]
        public string? ResumeOriginalFileName { get; set; }

        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }
}
