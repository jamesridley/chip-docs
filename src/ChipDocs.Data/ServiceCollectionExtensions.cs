using ChipDocs.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ChipDocs.Data;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="ChipDocsDbContext"/> on Postgres. The connection string is resolved
    /// lazily so hosts and tests can supply it from configuration that's added late.
    /// </summary>
    public static IServiceCollection AddChipDocsData(
        this IServiceCollection services, Func<IServiceProvider, string?> connectionString)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<ICurrentUser, NoCurrentUser>();
        services.AddScoped<AuditInterceptor>();

        services.AddDbContext<ChipDocsDbContext>((sp, options) =>
        {
            var cs = connectionString(sp);
            if (string.IsNullOrWhiteSpace(cs))
            {
                throw new InvalidOperationException(
                    "Connection string 'ChipDocs' is not configured. Set ConnectionStrings__ChipDocs " +
                    "or add it to appsettings.Development.json / user secrets.");
            }

            options
                .UseNpgsql(cs)
                .UseSnakeCaseNamingConvention()
                .AddInterceptors(sp.GetRequiredService<AuditInterceptor>());
        });

        return services;
    }

    private sealed class NoCurrentUser : ICurrentUser
    {
        public string? UserId => null;
    }
}
