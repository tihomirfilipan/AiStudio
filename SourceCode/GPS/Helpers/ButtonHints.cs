using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AgOpenGPS.Helpers
{
    /// <summary>Name and short description of a button, and the place of the button on the screen.</summary>
    public sealed class ButtonHint
    {
        public string Title, Text;
        public Rectangle Bounds;
        public Action Held;      // what holding it does; the description is then only for the mouse
    }

    /// <summary>
    /// Shows a short description when the mouse rests on a button or a finger is held on it. Releasing the finger (or the
    /// mouse button) after the description came up does not press the button.
    /// </summary>
    public sealed class ButtonHints : IMessageFilter, IDisposable
    {
        private const int WM_MOUSEMOVE = 0x0200, WM_LBUTTONDOWN = 0x0201, WM_LBUTTONUP = 0x0202, WM_LBUTTONDBLCLK = 0x0203,
            WM_RBUTTONDOWN = 0x0204, WM_RBUTTONUP = 0x0205, WM_MOUSEWHEEL = 0x020A,
            WM_POINTERUPDATE = 0x0245, WM_POINTERDOWN = 0x0246, WM_POINTERUP = 0x0247;
        private const int HoverTime = 700, HoldTime = 700, StayTime = 2500, LongestTime = 10000, FingerSlip = 30;

        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] private static extern IntPtr GetMessageExtraInfo();

        private readonly Func<Control, Point, ButtonHint> find;
        private readonly Timer timer = new Timer { Interval = 100 };
        private readonly HintWindow window = new HintWindow();

        private ButtonHint hover, held;        // the button under the mouse, the button being pressed
        private Point lastMouse, heldAt;
        private long hoverSince, heldSince, shownSince, hideAt, ignoreUntil = -1;   // ms, see Now
        private bool isPressed, isFinger, isMouseDownSent, isShownByHold, isShown;

        /// <param name="find">gives the description for a control and a point on the screen, null if there is none</param>
        public ButtonHints(Func<Control, Point, ButtonHint> find)
        {
            this.find = find;
            timer.Tick += (s, e) => Check();
        }

        private static readonly Stopwatch Clock = Stopwatch.StartNew();
        private static long Now => Clock.ElapsedMilliseconds;
        private static bool Passed(long time) => Now >= time;

        public bool PreFilterMessage(ref Message m)
        {
            switch (m.Msg)
            {
                case WM_POINTERDOWN:
                    Press(m.HWnd, PointOf(m.LParam), true);
                    break;

                case WM_POINTERUPDATE:
                    if (isPressed && isFinger && Far(PointOf(m.LParam), heldAt)) EndHold();
                    break;

                case WM_POINTERUP:
                    if (!isPressed || !isFinger) break;
                    // the mouse messages Windows makes from this touch come after it
                    if (isShownByHold && !isMouseDownSent) ignoreUntil = Now + 500;
                    if (!isMouseDownSent) Release();
                    break;

                case WM_LBUTTONDOWN:
                case WM_LBUTTONDBLCLK:
                case WM_RBUTTONDOWN:
                    if (!Passed(ignoreUntil)) return true;
                    if (m.Msg == WM_RBUTTONDOWN) { Hide(); break; }
                    if (isPressed && isFinger) isMouseDownSent = true;
                    else Press(m.HWnd, Cursor.Position, false);
                    break;

                case WM_RBUTTONUP:
                    if (!Passed(ignoreUntil)) return true;
                    break;

                case WM_LBUTTONUP:
                    if (!Passed(ignoreUntil)) return true;
                    if (!isPressed) break;
                    bool cancel = isShownByHold;
                    Release();
                    if (!cancel) break;
                    // released far outside: the button comes up without a click
                    SendMessage(m.HWnd, WM_LBUTTONUP, IntPtr.Zero, new IntPtr(unchecked((int)0x8AD08AD0)));
                    return true;

                case WM_MOUSEMOVE:
                    MouseMoved(m.HWnd);
                    break;

                case WM_MOUSEWHEEL:
                    Hide();
                    break;
            }
            return false;
        }

        private static Point PointOf(IntPtr lParam)
        {
            int v = unchecked((int)lParam.ToInt64());
            return new Point((short)(v & 0xFFFF), (short)((v >> 16) & 0xFFFF));
        }

        private static bool Far(Point a, Point b) => Math.Abs(a.X - b.X) > FingerSlip || Math.Abs(a.Y - b.Y) > FingerSlip;

        // a mouse message Windows made from a touch or a pen
        private static bool IsFromTouch => (unchecked((uint)GetMessageExtraInfo().ToInt64()) & 0xFFFFFF00) == 0xFF515700;

        private ButtonHint Find(IntPtr hWnd, Point screen)
        {
            Control c = Control.FromHandle(hWnd);
            if (c == null || c.IsDisposed) return null;
            // a button that is off passes its messages on to the panel it is on
            for (Control child; !(c is ToolStrip) && (child = c.GetChildAtPoint(c.PointToClient(screen), GetChildAtPointSkip.Invisible)) != null;) c = child;
            return find(c, screen);
        }

        private void Press(IntPtr hWnd, Point at, bool finger)
        {
            Hide();
            hover = null;
            held = Find(hWnd, at);
            // buttons that repeat while they are held are not stopped by a description
            if (held != null && !finger && Control.FromHandle(hWnd) is AgLibrary.Controls.RepeatButton) held = null;
            heldAt = at;
            heldSince = Now;
            isPressed = held != null;
            isFinger = finger;
            isMouseDownSent = false;
            if (isPressed) timer.Start();
        }

        // finger or mouse button lifted: the description stays a little longer, so it can be read
        private void Release()
        {
            if (isShownByHold) hideAt = Now + StayTime;
            EndHold();
        }

        private void EndHold()
        {
            isPressed = isShownByHold = isMouseDownSent = false;
            held = null;
        }

        private void MouseMoved(IntPtr hWnd)
        {
            Point at = Cursor.Position;
            if (at == lastMouse) return;
            lastMouse = at;
            if (IsFromTouch) return;
            if (isPressed)
            {
                if (!isFinger && Far(at, heldAt)) EndHold();
                return;
            }

            if (isShown && hover != null && hover.Bounds.Contains(at)) return;
            ButtonHint found = Find(hWnd, at);
            if (isShown && (found != null || hover != null)) Hide();
            hover = found;
            hoverSince = Now;
            if (hover != null) timer.Start();
        }

        private void Check()
        {
            if (isPressed && !isShownByHold && Passed(heldSince + HoldTime))
            {
                if (isFinger || (Control.MouseButtons & MouseButtons.Left) != 0) 
                {
                    isShownByHold = true;
                    if (held.Held == null) Show(held); else held.Held();
                }
                else EndHold();
            }
            else if (!isPressed && hover != null)
            {
                if (!hover.Bounds.Contains(Cursor.Position)) { hover = null; Hide(); }
                else if (!isShown && Passed(hoverSince + HoverTime)) Show(hover);
            }
            else if (!isPressed && isShown && Passed(hideAt)) Hide();

            if (isShown && Passed(shownSince + LongestTime)) { hover = null; Hide(); }
            if (!isPressed && hover == null && !isShown) timer.Stop();
        }

        private void Show(ButtonHint hint)
        {
            isShown = true;
            shownSince = Now;
            hideAt = Now + StayTime;
            window.ShowFor(hint);
        }

        private void Hide()
        {
            if (!isShown) return;
            isShown = false;
            window.Hide();
        }

        public void Dispose()
        {
            timer.Dispose();
            window.Dispose();
        }

        // Dark card with the name and the description, beside the button. It never takes the focus or a click.
        private sealed class HintWindow : Form
        {
            private readonly Font titleFont = new Font("Segoe UI", 13F, FontStyle.Bold), textFont = new Font("Segoe UI", 12F);
            private const int Pad = 12, TextWidth = 300;
            private ButtonHint hint;

            public HintWindow()
            {
                Name = "ButtonHintWindow";
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                StartPosition = FormStartPosition.Manual;
                AutoScaleMode = AutoScaleMode.None;
                BackColor = Color.FromArgb(22, 30, 44);
                DoubleBuffered = true;
            }

            protected override bool ShowWithoutActivation => true;

            protected override CreateParams CreateParams
            {
                get
                {
                    CreateParams p = base.CreateParams;
                    p.ExStyle |= 0x08000000 | 0x00000080 | 0x00000008;   // no activate, tool window, topmost
                    return p;
                }
            }

            protected override void WndProc(ref Message m)
            {
                base.WndProc(ref m);
                if (m.Msg == 0x0084) m.Result = new IntPtr(-1);   // hit test: clicks go through to what is below
            }

            public void ShowFor(ButtonHint h)
            {
                hint = h;
                Size title = TextRenderer.MeasureText(h.Title, titleFont, new Size(TextWidth, 0), TextFormatFlags.WordBreak);
                Size text = TextRenderer.MeasureText(h.Text, textFont, new Size(TextWidth, 0), TextFormatFlags.WordBreak);
                var size = new Size(Math.Max(title.Width, text.Width) + 2 * Pad, title.Height + 4 + text.Height + 2 * Pad);

                // beside the button, towards the middle of the program window, so that the finger does not cover it
                Rectangle b = h.Bounds, area = Screen.FromRectangle(b).WorkingArea;
                Form main = Application.OpenForms.Count > 0 ? Application.OpenForms[0] : null;
                Rectangle around = main != null && main.WindowState != FormWindowState.Minimized && main.Bounds.Contains(b.Location) ? main.Bounds : area;
                int cx = b.Left + b.Width / 2, cy = b.Top + b.Height / 2, x, y;
                if (cx < around.Left + 180) { x = b.Right + 12; y = cy - size.Height / 2; }
                else if (cx > around.Right - 180) { x = b.Left - 12 - size.Width; y = cy - size.Height / 2; }
                else { x = cx - size.Width / 2; y = cy > around.Top + around.Height / 2 ? b.Top - 12 - size.Height : b.Bottom + 12; }
                x = Math.Max(area.Left + 4, Math.Min(area.Right - size.Width - 4, x));
                y = Math.Max(area.Top + 4, Math.Min(area.Bottom - size.Height - 4, y));

                Bounds = new Rectangle(x, y, size.Width, size.Height);
                Region old = Region;
                using (GraphicsPath path = Rounded(size, 10)) Region = new Region(path);
                old?.Dispose();
                if (!Visible) Show();
                Invalidate();
                Update();
            }

            private static GraphicsPath Rounded(Size s, int r)
            {
                var path = new GraphicsPath();
                path.AddArc(0, 0, 2 * r, 2 * r, 180, 90);
                path.AddArc(s.Width - 2 * r - 1, 0, 2 * r, 2 * r, 270, 90);
                path.AddArc(s.Width - 2 * r - 1, s.Height - 2 * r - 1, 2 * r, 2 * r, 0, 90);
                path.AddArc(0, s.Height - 2 * r - 1, 2 * r, 2 * r, 90, 90);
                path.CloseFigure();
                return path;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                if (hint == null) return;
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (var pen = new Pen(Color.FromArgb(104, 176, 255), 3F))
                using (GraphicsPath path = Rounded(Size, 10)) e.Graphics.DrawPath(pen, path);
                int w = Width - 2 * Pad;
                Size title = TextRenderer.MeasureText(hint.Title, titleFont, new Size(TextWidth, 0), TextFormatFlags.WordBreak);
                TextRenderer.DrawText(e.Graphics, hint.Title, titleFont, new Rectangle(Pad, Pad, w, title.Height), Color.White, TextFormatFlags.WordBreak);
                TextRenderer.DrawText(e.Graphics, hint.Text, textFont, new Rectangle(Pad, Pad + title.Height + 4, w, Height - 2 * Pad - title.Height - 4),
                    Color.FromArgb(205, 214, 228), TextFormatFlags.WordBreak);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) { titleFont.Dispose(); textFont.Dispose(); }
                base.Dispose(disposing);
            }
        }
    }
}
