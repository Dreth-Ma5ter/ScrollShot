using System;
using System.Windows;
using System.Windows.Interop;
using ScrollShot.Native;

namespace ScrollShot.Windows
{
    public partial class CaptureBorderWindow : Window
    {
        private readonly ScreenRect _frameRect;

        public CaptureBorderWindow(ScreenRect captureRect)
        {
            InitializeComponent();
            _frameRect = new ScreenRect(
                captureRect.X - 2,
                captureRect.Y - 2,
                captureRect.Width + 4,
                captureRect.Height + 4);

            SourceInitialized += delegate
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                Win32.MakeOverlayClickThrough(hwnd);
                Win32.ConfigureFloatingHud(hwnd, true);
                Win32.SetWindowBoundsPhysical(hwnd, _frameRect, true);
            };
        }
    }
}
