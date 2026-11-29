using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace XpSystem.Tests;

/// <summary>
/// 测试专用认证处理器：不发真实 JWT，而是用请求头冒充 Keycloak 校验通过后的身份。
/// X-Test-UserId -> sub 声明；X-Test-Roles -> roles 声明（逗号分隔）。
/// </summary>
public class TestAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string SchemeName = "Test";

    public TestAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : base(options, logger, encoder)
    {
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var userId = Context.Request.Headers["X-Test-UserId"].FirstOrDefault();
        if (string.IsNullOrEmpty(userId))
            return Task.FromResult(AuthenticateResult.NoResult());

        var roles = Context.Request.Headers["X-Test-Roles"].FirstOrDefault()
            ?.Split(',', StringSplitOptions.RemoveEmptyEntries) ?? [];

        var claims = new List<Claim>
        {
            new("sub", userId),
            new("preferred_username", userId)
        };
        claims.AddRange(roles.Select(role => new Claim("roles", role.Trim())));

        //var identity = new ClaimsIdentity(claims, SchemeName);
        var identity = new ClaimsIdentity(claims, SchemeName, "preferred_username", "roles");
        var principal = new ClaimsPrincipal(identity);
        var ticket = new AuthenticationTicket(principal, SchemeName);

        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}
