namespace OrderService.Domain.Common;

/// <summary>
/// Raised when a business rule (invariant) of the domain is violated.
/// The <see cref="Code"/> is stable and safe to expose to API clients.
/// </summary>
public class DomainException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}