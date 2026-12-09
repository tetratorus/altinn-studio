using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using WorkflowEngine.Models.Abstractions;

namespace WorkflowEngine.Commands.Webhook;

/// <summary>
/// DI registration for the built-in <see cref="WebhookCommand"/>.
/// </summary>
public static class WebhookServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Registers <see cref="WebhookCommand"/>, its <see cref="WebhookSettings"/> (bound from
        /// <paramref name="configSectionPath"/>), and the named HTTP client whose connections are
        /// vetted by <see cref="WebhookDestinationGuard"/>.
        /// </summary>
        public IServiceCollection AddWebhookCommand(string configSectionPath = WebhookSettings.SectionName)
        {
            services.AddOptions<WebhookSettings>().BindConfiguration(configSectionPath);

            services
                .AddHttpClient(WebhookCommand.HttpClientName)
                .ConfigurePrimaryHttpMessageHandler(sp =>
                {
                    var settings = sp.GetRequiredService<IOptions<WebhookSettings>>().Value;
                    return new SocketsHttpHandler
                    {
                        PooledConnectionLifetime = TimeSpan.FromMinutes(2),
                        AllowAutoRedirect = false,
                        UseProxy = false,
                        ConnectCallback = (context, cancellationToken) =>
                            WebhookDestinationGuard.ConnectAsync(context, settings, cancellationToken),
                    };
                });

            services.AddSingleton<ICommand, WebhookCommand>();
            return services;
        }
    }
}
