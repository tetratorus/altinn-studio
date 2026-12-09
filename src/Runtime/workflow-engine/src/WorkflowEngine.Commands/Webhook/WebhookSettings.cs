namespace WorkflowEngine.Commands.Webhook;

/// <summary>
/// Outbound destination policy for the built-in <see cref="WebhookCommand"/>, bound from the
/// <see cref="SectionName"/> configuration section.
/// </summary>
public sealed class WebhookSettings
{
    /// <summary>
    /// The configuration section the settings are bound from.
    /// </summary>
    public const string SectionName = "WebhookSettings";

    /// <summary>
    /// Host names webhooks may target. Entries match the URI host case-insensitively; an entry starting
    /// with <c>*.</c> matches any subdomain of the rest. When empty, any host is accepted, subject to
    /// <see cref="AllowPrivateNetworks"/>.
    /// </summary>
    public IList<string> AllowedHosts { get; } = new List<string>();

    /// <summary>
    /// Allows webhooks to reach loopback, private, link-local and other non-public addresses.
    /// Off by default so a caller cannot use the engine to reach services on its internal network;
    /// enable only for local development and tests.
    /// </summary>
    public bool AllowPrivateNetworks { get; set; }
}
