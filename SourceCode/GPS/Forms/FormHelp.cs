using System;
using System.Diagnostics;
using System.Windows.Forms;
using AgOpenGPS.Core.Translations;
using AgOpenGPS.Helpers;

namespace AgOpenGPS
{
    public partial class FormHelp : Form
    {
        private const string DiscourseUrl = "https://discourse.agopengps.com";
        private const string YouTubeUrl = "https://www.youtube.com/@AgOpenGPS";

        private readonly FormGPS mf;

        public FormHelp(FormGPS callingForm)
        {
            mf = callingForm;
            InitializeComponent();
        }

        private void FormHelp_Load(object sender, EventArgs e)
        {
            // Translation
            Text = gStr.gsHelp;
            buttonGitHub.Text = gStr.gsCheckForUpdates;
            buttonDiscourse.Text = gStr.gsDiscourseForum;
            buttonYouTube.Text = gStr.gsYouTubeTutorials;
            buttonClose.Text = gStr.gsClose;
            labelVersion.Text = FormGPS.T("Version ", "Verzija ") + Program.SemVer;

            if (!ScreenHelper.IsOnScreen(Bounds))
            {
                Top = 0;
                Left = 0;
            }
        }

        private void buttonGitHub_Click(object sender, EventArgs e)
        {
            Close();
            mf.StartUpdater();
        }

        private void buttonDiscourse_Click(object sender, EventArgs e)
        {
            Process.Start(DiscourseUrl);
        }

        private void buttonYouTube_Click(object sender, EventArgs e)
        {
            Process.Start(YouTubeUrl);
        }
    }
}