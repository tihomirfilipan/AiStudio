using AgLibrary.Logging;
using AgOpenGPS.Core.Translations;
using AgOpenGPS.Forms;
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace AgOpenGPS
{
    /// <summary>"Close the field" and "Delete the work": above the path buttons at the left edge, or in the bottom bar of the old layout.</summary>
    public partial class FormGPS
    {
        private Button btnFieldClose, btnDeleteApplied;

        private void AddFieldButtons()
        {
            btnDeleteApplied = FieldButton("btnDeleteApplied", Properties.Resources.TrashApplied);
            btnDeleteApplied.Click += toolStripAreYouSure_Click;    // asks before it deletes
            btnFieldClose = FieldButton("btnFieldClose", CrossedOut(btnJobMenu.Image ?? btnJobMenu.BackgroundImage ?? Properties.Resources.FileClose));
            btnFieldClose.Click += (s, e) => CloseFieldFromButton();
        }

        // The picture with a red cross over it
        private static Image CrossedOut(Image picture)
        {
            const int size = 48;
            var b = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                double k = Math.Min((double)size / picture.Width, (double)size / picture.Height);
                int w = (int)(picture.Width * k), h = (int)(picture.Height * k);
                g.DrawImage(picture, (size - w) / 2, (size - h) / 2, w, h);
                foreach (Pen pen in new[] { new Pen(Color.FromArgb(150, 12, 16, 24), 8F), new Pen(Color.FromArgb(238, 50, 42), 5F) })
                    using (pen)
                    {
                        pen.StartCap = pen.EndCap = LineCap.Round;
                        g.DrawLine(pen, 6, 6, size - 7, size - 7);
                        g.DrawLine(pen, size - 7, 6, 6, size - 7);
                    }
            }
            return b;
        }

        private Button FieldButton(string name, Image image)
        {
            var b = new Button
            {
                Name = name,
                Anchor = AnchorStyles.None,
                BackColor = Color.Transparent,
                FlatStyle = FlatStyle.Flat,
                Margin = new Padding(0),
                Size = btnTrack.Size,
                Image = new Bitmap(image, 48, 48),
                ImageAlign = ContentAlignment.MiddleCenter,
                UseVisualStyleBackColor = false
            };
            b.FlatAppearance.BorderSize = 0;
            panelBottom.Controls.Add(b);
            // the bar is filled from the right: the first ones are at the right end
            panelBottom.Controls.SetChildIndex(b, 0);
            return b;
        }

        /// <summary>Saves and closes the open field, like "Close" in the field menu.</summary>
        private async void CloseFieldFromButton()
        {
            if (!isJobStarted || !btnFieldClose.Enabled) return;

            foreach (string name in new[] { "FormGPSData", "FormFieldData", "FormEventViewer", "FormPan" })
                Application.OpenForms[name]?.Close();
            isPanFormVisible = false;
            if (OwnedForms.Any())
            {
                TimedMessageBox(2000, gStr.gsWindowsStillOpen, gStr.gsCloseAllWindowsFirst);
                return;
            }

            // a touch by mistake must not stop the steering
            if ((isBtnAutoSteerOn || recPath.isDrivingRecordedPath)
                && FormDialog.ShowQuestion(T("Close the field", "Zatvori polje"),
                    T("The tractor is being steered. Stop it and close the field?", "Traktor se vodi automatski. Zaustaviti vođenje i zatvoriti polje?")) != DialogResult.OK) return;

            btnFieldClose.Enabled = false;
            try
            {
                if (recPath.isDrivingRecordedPath) btnPathGoStop.PerformClick();
                if (isBtnAutoSteerOn) btnAutoSteer.PerformClick();
                if (Properties.Settings.Default.AgShareEnabled) AgShareSnapshot();
                await FileSaveEverythingBeforeClosingField();
            }
            catch (Exception ex)
            {
                Log.EventWriter("Closing the field: " + ex);
                TimedMessageBox(4000, T("Close the field", "Zatvori polje"), ex.Message);
            }
            finally { btnFieldClose.Enabled = true; }

            FieldMenuButtonEnableDisable(isJobStarted);
            trk.idx = -1;
            PanelUpdateRightAndBottom();
        }
    }
}
