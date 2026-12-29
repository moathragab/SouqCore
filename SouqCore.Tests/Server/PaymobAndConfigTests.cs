using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SouqCore.Application.Abstractions;
using SouqCore.Application.Features.Auth;
using SouqCore.Application.Features.Carts;
using SouqCore.Application.Features.Catalog;
using SouqCore.Application.Features.Orders;
using SouqCore.Domain.Enums;
using SouqCore.Infrastructure.Services;
using SouqCore.Server.Controllers.v1;
using SouqCore.Server.Realtime;

namespace SouqCore.Tests.Server;

[Collection("SouqCoreApi")]
public sealed class PaymobAndConfigTests(SouqCoreApiFactory baseFactory)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private const string TestPaymobPublic = "egy_pk_test_unit";
    private const string TestPaymobSecret = "egy_sk_test_unit";
    private const string TestPaymobHmac = "TEST_HMAC_SECRET_HEX_32_CHARS";

    [Fact]
    public async Task PublicConfig_PaymobCheckout_HmacSha512RedirectConfirm_And_WebhookDeduplication_Work_EndToEnd()
    {
        var stubHandler = new StubPaymobHttpMessageHandler();
        using var factory = baseFactory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, cfg) =>
            {
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Google:ClientId"] = "test-google-client.apps.googleusercontent.com",
                    ["Paymob:PublicKey"] = TestPaymobPublic,
                    ["Paymob:SecretKey"] = TestPaymobSecret,
                    ["Paymob:HmacSecret"] = TestPaymobHmac,
                    ["Paymob:CardIntegrationId"] = "6129007",
                    ["Paymob:Currency"] = "EGP",
                    ["Paymob:UsdToEgpRate"] = "50.00"
                });
            });

            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IPaymobGateway>();
                services.AddSingleton<IPaymobGateway>(sp =>
                    new PaymobGateway(new HttpClient(stubHandler), sp.GetRequiredService<IConfiguration>()));
            });
        });

        using var client = factory.CreateClient();

        // 1. Public config exposes non-secret client keys only
        var pubCfg = await client.GetFromJsonAsync<ConfigController.PublicClientConfigResponse>("/api/v1/config/public", JsonOptions);
        Assert.NotNull(pubCfg);
        Assert.Equal("test-google-client.apps.googleusercontent.com", pubCfg!.GoogleClientId);
        Assert.True(pubCfg.PaymobEnabled);
        Assert.Equal(TestPaymobPublic, pubCfg.PaymobPublicKey);
        Assert.Equal("EGP", pubCfg.PaymobCurrency);
        Assert.Contains("Paymob", pubCfg.EnabledPaymentProviders);
        Assert.Contains("Simulation", pubCfg.EnabledPaymentProviders);

        // 2. Login Customer and connect SignalR
        var loginResp = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginCommand("customer@souqcore.dev", "Customer123!"),
            JsonOptions);
        loginResp.EnsureSuccessStatusCode();
        var session = (await loginResp.Content.ReadFromJsonAsync<AuthSessionResponse>(JsonOptions))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.Tokens.AccessToken);

        var masterEvents = new ConcurrentQueue<JsonElement>();
        await using var hub = new HubConnectionBuilder()
            .WithUrl(new Uri(factory.Server.BaseAddress, SouqCoreHub.HubPath), opts =>
            {
                opts.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
                opts.AccessTokenProvider = () => Task.FromResult<string?>(session.Tokens.AccessToken);
            })
            .Build();
        hub.On<JsonElement>("MasterOrderUpdated", e => masterEvents.Enqueue(e));
        await hub.StartAsync();

        // 3. Checkout with PaymentProvider = "Paymob"
        var catalog = await client.GetFromJsonAsync<PagedResult<ProductSummaryDto>>("/api/v1/catalog/products", JsonOptions);
        var aura = catalog!.Items.Single(p => p.Sku == "AURA-01"); // $240 * 50 EGP = 12,000 EGP = 1,200,000 piastres

        var checkoutResp = await client.PostAsJsonAsync(
            "/api/v1/orders/checkout",
            new OrdersController.CreateCheckoutRequest(
                "Cairo",
                "10 Nile Corniche",
                $"paymob-e2e-{Guid.NewGuid():N}",
                [new CheckoutLineRequest(aura.Id, 1)],
                PaymentProvider: "Paymob",
                ReturnUrl: "https://localhost:50155/checkout/paymob-callback"),
            JsonOptions);

        Assert.Equal(HttpStatusCode.Created, checkoutResp.StatusCode);
        var checkout = (await checkoutResp.Content.ReadFromJsonAsync<CheckoutResponse>(JsonOptions))!;
        Assert.Equal("Paymob", checkout.PaymentProvider);
        Assert.Equal("egy_csk_test_stub_999", checkout.ClientSecret);
        Assert.Contains("publicKey=egy_pk_test_unit", checkout.CheckoutUrl);
        Assert.Contains("clientSecret=egy_csk_test_stub_999", checkout.CheckoutUrl);
        Assert.Equal(1_200_000L, stubHandler.LastIntentionAmountCents);
        Assert.Equal($"Token {TestPaymobSecret}", stubHandler.LastAuthHeader);

        // 4. Reject forged Paymob HMAC on browser redirect callback (401)
        var queryDict = new Dictionary<string, string>
        {
            ["amount_cents"] = "1200000",
            ["created_at"] = "2026-12-28T21:40:00",
            ["currency"] = "EGP",
            ["error_occured"] = "false",
            ["has_parent_transaction"] = "false",
            ["id"] = "777001",
            ["integration_id"] = "6129007",
            ["is_3d_secure"] = "true",
            ["is_auth"] = "false",
            ["is_capture"] = "false",
            ["is_refunded"] = "false",
            ["is_standalone_payment"] = "true",
            ["is_voided"] = "false",
            ["order"] = stubHandler.LastIntentionOrderId.ToString(),
            ["owner"] = "1001",
            ["pending"] = "false",
            ["source_data.pan"] = "1111",
            ["source_data.sub_type"] = "Visa",
            ["source_data.type"] = "card",
            ["success"] = "true",
            ["merchant_order_id"] = checkout.Order.OrderNumber
        };

        var forgedDict = new Dictionary<string, string>(queryDict) { ["hmac"] = "forged_bad_hmac" };
        var forgedResp = await client.PostAsJsonAsync("/api/v1/orders/paymob/confirm", forgedDict, JsonOptions);
        Assert.Equal(HttpStatusCode.Unauthorized, forgedResp.StatusCode);
        var problem = await forgedResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions);
        Assert.Equal("PAYMOB_HMAC_INVALID", problem?.Extensions["code"]?.ToString());

        // 5. Valid 20-field Paymob HMAC-SHA512 confirms order, emits SignalR Paid, and deduplicates webhook
        var paymobGateway = (PaymobGateway)factory.Services.GetRequiredService<IPaymobGateway>();
        var validHmac = paymobGateway.ComputeHmacSha512Hex(PaymobGateway.BuildConcatenatedFromDictionary(queryDict));
        queryDict["hmac"] = validHmac;

        var confirmResp = await client.PostAsJsonAsync("/api/v1/orders/paymob/confirm", queryDict, JsonOptions);
        Assert.Equal(HttpStatusCode.OK, confirmResp.StatusCode);
        var confirmResult = await confirmResp.Content.ReadFromJsonAsync<WebhookProcessResult>(JsonOptions);
        Assert.False(confirmResult!.AlreadyProcessed);

        // Wait for SignalR MasterOrderUpdated(Paid)
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline && masterEvents.IsEmpty)
        {
            await Task.Delay(50);
        }
        Assert.Contains(masterEvents, e => e.GetProperty("status").GetString() == "Paid");

        // Duplicate server-to-server Paymob Webhook with exact same transaction ID is ignored idempotently
        var webhookPayload = JsonSerializer.Serialize(new
        {
            type = "TRANSACTION",
            obj = new
            {
                id = 777001,
                pending = false,
                amount_cents = 1200000,
                success = true,
                is_auth = false,
                is_capture = false,
                is_standalone_payment = true,
                is_voided = false,
                is_refunded = false,
                is_3d_secure = true,
                integration_id = 6129007,
                has_parent_transaction = false,
                created_at = "2026-12-28T21:40:00",
                currency = "EGP",
                error_occured = false,
                owner = 1001,
                order = new { id = stubHandler.LastIntentionOrderId, merchant_order_id = checkout.Order.OrderNumber },
                source_data = new { pan = "1111", sub_type = "Visa", type = "card" }
            }
        });

        using var hookClient = factory.CreateClient();
        var dupHookResp = await hookClient.PostAsync(
            $"/api/v1/webhooks/paymob?hmac={validHmac}",
            new StringContent(webhookPayload, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, dupHookResp.StatusCode);
        var dupResult = await dupHookResp.Content.ReadFromJsonAsync<WebhookProcessResult>(JsonOptions);
        Assert.True(dupResult!.AlreadyProcessed);

        // 6. Refund the Paymob-paid vendor sub-order -> MasterOrder transitions to Refunded
        var paymobSubOrder = checkout.Order.VendorOrders.Single();
        var refundResp = await client.PostAsync($"/api/v1/orders/vendor-orders/{paymobSubOrder.Id}/refund", null);
        Assert.Equal(HttpStatusCode.OK, refundResp.StatusCode);
        var refundedOrder = await refundResp.Content.ReadFromJsonAsync<MasterOrderDto>(JsonOptions);
        Assert.Equal(MasterOrderStatus.Refunded, refundedOrder!.Status);
        Assert.Equal(VendorOrderStatus.Refunded, refundedOrder.VendorOrders.Single().Status);
    }

    [Fact]
    public async Task UploadedVendorImage_Is_Served_Over_Http_With_Security_Headers()
    {
        using var vendorClient = baseFactory.CreateClient();
        using var publicClient = baseFactory.CreateClient();

        var loginResp = await vendorClient.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginCommand("vendor.nord@souqcore.dev", "Vendor123!"),
            JsonOptions);
        loginResp.EnsureSuccessStatusCode();
        var session = (await loginResp.Content.ReadFromJsonAsync<AuthSessionResponse>(JsonOptions))!;
        vendorClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.Tokens.AccessToken);

        var pngBytes = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D };
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(pngBytes), "file", "audit-check.png");

        var uploadResp = await vendorClient.PostAsync("/api/v1/vendor/media/upload", form);
        Assert.Equal(HttpStatusCode.OK, uploadResp.StatusCode);
        var uploaded = await uploadResp.Content.ReadFromJsonAsync<VendorStudioController.MediaUploadResponse>(JsonOptions);
        Assert.NotNull(uploaded);
        Assert.StartsWith("/uploads/products/", uploaded!.Url, StringComparison.Ordinal);

        // Public GET of the dynamically uploaded file must return 200 image/png with exact bytes & security headers
        var fileResp = await publicClient.GetAsync(uploaded.Url);
        Assert.Equal(HttpStatusCode.OK, fileResp.StatusCode);
        Assert.Equal("image/png", fileResp.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", fileResp.Headers.GetValues("X-Content-Type-Options").Single());
        var downloaded = await fileResp.Content.ReadAsByteArrayAsync();
        Assert.Equal(pngBytes, downloaded);
    }

    [Fact]
    public async Task SimulatePayment_Handles_Success_Failure_And_Ownership_Isolation()
    {
        using var c1 = baseFactory.CreateClient();
        using var c2 = baseFactory.CreateClient();

        var s1 = (await (await c1.PostAsJsonAsync("/api/v1/auth/login", new LoginCommand("customer@souqcore.dev", "Customer123!"), JsonOptions))
            .Content.ReadFromJsonAsync<AuthSessionResponse>(JsonOptions))!;
        var s2 = (await (await c2.PostAsJsonAsync("/api/v1/auth/login", new LoginCommand("sara@souqcore.dev", "Customer123!"), JsonOptions))
            .Content.ReadFromJsonAsync<AuthSessionResponse>(JsonOptions))!;

        c1.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", s1.Tokens.AccessToken);
        c2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", s2.Tokens.AccessToken);

        var catalog = await c1.GetFromJsonAsync<PagedResult<ProductSummaryDto>>("/api/v1/catalog/products", JsonOptions);
        var coffee = catalog!.Items.Single(p => p.Sku == "SINAI-07");

        // 1. Simulated payment success
        var co1Resp = await c1.PostAsJsonAsync(
            "/api/v1/orders/checkout",
            new OrdersController.CreateCheckoutRequest("Cairo", "Maadi", $"sim-ok-{Guid.NewGuid():N}", [new CheckoutLineRequest(coffee.Id, 1)], "Simulation"),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, co1Resp.StatusCode);
        var co1 = (await co1Resp.Content.ReadFromJsonAsync<CheckoutResponse>(JsonOptions))!;

        // Customer 2 cannot simulate Customer 1's order -> 403 Forbidden
        var hijackResp = await c2.PostAsJsonAsync(
            $"/api/v1/orders/{co1.Order.Id}/simulate-payment",
            new OrdersController.SimulatePaymentRequest(Succeeded: true),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Forbidden, hijackResp.StatusCode);

        // Customer 1 simulates success -> Paid
        var okResp = await c1.PostAsJsonAsync(
            $"/api/v1/orders/{co1.Order.Id}/simulate-payment",
            new OrdersController.SimulatePaymentRequest(Succeeded: true),
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, okResp.StatusCode);

        var myOrders = await c1.GetFromJsonAsync<IReadOnlyList<MasterOrderDto>>("/api/v1/orders/my", JsonOptions);
        Assert.Contains(myOrders!, o => o.Id == co1.Order.Id && o.Status == MasterOrderStatus.Paid);

        // 2. Simulated payment failure cancels order & restores stock
        var stockBefore = (await c1.GetFromJsonAsync<ProductDetailDto>($"/api/v1/catalog/products/{coffee.Id}", JsonOptions))!.AvailableQuantity;
        var co2Resp = await c1.PostAsJsonAsync(
            "/api/v1/orders/checkout",
            new OrdersController.CreateCheckoutRequest("Cairo", "Maadi", $"sim-fail-{Guid.NewGuid():N}", [new CheckoutLineRequest(coffee.Id, 2)], "Simulation"),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, co2Resp.StatusCode);
        var co2 = (await co2Resp.Content.ReadFromJsonAsync<CheckoutResponse>(JsonOptions))!;

        var failResp = await c1.PostAsJsonAsync(
            $"/api/v1/orders/{co2.Order.Id}/simulate-payment",
            new OrdersController.SimulatePaymentRequest(Succeeded: false),
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, failResp.StatusCode);

        var stockAfter = (await c1.GetFromJsonAsync<ProductDetailDto>($"/api/v1/catalog/products/{coffee.Id}", JsonOptions))!.AvailableQuantity;
        Assert.Equal(stockBefore, stockAfter);
    }

    [Fact]
    public async Task Checkout_Preserves_Cart_Until_Payment_Succeeds_And_On_Failure_Or_Cancel()
    {
        using var client = baseFactory.CreateClient();
        var session = (await (await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginCommand("sara@souqcore.dev", "Customer123!"),
            JsonOptions)).Content.ReadFromJsonAsync<AuthSessionResponse>(JsonOptions))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.Tokens.AccessToken);

        var catalog = await client.GetFromJsonAsync<PagedResult<ProductSummaryDto>>("/api/v1/catalog/products", JsonOptions);
        var coffee = catalog!.Items.Single(p => p.Sku == "SINAI-07");

        // Clear any pre-existing cart items then add 1 item
        await client.DeleteAsync("/api/v1/cart");
        var addResp = await client.PostAsJsonAsync("/api/v1/cart/items", new AddToCartCommand(coffee.Id, 1), JsonOptions);
        addResp.EnsureSuccessStatusCode();

        // 1. Checkout from cart -> unpaid reservation must NOT empty the cart
        var co1Resp = await client.PostAsJsonAsync(
            "/api/v1/orders/checkout",
            new OrdersController.CreateCheckoutRequest("Alexandria", "15 Corniche Rd", $"cart-keep-1-{Guid.NewGuid():N}", null, "Simulation"),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, co1Resp.StatusCode);
        var co1 = (await co1Resp.Content.ReadFromJsonAsync<CheckoutResponse>(JsonOptions))!;

        var cartWhileReserved = await client.GetFromJsonAsync<CartDto>("/api/v1/cart", JsonOptions);
        Assert.Equal(1, cartWhileReserved!.TotalItemCount);

        // 2. Payment fails -> cart is STILL intact
        var failResp = await client.PostAsJsonAsync(
            $"/api/v1/orders/{co1.Order.Id}/simulate-payment",
            new OrdersController.SimulatePaymentRequest(Succeeded: false),
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, failResp.StatusCode);

        var cartAfterFail = await client.GetFromJsonAsync<CartDto>("/api/v1/cart", JsonOptions);
        Assert.Equal(1, cartAfterFail!.TotalItemCount);

        // 3. Checkout again & cancel before paying -> cart is STILL intact
        var co2Resp = await client.PostAsJsonAsync(
            "/api/v1/orders/checkout",
            new OrdersController.CreateCheckoutRequest("Alexandria", "15 Corniche Rd", $"cart-keep-2-{Guid.NewGuid():N}", null, "Simulation"),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, co2Resp.StatusCode);
        var co2 = (await co2Resp.Content.ReadFromJsonAsync<CheckoutResponse>(JsonOptions))!;

        var cancelResp = await client.PostAsync($"/api/v1/orders/{co2.Order.Id}/cancel", null);
        Assert.Equal(HttpStatusCode.OK, cancelResp.StatusCode);

        var cartAfterCancel = await client.GetFromJsonAsync<CartDto>("/api/v1/cart", JsonOptions);
        Assert.Equal(1, cartAfterCancel!.TotalItemCount);

        // 4. Checkout again & payment succeeds -> cart is NOW cleared
        var co3Resp = await client.PostAsJsonAsync(
            "/api/v1/orders/checkout",
            new OrdersController.CreateCheckoutRequest("Alexandria", "15 Corniche Rd", $"cart-keep-3-{Guid.NewGuid():N}", null, "Simulation"),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, co3Resp.StatusCode);
        var co3 = (await co3Resp.Content.ReadFromJsonAsync<CheckoutResponse>(JsonOptions))!;

        var okResp = await client.PostAsJsonAsync(
            $"/api/v1/orders/{co3.Order.Id}/simulate-payment",
            new OrdersController.SimulatePaymentRequest(Succeeded: true),
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, okResp.StatusCode);

        var cartAfterPaid = await client.GetFromJsonAsync<CartDto>("/api/v1/cart", JsonOptions);
        Assert.Equal(0, cartAfterPaid!.TotalItemCount);
    }

    [Fact]
    public async Task Paymob_Checkout_With_Coupon_Charges_Exact_Discounted_Amount()
    {
        var stubHandler = new StubPaymobHttpMessageHandler();
        using var factory = baseFactory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Paymob:PublicKey"] = TestPaymobPublic,
                    ["Paymob:SecretKey"] = TestPaymobSecret,
                    ["Paymob:HmacSecret"] = TestPaymobHmac,
                    ["Paymob:CardIntegrationId"] = "6129007",
                    ["Paymob:Currency"] = "EGP",
                    ["Paymob:UsdToEgpRate"] = "50.0"
                });
            });
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IPaymobGateway>();
                services.AddSingleton<IPaymobGateway>(sp =>
                    new PaymobGateway(new HttpClient(stubHandler), sp.GetRequiredService<IConfiguration>()));
            });
        });

        using var client = factory.CreateClient();
        var loginResp = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginCommand("customer@souqcore.dev", "Customer123!"),
            JsonOptions);
        loginResp.EnsureSuccessStatusCode();
        var session = (await loginResp.Content.ReadFromJsonAsync<AuthSessionResponse>(JsonOptions))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.Tokens.AccessToken);

        var catalog = await client.GetFromJsonAsync<PagedResult<ProductSummaryDto>>("/api/v1/catalog/products", JsonOptions);
        var aura = catalog!.Items.Single(p => p.Sku == "AURA-01"); // $240 - 10% WELCOME10 = $216 * 50 EGP = 10,800 EGP = 1,080,000 piastres

        var checkoutResp = await client.PostAsJsonAsync(
            "/api/v1/orders/checkout",
            new OrdersController.CreateCheckoutRequest(
                "Cairo",
                "10 Nile Corniche",
                $"paymob-coupon-{Guid.NewGuid():N}",
                [new CheckoutLineRequest(aura.Id, 1)],
                PaymentProvider: "Paymob",
                ReturnUrl: "https://localhost:50155/checkout/paymob-callback",
                CouponCode: "WELCOME10"),
            JsonOptions);

        Assert.Equal(HttpStatusCode.Created, checkoutResp.StatusCode);
        var checkout = (await checkoutResp.Content.ReadFromJsonAsync<CheckoutResponse>(JsonOptions))!;
        Assert.Equal(216.00m, checkout.Order.TotalAmount);
        Assert.Equal(24.00m, checkout.Order.DiscountAmount);
        Assert.Equal(1_080_000L, stubHandler.LastIntentionAmountCents);

        // Cleanly release reservation so stock isn't left held
        var cancelResp = await client.PostAsync($"/api/v1/orders/{checkout.Order.Id}/cancel", null);
        Assert.Equal(HttpStatusCode.OK, cancelResp.StatusCode);
    }

    private sealed class StubPaymobHttpMessageHandler : HttpMessageHandler
    {
        private static long _nextOrderId = 88000000;
        public long LastIntentionOrderId { get; private set; }
        public long LastIntentionAmountCents { get; private set; }
        public string? LastAuthHeader { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastAuthHeader = request.Headers.Authorization?.ToString();
            var raw = request.Content is not null ? await request.Content.ReadAsStringAsync(cancellationToken) : "{}";
            using var doc = JsonDocument.Parse(raw);
            LastIntentionAmountCents = doc.RootElement.TryGetProperty("amount", out var a) ? a.GetInt64() : 0;

            LastIntentionOrderId = Interlocked.Increment(ref _nextOrderId);
            var json = JsonSerializer.Serialize(new
            {
                id = $"intention_stub_{LastIntentionOrderId}",
                intention_order_id = LastIntentionOrderId,
                client_secret = "egy_csk_test_stub_999"
            });

            return new HttpResponseMessage(HttpStatusCode.Created)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
        }
    }
}
