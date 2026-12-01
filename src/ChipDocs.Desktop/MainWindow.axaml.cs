using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using ChipDocs.Desktop.ViewModels;

namespace ChipDocs.Desktop;

public partial class MainWindow : Window
{
    private static readonly FilePickerFileType PdfFiles = new("PDF documents")
    {
        Patterns = ["*.pdf"],
        MimeTypes = ["application/pdf"],
    };

    public MainWindow()
    {
        InitializeComponent();
        AddHandler(DragDrop.DragEnterEvent, OnDragOver);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DragLeaveEvent, OnDragLeave);
        AddHandler(DragDrop.DropEvent, OnDrop);
    }

    private MainWindowViewModel? ViewModel => DataContext as MainWindowViewModel;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (ViewModel is { } vm)
        {
            vm.PickPdf = PickPdfAsync;
            vm.ShowAddChip = ShowAddChipAsync;
            vm.OpenFile = OpenFileAsync;
        }
    }

    private async Task<PickedFile?> PickPdfAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import a datasheet PDF",
            AllowMultiple = false,
            FileTypeFilter = [PdfFiles],
        });
        return files.Count == 0 ? null : ToPickedFile(files[0]);
    }

    private Task<bool> ShowAddChipAsync(AddChipViewModel dialog) =>
        new AddChipWindow { DataContext = dialog }.ShowDialog<bool>(this);

    private async Task OpenFileAsync(string path)
    {
        if (!await Launcher.LaunchFileInfoAsync(new FileInfo(path)))
        {
            throw new InvalidOperationException($"No app is set up to open PDF files. The file is at {path}");
        }
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        var hasPdf = FirstPdf(e) is not null;
        e.DragEffects = hasPdf ? DragDropEffects.Copy : DragDropEffects.None;
        if (ViewModel is { } vm)
        {
            vm.IsDropTargetActive = hasPdf;
        }

        e.Handled = true;
    }

    private void OnDragLeave(object? sender, DragEventArgs e)
    {
        if (ViewModel is { } vm)
        {
            vm.IsDropTargetActive = false;
        }
    }

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        if (ViewModel is not { } vm)
        {
            return;
        }

        vm.IsDropTargetActive = false;
        if (FirstPdf(e) is { } file)
        {
            e.Handled = true;
            await vm.ImportFileAsync(ToPickedFile(file));
        }
    }

    private static IStorageFile? FirstPdf(DragEventArgs e) =>
        e.DataTransfer.TryGetFiles()?
            .OfType<IStorageFile>()
            .FirstOrDefault(f => f.Name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase));

    private static PickedFile ToPickedFile(IStorageFile file) => new(file.Name, () => file.OpenReadAsync());
}
