using FluentValidation;
using SouqCore.Application.Abstractions;
using SouqCore.Application.Common;
using SouqCore.Domain.Common;
using SouqCore.Domain.Entities;
using SouqCore.Domain.Enums;

namespace SouqCore.Application.Features.Carts;

public sealed record CartItemDto(
    Guid ProductId,
    string Sku,
    string NameEn,
    string NameAr,
    string ImageUrl,
    decimal UnitPrice,
    int Quantity,
    decimal LineTotal,
    int AvailableStock);

public sealed record VendorCartGroupDto(
    Guid VendorStoreId,
    string VendorNameEn,
    string VendorNameAr,
    decimal Subtotal,
    IReadOnlyList<CartItemDto> Items);

public sealed record CartDto(
    Guid CartId,
    decimal TotalAmount,
    string Currency,
    int TotalItemCount,
    IReadOnlyList<VendorCartGroupDto> VendorGroups);

public sealed record GetMyCartQuery : IQuery<CartDto>;

internal sealed class GetMyCartHandler(
    ICurrentUserService currentUser,
    ICartRepository carts,
    IProductRepository products,
    IVendorStoreRepository stores,
    IInventoryRepository inventories) : IQueryHandler<GetMyCartQuery, CartDto>
{
    public async Task<CartDto> HandleAsync(GetMyCartQuery query, CancellationToken ct)
    {
        currentUser.RequireRole(UserRole.Customer);
        var customerId = currentUser.RequireUserId();

        var cart = await carts.GetByCustomerIdAsync(customerId, ct);
        if (cart is null || cart.Items.Count == 0)
        {
            return new CartDto(cart?.Id ?? Guid.Empty, 0m, "USD", 0, []);
        }

        var productMap = (await products.GetByIdsAsync(cart.Items.Select(i => i.ProductId).ToList(), ct))
            .ToDictionary(p => p.Id);
        var invMap = (await inventories.GetByProductIdsAsync(cart.Items.Select(i => i.ProductId).ToList(), ct))
            .ToDictionary(i => i.ProductId);
        var storeMap = (await stores.ListAllAsync(null, ct)).ToDictionary(s => s.Id);

        var groups = cart.Items
            .Where(i => productMap.ContainsKey(i.ProductId) && storeMap.ContainsKey(i.VendorStoreId))
            .GroupBy(i => i.VendorStoreId)
            .Select(g =>
            {
                var store = storeMap[g.Key];
                var items = g.Select(ci =>
                {
                    var p = productMap[ci.ProductId];
                    invMap.TryGetValue(ci.ProductId, out var inv);
                    return new CartItemDto(
                        p.Id,
                        p.Sku.Value,
                        p.NameEn,
                        p.NameAr,
                        p.ImageUrl,
                        p.Price.Amount,
                        ci.Quantity,
                        p.Price.Multiply(ci.Quantity).Amount,
                        inv?.AvailableQuantity ?? 0);
                }).ToList();

                return new VendorCartGroupDto(
                    store.Id,
                    store.NameEn,
                    store.NameAr,
                    items.Sum(i => i.LineTotal),
                    items);
            })
            .ToList();

        var currency = productMap.Values.FirstOrDefault()?.Price.Currency ?? "USD";
        return new CartDto(
            cart.Id,
            groups.Sum(g => g.Subtotal),
            currency,
            groups.Sum(g => g.Items.Sum(i => i.Quantity)),
            groups);
    }
}

public sealed record AddToCartCommand(Guid ProductId, int Quantity) : ICommand<CartDto>;

public sealed class AddToCartValidator : AbstractValidator<AddToCartCommand>
{
    public AddToCartValidator()
    {
        RuleFor(x => x.ProductId).NotEmpty();
        RuleFor(x => x.Quantity).InclusiveBetween(1, Cart.MaxQuantityPerLine);
    }
}

internal sealed class AddToCartHandler(
    ICurrentUserService currentUser,
    ICartRepository carts,
    IProductRepository products,
    IVendorStoreRepository stores,
    IInventoryRepository inventories,
    IUnitOfWork unitOfWork,
    IClock clock,
    IQueryHandler<GetMyCartQuery, CartDto> getCartHandler) : ICommandHandler<AddToCartCommand, CartDto>
{
    public async Task<CartDto> HandleAsync(AddToCartCommand command, CancellationToken ct)
    {
        currentUser.RequireRole(UserRole.Customer);
        var customerId = currentUser.RequireUserId();

        var product = await products.GetByIdAsync(command.ProductId, ct)
            ?? throw new NotFoundAppException("PRODUCT_NOT_FOUND", "Product was not found.");
        product.EnsurePurchasable();

        var store = await stores.GetByIdAsync(product.VendorStoreId, ct)
            ?? throw new NotFoundAppException("VENDOR_NOT_FOUND", "Vendor store was not found.");
        store.EnsureCanSell();

        var inv = await inventories.GetByProductIdAsync(product.Id, ct)
            ?? throw new NotFoundAppException("INVENTORY_NOT_FOUND", "Inventory record not found.");

        var now = clock.UtcNow;
        var cart = await carts.GetByCustomerIdAsync(customerId, ct);
        if (cart is null)
        {
            cart = Cart.Create(customerId, now);
            await carts.AddAsync(cart, ct);
        }

        var existingQty = cart.Items.FirstOrDefault(i => i.ProductId == product.Id)?.Quantity ?? 0;
        var desiredTotal = existingQty + command.Quantity;
        if (inv.AvailableQuantity < desiredTotal)
        {
            throw new InsufficientStockException(product.Id, desiredTotal, inv.AvailableQuantity);
        }

        cart.AddItem(product.Id, store.Id, command.Quantity, now);
        await unitOfWork.SaveChangesAsync(ct);

        return await getCartHandler.HandleAsync(new GetMyCartQuery(), ct);
    }
}

public sealed record UpdateCartItemCommand(Guid ProductId, int Quantity) : ICommand<CartDto>;

public sealed class UpdateCartItemValidator : AbstractValidator<UpdateCartItemCommand>
{
    public UpdateCartItemValidator()
    {
        RuleFor(x => x.ProductId).NotEmpty();
        RuleFor(x => x.Quantity).InclusiveBetween(0, Cart.MaxQuantityPerLine);
    }
}

internal sealed class UpdateCartItemHandler(
    ICurrentUserService currentUser,
    ICartRepository carts,
    IInventoryRepository inventories,
    IUnitOfWork unitOfWork,
    IClock clock,
    IQueryHandler<GetMyCartQuery, CartDto> getCartHandler) : ICommandHandler<UpdateCartItemCommand, CartDto>
{
    public async Task<CartDto> HandleAsync(UpdateCartItemCommand command, CancellationToken ct)
    {
        currentUser.RequireRole(UserRole.Customer);
        var customerId = currentUser.RequireUserId();

        var cart = await carts.GetByCustomerIdAsync(customerId, ct)
            ?? throw new NotFoundAppException("CART_NOT_FOUND", "Shopping cart not found.");

        if (command.Quantity > 0)
        {
            var inv = await inventories.GetByProductIdAsync(command.ProductId, ct)
                ?? throw new NotFoundAppException("INVENTORY_NOT_FOUND", "Inventory record not found.");
            if (inv.AvailableQuantity < command.Quantity)
            {
                throw new InsufficientStockException(command.ProductId, command.Quantity, inv.AvailableQuantity);
            }
        }

        cart.UpdateItemQuantity(command.ProductId, command.Quantity, clock.UtcNow);
        await unitOfWork.SaveChangesAsync(ct);

        return await getCartHandler.HandleAsync(new GetMyCartQuery(), ct);
    }
}

public sealed record ClearCartCommand : ICommand<bool>;

internal sealed class ClearCartHandler(
    ICurrentUserService currentUser,
    ICartRepository carts,
    IUnitOfWork unitOfWork,
    IClock clock) : ICommandHandler<ClearCartCommand, bool>
{
    public async Task<bool> HandleAsync(ClearCartCommand command, CancellationToken ct)
    {
        currentUser.RequireRole(UserRole.Customer);
        var customerId = currentUser.RequireUserId();

        var cart = await carts.GetByCustomerIdAsync(customerId, ct);
        if (cart is null) return true;

        cart.Clear(clock.UtcNow);
        await unitOfWork.SaveChangesAsync(ct);
        return true;
    }
}
