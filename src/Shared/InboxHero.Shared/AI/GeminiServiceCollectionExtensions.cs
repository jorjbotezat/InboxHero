using System.Net;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;

namespace InboxHero.Shared.AI;

public static class GeminiServiceCollectionExtensions
{
    public static IServiceCollection AddGeminiChatClient(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<GeminiOptions>(configuration.GetSection(GeminiOptions.SectionName));
        var timeoutSeconds = configuration.GetValue<int?>($"{GeminiOptions.SectionName}:RequestTimeoutSeconds") ?? 30;
        var attemptTimeout = TimeSpan.FromSeconds(Math.Clamp(timeoutSeconds, 10, 60));

#pragma warning disable EXTEXP0001
        services.AddHttpClient<GeminiChatClient>()
            .RemoveAllResilienceHandlers()
            .AddStandardResilienceHandler(options =>
            {
                options.AttemptTimeout.Timeout = attemptTimeout;
                options.TotalRequestTimeout.Timeout = attemptTimeout + TimeSpan.FromSeconds(10);
                options.CircuitBreaker.SamplingDuration = attemptTimeout * 2;
                options.Retry.MaxRetryAttempts = 1;
                options.Retry.ShouldHandle = args => ValueTask.FromResult(
                    args.Outcome.Result is { StatusCode: HttpStatusCode.InternalServerError or HttpStatusCode.BadGateway or HttpStatusCode.GatewayTimeout }
                    || args.Outcome.Exception is HttpRequestException);
            });
#pragma warning restore EXTEXP0001

        // Transient lifetime matches AddHttpClient<GeminiChatClient>() so IHttpClientFactory rotates handlers properly.
        services.AddTransient<IChatClient>(sp => sp.GetRequiredService<GeminiChatClient>());
        return services;
    }

    public static IServiceCollection AddGeminiEmbeddings(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<GeminiOptions>(configuration.GetSection(GeminiOptions.SectionName));
        services.AddHttpClient<GeminiEmbeddingGenerator>();
        services.AddTransient<IEmbeddingGenerator<string, Embedding<float>>>(sp =>
            sp.GetRequiredService<GeminiEmbeddingGenerator>());
        return services;
    }

    public static IServiceCollection AddGeminiAi(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddGeminiChatClient(configuration);
        services.AddGeminiEmbeddings(configuration);
        return services;
    }
}
