using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace ZeroStrap.UI.Utility
{
    /// <summary>
    /// Keeps a window with a <see cref="System.Windows.Shell.TaskbarItemInfo"/> alive when the taskbar refuses ITaskbarList.
    /// On "TaskbarButtonCreated" WPF calls ITaskbarList.HrInit() and throws if it fails, which it does (E_NOTIMPL) while the
    /// Shell_TrayWnd in charge has no task band, e.g. with a third-party taskbar. Losing the progress bar on the taskbar
    /// button is harmless; the unhandled exception opened the error dialog in the middle of a launch.
    /// </summary>
    internal static class TaskbarButtonGuard
    {
        private static readonly int WM_TASKBARBUTTONCREATED = RegisterWindowMessage("TaskbarButtonCreated");

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int RegisterWindowMessage(string lpString);

        /// <summary>
        /// Call from OnSourceInitialized. HwndSource runs the last added hook first, so this one sees the message before WPF's own.
        /// </summary>
        public static void Attach(Window window)
        {
            if (PresentationSource.FromVisual(window) is HwndSource source)
                source.AddHook(Hook);
        }

        private static IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            // The message is sent again if the taskbar restarts, so the progress comes back once the taskbar works.
            if (msg == WM_TASKBARBUTTONCREATED && !TaskbarProgress.IsAvailable(out int hresult))
            {
                App.Logger.WriteLine("TaskbarButtonGuard::Hook", $"Taskbar unavailable (0x{hresult:X8}), skipping the taskbar button progress");
                handled = true;
            }

            return IntPtr.Zero;
        }
    }
}
