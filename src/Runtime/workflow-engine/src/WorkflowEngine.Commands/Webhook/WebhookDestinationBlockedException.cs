namespace WorkflowEngine.Commands.Webhook;

/// <summary>
/// Thrown when a webhook destination is refused by the <see cref="WebhookSettings"/> destination policy.
/// </summary>
public sealed class WebhookDestinationBlockedException : Exception
{
    /// <summary>
    /// Creates a new <see cref="WebhookDestinationBlockedException"/>.
    /// </summary>
    public WebhookDestinationBlockedException() { }

    /// <summary>
    /// Creates a new <see cref="WebhookDestinationBlockedException"/> with the supplied message.
    /// </summary>
    public WebhookDestinationBlockedException(string message)
        : base(message) { }

    /// <summary>
    /// Creates a new <see cref="WebhookDestinationBlockedException"/> with the supplied message and inner exception.
    /// </summary>
    public WebhookDestinationBlockedException(string message, Exception innerException)
        : base(message, innerException) { }
}
