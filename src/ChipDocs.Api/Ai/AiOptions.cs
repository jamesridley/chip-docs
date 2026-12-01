namespace ChipDocs.Api.Ai;

/// <summary>Settings under "Ai" in configuration.</summary>
public sealed class AiOptions
{
    public const string Section = "Ai";

    /// <summary>Set to false to turn AI drafting off even when an API key is available.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// The Anthropic API key. Prefer user secrets in development (<c>dotnet user-secrets set Ai:ApiKey …</c>)
    /// and an environment variable on servers. Without it, ANTHROPIC_API_KEY is used if set.
    /// </summary>
    public string? ApiKey { get; set; }

    public string Model { get; set; } = "claude-opus-5-5";

    /// <summary>low, medium, high or max. Notes are accuracy-sensitive, so the default is high.</summary>
    public string Effort { get; set; } = "high";

    public int MaxOutputTokens { get; set; } = 16_000;

    /// <summary>Documents are sent whole (as PDFs) until these per-request budgets are used up.</summary>
    public int MaxPdfPages { get; set; } = 500;

    public long MaxPdfBytes { get; set; } = 20L * 1024 * 1024;

    /// <summary>For documents over budget, how many of the most relevant pages to send as text.</summary>
    public int MaxTextPagesPerDocument { get; set; } = 30;
}
