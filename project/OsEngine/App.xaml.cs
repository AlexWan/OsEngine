using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;

namespace OsEngine
{
    /// <summary>
    /// Логика взаимодействия для App.xaml
    /// </summary>
    public partial class App
    {
        public static App app;

        protected override void OnStartup(StartupEventArgs e)
        {
            System.IO.Directory.SetCurrentDirectory(AppDomain.CurrentDomain.BaseDirectory);

            // bug-20261012-005: страховка фазы старта. Первой строкой тела (C4): ниже может бросить,
            // ServerMaster-лог ещё не активирован, оконного состояния и Reboot нет — рутин самостоятельный
            Logging.StartupCrashGuard.Attach();

            // BUG-0202: дефолтный WinForms ThreadExceptionDialog сам падает в GDI+ MeasureString на
            // разметке текста исключения (#331), первичная ошибка теряется. CatchException переводит
            // необработанные WinForms-исключения в Application.ThreadException (хендлер в MainWindow).
            try
            { // чужой код мог создать Forms-контекст раньше: режим не выставлен — не роняем старт
                System.Windows.Forms.Application.SetUnhandledExceptionMode(System.Windows.Forms.UnhandledExceptionMode.CatchException);
            }
            catch (Exception error)
            {
                Logging.StartupCrashGuard.LogStartup("SetUnhandledExceptionMode failed. " + error);
            }

            app = this;

            // завершением управляем сами (Kill/Shutdown); авто-завершение по последнему окну
            // ломало закрытие MainWindow (Application.DoShutdown по закрывающемуся окну)
            ShutdownMode = ShutdownMode.OnExplicitShutdown;

            try
            {
                Themes.ThemeManager.Apply(Themes.ThemeManager.Load());
            }
            catch (Exception error)
            { // битая тема — не молчаливая смерть: отчёт+лог и однократный fallback на тему по умолчанию.
              // Load() повторно не дёргаем (R5); у Apply уже есть внутренний fallback на DefaultTheme
                Logging.StartupCrashGuard.SendStartupReport("Theme apply failed, fallback to default.", " UI ", error);

                try
                {
                    Themes.ThemeManager.Apply(Themes.ThemeManager.DefaultTheme);
                }
                catch (Exception error2)
                { // второй провал: только лог, старт без темы
                    Logging.StartupCrashGuard.LogStartup("Theme fallback failed. " + error2);
                }
            }

            base.OnActivated(e);
        }

        void IconMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount > 1)
                sender.ForWindowFromTemplate(w => SystemCommands.CloseWindow(w));
        }

        void IconMouseUp(object sender, MouseButtonEventArgs e)
        {
            var element = sender as FrameworkElement;
            if (element != null)
            {
                var point = element.PointToScreen(new Point(element.ActualWidth / 2, element.ActualHeight));
                sender.ForWindowFromTemplate(w => SystemCommands.ShowSystemMenu(w, point));
            }
        }

        void WindowLoaded(object sender, RoutedEventArgs e)
        {
            Window w = (Window)sender;
            w.StateChanged += WindowStateChanged;

            // защита от отрицательных размеров окна: при minimize/restore/maximize WPF WindowChrome
            // может построить отрицательный normal/restore Rect (ArgumentException "Ширина и высота
            // не должны быть отрицательными"); клампим размеры в WndProc до неотрицательных
            HwndSource source = (HwndSource)PresentationSource.FromVisual(w);

            if (source != null)
            {
                IntPtr handle = source.Handle;

                // добавляем хук идемпотентно и снимаем ровно тот же экземпляр делегата
                if (_hookedHandles.Add(handle))
                {
                    source.AddHook(_windowSizeGuardHook);
                }

                w.Closed += (s, args) =>
                {
                    try
                    {
                        WindowPlacementGuard.ForgetLastKnownGood(handle);

                        if (_hookedHandles.Remove(handle))
                        {
                            source.RemoveHook(_windowSizeGuardHook);
                        }
                    }
                    catch
                    {
                        // ignore
                    }
                };
            }
        }

        private const int WM_WINDOWPOSCHANGING = 0x0046;
        private const int WM_WINDOWPOSCHANGED = 0x0047;
        private const int WM_GETMINMAXINFO = 0x0024;

        private static readonly HashSet<IntPtr> _hookedHandles = new HashSet<IntPtr>();

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WINDOWPOS
        {
            public IntPtr hwnd;
            public IntPtr hwndInsertAfter;
            public int x;
            public int y;
            public int cx;
            public int cy;
            public uint flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MINMAXINFO
        {
            public POINT ptReserved;
            public POINT ptMaxSize;
            public POINT ptMaxPosition;
            public POINT ptMinTrackSize;
            public POINT ptMaxTrackSize;
        }

        private static readonly HwndSourceHook _windowSizeGuardHook = WindowSizeGuardHook;

        private static IntPtr WindowSizeGuardHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            // быстрый выход для нецелевых сообщений: хук висит почти на всех окнах
            if (msg != WM_WINDOWPOSCHANGING
                && msg != WM_WINDOWPOSCHANGED
                && msg != WM_GETMINMAXINFO)
            {
                return IntPtr.Zero;
            }

            try
            {
                if (msg == WM_WINDOWPOSCHANGING)
                {
                    // CHANGING is the last synchronous step before the WM_SIZE whose WPF handler reads placement
                    WindowPlacementGuard.RepairIfDegenerate(hwnd);

                    WINDOWPOS pos = Marshal.PtrToStructure<WINDOWPOS>(lParam);

                    if (pos.cx < 0
                        || pos.cy < 0)
                    {
                        if (pos.cx < 0) pos.cx = 0;
                        if (pos.cy < 0) pos.cy = 0;

                        Marshal.StructureToPtr(pos, lParam, false);
                    }
                }
                else if (msg == WM_WINDOWPOSCHANGED)
                {
                    WindowPlacementGuard.UpdateLastKnownGood(hwnd);
                }
                else // WM_GETMINMAXINFO
                {
                    MINMAXINFO info = Marshal.PtrToStructure<MINMAXINFO>(lParam);

                    bool changed = false;

                    // ptMinTrackSize floors at 1px so a drag cannot park a zero-size normal rect in the OS placement
                    // ptMaxSize/ptMaxTrackSize stay untouched: zero would break maximize and stretching
                    // ptMaxPosition stays untouched: negative coordinates are valid on left monitors
                    if (info.ptMinTrackSize.X < 1) { info.ptMinTrackSize.X = 1; changed = true; }
                    if (info.ptMinTrackSize.Y < 1) { info.ptMinTrackSize.Y = 1; changed = true; }

                    if (changed)
                    {
                        Marshal.StructureToPtr(info, lParam, false);
                    }
                }
            }
            catch
            {
                // защитный хук не должен ломать обработку сообщений
            }

            // write-back сделан через StructureToPtr; сообщение НЕ помечаем обработанным,
            // чтобы DefWindowProc продолжил обработку
            return IntPtr.Zero;
        }

        private static class WindowPlacementGuard
        {
            private const uint SW_HIDE = 0;
            private const uint SW_SHOWNORMAL = 1;

            [StructLayout(LayoutKind.Sequential)]
            private struct RECT
            {
                public int Left;
                public int Top;
                public int Right;
                public int Bottom;
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct WINDOWPLACEMENT
            {
                public uint length;
                public uint flags;
                public uint showCmd;
                public POINT ptMinPosition;
                public POINT ptMaxPosition;
                public RECT rcNormalPosition;
            }

            [DllImport("user32.dll")]
            private static extern bool GetWindowPlacement(IntPtr hWnd, ref WINDOWPLACEMENT lpwndpl);

            [DllImport("user32.dll", SetLastError = true)]
            private static extern bool SetWindowPlacement(IntPtr hWnd, [In] ref WINDOWPLACEMENT lpwndpl);

            [DllImport("user32.dll")]
            private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

            [DllImport("user32.dll")]
            private static extern bool IsWindowVisible(IntPtr hWnd);

            private static readonly object _lkgLock = new object();

            private static readonly Dictionary<IntPtr, RECT> _lastKnownGood = new Dictionary<IntPtr, RECT>();

            private static bool _repairInProgress;

            private static bool _logged;

            // Strict inversion only: WPF Rect tolerates zero width/height, those stay outside the gate
            private static bool IsDegenerate(RECT r)
            {
                return r.Right < r.Left
                    || r.Bottom < r.Top;
            }

            // Cache and repair-source health is stricter than the gate: zero rects must not poison either
            private static bool IsHealthy(RECT r)
            {
                return r.Right - r.Left > 0
                    && r.Bottom - r.Top > 0;
            }

            // Repairs an inverted rcNormalPosition so the WPF WM_SIZE reader never builds a negative Rect
            internal static void RepairIfDegenerate(IntPtr hwnd)
            {
                if (_repairInProgress)
                {
                    return;
                }

                _repairInProgress = true;
                try
                {
                    WINDOWPLACEMENT wp = new WINDOWPLACEMENT();
                    wp.length = (uint)Marshal.SizeOf(typeof(WINDOWPLACEMENT));

                    if (!GetWindowPlacement(hwnd, ref wp))
                    {
                        return;
                    }

                    if (!IsDegenerate(wp.rcNormalPosition))
                    {
                        return;
                    }

                    wp.rcNormalPosition = BuildRepairRect(hwnd);
                    wp.length = (uint)Marshal.SizeOf(typeof(WINDOWPLACEMENT));

                    // A hidden window still reports SW_SHOWNORMAL and SW_SHOW* would wake it, so mirror WPF and hide
                    if (!IsWindowVisible(hwnd))
                    {
                        wp.showCmd = SW_HIDE;
                    }

                    // OS placement anchors to work-area origin for non-tool windows, to monitor screen origin for tool windows
                    bool repaired = SetWindowPlacement(hwnd, ref wp);

                    if (repaired)
                    {
                        LogOnce("repaired inverted rcNormalPosition on hwnd " + hwnd + " to ("
                            + wp.rcNormalPosition.Left + "," + wp.rcNormalPosition.Top + ","
                            + wp.rcNormalPosition.Right + "," + wp.rcNormalPosition.Bottom + ")");
                    }
                    else
                    {
                        LogOnce("repair not applied on hwnd " + hwnd + ", SetWindowPlacement failed, lastError="
                            + Marshal.GetLastWin32Error());
                    }
                }
                catch (Exception error)
                {
                    // the guard must never break message processing
                    LogOnce("repair failed: " + error);
                }
                finally
                {
                    _repairInProgress = false;
                }
            }

            // Feeds the cache from healthy normal-state placements; the repair chain reads it first
            internal static void UpdateLastKnownGood(IntPtr hwnd)
            {
                try
                {
                    WINDOWPLACEMENT wp = new WINDOWPLACEMENT();
                    wp.length = (uint)Marshal.SizeOf(typeof(WINDOWPLACEMENT));

                    if (!GetWindowPlacement(hwnd, ref wp))
                    {
                        return;
                    }

                    if (wp.showCmd != SW_SHOWNORMAL)
                    {
                        return;
                    }

                    if (!IsHealthy(wp.rcNormalPosition))
                    {
                        return;
                    }

                    lock (_lkgLock)
                    {
                        _lastKnownGood[hwnd] = wp.rcNormalPosition;
                    }
                }
                catch (Exception error)
                {
                    LogOnce("LKG update failed: " + error);
                }
            }

            internal static void ForgetLastKnownGood(IntPtr hwnd)
            {
                lock (_lkgLock)
                {
                    _lastKnownGood.Remove(hwnd);
                }
            }

            // LKG and window rect give the last real screen rect, the work-area fallback centers a fresh size
            private static RECT BuildRepairRect(IntPtr hwnd)
            {
                RECT cached;
                lock (_lkgLock)
                {
                    if (_lastKnownGood.TryGetValue(hwnd, out cached) && IsHealthy(cached))
                    {
                        return cached;
                    }
                }

                RECT windowRect;
                if (IsWindowVisible(hwnd)
                    && GetWindowRect(hwnd, out windowRect)
                    && IsHealthy(windowRect)
                    && windowRect.Left != -32000
                    && windowRect.Top != -32000)
                {
                    return windowRect;
                }

                System.Drawing.Rectangle workArea = System.Windows.Forms.Screen.FromHandle(hwnd).WorkingArea;
                int width = Math.Min(1024, workArea.Width);
                int height = Math.Min(768, workArea.Height);
                int left = workArea.Left + (workArea.Width - width) / 2;
                int top = workArea.Top + (workArea.Height - height) / 2;
                return new RECT { Left = left, Top = top, Right = left + width, Bottom = top + height };
            }

            private static void LogOnce(string text)
            {
                if (_logged)
                {
                    return;
                }

                _logged = true;
                Logging.StartupCrashGuard.LogStartup("WindowPlacementGuard: " + text);
            }
        }

        void WindowStateChanged(object sender, EventArgs e)
        {
            var w = ((Window)sender);
            var handle = w.GetWindowHandle();
            var containerBorder = (Border)w.Template.FindName("PART_Container", w);

            if (w.WindowState == WindowState.Maximized)
            {
                // Make sure window doesn't overlap with the taskbar.
                var screen = System.Windows.Forms.Screen.FromHandle(handle);

                containerBorder.Padding = new Thickness(
                    SystemParameters.WorkArea.Left + 7,
                    SystemParameters.WorkArea.Top + 7,
                    (SystemParameters.PrimaryScreenWidth - SystemParameters.WorkArea.Right) + 7,
                    (SystemParameters.PrimaryScreenHeight - SystemParameters.WorkArea.Bottom) + 5);

            }
            else
            {
                containerBorder.Padding = new Thickness(0, 0, 0, 0);
            }
        }

        void CloseButtonClick(object sender, RoutedEventArgs e)
        {
            sender.ForWindowFromTemplate(w => SystemCommands.CloseWindow(w));
        }

        void MinButtonClick(object sender, RoutedEventArgs e)
        {

            sender.ForWindowFromTemplate(w => SystemCommands.MinimizeWindow(w));
        }

        void MaxButtonClick(object sender, RoutedEventArgs e)
        {
            sender.ForWindowFromTemplate(w =>
            {
                if (w.WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(w);
                else SystemCommands.MaximizeWindow(w);
            });
        }
    }

    internal static class LocalExtensions
    {
        public static void ForWindowFromTemplate(this object templateFrameworkElement, Action<Window> action)
        {
            Window window = ((FrameworkElement)templateFrameworkElement).TemplatedParent as Window;
            if (window != null) action(window);
        }

        public static IntPtr GetWindowHandle(this Window window)
        {
            WindowInteropHelper helper = new WindowInteropHelper(window);
            return helper.Handle;
        }
    }
}
