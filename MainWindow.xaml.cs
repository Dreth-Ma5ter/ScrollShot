using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ScrollShot.Engine;
using ScrollShot.Native;
using ScrollShot.Themes;
using ScrollShot.Windows;

namespace ScrollShot
{
    public partial class MainWindow : Window
    {
        private const int HotkeyRegionId = 9001;
        private const int HotkeyWindowId = 9002;
        private const int HotkeyStopId = 9003;

        private enum HotkeyTarget
        {
            None,
            Region,
            Window,
            Stop
        }

        private sealed class ThemeComboItem
        {
            public string Name { get; set; }
            public Color AccentHex { get; set; }
        }

        private readonly CaptureSettings _settings;
        private readonly bool _isInitializing = true;
        private bool _isCapturing;
        private IntPtr _hwnd;
        private CancellationTokenSource _captureCts;

        private StitchResult _lastResult;
        private BitmapSource _lastBitmap;
        private string _lastSavedPath;

        private HotkeyBinding _draftRegionHotkey = CaptureSettings.DefaultRegionHotkey();
        private HotkeyBinding _draftWindowHotkey = CaptureSettings.DefaultWindowHotkey();
        private HotkeyBinding _draftStopHotkey = CaptureSettings.DefaultStopHotkey();
        private HotkeyTarget _recordingTarget = HotkeyTarget.None;

        public MainWindow()
        {
            InitializeComponent();
            _settings = CaptureSettings.Load();

            string[] args = Environment.GetCommandLineArgs();
            for (int i = 1; i < args.Length; i++)
            {
                if (string.Equals(args[i], "--theme", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    _settings.ThemeName = args[i + 1];
                    ThemeManager.Apply(_settings.ThemeName);
                    i++;
                }
            }

            PopulateThemes();
            ApplySettingsToUi();
            UpdateHotkeyBadges();
            _isInitializing = false;

            if (args.Any(a => string.Equals(a, "--hotkeys", StringComparison.OrdinalIgnoreCase)))
            {
                Loaded += delegate { OnOpenHotkeysMenuClick(this, new RoutedEventArgs()); };
            }

            SourceInitialized += OnSourceInitialized;
            Closed += OnWindowClosed;
        }

        private void PopulateThemes()
        {
            List<ThemeComboItem> items = ThemeManager.Themes
                .Select(t => new ThemeComboItem
                {
                    Name = t.Name,
                    AccentHex = (Color)ColorConverter.ConvertFromString(t.Accent)
                })
                .ToList();

            ThemeCombo.ItemsSource = items;
            ThemeComboItem selected = items.FirstOrDefault(i => string.Equals(i.Name, _settings.ThemeName, StringComparison.OrdinalIgnoreCase))
                                      ?? items[0];
            ThemeCombo.SelectedItem = selected;
            ThemeTagText.Text = ThemeManager.Current.Tagline;
        }

        private void ApplySettingsToUi()
        {
            if (_settings.ScrollSpeed == ScrollSpeedPreset.Slow) SpeedSlow.IsChecked = true;
            else if (_settings.ScrollSpeed == ScrollSpeedPreset.Fast) SpeedFast.IsChecked = true;
            else SpeedNormal.IsChecked = true;

            if (_settings.ScrollInput == ScrollInputMode.PageDown) InputPageDown.IsChecked = true;
            else InputWheel.IsChecked = true;

            if (_settings.StartDelaySeconds == 2) Delay2.IsChecked = true;
            else if (_settings.StartDelaySeconds == 3) Delay3.IsChecked = true;
            else Delay0.IsChecked = true;

            ScrollTopToggle.IsChecked = _settings.ScrollToTopFirst;
            CopyToggle.IsChecked = _settings.AutoCopyToClipboard;
            AutoSaveToggle.IsChecked = _settings.AutoSave;

            if (string.Equals(_settings.OutputFormat, "jpg", StringComparison.OrdinalIgnoreCase))
                FormatJpg.IsChecked = true;
            else
                FormatPng.IsChecked = true;

            FolderPathText.Text = _settings.OutputFolder;
            FolderPathText.ToolTip = _settings.OutputFolder;
        }

        private void UpdateHotkeyBadges()
        {
            RegionHotkeyBadge.Text = _settings.RegionHotkey.FormatDisplay();
            WindowHotkeyBadge.Text = _settings.WindowHotkey.FormatDisplay();

            string stopText = _settings.StopHotkey.IsEnabled ? _settings.StopHotkey.FormatDisplay() : "Stop button";
            FooterStatusText.Text = string.Format("Ready • Press {0} anytime during scrolling to stop & stitch", stopText);
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            HwndSource source = HwndSource.FromHwnd(_hwnd);
            if (source != null)
                source.AddHook(WndProc);
            RegisterConfiguredGlobalHotkeys();
        }

        private string RegisterConfiguredGlobalHotkeys()
        {
            if (_hwnd == IntPtr.Zero) return null;

            Win32.UnregisterHotKey(_hwnd, HotkeyRegionId);
            Win32.UnregisterHotKey(_hwnd, HotkeyWindowId);

            List<string> failed = new List<string>();
            if (_settings.RegionHotkey.IsEnabled)
            {
                if (!Win32.RegisterHotKey(_hwnd, HotkeyRegionId, _settings.RegionHotkey.Modifiers | Win32.MOD_NOREPEAT, _settings.RegionHotkey.VirtualKey))
                    failed.Add(string.Format("Region ({0})", _settings.RegionHotkey.FormatDisplay()));
            }

            if (_settings.WindowHotkey.IsEnabled)
            {
                if (!Win32.RegisterHotKey(_hwnd, HotkeyWindowId, _settings.WindowHotkey.Modifiers | Win32.MOD_NOREPEAT, _settings.WindowHotkey.VirtualKey))
                    failed.Add(string.Format("Window ({0})", _settings.WindowHotkey.FormatDisplay()));
            }

            return failed.Count > 0 ? "In use by another app: " + string.Join(", ", failed) : null;
        }

        private void OnWindowClosed(object sender, EventArgs e)
        {
            if (_hwnd != IntPtr.Zero)
            {
                Win32.UnregisterHotKey(_hwnd, HotkeyRegionId);
                Win32.UnregisterHotKey(_hwnd, HotkeyWindowId);
                Win32.UnregisterHotKey(_hwnd, HotkeyStopId);
            }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == Win32.WM_HOTKEY)
            {
                int id = wParam.ToInt32();
                if (id == HotkeyRegionId && !_isCapturing && HotkeysModal.Visibility != Visibility.Visible)
                {
                    handled = true;
                    StartCaptureWorkflowAsync(CaptureSelectionMode.Region);
                }
                else if (id == HotkeyWindowId && !_isCapturing && HotkeysModal.Visibility != Visibility.Visible)
                {
                    handled = true;
                    StartCaptureWorkflowAsync(CaptureSelectionMode.Window);
                }
                else if (id == HotkeyStopId && _isCapturing)
                {
                    handled = true;
                    if (_captureCts != null) _captureCts.Cancel();
                }
            }
            return IntPtr.Zero;
        }

        private void OnTitleBarMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                OnMaximizeClick(sender, e);
                return;
            }
            if (e.LeftButton == MouseButtonState.Pressed)
            {
                DragMove();
            }
        }

        private void OnOpenHotkeysMenuClick(object sender, RoutedEventArgs e)
        {
            _draftRegionHotkey = _settings.RegionHotkey.Clone();
            _draftWindowHotkey = _settings.WindowHotkey.Clone();
            _draftStopHotkey = _settings.StopHotkey.Clone();
            _recordingTarget = HotkeyTarget.None;

            RefreshDraftHotkeyButtons();
            HotkeyHintText.Text = string.Empty;
            HotkeysModal.Visibility = Visibility.Visible;
        }

        private void OnCloseHotkeysModalClick(object sender, RoutedEventArgs e)
        {
            _recordingTarget = HotkeyTarget.None;
            HotkeysModal.Visibility = Visibility.Collapsed;
        }

        private void OnRecordRegionHotkeyClick(object sender, RoutedEventArgs e) { BeginRecording(HotkeyTarget.Region); }
        private void OnRecordWindowHotkeyClick(object sender, RoutedEventArgs e) { BeginRecording(HotkeyTarget.Window); }
        private void OnRecordStopHotkeyClick(object sender, RoutedEventArgs e) { BeginRecording(HotkeyTarget.Stop); }

        private void BeginRecording(HotkeyTarget target)
        {
            _recordingTarget = target;
            RefreshDraftHotkeyButtons();
            HotkeyHintText.Text = "Press any key combination (e.g. Ctrl+Shift+S, F9, Alt+Q)...";
        }

        private void OnClearRegionHotkeyClick(object sender, RoutedEventArgs e)
        {
            _draftRegionHotkey = new HotkeyBinding(0, 0);
            _recordingTarget = HotkeyTarget.None;
            RefreshDraftHotkeyButtons();
            HotkeyHintText.Text = string.Empty;
        }

        private void OnClearWindowHotkeyClick(object sender, RoutedEventArgs e)
        {
            _draftWindowHotkey = new HotkeyBinding(0, 0);
            _recordingTarget = HotkeyTarget.None;
            RefreshDraftHotkeyButtons();
            HotkeyHintText.Text = string.Empty;
        }

        private void OnClearStopHotkeyClick(object sender, RoutedEventArgs e)
        {
            _draftStopHotkey = new HotkeyBinding(0, 0);
            _recordingTarget = HotkeyTarget.None;
            RefreshDraftHotkeyButtons();
            HotkeyHintText.Text = string.Empty;
        }

        private void OnResetHotkeysClick(object sender, RoutedEventArgs e)
        {
            _draftRegionHotkey = CaptureSettings.DefaultRegionHotkey();
            _draftWindowHotkey = CaptureSettings.DefaultWindowHotkey();
            _draftStopHotkey = CaptureSettings.DefaultStopHotkey();
            _recordingTarget = HotkeyTarget.None;
            RefreshDraftHotkeyButtons();
            HotkeyHintText.Text = "Restored default shortcuts.";
        }

        private void OnHotkeysModalPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (HotkeysModal.Visibility != Visibility.Visible)
                return;

            if (_recordingTarget == HotkeyTarget.None)
            {
                if (e.Key == Key.Escape)
                {
                    OnCloseHotkeysModalClick(sender, e);
                    e.Handled = true;
                }
                return;
            }

            e.Handled = true;
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;

            if (key == Key.LeftCtrl || key == Key.RightCtrl ||
                key == Key.LeftAlt || key == Key.RightAlt ||
                key == Key.LeftShift || key == Key.RightShift ||
                key == Key.LWin || key == Key.RWin)
            {
                return;
            }

            uint mods = 0;
            ModifierKeys kbMods = Keyboard.Modifiers;
            if ((kbMods & ModifierKeys.Control) != 0) mods |= Win32.MOD_CONTROL;
            if ((kbMods & ModifierKeys.Alt) != 0) mods |= Win32.MOD_ALT;
            if ((kbMods & ModifierKeys.Shift) != 0) mods |= Win32.MOD_SHIFT;
            if ((kbMods & ModifierKeys.Windows) != 0) mods |= Win32.MOD_WIN;

            uint vk = (uint)KeyInterop.VirtualKeyFromKey(key);
            HotkeyBinding binding = new HotkeyBinding(mods, vk);

            if (_recordingTarget == HotkeyTarget.Region) _draftRegionHotkey = binding;
            else if (_recordingTarget == HotkeyTarget.Window) _draftWindowHotkey = binding;
            else if (_recordingTarget == HotkeyTarget.Stop) _draftStopHotkey = binding;

            _recordingTarget = HotkeyTarget.None;
            RefreshDraftHotkeyButtons();
            HotkeyHintText.Text = CheckDraftConflicts() ?? ("Recorded: " + binding.FormatDisplay());
        }

        private string CheckDraftConflicts()
        {
            if (_draftRegionHotkey.Matches(_draftWindowHotkey))
                return "Conflict: Capture Region and Capture Window use the same shortcut.";
            if (_draftRegionHotkey.Matches(_draftStopHotkey) || _draftWindowHotkey.Matches(_draftStopHotkey))
                return "Conflict: Stop hotkey matches a capture hotkey.";
            return null;
        }

        private void RefreshDraftHotkeyButtons()
        {
            RegionHotkeyBtn.Content = _recordingTarget == HotkeyTarget.Region
                ? "Press keys..."
                : _draftRegionHotkey.FormatDisplay();

            WindowHotkeyBtn.Content = _recordingTarget == HotkeyTarget.Window
                ? "Press keys..."
                : _draftWindowHotkey.FormatDisplay();

            StopHotkeyBtn.Content = _recordingTarget == HotkeyTarget.Stop
                ? "Press keys..."
                : _draftStopHotkey.FormatDisplay();
        }

        private void OnSaveHotkeysClick(object sender, RoutedEventArgs e)
        {
            string conflict = CheckDraftConflicts();
            if (conflict != null)
            {
                HotkeyHintText.Text = conflict;
                return;
            }

            _settings.RegionHotkey = _draftRegionHotkey.Clone();
            _settings.WindowHotkey = _draftWindowHotkey.Clone();
            _settings.StopHotkey = _draftStopHotkey.Clone();
            _settings.Save();

            string regWarning = RegisterConfiguredGlobalHotkeys();
            UpdateHotkeyBadges();

            if (regWarning != null)
            {
                HotkeyHintText.Text = regWarning;
                return;
            }

            _recordingTarget = HotkeyTarget.None;
            HotkeysModal.Visibility = Visibility.Collapsed;
            FooterStatusText.Text = "Hotkeys updated.";
        }

        private void OnThemeChanged(object sender, SelectionChangedEventArgs e)
        {
            ThemeComboItem item = ThemeCombo.SelectedItem as ThemeComboItem;
            if (item == null) return;
            ThemeManager.Apply(item.Name);
            ThemeTagText.Text = ThemeManager.Current.Tagline;

            if (!_isInitializing)
            {
                _settings.ThemeName = item.Name;
                _settings.Save();
            }
        }

        private void OnSettingChanged(object sender, RoutedEventArgs e)
        {
            if (_isInitializing) return;

            _settings.ScrollSpeed = SpeedSlow.IsChecked == true
                ? ScrollSpeedPreset.Slow
                : (SpeedFast.IsChecked == true ? ScrollSpeedPreset.Fast : ScrollSpeedPreset.Normal);

            _settings.ScrollInput = InputPageDown.IsChecked == true
                ? ScrollInputMode.PageDown
                : ScrollInputMode.MouseWheel;

            _settings.StartDelaySeconds = Delay2.IsChecked == true ? 2 : (Delay3.IsChecked == true ? 3 : 0);
            _settings.ScrollToTopFirst = ScrollTopToggle.IsChecked == true;
            _settings.AutoCopyToClipboard = CopyToggle.IsChecked == true;
            _settings.AutoSave = AutoSaveToggle.IsChecked == true;
            _settings.OutputFormat = FormatJpg.IsChecked == true ? "jpg" : "png";
            _settings.Save();
        }

        private void OnBrowseFolderClick(object sender, RoutedEventArgs e)
        {
            string picked = Win32.PickFolder(_hwnd, _settings.OutputFolder);
            if (!string.IsNullOrWhiteSpace(picked))
            {
                _settings.OutputFolder = picked;
                _settings.Save();
                FolderPathText.Text = _settings.OutputFolder;
                FolderPathText.ToolTip = _settings.OutputFolder;
            }
        }

        private void OnOpenFolderClick(object sender, RoutedEventArgs e)
        {
            Directory.CreateDirectory(_settings.OutputFolder);
            Process.Start(new ProcessStartInfo("explorer.exe", string.Format("\"{0}\"", _settings.OutputFolder)) { UseShellExecute = true });
        }

        private void OnCaptureRegionClick(object sender, RoutedEventArgs e)
        {
            StartCaptureWorkflowAsync(CaptureSelectionMode.Region);
        }

        private void OnCaptureWindowClick(object sender, RoutedEventArgs e)
        {
            StartCaptureWorkflowAsync(CaptureSelectionMode.Window);
        }

        private async void StartCaptureWorkflowAsync(CaptureSelectionMode mode)
        {
            if (_isCapturing) return;
            _isCapturing = true;

            bool wasVisible = IsVisible;
            try
            {
                Hide();
                await Task.Delay(200);

                ScreenRect virtualBounds = Win32.GetVirtualScreenBounds();
                PixelBuffer desktopSnapshot = Win32.CaptureScreenRect(virtualBounds);

                RegionSelectorWindow selector = new RegionSelectorWindow(mode, virtualBounds, desktopSnapshot);
                bool? picked = selector.ShowDialog();
                if (picked != true || selector.SelectedRegion.IsEmpty)
                {
                    FooterStatusText.Text = "Capture cancelled.";
                    return;
                }

                ScreenRect targetRegion = selector.SelectedRegion;
                IntPtr targetHwnd = selector.SelectedWindow;

                await Task.Delay(100);

                _captureCts = new CancellationTokenSource();
                CaptureBorderWindow borderWin = new CaptureBorderWindow(targetRegion);
                string stopLabel = _settings.StopHotkey.IsEnabled ? _settings.StopHotkey.FormatDisplay() : "None";
                CaptureHudWindow hudWin = new CaptureHudWindow(targetRegion, delegate { if (_captureCts != null) _captureCts.Cancel(); }, stopLabel);
                borderWin.Show();
                hudWin.Show();

                if (_settings.StopHotkey.IsEnabled)
                {
                    Win32.RegisterHotKey(
                        _hwnd,
                        HotkeyStopId,
                        _settings.StopHotkey.Modifiers | Win32.MOD_NOREPEAT,
                        _settings.StopHotkey.VirtualKey);
                }

                StitchResult result;
                try
                {
                    Progress<CaptureProgress> progress = new Progress<CaptureProgress>(p => hudWin.UpdateProgress(p));
                    CaptureSession session = new CaptureSession(targetRegion, targetHwnd, _settings);
                    result = await session.RunAsync(progress, _captureCts.Token);
                }
                finally
                {
                    Win32.UnregisterHotKey(_hwnd, HotkeyStopId);
                    hudWin.Close();
                    borderWin.Close();
                    _captureCts.Dispose();
                    _captureCts = null;
                }

                ShowStitchedResult(result);
            }
            catch (Exception ex)
            {
                FooterStatusText.Text = "Capture error: " + ex.Message;
                MessageBox.Show(this, ex.Message, "ScrollShot Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                _isCapturing = false;
                if (wasVisible || !IsVisible)
                {
                    Show();
                    if (WindowState == WindowState.Minimized)
                        WindowState = WindowState.Normal;
                    Activate();
                }
            }
        }

        private void ShowStitchedResult(StitchResult result)
        {
            _lastResult = result;
            _lastBitmap = result.Image.ToBitmapSource();
            _lastSavedPath = null;

            PreviewImage.Source = _lastBitmap;

            if (_settings.AutoCopyToClipboard)
            {
                try
                {
                    Clipboard.SetImage(_lastBitmap);
                }
                catch
                {
                }
            }

            if (_settings.AutoSave)
            {
                try
                {
                    string ext = string.Equals(_settings.OutputFormat, "jpg", StringComparison.OrdinalIgnoreCase) ? "jpg" : "png";
                    string fileName = string.Format("ScrollShot_{0:yyyyMMdd_HHmmss}.{1}", DateTime.Now, ext);
                    string fullPath = Path.Combine(_settings.OutputFolder, fileName);
                    result.Image.SaveToFile(fullPath, ext);
                    _lastSavedPath = fullPath;
                }
                catch (Exception ex)
                {
                    FooterStatusText.Text = "Stitched, but auto-save failed: " + ex.Message;
                }
            }

            string stickyNote = (result.StickyHeaderHeight > 0 || result.StickyFooterHeight > 0)
                ? " • Sticky UI handled"
                : string.Empty;
            PreviewStatsText.Text = string.Format("{0:N0} × {1:N0} px • {2} frames{3}",
                result.Image.Width, result.Image.Height, result.FrameCount, stickyNote);

            OpenSavedBtn.Visibility = _lastSavedPath != null ? Visibility.Visible : Visibility.Collapsed;
            HomeView.Visibility = Visibility.Collapsed;
            PreviewView.Visibility = Visibility.Visible;

            ZoomFit.IsChecked = true;
            UpdatePreviewZoom();

            FooterStatusText.Text = _lastSavedPath != null
                ? "Saved to " + Path.GetFileName(_lastSavedPath) + (_settings.AutoCopyToClipboard ? " & copied to clipboard" : "")
                : (_settings.AutoCopyToClipboard ? "Stitched & copied to clipboard" : "Stitch complete");
        }

        private void OnZoomChanged(object sender, RoutedEventArgs e)
        {
            UpdatePreviewZoom();
        }

        private void OnPreviewScrollerSizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (ZoomFit.IsChecked == true)
                UpdatePreviewZoom();
        }

        private void UpdatePreviewZoom()
        {
            if (_lastBitmap == null) return;

            double w = _lastBitmap.PixelWidth;
            double h = _lastBitmap.PixelHeight;

            if (Zoom100.IsChecked == true)
            {
                PreviewImage.Width = w;
                PreviewImage.Height = h;
            }
            else if (Zoom50.IsChecked == true)
            {
                PreviewImage.Width = w * 0.5;
                PreviewImage.Height = h * 0.5;
            }
            else
            {
                double availW = Math.Max(200, PreviewScroller.ActualWidth - 52);
                double scale = Math.Min(1.0, availW / w);
                PreviewImage.Width = w * scale;
                PreviewImage.Height = h * scale;
            }
        }

        private void OnBackToHomeClick(object sender, RoutedEventArgs e)
        {
            PreviewView.Visibility = Visibility.Collapsed;
            HomeView.Visibility = Visibility.Visible;
            UpdateHotkeyBadges();
        }

        private void OnCopyResultClick(object sender, RoutedEventArgs e)
        {
            if (_lastBitmap == null) return;
            Clipboard.SetImage(_lastBitmap);
            FooterStatusText.Text = "Copied stitched image to clipboard.";
        }

        private void OnSaveAsResultClick(object sender, RoutedEventArgs e)
        {
            if (_lastResult == null) return;

            bool isJpg = string.Equals(_settings.OutputFormat, "jpg", StringComparison.OrdinalIgnoreCase);
            Microsoft.Win32.SaveFileDialog dlg = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Save Scrolling Screenshot",
                InitialDirectory = Directory.Exists(_settings.OutputFolder)
                    ? _settings.OutputFolder
                    : Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
                FileName = string.Format("ScrollShot_{0:yyyyMMdd_HHmmss}.{1}", DateTime.Now, isJpg ? "jpg" : "png"),
                Filter = "PNG Image (*.png)|*.png|JPEG Image (*.jpg)|*.jpg"
            };

            if (dlg.ShowDialog(this) == true)
            {
                string ext = Path.GetExtension(dlg.FileName).TrimStart('.').ToLowerInvariant();
                if (ext != "jpg" && ext != "jpeg") ext = "png";
                _lastResult.Image.SaveToFile(dlg.FileName, ext);
                _lastSavedPath = dlg.FileName;
                OpenSavedBtn.Visibility = Visibility.Visible;
                FooterStatusText.Text = "Saved to " + dlg.FileName;
            }
        }

        private void OnOpenSavedFileClick(object sender, RoutedEventArgs e)
        {
            if (_lastSavedPath != null && File.Exists(_lastSavedPath))
            {
                Process.Start(new ProcessStartInfo(_lastSavedPath) { UseShellExecute = true });
            }
        }

        private void OnMinimizeClick(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState.Minimized;
        }

        private void OnMaximizeClick(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }

        private void OnCloseClick(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
