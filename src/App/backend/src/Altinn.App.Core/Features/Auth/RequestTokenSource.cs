using AltinnCore.Authentication.JwtCookie;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;

namespace Altinn.App.Core.Features.Auth;

/// <summary>
/// Resolves the raw token for the current request using the same source order as <see cref="JwtCookieHandler"/>
/// (Authorization header, then the <c>.ALTINNTOKEN</c> cookie, then the runtime cookie),
/// so that identity is always derived from the token the authentication handler validated.
/// </summary>
internal static class RequestTokenSource
{
    private const string BearerPrefix = "Bearer ";

    private static readonly ChunkingCookieManager _cookieManager = new();

    internal static string GetToken(HttpContext context, string runtimeCookieName)
    {
        string? authorization = context.Request.Headers.Authorization;
        if (
            !string.IsNullOrEmpty(authorization)
            && authorization.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase)
        )
        {
            var bearerToken = authorization[BearerPrefix.Length..].Trim();
            if (!string.IsNullOrEmpty(bearerToken))
                return bearerToken;
        }

        var altinnToken = _cookieManager.GetRequestCookie(context, JwtCookieDefaults.AltinnTokenCookie);
        if (!string.IsNullOrEmpty(altinnToken))
            return altinnToken;

        return _cookieManager.GetRequestCookie(context, runtimeCookieName) ?? string.Empty;
    }
}
