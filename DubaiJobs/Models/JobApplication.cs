
using System;
using System.ComponentModel.DataAnnotations;

namespace DubaiJobs.Models
{
    public class JobApplication
    {
        public int Id { get; set; }

        [Required]
        public string ApplicantId { get; set; } = string.Empty;

        public int JobId { get; set; }

        [Required]
        [StringLength(100)]
        public string FirstName { get; set; } = string.Empty;

        [Required]
        [StringLength(100)]
        public string LastName { get; set; } = string.Empty;

        [Required]
        [EmailAddress]
        public string Email { get; set; } = string.Empty;

        [Phone]
        public string? Phone { get; set; }

        [Required]
        public string ResumePath { get; set; } = string.Empty;

       // [Required]
        [StringLength(2000)]
        public string CoverLetter { get; set; } = string.Empty;

        [StringLength(100)]
        public string? Source { get; set; }

        [Required]
        [StringLength(50)]
        public string Status { get; set; } = "Under Review";

        public DateTime AppliedAt { get; set; } = DateTime.UtcNow;

        // Navigation properties
        public PostJobs? Job { get; set; }

        public ApplicationUser? Applicant { get; set; }
    }
}
