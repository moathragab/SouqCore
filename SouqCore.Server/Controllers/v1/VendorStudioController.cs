using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SouqCore.Application.Abstractions;
using SouqCore.Application.Common;
using SouqCore.Application.Features.Catalog;
using SouqCore.Application.Features.Orders;
using SouqCore.Application.Features.VendorStudio;
using SouqCore.Domain.Enums;
using SouqCore.Server.Security;

namespace SouqCore.Server.Controllers.v1;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/vendor")]
[Authorize(Policy = SecurityPolicyNames.VendorOnly)]
[Produces("application/json")]
public sealed class VendorStudioController(
    IDispatcher dispatcher,
    IMediaStorageService mediaStorage) : ControllerBase
{
    public sealed record UpdateProductDetailsRequest(
        string NameEn,
        string NameAr,
        string Category,
        string DescriptionEn,
        string DescriptionAr,
        decimal Price,
        string ImageUrl,
        bool IsActive);

    public sealed record UpdateProductStockRequest(decimal? NewPrice, int? NewAvailableStock);

    public sealed record AdvanceVendorOrderStatusRequest(VendorOrderStatus TargetStatus, string? TrackingCode = null);

    public sealed record MediaUploadResponse(string Url);

    [HttpGet("dashboard")]
    [ProducesResponseType<VendorDashboardDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<VendorDashboardDto>> Dashboard(CancellationToken ct)
    {
        var dashboard = await dispatcher.SendQueryAsync(new GetVendorDashboardQuery(), ct);
        return Ok(dashboard);
    }

    [HttpPost("products")]
    [ProducesResponseType<ProductDetailDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<ProductDetailDto>> CreateProduct(
        [FromBody] CreateProductCommand command,
        CancellationToken ct)
    {
        var created = await dispatcher.SendCommandAsync(command, ct);
        return CreatedAtAction(nameof(CatalogController.GetProduct), "Catalog", new { version = "1.0", productId = created.Id }, created);
    }

    [HttpPut("products/{productId:guid}")]
    [ProducesResponseType<ProductDetailDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ProductDetailDto>> UpdateProductDetails(
        Guid productId,
        [FromBody] UpdateProductDetailsRequest request,
        CancellationToken ct)
    {
        var updated = await dispatcher.SendCommandAsync(
            new UpdateProductDetailsCommand(
                productId,
                request.NameEn,
                request.NameAr,
                request.Category,
                request.DescriptionEn,
                request.DescriptionAr,
                request.Price,
                request.ImageUrl,
                request.IsActive),
            ct);

        return Ok(updated);
    }

    [HttpPatch("products/{productId:guid}/stock")]
    [ProducesResponseType<ProductDetailDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ProductDetailDto>> UpdateProductStock(
        Guid productId,
        [FromBody] UpdateProductStockRequest request,
        CancellationToken ct)
    {
        var updated = await dispatcher.SendCommandAsync(
            new UpdateProductStockCommand(productId, request.NewPrice, request.NewAvailableStock),
            ct);

        return Ok(updated);
    }

    [HttpPost("media/upload")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(6_000_000)]
    [ProducesResponseType<MediaUploadResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<MediaUploadResponse>> UploadProductMedia(
        IFormFile? file,
        CancellationToken ct)
    {
        if (file is null || file.Length == 0)
        {
            throw new ValidationFailureException(new Dictionary<string, string[]>
            {
                ["file"] = ["A non-empty image file (PNG, JPG, or WEBP) is required."]
            });
        }

        await using var stream = file.OpenReadStream();
        var url = await mediaStorage.UploadProductImageAsync(stream, file.FileName, file.ContentType, ct);
        return Ok(new MediaUploadResponse(url));
    }

    [HttpPatch("orders/{vendorOrderId:guid}/status")]
    [ProducesResponseType<VendorOrderDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<VendorOrderDto>> AdvanceOrderStatus(
        Guid vendorOrderId,
        [FromBody] AdvanceVendorOrderStatusRequest request,
        CancellationToken ct)
    {
        var updated = await dispatcher.SendCommandAsync(
            new AdvanceVendorOrderStatusCommand(vendorOrderId, request.TargetStatus, request.TrackingCode),
            ct);

        return Ok(updated);
    }

    [HttpPost("orders/{vendorOrderId:guid}/refund-decision")]
    [ProducesResponseType<MasterOrderDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<MasterOrderDto>> ReviewOrderRefund(
        Guid vendorOrderId,
        [FromBody] RefundDecisionRequest request,
        CancellationToken ct)
    {
        var updated = await dispatcher.SendCommandAsync(
            new ReviewVendorOrderRefundCommand(vendorOrderId, request.Approve, request.Note),
            ct);

        return Ok(updated);
    }

    [HttpPut("settings")]
    [ProducesResponseType<VendorSummaryDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<VendorSummaryDto>> UpdateStoreSettings(
        [FromBody] UpdateVendorSettingsCommand command,
        CancellationToken ct) =>
        Ok(await dispatcher.SendCommandAsync(command, ct));
}
