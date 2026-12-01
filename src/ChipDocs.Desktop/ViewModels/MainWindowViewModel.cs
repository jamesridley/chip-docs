using System.Collections.ObjectModel;
using System.ComponentModel;
using ChipDocs.Contracts.Chips;
using ChipDocs.Contracts.Imports;
using ChipDocs.Contracts.Notes;
using ChipDocs.Desktop.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ChipDocs.Desktop.ViewModels;

/// <summary>A file chosen by the user, from the file picker or a drag and drop.</summary>
public sealed record PickedFile(string Name, Func<Task<Stream>> OpenReadAsync);

/// <summary>
/// The main window, laid out like VS Code: chips and note templates on the left, tabs of open
/// notes in the middle, and the active chip's details on the right.
/// </summary>
public partial class MainWindowViewModel : ObservableObject, IWorkspace
{
    private readonly Dictionary<string, bool> _expanded = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<ChipListItem> _allChips = [];
    private CancellationTokenSource? _detailsCts;
    private Guid? _detailsChipId;

    public MainWindowViewModel(ChipDocsApiClient api)
    {
        Api = api;
        Status = "Not loaded yet";
    }

    public ChipDocsApiClient Api { get; }

    // Things only the window can do; it sets these when it's shown.
    public Func<Task<PickedFile?>>? PickPdf { get; set; }
    public Func<AddChipViewModel, Task<bool>>? ShowAddChip { get; set; }
    public Func<string, Task>? OpenFile { get; set; }
    public Func<string, Task>? OpenUri { get; set; }
    public Func<string, string, string, Task<bool>>? Confirm { get; set; }

    public ObservableCollection<ManufacturerNode> ChipTree { get; } = [];
    public ObservableCollection<TemplateItem> Templates { get; } = [];
    public ObservableCollection<TabViewModel> Tabs { get; } = [];

    [ObservableProperty]
    public partial TabViewModel? ActiveTab { get; set; }

    [ObservableProperty]
    public partial ChipNode? SelectedChipNode { get; set; }

    [ObservableProperty]
    public partial ChipDetailsViewModel? Details { get; set; }

    [ObservableProperty]
    public partial string? SearchText { get; set; }

    [ObservableProperty]
    public partial string Status { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLibraryEmpty), nameof(ChipCountText))]
    public partial int ChipCount { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLibraryEmpty))]
    public partial bool IsLoaded { get; set; }

    [ObservableProperty]
    public partial bool IsDropTargetActive { get; set; }

    public bool HasTabs => Tabs.Count > 0;
    public bool IsLibraryEmpty => IsLoaded && _allChips.Count == 0;
    public string ChipCountText => ChipCount.ToString();

    // ---- Loading ----

    /// <summary>Reloads the chip tree and templates (Refresh, startup).</summary>
    [RelayCommand]
    private Task RefreshAsync() => RunAsync(async () =>
    {
        await ReloadTemplatesAsync();
        await ReloadChipsAsync();
        Status = _allChips.Count == 1 ? "1 chip" : $"{_allChips.Count} chips";
    });

    private async Task ReloadChipsAsync()
    {
        _allChips = await Api.ListChipsAsync(search: null, manufacturerId: null, newestFirst: false);
        IsLoaded = true;
        RebuildTree();
    }

    partial void OnSearchTextChanged(string? value) => RebuildTree();

    /// <summary>Groups chips by manufacturer, filtered by the search box, keeping folders open or closed as they were.</summary>
    private void RebuildTree()
    {
        foreach (var node in ChipTree)
            _expanded[node.Name] = node.IsExpanded;

        var filter = SearchText?.Trim();
        var chips = string.IsNullOrEmpty(filter)
            ? _allChips
            : _allChips.Where(c => c.PartNumber.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                                   c.Manufacturer.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                                   c.Family.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();

        ChipTree.Clear();
        foreach (var group in chips.GroupBy(c => c.Manufacturer).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
        {
            var node = new ManufacturerNode(group.Key)
            {
                IsExpanded = !string.IsNullOrEmpty(filter) || _expanded.GetValueOrDefault(group.Key, true),
            };
            foreach (var chip in group.OrderBy(c => c.PartNumber, StringComparer.OrdinalIgnoreCase))
                node.Chips.Add(new ChipNode(chip));
            ChipTree.Add(node);
        }

        ChipCount = chips.Count;
        RevealActiveChip();
    }

    public async Task ReloadTemplatesAsync()
    {
        var templates = await Api.ListNoteTemplatesAsync();
        Templates.Clear();
        foreach (var t in templates)
            Templates.Add(new TemplateItem(t, OpenTemplateAsync));

        foreach (var tab in Tabs.OfType<NoteTabViewModel>())
            tab.TemplatesReloaded();
    }

    // ---- Tabs ----

    public Task OpenChipAsync(Guid chipId, string partNumber, bool preview) =>
        OpenTabAsync(new NoteTabViewModel(this, chipId, partNumber), preview);

    private Task OpenTemplateAsync(TemplateItem template) =>
        OpenTabAsync(new TemplateTabViewModel(this, template.Id, template.Name), preview: false);

    [RelayCommand]
    private Task NewTemplateAsync() =>
        OpenTabAsync(new TemplateTabViewModel(this, templateId: null, "New template"), preview: false);

    public async Task OpenPageAsync(Guid revisionId, int page)
    {
        if (Tabs.OfType<PageTabViewModel>().FirstOrDefault(t => t.RevisionId == revisionId) is { } existing)
        {
            Activate(existing);
            await existing.GoToAsync(page);
            return;
        }

        await OpenTabAsync(new PageTabViewModel(this, revisionId, page), preview: false);
    }

    /// <summary>
    /// Focuses the tab if it's already open. Otherwise opens it; a preview tab replaces the
    /// current preview tab (if it has no unsaved edits), like single-clicking files in VS Code.
    /// </summary>
    private async Task OpenTabAsync(TabViewModel tab, bool preview)
    {
        if (Tabs.FirstOrDefault(t => t.Key == tab.Key) is { } existing)
        {
            if (!preview)
                existing.IsPreview = false;
            Activate(existing);
            return;
        }

        tab.IsPreview = preview;
        var index = Tabs.Count;
        if (preview && Tabs.FirstOrDefault(t => t.IsPreview && !t.IsDirty) is { } oldPreview)
        {
            index = Tabs.IndexOf(oldPreview);
            Detach(oldPreview);
            Tabs.RemoveAt(index);
        }

        tab.PropertyChanged += OnTabChanged;
        Tabs.Insert(index, tab);
        OnPropertyChanged(nameof(HasTabs));
        Activate(tab);
        await tab.LoadAsync();
    }

    public void Activate(TabViewModel tab)
    {
        foreach (var t in Tabs)
            t.IsActive = ReferenceEquals(t, tab);
        ActiveTab = tab;
    }

    public async Task CloseTabAsync(TabViewModel tab, bool force = false)
    {
        if (!force && tab.IsDirty && !await ConfirmAsync(
                "Close without saving?",
                $"{tab.Title} has edits that haven't been saved.",
                "Close and discard"))
        {
            return;
        }

        var index = Tabs.IndexOf(tab);
        if (index < 0)
            return;

        Detach(tab);
        Tabs.RemoveAt(index);
        OnPropertyChanged(nameof(HasTabs));
        if (ReferenceEquals(ActiveTab, tab))
        {
            if (Tabs.Count == 0)
            {
                ActiveTab = null;
            }
            else
            {
                Activate(Tabs[Math.Min(index, Tabs.Count - 1)]);
            }
        }
    }

    [RelayCommand]
    private Task CloseActiveTabAsync() => ActiveTab is { } tab ? CloseTabAsync(tab) : Task.CompletedTask;

    [RelayCommand]
    private Task SaveActiveAsync() => ActiveTab?.SaveAsync() ?? Task.CompletedTask;

    private void Detach(TabViewModel tab)
    {
        tab.PropertyChanged -= OnTabChanged;
        tab.OnClosed();
    }

    private void OnTabChanged(object? sender, PropertyChangedEventArgs e)
    {
        // Nothing to track yet; kept so tabs can report changes the window cares about.
    }

    partial void OnActiveTabChanged(TabViewModel? value)
    {
        if (value is NoteTabViewModel note)
        {
            RevealActiveChip();
            _ = LoadDetailsAsync(note.ChipId);
        }
    }

    /// <summary>Highlights the active note's chip in the tree, like VS Code's explorer follows the editor.</summary>
    private void RevealActiveChip()
    {
        if (ActiveTab is not NoteTabViewModel note)
            return;

        foreach (var manufacturer in ChipTree)
        {
            if (manufacturer.Chips.FirstOrDefault(c => c.Id == note.ChipId) is { } node)
            {
                manufacturer.IsExpanded = true;
                SelectedChipNode = node;
                return;
            }
        }
    }

    // ---- Links ----

    public async Task OpenLinkAsync(WikiLink link, LinkTarget? known, Guid? fromChipId)
    {
        try
        {
            var target = known ?? await Api.ResolveLinkAsync(link.Target, fromChipId);
            switch (target.Kind)
            {
                case LinkKinds.Chip when target.ChipId is { } chipId:
                    await OpenChipAsync(chipId, target.PartNumber ?? link.Name, preview: false);
                    break;
                case LinkKinds.Page when target.RevisionId is { } revisionId:
                    await OpenPageAsync(revisionId, target.Page ?? 1);
                    break;
                default:
                    Status = $"Nothing in the library matches [[{link.Target}]]. Link a chip by part number, or a page as [[DOC#p12]].";
                    break;
            }
        }
        catch (Exception ex) when (ex is ApiException or HttpRequestException)
        {
            Status = Describe(ex);
        }
    }

    public Task OpenPdfAsync(Guid revisionId, string fileName) => RunAsync(async () =>
    {
        Status = $"Opening {fileName}…";
        var path = await Api.DownloadRevisionAsync(revisionId, fileName);
        if (OpenFile is not null)
            await OpenFile(path);
        Status = $"Opened {fileName}.";
    });

    public Task OpenUrlAsync(string url) => RunAsync(async () =>
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" or "mailto" && OpenUri is not null)
            await OpenUri(url);
        else
            Status = $"Not opening {url}: only web and email links open from notes.";
    });

    public async Task<bool> ConfirmAsync(string title, string message, string confirmText) =>
        Confirm is null || await Confirm(title, message, confirmText);

    public void SetStatus(string message) => Status = message;

    // ---- Adding chips ----

    [RelayCommand]
    private Task AddManuallyAsync() =>
        ShowAddChipAndOpenAsync(new AddChipViewModel(Api, preview: null, ManufacturerNames()));

    [RelayCommand]
    private async Task ImportPdfAsync()
    {
        if (PickPdf is not null && await PickPdf() is { } file)
        {
            await ImportFileAsync(file);
        }
    }

    /// <summary>Uploads a PDF, then opens the Add chip dialog filled with what was read from it.</summary>
    public Task ImportFileAsync(PickedFile file) => RunAsync(async () =>
    {
        Status = $"Reading {file.Name}…";
        PdfImportPreview preview;
        await using (var stream = await file.OpenReadAsync())
        {
            preview = await Api.ImportPdfAsync(stream, file.Name);
        }

        Status = $"Read {preview.PageCount} pages from {file.Name}. Check the details to add the chip.";
        await ShowAddChipAndOpenAsync(new AddChipViewModel(Api, preview, ManufacturerNames()));
    });

    private async Task ShowAddChipAndOpenAsync(AddChipViewModel dialog)
    {
        if (ShowAddChip is null || !await ShowAddChip(dialog) || dialog.Created is not { } created)
        {
            Status = "Nothing added.";
            return;
        }

        SearchText = null;
        await RunAsync(ReloadChipsAsync);
        await ReloadTemplatesSafelyAsync();
        await OpenChipAsync(created.Id, created.PartNumber, preview: false);
        Status = created.Documents.Count > 0
            ? $"Added {created.PartNumber} with {created.Documents[0].Title}."
            : $"Added {created.PartNumber}.";
    }

    private Task ReloadTemplatesSafelyAsync() => RunAsync(ReloadTemplatesAsync);

    private List<string> ManufacturerNames() => ChipTree.Select(m => m.Name).ToList();

    // ---- Right pane ----

    private async Task LoadDetailsAsync(Guid chipId)
    {
        if (_detailsChipId == chipId && Details is not null)
            return;

        _detailsCts?.Cancel();
        var cts = _detailsCts = new CancellationTokenSource();
        try
        {
            var chip = await Api.GetChipAsync(chipId, cts.Token);
            if (!cts.IsCancellationRequested)
            {
                Details = new ChipDetailsViewModel(chip, d => OpenPdfAsync(d.RevisionId, d.FileName));
                _detailsChipId = chipId;
            }
        }
        catch (OperationCanceledException)
        {
            // Another tab became active.
        }
        catch (Exception ex) when (ex is ApiException or HttpRequestException)
        {
            Status = Describe(ex);
        }
    }

    // ---- Helpers ----

    /// <summary>Runs an action and puts any API or connection problem in the status bar.</summary>
    private async Task RunAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (OperationCanceledException)
        {
            // Superseded or closed.
        }
        catch (Exception ex) when (ex is ApiException or HttpRequestException or IOException or InvalidOperationException)
        {
            Status = Describe(ex);
        }
    }

    private string Describe(Exception ex) => ex switch
    {
        HttpRequestException http =>
            $"Can't reach the ChipDocs API at {Api.BaseAddress} ({http.Message}). " +
            @"Running locally? Start it with .\dev.cmd -NoDesktop, then press Refresh.",
        _ => ex.Message,
    };
}
