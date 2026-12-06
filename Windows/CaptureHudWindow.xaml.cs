using System;
using System.Windows;
using System.Windows.Interop;
using ScrollShot.Engine;
using ScrollShot.Native;

namespace ScrollShot.Windows
{
    public partial class CaptureHudWindow : Window
    {
        private readonly ScreenRect _captureRect;
        private readonly Action _onStopRequested;

        public CaptureHudWindow(ScreenRect captureRect, Action onStopRequested, string stopHotkeyLabel = "Esc")
        {
            InitializeComponent();
            _captureRect = captureRect;
            _onStopRequested = onStopRequested;
            StopButton.Content = string.IsNullOrWhiteSpace(stopHotkeyLabel) || stopHotkeyLabel == "None"
                ? "Stop"
                : string.Format("Stop ({0})", stopHotkeyLabel);

            SourceInitialized += delegate
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                Win32.ConfigureFloatingHud(hwnd, true);
            };

            Loaded += delegate { PositionNearCaptureRect(); };
        }

        public void UpdateProgress(CaptureProgress progress)
        {
            StatusText.Text = progress.Status;
            StatsText.Text = progress.FrameCount > 0
                ? string.Format("{0} frames  •  {1:N0} px", progress.FrameCount, progress.TotalHeight)
                : "Preparing...";
        }

        private void PositionNearCaptureRect()
        {
            ScreenRect virt = Win32.GetVirtualScreenBounds();
            PresentationSource source = PresentationSource.FromVisual(this);
            double scaleX = (source != null && source.CompositionTarget != null) ? source.CompositionTarget.TransformToDevice.M11 : 1.0;
            double scaleY = (source != null && source.CompositionTarget != null) ? source.CompositionTarget.TransformToDevice.M22 : 1.0;

            int hudW = (int)Math.Ceiling(ActualWidth * scaleX);
            int hudH = (int)Math.Ceiling(ActualHeight * scaleY);

            int centerX = _captureRect.X + (_captureRect.Width - hudW) / 2;
            int aboveY = _captureRect.Y - hudH - 6;
            int belowY = _captureRect.Bottom + 6;

            int targetY = aboveY >= virt.Y
                ? aboveY
                : (belowY + hudH <= virt.Bottom ? belowY : virt.Y + 14);

            int maxX = Math.Max(virt.X + 8, virt.Right - hudW - 8);
            int targetX = Math.Max(virt.X + 8, Math.Min(centerX, maxX));

            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            Win32.SetWindowBoundsPhysical(hwnd, new ScreenRect(targetX, targetY, hudW, hudH), true);
        }

        private void OnStopClick(object sender, RoutedEventArgs e)
        {
            StopButton.IsEnabled = false;
            StatusText.Text = "Stopping & stitching...";
            _onStopRequested();
        }
    }
}
