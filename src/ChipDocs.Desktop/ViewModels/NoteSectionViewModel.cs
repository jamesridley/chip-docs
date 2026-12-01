using ChipDocs.Contracts.Notes;
using ChipDocs.Desktop.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ChipDocs.Desktop.ViewModels;

/// <summary>One section of a chip note. Shown rendered; Edit switches to a Markdown editor with preview.</summary>
public sealed partial class NoteSectionViewModel : ObservableObject
{
    public NoteSectionViewModel(NoteTabViewModel owner, ChipNoteSectionItem item)
    {
        Owner = owner;
        Key = item.Key;
        Heading = item.Heading;
        Guidance = item.Guidance;
        InTemplate = item.InTemplate;
        Body = item.BodyMarkdown;
        Draft = item.BodyMarkdown;
        Apply(item);
    }

    public NoteTabViewModel Owner { get; }
    public string Key { get; }
    public string Heading { get; }
    public string? Guidance { get; }
    public bool InTemplate { get; }

    public string Placeholder => string.IsNullOrWhiteSpace(Guidance)
        ? "Nothing here yet. Click to write."
        : $"{Guidance}  Click to write.";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty), nameof(IsDirty))]
    public partial string Body { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDirty))]
    public partial string Draft { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDirty), nameof(IsViewing))]
    public partial bool IsEditing { get; set; }

    [ObservableProperty]
    public partial bool ShowPreview { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool IsSaving { get; set; }

    [ObservableProperty]
    public partial uint? Version { get; set; }

    [ObservableProperty]
    public partial string? MetaText { get; set; }

    [ObservableProperty]
    public partial string? Error { get; set; }

    /// <summary>What someone else saved while this section was being edited.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasConflict))]
    public partial ChipNoteSectionItem? Conflict { get; set; }

    public bool HasConflict => Conflict is not null;
    public bool IsEmpty => string.IsNullOrWhiteSpace(Body);
    public bool IsViewing => !IsEditing;
    public bool IsDirty => IsEditing && Draft != Body;

    [RelayCommand]
    private void Edit()
    {
        Draft = Body;
        ShowPreview = false;
        Error = null;
        IsEditing = true;
    }

    [RelayCommand]
    private void Cancel()
    {
        IsEditing = false;
        Conflict = null;
        Error = null;
        Draft = Body;
    }

    [RelayCommand]
    private void ShowWrite() => ShowPreview = false;

    [RelayCommand]
    private void ShowRendered() => ShowPreview = true;

    [RelayCommand(CanExecute = nameof(CanSave))]
    public async Task SaveAsync()
    {
        IsSaving = true;
        Error = null;
        try
        {
            var (saved, section) = await Owner.Api.SaveNoteSectionAsync(
                Owner.ChipId, Key, new SaveNoteSectionRequest(Draft, Version));
            if (!saved)
            {
                Conflict = section;
                Error = $"{section.UpdatedBy ?? "Someone else"} saved this section while you were editing it. " +
                        "Keep yours to replace their text, or use theirs to drop your edit.";
                return;
            }

            Conflict = null;
            Body = section.BodyMarkdown;
            Draft = section.BodyMarkdown;
            Apply(section);
            IsEditing = false;
            await Owner.OnSectionSavedAsync();
        }
        catch (Exception ex) when (ex is ApiException or HttpRequestException)
        {
            Error = $"Couldn't save: {ex.Message}";
        }
        finally
        {
            IsSaving = false;
        }
    }

    private bool CanSave() => !IsSaving;

    /// <summary>Overwrite the other person's text with this edit.</summary>
    [RelayCommand]
    private Task KeepMineAsync()
    {
        if (Conflict is not { } theirs)
            return Task.CompletedTask;
        Version = theirs.Version;
        return SaveAsync();
    }

    /// <summary>Drop this edit and show what the other person saved.</summary>
    [RelayCommand]
    private void UseTheirs()
    {
        if (Conflict is not { } theirs)
            return;
        Body = theirs.BodyMarkdown;
        Draft = theirs.BodyMarkdown;
        Apply(theirs);
        Conflict = null;
        Error = null;
        IsEditing = false;
    }

    private void Apply(ChipNoteSectionItem item)
    {
        Version = item.Version;
        MetaText = item.UpdatedAt is { } at
            ? $"{SourceLabel(item.Source)}{(item.UpdatedBy is { } by ? $" by {by}" : "")} · {at.ToLocalTime():d MMM yyyy, HH:mm}"
            : null;
    }

    private static string SourceLabel(string source) => source switch
    {
        "Ai" => "Written by AI",
        "AiEdited" => "AI text, edited",
        _ => "Edited",
    };
}
