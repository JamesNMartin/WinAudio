using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.Windows.Storage.Pickers;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics;
using WinAudio.Core;
using WinAudio.ViewModels;

namespace WinAudio;

public sealed partial class MainWindow : Window
{
    public MainViewModel ViewModel { get; } = new();

    public MainWindow()
    {
        InitializeComponent();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "WinAudio.ico"));

        var scale = GetDpiForWindow(Microsoft.UI.Win32Interop.GetWindowFromWindowId(AppWindow.Id)) / 96.0;
        var size = new SizeInt32((int)(1180 * scale), (int)(800 * scale));
        var work = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
        size.Width = Math.Min(size.Width, work.Width);
        size.Height = Math.Min(size.Height, work.Height);
        AppWindow.MoveAndResize(new RectInt32(
            work.X + (work.Width - size.Width) / 2, work.Y + (work.Height - size.Height) / 2, size.Width, size.Height));
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = (int)(860 * scale);
            presenter.PreferredMinimumHeight = (int)(560 * scale);
        }

        ViewModel.PickFolder = PickFolderAsync;
        ApplyTheme();
        ApplyBackdrop();
        // Also fires when Windows switches between light and dark while "Use system setting" is chosen.
        if (Content is FrameworkElement root) root.ActualThemeChanged += (_, _) => UpdateCaptionButtons();
        ViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.ThemeIndex)) ApplyTheme();
            else if (e.PropertyName == nameof(MainViewModel.BackdropIndex)) ApplyBackdrop();
        };
        Closed += (_, _) =>
        {
            ViewModel.Cancel();
            AudioConverter.KillAll();
            ViewModel.SaveSettings();
        };
    }

    // ---------------- Appearance ----------------

    private void ApplyTheme()
    {
        var theme = ViewModel.ThemeIndex switch
        {
            1 => ElementTheme.Light,
            2 => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };
        if (Content is FrameworkElement root) root.RequestedTheme = theme;
        UpdateCaptionButtons();
    }

    /// <summary>
    /// Colors the minimize/maximize/close buttons to match the app's actual theme. Windows draws them
    /// for its own theme otherwise, which is wrong when the app is set to the opposite one.
    /// </summary>
    private void UpdateCaptionButtons()
    {
        if (Content is not FrameworkElement root) return;
        var dark = root.ActualTheme == ElementTheme.Dark;
        Windows.UI.Color Ink(byte alpha) => dark
            ? Windows.UI.Color.FromArgb(alpha, 255, 255, 255)
            : Windows.UI.Color.FromArgb(alpha, 0, 0, 0);

        var bar = AppWindow.TitleBar;
        bar.ButtonBackgroundColor = Microsoft.UI.Colors.Transparent;
        bar.ButtonInactiveBackgroundColor = Microsoft.UI.Colors.Transparent;
        bar.ButtonForegroundColor = Ink(0xE4);
        bar.ButtonInactiveForegroundColor = Ink(0x72);
        bar.ButtonHoverForegroundColor = Ink(0xFF);
        bar.ButtonHoverBackgroundColor = Ink(0x14);
        bar.ButtonPressedForegroundColor = Ink(0xB0);
        bar.ButtonPressedBackgroundColor = Ink(0x0F);
    }

    private void ApplyBackdrop()
    {
        SystemBackdrop = ViewModel.BackdropIndex switch
        {
            1 => new MicaBackdrop { Kind = MicaKind.Base },
            2 => new MicaBackdrop { Kind = MicaKind.BaseAlt },
            3 => null,
            _ => new DesktopAcrylicBackdrop(),
        };
    }

    private void OpenSettings_Click(object sender, RoutedEventArgs e) => SettingsView.IsPaneOpen = true;

    private void CloseSettings_Click(object sender, RoutedEventArgs e) => SettingsView.IsPaneOpen = false;

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    // ---------------- Adding files ----------------

    private async void AddFiles_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new FileOpenPicker(AppWindow.Id)
            {
                SuggestedStartLocation = PickerLocationId.MusicLibrary,
                ViewMode = PickerViewMode.List,
                CommitButtonText = "Add",
            };
            foreach (var ext in SupportedInputs.AudioExtensions.Concat(SupportedInputs.VideoExtensions))
                picker.FileTypeFilter.Add(ext);
            var files = await picker.PickMultipleFilesAsync();
            if (files is { Count: > 0 })
                await ViewModel.AddPathsAsync(files.Select(f => f.Path));
        }
        catch (Exception ex)
        {
            ViewModel.StatusMessage = $"Couldn't open the file picker: {ex.Message}";
        }
    }

    private async void AddFolder_Click(object sender, RoutedEventArgs e)
    {
        var folder = await PickFolderAsync();
        if (folder is not null)
            await ViewModel.AddPathsAsync(new[] { folder });
    }

    private async Task<string?> PickFolderAsync()
    {
        try
        {
            var picker = new FolderPicker(AppWindow.Id)
            {
                SuggestedStartLocation = PickerLocationId.MusicLibrary,
                CommitButtonText = "Select folder",
            };
            var result = await picker.PickSingleFolderAsync();
            return result?.Path;
        }
        catch (Exception ex)
        {
            ViewModel.StatusMessage = $"Couldn't open the folder picker: {ex.Message}";
            return null;
        }
    }

    private void Queue_DragOver(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            e.AcceptedOperation = DataPackageOperation.None;
            return;
        }
        e.AcceptedOperation = DataPackageOperation.Copy;
        e.DragUIOverride.Caption = "Add to WinAudio";
        e.DragUIOverride.IsGlyphVisible = true;
        DropOverlay.Visibility = Visibility.Visible;
    }

    private void Queue_DragLeave(object sender, DragEventArgs e) => DropOverlay.Visibility = Visibility.Collapsed;

    private async void Queue_Drop(object sender, DragEventArgs e)
    {
        DropOverlay.Visibility = Visibility.Collapsed;
        if (!e.DataView.Contains(StandardDataFormats.StorageItems)) return;
        var deferral = e.GetDeferral();
        try
        {
            var items = await e.DataView.GetStorageItemsAsync();
            deferral.Complete();
            await ViewModel.AddPathsAsync(items.Select(i => i.Path).Where(p => !string.IsNullOrEmpty(p)));
        }
        catch (Exception ex)
        {
            deferral.Complete();
            ViewModel.StatusMessage = $"Couldn't add the dropped items: {ex.Message}";
        }
    }

    // ---------------- Queue items ----------------

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is ConversionItem item)
            ViewModel.Remove(item);
    }

    private void ShowInFolder_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is ConversionItem { OutputPath: { } path } && File.Exists(path))
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
    }

    // ---------------- Settings panel ----------------

    private async void BrowseOutput_Click(object sender, RoutedEventArgs e)
    {
        var folder = await PickFolderAsync();
        if (folder is not null) ViewModel.OutputFolder = folder;
    }

    private async void Convert_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await ViewModel.ConvertAsync();
        }
        catch (Exception ex)
        {
            ViewModel.StatusMessage = $"Something went wrong: {ex.Message}";
        }
    }
}
