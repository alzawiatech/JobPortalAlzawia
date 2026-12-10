using System;
using System.Collections.Generic;
using System.Linq;

namespace DubaiJobs.ViewModels
{
    // One small card in the job list (NO full description, NO company website)
    public class JobCardViewModel
    {
        public int Id { get; set; }
        public string JobTitle { get; set; }
        public string CompanyName { get; set; }
        public string CompanyLogo { get; set; }
        public string Department { get; set; }
        public string Location { get; set; }
        public string EmploymentType { get; set; }
        public string Workplace { get; set; }
        public string Category { get; set; }
        public string Skills { get; set; }
        public decimal SalaryMin { get; set; }
        public decimal SalaryMax { get; set; }
        public DateTime PostedAt { get; set; }
        public string DescriptionPreview { get; set; }
    }

    // Everything the Browse Jobs page needs
    public class BrowseJobsViewModel
    {
        public List<JobCardViewModel> Jobs { get; set; } = new List<JobCardViewModel>();

        // Paging
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 10;
        public int TotalJobs { get; set; }
        public int TotalPages { get; set; } = 1;

        // Current filters (used to refill the form and to build page links)
        public string Keyword { get; set; }
        public string Location { get; set; }
        public string Category { get; set; }
        public decimal? MinSalary { get; set; }
        public decimal? MaxSalary { get; set; }
        public string Sort { get; set; } = "recent";
        public string[] Employment { get; set; } = new string[0];
        public string[] Workplace { get; set; } = new string[0];

        // Jobs the logged-in user already applied for
        public HashSet<int> AppliedJobIds { get; set; } = new HashSet<int>();

        public int FirstItem => TotalJobs == 0 ? 0 : (Page - 1) * PageSize + 1;
        public int LastItem => Math.Min(Page * PageSize, TotalJobs);

        // Builds "?keyword=dev&page=3..." so filters are kept when changing page
        public string BuildQuery(int page)
        {
            var parts = new List<string>();

            void Add(string key, string value)
            {
                if (!string.IsNullOrWhiteSpace(value))
                    parts.Add(key + "=" + Uri.EscapeDataString(value));
            }

            Add("keyword", Keyword);
            Add("location", Location);
            Add("category", Category);
            if (MinSalary.HasValue) Add("minSalary", MinSalary.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (MaxSalary.HasValue) Add("maxSalary", MaxSalary.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (!string.IsNullOrEmpty(Sort) && Sort != "recent") Add("sort", Sort);
            foreach (var e in Employment ?? new string[0]) Add("employment", e);
            foreach (var w in Workplace ?? new string[0]) Add("workplace", w);
            if (page > 1) Add("page", page.ToString());

            return parts.Count == 0 ? "" : "?" + string.Join("&", parts);
        }

        // Page numbers to show: 1 ... 4 5 [6] 7 8 ... 200   (0 means "...")
        public List<int> GetPageWindow()
        {
            var result = new List<int>();
            if (TotalPages <= 7)
            {
                for (int p = 1; p <= TotalPages; p++) result.Add(p);
                return result;
            }

            int start = Math.Max(2, Page - 2);
            int end = Math.Min(TotalPages - 1, Page + 2);

            result.Add(1);
            if (start > 2) result.Add(0);
            for (int p = start; p <= end; p++) result.Add(p);
            if (end < TotalPages - 1) result.Add(0);
            result.Add(TotalPages);
            return result;
        }
    }
}
