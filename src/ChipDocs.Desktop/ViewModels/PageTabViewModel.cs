using ChipDocs.Contracts.Notes;
using ChipDocs.Desktop.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ChipDocs.Desktop.ViewModels;

/// <summary>
/// The text of one page of a document, opened from a [[DOC#p12]] link. One tab per document;
/// following another link into the same document moves this tab to that page.
/// </summary>
public sealed partial class PageTabViewModel : TabViewModel
{
    public PageTabViewModel(IWorkspace workspace, Guid revisionId, int page) : base(workspace)
    {
        RevisionId = revisionId;
        PageNumber = page;
        Title = $"p.{page}";
    }

    public Guid RevisionId { get; }
    public override string Key => $"page:{RevisionId}";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PreviousCommand), nameof(NextCommand))]
    public partial int PageNumber { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PreviousCommand), nameof(NextCommand))]
    public partial DocumentPageText? Page { get; set; }

    [ObservableProperty]
    public partial string? Error { get; set; }

    public string Heading => Page?.DocumentTitle ?? "";

    public string Subtitle => Page is not { } p
        ? ""
        : string.Join(" · ", new[] { $"Page {p.PageNumber} of {p.PageCount}", p.DocNumber, p.Revision, p.FileName }
            .Where(s => !string.IsNullOrWhiteSpace(s)));

    public string Text => string.IsNullOrWhiteSpace(Page?.Text) ? "(No text on this page — it may be a diagram or a scanned image.)" : Page!.Text;

    public override Task LoadAsync() => GoToAsync(PageNumber);

    public async Task GoToAsync(int page)
    {
        Error = null;
        try
        {
            Page = await Workspace.Api.GetPageTextAsync(RevisionId, page);
            PageNumber = page;
            Title = $"{Page.DocNumber ?? Shorten(Page.DocumentTitle)} p.{page}";
            ToolTip = $"{Page.DocumentTitle}, page {page}";
            OnPropertyChanged(nameof(Heading));
            OnPropertyChanged(nameof(Subtitle));
            OnPropertyChanged(nameof(Text));
        }
        catch (Exception ex) when (ex is ApiException or HttpRequestException)
        {
            Error = $"Couldn't load page {page}: {ex.Message}";
        }
    }

    [RelayCommand(CanExecute = nameof(HasPrevious))]
    private Task PreviousAsync() => GoToAsync(PageNumber - 1);

    [RelayCommand(CanExecute = nameof(HasNext))]
    private Task NextAsync() => GoToAsync(PageNumber + 1);

    [RelayCommand]
    private Task OpenPdfAsync() =>
        Page is { } p ? Workspace.OpenPdfAsync(RevisionId, p.FileName) : Task.CompletedTask;

    private bool HasPrevious() => Page is not null && PageNumber > 1;
    private bool HasNext() => Page is { } p && PageNumber < p.PageCount;

    private static string Shorten(string title) => title.Length <= 24 ? title : title[..22] + "…";
}
