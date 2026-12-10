using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using OrderService.Application.Abstractions;

namespace OrderService.Infrastructure.Authentication;

internal sealed class ConfigurationUserAuthenticator(IOptionsMonitor<AuthUsersOptions> options) : IUserAuthenticator
{
    public Task<AuthenticatedUser?> AuthenticateAsync(string username, string password, CancellationToken cancellationToken)
    {
        var user = options.CurrentValue.Users
            .FirstOrDefault(u => string.Equals(u.Username, username, StringComparison.OrdinalIgnoreCase));

        // Always compare (even for unknown users) so response time does not reveal which usernames exist.
        var expected = user?.Password ?? string.Empty;
        var passwordMatches = CryptographicOperations.FixedTimeEquals(Hash(expected), Hash(password));

        return Task.FromResult(user is not null && passwordMatches
            ? new AuthenticatedUser(user.Username, user.Role, user.CustomerId)
            : null);
    }

    private static byte[] Hash(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));
}