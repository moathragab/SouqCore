namespace SouqCore.Application.Common;

/// <summary>
/// Raised when command or query validation fails before handler execution.
/// </summary>
public sealed class ValidationFailureException(IReadOnlyDictionary<string, string[]> errors)
    : Exception("One or more validation errors occurred.")
{
    public IReadOnlyDictionary<string, string[]> Errors { get; } = errors;
}

public sealed class UnauthorizedAppException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

public sealed class ForbiddenAppException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

public sealed class NotFoundAppException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

public sealed class ConflictAppException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
