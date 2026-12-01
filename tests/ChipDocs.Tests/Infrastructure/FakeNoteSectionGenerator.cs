using System.Collections.Concurrent;
using ChipDocs.Core;

namespace ChipDocs.Tests.Infrastructure;

/// <summary>
/// Stands in for Claude: records each request and returns cited text, so drafting can be tested
/// without network calls or cost. Part numbers containing "REFUSE" get a refusal.
/// </summary>
public sealed class FakeNoteSectionGenerator : INoteSectionGenerator
{
    public const string Model = "fake-model";

    public ConcurrentQueue<SectionGenerationRequest> Requests { get; } = new();

    public Task<GeneratedSection> GenerateAsync(SectionGenerationRequest request, CancellationToken ct = default)
    {
        Requests.Enqueue(request);
        var usage = new GenerationUsage(1000, 50, 900, 0);
        if (request.PartNumber.Contains("REFUSE", StringComparison.Ordinal))
        {
            return Task.FromResult(new GeneratedSection([], Model, usage, "Not something I can help with."));
        }

        return Task.FromResult(new GeneratedSection(
        [
            new GeneratedPart($"Draft for {request.Heading}: supply is 3.3 V.", [new PageCitation(0, 2, 2)]),
            new GeneratedPart("\n\n- Talks over UART.", [new PageCitation(0, 1, 1)]),
            new GeneratedPart("\n- The documents don't cover errata.", []),
        ], Model, usage));
    }
}
