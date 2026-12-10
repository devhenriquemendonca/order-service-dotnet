namespace OrderService.Application.Abstractions;

public sealed record AuthenticatedUser(string Username, string Role, Guid? CustomerId);

public sealed record AccessToken(string Token, DateTimeOffset ExpiresAt);

public interface IUserAuthenticator
{
    Task<AuthenticatedUser?> AuthenticateAsync(string username, string password, CancellationToken cancellationToken);
}

public interface ITokenIssuer
{
    AccessToken Issue(AuthenticatedUser user);
}