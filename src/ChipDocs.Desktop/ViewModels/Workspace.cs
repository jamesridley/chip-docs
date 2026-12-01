using System.Collections.ObjectModel;
using ChipDocs.Contracts;
using ChipDocs.Contracts.Chips;
using ChipDocs.Contracts.Notes;
using ChipDocs.Desktop.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ChipDocs.Desktop.ViewModels;

/// <summary>What tabs can ask of the window that hosts them.</summary>
public interface IWorkspace
{
    ChipDocsApiClient Api { get; }
    ObservableCollection<TemplateItem> Templates { get; }
    void SetStatus(string message);
    Task OpenChipAsync(Guid chipId, string partNumber, bool preview);
    Task OpenLinkAsync(WikiLink link, LinkTarget? known, Guid? fromChipId);
    Task OpenPageAsync(Guid revisionId, int page);
    Task OpenPdfAsync(Guid revisionId, string fileName);
    Task OpenUrlAsync(string url);
    Task<bool> ConfirmAsync(string title, string message, string confirmText);
    Task ReloadTemplatesAsync();
    Task CloseTabAsync(TabViewModel tab, bool force = false);
    void Activate(TabViewModel tab);
}

// ---- Left pane ----

/// <summary>A manufacturer folder in the chip tree.</summary>
public sealed partial class ManufacturerNode(string name) : ObservableObject
{
    public string Name { get; } = name;
    public ObservableCollection<ChipNode> Chips { get; } = [];
    public string CountText => Chips.Count.ToString();

    [ObservableProperty]
    public partial bool IsExpanded { get; set; } = true;
}

/// <summary>A chip in the tree; clicking it opens its note.</summary>
public sealed class ChipNode(ChipListItem chip)
{
    public ChipListItem Chip { get; } = chip;
    public Guid Id => Chip.Id;
    public string PartNumber => Chip.PartNumber;
    public string Family => Chip.Family;
    public string ToolTip => $"{Chip.PartNumber} · {Chip.Manufacturer} · {Chip.Family}";
}

/// <summary>A note template in the left pane.</summary>
public sealed class TemplateItem
{
    public TemplateItem(NoteTemplateListItem template, Func<TemplateItem, Task> open)
    {
        Template = template;
        OpenCommand = new AsyncRelayCommand(() => open(this));
    }

    public NoteTemplateListItem Template { get; }
    public Guid Id => Template.Id;
    public string Name => Template.Name;
    public bool IsDefault => Template.IsDefault;
    public string Label => IsDefault ? $"{Name} (default)" : Name;
    public string Usage => Template.ChipCount == 1 ? "1 chip" : $"{Template.ChipCount} chips";
    public IAsyncRelayCommand OpenCommand { get; }

    public override string ToString() => Label;
}

// ---- Tabs ----

/// <summary>An editor tab in the middle pane.</summary>
public abstract partial class TabViewModel : ObservableObject
{
    protected TabViewModel(IWorkspace workspace)
    {
        Workspace = workspace;
        ActivateCommand = new RelayCommand(() => Workspace.Activate(this));
        CloseCommand = new AsyncRelayCommand(() => Workspace.CloseTabAsync(this));
    }

    protected IWorkspace Workspace { get; }

    /// <summary>Identifies what the tab shows, so opening the same thing twice focuses the existing tab.</summary>
    public abstract string Key { get; }

    [ObservableProperty]
    public partial string Title { get; set; } = "";

    [ObservableProperty]
    public partial string? ToolTip { get; set; }

    [ObservableProperty]
    public partial bool IsActive { get; set; }

    /// <summary>Like VS Code: a single click opens a preview tab that the next click replaces, until you edit or pin it.</summary>
    [ObservableProperty]
    public partial bool IsPreview { get; set; }

    public virtual bool IsDirty => false;

    public IRelayCommand ActivateCommand { get; }
    public IAsyncRelayCommand CloseCommand { get; }

    public abstract Task LoadAsync();

    /// <summary>Saves pending edits (Ctrl+S).</summary>
    public virtual Task SaveAsync() => Task.CompletedTask;

    /// <summary>The tab was closed; stop any background work.</summary>
    public virtual void OnClosed()
    {
    }

    protected void RaiseDirtyChanged()
    {
        OnPropertyChanged(nameof(IsDirty));
        if (IsDirty)
        {
            IsPreview = false;
        }
    }
}
