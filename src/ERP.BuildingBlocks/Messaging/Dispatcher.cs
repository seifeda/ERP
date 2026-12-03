using System.Diagnostics;
using System.Reflection;
using ERP.SharedKernel.Messaging;
using ERP.SharedKernel.Results;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace ERP.BuildingBlocks.Messaging;

public sealed class Dispatcher(IServiceProvider serviceProvider) : ISender
{
    private static readonly ActivitySource ActivitySource = new("ERP.Dispatcher");

    public async Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var requestType = request.GetType();
        using var activity = ActivitySource.StartActivity(requestType.Name);

        var validationErrors = await ValidateAsync(request, requestType, ct);
        if (validationErrors.Count > 0)
        {
            return CreateValidationFailure<TResponse>(validationErrors);
        }

        var handlerType = typeof(IRequestHandler<,>).MakeGenericType(requestType, typeof(TResponse));
        var handler = serviceProvider.GetRequiredService(handlerType);
        var handleMethod = handlerType.GetMethod(nameof(IRequestHandler<IRequest<TResponse>, TResponse>.Handle))
            ?? throw new InvalidOperationException($"Handle method not found on {handlerType.Name}.");

        var task = (Task<TResponse>)handleMethod.Invoke(handler, [request, ct])!;
        return await task;
    }

    private async Task<List<Error>> ValidateAsync<TResponse>(
        IRequest<TResponse> request,
        Type requestType,
        CancellationToken ct)
    {
        var validatorType = typeof(IValidator<>).MakeGenericType(requestType);
        var validators = serviceProvider.GetServices(validatorType).Cast<IValidator>().ToList();
        if (validators.Count == 0)
        {
            return [];
        }

        var context = new ValidationContext<object>(request);
        var results = await Task.WhenAll(validators.Select(v => v.ValidateAsync(context, ct)));

        return results
            .SelectMany(r => r.Errors)
            .Where(f => f is not null)
            .Select(f => Error.Validation(
                string.IsNullOrWhiteSpace(f.ErrorCode) ? f.PropertyName : f.ErrorCode,
                f.ErrorMessage))
            .ToList();
    }

    private static TResponse CreateValidationFailure<TResponse>(IReadOnlyList<Error> errors)
    {
        var responseType = typeof(TResponse);
        if (responseType == typeof(Result))
        {
            return (TResponse)(object)Result.ValidationFailure(errors);
        }

        if (responseType.IsGenericType && responseType.GetGenericTypeDefinition() == typeof(Result<>))
        {
            var valueType = responseType.GetGenericArguments()[0];
            var method = typeof(Result)
                .GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Single(m => m.Name == nameof(Result.ValidationFailure) && m.IsGenericMethodDefinition)
                .MakeGenericMethod(valueType);

            return (TResponse)method.Invoke(null, [errors])!;
        }

        throw new ValidationException(
            string.Join("; ", errors.Select(e => $"{e.Code}: {e.Message}")));
    }
}
