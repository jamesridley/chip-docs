using ChipDocs.Contracts.Notes;
using ChipDocs.Desktop.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ChipDocs.Desktop.ViewModels;

/// <summary>
/// One section of a chip note. Shown rendered; Edit switches to a Markdown editor with preview.
/// An AI draft appears beside the text for review: accept it, edit it, or discard it.
/// </summary>
public sealed partial class NoteSectionViewModel : ObservableObject
{
    /// <summary>True while the editor holds an AI draft, so saving it counts as reviewing the draft.</summary>
    private bool _editingDraft;

    public NoteSectionViewModel(NoteTabViewModel owner, ChipNoteSectionItem item)
    {
        Owner = owner;
        Key = item.Key;
        Heading = item.Heading;
        Guidance = item.Guidance;
        InTemplate = item.InTemplate;
        Body = item.BodyMarkdown;
        Draft = item.BodyMarkdown;
        AiDraft = item.Draft;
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
    [NotifyPropertyChangedFor(nameof(IsEmpty), nameof(IsDirty), nameof(ShowPlaceholder), nameof(AiDraftLabel))]
    public partial string Body { get; set; }

    /// <summary>The text in the editor.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDirty))]
    public partial string Draft { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDirty), nameof(IsViewing), nameof(ShowAiDraft), nameof(CanRequestDraft))]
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

    /// <summary>The AI draft waiting for review, if any.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAiDraft), nameof(ShowAiDraft), nameof(IsAiDraftPending), nameof(IsAiDraftReady),
        nameof(IsAiDraftFailed), nameof(AiDraftLabel), nameof(AiDraftInfo), nameof(AiDraftMarkdown), nameof(ShowPlaceholder),
        nameof(CanRequestDraft))]
    public partial NoteDraftItem? AiDraft { get; set; }

    public bool HasConflict => Conflict is not null;
    public bool IsEmpty => string.IsNullOrWhiteSpace(Body);
    public bool IsViewing => !IsEditing;
    public bool IsDirty => IsEditing && Draft != Body;

    public bool HasAiDraft => AiDraft is not null;
    public bool ShowAiDraft => HasAiDraft && !IsEditing;
    public bool IsAiDraftPending => AiDraft?.IsPending == true;
    public bool IsAiDraftReady => AiDraft?.Status == DraftStatuses.Ready;
    public bool IsAiDraftFailed => AiDraft?.Status == DraftStatuses.Failed;
    public bool ShowPlaceholder => IsEmpty && !HasAiDraft;
    public bool CanRequestDraft => IsViewing && !IsAiDraftPending;
    public string? AiDraftMarkdown => AiDraft?.Markdown;

    public string AiDraftLabel => IsEmpty ? "AI DRAFT" : "SUGGESTED REPLACEMENT";

    public string AiDraftInfo => AiDraft switch
    {
        null => "",
        { IsPending: true } => "Claude is drafting this section from the chip's documents…",
        { Status: DraftStatuses.Failed } d => $"Couldn't draft this section. {d.Error}",
        var d => $"Written by {d.Model} from {d.Sources}. It isn't part of the note until you accept it. " +
                 "Check it against the cited pages first.",
    };

    [RelayCommand]
    private void Edit()
    {
        _editingDraft = false;
        Draft = Body;
        ShowPreview = false;
        Error = null;
        IsEditing = true;
    }

    [RelayCommand]
    private void Cancel()
    {
        IsEditing = false;
        _editingDraft = false;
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
                Owner.ChipId, Key, new SaveNoteSectionRequest(Draft, Version, FromDraft: _editingDraft));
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
            if (_editingDraft)
            {
                AiDraft = null; // Saving the edited draft reviewed it.
                _editingDraft = false;
            }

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
        _editingDraft = false;
    }

    // ---- AI drafts ----

    /// <summary>Asks Claude to draft (or redraft) this section from the chip's documents.</summary>
    [RelayCommand]
    private async Task RequestDraftAsync()
    {
        Error = null;
        try
        {
            AiDraft = await Owner.Api.DraftSectionAsync(Owner.ChipId, Key);
            Owner.WatchDrafts();
        }
        catch (Exception ex) when (ex is ApiException or HttpRequestException)
        {
            Owner.Report($"Couldn't draft {Heading}: {ex.Message}");
        }
    }

    /// <summary>Makes the draft this section's text, marked as AI-written and reviewed.</summary>
    [RelayCommand]
    private async Task AcceptDraftAsync()
    {
        Error = null;
        try
        {
            var (saved, section) = await Owner.Api.AcceptDraftAsync(Owner.ChipId, Key, Version);
            Body = section.BodyMarkdown;
            Draft = section.BodyMarkdown;
            Apply(section);
            if (!saved)
            {
                AiDraft = section.Draft;
                Owner.Report($"{Heading} changed since you looked at the draft. Compare them again before accepting.");
                return;
            }

            AiDraft = null;
            Owner.Report($"Accepted the AI draft of {Heading}.");
            await Owner.OnSectionSavedAsync();
        }
        catch (Exception ex) when (ex is ApiException or HttpRequestException)
        {
            Owner.Report($"Couldn't accept the draft: {ex.Message}");
        }
    }

    /// <summary>Opens the draft in the editor; saving it counts as reviewing it.</summary>
    [RelayCommand]
    private void EditDraft()
    {
        if (AiDraft?.Markdown is not { } markdown)
            return;
        _editingDraft = true;
        Draft = markdown;
        ShowPreview = false;
        Error = null;
        IsEditing = true;
    }

    [RelayCommand]
    private async Task DiscardDraftAsync()
    {
        try
        {
            await Owner.Api.DiscardDraftAsync(Owner.ChipId, Key);
            AiDraft = null;
        }
        catch (Exception ex) when (ex is ApiException or HttpRequestException)
        {
            Owner.Report($"Couldn't discard the draft: {ex.Message}");
        }
    }

    /// <summary>Updates the draft from a refresh; reports when one finishes.</summary>
    internal void UpdateDraft(NoteDraftItem? draft)
    {
        var wasPending = IsAiDraftPending;
        AiDraft = draft;
        if (wasPending && draft is { Status: DraftStatuses.Ready })
            Owner.Report($"The AI draft of {Heading} is ready to review.");
        else if (wasPending && draft is { Status: DraftStatuses.Failed })
            Owner.Report($"Couldn't draft {Heading}: {draft.Error}");
    }

    private void Apply(ChipNoteSectionItem item)
    {
        Version = item.Version;
        if (item.UpdatedAt is not { } at)
        {
            MetaText = null;
            return;
        }

        var when = at.ToLocalTime().ToString("d MMM yyyy, HH:mm");
        var by = item.UpdatedBy is { } who ? $" by {who}" : "";
        MetaText = item.Source switch
        {
            "Ai" => $"Written by AI ({item.Model}), reviewed{by} · {when}",
            "AiEdited" => $"AI draft ({item.Model}), edited and reviewed{by} · {when}",
            _ => $"Edited{by} · {when}",
        };
    }
}
