using System.Reflection;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using SouqCore.Application.Abstractions;

namespace SouqCore.Application;

/// <summary>
/// Dependency injection registration for SouqCore Application CQRS handlers and validators.
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddSouqCoreApplication(this IServiceCollection services)
    {
        var assembly = typeof(DependencyInjection).Assembly;
        services.AddValidatorsFromAssembly(assembly, includeInternalTypes: true);
        services.AddScoped<IDispatcher, MediatorDispatcher>();

        RegisterClosedHandlers(services, assembly, typeof(ICommandHandler<,>));
        RegisterClosedHandlers(services, assembly, typeof(IQueryHandler<,>));

        return services;
    }

    private static void RegisterClosedHandlers(
        IServiceCollection services,
        Assembly assembly,
        Type openGenericInterface)
    {
        var implementations = assembly
            .GetTypes()
            .Where(t => t is { IsAbstract: false, IsInterface: false })
            .SelectMany(t => t.GetInterfaces()
                .Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == openGenericInterface)
                .Select(i => (Service: i, Implementation: t)));

        foreach (var (service, implementation) in implementations)
        {
            services.AddScoped(service, implementation);
        }
    }
}
