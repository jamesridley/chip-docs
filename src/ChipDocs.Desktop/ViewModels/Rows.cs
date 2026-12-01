using ChipDocs.Contracts.Chips;
using CommunityToolkit.Mvvm.Input;

namespace ChipDocs.Desktop.ViewModels;

/// <summary>The right-hand details pane for one chip.</summary>
public sealed class ChipDetailsViewModel(ChipDetails chip, Func<ChipDocumentItem, Task> openDocument)
{
    public string PartNumber => chip.PartNumber;
    public string Subtitle => $"{chip.Manufacturer} · {chip.Family}";
    public string Manufacturer => chip.Manufacturer;
    public string Family => chip.Family;
    public string Package => chip.Package ?? "—";
    public string Lifecycle => Labels.Humanize(chip.Lifecycle);
    public string Added => chip.AddedAt.ToLocalTime().ToString("d MMMM yyyy, HH:mm");

    public IReadOnlyList<SpecRow> Specs { get; } = chip.Specs is { ValueKind: System.Text.Json.JsonValueKind.Object } specs
        ? specs.EnumerateObject().Select(p => new SpecRow(p.Name, p.Value.ToString())).ToList()
        : [];

    public bool HasSpecs => Specs.Count > 0;

    public IReadOnlyList<DocumentRow> Documents { get; } =
        chip.Documents.Select(d => new DocumentRow(d, openDocument)).ToList();

    public bool HasDocuments => Documents.Count > 0;
    public string DocumentsHeading => $"DOCUMENTS ({Documents.Count})";
}

public sealed record SpecRow(string Name, string Value);

public sealed class DocumentRow(ChipDocumentItem document, Func<ChipDocumentItem, Task> open)
{
    public string Title => document.Title;

    public string Summary => string.Join(" · ", new[]
    {
        Labels.Humanize(document.Type), document.Revision, document.DocNumber,
    }.Where(s => !string.IsNullOrWhiteSpace(s)));

    public string FileName => document.FileName;

    public string FileMeta => $"{document.PageCount} pages · {Labels.FileSize(document.SizeBytes)}";

    public IAsyncRelayCommand OpenCommand { get; } = new AsyncRelayCommand(() => open(document));
}

/// <summary>A value with a friendly label, for combo boxes.</summary>
public sealed record Choice(string Value, string Label);

/// <summary>A detected part number the user can click to use.</summary>
public sealed record PartNumberSuggestion(string Value, IRelayCommand UseCommand);
