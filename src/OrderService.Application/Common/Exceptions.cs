namespace OrderService.Application.Common;

/// <summary>The requested resource does not exist (or the caller may not see it).</summary>
public sealed class NotFoundException(string resource, object key)
    : Exception($"{resource} '{key}' was not found.");

/// <summary>The caller is authenticated but not allowed to perform the operation.</summary>
public sealed class ForbiddenException(string message) : Exception(message);

/// <summary>Credentials were rejected.</summary>
public sealed class InvalidCredentialsException() : Exception("Invalid username or password.");