namespace OrderService.Application.Abstractions;

/// <summary>Identity of the authenticated caller.</summary>
public interface ICurrentUser
{
    bool IsAdmin { get; }

    /// <summary>Customer the caller acts on behalf of (null for back-office users).</summary>
    Guid? CustomerId { get; }
}