using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace ChipDocs.Desktop;

/// <summary>A small yes/no dialog, e.g. "Close without saving?".</summary>
public sealed class ConfirmWindow : Window
{
    private ConfirmWindow(string title, string message, string confirmText)
    {
        Title = title;
        Width = 440;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var confirm = new Button { Content = confirmText, IsDefault = true, Classes = { "primary" } };
        var cancel = new Button { Content = "Cancel", IsCancel = true };
        confirm.Click += (_, _) => Close(true);
        cancel.Click += (_, _) => Close(false);

        Content = new StackPanel
        {
            Margin = new Thickness(24, 20),
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = title, Classes = { "h2" } },
                new TextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8,
                    Margin = new Thickness(0, 8, 0, 0),
                    Children = { cancel, confirm },
                },
            },
        };
    }

    public static Task<bool> ShowAsync(Window owner, string title, string message, string confirmText) =>
        new ConfirmWindow(title, message, confirmText).ShowDialog<bool>(owner);
}
