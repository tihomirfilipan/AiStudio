using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace AgOpenGPS.Helpers
{
    /// <summary>
    /// Gives a window without a title bar button the X at its upper right corner. The X does what the button for leaving in the
    /// window does, because many windows put things back or save in it.
    /// </summary>
    public static class FormExit
    {
        // buttons for leaving, the ones that leave without a change first (not btnPanCancel: it clears the map offset)
        private static readonly string[] exitNames =
        {
            "btnCancelMain", "btnCancel", "buttonCancel", "btnSerialCancel", "buttonRecordCancel", "btnReturn",
            "btnCancelChoose", "btnCancelKML", "btnExit", "btnClose", "buttonClose", "btnStop",
            "btnOK", "btnOk", "bntOK", "bthOK", "btnSerialOK", "buttonOK"
        };

        // windows where one of these names does more than leave: it closes the field, or takes the tram lines away
        private static readonly Dictionary<string, string> exitOf = new Dictionary<string, string>
        {
            { "FormJob", "btnDeleteAB" }, { "FormTram", "btnExit" }, { "FormTramLine", "btnSave" }
        };

        // no windows to work in: hints, messages that go away by themselves, values shown on the map
        private static readonly string[] without =
        {
            "ButtonHintWindow", "FormTimedMessage", "FormSaving", "FormFieldData", "FormGPSData", "FormTermsAndConditions"
        };

        private static readonly HashSet<Form> done = new HashSet<Form>();

        public static bool IsWithout(Form form) => without.Contains(form.Name) || without.Contains(form.GetType().Name);

        /// <returns>True when the window was not seen before.</returns>
        public static bool Add(Form form)
        {
            if (!done.Add(form)) return false;
            form.Disposed += (s, e) => done.Remove(form);
            bool isBare = form.FormBorderStyle == FormBorderStyle.None;
            if ((form.ControlBox && !isBare) || IsWithout(form)) return true;

            Size client = form.ClientSize;
            form.MinimumSize = Size.Empty;
            form.MaximumSize = FormFit.Unlimited;
            int top = form.PointToScreen(Point.Empty).Y;
            form.MinimizeBox = false;
            form.MaximizeBox = false;
            form.ShowIcon = false;
            // never empty: that makes Windows build the window anew, and a question on the screen then closes as cancelled
            if (isBare) form.Text = " ";
            // the title bar of a tool window is too low for a finger
            if (isBare || form.FormBorderStyle == FormBorderStyle.FixedToolWindow) form.FormBorderStyle = FormBorderStyle.FixedDialog;
            else if (form.FormBorderStyle == FormBorderStyle.SizableToolWindow) form.FormBorderStyle = FormBorderStyle.Sizable;
            form.ControlBox = true;
            FormFit.SetClient(form, client);
            // the content stays where it was, the title bar comes above it
            form.Top = Math.Max(Screen.FromControl(form).WorkingArea.Top, form.Top - (form.PointToScreen(Point.Empty).Y - top));
            new TitleBar(form);
            return true;
        }

        /// <summary>The visible button for leaving, null when there is none.</summary>
        public static Button ExitButton(Form form)
        {
            List<Button> buttons = Buttons(form).Where(b => b.Visible && b.Enabled).ToList();
            if (exitOf.TryGetValue(form.GetType().Name, out string own)) return buttons.Find(x => x.Name == own);
            foreach (string name in exitNames)
            {
                Button b = buttons.Find(x => x.Name == name);
                if (b != null) return b;
            }
            return buttons.Find(b => b.Name.StartsWith("btnCancel_", StringComparison.Ordinal))
                ?? buttons.Find(b => b.DialogResult == DialogResult.Cancel && !b.Name.Contains("TurnOff"));
        }

        private static IEnumerable<Button> Buttons(Control c)
        {
            foreach (Control child in c.Controls)
            {
                if (child is Button b) yield return b;
                foreach (Button x in Buttons(child)) yield return x;
            }
        }

        public static void Leave(Form form)
        {
            Button last = null;
            // a part of the window that is open (choose, name...) first, then the window itself
            for (int i = 0; i < 4 && !form.IsDisposed && form.Visible; i++)
            {
                Button b = ExitButton(form);
                if (b == null)
                {
                    if (form.Modal) form.DialogResult = DialogResult.Cancel;
                    form.Close();
                    return;
                }
                if (b == last || (form.Modal && form.DialogResult != DialogResult.None)) return;
                last = b;
                b.PerformClick();
                if (!form.Modal && !form.IsDisposed && b.DialogResult != DialogResult.None) form.Close();
            }
        }

        private class TitleBar : NativeWindow
        {
            private const int WM_NCDESTROY = 0x82, WM_SYSCOMMAND = 0x112, SC_CLOSE = 0xF060;
            private readonly Form form;

            public TitleBar(Form form)
            {
                this.form = form;
                AssignHandle(form.Handle);
                form.HandleCreated += (s, e) => { if (Handle != form.Handle) AssignHandle(form.Handle); };
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == WM_SYSCOMMAND && ((int)m.WParam.ToInt64() & 0xFFF0) == SC_CLOSE)
                {
                    form.BeginInvoke(new Action(() => Leave(form)));
                    return;
                }
                if (m.Msg == WM_NCDESTROY)
                {
                    base.WndProc(ref m);
                    ReleaseHandle();
                    return;
                }
                base.WndProc(ref m);
            }
        }
    }
}
