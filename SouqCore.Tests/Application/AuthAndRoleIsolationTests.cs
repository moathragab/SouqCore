using SouqCore.Application.Common;
using SouqCore.Application.Features.Admin;
using SouqCore.Application.Features.Auth;
using SouqCore.Application.Features.Carts;
using SouqCore.Application.Features.VendorStudio;
using SouqCore.Domain.Common;
using SouqCore.Domain.Entities;
using SouqCore.Domain.Enums;

namespace SouqCore.Tests.Application;

public class AuthAndRoleIsolationTests
{
    [Fact]
    public async Task Register_Login_And_DemoLogin_Support_All_Three_Roles_With_Strict_Validation()
    {
        using var harness = new TestAppHarness();

        // Weak password fails FluentValidation before handler runs
        await Assert.ThrowsAsync<ValidationFailureException>(() =>
            harness.Dispatcher.SendCommandAsync(new RegisterCustomerCommand("bad@souqcore.dev", "Omar", "weak")));

        var customerSession = await harness.Dispatcher.SendCommandAsync(
            new RegisterCustomerCommand("omar@souqcore.dev", "Omar Khaled", "Customer123!"));
        Assert.Equal(UserRole.Customer, customerSession.User.Role);
        Assert.Null(customerSession.User.VendorStoreId);

        // Duplicate email rejected
        var dupEx = await Assert.ThrowsAsync<ConflictAppException>(() =>
            harness.Dispatcher.SendCommandAsync(
                new RegisterCustomerCommand("omar@souqcore.dev", "Omar Clone", "Customer123!")));
        Assert.Equal("EMAIL_EXISTS", dupEx.Code);

        // Vendor registration starts Pending
        var vendorSession = await harness.Dispatcher.SendCommandAsync(
            new RegisterVendorCommand(
                "nord@souqcore.dev",
                "Nord Owner",
                "Vendor123!",
                "nord-audio",
                "Nord Audio",
                "نورد للصوتيات",
                "Studio gear",
                "معدات استوديو"));
        Assert.Equal(UserRole.Vendor, vendorSession.User.Role);
        Assert.Equal(VendorStatus.Pending, vendorSession.User.VendorStatus);

        // Seed Admin for demo login
        var admin = User.Create("admin@souqcore.dev", "Platform Admin", "HASH::Admin123!", UserRole.Admin, harness.Clock.UtcNow);
        await harness.Store.AddAsync(admin);

        // Demo login works for all 3 roles when enabled
        var demoAdmin = await harness.Dispatcher.SendCommandAsync(new DemoLoginCommand(UserRole.Admin));
        var demoVendor = await harness.Dispatcher.SendCommandAsync(new DemoLoginCommand(UserRole.Vendor));
        var demoCustomer = await harness.Dispatcher.SendCommandAsync(new DemoLoginCommand(UserRole.Customer));

        Assert.Equal(UserRole.Admin, demoAdmin.User.Role);
        Assert.Equal(UserRole.Vendor, demoVendor.User.Role);
        Assert.Equal(UserRole.Customer, demoCustomer.User.Role);

        // Demo login blocked when disabled
        harness.DemoOptions.Enabled = false;
        var disabledEx = await Assert.ThrowsAsync<ForbiddenAppException>(() =>
            harness.Dispatcher.SendCommandAsync(new DemoLoginCommand(UserRole.Customer)));
        Assert.Equal("DEMO_LOGIN_DISABLED", disabledEx.Code);
    }

    [Fact]
    public async Task Role_Boundaries_Strictly_Separate_Customer_Vendor_And_Admin_Portals()
    {
        using var harness = new TestAppHarness();
        var customer = await harness.Dispatcher.SendCommandAsync(
            new RegisterCustomerCommand("buyer@souqcore.dev", "Buyer", "Buyer123!"));
        var vendor = await harness.Dispatcher.SendCommandAsync(
            new RegisterVendorCommand("v@souqcore.dev", "Vendor", "Vendor123!", "atelier", "Atelier", "أتيليه", "EN", "AR"));
        var admin = User.Create("admin@souqcore.dev", "Admin", "HASH::Admin123!", UserRole.Admin, harness.Clock.UtcNow);
        await harness.Store.AddAsync(admin);

        // Anonymous cannot access protected queries
        harness.ActAsAnonymous();
        await Assert.ThrowsAsync<UnauthorizedAppException>(() =>
            harness.Dispatcher.SendQueryAsync(new GetCurrentUserQuery()));

        // Customer cannot access Admin or Vendor Studio
        harness.ActAs(customer.User.Id, UserRole.Customer);
        await Assert.ThrowsAsync<ForbiddenAppException>(() =>
            harness.Dispatcher.SendQueryAsync(new GetAdminDashboardQuery()));
        await Assert.ThrowsAsync<ForbiddenAppException>(() =>
            harness.Dispatcher.SendQueryAsync(new GetVendorDashboardQuery()));

        // Pending Vendor cannot create products or open Admin dashboard
        harness.ActAs(vendor.User.Id, UserRole.Vendor, vendor.User.VendorStoreId);
        await Assert.ThrowsAsync<ForbiddenAppException>(() =>
            harness.Dispatcher.SendQueryAsync(new GetAdminDashboardQuery()));
        await Assert.ThrowsAsync<ForbiddenAppException>(() =>
            harness.Dispatcher.SendQueryAsync(new GetMyCartQuery()));

        var notApprovedEx = await Assert.ThrowsAsync<DomainRuleViolationException>(() =>
            harness.Dispatcher.SendCommandAsync(new CreateProductCommand(
                "AURA-01", "Headphones", "سماعات", "Audio", "EN", "AR", 240m, "USD", "img.jpg", 5, 1)));
        Assert.Equal("VENDOR_NOT_APPROVED", notApprovedEx.Code);

        // Admin cannot access Customer Cart or Vendor Studio
        harness.ActAs(admin.Id, UserRole.Admin);
        await Assert.ThrowsAsync<ForbiddenAppException>(() =>
            harness.Dispatcher.SendQueryAsync(new GetMyCartQuery()));
        await Assert.ThrowsAsync<ForbiddenAppException>(() =>
            harness.Dispatcher.SendQueryAsync(new GetVendorDashboardQuery()));
    }
}
