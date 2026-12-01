using Anthropic;
using ChipDocs.Core;

namespace ChipDocs.Api.Ai;

public static class AiServiceCollectionExtensions
{
    /// <summary>
    /// Registers the draft queue and worker always, and the Claude generator only when credentials are
    /// available, so the rest of the app works (with drafting turned off) without an API key.
    /// </summary>
    public static IServiceCollection AddNoteDrafting(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(AiOptions.Section);
        services.Configure<AiOptions>(section);
        services.AddSingleton<DraftQueue>();
        services.AddScoped<DraftWriter>();
        services.AddHostedService<DraftWorker>();

        var options = section.Get<AiOptions>() ?? new AiOptions();
        var configuredKey = options.ApiKey;
        var environmentKey = Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY");
        if (!options.Enabled || (string.IsNullOrWhiteSpace(configuredKey) && string.IsNullOrWhiteSpace(environmentKey)))
        {
            return services;
        }

        // With no configured key, the client reads ANTHROPIC_API_KEY itself.
        services.AddSingleton(_ => string.IsNullOrWhiteSpace(configuredKey)
            ? new AnthropicClient()
            : new AnthropicClient { ApiKey = configuredKey });
        services.AddSingleton<INoteSectionGenerator, ClaudeNoteSectionGenerator>();
        return services;
    }
}
