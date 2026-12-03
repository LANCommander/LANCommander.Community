using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LANCommander.Community.Server.Mcp.Tests;

internal sealed class TestAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    // Mirrors LANCommander 2.2's PersonalAccessTokenAuthenticationHandler: lc_pat_ tokens carry the
    // owner's current roles plus scope claims, and a live token used outside its scopes fails.
    private static readonly Dictionary<string, (bool Administrator, string Scopes)> PersonalAccessTokens = new()
    {
        ["lc_pat_admin_mcp"] = (true, "plugin:Mcp"),
        ["lc_pat_admin_api"] = (true, "api"),
        ["lc_pat_admin_other"] = (true, "plugin:McpAdmin"),
        ["lc_pat_user_mcp"] = (false, "plugin:Mcp"),
    };

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var token = Request.Headers.Authorization.ToString();
        if (token.StartsWith("Bearer lc_pat_", StringComparison.Ordinal))
            return Task.FromResult(AuthenticatePersonalAccessToken(token["Bearer ".Length..]));
        if (token is not ("Bearer admin" or "Bearer user"))
            return Task.FromResult(AuthenticateResult.NoResult());
        var claims = new List<Claim> { new(ClaimTypes.Name, "test") };
        if (token == "Bearer admin")
            claims.Add(new(ClaimTypes.Role, "Administrator"));
        return Task.FromResult(AuthenticateResult.Success(
            new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name)), Scheme.Name)));
    }

    private AuthenticateResult AuthenticatePersonalAccessToken(string secret)
    {
        if (!PersonalAccessTokens.TryGetValue(secret, out var token))
            return AuthenticateResult.Fail("The personal access token is invalid or has expired.");
        var scopes = token.Scopes.Split(' ');
        if (!scopes.Contains("api") && !scopes.Any(scope => scope.StartsWith("plugin:", StringComparison.Ordinal)
                && Request.Path.StartsWithSegments("/api/Plugins/" + scope["plugin:".Length..], StringComparison.OrdinalIgnoreCase)))
            return AuthenticateResult.Fail(new TokenScopeException());
        var claims = new List<Claim> { new(ClaimTypes.Name, "token-owner"), new("lc:pat", Guid.NewGuid().ToString()) };
        if (token.Administrator)
            claims.Add(new(ClaimTypes.Role, "Administrator"));
        claims.AddRange(scopes.Select(scope => new Claim("scope", scope)));
        return AuthenticateResult.Success(new AuthenticationTicket(
            new ClaimsPrincipal(new ClaimsIdentity(claims, "PersonalAccessToken")), Scheme.Name));
    }
}

internal sealed class TokenScopeException() : Exception("The personal access token is not valid for this resource.");
