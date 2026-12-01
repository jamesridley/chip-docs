using ChipDocs.Contracts;
using ChipDocs.Contracts.Chips;
using ChipDocs.Contracts.Imports;
using ChipDocs.Desktop.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ChipDocs.Desktop.ViewModels;

/// <summary>
/// The Add chip dialog. With a PDF preview, fields start filled from what the API read
/// and the PDF is attached as the chip's first document.
/// </summary>
public partial class AddChipViewModel : ObservableObject
{
    private readonly ChipDocsApiClient _api;

    public AddChipViewModel(ChipDocsApiClient api, PdfImportPreview? preview, IReadOnlyList<string> manufacturers)
    {
        _api = api;
        Preview = preview;
        Manufacturers = manufacturers;
        Lifecycles = Vocabulary.Lifecycles.Select(v => new Choice(v, Labels.Humanize(v))).ToList();
        DocumentTypes = Vocabulary.DocumentTypes.Select(v => new Choice(v, Labels.Humanize(v))).ToList();
        SelectedLifecycle = Lifecycles[0];
        SelectedDocumentType = DocumentTypes.FirstOrDefault(t => t.Value == preview?.DocumentType) ?? DocumentTypes[0];

        PartNumber = preview?.PartNumbers.FirstOrDefault() ?? "";
        Manufacturer = preview?.Manufacturer ?? "";
        Family = preview?.Family ?? "";
        DocumentTitle = preview?.Title;
        DocNumber = preview?.DocNumber;
        Revision = preview?.Revision;

        PartNumberSuggestions = (preview?.PartNumbers ?? [])
            .Select(p => new PartNumberSuggestion(p, new RelayCommand(() => PartNumber = p)))
            .ToList();
    }

    public PdfImportPreview? Preview { get; }
    public bool HasPdf => Preview is not null;
    public string Heading => HasPdf ? "Add chip from PDF" : "Add chip";

    public string? FileName => Preview?.FileName;

    public string? FileMeta => Preview is null
        ? null
        : $"{Preview.PageCount} pages · {Labels.FileSize(Preview.SizeBytes)}";

    public string? AlreadyImportedNote => Preview?.AlreadyImported is not { } existing
        ? null
        : existing.PartNumbers.Count == 0
            ? "This PDF is already in the library. The new chip will share it."
            : $"This PDF is already in the library, linked to {string.Join(", ", existing.PartNumbers)}. The new chip will share it.";

    public IReadOnlyList<string> Manufacturers { get; }
    public IReadOnlyList<Choice> Lifecycles { get; }
    public IReadOnlyList<Choice> DocumentTypes { get; }
    public IReadOnlyList<PartNumberSuggestion> PartNumberSuggestions { get; }
    public bool HasPartNumberSuggestions => PartNumberSuggestions.Count > 1;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string PartNumber { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string Manufacturer { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string Family { get; set; }

    [ObservableProperty]
    public partial string? Package { get; set; }

    [ObservableProperty]
    public partial Choice SelectedLifecycle { get; set; }

    [ObservableProperty]
    public partial string? DocumentTitle { get; set; }

    [ObservableProperty]
    public partial Choice SelectedDocumentType { get; set; }

    [ObservableProperty]
    public partial string? DocNumber { get; set; }

    [ObservableProperty]
    public partial string? Revision { get; set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool IsSaving { get; set; }

    /// <summary>Set once the chip has been created.</summary>
    public ChipDetails? Created { get; private set; }

    /// <summary>Raised to close the dialog: true when a chip was added.</summary>
    public event Action<bool>? CloseRequested;

    [RelayCommand]
    private void Cancel() => CloseRequested?.Invoke(false);

    private bool CanSave() =>
        !IsSaving &&
        !string.IsNullOrWhiteSpace(PartNumber) &&
        !string.IsNullOrWhiteSpace(Manufacturer) &&
        !string.IsNullOrWhiteSpace(Family);

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        IsSaving = true;
        ErrorMessage = null;
        try
        {
            var datasheet = Preview is null
                ? null
                : new NewDatasheet(
                    Preview.FileToken,
                    Preview.FileName,
                    Blank(DocumentTitle) ?? Preview.Title,
                    SelectedDocumentType.Value,
                    Blank(DocNumber),
                    Blank(Revision));

            Created = await _api.CreateChipAsync(new CreateChipRequest(
                Manufacturer.Trim(),
                Family.Trim(),
                PartNumber.Trim(),
                Blank(Package),
                SelectedLifecycle.Value,
                Datasheet: datasheet));

            CloseRequested?.Invoke(true);
        }
        catch (ApiException ex)
        {
            ErrorMessage = ex.Message;
        }
        catch (HttpRequestException ex)
        {
            ErrorMessage = $"Couldn't reach the ChipDocs API: {ex.Message}";
        }
        finally
        {
            IsSaving = false;
        }
    }

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
