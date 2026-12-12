using Microsoft.UI.Xaml;

namespace WinAudio;

public partial class App : Application
{
    private MainWindow? _window;

    public App() => InitializeComponent();

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        _window = new MainWindow();
        _window.Activate();

        // Files or folders passed on the command line (or dropped on WinAudio.exe) go straight into the queue.
        var paths = Environment.GetCommandLineArgs().Skip(1).Where(p => File.Exists(p) || Directory.Exists(p)).ToList();
        if (paths.Count > 0)
            await _window.ViewModel.AddPathsAsync(paths);
    }
}
