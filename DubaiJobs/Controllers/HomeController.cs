using DubaiJobs.Data;
using DubaiJobs.Models;
using DubaiJobs.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Security.Claims;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace DubaiJobs.Controllers
{
    public class HomeController : Controller
    {
        private const int JobsPerPage = 10;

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

        // Home page: only the newest 6 jobs, cached for 3 minutes
        public async Task<IActionResult> Index()
        {
            var jobs = await _cache.GetOrCreateAsync("home-latest-6-jobs", async entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(3);

                return await _context.PostJobs
                    .AsNoTracking()
                    .OrderByDescending(j => j.PostedAt)
                    .ThenByDescending(j => j.Id)
                    .Take(6)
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

            // Category list for the search dropdown (cached for 30 minutes)
            var categories = await _cache.GetOrCreateAsync("home-search-categories", async entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(30);

                return await _context.PostJobs
                    .AsNoTracking()
                    .Where(j => j.Category != null && j.Category != "")
                    .Select(j => j.Category)
                    .Distinct()
                    .OrderBy(c => c)
                    .Take(50)
                    .ToListAsync();
            });

            ViewBag.Categories = categories;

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

        // ------------------------------------------------------------
        // Browse Jobs - Public access
        // Only ONE page of jobs (10) is read from MySQL, no matter
        // how many jobs are in the table.
        // ------------------------------------------------------------
        [AllowAnonymous]
        public async Task<IActionResult> BrowsJobs(
            string keyword,
            string location,
            string category,
            decimal? minSalary,
            decimal? maxSalary,
            string sort = "recent",
            string[] employment = null,
            string[] workplace = null,
            int page = 1)
        {
            employment = (employment ?? new string[0]).Where(x => !string.IsNullOrWhiteSpace(x)).ToArray();
            workplace = (workplace ?? new string[0]).Where(x => !string.IsNullOrWhiteSpace(x)).ToArray();
            keyword = keyword?.Trim();
            location = location?.Trim();
            category = category?.Trim();

            // 1) Build the query. Nothing is sent to MySQL yet.
            IQueryable<PostJobs> query = _context.PostJobs.AsNoTracking();

            if (!string.IsNullOrEmpty(keyword))
            {
                query = query.Where(j =>
                    j.JobTitle.Contains(keyword) ||
                    j.CompanyName.Contains(keyword) ||
                    j.Category.Contains(keyword) ||
                    j.Department.Contains(keyword) ||
                    j.Skills.Contains(keyword));
            }

            if (!string.IsNullOrEmpty(location))
                query = query.Where(j => j.Location.Contains(location));

            if (!string.IsNullOrEmpty(category))
                query = query.Where(j => j.Category.Contains(category));

            if (employment.Length > 0)
                query = query.Where(j => employment.Contains(j.EmploymentType));

            if (workplace.Length > 0)
                query = query.Where(j => workplace.Contains(j.Workplace));

            if (minSalary.HasValue)
                query = query.Where(j => j.SalaryMax >= minSalary.Value);

            if (maxSalary.HasValue)
                query = query.Where(j => j.SalaryMin <= maxSalary.Value);

            // 2) Sorting (done by MySQL)
            switch (sort)
            {
                case "salaryHigh":
                    query = query.OrderByDescending(j => j.SalaryMax).ThenByDescending(j => j.Id);
                    break;
                case "salaryLow":
                    query = query.OrderBy(j => j.SalaryMin).ThenByDescending(j => j.Id);
                    break;
                default:
                    sort = "recent";
                    query = query.OrderByDescending(j => j.PostedAt).ThenByDescending(j => j.Id);
                    break;
            }

            // 3) Count (a fast COUNT(*) query), then fix the page number
            var totalJobs = await query.CountAsync();
            var totalPages = Math.Max(1, (int)Math.Ceiling(totalJobs / (double)JobsPerPage));
            if (page < 1) page = 1;
            if (page > totalPages) page = totalPages;

            // 4) Read ONLY this page, and ONLY the columns the card needs.
            //    The full description is NOT read here (loaded on click).
            var rows = await query
                .Skip((page - 1) * JobsPerPage)
                .Take(JobsPerPage)
                .Select(j => new
                {
                    j.Id,
                    j.JobTitle,
                    j.CompanyName,
                    j.CompanyLogo,
                    j.Department,
                    j.Location,
                    j.EmploymentType,
                    j.Workplace,
                    j.Category,
                    j.Skills,
                    j.SalaryMin,
                    j.SalaryMax,
                    j.PostedAt,
                    DescriptionStart = j.Description == null ? null : j.Description.Substring(0, 700)
                })
                .ToListAsync();

            var jobs = rows.Select(r => new JobCardViewModel
            {
                Id = r.Id,
                JobTitle = r.JobTitle,
                CompanyName = r.CompanyName,
                CompanyLogo = r.CompanyLogo,
                Department = r.Department,
                Location = r.Location,
                EmploymentType = r.EmploymentType,
                Workplace = r.Workplace,
                Category = r.Category,
                Skills = r.Skills,
                SalaryMin = r.SalaryMin,
                SalaryMax = r.SalaryMax,
                PostedAt = r.PostedAt,
                DescriptionPreview = MakePreview(r.DescriptionStart, 220)
            }).ToList();

            // 5) Which of THESE jobs did the user already apply for?
            var appliedJobIds = new HashSet<int>();
            var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

            if (!string.IsNullOrEmpty(userId) && jobs.Count > 0)
            {
                var pageIds = jobs.Select(j => j.Id).ToList();

                var appliedIds = await _context.JobApplications
                    .AsNoTracking()
                    .Where(a => a.ApplicantId == userId && pageIds.Contains(a.JobId))
                    .Select(a => a.JobId)
                    .ToListAsync();

                appliedJobIds = new HashSet<int>(appliedIds);
            }

            var model = new BrowseJobsViewModel
            {
                Jobs = jobs,
                Page = page,
                PageSize = JobsPerPage,
                TotalJobs = totalJobs,
                TotalPages = totalPages,
                Keyword = keyword,
                Location = location,
                Category = category,
                MinSalary = minSalary,
                MaxSalary = maxSalary,
                Sort = sort,
                Employment = employment,
                Workplace = workplace,
                AppliedJobIds = appliedJobIds
            };

            return View(model);
        }

        // ------------------------------------------------------------
        // Right panel: loads ONE job when the user clicks a card.
        // URL: /Home/JobDetails/123
        // ------------------------------------------------------------
        [AllowAnonymous]
        [HttpGet]
        public async Task<IActionResult> JobDetails(int id)
        {
            var job = await _context.PostJobs
                .AsNoTracking()
                .FirstOrDefaultAsync(j => j.Id == id);

            if (job == null)
                return NotFound();

            var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

            ViewBag.HasApplied = !string.IsNullOrEmpty(userId) &&
                await _context.JobApplications
                    .AsNoTracking()
                    .AnyAsync(a => a.ApplicantId == userId && a.JobId == id);

            return PartialView("_JobDetails", job);
        }

        // Turns "<p>Hello &amp; <b>world</b>..." into plain text, max N characters
        private static string MakePreview(string html, int maxLength)
        {
            if (string.IsNullOrWhiteSpace(html))
                return string.Empty;

            var text = WebUtility.HtmlDecode(html);
            text = Regex.Replace(text, @"<[^>]*(>|$)", " ");   // remove tags (also a cut-off tag at the end)
            text = WebUtility.HtmlDecode(text);
            text = Regex.Replace(text, @"\s+", " ").Trim();

            return text.Length <= maxLength
                ? text
                : text.Substring(0, maxLength).TrimEnd() + "…";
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