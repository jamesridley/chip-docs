using System.Threading.Channels;
using ChipDocs.Core.Entities;
using ChipDocs.Data;
using Microsoft.EntityFrameworkCore;

namespace ChipDocs.Api.Ai;

/// <summary>Drafts waiting to be written, in the order they were requested.</summary>
public sealed class DraftQueue
{
    private readonly Channel<Guid> _channel = Channel.CreateUnbounded<Guid>();

    public ValueTask EnqueueAsync(Guid draftId, CancellationToken ct = default) => _channel.Writer.WriteAsync(draftId, ct);

    public IAsyncEnumerable<Guid> ReadAllAsync(CancellationToken ct) => _channel.Reader.ReadAllAsync(ct);
}

/// <summary>
/// Writes queued drafts one at a time. One at a time keeps API usage predictable and lets the
/// sections of one chip reuse the cached documents.
/// </summary>
public sealed class DraftWorker(DraftQueue queue, IServiceScopeFactory scopes, ILogger<DraftWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await MarkInterruptedAsync(stoppingToken);

        await foreach (var draftId in queue.ReadAllAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<DraftWriter>().RunAsync(draftId, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Writing draft {DraftId} failed", draftId);
            }
        }
    }

    /// <summary>Drafts left queued or running when the server last stopped will never finish; say so.</summary>
    private async Task MarkInterruptedAsync(CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ChipDocsDbContext>();
            await db.NoteSectionDrafts
                .Where(d => d.Status == DraftStatus.Queued || d.Status == DraftStatus.Running)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(d => d.Status, DraftStatus.Failed)
                    .SetProperty(d => d.Error, "The server restarted before this draft was finished. Draft it again."), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Couldn't clear drafts interrupted by a restart");
        }
    }
}
