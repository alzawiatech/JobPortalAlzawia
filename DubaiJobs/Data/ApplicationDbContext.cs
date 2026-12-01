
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
        }
    }
}
