using DubaiJobs.Models;
using DubaiJobs.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;

namespace DubaiJobs.Controllers
{
    public class HomeController : Controller
    {
        private readonly ILogger<HomeController> _logger;
        private readonly ApplicationDbContext _context;
        private readonly IMemoryCache _cache;

        public HomeController(
            ILogger<HomeController> logger,
            ApplicationDbContext context,
            IMemoryCache cache)
        {
            _logger = logger;
            _context = context;
            _cache = cache;
        }

        // Home page: only the newest 6 jobs of each category, cached for 3 minutes
        public async Task<IActionResult> Index()
        {
            var jobs = await _cache.GetOrCreateAsync("home-featured-jobs", async entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(3);

                return await _context.PostJobs
                    .AsNoTracking()
                    // keep a job only if fewer than 6 newer jobs exist in its category
                    .Where(j => _context.PostJobs.Count(x => x.Category == j.Category
                                                          && x.PostedAt > j.PostedAt) < 6)
                    .OrderByDescending(j => j.PostedAt)
                    .Select(j => new PostJobs
                    {
                        Id = j.Id,
                        JobTitle = j.JobTitle,
                        CompanyName = j.CompanyName,
                        CompanyLogo = j.CompanyLogo,
                        Category = j.Category,
                        Location = j.Location,
                        PostedAt = j.PostedAt,
                        EmploymentType = j.EmploymentType,
                        Workplace = j.Workplace,
                        Skills = j.Skills,
                        SalaryMin = j.SalaryMin,
                        SalaryMax = j.SalaryMax
                    })
                    .ToListAsync();
            });

            return View(jobs);
        }

        public IActionResult Privacy()
        {
            return View();
        }

        [Authorize]
        public IActionResult dashboard()
        {
            return View();
        }

        public IActionResult ApplyJob()
        {
            return View();
        }

        // Browse Jobs - Public access
        [AllowAnonymous]
        public async Task<IActionResult> BrowsJobs()
        {
            // Retrieve all jobs from the database
            var jobs = await _context.PostJobs
                .AsNoTracking()
                .OrderByDescending(j => j.PostedAt)
                .ToListAsync();

            // Get the currently logged-in user's ID
            var userId = User.FindFirst(
                ClaimTypes.NameIdentifier)?.Value;

            // Store IDs of jobs already applied for
            var appliedJobIds = new HashSet<int>();

            if (!string.IsNullOrEmpty(userId))
            {
                var appliedIds = await _context.JobApplications
                    .AsNoTracking()
                    .Where(a => a.ApplicantId == userId)
                    .Select(a => a.JobId)
                    .ToListAsync();

                appliedJobIds = new HashSet<int>(appliedIds);
            }

            // Pass applied job IDs to the Browse Jobs view
            ViewBag.AppliedJobIds = appliedJobIds;

            // Total jobs count
            ViewBag.TotalJobs = jobs.Count;

            // Debug information
            _logger.LogInformation(
                "Browse Jobs: {JobCount} jobs retrieved. User: {UserId}, Applied jobs: {AppliedCount}",
                jobs.Count,
                userId ?? "Anonymous",
                appliedJobIds.Count);

            return View(jobs);
        }

        [ResponseCache(
            Duration = 0,
            Location = ResponseCacheLocation.None,
            NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel
            {
                RequestId = Activity.Current?.Id ??
                            HttpContext.TraceIdentifier
            });
        }

        [HttpGet]
        public IActionResult Applicants(int id)
        {
            ViewBag.JobId = id;
            return View("~/Views/Home/Applicants.cshtml");
        }

        public IActionResult AutoApply()
        {
            return View();
        }
    }
}
