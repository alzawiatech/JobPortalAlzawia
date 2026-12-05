
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using DubaiJobs.Data;
using DubaiJobs.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DubaiJobs.Controllers
{
    [Authorize]
    public class AccountController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IWebHostEnvironment _environment;

        private const long MaxResumeSize = 5 * 1024 * 1024;

        private static readonly string[] AllowedExtensions =
        {
            ".pdf", ".doc", ".docx"
        };

        public AccountController(
            ApplicationDbContext context,
            UserManager<ApplicationUser> userManager,
            IWebHostEnvironment environment)
        {
            _context = context;
            _userManager = userManager;
            _environment = environment;
        }

        // Returns the logged-in candidate's profile and CV viewing URL.
        [HttpGet]
        public async Task<IActionResult> GetProfile()
        {
            var userId = _userManager.GetUserId(User);

            var profile = await _context.CandidateProfiles
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.UserId == userId);

            if (profile == null)
                return Ok(new { exists = false });

            var resumePhysicalPath =
                GetResumePhysicalPath(profile.ResumePath);

            var hasResume =
                !string.IsNullOrEmpty(resumePhysicalPath) &&
                System.IO.File.Exists(resumePhysicalPath);

            return Ok(new
            {
                exists = true,
                firstName = profile.FirstName,
                lastName = profile.LastName,
                email = profile.Email,
                phone = profile.Phone,
                coverLetter = profile.CoverLetter,
                resumeFileName = profile.ResumeOriginalFileName,
                hasResume = hasResume,
                resumeUrl = hasResume
                    ? Url.Action(nameof(DownloadResume), "Account")
                    : null
            });
        }

        // Securely serves the logged-in user's own CV.
        [HttpGet]
        public async Task<IActionResult> DownloadResume()
        {
            var userId = _userManager.GetUserId(User);

            var profile = await _context.CandidateProfiles
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.UserId == userId);

            if (profile == null ||
                string.IsNullOrWhiteSpace(profile.ResumePath))
            {
                return NotFound("CV not found.");
            }

            var filePath = GetResumePhysicalPath(profile.ResumePath);

            if (string.IsNullOrEmpty(filePath) ||
                !System.IO.File.Exists(filePath))
            {
                return NotFound("CV file does not exist.");
            }

            var extension = Path.GetExtension(filePath)
                .ToLowerInvariant();

            if (!AllowedExtensions.Contains(extension))
                return BadRequest("Invalid CV file.");

            var contentType = extension switch
            {
                ".pdf" => "application/pdf",
                ".doc" => "application/msword",
                ".docx" =>
                    "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                _ => "application/octet-stream"
            };

            var originalFileName =
                Path.GetFileName(
                    profile.ResumeOriginalFileName ?? "Resume" + extension);

            Response.Headers["Content-Disposition"] =
                $"inline; filename*=UTF-8''{Uri.EscapeDataString(originalFileName)}";

            Response.Headers["X-Content-Type-Options"] = "nosniff";

            var stream = new FileStream(
                filePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                81920,
                useAsync: true);

            return File(stream, contentType);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(10 * 1024 * 1024)]
        public async Task<IActionResult> SaveProfile(
            [FromForm] string firstName,
            [FromForm] string lastName,
            [FromForm] string email,
            [FromForm] string phone,
            [FromForm] string coverLetter,
            [FromForm] IFormFile? resume)
        {
            var user = await _userManager.GetUserAsync(User);

            if (user == null)
                return Unauthorized();

            if (string.IsNullOrWhiteSpace(firstName) ||
                string.IsNullOrWhiteSpace(lastName))
            {
                return BadRequest(new
                {
                    message = "First name and last name are required."
                });
            }

            if (string.IsNullOrWhiteSpace(email) ||
                !new System.ComponentModel.DataAnnotations
                    .EmailAddressAttribute().IsValid(email))
            {
                return BadRequest(new
                {
                    message = "Please enter a valid email address."
                });
            }

            if (coverLetter?.Length > 2000)
            {
                return BadRequest(new
                {
                    message = "Cover letter cannot exceed 2000 characters."
                });
            }

            if (resume != null && resume.Length > 0)
            {
                var extension = Path.GetExtension(resume.FileName)
                    .ToLowerInvariant();

                if (!AllowedExtensions.Contains(extension))
                {
                    return BadRequest(new
                    {
                        message = "Only PDF, DOC and DOCX files are allowed."
                    });
                }

                if (resume.Length > MaxResumeSize)
                {
                    return BadRequest(new
                    {
                        message = "CV must not exceed 5 MB."
                    });
                }
            }

            var profile = await _context.CandidateProfiles
                .FirstOrDefaultAsync(p => p.UserId == user.Id);

            if (profile == null)
            {
                profile = new CandidateProfile
                {
                    UserId = user.Id
                };

                _context.CandidateProfiles.Add(profile);
            }

            string newFilePath = null;

            try
            {
                // Save a new CV only when the user uploads one.
                if (resume != null && resume.Length > 0)
                {
                    var folder = Path.Combine(
                        _environment.ContentRootPath,
                        "PrivateUploads",
                        "Resumes");

                    Directory.CreateDirectory(folder);

                    var extension = Path.GetExtension(resume.FileName)
                        .ToLowerInvariant();

                    var generatedName =
                        Guid.NewGuid().ToString("N") + extension;

                    newFilePath = Path.Combine(folder, generatedName);

                    await using (var stream = new FileStream(
                        newFilePath,
                        FileMode.CreateNew,
                        FileAccess.Write,
                        FileShare.None,
                        81920,
                        useAsync: true))
                    {
                        await resume.CopyToAsync(stream);
                    }

                    profile.ResumePath = generatedName;
                    profile.ResumeOriginalFileName =
                        Path.GetFileName(resume.FileName);
                }

                profile.FirstName = firstName.Trim();
                profile.LastName = lastName.Trim();
                profile.Email = email.Trim();
                profile.Phone = phone?.Trim();
                profile.CoverLetter = coverLetter?.Trim();
                profile.UpdatedAt = DateTime.UtcNow;

                // Keep Identity's basic contact details in sync.
                user.FirstName = profile.FirstName;
                user.LastName = profile.LastName;
                user.Email = profile.Email;
                user.UserName = profile.Email;
                user.PhoneNumber = profile.Phone;

                var identityResult =
                    await _userManager.UpdateAsync(user);

                if (!identityResult.Succeeded)
                {
                    if (newFilePath != null &&
                        System.IO.File.Exists(newFilePath))
                    {
                        System.IO.File.Delete(newFilePath);
                    }

                    return BadRequest(new
                    {
                        message = string.Join(
                            " ",
                            identityResult.Errors.Select(e => e.Description))
                    });
                }

                await _context.SaveChangesAsync();

                var resumePhysicalPath =
                    GetResumePhysicalPath(profile.ResumePath);

                var hasResume =
                    !string.IsNullOrEmpty(resumePhysicalPath) &&
                    System.IO.File.Exists(resumePhysicalPath);

                return Ok(new
                {
                    success = true,
                    message = "Profile saved successfully.",
                    resumeFileName = profile.ResumeOriginalFileName,
                    hasResume = hasResume,
                    resumeUrl = hasResume
                        ? Url.Action(nameof(DownloadResume), "Account")
                        : null
                });
            }
            catch
            {
                if (newFilePath != null &&
                    System.IO.File.Exists(newFilePath))
                {
                    System.IO.File.Delete(newFilePath);
                }

                return StatusCode(500, new
                {
                    message = "Could not save your profile. Please try again."
                });
            }
        }

        // Builds a safe physical path inside PrivateUploads/Resumes.
        private string GetResumePhysicalPath(string resumePath)
        {
            if (string.IsNullOrWhiteSpace(resumePath))
                return null;

            // Prevent directory traversal or arbitrary file access.
            if (resumePath.Contains('/') ||
                resumePath.Contains('\\') ||
                resumePath != Path.GetFileName(resumePath))
            {
                return null;
            }

            var extension = Path.GetExtension(resumePath)
                .ToLowerInvariant();

            if (!AllowedExtensions.Contains(extension))
                return null;

            var folder = Path.Combine(
                _environment.ContentRootPath,
                "PrivateUploads",
                "Resumes");

            return Path.Combine(folder, resumePath);
        }
    }
}
