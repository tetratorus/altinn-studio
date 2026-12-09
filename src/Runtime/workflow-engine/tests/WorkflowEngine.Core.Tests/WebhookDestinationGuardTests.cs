using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using WorkflowEngine.Commands.Webhook;
using WorkflowEngine.Models;
using WorkflowEngine.Models.Abstractions;
using WorkflowEngine.Resilience;

namespace WorkflowEngine.Core.Tests;

public class WebhookDestinationGuardTests
{
    private static ICommand CreateCommand(WebhookSettings settings) =>
        new WebhookCommand(
            Mock.Of<IHttpClientFactory>(),
            Mock.Of<IConcurrencyLimiter>(),
            Options.Create(settings),
            NullLogger<WebhookCommand>.Instance
        );

    private static CommandValidationResult ValidateUri(string uri, WebhookSettings? settings = null) =>
        CreateCommand(settings ?? new WebhookSettings()).Validate(new WebhookCommandData { Uri = uri }, null);

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("10.1.2.3")]
    [InlineData("172.16.0.1")]
    [InlineData("172.31.255.255")]
    [InlineData("192.168.1.1")]
    [InlineData("169.254.169.254")]
    [InlineData("100.64.0.1")]
    [InlineData("0.0.0.0")]
    [InlineData("224.0.0.1")]
    [InlineData("255.255.255.255")]
    [InlineData("::1")]
    [InlineData("::")]
    [InlineData("fe80::1")]
    [InlineData("fd00::1")]
    [InlineData("::ffff:10.0.0.1")]
    [InlineData("::ffff:127.0.0.1")]
    [InlineData("64:ff9b::a00:1")]
    [InlineData("2002:a00:1::")]
    public void IsBlockedAddress_NonPublic_ReturnsTrue(string address)
    {
        Assert.True(WebhookDestinationGuard.IsBlockedAddress(IPAddress.Parse(address)));
    }

    [Theory]
    [InlineData("8.8.8.8")]
    [InlineData("1.1.1.1")]
    [InlineData("172.32.0.1")]
    [InlineData("100.128.0.1")]
    [InlineData("2606:4700:4700::1111")]
    [InlineData("::ffff:8.8.8.8")]
    public void IsBlockedAddress_Public_ReturnsFalse(string address)
    {
        Assert.False(WebhookDestinationGuard.IsBlockedAddress(IPAddress.Parse(address)));
    }

    [Theory]
    [InlineData("http://127.0.0.1:5050/")]
    [InlineData("http://localhost:5050/")]
    [InlineData("http://api.localhost/")]
    [InlineData("http://169.254.169.254/latest/meta-data/")]
    [InlineData("http://[::1]/")]
    [InlineData("http://[::ffff:172.18.0.5]/")]
    [InlineData("http://2130706433/")]
    [InlineData("http://0x7f000001/")]
    [InlineData("http://authorization:5050/")]
    [InlineData("http://lowkey-vault:8443/")]
    [InlineData("http://storage./")]
    [InlineData("http://metadata.google.internal/")]
    [InlineData("http://printer.local/")]
    [InlineData("file:///etc/passwd")]
    [InlineData("ftp://example.com/")]
    public void Validate_DisallowedDestination_IsInvalid(string uri)
    {
        Assert.IsType<CommandValidationResult.Invalid>(ValidateUri(uri));
    }

    [Theory]
    [InlineData("https://example.com/hook")]
    [InlineData("http://8.8.8.8/")]
    public void Validate_PublicDestination_IsValid(string uri)
    {
        Assert.IsType<CommandValidationResult.Valid>(ValidateUri(uri));
    }

    [Fact]
    public void Validate_AllowPrivateNetworks_AcceptsLoopback()
    {
        var settings = new WebhookSettings { AllowPrivateNetworks = true };
        Assert.IsType<CommandValidationResult.Valid>(ValidateUri("http://localhost:8080/", settings));
    }

    [Theory]
    [InlineData("https://hooks.example.com/x", true)]
    [InlineData("https://a.b.partner.no/x", true)]
    [InlineData("https://partner.no/x", false)]
    [InlineData("https://evil.com/x", false)]
    [InlineData("https://hooks.example.com.evil.com/x", false)]
    public void Validate_AllowedHosts_RestrictsHosts(string uri, bool expectedValid)
    {
        var settings = new WebhookSettings();
        settings.AllowedHosts.Add("hooks.example.com");
        settings.AllowedHosts.Add("*.partner.no");

        var result = ValidateUri(uri, settings);

        Assert.Equal(expectedValid, result is CommandValidationResult.Valid);
    }

    [Theory]
    [InlineData("http://127.0.0.1:1/")]
    [InlineData("http://localhost:1/")]
    public async Task ConnectAsync_NonPublicDestination_IsRefusedBeforeConnecting(string uri)
    {
        var settings = new WebhookSettings();
        using var handler = new SocketsHttpHandler
        {
            ConnectCallback = (ctx, ct) => WebhookDestinationGuard.ConnectAsync(ctx, settings, ct),
        };
        using var client = new HttpClient(handler);

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() =>
            client.GetAsync(new Uri(uri), TestContext.Current.CancellationToken)
        );

        Assert.IsType<WebhookDestinationBlockedException>(ex.InnerException);
    }
}
