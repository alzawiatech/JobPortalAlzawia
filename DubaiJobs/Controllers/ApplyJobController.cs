
using System;
using System.Text;
using System.Net;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using DubaiJobs.Data;
using DubaiJobs.Models;
using DubaiJobs.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DubaiJobs.Controllers
{
    [Authorize]
    public class ApplyJobController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IWebHostEnvironment _environment;
        private readonly ILogger<ApplyJobController> _logger;

        private const long MaxResumeSize = 5 * 1024 * 1024;

        private const int MaxCoverLetterLength = 2000;

        // 7 to 15 digits. Allows spaces, brackets, hyphens and a leading +.
        private const string PhonePattern =
            @"^\+?(?:[\s\-\(\)]*[0-9]){7,15}[\s\-\(\)]*$";

        private static readonly string[] AllowedExtensions =
        {
            ".pdf",
            ".doc",
            ".docx"
        };

        private const string ApplyView =
            "~/Views/Home/ApplyJobs.cshtml";

        private const string ApplicationsView =
            "~/Views/Home/MyApplications.cshtml";

        public ApplyJobController(
            ApplicationDbContext context,
            UserManager<ApplicationUser> userManager,
            IWebHostEnvironment environment,
            ILogger<ApplyJobController> logger)
        {
            _context = context;
            _userManager = userManager;
            _environment = environment;
            _logger = logger;
        }

        // GET: /ApplyJob/Apply?jobId=1
        [HttpGet]
        public async Task<IActionResult> Apply(int jobId)
        {
            var job = await _context.PostJobs
                .AsNoTracking()
                .FirstOrDefaultAsync(j =>
                    j.Id == jobId &&
                    j.Status == "Active");

            if (job == null)
            {
                return NotFound(
                    "Job not found or no longer available.");
            }

            var user = await _userManager.GetUserAsync(User);

            if (user == null)
            {
                return Challenge();
            }

            var profile = await _context.CandidateProfiles
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.UserId == user.Id);

            var hasSavedResume = HasValidSavedResume(profile);

            var model = new JobApplicationViewModel
            {
                JobId = job.Id,
                Job = job,

                FirstName = profile?.FirstName ?? user.FirstName ?? string.Empty,
                LastName = profile?.LastName ?? user.LastName ?? string.Empty,
                Email = profile?.Email ?? user.Email ?? string.Empty,
                Phone = profile?.Phone ?? user.PhoneNumber,
                CoverLetter = profile?.CoverLetter ?? string.Empty,

                HasSavedResume = hasSavedResume,

                SavedResumeFileName = hasSavedResume
                    ? profile?.ResumeOriginalFileName
                    : null
            };

            return View(ApplyView, model);
        }

        // POST: /ApplyJob/Apply
        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(10 * 1024 * 1024)]
        public async Task<IActionResult> Apply(
            JobApplicationViewModel model)
        {
            var user = await _userManager.GetUserAsync(User);

            if (user == null)
            {
                return Challenge();
            }

            var job = await _context.PostJobs
                .FirstOrDefaultAsync(j =>
                    j.Id == model.JobId &&
                    j.Status == "Active");

            if (job == null)
            {
                return NotFound(
                    "This job is no longer available.");
            }

            // Load the candidate's saved profile.
            var profile = await _context.CandidateProfiles
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.UserId == user.Id);

            // Reload job and saved CV information for the view.
            model.Job = job;
            model.IsSubmitted = false;

            SetSavedResumeInformation(model, profile);

            // Contact number is mandatory.
            if (string.IsNullOrWhiteSpace(model.Phone))
            {
                AddErrorIfNone(
                    nameof(model.Phone),
                    "Phone number is required.");
            }
            else if (!Regex.IsMatch(model.Phone.Trim(), PhonePattern))
            {
                AddErrorIfNone(
                    nameof(model.Phone),
                    "Enter a valid phone number (7 to 15 digits).");
            }

            // The cover letter arrives as formatted HTML from the editor.
            var coverLength =
                CoverLetterHtml.TextLength(model.CoverLetter);

            if (coverLength == 0)
            {
                AddErrorIfNone(
                    nameof(model.CoverLetter),
                    "Cover letter is required.");
            }
            else if (coverLength > MaxCoverLetterLength)
            {
                AddErrorIfNone(
                    nameof(model.CoverLetter),
                    "Cover letter must not exceed 2000 characters.");
            }

            // Remove unsafe HTML before it is saved or shown again.
            model.CoverLetter = coverLength == 0
                ? string.Empty
                : CoverLetterHtml.Clean(model.CoverLetter);

            ModelState.SetModelValue(
                nameof(model.CoverLetter),
                new ValueProviderResult(model.CoverLetter));

            // Check whether the user has already applied.
            var alreadyApplied = await _context.JobApplications
                .AnyAsync(a =>
                    a.ApplicantId == user.Id &&
                    a.JobId == job.Id);

            if (alreadyApplied)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "You have already applied for this job.");

                return View(ApplyView, model);
            }

            // Determine whether the candidate has uploaded a new CV.
            bool hasNewResume =
                model.Resume != null &&
                model.Resume.Length > 0;

            bool hasSavedResume =
                HasValidSavedResume(profile);

            // Validate a newly uploaded CV.
            if (hasNewResume)
            {
                var extension = Path.GetExtension(
                    model.Resume!.FileName)?.ToLowerInvariant();

                if (string.IsNullOrWhiteSpace(extension) ||
                    !AllowedExtensions.Contains(extension))
                {
                    ModelState.AddModelError(
                        nameof(model.Resume),
                        "Only PDF, DOC and DOCX files are allowed.");
                }

                if (model.Resume.Length > MaxResumeSize)
                {
                    ModelState.AddModelError(
                        nameof(model.Resume),
                        "Your CV must not exceed 5 MB.");
                }
            }
            else if (!hasSavedResume)
            {
                // No new CV and no saved CV.
                ModelState.AddModelError(
                    nameof(model.Resume),
                    "Please upload your CV or save one in your profile.");
            }

            // Return the form if validation fails.
            if (!ModelState.IsValid)
            {
                return View(ApplyView, model);
            }

            // Save resumes outside wwwroot.
            var uploadFolder = Path.Combine(
                _environment.ContentRootPath,
                "PrivateUploads",
                "Resumes");

            string savedFileName = null;
            string filePath = null;

            try
            {
                Directory.CreateDirectory(uploadFolder);

                if (hasNewResume)
                {
                    // Save the newly uploaded CV for this application.
                    var extension = Path.GetExtension(
                        model.Resume!.FileName).ToLowerInvariant();

                    savedFileName =
                        Guid.NewGuid().ToString("N") + extension;

                    filePath = Path.Combine(
                        uploadFolder,
                        savedFileName);

                    await using (var stream = new FileStream(
                        filePath,
                        FileMode.CreateNew,
                        FileAccess.Write,
                        FileShare.None,
                        81920,
                        useAsync: true))
                    {
                        await model.Resume.CopyToAsync(stream);
                    }
                }
                else
                {
                    // Reuse the candidate's saved CV.
                    savedFileName = profile!.ResumePath;
                }

                // Create the application record.
                var application = new JobApplication
                {
                    ApplicantId = user.Id,
                    JobId = job.Id,

                    FirstName = model.FirstName,
                    LastName = model.LastName,
                    Email = model.Email,
                    Phone = model.Phone,

                    ResumePath = savedFileName!,
                    CoverLetter = model.CoverLetter,
                    Source = model.Source,

                    Status = "Under Review",
                    AppliedAt = DateTime.UtcNow,

                    Job = job
                };

                _context.JobApplications.Add(application);

                // Increase applicant count.
                job.Applicants++;

                await _context.SaveChangesAsync();

                _logger.LogInformation(
                    "Application submitted by user {UserId} for job {JobId}.",
                    user.Id,
                    job.Id);

                // Show success panel on the same page.
                model.IsSubmitted = true;
                model.SubmittedApplicationId = application.Id;
                model.Job = job;

                // Clear the uploaded file from the view model.
                model.Resume = null;

                ModelState.Clear();

                return View(ApplyView, model);
            }
            catch (DbUpdateException ex)
            {
                _logger.LogError(
                    ex,
                    "Database error while saving application for job {JobId}.",
                    job.Id);

                DeleteUploadedFile(filePath);

                ModelState.AddModelError(
                    string.Empty,
                    "Your application could not be saved. " +
                    "Please check whether you have already applied and try again.");

                SetSavedResumeInformation(model, profile);

                return View(ApplyView, model);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error while submitting application for job {JobId}.",
                    job.Id);

                DeleteUploadedFile(filePath);

                ModelState.AddModelError(
                    string.Empty,
                    "An unexpected error occurred while submitting your application. " +
                    "Please try again.");

                SetSavedResumeInformation(model, profile);

                return View(ApplyView, model);
            }
        }

        // Check whether the candidate has a valid saved CV.
        private bool HasValidSavedResume(CandidateProfile? profile)
        {
            if (profile == null ||
                string.IsNullOrWhiteSpace(profile.ResumePath))
            {
                return false;
            }

            // Only allow a filename, not a path supplied by a user.
            var fileName = profile.ResumePath;

            if (fileName != Path.GetFileName(fileName))
            {
                return false;
            }

            var extension = Path.GetExtension(fileName)
                .ToLowerInvariant();

            if (!AllowedExtensions.Contains(extension))
            {
                return false;
            }

            var filePath = Path.Combine(
                _environment.ContentRootPath,
                "PrivateUploads",
                "Resumes",
                fileName);

            return System.IO.File.Exists(filePath);
        }

        // Populate saved CV details for the Apply view.
        private void SetSavedResumeInformation(
            JobApplicationViewModel model,
            CandidateProfile? profile)
        {
            model.HasSavedResume = HasValidSavedResume(profile);

            model.SavedResumeFileName = model.HasSavedResume
                ? profile?.ResumeOriginalFileName
                : null;
        }

        // Delete newly uploaded CV if saving the application fails.
        private void DeleteUploadedFile(string? filePath)
        {
            if (!string.IsNullOrWhiteSpace(filePath) &&
                System.IO.File.Exists(filePath))
            {
                try
                {
                    System.IO.File.Delete(filePath);
                }
                catch (Exception ex)
                {
                    _logger.LogError(
                        ex,
                        "Could not delete uploaded resume.");
                }
            }
        }

        // Add a message only if the field does not already have one.
        private void AddErrorIfNone(string key, string message)
        {
            if (ModelState.GetFieldValidationState(key) !=
                ModelValidationState.Invalid)
            {
                ModelState.AddModelError(key, message);
            }
        }

        // GET: /ApplyJob/ViewMyResume
        // Shows the logged-in user's own saved CV.
        // No id or file name is accepted from the URL.
        [HttpGet]
        public async Task<IActionResult> ViewMyResume()
        {
            var userId = _userManager.GetUserId(User);

            if (string.IsNullOrEmpty(userId))
            {
                return Challenge();
            }

            var profile = await _context.CandidateProfiles
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.UserId == userId);

            if (!HasValidSavedResume(profile))
            {
                return NotFound("No saved CV was found.");
            }

            var fileName = profile!.ResumePath;

            var extension = Path.GetExtension(fileName)
                .ToLowerInvariant();

            var filePath = Path.Combine(
                _environment.ContentRootPath,
                "PrivateUploads",
                "Resumes",
                fileName);

            Response.Headers["Cache-Control"] = "no-store";
            Response.Headers["X-Content-Type-Options"] = "nosniff";

            // PDF opens in the browser.
            if (extension == ".pdf")
            {
                Response.Headers["Content-Disposition"] =
                    "inline; filename=\"My-CV.pdf\"";

                return PhysicalFile(filePath, "application/pdf");
            }

            // Browsers cannot display Word files, so they are downloaded.
            var contentType = extension == ".docx"
                ? "application/vnd.openxmlformats-officedocument.wordprocessingml.document"
                : "application/msword";

            return PhysicalFile(filePath, contentType, "My-CV" + extension);
        }

        // GET: /ApplyJob/MyApplications
        [HttpGet]
        public async Task<IActionResult> MyApplications()
        {
            var userId = _userManager.GetUserId(User);

            var applications = await _context.JobApplications
                .AsNoTracking()
                .Include(a => a.Job)
                .Where(a => a.ApplicantId == userId)
                .OrderByDescending(a => a.AppliedAt)
                .ToListAsync();

            return View(ApplicationsView, applications);
        }

        // GET: /ApplyJob/MyApplicationsJson
        [HttpGet]
        public async Task<IActionResult> MyApplicationsJson()
        {
            var userId = _userManager.GetUserId(User);

            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized();
            }

            var applications = await _context.JobApplications
                .AsNoTracking()
                .Where(a => a.ApplicantId == userId)
                .OrderByDescending(a => a.AppliedAt)
                .Select(a => new
                {
                    applicationId = a.Id,
                    jobId = a.JobId,

                    jobTitle = a.Job.JobTitle,
                    companyName = a.Job.CompanyName,
                    location = a.Job.Location,

                    employmentType = a.Job.EmploymentType,
                    workplace = a.Job.Workplace,

                    appliedAt = a.AppliedAt,
                    status = a.Status
                })
                .ToListAsync();

            return Json(applications);
        }

        // GET: /ApplyJob/ApplicantsJson?jobId=1
        [HttpGet]
        public async Task<IActionResult> ApplicantsJson(int jobId)
        {
            var employerId = _userManager.GetUserId(User);

            if (string.IsNullOrEmpty(employerId))
            {
                return Unauthorized();
            }

            // Make sure this job belongs to the logged-in employer.
            var job = await _context.PostJobs
                .AsNoTracking()
                .FirstOrDefaultAsync(j =>
                    j.Id == jobId &&
                    j.EmployerId == employerId);

            if (job == null)
            {
                return NotFound(new
                {
                    message = "Job not found or you do not have permission to view its applicants."
                });
            }

            var applicants = await _context.JobApplications
                .AsNoTracking()
                .Where(a => a.JobId == jobId)
                .OrderByDescending(a => a.AppliedAt)
                .Select(a => new
                {
                    id = a.Id,
                    name = a.FirstName + " " + a.LastName,
                    email = a.Email,
                    phone = a.Phone,
                    coverLetter = a.CoverLetter,
                    source = a.Source,
                    appliedAt = a.AppliedAt,
                    status = a.Status
                })
                .ToListAsync();

            // coverLetter stays readable plain text for the existing page.
            // coverLetterHtml is the safe formatted version.
            var result = applicants.Select(a => new
            {
                a.id,
                a.name,
                a.email,
                a.phone,
                coverLetter = CoverLetterHtml.ToPlainText(a.coverLetter),
                coverLetterHtml = CoverLetterHtml.Clean(a.coverLetter),
                a.source,
                a.appliedAt,
                a.status
            });

            return Json(result);
        }

        // POST: /ApplyJob/UpdateApplicantStatus
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateApplicantStatus(
            int applicationId,
            string status)
        {
            var employerId = _userManager.GetUserId(User);

            if (string.IsNullOrEmpty(employerId))
            {
                return Unauthorized();
            }

            if (status != "Shortlisted" && status != "Rejected")
            {
                return BadRequest(new
                {
                    message = "Invalid applicant status."
                });
            }

            // Only allow an employer to update applications
            // belonging to one of their own jobs.
            var application = await _context.JobApplications
                .Include(a => a.Job)
                .FirstOrDefaultAsync(a =>
                    a.Id == applicationId &&
                    a.Job.EmployerId == employerId);

            if (application == null)
            {
                return NotFound(new
                {
                    message = "Application not found or access denied."
                });
            }

            application.Status = status;

            await _context.SaveChangesAsync();

            return Json(new
            {
                success = true,
                applicationId = application.Id,
                status = application.Status
            });
        }

        // GET: /ApplyJob/Resume?applicationId=1
        [HttpGet]
        public async Task<IActionResult> Resume(
            int applicationId,
            bool download = false)
        {
            var employerId = _userManager.GetUserId(User);

            if (string.IsNullOrEmpty(employerId))
            {
                return Unauthorized();
            }

            var application = await _context.JobApplications
                .AsNoTracking()
                .Include(a => a.Job)
                .FirstOrDefaultAsync(a =>
                    a.Id == applicationId &&
                    a.Job.EmployerId == employerId);

            if (application == null)
            {
                return NotFound(
                    "Application not found or access denied.");
            }

            var fileName = application.ResumePath;

            if (string.IsNullOrWhiteSpace(fileName) ||
                fileName != Path.GetFileName(fileName))
            {
                return NotFound("Resume not found.");
            }

            var extension = Path.GetExtension(fileName)
                .ToLowerInvariant();

            var contentType = extension switch
            {
                ".pdf" => "application/pdf",
                ".doc" => "application/msword",
                ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                _ => null
            };

            if (contentType == null)
            {
                return BadRequest("Unsupported resume file type.");
            }

            var filePath = Path.Combine(
                _environment.ContentRootPath,
                "PrivateUploads",
                "Resumes",
                fileName);

            if (!System.IO.File.Exists(filePath))
            {
                return NotFound("Resume file does not exist.");
            }

            if (download)
            {
                return PhysicalFile(
                    filePath,
                    contentType,
                    fileName);
            }

            Response.Headers["Content-Disposition"] =
                $"inline; filename=\"{fileName}\"";

            return PhysicalFile(filePath, contentType);
        }
    }

    // Cover letter formatting. No extra NuGet package is needed.
    // Clean() builds new HTML: only the tags below are created,
    // and everything else is encoded so the browser shows it as text.
    public static class CoverLetterHtml
    {
        private static readonly Regex AllowedTag = new Regex(
            @"<(?<close>/?)(?<name>p|br|strong|em|u|h2|h3|ol|ul|li)(?<attrs>(?:\s[^<>]*)?)/?>",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex Alignment = new Regex(
            @"text-align\s*:\s*(?<value>left|center|right|justify)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // Editor output always starts with one of these tags.
        private static readonly Regex EditorHtml = new Regex(
            @"^\s*<(p|h2|h3|ol|ul)[\s>]",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // Safe HTML, for saving and for Html.Raw.
        public static string Clean(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            // Plain text (older letters): keep the line breaks.
            if (!EditorHtml.IsMatch(value))
            {
                return "<p>" + WebUtility.HtmlEncode(value.Trim())
                    .Replace("\r\n", "\n")
                    .Replace("\n", "<br>") + "</p>";
            }

            var output = new StringBuilder();
            var openTags = new Stack<string>();
            var position = 0;

            foreach (Match match in AllowedTag.Matches(value))
            {
                AppendText(output, value.Substring(position, match.Index - position));
                position = match.Index + match.Length;

                var name = match.Groups["name"].Value.ToLowerInvariant();
                var closing = match.Groups["close"].Value == "/";

                if (name == "br")
                {
                    output.Append("<br>");
                }
                else if (!closing)
                {
                    var align = Alignment.Match(match.Groups["attrs"].Value);

                    output.Append('<').Append(name);

                    if (align.Success)
                    {
                        output.Append(" style=\"text-align: ")
                              .Append(align.Groups["value"].Value.ToLowerInvariant())
                              .Append(";\"");
                    }

                    output.Append('>');
                    openTags.Push(name);
                }
                else if (openTags.Contains(name))
                {
                    string open;
                    do
                    {
                        open = openTags.Pop();
                        output.Append("</").Append(open).Append('>');
                    }
                    while (open != name);
                }
            }

            AppendText(output, value.Substring(position));

            // Close anything left open so it cannot break the page layout.
            while (openTags.Count > 0)
            {
                output.Append("</").Append(openTags.Pop()).Append('>');
            }

            return output.ToString();
        }

        // Readable text without any tags.
        public static string ToPlainText(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            if (!EditorHtml.IsMatch(value))
            {
                return value.Trim();
            }

            var text = Clean(value).Replace("<br></", "</").Replace("<br>", "\n");
            text = Regex.Replace(text, @"<li[^>]*>", "• ");
            text = Regex.Replace(text, @"</(p|h2|h3|li)>", "\n");
            text = Regex.Replace(text, @"<[^>]+>", string.Empty);

            return WebUtility.HtmlDecode(text).Trim();
        }

        // Number of characters the candidate typed (tags are not counted).
        public static int TextLength(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return 0;
            }

            if (!EditorHtml.IsMatch(value))
            {
                return value.Replace("\r\n", "\n").Trim().Length;
            }

            var text = Regex.Replace(Clean(value), @"<[^>]+>", string.Empty);

            return WebUtility.HtmlDecode(text).Trim().Length;
        }

        private static void AppendText(StringBuilder output, string text)
        {
            output.Append(WebUtility.HtmlEncode(WebUtility.HtmlDecode(text)));
        }
    }
}
