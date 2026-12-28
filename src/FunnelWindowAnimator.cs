using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace ApkForge
{
    public sealed class FunnelWindowAnimator
    {
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int MONITOR_DEFAULTTONEAREST = 2;

        private const int COLS = 16;
        private const int ROWS = 24;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public int dwFlags;
        }

        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int idx);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hWnd, int idx, int val);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hWnd, int flags);
        [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr hMon, ref MONITORINFO mi);

        public static bool ReduceMotion
        {
            get { try { return !SystemParameters.ClientAreaAnimation; } catch { return false; } }
        }

        public static int Dur(int ms) { return ReduceMotion ? 1 : Math.Max(1, ms); }

        public static void ApplyMotionResources(ResourceDictionary res)
        {
            bool anim = !ReduceMotion;
            res["DurPress"]  = new Duration(TimeSpan.FromMilliseconds(anim ? 75  : 1));
            res["DurHover"]  = new Duration(TimeSpan.FromMilliseconds(anim ? 160 : 1));
            res["DurExit"]   = new Duration(TimeSpan.FromMilliseconds(anim ? 220 : 1));
            res["DurSpring"] = new Duration(TimeSpan.FromMilliseconds(anim ? 280 : 1));
            res["DurBtnSpr"] = new Duration(TimeSpan.FromMilliseconds(anim ? 320 : 1));
        }

        public static void AttachPointerSpotlight(Border overlayLayer, FrameworkElement host, double radius)
        {
            RadialGradientBrush brush = new RadialGradientBrush(
                Color.FromArgb(42, 255, 255, 255),
                Color.FromArgb(0, 255, 255, 255));
            brush.RadiusX = radius;
            brush.RadiusY = radius;
            overlayLayer.Background = brush;
            overlayLayer.Opacity = 0;
            overlayLayer.IsHitTestVisible = false;

            host.MouseEnter += delegate
            {
                if (ReduceMotion) return;
                overlayLayer.BeginAnimation(UIElement.OpacityProperty,
                    new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(150)));
            };
            host.MouseLeave += delegate
            {
                overlayLayer.BeginAnimation(UIElement.OpacityProperty,
                    new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(Dur(240))));
            };
            host.MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (host.ActualWidth < 1 || host.ActualHeight < 1) return;
                Point p = e.GetPosition(host);
                Point rel = new Point(p.X / host.ActualWidth, p.Y / host.ActualHeight);
                brush.Center = rel;
                brush.GradientOrigin = rel;
            };
        }

        /// <summary>Native 1:1 DragMove without lag + optional double-click handler.</summary>
        public static void AttachNativeDrag(Window win, UIElement dragHandle, Action onDoubleClick)
        {
            if (win == null || dragHandle == null) return;
            dragHandle.PreviewMouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.LeftButton != MouseButtonState.Pressed) return;
                if (IsInteractiveChild(e.OriginalSource as DependencyObject, dragHandle)) return;
                if (e.ClickCount == 2)
                {
                    if (onDoubleClick != null) onDoubleClick();
                    e.Handled = true;
                    return;
                }
                try { win.DragMove(); } catch { }
            };
        }

        private static bool IsInteractiveChild(DependencyObject src, DependencyObject root)
        {
            DependencyObject cur = src;
            while (cur != null && cur != root)
            {
                if (cur is ButtonBase || cur is TextBoxBase || cur is ComboBox) return true;
                cur = VisualTreeHelper.GetParent(cur);
            }
            return false;
        }

        private readonly Window _win;
        private readonly FrameworkElement _visualRoot;
        private bool _animating;
        private bool _wasMinimized;
        private bool _closing;
        public event Action OpenCompleted;

        public FunnelWindowAnimator(Window win, FrameworkElement visualRoot)
        {
            _win = win;
            _visualRoot = visualRoot;
            _win.StateChanged += OnStateChanged;
        }

        public void PlayOpen(int durationMs)
        {
            if (ReduceMotion || _animating) { _win.Opacity = 1; if (OpenCompleted != null) OpenCompleted(); return; }
            _win.UpdateLayout();
            RunFunnel(false, durationMs > 0 ? durationMs : 380, delegate { _win.Opacity = 1; if (OpenCompleted != null) OpenCompleted(); });
        }

        public void AnimateMinimize(int durationMs)
        {
            if (_animating || _closing) return;
            if (ReduceMotion) { _win.WindowState = WindowState.Minimized; return; }
            RunFunnel(true, durationMs > 0 ? durationMs : 380, delegate
            {
                _wasMinimized = true;
                _win.WindowState = WindowState.Minimized;
                _win.Opacity = 1;
            });
        }

        public void AnimateClose()
        {
            if (_closing) return;
            _closing = true;
            if (ReduceMotion) { _win.Close(); return; }
            DoubleAnimation fade = new DoubleAnimation(0.0, new Duration(TimeSpan.FromMilliseconds(150)));
            fade.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn };
            fade.Completed += delegate { try { _win.Close(); } catch { } };
            _win.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        private void OnStateChanged(object sender, EventArgs e)
        {
            if (_win.WindowState == WindowState.Normal && _wasMinimized)
            {
                _wasMinimized = false;
                if (!ReduceMotion) PlayOpen(380);
            }
            else if (_win.WindowState == WindowState.Minimized)
            {
                _wasMinimized = true;
            }
        }

        private void RunFunnel(bool minimize, int durationMs, Action onDone)
        {
            IntPtr hwnd = new WindowInteropHelper(_win).Handle;
            if (hwnd == IntPtr.Zero || _visualRoot.ActualWidth < 8 || _visualRoot.ActualHeight < 8)
            {
                if (onDone != null) onDone();
                return;
            }

            MONITORINFO mi = new MONITORINFO();
            mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
            GetMonitorInfo(MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST), ref mi);

            PresentationSource ps = PresentationSource.FromVisual(_win);
            Matrix toDip = ps != null && ps.CompositionTarget != null
                ? ps.CompositionTarget.TransformFromDevice
                : Matrix.Identity;

            Point mTopLeft = toDip.Transform(new Point(mi.rcMonitor.Left, mi.rcMonitor.Top));
            Point mBotRight = toDip.Transform(new Point(mi.rcMonitor.Right, mi.rcMonitor.Bottom));
            Point wBotRight = toDip.Transform(new Point(mi.rcWork.Right, mi.rcWork.Bottom));

            double monLeft = mTopLeft.X;
            double monTop = mTopLeft.Y;
            double monW = Math.Max(1, mBotRight.X - mTopLeft.X);
            double monH = Math.Max(1, mBotRight.Y - mTopLeft.Y);

            double dpiX = 96.0, dpiY = 96.0;
            if (ps != null && ps.CompositionTarget != null)
            {
                dpiX = 96.0 * ps.CompositionTarget.TransformToDevice.M11;
                dpiY = 96.0 * ps.CompositionTarget.TransformToDevice.M22;
            }
            int pxW = Math.Max(1, (int)Math.Round(_visualRoot.ActualWidth * dpiX / 96.0));
            int pxH = Math.Max(1, (int)Math.Round(_visualRoot.ActualHeight * dpiY / 96.0));
            RenderTargetBitmap rtb = new RenderTargetBitmap(pxW, pxH, dpiX, dpiY, PixelFormats.Pbgra32);
            rtb.Render(_visualRoot);
            rtb.Freeze();

            Point winOrigin = _visualRoot.PointToScreen(new Point(0, 0));
            Point winDip = toDip.Transform(winOrigin);
            double wLeft = winDip.X - monLeft;
            double wTop = winDip.Y - monTop;
            double wRight = wLeft + _visualRoot.ActualWidth;
            double wBot = wTop + _visualRoot.ActualHeight;

            double targetX = Math.Max(60, Math.Min(monW - 60, (wLeft + wRight) * 0.5));
            double targetY = Math.Max(monH - 48, wBotRight.Y - monTop);

            MeshGeometry3D mesh = new MeshGeometry3D();
            Point3DCollection positions = new Point3DCollection((COLS + 1) * (ROWS + 1));
            PointCollection uvs = new PointCollection((COLS + 1) * (ROWS + 1));
            for (int r = 0; r <= ROWS; r++)
            {
                double v = (double)r / ROWS;
                for (int c = 0; c <= COLS; c++)
                {
                    double u = (double)c / COLS;
                    positions.Add(new Point3D(0, 0, 0));
                    uvs.Add(new Point(u, v));
                }
            }
            for (int r = 0; r < ROWS; r++)
            {
                for (int c = 0; c < COLS; c++)
                {
                    int tl = r * (COLS + 1) + c;
                    int tr = tl + 1;
                    int bl = tl + (COLS + 1);
                    int br = bl + 1;
                    mesh.TriangleIndices.Add(tl); mesh.TriangleIndices.Add(bl); mesh.TriangleIndices.Add(br);
                    mesh.TriangleIndices.Add(tl); mesh.TriangleIndices.Add(br); mesh.TriangleIndices.Add(tr);
                }
            }
            mesh.Positions = positions;
            mesh.TextureCoordinates = uvs;

            ImageBrush brush = new ImageBrush(rtb);
            RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
            DiffuseMaterial mat = new DiffuseMaterial(brush);
            mat.AmbientColor = Colors.White;
            GeometryModel3D model = new GeometryModel3D(mesh, mat);
            Model3DGroup grp = new Model3DGroup();
            grp.Children.Add(new AmbientLight(Colors.White));
            grp.Children.Add(model);

            Viewport3D vp = new Viewport3D();
            vp.Camera = new OrthographicCamera(new Point3D(monW * 0.5, -monH * 0.5, 100), new Vector3D(0, 0, -1), new Vector3D(0, 1, 0), monW);
            vp.Children.Add(new ModelVisual3D { Content = grp });

            Window overlay = new Window
            {
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ShowInTaskbar = false,
                ShowActivated = false,
                Topmost = true,
                IsHitTestVisible = false,
                Left = monLeft,
                Top = monTop,
                Width = monW,
                Height = monH,
                Content = vp
            };
            overlay.SourceInitialized += delegate
            {
                IntPtr oh = new WindowInteropHelper(overlay).Handle;
                int ex = GetWindowLong(oh, GWL_EXSTYLE);
                SetWindowLong(oh, GWL_EXSTYLE, ex | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW);
            };

            UpdateFunnelMesh(mesh, minimize ? 0.0 : 1.0, wLeft, wTop, wRight, wBot, targetX, targetY);
            _animating = true;
            overlay.Show();
            _win.Opacity = 0;

            Stopwatch sw = Stopwatch.StartNew();
            EventHandler tick = null;
            tick = delegate
            {
                double raw = sw.Elapsed.TotalMilliseconds / durationMs;
                if (raw >= 1.0)
                {
                    CompositionTarget.Rendering -= tick;
                    sw.Stop();
                    _animating = false;
                    if (!minimize) _win.Opacity = 1;
                    try { overlay.Close(); } catch { }
                    if (onDone != null)
                    {
                        if (minimize) onDone();
                        else _win.Dispatcher.BeginInvoke(new Action(onDone), System.Windows.Threading.DispatcherPriority.Loaded);
                    }
                    return;
                }
                double t = minimize ? raw : (1.0 - EaseOutCubic(raw));
                UpdateFunnelMesh(mesh, t, wLeft, wTop, wRight, wBot, targetX, targetY);
                vp.Opacity = t > 0.85 ? Math.Max(0.0, 1.0 - (t - 0.85) / 0.15) : 1.0;
            };
            CompositionTarget.Rendering += tick;
        }

        private static void UpdateFunnelMesh(MeshGeometry3D mesh, double t,
            double wLeft, double wTop, double wRight, double wBot, double targetX, double targetY)
        {
            double pinch = EaseOutCubic(Math.Min(1.0, t * 1.45));
            double slide = EaseInOutCubic(Math.Max(0.0, (t - 0.12) / 0.88));
            double topY = Lerp(wTop, targetY - 12.0, Math.Pow(slide, 1.65));
            double botY = Lerp(wBot, targetY, Math.Pow(slide, 0.85));

            Point3DCollection pts = mesh.Positions;
            int idx = 0;
            for (int r = 0; r <= ROWS; r++)
            {
                double v = (double)r / ROWS;
                double sCurve = v * v * (3.0 - 2.0 * v);
                double rowPinch = Math.Min(1.0, pinch * (0.18 + 0.82 * sCurve) + Math.Pow(slide, 1.5) * 0.96);
                double rowLeft = Lerp(wLeft, targetX - 18.0, rowPinch);
                double rowRight = Lerp(wRight, targetX + 18.0, rowPinch);
                double y = Lerp(topY, botY, v);

                for (int c = 0; c <= COLS; c++)
                {
                    double u = (double)c / COLS;
                    pts[idx++] = new Point3D(Lerp(rowLeft, rowRight, u), -y, 0);
                }
            }
        }

        private static double Lerp(double a, double b, double t) { return a + (b - a) * t; }
        private static double EaseOutCubic(double t) { double k = 1.0 - t; return 1.0 - k * k * k; }
        private static double EaseInOutCubic(double t) { return t < 0.5 ? 4.0 * t * t * t : 1.0 - Math.Pow(-2.0 * t + 2.0, 3.0) * 0.5; }
    }
}
