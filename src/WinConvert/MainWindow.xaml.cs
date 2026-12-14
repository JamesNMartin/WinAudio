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
using WinConvert.Core;
using WinConvert.Core.Video;
using WinConvert.Services;
using WinConvert.ViewModels;

namespace WinConvert;

public sealed partial class MainWindow : Window
{
    public MainViewModel ViewModel { get; } = new();

    public MainWindow()
    {
        InitializeComponent();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "WinConvert.ico"));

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
        ViewModel.OpenFolder = OpenFolder;
        InitExplorerMenuSwitch();
        ModeBar.SelectedItem = ModeBar.Items[Math.Clamp(ViewModel.ModeIndex, 0, 1)];
        ViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.ModeIndex) && ModeBar.Items.IndexOf(ModeBar.SelectedItem) != ViewModel.ModeIndex)
                ModeBar.SelectedItem = ModeBar.Items[ViewModel.ModeIndex];
        };
        ApplyTheme();
        ApplyBackdrop();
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
        e.DragUIOverride.Caption = "Add to WinConvert";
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

    private async void BrowseOutput_Click(object sender, RoutedEventArgs e)
    {
        var folder = await PickFolderAsync();
        if (folder is not null) ViewModel.OutputFolder = folder;
    }

    public void BringToFront()
    {
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } p) p.Restore();
        Activate();
    }

    private static void OpenFolder(string folder, string? select)
    {
        try
        {
            var args = select is not null && File.Exists(select) ? $"/select,\"{select}\"" : $"\"{folder}\"";
            Process.Start(new ProcessStartInfo("explorer.exe", args) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }

    private void RemoveSelected_Invoked(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender, Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        foreach (var item in QueueList.SelectedItems.OfType<ConversionItem>().ToList())
            ViewModel.Remove(item);
    }

    public async Task AddFromCommandLineAsync(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0) return;
        if (ViewModel.IsBusy)
        {
            ViewModel.StatusMessage = "Wait for the current conversion to finish, then add more files.";
            return;
        }
        await ViewModel.AddPathsAsync(paths);
    }

    private void ModeBar_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        var index = sender.Items.IndexOf(sender.SelectedItem);
        if (index >= 0 && index != ViewModel.ModeIndex) ViewModel.ModeIndex = index;
    }

    private void SectionBar_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        var index = sender.Items.IndexOf(sender.SelectedItem);
        if (index >= 0) ViewModel.Video.SectionIndex = index;
    }

    private void PresetsMenu_Opening(object? sender, object e)
    {
        PresetsMenu.Items.Clear();
        if (ViewModel.IsVideoMode)
        {
            foreach (var group in ViewModel.Video.PresetGroups)
            {
                var sub = new MenuFlyoutSubItem { Text = group.Name };
                foreach (var preset in group.Presets)
                {
                    var item = new MenuFlyoutItem { Text = preset.Name };
                    ToolTipService.SetToolTip(item, preset.Description);
                    item.Click += (_, _) => ViewModel.ApplyVideoPreset(preset);
                    sub.Items.Add(item);
                }
                PresetsMenu.Items.Add(sub);
            }
            PresetsMenu.Items.Add(new MenuFlyoutSeparator());
        }
        var mine = ViewModel.SavedPresets.Where(p => p.IsVideo == ViewModel.IsVideoMode).ToList();
        foreach (var preset in mine)
        {
            var item = new MenuFlyoutItem { Text = preset.Name, Icon = new FontIcon { Glyph = "\uE8A5" } };
            ToolTipService.SetToolTip(item, Describe(preset));
            item.Click += (_, _) => ViewModel.ApplyPreset(preset);
            PresetsMenu.Items.Add(item);
        }
        if (mine.Count == 0)
            PresetsMenu.Items.Add(new MenuFlyoutItem { Text = "No saved presets of yours yet", IsEnabled = false });

        PresetsMenu.Items.Add(new MenuFlyoutSeparator());
        var save = new MenuFlyoutItem { Text = "Save current settings as a preset…", Icon = new FontIcon { Glyph = "\uE74E" } };
        save.Click += async (_, _) => await SavePresetAsync();
        PresetsMenu.Items.Add(save);

        if (ViewModel.SavedPresets.Count > 0)
        {
            var delete = new MenuFlyoutSubItem { Text = "Delete a preset", Icon = new FontIcon { Glyph = "\uE74D" } };
            foreach (var preset in ViewModel.SavedPresets)
            {
                var item = new MenuFlyoutItem { Text = preset.Name };
                item.Click += (_, _) => ViewModel.DeletePreset(preset);
                delete.Items.Add(item);
            }
            PresetsMenu.Items.Add(delete);
        }
    }

    private static string Describe(SavedPreset p)
    {
        if (p.Video is { } v)
        {
            var o = v.ToOptions();
            var size = o.MaxHeight > 0 ? $"up to {o.MaxHeight}p" : "same size";
            var rate = o.RateControl switch
            {
                RateControl.AverageBitrate => $"{o.BitrateKbps} kbps",
                RateControl.TargetSize => $"{o.TargetSizeMb:0.#} MB",
                _ => $"RF {o.Quality}",
            };
            return $"{o.Container.Name}, {VideoCatalog.CodecName(o.Codec)}, {rate}, {size}";
        }
        var f = FormatCatalog.Get(p.FormatId);
        var parts = new List<string> { $"{f.Name}, {f.GetPreset(p.Quality).Label}" };
        if (p.SampleRate > 0) parts.Add($"{p.SampleRate / 1000.0:0.###} kHz");
        if (p.Channels > 0) parts.Add(p.Channels == 1 ? "mono" : "stereo");
        if (p.Normalize) parts.Add("even out loudness");
        if (!string.IsNullOrWhiteSpace(p.NamePattern)) parts.Add($"names: {p.NamePattern}");
        return string.Join(" · ", parts);
    }

    private async Task SavePresetAsync()
    {
        var box = new TextBox { PlaceholderText = "For example: Phone (MP3 192k)", MaxLength = 60 };
        var note = new TextBlock
        {
            Text = "Saves the format, quality, sample rate, channels, loudness, tag and album art choices, and the file name pattern. " +
                   "Use it from the command line with: winconvert-cli convert … -p \"name\"",
            TextWrapping = TextWrapping.Wrap,
            Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
        };
        var dialog = new ContentDialog
        {
            XamlRoot = Content.XamlRoot,
            Title = "Save preset",
            Content = new StackPanel { Spacing = 12, Children = { box, note } },
            PrimaryButtonText = "Save",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            IsPrimaryButtonEnabled = false,
            RequestedTheme = (Content as FrameworkElement)?.ActualTheme ?? ElementTheme.Default,
        };
        box.TextChanged += (_, _) =>
        {
            var name = box.Text.Trim();
            dialog.IsPrimaryButtonEnabled = name.Length > 0;
            dialog.PrimaryButtonText = ViewModel.PresetExists(name) ? "Replace" : "Save";
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary && box.Text.Trim().Length > 0)
            ViewModel.SaveCurrentAsPreset(box.Text);
    }

    private bool _settingExplorerSwitch;

    private void InitExplorerMenuSwitch()
    {
        _settingExplorerSwitch = true;
        try
        {
            ExplorerMenu.MigrateLegacy();
            ExplorerMenuSwitch.IsOn = ExplorerMenu.IsEnabled;
            if (ExplorerMenuSwitch.IsOn) ExplorerMenu.RefreshPathIfMoved();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException) { }
        finally
        {
            _settingExplorerSwitch = false;
        }
    }

    private void ExplorerMenuSwitch_Toggled(object sender, RoutedEventArgs e)
    {
        if (_settingExplorerSwitch) return;
        try
        {
            if (ExplorerMenuSwitch.IsOn) ExplorerMenu.Enable();
            else ExplorerMenu.Disable();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            ViewModel.StatusMessage = $"Couldn't change the File Explorer menu: {ex.Message}";
            InitExplorerMenuSwitch();
        }
    }

    private async void Preview_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not ConversionItem item) return;
        var image = new Image { Stretch = Microsoft.UI.Xaml.Media.Stretch.Uniform, MaxHeight = 420 };
        var ring = new ProgressRing { IsActive = true, Width = 32, Height = 32 };
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = (Brush)Application.Current.Resources["SystemFillColorCriticalBrush"], Visibility = Visibility.Collapsed };
        var slider = new Slider { Minimum = 2, Maximum = 95, Value = 33, StepFrequency = 1, Header = "Position in the video (%)" };
        var caption = new TextBlock
        {
            Text = ViewModel.PreviewDescription(item) + (ViewModel.IsAudioMode ? " · switch to Video to preview video settings" : ""),
            Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
            TextWrapping = TextWrapping.Wrap,
        };
        var frame = new Grid { MinHeight = 240, MinWidth = 560, Children = { image, ring } };
        ring.HorizontalAlignment = HorizontalAlignment.Center;
        ring.VerticalAlignment = VerticalAlignment.Center;
        var dialog = new ContentDialog
        {
            XamlRoot = Content.XamlRoot,
            Title = $"Preview: {item.FileName}",
            Content = new StackPanel { Spacing = 12, Children = { frame, error, slider, caption } },
            CloseButtonText = "Close",
            RequestedTheme = (Content as FrameworkElement)?.ActualTheme ?? ElementTheme.Default,
        };
        dialog.Resources["ContentDialogMaxWidth"] = 900.0;

        CancellationTokenSource? cts = null;
        async Task RenderAsync()
        {
            cts?.Cancel();
            var mine = cts = new CancellationTokenSource();
            ring.IsActive = true;
            error.Visibility = Visibility.Collapsed;
            try
            {
                var png = await ViewModel.RenderPreviewAsync(item, slider.Value / 100, mine.Token);
                if (mine.IsCancellationRequested) return;
                var bitmap = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage();
                using (var stream = File.OpenRead(png))
                    await bitmap.SetSourceAsync(stream.AsRandomAccessStream());
                image.Source = bitmap;
                try { File.Delete(png); } catch (IOException) { }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                error.Text = $"Couldn't make a preview: {ex.Message}";
                error.Visibility = Visibility.Visible;
            }
            finally
            {
                if (mine == cts) ring.IsActive = false;
            }
        }

        var debounce = DispatcherQueue.CreateTimer();
        debounce.Interval = TimeSpan.FromMilliseconds(350);
        debounce.IsRepeating = false;
        debounce.Tick += async (_, _) => await RenderAsync();
        slider.ValueChanged += (_, _) => { debounce.Stop(); debounce.Start(); };
        dialog.Opened += async (_, _) => await RenderAsync();
        await dialog.ShowAsync();
        cts?.Cancel();
    }

    private async void CheckVsr_Click(object sender, RoutedEventArgs e) => await ViewModel.CheckRtxVsrAsync();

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
