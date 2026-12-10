using OrderService.Application.Abstractions;
using OrderService.Application.Auth;
using OrderService.Infrastructure.Authentication;

namespace OrderService.Api.Security;

internal sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public bool IsAdmin => accessor.HttpContext?.User.IsInRole(Roles.Admin) ?? false;

    public Guid? CustomerId =>
        Guid.TryParse(accessor.HttpContext?.User.FindFirst(ClaimNames.CustomerId)?.Value, out var id) ? id : null;
}