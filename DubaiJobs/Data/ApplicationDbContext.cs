using DubaiJobs.Models;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace DubaiJobs.Data
{
    public class ApplicationDbContext
        : IdentityDbContext<ApplicationUser>
    {
        public ApplicationDbContext(
            DbContextOptions<ApplicationDbContext> options)
            : base(options)
        {
        }

        // Job postings
        public DbSet<PostJobs> PostJobs { get; set; }

        // Candidate job applications
        public DbSet<JobApplication> JobApplications { get; set; }

        // Saved candidate profiles
        public DbSet<CandidateProfile> CandidateProfiles { get; set; }

        // Auto Apply orders and payments
        public DbSet<AutoApplyOrder> AutoApplyOrders { get; set; }

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);

            // ---------------------------------
            // Job Application configuration
            // ---------------------------------

            // Job Application -> Job relationship
            builder.Entity<JobApplication>()
                .HasOne(a => a.Job)
                .WithMany()
                .HasForeignKey(a => a.JobId)
                .OnDelete(DeleteBehavior.Restrict);

            // Job Application -> Candidate relationship
            builder.Entity<JobApplication>()
                .HasOne(a => a.Applicant)
                .WithMany()
                .HasForeignKey(a => a.ApplicantId)
                .OnDelete(DeleteBehavior.Restrict);

            // Prevent duplicate applications
            builder.Entity<JobApplication>()
                .HasIndex(a => new
                {
                    a.ApplicantId,
                    a.JobId
                })
                .IsUnique();

            // MySQL-compatible bounded string columns
            builder.Entity<JobApplication>()
                .Property(a => a.Status)
                .HasMaxLength(50);

            builder.Entity<JobApplication>()
                .Property(a => a.Source)
                .HasMaxLength(100);

            builder.Entity<JobApplication>()
                .Property(a => a.AppliedAt)
                .HasColumnType("datetime(6)");

            // ---------------------------------
            // Job Posting configuration
            // ---------------------------------

            builder.Entity<PostJobs>()
                .Property(j => j.Status)
                .HasMaxLength(50);

            // ---- SPEED: indexes so MySQL does not scan the whole table ----
            // MySQL cannot index an unlimited "longtext" column, so these two
            // columns get a maximum length first.
            builder.Entity<PostJobs>()
                .Property(j => j.Category)
                .HasMaxLength(100);

            builder.Entity<PostJobs>()
                .Property(j => j.EmployerId)
                .HasMaxLength(255);

            // Default list: newest first
            builder.Entity<PostJobs>()
                .HasIndex(j => j.PostedAt);

            // Salary sorting
            builder.Entity<PostJobs>()
                .HasIndex(j => j.SalaryMax);

            builder.Entity<PostJobs>()
                .HasIndex(j => j.SalaryMin);

            // Home page: "newest 6 per category"
            builder.Entity<PostJobs>()
                .HasIndex(j => new { j.Category, j.PostedAt });

            // Employer dashboard: "my jobs"
            builder.Entity<PostJobs>()
                .HasIndex(j => j.EmployerId);


            // ---------------------------------
            // Candidate Profile configuration
            // ---------------------------------

            // Candidate Profile -> Identity User
            builder.Entity<CandidateProfile>()
                .HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(p => p.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            // One saved profile per Identity user
            builder.Entity<CandidateProfile>()
                .HasIndex(p => p.UserId)
                .IsUnique();

            // ---------------------------------
            // Auto Apply Order configuration
            // ---------------------------------

            // Each order code must be unique
            builder.Entity<AutoApplyOrder>()
                .HasIndex(o => o.OrderCode)
                .IsUnique();

            builder.Entity<AutoApplyOrder>()
                .Property(o => o.CreatedAt)
                .HasColumnType("datetime(6)");

            builder.Entity<AutoApplyOrder>()
                .Property(o => o.PaidAt)
                .HasColumnType("datetime(6)");

            builder.Entity<AutoApplyOrder>()
                .Property(o => o.UpiSubmittedAt)
                .HasColumnType("datetime(6)");

            builder.Entity<AutoApplyOrder>()
                .Property(o => o.ReminderSentAt)
                .HasColumnType("datetime(6)");
        }
    }
}
