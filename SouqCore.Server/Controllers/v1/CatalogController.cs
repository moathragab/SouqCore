using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SouqCore.Application.Abstractions;
using SouqCore.Application.Features.Account;
using SouqCore.Application.Features.Catalog;
using SouqCore.Server.Security;

namespace SouqCore.Server.Controllers.v1;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/catalog")]
[Produces("application/json")]
public sealed class CatalogController(IDispatcher dispatcher) : ControllerBase
{
    public sealed record SubmitReviewRequest(int Rating, string Title, string Comment);

    [HttpGet("products")]
    [AllowAnonymous]
    [ProducesResponseType<PagedResult<ProductSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<ProductSummaryDto>>> SearchProducts(
        [FromQuery] SearchProductsQuery query,
        CancellationToken ct)
    {
        var result = await dispatcher.SendQueryAsync(query, ct);
        return Ok(result);
    }

    [HttpGet("products/{productId:guid}")]
    [AllowAnonymous]
    [ProducesResponseType<ProductDetailDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ProductDetailDto>> GetProduct(Guid productId, CancellationToken ct)
    {
        var product = await dispatcher.SendQueryAsync(new GetProductByIdQuery(productId), ct);
        return Ok(product);
    }

    [HttpGet("products/{productId:guid}/reviews")]
    [AllowAnonymous]
    [ProducesResponseType<ProductReviewsSummaryDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ProductReviewsSummaryDto>> GetProductReviews(Guid productId, CancellationToken ct) =>
        Ok(await dispatcher.SendQueryAsync(new GetProductReviewsQuery(productId), ct));

    [HttpPost("products/{productId:guid}/reviews")]
    [Authorize(Policy = SecurityPolicyNames.CustomerOnly)]
    [ProducesResponseType<ProductReviewsSummaryDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ProductReviewsSummaryDto>> SubmitProductReview(
        Guid productId,
        [FromBody] SubmitReviewRequest request,
        CancellationToken ct) =>
        Ok(await dispatcher.SendCommandAsync(new SubmitProductReviewCommand(productId, request.Rating, request.Title, request.Comment), ct));

    [HttpGet("vendors")]
    [AllowAnonymous]
    [ProducesResponseType<IReadOnlyList<VendorSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<VendorSummaryDto>>> GetApprovedVendors(CancellationToken ct)
    {
        var vendors = await dispatcher.SendQueryAsync(new GetApprovedVendorsQuery(), ct);
        return Ok(vendors);
    }

    [HttpGet("coupons/validate")]
    [AllowAnonymous]
    [EnableRateLimiting("checkout")]
    [ProducesResponseType<CouponPreviewDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<CouponPreviewDto>> ValidateCoupon(
        [FromQuery] string code,
        [FromQuery] decimal subtotalUsd,
        CancellationToken ct) =>
        Ok(await dispatcher.SendQueryAsync(new ValidateCouponQuery(code, subtotalUsd), ct));
}
