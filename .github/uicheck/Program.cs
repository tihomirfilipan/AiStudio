using AgOpenGPS;
using AgOpenGPS.Properties;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

static class UiCheck
{
    const BindingFlags All = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static FormGPS f;
    static int step;
    static void Log(string s) => File.AppendAllText("uicheck.log", s + Environment.NewLine);
    static object Get(string n) => typeof(FormGPS).GetField(n, All).GetValue(f);
    static void Set(string n, object v) => typeof(FormGPS).GetField(n, All).SetValue(f, v);
    static object Call(string n, params object[] a) => typeof(FormGPS).GetMethod(n, All).Invoke(f, a);
    static void Click(string n) { var b = (Button)Get(n); Log("click " + n + " visible " + b.Visible + " enabled " + b.Enabled); b.PerformClick(); }

    static void Shot(string name)
    {
        using (var b = new Bitmap(f.Width, f.Height))
        {
            using (var g = Graphics.FromImage(b)) g.CopyFromScreen(f.Location, Point.Empty, f.Size);
            var q = new EncoderParameters(1); q.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 72L);
            b.Save("shot_" + name + ".jpg", ImageCodecInfo.GetImageEncoders().First(c => c.MimeType == "image/jpeg"), q);
        }
        Log("shot " + name + " " + f.Size + " open: " + string.Join(", ", Application.OpenForms.Cast<Form>().Select(x => x.Name)));
        foreach (string n in new[] { "oglMain", "panelLeft", "panelRight", "panelBottom", "panelSim", "topInfoBar", "lblCurrentField", "panelControlBox", "btnSection1Man", "btnLeftMenu" })
        {
            var c = (Control)Get(n); Log("  " + n + " " + c.Bounds + " " + c.Visible);
        }
    }

    static void Later(string name)
    {
        var t = new Timer { Interval = 2000 };
        t.Tick += (s, e) => { t.Dispose(); Shot(name); };
        t.Start();
    }

    [STAThread]
    static void Main()
    {
        Application.ThreadException += (s, e) => Log("THREAD " + e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (s, e) => Log("UNHANDLED " + e.ExceptionObject);
        try
        {
            RegistrySettings.Load();
            VehicleSettings.Default.Save("DefaultVehicle");
            RegistrySettings.Save(RegKeys.vehicleProfileName, "DefaultVehicle");
            ToolSettings.Default.setVehicle_numSections = 9;
            ToolSettings.Default.Save("DefaultTool");
            RegistrySettings.Save(RegKeys.toolProfileName, "DefaultTool");
            RegistrySettings.Save(RegKeys.language, "hr");
            RegistrySettings.Load();
            Settings.Default.setDisplay_isTermsAccepted = true;
            Settings.Default.setDisplay_isAutoStartAgIO = false;
            Settings.Default.setMenu_isSimulatorOn = true;
            Settings.Default.setWindow_Maximized = false;
            Settings.Default.setWindow_Location = new Point(0, 0);
            Settings.Default.setWindow_Size = new Size(1920, 1080);
            System.Threading.Thread.CurrentThread.CurrentUICulture = new System.Globalization.CultureInfo("hr");
            Application.EnableVisualStyles();
            f = new FormGPS();
            var t = new Timer { Interval = 6000 };
            t.Tick += (s, e) =>
            {
                try { Step(); } catch (Exception x) { Log("STEP " + step + " " + x); }
                step++;
            };
            t.Start();
            Application.Run(f);
        }
        catch (Exception x) { Log("MAIN " + x); }
    }

    static void Step()
    {
        switch (step)
        {
            case 0: f.WindowState = FormWindowState.Normal; f.Bounds = new Rectangle(0, 0, 1920, 1080); Call("FormGPS_ResizeEnd", f, EventArgs.Empty); break;
            case 1: Shot("1_nofield"); break;
            case 2:
                f.currentFieldDirectory = "Test";
                Directory.CreateDirectory(Path.Combine(RegistrySettings.fieldsDirectory, "Test"));
                f.JobNew();
                double e = f.pivotAxlePos.easting, n = f.pivotAxlePos.northing;
                var b = new CBoundaryList();
                double[][] c = { new double[] { -60, -40 }, new double[] { -50, 260 }, new double[] { 70, 230 }, new double[] { 60, -40 } };
                for (int i = 0; i < 4; i++)
                    for (int k = 0; k < 100; k++)
                        b.fenceLine.Add(new vec3(e + c[i][0] + (c[(i + 1) % 4][0] - c[i][0]) * k / 100.0, n + c[i][1] + (c[(i + 1) % 4][1] - c[i][1]) * k / 100.0, 0));
                b.CalculateFenceArea(0); b.FixFenceLine(0);
                f.bnd.bndList.Add(b); f.bnd.BuildTurnLines();
                f.trk.gArr.Add(new CTrk { name = "AB 0", mode = TrackMode.AB, heading = 0, isVisible = true, ptA = new vec2(e, n), ptB = new vec2(e, n + 100), endPtA = new vec2(e, n - 1000), endPtB = new vec2(e, n + 1000) });
                f.trk.idx = 0;
                f.PanelUpdateRightAndBottom();
                f.sim.stepDistance = 0.08;
                break;
            case 3: Click("btnSectionMasterAuto"); Click("btnAutoSteer"); Click("btnAutoYouTurn"); break;
            case 4: Shot("2_field"); Click("btnLeftMenu"); break;
            case 5: Shot("3_leftmenu"); Click("btnLeftMenu"); f.Size = new Size(1024, 768); Call("FormGPS_ResizeEnd", f, EventArgs.Empty); Click("btnTrack"); Later("4_small"); break;
            case 6: f.isPanelBottomHidden = true; Call("PanelsAndOGLSize"); break;
            case 7: Shot("5_hidden"); break;
            default: Environment.Exit(0); break;
        }
    }
}
