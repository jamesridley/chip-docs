using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using ChipDocs.Desktop.Services;
using ChipDocs.Desktop.ViewModels;

namespace ChipDocs.Desktop;

public partial class App : Application
{
    /// <summary>Override with the CHIPDOCS_API_URL environment variable to point at the team server.</summary>
    private const string DefaultApiUrl = "http://localhost:5092/";

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var apiUrl = Environment.GetEnvironmentVariable("CHIPDOCS_API_URL") ?? DefaultApiUrl;
            var http = new HttpClient
            {
                BaseAddress = new Uri(apiUrl.TrimEnd('/') + "/"),
                // Large reference manuals take a while to upload and read.
                Timeout = TimeSpan.FromMinutes(10),
            };
            var viewModel = new MainWindowViewModel(new ChipDocsApiClient(http));

            var window = new MainWindow { DataContext = viewModel };
            desktop.MainWindow = window;
            viewModel.RefreshCommand.Execute(null);

            // "ChipDocs.Desktop.exe datasheet.pdf" (or Open with) goes straight to the Add chip dialog.
            if (desktop.Args?.FirstOrDefault(a => a.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) && File.Exists(a))
                is { } pdfPath)
            {
                window.Opened += async (_, _) => await viewModel.ImportFileAsync(new PickedFile(
                    Path.GetFileName(pdfPath), () => Task.FromResult<Stream>(File.OpenRead(pdfPath))));
            }
        }

        base.OnFrameworkInitializationCompleted();
    }
}
