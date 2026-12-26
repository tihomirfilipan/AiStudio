using System.Windows.Forms;

namespace AgOpenGPS
{
    public partial class FormYes : Form
    {
        public FormYes(string messageStr)
        {
            InitializeComponent();

            lblMessage2.Text = messageStr;
        }

        protected override void OnLoad(System.EventArgs e)
        {
            base.OnLoad(e);
            Helpers.MessagePlace.Center(this);
        }
    }
}