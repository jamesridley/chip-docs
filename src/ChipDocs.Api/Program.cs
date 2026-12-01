using ChipDocs.Api;
using ChipDocs.Api.Ai;
using ChipDocs.Api.Documents;
using ChipDocs.Api.Endpoints;
using ChipDocs.Api.Notes;
using ChipDocs.Api.Storage;
using ChipDocs.Core;
using ChipDocs.Data;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;

// Reference manuals can run to tens of megabytes.
const long MaxUploadBytes = 256L * 1024 * 1024;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(kestrel => kestrel.Limits.MaxRequestBodySize = MaxUploadBytes);
builder.Services.Configure<FormOptions>(form => form.MultipartBodyLengthLimit = MaxUploadBytes);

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

builder.Services.AddSingleton<PdfTextExtractor>();
builder.Services.AddScoped<DatasheetImporter>();
builder.Services.AddScoped<LinkResolver>();
builder.Services.AddNoteDrafting(builder.Configuration);

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ChipDocsDbContext>();
    if (app.Configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup"))
    {
        await db.Database.MigrateAsync();
    }

    await NoteTemplateSeeder.EnsureDefaultTemplateAsync(db);
}

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapHealthChecks("/health");
app.MapChipEndpoints();
app.MapImportEndpoints();
app.MapLibraryEndpoints();
app.MapNoteEndpoints();
app.MapDraftEndpoints();

await app.RunAsync();
