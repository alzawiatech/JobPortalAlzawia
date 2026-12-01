using System;
using System.ComponentModel.DataAnnotations;

namespace DubaiJobs.Models
{
    public class AutoApplyOrder
    {
        public int Id { get; set; }

        // Random and hard to guess. Also used as PhonePe's merchantOrderId.
        [Required, MaxLength(63)]
        public string OrderCode { get; set; } = string.Empty;

        public string? UserId { get; set; }

        [Required, MaxLength(100)]
        public string FullName { get; set; } = string.Empty;

        [Required, MaxLength(254)]
        public string Email { get; set; } = string.Empty;

        [Required, MaxLength(20)]
        public string Phone { get; set; } = string.Empty;

        [Required, MaxLength(40)]
        public string PlanName { get; set; } = string.Empty;

        public int AmountInRupees { get; set; }

        [Required, MaxLength(600)]
        public string Countries { get; set; } = string.Empty;

        // Stored file name (in PrivateUploads/Resumes) and the name the user sees.
        [MaxLength(100)]
        public string? ResumePath { get; set; }

        [MaxLength(255)]
        public string? ResumeOriginalFileName { get; set; }

        // PENDING, COMPLETED or FAILED (set only from PhonePe's reply)
        [Required, MaxLength(20)]
        public string PaymentStatus { get; set; } = "PENDING";

        [MaxLength(100)]
        public string? PhonePeTransactionId { get; set; }

        [MaxLength(40)]
        public string? PaymentMode { get; set; }

        // Index of the current tracker step. See AutoApplySteps.
        public int Stage { get; set; } = 1;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public DateTime? PaidAt { get; set; }
    }

    public static class AutoApplySteps
    {
        public static readonly string[] Names =
        {
            "Auto Apply Submitted",   // 0
            "Payment Received",       // 1
            "Waiting Confirmation",   // 2
            "Verification",           // 3
            "Automation Started",     // 4
            "Report Generated"        // 5
        };
    }
}
