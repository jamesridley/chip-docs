using System.Collections.ObjectModel;
using ChipDocs.Contracts.Chips;
using ChipDocs.Desktop.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ChipDocs.Desktop.ViewModels;

/// <summary>A file chosen by the user, from the file picker or a drag and drop.</summary>
public sealed record PickedFile(string Name, Func<Task<Stream>> OpenReadAsync);

/// <summary>
/// The library window: sidebar filters on the left, chip table in the middle, details on the right.
/// </summary>
public partial class MainWindowViewModel : ObservableObject
{
    private readonly ChipDocsApiClient _api;
    private CancellationTokenSource? _detailsCts;
    private int _chipsVersion;
    private bool _suppressFilterReload;

    public MainWindowViewModel(ChipDocsApiClient api)
    {
        _api = api;
        LibraryItems =
        [
            new SidebarItem(SidebarKind.All, "All chips"),
            new SidebarItem(SidebarKind.Recent, "Recently added"),
        ];
        SelectedLibraryItem = LibraryItems[0];
        ListHeading = "All chips";
        Status = "Not loaded yet";
    }

    // Things only the window can do; it sets these when it's shown.
    public Func<Task<PickedFile?>>? PickPdf { get; set; }
    public Func<AddChipViewModel, Task<bool>>? ShowAddChip { get; set; }
    public Func<string, Task>? OpenFile { get; set; }

    public ObservableCollection<SidebarItem> LibraryItems { get; }
    public ObservableCollection<SidebarItem> ManufacturerItems { get; } = [];
    public ObservableCollection<ChipRow> Chips { get; } = [];

    [ObservableProperty]
    public partial SidebarItem? SelectedLibraryItem { get; set; }

    [ObservableProperty]
    public partial SidebarItem? SelectedManufacturer { get; set; }

    [ObservableProperty]
    public partial ChipRow? SelectedChip { get; set; }

    [ObservableProperty]
    public partial ChipDetailsViewModel? Details { get; set; }

    [ObservableProperty]
    public partial string? SearchText { get; set; }

    [ObservableProperty]
    public partial string ListHeading { get; set; }

    [ObservableProperty]
    public partial string Status { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLibraryEmpty))]
    public partial bool IsLoaded { get; set; }

    [ObservableProperty]
    public partial bool IsDropTargetActive { get; set; }

    public bool IsLibraryEmpty => IsLoaded && Chips.Count == 0;

    public string EmptyTitle => string.IsNullOrWhiteSpace(SearchText) && SelectedManufacturer is null
        ? "No chips yet"
        : "No matching chips";

    public string EmptyHint => string.IsNullOrWhiteSpace(SearchText) && SelectedManufacturer is null
        ? "Drop a datasheet PDF anywhere in this window, or use Add chip."
        : "Try a different search or pick All chips.";

    partial void OnSelectedLibraryItemChanged(SidebarItem? value)
    {
        if (value is null || _suppressFilterReload)
            return;

        WithoutFilterReload(() => SelectedManufacturer = null);
        _ = RunAsync(() => ReloadChipsAsync(selectId: null, CancellationToken.None));
    }

    partial void OnSelectedManufacturerChanged(SidebarItem? value)
    {
        if (value is null || _suppressFilterReload)
            return;

        WithoutFilterReload(() => SelectedLibraryItem = null);
        _ = RunAsync(() => ReloadChipsAsync(selectId: null, CancellationToken.None));
    }

    partial void OnSelectedChipChanged(ChipRow? value) => _ = LoadDetailsAsync(value);

    /// <summary>Refreshes manufacturers and chips (Refresh button, Enter in the search box, startup).</summary>
    [RelayCommand]
    private Task LoadAsync(CancellationToken ct) => RunAsync(async () =>
    {
        await ReloadManufacturersAsync(ct);
        await ReloadChipsAsync(SelectedChip?.Id, ct);
    });

    [RelayCommand]
    private Task AddManuallyAsync() =>
        ShowAddChipAndRefreshAsync(new AddChipViewModel(_api, preview: null, ManufacturerNames()));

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
        Contracts.Imports.PdfImportPreview preview;
        await using (var stream = await file.OpenReadAsync())
        {
            preview = await _api.ImportPdfAsync(stream, file.Name);
        }

        Status = $"Read {preview.PageCount} pages from {file.Name}. Check the details to add the chip.";
        await ShowAddChipAndRefreshAsync(new AddChipViewModel(_api, preview, ManufacturerNames()));
    });

    private async Task ShowAddChipAndRefreshAsync(AddChipViewModel dialog)
    {
        if (ShowAddChip is null || !await ShowAddChip(dialog) || dialog.Created is not { } created)
        {
            Status = "Nothing added.";
            return;
        }

        // Show the new chip: back to All chips with no search, then select it.
        WithoutFilterReload(() =>
        {
            SearchText = null;
            SelectedManufacturer = null;
            SelectedLibraryItem = LibraryItems[0];
        });

        await RunAsync(async () =>
        {
            await ReloadManufacturersAsync(CancellationToken.None);
            await ReloadChipsAsync(created.Id, CancellationToken.None);
        });
        Status = created.Documents.Count > 0
            ? $"Added {created.PartNumber} with {created.Documents[0].Title}."
            : $"Added {created.PartNumber}.";
    }

    private async Task ReloadManufacturersAsync(CancellationToken ct)
    {
        var manufacturers = await _api.ListManufacturersAsync(ct);
        var selectedId = SelectedManufacturer?.ManufacturerId;

        WithoutFilterReload(() =>
        {
            ManufacturerItems.Clear();
            foreach (var m in manufacturers)
            {
                ManufacturerItems.Add(new SidebarItem(SidebarKind.Manufacturer, m.Name, m.ChipCount, m.Id));
            }

            SelectedManufacturer = ManufacturerItems.FirstOrDefault(m => m.ManufacturerId == selectedId);
        });
    }

    private async Task ReloadChipsAsync(Guid? selectId, CancellationToken ct)
    {
        var version = ++_chipsVersion;
        var chips = await _api.ListChipsAsync(
            SearchText,
            SelectedManufacturer?.ManufacturerId,
            newestFirst: SelectedLibraryItem?.Kind == SidebarKind.Recent,
            ct);

        if (version != _chipsVersion)
            return; // A newer reload started while this one was in flight.

        Chips.Clear();
        foreach (var chip in chips)
        {
            Chips.Add(new ChipRow(chip));
        }

        ListHeading = SelectedManufacturer?.Label ?? SelectedLibraryItem?.Label ?? "All chips";
        Status = chips.Count == 1 ? "1 chip" : $"{chips.Count} chips";
        SelectedChip = selectId is null ? null : Chips.FirstOrDefault(c => c.Id == selectId);
        IsLoaded = true;
        OnPropertyChanged(nameof(IsLibraryEmpty));
        OnPropertyChanged(nameof(EmptyTitle));
        OnPropertyChanged(nameof(EmptyHint));
    }

    private async Task LoadDetailsAsync(ChipRow? row)
    {
        _detailsCts?.Cancel();
        if (row is null)
        {
            Details = null;
            return;
        }

        var cts = _detailsCts = new CancellationTokenSource();
        try
        {
            var chip = await _api.GetChipAsync(row.Id, cts.Token);
            if (!cts.IsCancellationRequested)
            {
                Details = new ChipDetailsViewModel(chip, OpenDocumentAsync);
            }
        }
        catch (OperationCanceledException)
        {
            // Another chip was selected.
        }
        catch (Exception ex) when (ex is ApiException or HttpRequestException)
        {
            Status = Describe(ex);
        }
    }

    private Task OpenDocumentAsync(ChipDocumentItem document) => RunAsync(async () =>
    {
        Status = $"Opening {document.FileName}…";
        var path = await _api.DownloadRevisionAsync(document.RevisionId, document.FileName);
        if (OpenFile is not null)
        {
            await OpenFile(path);
        }

        Status = $"Opened {document.FileName}.";
    });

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
            $"Can't reach the ChipDocs API at {_api.BaseAddress} ({http.Message}). " +
            @"Running locally? Start it with .\dev -NoDesktop, then press Refresh.",
        _ => ex.Message,
    };

    private List<string> ManufacturerNames() => ManufacturerItems.Select(m => m.Label).ToList();

    private void WithoutFilterReload(Action change)
    {
        var previous = _suppressFilterReload;
        _suppressFilterReload = true;
        try
        {
            change();
        }
        finally
        {
            _suppressFilterReload = previous;
        }
    }
}
