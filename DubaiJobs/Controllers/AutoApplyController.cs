using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using DubaiJobs.Data;
using DubaiJobs.Models;
using DubaiJobs.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System.Security.Claims;

namespace DubaiJobs.Controllers
{
    public class AutoApplyOrderRequest
    {
        [Required] public string PlanKey { get; set; } = string.Empty;

        [Required] public List<string> Countries { get; set; } = new();

        [Required, StringLength(100)]
        public string FullName { get; set; } = string.Empty;

        [Required, EmailAddress, StringLength(254)]
        public string Email { get; set; } = string.Empty;

        [Required, StringLength(20)]
        [RegularExpression(@"^\+?(?:[\s\-\(\)]*[0-9]){7,15}[\s\-\(\)]*$",
            ErrorMessage = "Enter a valid phone number.")]
        public string Phone { get; set; } = string.Empty;

        // "saved" (profile CV) or "upload" (new file)
        [Required] public string ResumeChoice { get; set; } = string.Empty;

        public IFormFile? Resume { get; set; }
    }

    [AllowAnonymous]
    public class AutoApplyController : Controller
    {
        // Prices and limits are decided HERE, never by the browser.
        // If you change a plan, change the page too.
        private static readonly Dictionary<string, (string Name, int Price, int MaxCountries)> Plans = new()
        {
            ["starter"] = ("Starter (1 Month)", 299, 2),
            ["growth"] = ("Growth (3 Months)", 799, 6),
            ["pro"] = ("Global Pro (6 Months)", 1399, 24)
        };

        private static readonly HashSet<string> SupportedCountries = new()
        {
            "UAE", "Saudi Arabia", "Qatar", "Kuwait", "Oman", "Bahrain",
            "United Kingdom", "Germany", "Italy", "France", "Netherlands", "Ireland",
            "USA", "Canada", "Mexico", "Australia", "New Zealand", "Fiji",
            "India", "Singapore", "Malaysia", "Japan", "Hong Kong", "South Korea"
        };

        private const long MaxResumeSize = 5 * 1024 * 1024;

        private static readonly string[] AllowedExtensions = { ".pdf", ".doc", ".docx" };

        private const string StatusView = "~/Views/Home/AutoApplyStatus.cshtml";
        private const string ManageView = "~/Views/Home/AutoApplyManage.cshtml";

        private readonly ApplicationDbContext _context;
        private readonly PhonePeService _phonePe;
        private readonly IConfiguration _config;
        private readonly ILogger<AutoApplyController> _logger;

        private readonly IWebHostEnvironment _environment;

        public AutoApplyController(
            ApplicationDbContext context,
            PhonePeService phonePe,
            IConfiguration config,
            IWebHostEnvironment environment,
            ILogger<AutoApplyController> logger)
        {
            _context = context;
            _phonePe = phonePe;
            _config = config;
            _environment = environment;
            _logger = logger;
        }

        // Tells the popup whether the signed-in user has a saved CV.
        [HttpGet]
        public async Task<IActionResult> SavedResume()
        {
            Response.Headers["Cache-Control"] = "no-store";

            var profile = await FindProfileAsync();
            var hasResume = SavedResumeFile(profile?.ResumePath) != null;

            return Json(new
            {
                hasResume,
                fileName = hasResume
                    ? profile!.ResumeOriginalFileName ?? "Your saved CV"
                    : null
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(6 * 1024 * 1024)]
        public async Task<IActionResult> CreateOrder([FromForm] AutoApplyOrderRequest request)
        {
            if (request == null || !ModelState.IsValid)
            {
                return BadRequest(new { message = "Please check your name, email and phone number." });
            }

            if (!Plans.TryGetValue(request.PlanKey, out var plan))
            {
                return BadRequest(new { message = "Please choose a plan." });
            }

            var countries = (request.Countries ?? new()).Distinct().ToList();

            if (countries.Count == 0 ||
                countries.Count > plan.MaxCountries ||
                countries.Any(c => !SupportedCountries.Contains(c)))
            {
                return BadRequest(new
                {
                    message = $"Choose between 1 and {plan.MaxCountries} countries for this plan."
                });
            }

            // ----- CV selection -----
            string? savedSource = null;
            string originalName;
            string extension;

            if (request.ResumeChoice == "saved")
            {
                var profile = await FindProfileAsync();
                savedSource = SavedResumeFile(profile?.ResumePath);

                if (savedSource == null)
                {
                    return BadRequest(new { message = "No saved CV was found. Please upload your CV." });
                }

                extension = Path.GetExtension(savedSource).ToLowerInvariant();
                originalName = profile!.ResumeOriginalFileName ?? "Saved CV" + extension;
            }
            else if (request.ResumeChoice == "upload" &&
                     request.Resume != null && request.Resume.Length > 0)
            {
                originalName = Path.GetFileName(request.Resume.FileName);
                extension = Path.GetExtension(originalName).ToLowerInvariant();

                if (!AllowedExtensions.Contains(extension))
                {
                    return BadRequest(new { message = "Only PDF, DOC and DOCX files are allowed." });
                }

                if (request.Resume.Length > MaxResumeSize)
                {
                    return BadRequest(new { message = "Your CV must not exceed 5 MB." });
                }
            }
            else
            {
                return BadRequest(new { message = "Please select your CV." });
            }

            if (originalName.Length > 255)
            {
                originalName = "CV" + extension;
            }

            var order = new AutoApplyOrder
            {
                OrderCode = "AA_" + Guid.NewGuid().ToString("N"),
                UserId = User.FindFirstValue(ClaimTypes.NameIdentifier),
                FullName = request.FullName.Trim(),
                Email = request.Email.Trim(),
                Phone = request.Phone.Trim(),
                PlanName = plan.Name,
                AmountInRupees = plan.Price,
                Countries = string.Join(", ", countries),
                ResumePath = Guid.NewGuid().ToString("N") + extension,
                ResumeOriginalFileName = originalName
            };

            var resumeCopy = Path.Combine(ResumeFolder, order.ResumePath);

            try
            {
                Directory.CreateDirectory(ResumeFolder);

                // Each order keeps its own copy, so later profile changes do not affect it.
                if (savedSource != null)
                {
                    System.IO.File.Copy(savedSource, resumeCopy);
                }
                else
                {
                    await using var stream = new FileStream(resumeCopy, FileMode.CreateNew);
                    await request.Resume!.CopyToAsync(stream);
                }

                _context.AutoApplyOrders.Add(order);
                await _context.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Could not save the Auto Apply order.");

                if (System.IO.File.Exists(resumeCopy))
                {
                    System.IO.File.Delete(resumeCopy);
                }

                return PaymentProblem(500,
                    "We could not save your order. Please try again or chat with us.", ex);
            }

            // PublicBaseUrl is your live address, e.g. https://www.yoursite.com
            var baseUrl = _config["PhonePe:PublicBaseUrl"];

            if (string.IsNullOrWhiteSpace(baseUrl))
            {
                baseUrl = $"{Request.Scheme}://{Request.Host}{Request.PathBase}";
            }

            var returnUrl = baseUrl.TrimEnd('/') +
                "/AutoApply/Status?orderCode=" + order.OrderCode;

            try
            {
                var paymentUrl = await _phonePe.CreatePaymentAsync(
                    order.OrderCode, order.AmountInRupees, returnUrl);

                return Json(new { paymentUrl });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Could not start payment for {OrderCode}.", order.OrderCode);

                return PaymentProblem(502,
                    "We could not start the payment. Please try again or chat with us.", ex);
            }
        }

        // The real reason is shown only while running in Development.
        private IActionResult PaymentProblem(int code, string message, Exception ex)
        {
            if (_environment.IsDevelopment())
            {
                message += " [Developer details: " + ex.GetBaseException().Message + "]";
            }

            return StatusCode(code, new { message });
        }

        private string ResumeFolder => Path.Combine(
            _environment.ContentRootPath, "PrivateUploads", "Resumes");

        // Full path of a stored CV, or null if missing or not allowed.
        private string? SavedResumeFile(string? fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName) ||
                fileName != Path.GetFileName(fileName) ||
                !AllowedExtensions.Contains(Path.GetExtension(fileName).ToLowerInvariant()))
            {
                return null;
            }

            var path = Path.Combine(ResumeFolder, fileName);

            return System.IO.File.Exists(path) ? path : null;
        }

        private async Task<CandidateProfile?> FindProfileAsync()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

            return string.IsNullOrEmpty(userId)
                ? null
                : await _context.CandidateProfiles
                    .AsNoTracking()
                    .FirstOrDefaultAsync(p => p.UserId == userId);
        }

        // PhonePe sends the user back here. Coming back does NOT mean they paid.
        [HttpGet]
        public async Task<IActionResult> Status(string orderCode)
        {
            var order = await FindAsync(orderCode);

            if (order == null) return NotFound("Order not found.");

            await RefreshPaymentAsync(order);

            Response.Headers["Cache-Control"] = "no-store";

            return View(StatusView, order);
        }

        // The status page checks this every few seconds.
        [HttpGet]
        public async Task<IActionResult> StatusJson(string orderCode)
        {
            var order = await FindAsync(orderCode);

            if (order == null) return NotFound();

            await RefreshPaymentAsync(order);

            Response.Headers["Cache-Control"] = "no-store";

            return Json(new { paymentStatus = order.PaymentStatus, stage = order.Stage });
        }

        // PhonePe server-to-server notification.
        [HttpPost]
        [IgnoreAntiforgeryToken]
        public async Task<IActionResult> Webhook()
        {
            if (!_phonePe.IsValidWebhook(Request.Headers["Authorization"].ToString()))
            {
                return Unauthorized();
            }

            using var reader = new StreamReader(Request.Body);
            string? orderCode = null;

            try
            {
                using var json = JsonDocument.Parse(await reader.ReadToEndAsync());

                if (json.RootElement.TryGetProperty("payload", out var payload) &&
                    payload.TryGetProperty("merchantOrderId", out var id))
                {
                    orderCode = id.GetString();
                }
            }
            catch (JsonException)
            {
                return BadRequest();
            }

            var order = await FindAsync(orderCode);

            // The result is confirmed again with PhonePe's status API.
            if (order != null && !await RefreshPaymentAsync(order))
            {
                return StatusCode(500);
            }

            return Ok();
        }

        // ===== Admin: view orders and move the tracker forward =====

        [HttpGet]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Manage()
        {
            var orders = await _context.AutoApplyOrders
                .AsNoTracking()
                .OrderByDescending(o => o.CreatedAt)
                .Take(200)
                .ToListAsync();

            return View(ManageView, orders);
        }

        // Admin downloads the CV chosen for an order.
        [HttpGet]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> OrderResume(int id)
        {
            var order = await _context.AutoApplyOrders.FindAsync(id);
            var path = SavedResumeFile(order?.ResumePath);

            if (path == null) return NotFound("CV not found.");

            return PhysicalFile(path, "application/octet-stream",
                $"AutoApply-{id}-CV{Path.GetExtension(path)}");
        }

        [HttpPost]
        [Authorize(Roles = "Admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateStage(int id, int stage)
        {
            var order = await _context.AutoApplyOrders.FindAsync(id);

            if (order == null) return NotFound();

            // Only paid orders can move forward.
            if (order.PaymentStatus != "COMPLETED" || stage < 2 || stage > 5)
            {
                return BadRequest("This order cannot be moved to that step.");
            }

            order.Stage = stage;
            await _context.SaveChangesAsync();

            return RedirectToAction(nameof(Manage));
        }

        [HttpPost]
        [Authorize(Roles = "Admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Recheck(int id)
        {
            var order = await _context.AutoApplyOrders.FindAsync(id);

            if (order != null) await RefreshPaymentAsync(order);

            return RedirectToAction(nameof(Manage));
        }

        private async Task<AutoApplyOrder?> FindAsync(string? orderCode)
        {
            return string.IsNullOrWhiteSpace(orderCode)
                ? null
                : await _context.AutoApplyOrders
                    .FirstOrDefaultAsync(o => o.OrderCode == orderCode);
        }

        // The ONLY place where an order is marked as paid.
        private async Task<bool> RefreshPaymentAsync(AutoApplyOrder order)
        {
            if (order.PaymentStatus == "COMPLETED") return true;

            try
            {
                var status = await _phonePe.GetStatusAsync(order.OrderCode);

                if (status.State == "COMPLETED")
                {
                    if (status.Amount != order.AmountInRupees * 100L)
                    {
                        _logger.LogError("Amount mismatch for {OrderCode}.", order.OrderCode);
                        return false;
                    }

                    order.PaymentStatus = "COMPLETED";
                    order.PhonePeTransactionId = status.TransactionId;
                    order.PaymentMode = status.PaymentMode;
                    order.PaidAt = DateTime.UtcNow;
                    order.Stage = 2;   // Payment received, now waiting for confirmation
                }
                else
                {
                    order.PaymentStatus = status.State == "FAILED" ? "FAILED" : "PENDING";
                }

                await _context.SaveChangesAsync();
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Could not check payment for {OrderCode}.", order.OrderCode);
                return false;
            }
        }
    }
}
