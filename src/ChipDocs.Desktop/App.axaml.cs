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
            var http = new HttpClient { BaseAddress = new Uri(apiUrl.TrimEnd('/') + "/") };
            var viewModel = new MainWindowViewModel(new ChipDocsApiClient(http));

            desktop.MainWindow = new MainWindow { DataContext = viewModel };
            viewModel.LoadCommand.Execute(null);
        }

        base.OnFrameworkInitializationCompleted();
    }
}
