using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace AgOpenGPS.Helpers
{
    /// <summary>
    /// Where messages are shown: next to the button that was pressed, otherwise in the upper middle of the main window. Always
    /// inside the main window, also when that covers only a part of the screen or is on another screen.
    /// </summary>
    public sealed class MessagePlace : IMessageFilter
    {
        private const int WM_LBUTTONUP = 0x202;
        private const int ClickTime = 1500;
        private const int Gap = 8;

        private static Rectangle button;
        private static int buttonSince;

        private MessagePlace() { }

        public static void Watch() => Application.AddMessageFilter(new MessagePlace());

        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != WM_LBUTTONUP) return false;
            button = Rectangle.Empty;
            buttonSince = Environment.TickCount;
            Control c = Control.FromHandle(m.HWnd);
            if (c is ButtonBase) button = c.RectangleToScreen(c.ClientRectangle);
            else if (c is ToolStrip strip)
            {
                ToolStripItem item = strip.GetItemAt(strip.PointToClient(Cursor.Position));
                if (item != null) button = strip.RectangleToScreen(item.Bounds);
            }
            return false;
        }

        private static Rectangle Area()
        {
            Form main = Application.OpenForms.OfType<FormGPS>().FirstOrDefault();
            if (main == null || !main.Visible || main.WindowState == FormWindowState.Minimized) return Rectangle.Empty;
            return Rectangle.Intersect(main.Bounds, Screen.FromControl(main).WorkingArea);
        }

        /// <summary>A message that goes away by itself.</summary>
        public static void Place(Form form)
        {
            Rectangle area = Area();
            if (area.IsEmpty) return;
            bool isClicked = !button.IsEmpty && area.IntersectsWith(button) && unchecked(Environment.TickCount - buttonSince) < ClickTime;
            Point at = isClicked ? NextTo(button, form.Size, area) : new Point(area.Left + (area.Width - form.Width) / 2, area.Top + 60);
            form.Location = Inside(at, form.Size, area);
        }

        /// <summary>A question or another window that waits for an answer.</summary>
        public static void Center(Form form)
        {
            Rectangle area = Area();
            if (area.IsEmpty) return;
            Rectangle screen = Screen.FromRectangle(area).WorkingArea;
            form.Location = Inside(new Point(area.Left + (area.Width - form.Width) / 2, area.Top + (area.Height - form.Height) / 2), form.Size, screen);
        }

        /// <summary>Beside a button at the left or right edge, above or below the others; the button is not covered when there is room.</summary>
        public static Point NextTo(Rectangle button, Size size, Rectangle area)
        {
            int middleX = button.Left + button.Width / 2, middleY = button.Top + button.Height / 2;
            var right = new Point(button.Right + Gap, middleY - size.Height / 2);
            var left = new Point(button.Left - Gap - size.Width, right.Y);
            var above = new Point(middleX - size.Width / 2, button.Top - Gap - size.Height);
            var below = new Point(above.X, button.Bottom + Gap);
            bool isLeft = middleX < area.Left + area.Width / 5, isRight = middleX > area.Right - area.Width / 5;
            Point[] places = isLeft ? new[] { right, above, below, left }
                : isRight ? new[] { left, above, below, right }
                : new[] { above, below, right, left };
            foreach (Point p in places)
            {
                Point at = Inside(p, size, area);
                if (!new Rectangle(at, size).IntersectsWith(button)) return at;
            }
            return Inside(places[0], size, area);
        }

        private static Point Inside(Point p, Size size, Rectangle area) =>
            new Point(Math.Max(area.Left, Math.Min(p.X, area.Right - size.Width)), Math.Max(area.Top, Math.Min(p.Y, area.Bottom - size.Height)));
    }
}
