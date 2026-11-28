using FluentValidation.Results;

namespace Dokkan.Application.Common.Exceptions;

/// <summary>Input failed validation. Mapped to HTTP 400 with a field -> messages dictionary.</summary>
public class InvalidRequestException(IDictionary<string, string[]> errors)
    : Exception("One or more validation errors occurred.")
{
    public InvalidRequestException(IEnumerable<ValidationFailure> failures)
        : this(failures
            .GroupBy(f => f.PropertyName, f => f.ErrorMessage)
            .ToDictionary(g => g.Key, g => g.ToArray()))
    {
    }

    public IDictionary<string, string[]> Errors { get; } = errors;
}

/// <summary>Mapped to HTTP 404.</summary>
public class NotFoundException(string entity, object key)
    : Exception($"{entity} '{key}' was not found.");

/// <summary>Mapped to HTTP 403 (signed in, but not allowed, e.g. feature off or Staff asking for cost).</summary>
public class ForbiddenAccessException(string message = "You do not have access to this resource.")
    : Exception(message);

/// <summary>A business rule was broken (e.g. customer limit reached). Mapped to HTTP 409.</summary>
public class BusinessRuleException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

/// <summary>Wrong credentials or invalid refresh token. Mapped to HTTP 401.</summary>
public class AuthenticationFailedException(string message = "Invalid credentials.") : Exception(message);
