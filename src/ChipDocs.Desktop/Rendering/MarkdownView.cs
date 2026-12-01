using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using ChipDocs.Contracts.Notes;

namespace ChipDocs.Desktop.Rendering;

/// <summary>
/// Shows rendered Markdown. Clicking a link runs <see cref="LinkCommand"/> with the
/// <see cref="WikiLink"/> for [[links]] or the URL string for ordinary links.
/// </summary>
public sealed class MarkdownView : ContentControl
{
    public static readonly StyledProperty<string?> MarkdownProperty =
        AvaloniaProperty.Register<MarkdownView, string?>(nameof(Markdown));

    public static readonly StyledProperty<ICommand?> LinkCommandProperty =
        AvaloniaProperty.Register<MarkdownView, ICommand?>(nameof(LinkCommand));

    /// <summary>Known link targets; links missing from it (or resolved to nothing) are shown as missing.</summary>
    public static readonly StyledProperty<IReadOnlyDictionary<string, LinkTarget>?> ResolvedLinksProperty =
        AvaloniaProperty.Register<MarkdownView, IReadOnlyDictionary<string, LinkTarget>?>(nameof(ResolvedLinks));

    public string? Markdown
    {
        get => GetValue(MarkdownProperty);
        set => SetValue(MarkdownProperty, value);
    }

    public ICommand? LinkCommand
    {
        get => GetValue(LinkCommandProperty);
        set => SetValue(LinkCommandProperty, value);
    }

    public IReadOnlyDictionary<string, LinkTarget>? ResolvedLinks
    {
        get => GetValue(ResolvedLinksProperty);
        set => SetValue(ResolvedLinksProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == MarkdownProperty || change.Property == ResolvedLinksProperty)
        {
            Content = MarkdownRenderer.Render(Markdown, new MarkdownLinkHandlers(
                link => Run(link),
                url => Run(url),
                IsResolved));
        }
    }

    private bool IsResolved(WikiLink link)
    {
        // While editing, links typed since the last save aren't known yet; don't flag them as missing.
        if (ResolvedLinks is not { } known || !known.TryGetValue(link.Target, out var target))
            return true;
        return target.Kind != LinkKinds.Missing;
    }

    private void Run(object parameter)
    {
        if (LinkCommand?.CanExecute(parameter) == true)
        {
            LinkCommand.Execute(parameter);
        }
    }
}
