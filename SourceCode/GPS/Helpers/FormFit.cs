using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace AgOpenGPS.Helpers
{
    /// <summary>
    /// A window that is bigger than the screen (small tablets, enlarged text in Windows) is made smaller as a whole, with its
    /// buttons and texts, so that its lower and right edges stay on the screen.
    /// </summary>
    public static class FormFit
    {
        private const float Smallest = 0.5f;

        // Without an own largest size Windows cuts a window to the size of the screen before it can be made smaller as a whole.
        public static readonly Size Unlimited = new Size(4000, 3000);

        private static readonly Dictionary<Form, float> fitted = new Dictionary<Form, float>();
        private static bool isBusy;

        /// <summary>Looks after every window that is opened from now on, except the main one.</summary>
        public static void Watch(Form main)
        {
            Application.Idle += (s, e) =>
            {
                if (isBusy || main.IsDisposed) return;
                isBusy = true;
                try
                {
                    foreach (Form form in Application.OpenForms.Cast<Form>().ToList())
                    {
                        if (form == main || !form.Visible || form.WindowState != FormWindowState.Normal) continue;
                        bool isNew = FormExit.Add(form);
                        Rectangle area = Screen.FromControl(form).WorkingArea;
                        if (form.Width > area.Width || form.Height > area.Height || (isNew && !area.Contains(form.Bounds))) Fit(form, area);
                    }
                }
                finally { isBusy = false; }
            };
        }

        public static void Fit(Form form, Rectangle area)
        {
            form.MinimumSize = Size.Empty;
            form.MaximumSize = Unlimited;
            Size border = form.Size - form.ClientSize;
            float k = Math.Min((float)(area.Width - border.Width) / form.ClientSize.Width, (float)(area.Height - border.Height) / form.ClientSize.Height);
            if (k < 1 && !HasBrowser(form))
            {
                k = Math.Max(Smallest, k);
                // the content is small already: only the window was made big again
                if (!fitted.TryGetValue(form, out float before)) form.Disposed += (s, e) => fitted.Remove(form);
                if (before > 0 && before < k + 0.01f) form.ClientSize = new Size((int)(form.ClientSize.Width * before), (int)(form.ClientSize.Height * before));
                else
                {
                    fitted[form] = before > 0 ? before * k : k;
                    Shrink(form, k);
                }
            }
            int width = Math.Min(form.Width, area.Width), height = Math.Min(form.Height, area.Height);
            form.Bounds = new Rectangle(Math.Max(area.Left, Math.Min(form.Left, area.Right - width)),
                Math.Max(area.Top, Math.Min(form.Top, area.Bottom - height)), width, height);
        }

        // a page in a browser arranges itself
        private static bool HasBrowser(Control c) => All(c).Any(x => x.GetType().Name == "WebView2");

        private static IEnumerable<Control> All(Control c)
        {
            yield return c;
            foreach (Control child in c.Controls)
                foreach (Control x in All(child)) yield return x;
        }

        private static void Shrink(Form form, float k)
        {
            List<Control> all = All(form).ToList();
            List<Font> fonts = all.Select(c => c.Font).ToList();
            List<Rectangle> places = all.Select(c => c.Bounds).ToList();
            form.SuspendLayout();
            foreach (ContainerControl c in all.OfType<ContainerControl>()) c.AutoScaleMode = AutoScaleMode.None;
            for (int i = 0; i < all.Count; i++)
            {
                Font f = fonts[i];
                all[i].Font = new Font(f.FontFamily, f.Size * k, f.Style, f.Unit, f.GdiCharSet);
                if (all[i] is ButtonBase button && button.Image != null) button.Image = Smaller(button.Image, k);
                else if (all[i] is Label label && label.Image != null) label.Image = Smaller(label.Image, k);
            }
            form.Scale(new SizeF(k, k));
            form.ResumeLayout(true);
            // pages and panels moved their content while they were made smaller: everything back to its place
            for (int i = 1; i < all.Count; i++)
            {
                Control c = all[i], parent = c.Parent;
                if (c.Dock != DockStyle.None || parent == null || parent is TabControl || parent is TableLayoutPanel || parent is FlowLayoutPanel || parent is SplitContainer) continue;
                Rectangle p = places[i];
                c.Bounds = new Rectangle((int)(p.X * k), (int)(p.Y * k), (int)Math.Ceiling(p.Width * k), (int)Math.Ceiling(p.Height * k));
            }
            foreach (TabControl tabs in all.OfType<TabControl>())
                if (tabs.SizeMode == TabSizeMode.Fixed) tabs.ItemSize = new Size(Math.Max(1, (int)(tabs.ItemSize.Width * k)), Math.Max(1, (int)(tabs.ItemSize.Height * k)));
            foreach (DataGridView grid in all.OfType<DataGridView>()) ShrinkTable(grid, k);
        }

        private static void ShrinkTable(DataGridView grid, float k)
        {
            Font head = grid.ColumnHeadersDefaultCellStyle.Font;
            if (head != null) grid.ColumnHeadersDefaultCellStyle.Font = new Font(head.FontFamily, head.Size * k, head.Style);
            foreach (DataGridViewColumn column in grid.Columns)
                if (column.InheritedAutoSizeMode == DataGridViewAutoSizeColumnMode.None) column.Width = Math.Max(column.MinimumWidth, (int)(column.Width * k));
            grid.RowTemplate.Height = Math.Max(12, (int)(grid.RowTemplate.Height * k));
            foreach (DataGridViewRow row in grid.Rows)
            {
                if (row.IsNewRow) continue;
                row.Height = Math.Max(12, (int)(row.Height * k));
                if (row.HasDefaultCellStyle && row.DefaultCellStyle.Font is Font f) row.DefaultCellStyle.Font = new Font(f.FontFamily, f.Size * k, f.Style);
            }
        }

        private static readonly Dictionary<ToolStripItem, Font> menuFonts = new Dictionary<ToolStripItem, Font>();

        /// <summary>A menu with more lines than fit on the screen gets smaller letters when it opens.</summary>
        public static void WatchMenu(ToolStripDropDownItem menu)
        {
            menu.DropDownOpening += (s, e) => FitMenu(menu, Screen.FromPoint(Cursor.Position).WorkingArea.Height - 8);
            foreach (ToolStripDropDownItem child in menu.DropDownItems.OfType<ToolStripDropDownItem>())
                if (child.HasDropDownItems) WatchMenu(child);
        }

        public static void FitMenu(ToolStripDropDownItem menu, int height)
        {
            List<ToolStripItem> items = menu.DropDownItems.Cast<ToolStripItem>().ToList();
            foreach (ToolStripItem item in items)
                if (!menuFonts.ContainsKey(item)) menuFonts[item] = item.Font;
            for (float k = 1; k > 0.39f; k -= 0.05f)
            {
                foreach (ToolStripItem item in items)
                {
                    Font f = menuFonts[item];
                    if (Math.Abs(item.Font.Size - f.Size * k) > 0.01f) item.Font = new Font(f.FontFamily, f.Size * k, f.Style, f.Unit, f.GdiCharSet);
                }
                if (items.Where(x => x.Available).Sum(x => x.GetPreferredSize(Size.Empty).Height + x.Margin.Vertical) + menu.DropDown.Padding.Vertical <= height) return;
            }
        }

        private static Image Smaller(Image image, float k) =>
            new Bitmap(image, Math.Max(1, (int)(image.Width * k)), Math.Max(1, (int)(image.Height * k)));
    }
}
