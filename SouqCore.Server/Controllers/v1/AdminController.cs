using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SouqCore.Application.Abstractions;
using SouqCore.Application.Features.Admin;
using SouqCore.Application.Features.Orders;
using SouqCore.Server.Security;

namespace SouqCore.Server.Controllers.v1;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/admin")]
[Authorize(Policy = SecurityPolicyNames.AdminOnly)]
[Produces("application/json")]
public sealed class AdminController(IDispatcher dispatcher) : ControllerBase
{
    public sealed record ReviewVendorStatusRequest(bool Approve, decimal? CommissionRate = null, string? Note = null);
    public sealed record ReleaseExpiredResponse(int ReleasedCount);
    public sealed record SetActiveRequest(bool IsActive);

    [HttpGet("dashboard")]
    [ProducesResponseType<AdminDashboardDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AdminDashboardDto>> Dashboard(CancellationToken ct) =>
        Ok(await dispatcher.SendQueryAsync(new GetAdminDashboardQuery(), ct));

    [HttpPatch("vendors/{vendorStoreId:guid}/review")]
    [ProducesResponseType<AdminVendorDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AdminVendorDto>> ReviewVendorStatus(
        Guid vendorStoreId,
        [FromBody] ReviewVendorStatusRequest request,
        CancellationToken ct) =>
        Ok(await dispatcher.SendCommandAsync(
            new ReviewVendorStatusCommand(vendorStoreId, request.Approve, request.CommissionRate, request.Note),
            ct));

    [HttpGet("users")]
    [ProducesResponseType<IReadOnlyList<AdminUserDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<AdminUserDto>>> Users(CancellationToken ct) =>
        Ok(await dispatcher.SendQueryAsync(new GetAdminUsersQuery(), ct));

    [HttpPatch("users/{userId:guid}/status")]
    [ProducesResponseType<AdminUserDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AdminUserDto>> SetUserActive(
        Guid userId,
        [FromBody] SetActiveRequest request,
        CancellationToken ct) =>
        Ok(await dispatcher.SendCommandAsync(new SetUserActiveCommand(userId, request.IsActive), ct));

    [HttpGet("catalog")]
    [ProducesResponseType<IReadOnlyList<AdminProductDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<AdminProductDto>>> Catalog(CancellationToken ct) =>
        Ok(await dispatcher.SendQueryAsync(new GetAdminCatalogQuery(), ct));

    [HttpPatch("catalog/{productId:guid}/moderate")]
    [ProducesResponseType<AdminProductDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AdminProductDto>> ModerateProduct(
        Guid productId,
        [FromBody] SetActiveRequest request,
        CancellationToken ct) =>
        Ok(await dispatcher.SendCommandAsync(new AdminModerateProductCommand(productId, request.IsActive), ct));

    [HttpGet("orders")]
    [ProducesResponseType<IReadOnlyList<AdminOrderSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<AdminOrderSummaryDto>>> Orders(CancellationToken ct) =>
        Ok(await dispatcher.SendQueryAsync(new GetAdminOrdersQuery(), ct));

    [HttpPost("orders/vendor-orders/{vendorOrderId:guid}/refund-decision")]
    [ProducesResponseType<MasterOrderDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<MasterOrderDto>> ReviewVendorOrderRefund(
        Guid vendorOrderId,
        [FromBody] RefundDecisionRequest request,
        CancellationToken ct) =>
        Ok(await dispatcher.SendCommandAsync(
            new ReviewVendorOrderRefundCommand(vendorOrderId, request.Approve, request.Note),
            ct));

    [HttpGet("coupons")]
    [ProducesResponseType<IReadOnlyList<CouponDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<CouponDto>>> Coupons(CancellationToken ct) =>
        Ok(await dispatcher.SendQueryAsync(new GetAdminCouponsQuery(), ct));

    [HttpPost("coupons")]
    [ProducesResponseType<CouponDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<CouponDto>> CreateCoupon(
        [FromBody] CreateCouponCommand command,
        CancellationToken ct)
    {
        var created = await dispatcher.SendCommandAsync(command, ct);
        return CreatedAtAction(nameof(Coupons), new { version = "1.0" }, created);
    }

    [HttpPatch("coupons/{couponId:guid}/toggle")]
    [ProducesResponseType<CouponDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<CouponDto>> ToggleCoupon(
        Guid couponId,
        [FromBody] SetActiveRequest request,
        CancellationToken ct) =>
        Ok(await dispatcher.SendCommandAsync(new ToggleCouponCommand(couponId, request.IsActive), ct));

    [HttpGet("settings")]
    [ProducesResponseType<PlatformSettingsDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PlatformSettingsDto>> GetSettings(CancellationToken ct) =>
        Ok(await dispatcher.SendQueryAsync(new GetPlatformSettingsQuery(), ct));

    [HttpPut("settings")]
    [ProducesResponseType<PlatformSettingsDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PlatformSettingsDto>> UpdateSettings(
        [FromBody] UpdatePlatformSettingsCommand command,
        CancellationToken ct) =>
        Ok(await dispatcher.SendCommandAsync(command, ct));

    [HttpPost("jobs/release-expired-reservations")]
    [ProducesResponseType<ReleaseExpiredResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ReleaseExpiredResponse>> ReleaseExpiredReservations(CancellationToken ct)
    {
        var count = await dispatcher.SendCommandAsync(new ReleaseExpiredReservationsCommand(), ct);
        return Ok(new ReleaseExpiredResponse(count));
    }
}
