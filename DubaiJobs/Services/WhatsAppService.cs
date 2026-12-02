using System;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace DubaiJobs.Services
{
    public enum WhatsAppKind
    {
        OrderSaved,        // order saved, customer must pay / send the UTR
        PaymentReceived,   // customer sent the UTR, we are verifying
        PaymentConfirmed   // you marked the order as paid
    }

    // Sends WhatsApp template messages with the Meta WhatsApp Business Cloud API.
    // If WhatsApp is not configured it does nothing, so the site keeps working.
    public class WhatsAppService
    {
        private readonly IHttpClientFactory _httpFactory;
        private readonly IConfiguration _config;
        private readonly ILogger<WhatsAppService> _logger;

        public WhatsAppService(
            IHttpClientFactory httpFactory,
            IConfiguration config,
            ILogger<WhatsAppService> logger)
        {
            _httpFactory = httpFactory;
            _config = config;
            _logger = logger;
        }

        public bool IsEnabled =>
            _config.GetValue<bool>("WhatsApp:Enabled") &&
            !string.IsNullOrWhiteSpace(_config["WhatsApp:PhoneNumberId"]) &&
            !string.IsNullOrWhiteSpace(_config["WhatsApp:AccessToken"]);

        // Turns "+91 98765 43210", "098765 43210" or "9876543210" into 919876543210.
        public static string? NormalizePhone(string? raw)
        {
            var digits = new string((raw ?? string.Empty).Where(char.IsDigit).ToArray());

            if (digits.StartsWith("00")) digits = digits.Substring(2);
            if (digits.Length == 11 && digits.StartsWith("0")) digits = digits.Substring(1);
            if (digits.Length == 10) digits = "91" + digits;

            return digits.Length >= 8 && digits.Length <= 15 ? digits : null;
        }

        // Template variables (the same 5 for every message):
        // {{1}} name  {{2}} order reference  {{3}} plan  {{4}} amount  {{5}} link
        public async Task<bool> SendAsync(
            WhatsAppKind kind, string? phone, string? name,
            string orderCode, string plan, int amountInRupees, string link)
        {
            try
            {
                if (!IsEnabled)
                {
                    _logger.LogInformation("WhatsApp is not enabled. Skipped {Kind} for {Order}.", kind, orderCode);
                    return false;
                }

                var to = NormalizePhone(phone);

                if (to == null)
                {
                    _logger.LogWarning("WhatsApp skipped for {Order}: invalid phone number.", orderCode);
                    return false;
                }

                var templateName = kind switch
                {
                    WhatsAppKind.OrderSaved => _config["WhatsApp:TemplateOrderSaved"] ?? "aa_order_saved",
                    WhatsAppKind.PaymentReceived => _config["WhatsApp:TemplatePaymentReceived"] ?? "aa_payment_received",
                    _ => _config["WhatsApp:TemplatePaymentConfirmed"] ?? "aa_payment_confirmed"
                };

                var reference = "#" + (orderCode.Length > 8
                    ? orderCode.Substring(orderCode.Length - 8).ToUpperInvariant()
                    : orderCode);

                var values = new[]
                {
                    Clean(string.IsNullOrWhiteSpace(name) ? "there" : name!),
                    Clean(reference),
                    Clean(plan),
                    Clean(amountInRupees.ToString("N0")),
                    Clean(link)
                };

                var payload = new
                {
                    messaging_product = "whatsapp",
                    to,
                    type = "template",
                    template = new
                    {
                        name = templateName,
                        language = new { code = _config["WhatsApp:LanguageCode"] ?? "en" },
                        components = new object[]
                        {
                            new
                            {
                                type = "body",
                                parameters = values.Select(v => new { type = "text", text = v }).ToArray()
                            }
                        }
                    }
                };

                var version = _config["WhatsApp:ApiVersion"] ?? "v21.0";
                var url = $"https://graph.facebook.com/{version}/{_config["WhatsApp:PhoneNumberId"]!.Trim()}/messages";

                using var request = new HttpRequestMessage(HttpMethod.Post, url)
                {
                    Content = JsonContent.Create(payload)
                };
                request.Headers.Authorization =
                    new AuthenticationHeaderValue("Bearer", _config["WhatsApp:AccessToken"]!.Trim());

                var client = _httpFactory.CreateClient();
                client.Timeout = TimeSpan.FromSeconds(15);

                using var response = await client.SendAsync(request);

                if (!response.IsSuccessStatusCode)
                {
                    var body = await response.Content.ReadAsStringAsync();
                    _logger.LogWarning("WhatsApp send failed for {Order} ({Kind}): {Status} {Body}",
                        orderCode, kind, (int)response.StatusCode, body);
                    return false;
                }

                _logger.LogInformation("WhatsApp {Kind} sent for {Order}.", kind, orderCode);
                return true;
            }
            catch (Exception ex)
            {
                // Never break the customer's payment because WhatsApp failed.
                _logger.LogError(ex, "WhatsApp error for {Order} ({Kind}).", orderCode, kind);
                return false;
            }
        }

        // WhatsApp does not allow new lines, tabs or 4+ spaces inside a template variable.
        private static string Clean(string value)
        {
            var text = Regex.Replace(value ?? string.Empty, @"[\r\n\t]+", " ");
            text = Regex.Replace(text, @" {2,}", " ").Trim();
            return text.Length > 900 ? text.Substring(0, 900) : (text.Length == 0 ? "-" : text);
        }
    }
}
