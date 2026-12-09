using Altinn.App.Core.Features.Auth;
using Microsoft.AspNetCore.Http;

namespace Altinn.App.Core.Tests.Features.Auth;

public class RequestTokenSourceTests
{
    private const string RuntimeCookieName = "AltinnStudioRuntime";

    private static DefaultHttpContext CreateContext(string? authorization, params (string Name, string Value)[] cookies)
    {
        var context = new DefaultHttpContext();
        if (authorization is not null)
            context.Request.Headers.Authorization = authorization;
        if (cookies.Length > 0)
            context.Request.Headers.Cookie = string.Join("; ", cookies.Select(c => $"{c.Name}={c.Value}"));
        return context;
    }

    [Fact]
    public void Prefers_Bearer_Header_Over_Cookies()
    {
        var context = CreateContext(
            "Bearer header-token",
            (".ALTINNTOKEN", "altinn-cookie-token"),
            (RuntimeCookieName, "runtime-cookie-token")
        );

        Assert.Equal("header-token", RequestTokenSource.GetToken(context, RuntimeCookieName));
    }

    [Fact]
    public void Prefers_AltinnToken_Cookie_Over_Runtime_Cookie()
    {
        var context = CreateContext(
            null,
            (".ALTINNTOKEN", "altinn-cookie-token"),
            (RuntimeCookieName, "runtime-cookie-token")
        );

        Assert.Equal("altinn-cookie-token", RequestTokenSource.GetToken(context, RuntimeCookieName));
    }

    [Fact]
    public void Falls_Back_To_Runtime_Cookie()
    {
        var context = CreateContext("Basic abc", (RuntimeCookieName, "runtime-cookie-token"));

        Assert.Equal("runtime-cookie-token", RequestTokenSource.GetToken(context, RuntimeCookieName));
    }

    [Fact]
    public void Returns_Empty_When_No_Token()
    {
        Assert.Equal(string.Empty, RequestTokenSource.GetToken(CreateContext(null), RuntimeCookieName));
    }
}
