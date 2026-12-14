using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;

namespace WinConvert;

public static partial class Program
{
    private const string InstanceKey = "WinConvert.Main";

    [STAThread]
    private static int Main(string[] args)
    {
        WinRT.ComWrappersSupport.InitializeComWrappers();
        if (RedirectToRunningInstance()) return 0;

        Application.Start(p =>
        {
            var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
            SynchronizationContext.SetSynchronizationContext(context);
            _ = new App();
        });
        return 0;
    }

    private static bool RedirectToRunningInstance()
    {
        AppInstance keyInstance;
        AppActivationArguments activation;
        try
        {
            activation = AppInstance.GetCurrent().GetActivatedEventArgs();
            keyInstance = AppInstance.FindOrRegisterForKey(InstanceKey);
        }
        catch (COMException)
        {
            return false;
        }

        if (keyInstance.IsCurrent)
        {
            keyInstance.Activated += OnActivated;
            return false;
        }

        var done = CreateEventW(IntPtr.Zero, true, false, null);
        Task.Run(() =>
        {
            try { keyInstance.RedirectActivationToAsync(activation).AsTask().Wait(); }
            catch (Exception) { }
            SetEvent(done);
        });
        _ = CoWaitForMultipleObjects(0, 0xFFFFFFFF, 1, [done], out _);
        CloseHandle(done);

        try
        {
            using var target = Process.GetProcessById((int)keyInstance.ProcessId);
            if (target.MainWindowHandle != IntPtr.Zero) SetForegroundWindow(target.MainWindowHandle);
        }
        catch (ArgumentException) { }
        return true;
    }

    private static void OnActivated(object? sender, AppActivationArguments e)
    {
        var commandLine = e.Kind == ExtendedActivationKind.Launch && e.Data is Windows.ApplicationModel.Activation.ILaunchActivatedEventArgs launch
            ? launch.Arguments
            : "";
        App.ForwardActivation(CommandLine.Paths(commandLine));
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateEventW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr CreateEventW(IntPtr attributes, [MarshalAs(UnmanagedType.Bool)] bool manualReset, [MarshalAs(UnmanagedType.Bool)] bool initialState, string? name);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetEvent(IntPtr handle);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(IntPtr handle);

    [LibraryImport("ole32.dll")]
    private static partial uint CoWaitForMultipleObjects(uint flags, uint timeout, uint count, [In] IntPtr[] handles, out uint index);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(IntPtr hwnd);
}

public static partial class CommandLine
{
    public static IReadOnlyList<string> Paths(string commandLine)
    {
        if (string.IsNullOrWhiteSpace(commandLine)) return [];
        var argv = CommandLineToArgvW(commandLine, out var count);
        if (argv == IntPtr.Zero) return [];
        try
        {
            var args = new List<string>();
            for (var i = 0; i < count; i++)
                args.Add(Marshal.PtrToStringUni(Marshal.ReadIntPtr(argv, i * IntPtr.Size)) ?? "");
            if (args.Count > 0 && args[0].EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                && string.Equals(Path.GetFileName(args[0]), Path.GetFileName(Environment.ProcessPath), StringComparison.OrdinalIgnoreCase))
                args.RemoveAt(0);
            return Existing(args);
        }
        finally
        {
            LocalFree(argv);
        }
    }

    public static IReadOnlyList<string> Existing(IEnumerable<string> args) =>
        args.Where(p => !string.IsNullOrWhiteSpace(p) && (File.Exists(p) || Directory.Exists(p))).ToList();

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr CommandLineToArgvW(string commandLine, out int count);

    [LibraryImport("kernel32.dll")]
    private static partial IntPtr LocalFree(IntPtr handle);
}
