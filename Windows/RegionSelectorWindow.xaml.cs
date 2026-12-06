using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using ScrollShot.Engine;
using ScrollShot.Native;

namespace ScrollShot.Windows
{
    public enum CaptureSelectionMode
    {
        Region,
        Window
    }

    public partial class RegionSelectorWindow : Window
    {
        private readonly CaptureSelectionMode _mode;
        private readonly ScreenRect _virtualBounds;
        private readonly PixelBuffer _snapshot;

        private bool _isDragging;
        private Point _dragStartWpf;
        private IntPtr _myHwnd;
        private IntPtr _hoveredWindow;
        private ScreenRect _hoveredWindowBounds;

        public ScreenRect SelectedRegion { get; private set; }
        public IntPtr SelectedWindow { get; private set; }

        public RegionSelectorWindow(CaptureSelectionMode mode, ScreenRect virtualBounds, PixelBuffer snapshot)
        {
            InitializeComponent();
            _mode = mode;
            _virtualBounds = virtualBounds;
            _snapshot = snapshot;

            BackdropImage.Source = _snapshot.ToBitmapSource();

            if (_mode == CaptureSelectionMode.Window)
            {
                Cursor = Cursors.Hand;
                HintText.Text = "Hover over any window and click to capture • Esc or Right-click to cancel";
            }

            SourceInitialized += OnSourceInitialized;
            Loaded += OnLoaded;
            KeyDown += OnKeyDown;
            MouseLeftButtonDown += OnMouseLeftButtonDown;
            MouseMove += OnMouseMove;
            MouseLeftButtonUp += OnMouseLeftButtonUp;
            MouseRightButtonDown += delegate { CancelAndClose(); };
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            _myHwnd = new WindowInteropHelper(this).Handle;
            Win32.SetWindowBoundsPhysical(_myHwnd, _virtualBounds, true);
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            FullRectGeom.Rect = new Rect(0, 0, ActualWidth, ActualHeight);

            Point primaryTopLeft = PointFromScreen(new Point(0, 0));
            double primaryW = SystemParameters.PrimaryScreenWidth;
            HintPill.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double pillW = HintPill.DesiredSize.Width;
            Canvas.SetLeft(HintPill, primaryTopLeft.X + (primaryW - pillW) / 2);
            Canvas.SetTop(HintPill, primaryTopLeft.Y + 26);

            Activate();
            Focus();

            if (_mode == CaptureSelectionMode.Window)
                UpdateHoveredWindow();
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
                CancelAndClose();
        }

        private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_mode == CaptureSelectionMode.Window)
            {
                UpdateHoveredWindow();
                if (!_hoveredWindowBounds.IsEmpty && _hoveredWindowBounds.Width >= 40 && _hoveredWindowBounds.Height >= 40)
                {
                    SelectedRegion = _hoveredWindowBounds;
                    SelectedWindow = _hoveredWindow;
                    DialogResult = true;
                    Close();
                }
                return;
            }

            _isDragging = true;
            _dragStartWpf = e.GetPosition(RootGrid);
            CaptureMouse();
            UpdateDragVisual(_dragStartWpf, _dragStartWpf);
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            if (_mode == CaptureSelectionMode.Window)
            {
                UpdateHoveredWindow();
                return;
            }

            if (!_isDragging) return;
            UpdateDragVisual(_dragStartWpf, e.GetPosition(RootGrid));
        }

        private void OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (_mode != CaptureSelectionMode.Region || !_isDragging) return;

            _isDragging = false;
            ReleaseMouseCapture();

            Point endWpf = e.GetPosition(RootGrid);
            ScreenRect physRect = WpfRectToPhysical(_dragStartWpf, endWpf);

            if (physRect.Width >= 40 && physRect.Height >= 40)
            {
                SelectedRegion = physRect;
                SelectedWindow = IntPtr.Zero;
                DialogResult = true;
                Close();
            }
            else
            {
                CutoutRectGeom.Rect = new Rect(0, 0, 0, 0);
                SelectionBorder.Visibility = Visibility.Collapsed;
                InfoPill.Visibility = Visibility.Collapsed;
            }
        }

        private void UpdateHoveredWindow()
        {
            Win32.POINT pt;
            if (!Win32.GetCursorPos(out pt)) return;
            IntPtr hwnd = Win32.GetTopLevelWindowAt(pt.X, pt.Y, _myHwnd);
            if (hwnd == IntPtr.Zero) return;

            ScreenRect clientBounds = Win32.GetClientScreenBounds(hwnd);
            if (clientBounds.Width > 120 && clientBounds.Height > 120)
            {
                // Inset by 2px to exclude thin Chromium/Windows DWM client border hairlines
                clientBounds = new ScreenRect(
                    clientBounds.X + 2,
                    clientBounds.Y + 2,
                    clientBounds.Width - 4,
                    clientBounds.Height - 4);
            }
            int x1 = Math.Max(_virtualBounds.X, clientBounds.X);
            int y1 = Math.Max(_virtualBounds.Y, clientBounds.Y);
            int x2 = Math.Min(_virtualBounds.Right, clientBounds.Right);
            int y2 = Math.Min(_virtualBounds.Bottom, clientBounds.Bottom);
            ScreenRect clamped = new ScreenRect(x1, y1, Math.Max(0, x2 - x1), Math.Max(0, y2 - y1));

            if (clamped.Width < 40 || clamped.Height < 40) return;

            _hoveredWindow = hwnd;
            _hoveredWindowBounds = clamped;

            Point topLeft = PointFromScreen(new Point(clamped.X, clamped.Y));
            Point bottomRight = PointFromScreen(new Point(clamped.Right, clamped.Bottom));
            Rect wpfRect = new Rect(topLeft, bottomRight);

            string title = Win32.GetWindowTitle(hwnd);
            if (title.Length > 36) title = title.Substring(0, 33) + "...";
            string label = string.IsNullOrEmpty(title)
                ? string.Format("{0} × {1} px", clamped.Width, clamped.Height)
                : string.Format("{0}  •  {1} × {2} px", title, clamped.Width, clamped.Height);

            ShowSelectionRect(wpfRect, label);
        }

        private void UpdateDragVisual(Point a, Point b)
        {
            Rect wpfRect = new Rect(
                Math.Min(a.X, b.X),
                Math.Min(a.Y, b.Y),
                Math.Abs(a.X - b.X),
                Math.Abs(a.Y - b.Y));

            ScreenRect phys = WpfRectToPhysical(a, b);
            ShowSelectionRect(wpfRect, string.Format("{0} × {1} px", phys.Width, phys.Height));
        }

        private void ShowSelectionRect(Rect wpfRect, string infoLabel)
        {
            CutoutRectGeom.Rect = wpfRect;

            SelectionBorder.Width = wpfRect.Width;
            SelectionBorder.Height = wpfRect.Height;
            Canvas.SetLeft(SelectionBorder, wpfRect.X);
            Canvas.SetTop(SelectionBorder, wpfRect.Y);
            SelectionBorder.Visibility = Visibility.Visible;

            InfoText.Text = infoLabel;
            InfoPill.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double pillW = InfoPill.DesiredSize.Width;
            double pillH = InfoPill.DesiredSize.Height;

            double pillX = Clamp(wpfRect.X, 8, Math.Max(8, ActualWidth - pillW - 8));
            double pillY = wpfRect.Y - pillH - 8;
            if (pillY < 8) pillY = Math.Min(wpfRect.Bottom + 8, ActualHeight - pillH - 8);

            Canvas.SetLeft(InfoPill, pillX);
            Canvas.SetTop(InfoPill, pillY);
            InfoPill.Visibility = Visibility.Visible;
        }

        private ScreenRect WpfRectToPhysical(Point a, Point b)
        {
            Point p1 = PointToScreen(new Point(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y)));
            Point p2 = PointToScreen(new Point(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y)));

            int x = (int)Math.Round(p1.X);
            int y = (int)Math.Round(p1.Y);
            int w = (int)Math.Round(p2.X - p1.X);
            int h = (int)Math.Round(p2.Y - p1.Y);
            return new ScreenRect(x, y, w, h);
        }

        private static double Clamp(double val, double min, double max)
        {
            if (val < min) return min;
            if (val > max) return max;
            return val;
        }

        private void CancelAndClose()
        {
            DialogResult = false;
            Close();
        }
    }
}
