using Dokkan.Application.Common.Exceptions;
using FluentValidation;

namespace Dokkan.Application.Common.Validation;

public static class ValidatorExtensions
{
    /// <summary>Validates and throws <see cref="InvalidRequestException"/> on failure.</summary>
    public static async Task EnsureValidAsync<T>(this IValidator<T> validator, T instance, CancellationToken cancellationToken = default)
    {
        var result = await validator.ValidateAsync(instance, cancellationToken);
        if (!result.IsValid)
        {
            throw new InvalidRequestException(result.Errors);
        }
    }
}
