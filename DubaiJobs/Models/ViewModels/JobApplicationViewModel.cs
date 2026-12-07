
using DubaiJobs.Models;
using Microsoft.AspNetCore.Http;
using System.ComponentModel.DataAnnotations;

namespace DubaiJobs.ViewModels
{
    public class JobApplicationViewModel
    {
        public int JobId { get; set; }

        public PostJobs? Job { get; set; }

        [Required(ErrorMessage = "Please enter your first name.")]
        [StringLength(100)]
        public string FirstName { get; set; } = string.Empty;

        [Required(ErrorMessage = "Please enter your last name.")]
        [StringLength(100)]
        public string LastName { get; set; } = string.Empty;

        [Required(ErrorMessage = "Please enter your email address.")]
        [EmailAddress(ErrorMessage = "Please enter a valid email address.")]
        public string Email { get; set; } = string.Empty;

        [Phone(ErrorMessage = "Please enter a valid phone number.")]
        public string? Phone { get; set; }

      //  [Required(ErrorMessage = "Please enter your cover letter.")]
        [StringLength(
            2000,
            ErrorMessage = "Cover letter cannot exceed 2000 characters."
        )]
        public string? CoverLetter { get; set; } = string.Empty;

        public string? Source { get; set; }

        // Optional because the candidate may already have a saved CV.
        // The controller must check whether a saved CV exists
        // when no new file is uploaded.
        public IFormFile? Resume { get; set; }

        // Used to display the success panel.
        public bool IsSubmitted { get; set; } = false;

        public int? SubmittedApplicationId { get; set; }

        // Indicates whether the candidate already has a saved CV.
        public bool HasSavedResume { get; set; } = false;

        // Original filename of the saved CV, for display only.
        public string? SavedResumeFileName { get; set; }
    }
}
