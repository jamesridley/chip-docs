using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace ChipDocs.Desktop.Views;

public partial class NoteTabView : UserControl
{
    public NoteTabView()
    {
        InitializeComponent();
    }

    /// <summary>Puts the cursor in the editor when a section switches to editing.</summary>
    private void OnEditorPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == IsVisibleProperty && e.NewValue is true && sender is TextBox editor)
        {
            Dispatcher.UIThread.Post(() =>
            {
                editor.Focus();
                editor.CaretIndex = editor.Text?.Length ?? 0;
            });
        }
    }
}
