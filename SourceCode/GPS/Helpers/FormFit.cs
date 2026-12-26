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
                        FormExit.Add(form);
                        Rectangle area = Screen.FromControl(form).WorkingArea;
                        if (form.Width > area.Width || form.Height > area.Height) Fit(form, area);
                    }
                }
                finally { isBusy = false; }
            };
        }

        public static void Fit(Form form, Rectangle area)
        {
            form.MinimumSize = Size.Empty;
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
        }

        private static Image Smaller(Image image, float k) =>
            new Bitmap(image, Math.Max(1, (int)(image.Width * k)), Math.Max(1, (int)(image.Height * k)));
    }
}
