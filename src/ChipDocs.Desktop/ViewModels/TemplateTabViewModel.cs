using System.Collections.ObjectModel;
using ChipDocs.Contracts.Notes;
using ChipDocs.Desktop.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ChipDocs.Desktop.ViewModels;

/// <summary>Edits a note template as Markdown, with a live list of the sections it defines.</summary>
public sealed partial class TemplateTabViewModel : TabViewModel
{
    public const string NewTemplateMarkdown = """
        # New template

        ## Overview {#overview}
        What the part is and what we use it for, in two or three sentences.

        ## Gotchas {#gotchas}
        Anything surprising or easy to get wrong. Link the source page, e.g. [[RM0090#p812]].
        """;

    private readonly Guid _newKey = Guid.NewGuid();
    private string _savedMarkdown = "";
    private bool _savedIsDefault;

    public TemplateTabViewModel(IWorkspace workspace, Guid? templateId, string name) : base(workspace)
    {
        TemplateId = templateId;
        Title = name;
        ToolTip = "Note template";
        if (templateId is null)
        {
            Markdown = NewTemplateMarkdown;
        }
    }

    public override string Key => TemplateId is { } id ? $"template:{id}" : $"template:new:{_newKey}";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanDelete))]
    public partial Guid? TemplateId { get; set; }

    [ObservableProperty]
    public partial string Markdown { get; set; } = "";

    [ObservableProperty]
    public partial bool IsDefault { get; set; }

    [ObservableProperty]
    public partial uint? Version { get; set; }

    [ObservableProperty]
    public partial string? ParseErrors { get; set; }

    [ObservableProperty]
    public partial string? Error { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveTemplateCommand))]
    public partial bool IsSaving { get; set; }

    public ObservableCollection<NoteTemplateSectionItem> PreviewSections { get; } = [];
    public string SectionsHeading => $"SECTIONS ({PreviewSections.Count})";

    /// <summary>The default can't be deleted; make another template the default first.</summary>
    public bool CanDelete => TemplateId is not null && !_savedIsDefault;

    public override bool IsDirty => Markdown != _savedMarkdown || IsDefault != _savedIsDefault;

    public override async Task LoadAsync()
    {
        if (TemplateId is not { } id)
        {
            return;
        }

        try
        {
            Apply(await Workspace.Api.GetNoteTemplateAsync(id));
        }
        catch (Exception ex) when (ex is ApiException or HttpRequestException)
        {
            Error = $"Couldn't load the template: {ex.Message}";
        }
    }

    public override Task SaveAsync() => IsDirty || TemplateId is null ? SaveTemplateAsync() : Task.CompletedTask;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveTemplateAsync()
    {
        IsSaving = true;
        Error = null;
        try
        {
            var saved = await Workspace.Api.SaveNoteTemplateAsync(
                TemplateId, new SaveNoteTemplateRequest(Markdown, IsDefault, Version));
            Apply(saved);
            await Workspace.ReloadTemplatesAsync();
            Workspace.SetStatus($"Saved the {saved.Name} template.");
        }
        catch (Exception ex) when (ex is ApiException or HttpRequestException)
        {
            Error = ex.Message;
        }
        finally
        {
            IsSaving = false;
        }
    }

    private bool CanSave() => !IsSaving;

    [RelayCommand]
    private async Task DeleteAsync()
    {
        if (TemplateId is not { } id || !await Workspace.ConfirmAsync(
                "Delete template?",
                $"Delete the {Title} template? Chips that use it switch to the default template. Their notes are kept.",
                "Delete"))
        {
            return;
        }

        try
        {
            await Workspace.Api.DeleteNoteTemplateAsync(id);
            await Workspace.ReloadTemplatesAsync();
            Workspace.SetStatus($"Deleted the {Title} template.");
            await Workspace.CloseTabAsync(this, force: true);
        }
        catch (Exception ex) when (ex is ApiException or HttpRequestException)
        {
            Error = ex.Message;
        }
    }

    partial void OnMarkdownChanged(string value)
    {
        var parsed = NoteTemplateMarkdown.Parse(value, out var errors);
        ParseErrors = errors.Count == 0 ? null : string.Join("\n", errors);
        PreviewSections.Clear();
        foreach (var section in parsed?.Sections ?? [])
        {
            PreviewSections.Add(section);
        }

        OnPropertyChanged(nameof(SectionsHeading));
        RaiseDirtyChanged();
    }

    partial void OnIsDefaultChanged(bool value) => RaiseDirtyChanged();

    private void Apply(NoteTemplateDetails template)
    {
        TemplateId = template.Id;
        _savedMarkdown = template.Markdown;
        _savedIsDefault = template.IsDefault;
        Version = template.Version;
        Title = template.Name;
        IsDefault = template.IsDefault;
        Markdown = template.Markdown;
        OnPropertyChanged(nameof(CanDelete));
        RaiseDirtyChanged();
    }
}
