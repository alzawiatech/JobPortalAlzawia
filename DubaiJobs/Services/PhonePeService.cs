using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;

namespace DubaiJobs.Services
{
    public record PhonePeStatus(
        string State,
        long Amount,
        string? TransactionId,
        string? PaymentMode);

    // PhonePe Payment Gateway, Standard Checkout (v2 APIs).
    public class PhonePeService
    {
        private readonly IHttpClientFactory _httpFactory;
        private readonly IConfiguration _config;
        private readonly SemaphoreSlim _tokenLock = new(1, 1);

        private string? _token;
        private DateTimeOffset _tokenExpires;

        public PhonePeService(IHttpClientFactory httpFactory, IConfiguration config)
        {
            _httpFactory = httpFactory;
            _config = config;
        }

        private bool IsProduction => string.Equals(
            _config["PhonePe:Environment"], "Production",
            StringComparison.OrdinalIgnoreCase);

        private string TokenUrl => IsProduction
            ? "https://api.phonepe.com/apis/identity-manager/v1/oauth/token"
            : "https://api-preprod.phonepe.com/apis/pg-sandbox/v1/oauth/token";

        private string CheckoutBase => IsProduction
            ? "https://api.phonepe.com/apis/pg/checkout/v2"
            : "https://api-preprod.phonepe.com/apis/pg-sandbox/checkout/v2";

        private string Setting(string name)
        {
            var value = _config["PhonePe:" + name];

            return string.IsNullOrWhiteSpace(value) ||
                   value.StartsWith("YOUR_", StringComparison.OrdinalIgnoreCase)
                ? throw new InvalidOperationException($"PhonePe:{name} is not configured.")
                : value.Trim();
        }

        private async Task<string> GetTokenAsync()
        {
            await _tokenLock.WaitAsync();

            try
            {
                if (_token != null && DateTimeOffset.UtcNow < _tokenExpires.AddMinutes(-3))
                {
                    return _token;
                }

                var form = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["client_id"] = Setting("ClientId"),
                    ["client_version"] = Setting("ClientVersion"),
                    ["client_secret"] = Setting("ClientSecret"),
                    ["grant_type"] = "client_credentials"
                });

                using var response = await _httpFactory.CreateClient()
                    .PostAsync(TokenUrl, form);

                var body = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    // Check Environment, ClientId, ClientVersion and ClientSecret.
                    throw new HttpRequestException(
                        $"PhonePe login failed {(int)response.StatusCode}: {body}");
                }

                using var json = JsonDocument.Parse(body);

                _token = json.RootElement.GetProperty("access_token").GetString();

                _tokenExpires = DateTimeOffset.FromUnixTimeSeconds(
                    json.RootElement.GetProperty("expires_at").GetInt64());

                return _token!;
            }
            finally
            {
                _tokenLock.Release();
            }
        }

        private async Task<JsonDocument> SendAsync(HttpRequestMessage request)
        {
            request.Headers.Authorization =
                new AuthenticationHeaderValue("O-Bearer", await GetTokenAsync());

            using var response = await _httpFactory.CreateClient().SendAsync(request);

            var body = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                throw new HttpRequestException(
                    $"PhonePe error {(int)response.StatusCode}: {body}");
            }

            return JsonDocument.Parse(body);
        }

        // Returns the PhonePe checkout page (UPI QR, UPI apps, cards).
        public async Task<string> CreatePaymentAsync(
            string orderCode, int amountInRupees, string returnUrl)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, CheckoutBase + "/pay")
            {
                Content = JsonContent.Create(new
                {
                    merchantOrderId = orderCode,
                    amount = amountInRupees * 100,   // paise
                    expireAfter = 1200,              // 20 minutes
                    paymentFlow = new
                    {
                        type = "PG_CHECKOUT",
                        message = "DubaiJobs Auto Apply",
                        merchantUrls = new { redirectUrl = returnUrl }
                    }
                })
            };

            using var json = await SendAsync(request);

            return json.RootElement.GetProperty("redirectUrl").GetString()
                ?? throw new InvalidOperationException("PhonePe returned no payment link.");
        }

        public async Task<PhonePeStatus> GetStatusAsync(string orderCode)
        {
            var request = new HttpRequestMessage(
                HttpMethod.Get,
                $"{CheckoutBase}/order/{Uri.EscapeDataString(orderCode)}/status?details=false");

            using var json = await SendAsync(request);

            var root = json.RootElement;

            var amountElement = root.GetProperty("amount");
            var amount = amountElement.ValueKind == JsonValueKind.String
                ? long.Parse(amountElement.GetString()!)
                : amountElement.GetInt64();

            string? transactionId = null;
            string? mode = null;

            if (root.TryGetProperty("paymentDetails", out var details) &&
                details.ValueKind == JsonValueKind.Array)
            {
                var last = details.EnumerateArray().LastOrDefault();

                if (last.ValueKind == JsonValueKind.Object)
                {
                    if (last.TryGetProperty("transactionId", out var t)) transactionId = t.GetString();
                    if (last.TryGetProperty("paymentMode", out var m)) mode = m.GetString();
                }
            }

            return new PhonePeStatus(
                root.GetProperty("state").GetString() ?? "PENDING",
                amount, transactionId, mode);
        }

        // Webhook check: Authorization header = SHA256(username:password)
        public bool IsValidWebhook(string? authorizationHeader)
        {
            if (string.IsNullOrWhiteSpace(authorizationHeader))
            {
                return false;
            }

            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(
                Setting("WebhookUsername") + ":" + Setting("WebhookPassword")));

            var expected = Convert.ToHexString(hash).ToLowerInvariant();

            var received = authorizationHeader.Trim();

            if (received.StartsWith("SHA256 ", StringComparison.OrdinalIgnoreCase))
            {
                received = received.Substring(7).Trim();
            }

            return CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(expected),
                Encoding.UTF8.GetBytes(received.ToLowerInvariant()));
        }
    }
}
