using System.Reflection;
using System.Runtime.ExceptionServices;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using SouqCore.Application.Common;

namespace SouqCore.Application.Abstractions;

public interface ICommand<TResponse>;
public interface IQuery<TResponse>;

public interface ICommandHandler<in TCommand, TResponse>
    where TCommand : ICommand<TResponse>
{
    Task<TResponse> HandleAsync(TCommand command, CancellationToken ct);
}

public interface IQueryHandler<in TQuery, TResponse>
    where TQuery : IQuery<TResponse>
{
    Task<TResponse> HandleAsync(TQuery query, CancellationToken ct);
}

/// <summary>
/// Dispatches CQRS commands and queries with automatic FluentValidation execution.
/// </summary>
public interface IDispatcher
{
    Task<TResponse> SendCommandAsync<TResponse>(ICommand<TResponse> command, CancellationToken ct = default);
    Task<TResponse> SendQueryAsync<TResponse>(IQuery<TResponse> query, CancellationToken ct = default);
}

internal sealed class MediatorDispatcher(IServiceProvider serviceProvider) : IDispatcher
{
    public async Task<TResponse> SendCommandAsync<TResponse>(ICommand<TResponse> command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        await ValidateAsync(command, ct);

        var handlerType = typeof(ICommandHandler<,>).MakeGenericType(command.GetType(), typeof(TResponse));
        return await InvokeHandlerAsync<TResponse>(handlerType, nameof(ICommandHandler<ICommand<TResponse>, TResponse>.HandleAsync), command, ct);
    }

    public async Task<TResponse> SendQueryAsync<TResponse>(IQuery<TResponse> query, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        await ValidateAsync(query, ct);

        var handlerType = typeof(IQueryHandler<,>).MakeGenericType(query.GetType(), typeof(TResponse));
        return await InvokeHandlerAsync<TResponse>(handlerType, nameof(IQueryHandler<IQuery<TResponse>, TResponse>.HandleAsync), query, ct);
    }

    private async Task<TResponse> InvokeHandlerAsync<TResponse>(Type handlerType, string methodName, object request, CancellationToken ct)
    {
        var handler = serviceProvider.GetRequiredService(handlerType);
        var method = handlerType.GetMethod(methodName)!;
        try
        {
            return await (Task<TResponse>)method.Invoke(handler, [request, ct])!;
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }
    }

    private async Task ValidateAsync(object request, CancellationToken ct)
    {
        var validatorType = typeof(IValidator<>).MakeGenericType(request.GetType());
        var validators = serviceProvider.GetServices(validatorType).Cast<IValidator>().ToList();
        if (validators.Count == 0) return;

        var context = new ValidationContext<object>(request);
        var failures = new List<FluentValidation.Results.ValidationFailure>();
        foreach (var validator in validators)
        {
            var result = await validator.ValidateAsync(context, ct);
            if (!result.IsValid)
            {
                failures.AddRange(result.Errors);
            }
        }

        if (failures.Count > 0)
        {
            var map = failures
                .GroupBy(f => f.PropertyName)
                .ToDictionary(
                    g => g.Key,
                    g => g.Select(f => f.ErrorMessage).Distinct().ToArray());
            throw new ValidationFailureException(map);
        }
    }
}
