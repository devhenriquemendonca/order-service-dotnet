using FluentValidation;
using OrderService.Application.Abstractions;
using OrderService.Application.Common;

namespace OrderService.Application.Auth;

public sealed record IssueTokenCommand(string Username, string Password);

public sealed record TokenResponse(string AccessToken, string TokenType, DateTimeOffset ExpiresAt);

public sealed class IssueTokenCommandValidator : AbstractValidator<IssueTokenCommand>
{
    public IssueTokenCommandValidator()
    {
        RuleFor(x => x.Username).NotEmpty();
        RuleFor(x => x.Password).NotEmpty();
    }
}

public sealed class IssueTokenHandler(
    IValidator<IssueTokenCommand> validator,
    IUserAuthenticator authenticator,
    ITokenIssuer tokenIssuer)
{
    public async Task<TokenResponse> HandleAsync(IssueTokenCommand command, CancellationToken cancellationToken)
    {
        await validator.ValidateAndThrowAsync(command, cancellationToken);

        var user = await authenticator.AuthenticateAsync(command.Username, command.Password, cancellationToken)
            ?? throw new InvalidCredentialsException();

        var token = tokenIssuer.Issue(user);
        return new TokenResponse(token.Token, "Bearer", token.ExpiresAt);
    }
}