using System.Collections.ObjectModel;
using ChipDocs.Contracts.Chips;
using ChipDocs.Desktop.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ChipDocs.Desktop.ViewModels;

public partial class MainWindowViewModel : ObservableObject
{
    private readonly ChipDocsApiClient _api;

    public MainWindowViewModel(ChipDocsApiClient api)
    {
        _api = api;
        Status = "Not loaded yet";
    }

    public ObservableCollection<ChipListItem> Chips { get; } = [];

    [ObservableProperty]
    public partial string? SearchText { get; set; }

    [ObservableProperty]
    public partial string Status { get; set; }

    [RelayCommand]
    private async Task LoadAsync(CancellationToken ct)
    {
        Status = "Loading…";
        try
        {
            var chips = await _api.ListChipsAsync(SearchText, ct);
            Chips.Clear();
            foreach (var chip in chips)
            {
                Chips.Add(chip);
            }

            Status = chips.Count == 1 ? "1 chip" : $"{chips.Count} chips";
        }
        catch (HttpRequestException ex)
        {
            Status = $"Can't reach the ChipDocs API: {ex.Message}";
        }
    }
}
