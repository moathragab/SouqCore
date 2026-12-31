using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SouqCore.Application.Abstractions;
using SouqCore.Application.Common;

namespace SouqCore.Infrastructure.Services;

/// <summary>
/// Paymob Egypt Intention v1 + Unified Checkout + HMAC-SHA512 verifier gateway.
/// </summary>
internal sealed class PaymobGateway(
    HttpClient httpClient,
    IConfiguration configuration,
    IServiceScopeFactory? scopeFactory = null) : IPaymobGateway
{
    private string BaseUrl => (configuration["Paymob:BaseUrl"] ?? "https://accept.paymob.com").TrimEnd('/');
    private string UnifiedCheckoutBaseUrl => (configuration["Paymob:UnifiedCheckoutBaseUrl"] ?? "https://accept.paymob.com/unifiedcheckout/").TrimEnd('/');
    private string SecretKey => configuration["Paymob:SecretKey"] ?? string.Empty;
    private string HmacSecret => configuration["Paymob:HmacSecret"] ?? string.Empty;
    private string ApiKey => configuration["Paymob:ApiKey"] ?? string.Empty;
    private int CardIntegrationId => int.TryParse(configuration["Paymob:CardIntegrationId"], out var id) ? id : 0;

    public string PublicKey => configuration["Paymob:PublicKey"] ?? string.Empty;
    public string Currency => (configuration["Paymob:Currency"] ?? "EGP").ToUpperInvariant();
    public decimal UsdToEgpRate =>
        decimal.TryParse(configuration["Paymob:UsdToEgpRate"], NumberStyles.Number, CultureInfo.InvariantCulture, out var rate) && rate > 0m
            ? rate
            : 50.00m;

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(PublicKey) &&
        !string.IsNullOrWhiteSpace(SecretKey) &&
        !string.IsNullOrWhiteSpace(HmacSecret) &&
        CardIntegrationId > 0;

    public async Task<PaymobIntentionResult> CreateIntentionAsync(
        Guid masterOrderId,
        string orderNumber,
        decimal amountUsd,
        PaymobIntentionCustomer customer,
        IReadOnlyList<PaymobIntentionItem> items,
        string? redirectionUrl,
        CancellationToken ct)
    {
        if (!IsConfigured)
        {
            throw new Domain.Common.DomainRuleViolationException("PAYMOB_NOT_CONFIGURED", "Paymob gateway is not configured.");
        }

        var effectiveRate = await ResolveEffectiveUsdToEgpRateAsync(ct);
        var factor = string.Equals(Currency, "USD", StringComparison.OrdinalIgnoreCase) ? 1m : effectiveRate;
        var amountCents = (long)decimal.Round(amountUsd * factor * 100m, 0, MidpointRounding.AwayFromZero);
        if (amountCents <= 0)
        {
            throw new Domain.Common.DomainRuleViolationException("PAYMOB_AMOUNT_INVALID", "Paymob payment amount must be positive.");
        }

        var nameParts = (customer.FullName ?? "SouqCore Customer")
            .Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var firstName = nameParts.Length > 0 ? nameParts[0] : "SouqCore";
        var lastName = nameParts.Length > 1 ? nameParts[1] : "Customer";

        var itemDtos = items.Select(i =>
        {
            var unitCents = (long)decimal.Round(i.UnitPriceUsd * factor * 100m, 0, MidpointRounding.AwayFromZero);
            return new
            {
                name = i.Name,
                amount = unitCents,
                description = i.Description,
                quantity = i.Quantity
            };
        }).ToList();

        // Keep intention total exact even when promo coupons or rounding cause itemsSum != amountCents
        var itemsSum = itemDtos.Sum(i => i.amount * i.quantity);
        if (itemsSum != amountCents && itemDtos.Count > 0)
        {
            var summaryName = itemDtos.Count == 1
                ? $"{itemDtos[0].name} (Order {orderNumber})"
                : $"SouqCore Order {orderNumber} ({itemDtos.Sum(i => i.quantity)} items)";
            itemDtos =
            [
                new
                {
                    name = summaryName,
                    amount = amountCents,
                    description = $"Discounted order total for {orderNumber}",
                    quantity = 1
                }
            ];
        }

        var resolvedRedirect = !string.IsNullOrWhiteSpace(redirectionUrl)
            ? redirectionUrl.Trim()
            : (configuration["Paymob:DefaultRedirectionUrl"] ?? "https://localhost:4200/checkout/paymob-callback");

        var payload = new Dictionary<string, object?>
        {
            ["amount"] = amountCents,
            ["currency"] = Currency,
            ["payment_methods"] = new[] { CardIntegrationId },
            ["items"] = itemDtos,
            ["billing_data"] = new
            {
                first_name = firstName,
                last_name = lastName,
                phone_number = "+201000000000",
                email = customer.Email,
                country = "EG",
                city = string.IsNullOrWhiteSpace(customer.City) ? "Cairo" : customer.City,
                street = string.IsNullOrWhiteSpace(customer.Address) ? "Tahrir Sq" : customer.Address,
                apartment = "1",
                building = "1"
            },
            ["customer"] = new
            {
                first_name = firstName,
                last_name = lastName,
                email = customer.Email
            },
            ["special_reference"] = orderNumber,
            ["redirection_url"] = resolvedRedirect,
            ["extras"] = new { masterOrderId = masterOrderId.ToString() }
        };

        var notificationUrl = configuration["Paymob:NotificationUrl"];
        if (!string.IsNullOrWhiteSpace(notificationUrl))
        {
            payload["notification_url"] = notificationUrl;
        }

        using var req = new HttpRequestMessage(HttpMethod.Post, $"{BaseUrl}/v1/intention/");
        req.Headers.Authorization = new AuthenticationHeaderValue("Token", SecretKey);
        req.Content = JsonContent.Create(payload);

        using var resp = await httpClient.SendAsync(req, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);

        if (!resp.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"Paymob Intention API returned {(int)resp.StatusCode}: {body}");
        }

        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;

        var intentionId = root.TryGetProperty("id", out var idEl) ? (idEl.GetString() ?? string.Empty) : string.Empty;
        var clientSecret = root.TryGetProperty("client_secret", out var csEl)
            ? (csEl.GetString() ?? throw new InvalidOperationException("Paymob response missing client_secret."))
            : throw new InvalidOperationException("Paymob response missing client_secret.");
        var orderId = root.TryGetProperty("intention_order_id", out var oidEl) && oidEl.TryGetInt64(out var parsedOid)
            ? parsedOid
            : throw new InvalidOperationException("Paymob response missing intention_order_id.");

        var checkoutUrl = $"{UnifiedCheckoutBaseUrl}/?publicKey={Uri.EscapeDataString(PublicKey)}&clientSecret={Uri.EscapeDataString(clientSecret)}";

        return new PaymobIntentionResult(orderId, intentionId, clientSecret, checkoutUrl, amountCents, Currency);
    }

    public VerifiedPaymobCallback VerifyAndParseWebhookJson(string payloadJson, string? hmacParam)
    {
        if (string.IsNullOrWhiteSpace(payloadJson))
        {
            throw new UnauthorizedAppException("PAYMOB_PAYLOAD_EMPTY", "Paymob webhook payload is empty.");
        }

        using var doc = JsonDocument.Parse(payloadJson);
        var root = doc.RootElement;
        var obj = root.TryGetProperty("obj", out var objProp) ? objProp : root;

        var receivedHmac = !string.IsNullOrWhiteSpace(hmacParam)
            ? hmacParam.Trim()
            : (root.TryGetProperty("hmac", out var h) ? h.GetString()?.Trim() : null);

        if (string.IsNullOrWhiteSpace(receivedHmac))
        {
            throw new UnauthorizedAppException("PAYMOB_HMAC_MISSING", "Paymob HMAC signature is missing.");
        }

        var concatenated = BuildConcatenatedFromJson(obj);
        VerifyHmacOrThrow(concatenated, receivedHmac);

        var txnId = ReadJsonString(obj, "id");
        var orderEl = obj.TryGetProperty("order", out var o) ? o : default;
        var orderIdStr = orderEl.ValueKind == JsonValueKind.Object ? ReadJsonString(orderEl, "id") : ReadJsonString(obj, "order");
        var merchantRef = orderEl.ValueKind == JsonValueKind.Object ? ReadJsonString(orderEl, "merchant_order_id") : null;
        if (!long.TryParse(orderIdStr, out var paymobOrderId))
        {
            throw new UnauthorizedAppException("PAYMOB_ORDER_INVALID", "Paymob order id is missing.");
        }

        var success = ReadJsonBool(obj, "success");
        var pending = ReadJsonBool(obj, "pending");
        var errorOccured = ReadJsonBool(obj, "error_occured");
        var isVoided = ReadJsonBool(obj, "is_voided");
        var isRefunded = ReadJsonBool(obj, "is_refunded");
        var effectiveSuccess = success && !errorOccured && !isVoided && !isRefunded;
        var amountCents = long.TryParse(ReadJsonString(obj, "amount_cents"), out var cents) ? cents : 0L;
        var currency = ReadJsonString(obj, "currency");

        return new VerifiedPaymobCallback(
            $"txn_{txnId}",
            paymobOrderId,
            merchantRef,
            txnId,
            effectiveSuccess,
            pending,
            amountCents,
            string.IsNullOrWhiteSpace(currency) ? Currency : currency,
            payloadJson);
    }

    public VerifiedPaymobCallback VerifyAndParseQueryCallback(IReadOnlyDictionary<string, string> queryParams)
    {
        if (queryParams is null || !queryParams.TryGetValue("hmac", out var receivedHmac) || string.IsNullOrWhiteSpace(receivedHmac))
        {
            throw new UnauthorizedAppException("PAYMOB_HMAC_MISSING", "Paymob HMAC query parameter is missing.");
        }

        var concatenated = BuildConcatenatedFromDictionary(queryParams);
        VerifyHmacOrThrow(concatenated, receivedHmac.Trim());

        var txnId = GetDict(queryParams, "id");
        var orderRaw = GetDict(queryParams, "order");
        if (string.IsNullOrWhiteSpace(orderRaw))
        {
            orderRaw = GetDict(queryParams, "order_id");
        }
        if (!long.TryParse(orderRaw, out var paymobOrderId))
        {
            throw new UnauthorizedAppException("PAYMOB_ORDER_INVALID", "Paymob order id is missing.");
        }

        var merchantRef = GetDict(queryParams, "merchant_order_id");
        var success = ParseBoolString(GetDict(queryParams, "success"));
        var pending = ParseBoolString(GetDict(queryParams, "pending"));
        var errorOccured = ParseBoolString(GetDict(queryParams, "error_occured"));
        var isVoided = ParseBoolString(GetDict(queryParams, "is_voided"));
        var isRefunded = ParseBoolString(GetDict(queryParams, "is_refunded"));
        var effectiveSuccess = success && !errorOccured && !isVoided && !isRefunded;
        var amountCents = long.TryParse(GetDict(queryParams, "amount_cents"), out var cents) ? cents : 0L;
        var currency = GetDict(queryParams, "currency");

        return new VerifiedPaymobCallback(
            $"txn_{txnId}",
            paymobOrderId,
            string.IsNullOrWhiteSpace(merchantRef) ? null : merchantRef,
            txnId,
            effectiveSuccess,
            pending,
            amountCents,
            string.IsNullOrWhiteSpace(currency) ? Currency : currency,
            JsonSerializer.Serialize(queryParams));
    }

    public async Task<string> RefundTransactionAsync(string transactionId, decimal amountUsd, CancellationToken ct)
    {
        var effectiveRate = await ResolveEffectiveUsdToEgpRateAsync(ct);
        var factor = string.Equals(Currency, "USD", StringComparison.OrdinalIgnoreCase) ? 1m : effectiveRate;
        var amountCents = (long)decimal.Round(amountUsd * factor * 100m, 0, MidpointRounding.AwayFromZero);

        if (string.IsNullOrWhiteSpace(ApiKey) || !long.TryParse(transactionId, out var numericTxnId))
        {
            return $"re_paymob_sim_{Guid.NewGuid():N}"[..24];
        }

        using var authResp = await httpClient.PostAsJsonAsync(
            $"{BaseUrl}/api/auth/tokens",
            new { api_key = ApiKey },
            ct);
        if (!authResp.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"Paymob auth token failed: {(int)authResp.StatusCode}");
        }

        var authJson = await authResp.Content.ReadFromJsonAsync<JsonElement>(ct);
        var token = authJson.GetProperty("token").GetString();

        using var refundResp = await httpClient.PostAsJsonAsync(
            $"{BaseUrl}/api/acceptance/void_refund/refund",
            new { auth_token = token, transaction_id = numericTxnId, amount_cents = amountCents },
            ct);
        if (!refundResp.IsSuccessStatusCode)
        {
            var err = await refundResp.Content.ReadAsStringAsync(ct);
            throw new InvalidOperationException($"Paymob refund failed {(int)refundResp.StatusCode}: {err}");
        }

        var refundJson = await refundResp.Content.ReadFromJsonAsync<JsonElement>(ct);
        return refundJson.TryGetProperty("id", out var rid) ? $"re_paymob_{rid}" : $"re_paymob_{numericTxnId}";
    }

    private async Task<decimal> ResolveEffectiveUsdToEgpRateAsync(CancellationToken ct)
    {
        if (scopeFactory is not null)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var settingsRepo = scope.ServiceProvider.GetService<IPlatformSettingRepository>();
                if (settingsRepo is not null)
                {
                    var cfg = await settingsRepo.GetAsync(ct);
                    if (cfg is not null && cfg.UsdToEgpRate > 0m)
                    {
                        return cfg.UsdToEgpRate;
                    }
                }
            }
            catch
            {
                // Fallback safely to static configuration rate if DB lookup is unavailable
            }
        }

        return UsdToEgpRate;
    }

    internal string ComputeHmacSha512Hex(string concatenated)
    {
        using var hmac = new HMACSHA512(Encoding.UTF8.GetBytes(HmacSecret));
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(concatenated));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private void VerifyHmacOrThrow(string concatenated, string receivedHmac)
    {
        if (string.IsNullOrWhiteSpace(HmacSecret))
        {
            throw new UnauthorizedAppException("PAYMOB_NOT_CONFIGURED", "Paymob HMAC verification secret is not configured.");
        }

        var expectedHex = ComputeHmacSha512Hex(concatenated);
        var receivedHex = receivedHmac.Trim().ToLowerInvariant();

        if (!CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(expectedHex),
                Encoding.UTF8.GetBytes(receivedHex)))
        {
            throw new UnauthorizedAppException("PAYMOB_HMAC_INVALID", "Paymob HMAC signature verification failed.");
        }
    }

    internal static string BuildConcatenatedFromJson(JsonElement obj)
    {
        var orderEl = obj.TryGetProperty("order", out var o) ? o : default;
        var sourceEl = obj.TryGetProperty("source_data", out var s) ? s : default;

        return string.Concat(
            ReadJsonString(obj, "amount_cents"),
            ReadJsonString(obj, "created_at"),
            ReadJsonString(obj, "currency"),
            ReadJsonBoolStr(obj, "error_occured"),
            ReadJsonBoolStr(obj, "has_parent_transaction"),
            ReadJsonString(obj, "id"),
            ReadJsonString(obj, "integration_id"),
            ReadJsonBoolStr(obj, "is_3d_secure"),
            ReadJsonBoolStr(obj, "is_auth"),
            ReadJsonBoolStr(obj, "is_capture"),
            ReadJsonBoolStr(obj, "is_refunded"),
            ReadJsonBoolStr(obj, "is_standalone_payment"),
            ReadJsonBoolStr(obj, "is_voided"),
            orderEl.ValueKind == JsonValueKind.Object ? ReadJsonString(orderEl, "id") : ReadJsonString(obj, "order"),
            ReadJsonString(obj, "owner"),
            ReadJsonBoolStr(obj, "pending"),
            sourceEl.ValueKind == JsonValueKind.Object ? ReadJsonString(sourceEl, "pan") : string.Empty,
            sourceEl.ValueKind == JsonValueKind.Object ? ReadJsonString(sourceEl, "sub_type") : string.Empty,
            sourceEl.ValueKind == JsonValueKind.Object ? ReadJsonString(sourceEl, "type") : string.Empty,
            ReadJsonBoolStr(obj, "success"));
    }

    internal static string BuildConcatenatedFromDictionary(IReadOnlyDictionary<string, string> dict)
    {
        var orderVal = GetDict(dict, "order");
        if (string.IsNullOrEmpty(orderVal)) orderVal = GetDict(dict, "order_id");

        return string.Concat(
            GetDict(dict, "amount_cents"),
            GetDict(dict, "created_at"),
            GetDict(dict, "currency"),
            NormalizeBool(GetDict(dict, "error_occured")),
            NormalizeBool(GetDict(dict, "has_parent_transaction")),
            GetDict(dict, "id"),
            GetDict(dict, "integration_id"),
            NormalizeBool(GetDict(dict, "is_3d_secure")),
            NormalizeBool(GetDict(dict, "is_auth")),
            NormalizeBool(GetDict(dict, "is_capture")),
            NormalizeBool(GetDict(dict, "is_refunded")),
            NormalizeBool(GetDict(dict, "is_standalone_payment")),
            NormalizeBool(GetDict(dict, "is_voided")),
            orderVal,
            GetDict(dict, "owner"),
            NormalizeBool(GetDict(dict, "pending")),
            GetDict(dict, "source_data.pan"),
            GetDict(dict, "source_data.sub_type"),
            GetDict(dict, "source_data.type"),
            NormalizeBool(GetDict(dict, "success")));
    }

    private static string ReadJsonString(JsonElement el, string prop)
    {
        if (!el.TryGetProperty(prop, out var v)) return string.Empty;
        return v.ValueKind switch
        {
            JsonValueKind.String => v.GetString() ?? string.Empty,
            JsonValueKind.Number => v.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            JsonValueKind.Null or JsonValueKind.Undefined => string.Empty,
            _ => v.GetRawText()
        };
    }

    private static string ReadJsonBoolStr(JsonElement el, string prop) =>
        NormalizeBool(ReadJsonString(el, prop));

    private static bool ReadJsonBool(JsonElement el, string prop) =>
        ParseBoolString(ReadJsonString(el, prop));

    private static string GetDict(IReadOnlyDictionary<string, string> dict, string key) =>
        dict.TryGetValue(key, out var val) && val is not null ? val : string.Empty;

    private static bool ParseBoolString(string raw) =>
        string.Equals(raw, "true", StringComparison.OrdinalIgnoreCase) || raw == "1";

    private static string NormalizeBool(string raw) =>
        string.Equals(raw, "true", StringComparison.OrdinalIgnoreCase) ? "true"
        : string.Equals(raw, "false", StringComparison.OrdinalIgnoreCase) ? "false"
        : raw;
}
