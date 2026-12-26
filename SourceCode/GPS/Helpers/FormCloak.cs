using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AgOpenGPS.Helpers
{
    /// <summary>
    /// A window comes on the screen finished: until it has its size, the X and everything drawn in it, Windows keeps it out of
    /// sight. Without this it is seen large and white first, then black while it is made smaller.
    /// </summary>
    public static class FormCloak
    {
        private const int WH_CALLWNDPROC = 4, WM_SHOWWINDOW = 0x18, DWMWA_CLOAK = 13;
        private const uint RedrawNow = 0x1 | 0x4 | 0x80 | 0x100;   // invalidate, erase, all children, at once

        private delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);

        [DllImport("user32.dll")]
        private static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr module, uint thread);

        [DllImport("user32.dll")]
        private static extern bool UnhookWindowsHookEx(IntPtr hook);

        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr w, IntPtr l);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        [DllImport("user32.dll")]
        private static extern bool RedrawWindow(IntPtr window, IntPtr rect, IntPtr region, uint flags);

        private static readonly HashSet<Form> ready = new HashSet<Form>();
        private static readonly HashSet<Form> hidden = new HashSet<Form>();
        private static HookProc keep;   // Windows calls it, the garbage collector must not take it
        private static IntPtr hook;
        private static Form main;
        private static Action look;

        /// <param name="prepare">Gives the open windows their size and the X.</param>
        public static void Watch(Form mainForm, Action prepare)
        {
            main = mainForm;
            look = prepare;
            keep = Called;
            hook = SetWindowsHookEx(WH_CALLWNDPROC, keep, IntPtr.Zero, GetCurrentThreadId());
            main.FormClosed += (s, e) =>
            {
                if (hook != IntPtr.Zero) UnhookWindowsHookEx(hook);
                hook = IntPtr.Zero;
            };
        }

        private static IntPtr Called(int code, IntPtr w, IntPtr l)
        {
            // CWPSTRUCT: lParam, wParam, message, window
            if (code >= 0 && Marshal.ReadInt32(l, 2 * IntPtr.Size) == WM_SHOWWINDOW && Marshal.ReadIntPtr(l, IntPtr.Size) != IntPtr.Zero)
            {
                IntPtr window = Marshal.ReadIntPtr(l, 3 * IntPtr.Size);
                if (Control.FromHandle(window) is Form form) Hide(form, window);
            }
            return CallNextHookEx(hook, code, w, l);
        }

        private static void Hide(Form form, IntPtr window)
        {
            if (form == main || ready.Contains(form) || !form.TopLevel || FormExit.IsWithout(form) || !main.IsHandleCreated) return;
            if (!Cloak(window, true) || !hidden.Add(form)) return;
            form.Disposed += (s, e) =>
            {
                hidden.Remove(form);
                ready.Remove(form);
            };
            main.BeginInvoke(new Action(() => Show(form)));
        }

        private static void Show(Form form)
        {
            if (form.IsDisposed) return;
            try { look(); }
            finally
            {
                ready.Add(form);
                hidden.Remove(form);
                if (form.IsHandleCreated)
                {
                    RedrawWindow(form.Handle, IntPtr.Zero, IntPtr.Zero, RedrawNow);
                    Cloak(form.Handle, false);
                }
            }
        }

        private static bool Cloak(IntPtr window, bool on)
        {
            int value = on ? 1 : 0;
            return DwmSetWindowAttribute(window, DWMWA_CLOAK, ref value, sizeof(int)) == 0;
        }
    }
}
