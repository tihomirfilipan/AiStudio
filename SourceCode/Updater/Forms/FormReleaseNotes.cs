using System;
using System.Drawing;
using System.Windows.Forms;

namespace AgOpenGPS.Updater.Forms
{
    /// <summary>
    /// Dialog for displaying release notes.
    /// </summary>
    public partial class FormReleaseNotes : Form
    {
        public FormReleaseNotes()
        {
            InitializeComponent();
            Text = Lang.T("Release Notes", "Što je novo");
            btnClose.Text = Lang.T("Close", "Zatvori");
        }

        /// <summary>
        /// Shows release notes in a dialog.
        /// </summary>
        public static void ShowReleaseNotes(Form parent, string title, string version, string releaseNotes)
        {
            using (var dialog = new FormReleaseNotes())
            {
                dialog.Text = title;
                dialog.lblTitle.Text = Lang.T($"Release Notes - {version}", $"Što je novo – {version}");
                // the text box breaks lines only at \r\n
                dialog.txtNotes.Text = !string.IsNullOrEmpty(releaseNotes) ? releaseNotes.Replace("\r\n", "\n").Replace("\n", "\r\n") : Lang.T("No release notes available.", "Nema opisa izdanja.");
                dialog.StartPosition = FormStartPosition.CenterParent;

                if (parent != null && !parent.IsDisposed)
                    dialog.ShowDialog(parent);
                else
                    dialog.ShowDialog();
            }
        }

        private void BtnClose_Click(object sender, EventArgs e)
        {
            this.Close();
        }
    }
}
