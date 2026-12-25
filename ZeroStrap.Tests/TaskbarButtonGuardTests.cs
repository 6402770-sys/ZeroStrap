using System;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Shell;
using System.Windows.Threading;

using Xunit;

using ZeroStrap.UI.Utility;

namespace ZeroStrap.Tests
{
    /// <summary>
    /// Replaces the TaskbarList COM class, for this process only, with one whose HrInit fails like the real one does when the
    /// taskbar in charge has no task band, then sends the message that made WPF throw during a launch.
    /// </summary>
    public class TaskbarButtonGuardTests
    {
        private const int S_OK = 0;
        private const int E_NOTIMPL = unchecked((int)0x80004001);

        [Fact]
        public void WithoutGuard_BrokenTaskbar_ThrowsFromWpf()
        {
            Assert.IsType<NotImplementedException>(SendButtonCreated(E_NOTIMPL, guarded: false, out _));
        }

        [Fact]
        public void WithGuard_BrokenTaskbar_DoesNotThrow()
        {
            Assert.Null(SendButtonCreated(E_NOTIMPL, guarded: true, out int initCalls));
            Assert.Equal(1, initCalls); // only the guard's own check: WPF never got the message
        }

        [Fact]
        public void WithGuard_WorkingTaskbar_StillReachesWpf()
        {
            Assert.Null(SendButtonCreated(S_OK, guarded: true, out int initCalls));
            Assert.Equal(2, initCalls); // the guard's check, then WPF's own
        }

        /// <summary>Shows a window with a TaskbarItemInfo, sends it TaskbarButtonCreated and returns what reached the dispatcher.</summary>
        private static Exception? SendButtonCreated(int hrInit, bool guarded, out int initCalls)
        {
            Exception? unhandled = null;
            ExceptionDispatchInfo? failure = null;
            int calls = 0;

            var thread = new Thread(() =>
            {
                try
                {
                    Dispatcher.CurrentDispatcher.UnhandledException += (_, e) =>
                    {
                        unhandled = e.Exception;
                        e.Handled = true;
                    };

                    // Off screen, and without a real taskbar button so that only the message sent below counts.
                    var window = new Window
                    {
                        Left = -10000, Top = -10000, Width = 100, Height = 100,
                        WindowStartupLocation = WindowStartupLocation.Manual,
                        ShowActivated = false, ShowInTaskbar = false,
                        TaskbarItemInfo = new TaskbarItemInfo { ProgressState = TaskbarItemProgressState.Indeterminate }
                    };

                    if (guarded)
                        window.SourceInitialized += (_, _) => TaskbarButtonGuard.Attach(window);

                    window.Show();

                    using (var taskbar = new FakeTaskbarList(hrInit))
                    {
                        SendMessage(new WindowInteropHelper(window).Handle, RegisterWindowMessage("TaskbarButtonCreated"), IntPtr.Zero, IntPtr.Zero);
                        calls = taskbar.InitCalls;
                    }

                    window.Close();
                }
                catch (Exception ex)
                {
                    failure = ExceptionDispatchInfo.Capture(ex);
                }
                finally
                {
                    Dispatcher.CurrentDispatcher.InvokeShutdown();
                }
            });

            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            failure?.Throw();

            initCalls = calls;
            return unhandled;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int RegisterWindowMessage(string lpString);

        [DllImport("user32.dll", EntryPoint = "SendMessageW")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        /// <summary>
        /// The object is a hand-made vtable: the runtime would unwrap a managed one, and the cast to WPF's private ITaskbarList would fail.
        /// </summary>
        private sealed class FakeTaskbarList : IDisposable
        {
            private const int SlotCount = 21; // IUnknown + ITaskbarList..ITaskbarList3
            private static readonly Guid Clsid = new("56fdf344-fd6d-11d0-958a-006097c9a090");

            [UnmanagedFunctionPointer(CallingConvention.StdCall)]
            private delegate int QueryInterfaceFn(IntPtr self, ref Guid iid, out IntPtr ppv);

            [UnmanagedFunctionPointer(CallingConvention.StdCall)]
            private delegate int SelfFn(IntPtr self);

            [ComImport, Guid("00000001-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            private interface IClassFactory
            {
                [PreserveSig] int CreateInstance(IntPtr outer, ref Guid iid, out IntPtr ppv);
                [PreserveSig] int LockServer(bool fLock);
            }

            [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
            private sealed class Factory : IClassFactory
            {
                private readonly IntPtr _instance;
                public Factory(IntPtr instance) => _instance = instance;
                public int CreateInstance(IntPtr outer, ref Guid iid, out IntPtr ppv) { ppv = _instance; return S_OK; }
                public int LockServer(bool fLock) => S_OK;
            }

            [DllImport("ole32.dll", PreserveSig = false)]
            private static extern void CoRegisterClassObject(ref Guid clsid, [MarshalAs(UnmanagedType.IUnknown)] object factory, int context, int flags, out int cookie);

            [DllImport("ole32.dll")]
            private static extern int CoRevokeClassObject(int cookie);

            private readonly Delegate[] _slots = new Delegate[SlotCount]; // keeps the thunks alive
            private readonly int _cookie;

            public int InitCalls { get; private set; }

            public FakeTaskbarList(int hrInit)
            {
                _slots[0] = new QueryInterfaceFn((IntPtr self, ref Guid iid, out IntPtr ppv) =>
                {
                    string id = iid.ToString();
                    bool known = id is "00000000-0000-0000-c000-000000000046" // IUnknown
                        or "56fdf342-fd6d-11d0-958a-006097c9a090"             // ITaskbarList
                        or "602d4995-b13a-429b-a66e-1935e44f4317"             // ITaskbarList2
                        or "ea1afb91-9e28-4b86-90e9-9e9f8a5eefaf";            // ITaskbarList3
                    ppv = known ? self : IntPtr.Zero;
                    return known ? S_OK : unchecked((int)0x80004002);
                });
                _slots[1] = new SelfFn(_ => 2);
                _slots[2] = new SelfFn(_ => 1);
                _slots[3] = new SelfFn(_ => { InitCalls++; return hrInit; });

                for (int i = 4; i < SlotCount; i++)
                    _slots[i] = new SelfFn(_ => S_OK);

                // Never freed: the runtime may release the wrapper after the test.
                IntPtr table = Marshal.AllocHGlobal(IntPtr.Size * SlotCount);
                for (int i = 0; i < SlotCount; i++)
                    Marshal.WriteIntPtr(table, i * IntPtr.Size, Marshal.GetFunctionPointerForDelegate(_slots[i]));

                IntPtr instance = Marshal.AllocHGlobal(IntPtr.Size);
                Marshal.WriteIntPtr(instance, table);
                GCHandle.Alloc(_slots);

                Guid clsid = Clsid;
                CoRegisterClassObject(ref clsid, new Factory(instance), 1 /* CLSCTX_INPROC_SERVER */, 1 /* REGCLS_MULTIPLEUSE */, out _cookie);
            }

            public void Dispose() => CoRevokeClassObject(_cookie);
        }
    }
}
