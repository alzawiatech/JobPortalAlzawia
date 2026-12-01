using DubaiJobs.Models;
using DubaiJobs.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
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

        public HomeController(
            ILogger<HomeController> logger,
            ApplicationDbContext context)
        {
            _logger = logger;
            _context = context;
        }

        public async Task<IActionResult> Index()
        {
            var jobs = await _context.PostJobs
                .AsNoTracking()
                .OrderByDescending(j => j.PostedAt)
                .ToListAsync();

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