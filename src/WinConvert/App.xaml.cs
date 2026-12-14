using Microsoft.UI.Xaml;

namespace WinConvert;

public partial class App : Application
{
    private static MainWindow? _window;
    private static readonly List<string> Pending = [];

    public App() => InitializeComponent();

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        _window = new MainWindow();
        _window.Activate();
        List<string> early;
        lock (Pending) { early = [.. Pending]; Pending.Clear(); }
        await _window.AddFromCommandLineAsync(CommandLine.Existing(Environment.GetCommandLineArgs().Skip(1)).Concat(early).ToList());
    }

    public static void ForwardActivation(IReadOnlyList<string> paths)
    {
        var window = _window;
        if (window is null)
        {
            lock (Pending) Pending.AddRange(paths);
            return;
        }
        window.DispatcherQueue.TryEnqueue(async () =>
        {
            window.BringToFront();
            await window.AddFromCommandLineAsync(paths);
        });
    }
}
