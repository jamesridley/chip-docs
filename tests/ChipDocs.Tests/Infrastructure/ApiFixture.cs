using ChipDocs.Core;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Testcontainers.PostgreSql;

namespace ChipDocs.Tests.Infrastructure;

/// <summary>
/// Starts a throwaway Postgres in Docker and the API against it (migrations applied on startup).
/// Shared by every test in the "api" collection. Needs Docker running.
/// </summary>
public sealed class ApiFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18").Build();

    private readonly string _storageRoot =
        Path.Combine(Path.GetTempPath(), "chipdocs-tests-" + Guid.NewGuid().ToString("N"));

    public WebApplicationFactory<Program> Factory { get; private set; } = null!;

    /// <summary>Replaces Claude in every test, so nothing calls the real API.</summary>
    public FakeNoteSectionGenerator Generator { get; } = new();

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();

        Factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:ChipDocs"] = _postgres.GetConnectionString(),
                    ["Database:ApplyMigrationsOnStartup"] = "true",
                    ["Storage:RootPath"] = _storageRoot,
                }));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<INoteSectionGenerator>();
                services.AddSingleton<INoteSectionGenerator>(Generator);
            });
        });

        // Starting the server runs the migrations.
        _ = Factory.Server;
    }

    public async Task DisposeAsync()
    {
        await Factory.DisposeAsync();
        await _postgres.DisposeAsync();
        if (Directory.Exists(_storageRoot))
        {
            Directory.Delete(_storageRoot, recursive: true);
        }
    }
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFixture>
{
    public const string Name = "api";
}
