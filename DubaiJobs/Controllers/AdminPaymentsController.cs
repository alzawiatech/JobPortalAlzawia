
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using DubaiJobs.Data;
using DubaiJobs.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DubaiJobs.Controllers
{
    public class AutoApplyPaymentsModel
    {
        public string Filter { get; set; } = "confirmed";
        public string? Q { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 20;
        public int TotalCount { get; set; }
        public int TotalPages => Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize));

        public int ConfirmedCount { get; set; }
        public long ConfirmedTotal { get; set; }
        public int VerifyingCount { get; set; }
        public long VerifyingTotal { get; set; }

        public List<AutoApplyOrder> Orders { get; set; } = new();
    }

    [Authorize(Roles = "Admin")]
    public class AdminPaymentsController : Controller
    {
        private const string Completed = "COMPLETED";
        private const string Verifying = "VERIFYING";

        private static readonly string[] AllowedExtensions =
            { ".pdf", ".doc", ".docx" };

        private readonly ApplicationDbContext _context;
        private readonly IWebHostEnvironment _environment;

        public AdminPaymentsController(
            ApplicationDbContext context,
            IWebHostEnvironment environment)
        {
            _context = context;
            _environment = environment;
        }

        private string ResumeFolder => Path.Combine(
            _environment.ContentRootPath,
            "PrivateUploads",
            "Resumes");

        [HttpGet]
        public async Task<IActionResult> Index(
            string? filter, string? q, int page = 1)
        {
            filter = filter is "verifying" or "all"
                ? filter : "confirmed";

            q = string.IsNullOrWhiteSpace(q) ? null : q.Trim();

            var model = new AutoApplyPaymentsModel
            {
                Filter = filter,
                Q = q,
                Page = Math.Max(1, page)
            };

            // Payment statistics
            var stats = await _context.AutoApplyOrders
                .AsNoTracking()
                .Where(o => o.PaymentStatus == Completed ||
                            o.PaymentStatus == Verifying)
                .GroupBy(o => o.PaymentStatus)
                .Select(g => new
                {
                    Status = g.Key,
                    Count = g.Count(),
                    Total = g.Sum(x => (long)x.AmountInRupees)
                })
                .ToListAsync();

            foreach (var s in stats)
            {
                if (s.Status == Completed)
                {
                    model.ConfirmedCount = s.Count;
                    model.ConfirmedTotal = s.Total;
                }
                else
                {
                    model.VerifyingCount = s.Count;
                    model.VerifyingTotal = s.Total;
                }
            }

            var query = _context.AutoApplyOrders
                .AsNoTracking()
                .AsQueryable();

            query = filter switch
            {
                "verifying" => query.Where(
                    o => o.PaymentStatus == Verifying),

                "all" => query,

                _ => query.Where(
                    o => o.PaymentStatus == Completed)
            };

            if (q != null)
            {
                query = query.Where(o =>
                    o.FullName.Contains(q) ||
                    o.Email.Contains(q) ||
                    o.Phone.Contains(q) ||
                    o.OrderCode.Contains(q) ||
                    (o.UpiReference != null &&
                     o.UpiReference.Contains(q)) ||
                    o.Countries.Contains(q));
            }

            model.TotalCount = await query.CountAsync();

            if (model.Page > model.TotalPages)
                model.Page = model.TotalPages;

            model.Orders = await query
                .OrderByDescending(o =>
                    o.PaidAt ?? o.UpiSubmittedAt ?? o.CreatedAt)
                .Skip((model.Page - 1) * model.PageSize)
                .Take(model.PageSize)
                .ToListAsync();

            return View(model);
        }

        // CONFIRM PAYMENT
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ConfirmPayment(int id)
        {
            var order = await _context.AutoApplyOrders
                .FirstOrDefaultAsync(o => o.Id == id);

            if (order == null)
                return NotFound("Order not found.");

            // Only allow confirmation for orders
            // where the customer submitted a UTR.
            if (order.PaymentStatus != Verifying ||
                string.IsNullOrWhiteSpace(order.UpiReference))
            {
                TempData["Error"] =
                    "Payment cannot be confirmed. Verify the UTR first.";

                return RedirectToAction(nameof(Index),
                    new { filter = "verifying" });
            }

            // Confirm only after checking the actual
            // transaction in your PhonePe account.
            order.PaymentStatus = Completed;
            order.PaidAt = DateTime.UtcNow;
            order.Stage = 1;

            await _context.SaveChangesAsync();

            TempData["Success"] =
                "Payment successfully confirmed!";

            return RedirectToAction(nameof(Index),
                new { filter = "verifying" });
        }

        // DOWNLOAD CV
        [HttpGet]
        public async Task<IActionResult> Cv(int id)
        {
            var order = await _context.AutoApplyOrders
                .AsNoTracking()
                .FirstOrDefaultAsync(o => o.Id == id);

            var stored = order?.ResumePath;

            if (order == null ||
                string.IsNullOrWhiteSpace(stored) ||
                stored != Path.GetFileName(stored) ||
                !AllowedExtensions.Contains(
                    Path.GetExtension(stored).ToLowerInvariant()))
            {
                return NotFound("CV not found.");
            }

            var path = Path.Combine(ResumeFolder, stored);

            if (!System.IO.File.Exists(path))
                return NotFound("CV file is missing on the server.");

            var safeName = new string(order.FullName
                .Select(ch => char.IsLetterOrDigit(ch) ? ch : '-')
                .ToArray()).Trim('-');

            var ext = Path.GetExtension(stored).ToLowerInvariant();

            var downloadName =
                $"{(safeName.Length == 0 ? "Candidate" : safeName)}-" +
                $"{order.OrderCode[^8..]}-CV{ext}";

            Response.Headers["Cache-Control"] = "no-store";

            return PhysicalFile(
                path,
                "application/octet-stream",
                downloadName);
        }
    }
}
