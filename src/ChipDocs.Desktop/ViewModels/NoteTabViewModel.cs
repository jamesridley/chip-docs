using System.Collections.ObjectModel;
using System.ComponentModel;
using ChipDocs.Contracts.Notes;
using ChipDocs.Desktop.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ChipDocs.Desktop.ViewModels;

/// <summary>A chip's note: one editable Markdown section per template section.</summary>
public sealed partial class NoteTabViewModel : TabViewModel
{
    private bool _suppressTemplateChange;

    public NoteTabViewModel(IWorkspace workspace, Guid chipId, string partNumber) : base(workspace)
    {
        ChipId = chipId;
        PartNumber = partNumber;
        Title = partNumber;
        ToolTip = $"{partNumber} note";
    }

    public Guid ChipId { get; }
    public string PartNumber { get; }
    public override string Key => $"chip:{ChipId}";

    public ObservableCollection<NoteSectionViewModel> Sections { get; } = [];
    public ObservableCollection<BacklinkItem> Backlinks { get; } = [];
    public ObservableCollection<TemplateItem> Templates => Workspace.Templates;

    [ObservableProperty]
    public partial IReadOnlyDictionary<string, LinkTarget>? Links { get; set; }

    [ObservableProperty]
    public partial TemplateItem? SelectedTemplate { get; set; }

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    /// <summary>Whether AI drafting is available for this chip (the server has a key and the chip has documents).</summary>
    [ObservableProperty]
    public partial bool CanDraft { get; set; }

    [ObservableProperty]
    public partial string? DraftUnavailableReason { get; set; }

    public string DraftButtonToolTip => DraftUnavailableReason ??
        "Claude drafts each empty section from this chip's documents, with page citations. Nothing goes into the note until you accept it.";

    [ObservableProperty]
    public partial string? Error { get; set; }

    public bool HasBacklinks => Backlinks.Count > 0;

    public override bool IsDirty => Sections.Any(s => s.IsDirty);

    internal ChipDocsApiClient Api => Workspace.Api;

    public override async Task LoadAsync()
    {
        IsLoading = true;
        Error = null;
        try
        {
            Apply(await Api.GetChipNoteAsync(ChipId));
            await LoadBacklinksAsync();
        }
        catch (Exception ex) when (ex is ApiException or HttpRequestException)
        {
            Error = $"Couldn't load the note: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    public override async Task SaveAsync()
    {
        foreach (var section in Sections.Where(s => s.IsDirty).ToList())
        {
            await section.SaveAsync();
        }
    }

    /// <summary>Opens a [[link]] (a <see cref="WikiLink"/>) or a URL (a string).</summary>
    [RelayCommand]
    private Task OpenLinkAsync(object? parameter) => parameter switch
    {
        WikiLink link => Workspace.OpenLinkAsync(link, Links?.GetValueOrDefault(link.Target), ChipId),
        string url => Workspace.OpenUrlAsync(url),
        _ => Task.CompletedTask,
    };

    /// <summary>Queues AI drafts for every empty section.</summary>
    [RelayCommand]
    private async Task DraftEmptySectionsAsync()
    {
        try
        {
            var result = await Api.DraftEmptySectionsAsync(ChipId);
            Report(result.Message);
            await RefreshDraftsAsync();
            WatchDrafts();
        }
        catch (Exception ex) when (ex is ApiException or HttpRequestException)
        {
            Report($"Couldn't start drafting: {ex.Message}");
        }
    }

    internal void Report(string message) => Workspace.SetStatus(message);

    private CancellationTokenSource? _watchCts;

    /// <summary>While any draft is being written, check every couple of seconds until all have finished.</summary>
    internal void WatchDrafts()
    {
        if (_watchCts is not null || !Sections.Any(s => s.IsAiDraftPending))
            return;

        var cts = _watchCts = new CancellationTokenSource();
        _ = WatchAsync(cts);
    }

    private async Task WatchAsync(CancellationTokenSource cts)
    {
        try
        {
            while (!cts.IsCancellationRequested && Sections.Any(s => s.IsAiDraftPending))
            {
                await Task.Delay(TimeSpan.FromSeconds(2), cts.Token);
                await RefreshDraftsAsync();
            }
        }
        catch (OperationCanceledException)
        {
            // Tab closed.
        }
        catch (Exception ex) when (ex is ApiException or HttpRequestException)
        {
            Report($"Stopped checking on drafts: {ex.Message}");
        }
        finally
        {
            if (ReferenceEquals(_watchCts, cts))
                _watchCts = null;
        }
    }

    /// <summary>Picks up draft progress without disturbing sections being edited.</summary>
    private async Task RefreshDraftsAsync()
    {
        var note = await Api.GetChipNoteAsync(ChipId);
        Links = note.Links;
        CanDraft = note.CanDraft;
        DraftUnavailableReason = note.DraftUnavailableReason;
        OnPropertyChanged(nameof(DraftButtonToolTip));
        foreach (var item in note.Sections)
        {
            Sections.FirstOrDefault(s => s.Key == item.Key)?.UpdateDraft(item.Draft);
        }
    }

    public override void OnClosed() => _watchCts?.Cancel();

    internal async Task OnSectionSavedAsync()
    {
        // New links may have been typed; refresh where they point without disturbing other sections being edited.
        try
        {
            Links = (await Api.GetChipNoteAsync(ChipId)).Links;
        }
        catch (Exception ex) when (ex is ApiException or HttpRequestException)
        {
            Workspace.SetStatus($"Saved, but couldn't refresh links: {ex.Message}");
        }
    }

    partial void OnSelectedTemplateChanged(TemplateItem? value)
    {
        if (!_suppressTemplateChange && value is not null)
        {
            _ = ChangeTemplateAsync(value);
        }
    }

    private async Task ChangeTemplateAsync(TemplateItem template)
    {
        if (IsDirty && !await Workspace.ConfirmAsync(
                "Switch template?",
                "Switching templates reloads the note, and the sections you're editing haven't been saved.",
                "Discard edits and switch"))
        {
            SelectTemplate(Sections.Count > 0 ? _currentTemplateId : null);
            return;
        }

        try
        {
            Apply(await Api.SetNoteTemplateAsync(ChipId, template.Id));
            Workspace.SetStatus($"{PartNumber} now uses the {template.Name} template.");
        }
        catch (Exception ex) when (ex is ApiException or HttpRequestException)
        {
            Error = $"Couldn't change the template: {ex.Message}";
        }
    }

    private Guid? _currentTemplateId;

    private void Apply(ChipNote note)
    {
        foreach (var old in Sections)
            old.PropertyChanged -= OnSectionChanged;

        Sections.Clear();
        foreach (var item in note.Sections)
        {
            var section = new NoteSectionViewModel(this, item);
            section.PropertyChanged += OnSectionChanged;
            Sections.Add(section);
        }

        Links = note.Links;
        CanDraft = note.CanDraft;
        DraftUnavailableReason = note.DraftUnavailableReason;
        OnPropertyChanged(nameof(DraftButtonToolTip));
        _currentTemplateId = note.TemplateId;
        SelectTemplate(note.TemplateId);
        RaiseDirtyChanged();
        WatchDrafts();
    }

    private void SelectTemplate(Guid? templateId)
    {
        _suppressTemplateChange = true;
        SelectedTemplate = Templates.FirstOrDefault(t => t.Id == templateId);
        _suppressTemplateChange = false;
    }

    /// <summary>The template list was reloaded (e.g. a template was renamed); keep showing the right one.</summary>
    internal void TemplatesReloaded() => SelectTemplate(_currentTemplateId);

    private async Task LoadBacklinksAsync()
    {
        Backlinks.Clear();
        foreach (var b in await Api.GetBacklinksAsync(ChipId))
        {
            Backlinks.Add(new BacklinkItem(b, new AsyncRelayCommand(() => Workspace.OpenChipAsync(b.ChipId, b.PartNumber, preview: false))));
        }

        OnPropertyChanged(nameof(HasBacklinks));
    }

    private void OnSectionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(NoteSectionViewModel.IsDirty))
        {
            RaiseDirtyChanged();
        }
    }
}

public sealed record BacklinkItem(Backlink Link, IAsyncRelayCommand OpenCommand)
{
    public string Text => $"{Link.PartNumber} · {Link.Heading}";
}
