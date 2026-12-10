using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.IO;
using System.Linq;
using System.Security.Claims;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using DubaiJobs.Data;
using DubaiJobs.Models;
using DubaiJobs.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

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

    // Used by the "Find my order" page.
    public class FindOrderModel
    {
        public string Email { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;
        public string? Error { get; set; }
        public List<AutoApplyOrder>? Results { get; set; }
    }

    [AllowAnonymous]
    public class AutoApplyController : Controller
    {
        // Prices and limits are decided HERE, never by the browser.
        // These MUST match the plans shown on the Auto Apply page (Views/Home/AutoApply.cshtml).
        // If you change a plan, change the page too.
        private static readonly Dictionary<string, (string Name, int Price, int MaxCountries)> Plans = new()
        {
            ["starter"] = ("HireJett Priority (1 Month)", 599, 1),
            ["growth"] = ("HireJett Growth (3 Months)", 799, 2),
            ["pro"] = ("HireJett Global Priority (6 Months)", 1299, 4)
        };

        private static readonly HashSet<string> SupportedCountries = new()
        {
            "UAE", "Saudi Arabia", "Qatar", "Kuwait", "Oman", "Bahrain",
            "United Kingdom", "Germany", "Italy", "France", "Netherlands", "Ireland",
            "USA", "Canada", "Mexico", "Australia", "New Zealand", "Fiji",
            "India", "Singapore", "Malaysia", "Japan", "Hong Kong", "South Korea"
        };

        // Payment status values:
        //   PENDING   = order saved, customer has not sent a UTR yet
        //   VERIFYING = customer sent a UTR, waiting for you to check it
        //   COMPLETED = you confirmed the money arrived
        //   FAILED    = you rejected it
        private const string Pending = "PENDING";
        private const string Verifying = "VERIFYING";
        private const string Completed = "COMPLETED";
        private const string Failed = "FAILED";

        private const long MaxResumeSize = 5 * 1024 * 1024;

        private static readonly string[] AllowedExtensions = { ".pdf", ".doc", ".docx" };

        private const string StatusView = "~/Views/Home/AutoApplyStatus.cshtml";
        private const string ManageView = "~/Views/Home/AutoApplyManage.cshtml";
        private const string ReceiptView = "~/Views/Home/AutoApplyReceipt.cshtml";
        private const string FindView = "~/Views/Home/AutoApplyFind.cshtml";

        private readonly ApplicationDbContext _context;
        private readonly WhatsAppService _whatsApp;
        private readonly IConfiguration _config;
        private readonly ILogger<AutoApplyController> _logger;
        private readonly IWebHostEnvironment _environment;

        public AutoApplyController(
            ApplicationDbContext context,
            WhatsAppService whatsApp,
            IConfiguration config,
            IWebHostEnvironment environment,
            ILogger<AutoApplyController> logger)
        {
            _context = context;
            _whatsApp = whatsApp;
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

        // Step 1: save the order (PENDING). The page then shows the QR code.
        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(6 * 1024 * 1024)]
        public async Task<IActionResult> CreateOrder([FromForm] AutoApplyOrderRequest request)
        {
            try
            {
                return await CreateOrderCoreAsync(request);
            }
            catch (Exception ex)
            {
                return Problem200("Something went wrong while saving your order. Please try again or chat with us.", ex);
            }
        }

        private async Task<IActionResult> CreateOrderCoreAsync(AutoApplyOrderRequest request)
        {
            if (request == null || !ModelState.IsValid)
            {
                return Fail("Please check your name, email and phone number.");
            }

            if (!Plans.TryGetValue(request.PlanKey, out var plan))
            {
                return Fail("Please choose a plan.");
            }

            var countries = (request.Countries ?? new()).Distinct().ToList();

            if (countries.Count == 0 ||
                countries.Count > plan.MaxCountries ||
                countries.Any(c => !SupportedCountries.Contains(c)))
            {
                return Fail($"Choose between 1 and {plan.MaxCountries} countries for this plan.");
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
                    return Fail("No saved CV was found. Please upload your CV.");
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
                    return Fail("Only PDF, DOC and DOCX files are allowed.");
                }

                if (request.Resume.Length > MaxResumeSize)
                {
                    return Fail("Your CV must not exceed 5 MB.");
                }
            }
            else
            {
                return Fail("Please select your CV.");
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
                ResumeOriginalFileName = originalName,
                PaymentStatus = Pending,
                PaymentMode = "UPI QR"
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
                if (System.IO.File.Exists(resumeCopy))
                {
                    System.IO.File.Delete(resumeCopy);
                }

                return Problem200("We could not save your order. Please try again or chat with us.", ex);
            }

            // Always send the order link to the customer's WhatsApp, so they can come back
            // and send the UTR even if they close this page or forget to copy the link.
            NotifyWhatsApp(WhatsAppKind.OrderSaved, order);

            return Json(new
            {
                orderCode = order.OrderCode,
                amount = order.AmountInRupees,
                planName = order.PlanName
            });
        }

        // Step 2: the customer says "I have paid" and gives the UPI transaction ID (UTR).
        // This does NOT confirm the payment. You confirm it in the Manage page.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ConfirmPaid(string? orderCode, string? upiReference)
        {
            try
            {
                var order = await FindAsync(orderCode);

                if (order == null) return Fail("Order not found. Please refresh the page and try again.");

                var utr = (upiReference ?? string.Empty).Trim();

                if (!Regex.IsMatch(utr, "^[A-Za-z0-9]{8,40}$"))
                {
                    return Fail("Please enter the UPI transaction ID (UTR) from your payment receipt.");
                }

                // Never change an order you already confirmed or rejected.
                if (order.PaymentStatus == Pending || order.PaymentStatus == Verifying)
                {
                    var firstTime = order.PaymentStatus == Pending;

                    order.UpiReference = utr;
                    order.PaymentStatus = Verifying;
                    order.UpiSubmittedAt = DateTime.UtcNow;
                    await _context.SaveChangesAsync();

                    // Receipt link on WhatsApp (only the first time, to avoid repeats).
                    if (firstTime) NotifyWhatsApp(WhatsAppKind.PaymentReceived, order);
                }

                return Json(new { statusUrl = Url.Action(nameof(Status), "AutoApply", new { orderCode = order.OrderCode }) });
            }
            catch (Exception ex)
            {
                return Problem200("We could not save your payment details. Please try again or chat with us.", ex);
            }
        }

        // ===== WhatsApp =====

        private string PublicBaseUrl()
        {
            var baseUrl = _config["AutoApply:PublicBaseUrl"];

            return (string.IsNullOrWhiteSpace(baseUrl)
                ? $"{Request.Scheme}://{Request.Host}{Request.PathBase}"
                : baseUrl).TrimEnd('/');
        }

        // Sends in the background so the customer never waits for WhatsApp.
        // WhatsAppService catches and logs its own errors.
        private void NotifyWhatsApp(WhatsAppKind kind, AutoApplyOrder order)
        {
            _ = SendWhatsAppAsync(kind, order);
        }

        private Task<bool> SendWhatsAppAsync(WhatsAppKind kind, AutoApplyOrder order)
        {
            var page = kind == WhatsAppKind.OrderSaved ? "Status" : "Receipt";
            var link = $"{PublicBaseUrl()}/AutoApply/{page}?orderCode={order.OrderCode}";

            return _whatsApp.SendAsync(kind, order.Phone, order.FullName,
                order.OrderCode, order.PlanName, order.AmountInRupees, link);
        }

        // Admin: send the right message again (for example if WhatsApp failed the first time).
        [HttpPost]
        [Authorize(Roles = "Admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ResendWhatsApp(int id)
        {
            var order = await _context.AutoApplyOrders.FindAsync(id);

            if (order == null) return NotFound();

            WhatsAppKind? kind = order.PaymentStatus switch
            {
                Pending => WhatsAppKind.OrderSaved,
                Verifying => WhatsAppKind.PaymentReceived,
                Completed => WhatsAppKind.PaymentConfirmed,
                _ => null
            };

            if (kind == null)
            {
                TempData["AaMessage"] = "Nothing to send for a rejected order.";
            }
            else if (!_whatsApp.IsEnabled)
            {
                TempData["AaMessage"] = "WhatsApp is not configured yet (see the WhatsApp section in appsettings.json).";
            }
            else
            {
                var ok = await SendWhatsAppAsync(kind.Value, order);
                TempData["AaMessage"] = ok
                    ? "WhatsApp message sent to " + order.Phone + "."
                    : "WhatsApp could not be sent. Check the server log for the reason.";
            }

            return RedirectToAction(nameof(Manage));
        }

        // A readable JSON reply with HTTP 200. Hosting layers replace the body of 4xx/5xx
        // replies with their own HTML page, which hides the real message.
        private IActionResult Fail(string message) => Json(new { message });

        // Logs the full error with a short reference. The real reason is shown to the visitor
        // only in Development, or when AutoApply:ShowErrorDetails is true.
        private IActionResult Problem200(string message, Exception ex)
        {
            var reference = Guid.NewGuid().ToString("N")[..8];

            _logger.LogError(ex, "Auto Apply problem. Ref {Ref}", reference);

            message += " (Ref " + reference + ")";

            if (_environment.IsDevelopment() || _config.GetValue<bool>("AutoApply:ShowErrorDetails"))
            {
                message += " [Details: " + ex.GetBaseException().Message + "]";
            }

            return Fail(message);
        }

        // Admin only: /AutoApply/Diagnose
        [HttpGet]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Diagnose()
        {
            var report = new Dictionary<string, string>();

            try
            {
                var count = await _context.AutoApplyOrders.CountAsync();
                report["1_Database_AutoApplyOrders_table"] = "OK (" + count + " orders)";
            }
            catch (Exception ex)
            {
                report["1_Database_AutoApplyOrders_table"] =
                    "FAILED: " + ex.GetBaseException().Message +
                    "  -> add the missing columns (see the SQL in the chat) or run the EF migration";
            }

            try
            {
                Directory.CreateDirectory(ResumeFolder);
                var test = Path.Combine(ResumeFolder, "write-test-" + Guid.NewGuid().ToString("N") + ".tmp");
                await System.IO.File.WriteAllTextAsync(test, "ok");
                System.IO.File.Delete(test);
                report["2_Resume_folder_writable"] = "OK (" + ResumeFolder + ")";
            }
            catch (Exception ex)
            {
                report["2_Resume_folder_writable"] = "FAILED: " + ex.GetBaseException().Message;
            }

            // The Auto Apply page shows ~/images/payment-qr.webp
            var qr = Path.Combine(_environment.WebRootPath ?? "", "images", "payment-qr.webp");
            report["3_QR_image"] = System.IO.File.Exists(qr)
                ? "OK"
                : "MISSING: put the QR image at wwwroot/images/payment-qr.webp";

            report["4_WhatsApp"] = _whatsApp.IsEnabled
                ? "Enabled (PhoneNumberId and AccessToken are set)"
                : "NOT enabled: set WhatsApp:Enabled, PhoneNumberId and AccessToken in appsettings.json";

            report["5_PublicBaseUrl"] = string.IsNullOrWhiteSpace(_config["AutoApply:PublicBaseUrl"])
                ? "MISSING: set AutoApply:PublicBaseUrl (needed for the 10-minute reminder)"
                : _config["AutoApply:PublicBaseUrl"]!;

            return Json(report);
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

        // The customer's order page. Also lets them send the UTR if they skipped it earlier.
        [HttpGet]
        public async Task<IActionResult> Status(string orderCode)
        {
            var order = await FindAsync(orderCode);

            if (order == null) return NotFound("Order not found.");

            Response.Headers["Cache-Control"] = "no-store";

            return View(StatusView, order);
        }

        // A printable receipt. The customer uses "Save as PDF" in the print window.
        // Pending orders get an order summary, VERIFYING an acknowledgement, COMPLETED a receipt.
        [HttpGet]
        public async Task<IActionResult> Receipt(string orderCode, int print = 0)
        {
            var order = await FindAsync(orderCode);

            if (order == null) return NotFound("Order not found.");

            // Rejected orders have no receipt. Pending orders get an "order summary".
            if (order.PaymentStatus == Failed)
            {
                return RedirectToAction(nameof(Status), new { orderCode });
            }

            Response.Headers["Cache-Control"] = "no-store";
            ViewData["AutoPrint"] = print == 1;

            return View(ReceiptView, order);
        }

        // For customers who lost their status link: they enter the email AND phone
        // they used for the order, and get their links back.
        [HttpGet]
        public IActionResult Find() => View(FindView, new FindOrderModel());

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Find(FindOrderModel model)
        {
            model ??= new FindOrderModel();
            var email = (model.Email ?? string.Empty).Trim();
            var phone = LastDigits(model.Phone);

            if (email.Length < 5 || phone.Length < 7)
            {
                model.Error = "Enter the email and phone number you used for the order.";
                return View(FindView, model);
            }

            var candidates = await _context.AutoApplyOrders
                .AsNoTracking()
                .Where(o => o.Email == email)
                .OrderByDescending(o => o.CreatedAt)
                .Take(30)
                .ToListAsync();

            model.Results = candidates
                .Where(o => LastDigits(o.Phone) == phone)
                .Take(10)
                .ToList();

            return View(FindView, model);
        }

        // Compares phone numbers by their last 10 digits (ignores +91, spaces, dashes).
        private static string LastDigits(string? value)
        {
            var digits = new string((value ?? string.Empty).Where(char.IsDigit).ToArray());
            return digits.Length > 10 ? digits[^10..] : digits;
        }

        // The status page checks this to refresh itself after you confirm the payment.
        [HttpGet]
        public async Task<IActionResult> StatusJson(string orderCode)
        {
            var order = await FindAsync(orderCode);

            if (order == null) return NotFound();

            Response.Headers["Cache-Control"] = "no-store";

            return Json(new { paymentStatus = order.PaymentStatus, stage = order.Stage });
        }

        // ===== Admin: view orders, confirm payments, move the tracker forward =====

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

        // You checked your PhonePe app / bank and the money arrived.
        [HttpPost]
        [Authorize(Roles = "Admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MarkPaid(int id)
        {
            var order = await _context.AutoApplyOrders.FindAsync(id);

            if (order == null) return NotFound();

            if (order.PaymentStatus != Completed)
            {
                order.PaymentStatus = Completed;
                order.PaidAt = DateTime.UtcNow;
                order.Stage = 2;   // Payment received, now waiting for confirmation
                await _context.SaveChangesAsync();

                // Final receipt link on WhatsApp.
                NotifyWhatsApp(WhatsAppKind.PaymentConfirmed, order);
            }

            return RedirectToAction(nameof(Manage));
        }

        // The money did not arrive, or the UTR was wrong.
        [HttpPost]
        [Authorize(Roles = "Admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MarkFailed(int id)
        {
            var order = await _context.AutoApplyOrders.FindAsync(id);

            if (order == null) return NotFound();

            if (order.PaymentStatus != Completed)
            {
                order.PaymentStatus = Failed;
                await _context.SaveChangesAsync();
            }

            return RedirectToAction(nameof(Manage));
        }

        [HttpPost]
        [Authorize(Roles = "Admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateStage(int id, int stage)
        {
            var order = await _context.AutoApplyOrders.FindAsync(id);

            if (order == null) return NotFound();

            // Only paid orders can move forward.
            if (order.PaymentStatus != Completed || stage < 2 || stage > 5)
            {
                return BadRequest("This order cannot be moved to that step.");
            }

            order.Stage = stage;
            await _context.SaveChangesAsync();

            return RedirectToAction(nameof(Manage));
        }

        private async Task<AutoApplyOrder?> FindAsync(string? orderCode)
        {
            return string.IsNullOrWhiteSpace(orderCode)
                ? null
                : await _context.AutoApplyOrders
                    .FirstOrDefaultAsync(o => o.OrderCode == orderCode);
        }
    }
}
