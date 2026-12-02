using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DubaiJobs.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace DubaiJobs.Services
{
    // Every minute: if a customer saved an order but never sent the UTR, send the order link
    // on WhatsApp once more (after AutoApply:ReminderAfterMinutes, default 10).
    public class AutoApplyReminderService : BackgroundService
    {
        private readonly IServiceScopeFactory _scopes;
        private readonly WhatsAppService _whatsApp;
        private readonly IConfiguration _config;
        private readonly ILogger<AutoApplyReminderService> _logger;

        public AutoApplyReminderService(
            IServiceScopeFactory scopes,
            WhatsAppService whatsApp,
            IConfiguration config,
            ILogger<AutoApplyReminderService> logger)
        {
            _scopes = scopes;
            _whatsApp = whatsApp;
            _config = config;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await RunOnceAsync(stoppingToken);
                }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Auto Apply reminder run failed.");
                }

                try { await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken); }
                catch (OperationCanceledException) { }
            }
        }

        private async Task RunOnceAsync(CancellationToken token)
        {
            var baseUrl = _config["AutoApply:PublicBaseUrl"];

            if (!_whatsApp.IsEnabled || string.IsNullOrWhiteSpace(baseUrl)) return;

            var minutes = Math.Max(1, _config.GetValue<int?>("AutoApply:ReminderAfterMinutes") ?? 10);
            var due = DateTime.UtcNow.AddMinutes(-minutes);
            var oldest = DateTime.UtcNow.AddHours(-48);

            using var scope = _scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var orders = await db.AutoApplyOrders
                .Where(o => o.PaymentStatus == "PENDING" &&
                            o.ReminderSentAt == null &&
                            o.CreatedAt < due &&
                            o.CreatedAt > oldest)
                .Take(20)
                .ToListAsync(token);

            foreach (var o in orders)
            {
                var link = baseUrl.TrimEnd('/') + "/AutoApply/Status?orderCode=" + o.OrderCode;

                await _whatsApp.SendAsync(WhatsAppKind.OrderSaved, o.Phone, o.FullName,
                    o.OrderCode, o.PlanName, o.AmountInRupees, link);

                // Marked even if sending failed, so one bad number is not retried forever.
                o.ReminderSentAt = DateTime.UtcNow;
            }

            if (orders.Count > 0) await db.SaveChangesAsync(token);
        }
    }
}
