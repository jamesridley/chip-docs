using ChipDocs.Api;
using ChipDocs.Api.Endpoints;
using ChipDocs.Api.Storage;
using ChipDocs.Core;
using ChipDocs.Data;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks();
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<ICurrentUser, HttpCurrentUser>();

builder.Services.AddChipDocsData(sp =>
    sp.GetRequiredService<IConfiguration>().GetConnectionString("ChipDocs"));

// PDFs live on this server's disk for now (Storage:RootPath, relative to the app folder).
builder.Services.AddSingleton<IFileStore>(sp =>
{
    var config = sp.GetRequiredService<IConfiguration>();
    var env = sp.GetRequiredService<IHostEnvironment>();
    var root = config["Storage:RootPath"] ?? "data/files";
    return new LocalFileStore(Path.GetFullPath(root, env.ContentRootPath));
});

var app = builder.Build();

if (app.Configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup"))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<ChipDocsDbContext>().Database.MigrateAsync();
}

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapHealthChecks("/health");
app.MapChipEndpoints();

await app.RunAsync();
