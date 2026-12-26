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

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern void mouse_event(int f, int x, int y, int d, IntPtr i);
    // the pointer is moved from another thread, because a window move has its own message loop
    static void Drag(string what, Point a, Point b)
    {
        Point before = f.Location; bool was = f.WindowState == FormWindowState.Maximized;
        new System.Threading.Thread(() =>
        {
            Cursor.Position = a; System.Threading.Thread.Sleep(100); mouse_event(2, 0, 0, 0, IntPtr.Zero);
            for (int i = 1; i <= 20; i++) { System.Threading.Thread.Sleep(30); Cursor.Position = new Point(a.X + (b.X - a.X) * i / 20, a.Y + (b.Y - a.Y) * i / 20); mouse_event(1, 1, 0, 0, IntPtr.Zero); }
            System.Threading.Thread.Sleep(100); mouse_event(4, 0, 0, 0, IntPtr.Zero); System.Threading.Thread.Sleep(500);
            f.BeginInvoke(new Action(() => Log("shot drag " + what + " max " + was + " " + before + " -> " + f.Bounds + " " + f.WindowState + " free " + f.isFreeView + " view " + Get("freeE") + " " + Get("freeN") + " vehicle " + f.pivotAxlePos.easting + " forms " + Application.OpenForms.Count)));
        }).Start();
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct PT { public int X, Y; }
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct RC { public int L, T, R, B; }
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct PI { public int type; public uint id, frame, flags; public IntPtr dev, hwnd; public PT px, hi, pxr, hir; public uint time, hist; public int input; public uint keys; public ulong perf; public int button; }
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct TI { public PI p; public uint flags, mask; public RC c, cr; public uint orient, press; }
    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)] static extern bool InitializeTouchInjection(uint n, uint mode);
    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)] static extern bool InjectTouchInput(uint n, TI[] t);
    static bool Touch(Point a, uint flags)
    {
        var t = new TI[1]; t[0].p.type = 2; t[0].p.flags = flags; t[0].p.px = new PT { X = a.X, Y = a.Y }; t[0].mask = 7; t[0].orient = 90; t[0].press = 32000;
        t[0].c = new RC { L = a.X - 2, T = a.Y - 2, R = a.X + 2, B = a.Y + 2 };
        bool ok = InjectTouchInput(1, t); if (!ok) Log("shot touch error " + System.Runtime.InteropServices.Marshal.GetLastWin32Error()); return ok;
    }
    static void Wait(int ms) => System.Threading.Thread.Sleep(ms);
    static object Ui(Func<object> a) => f.Invoke(a);
    static Point At(string n) => (Point)Ui(() => { var c = (Control)Get(n); return c.PointToScreen(new Point(c.Width / 2, c.Height / 2)); });
    static string State() => (string)Ui(() => "hint " + Application.OpenForms.Cast<Form>().Any(x => x.Name == "ButtonHintWindow" && x.Visible) + " menu " + Get("isLeftMenuOpen") + " contour " + f.ct.isContourBtnOn + " speed " + f.sim.stepDistance);
    static void Move(Point a) { Cursor.Position = new Point(a.X - 6, a.Y); mouse_event(1, 3, 0, 0, IntPtr.Zero); Wait(60); mouse_event(1, 3, 0, 0, IntPtr.Zero); }
    static void See(string n) { Ui(() => { Shot(n); return null; }); }
    static string Fs() => (string)Ui(() => "job " + f.isJobStarted + " area " + f.fd.workedAreaTotal.ToString("F1") + " patches " + f.triStrip.Sum(x => x.patchList.Count) + " bnd " + f.bnd.bndList.Count + " rec " + f.recPath.recList.Count + " steer " + f.isBtnAutoSteerOn);
    static void Answer(string shot, DialogResult r)
    {
        Wait(1500); See(shot);
        Ui(() => { var d = Application.OpenForms.Cast<Form>().Last(x => x.Modal); Log("shot dialog " + d.Name); d.DialogResult = r; return null; });
        Wait(2500);
    }
    static void Work() { Ui(() => { f.sim.stepDistance = 0.4; Click("btnSectionMasterManual"); return null; }); Wait(6000); Ui(() => { f.sim.stepDistance = 0; return null; }); Wait(500); }
    static string Bg(string from) { string l = AgLibrary.Logging.Log.sbEvents.ToString(); foreach (string x in l.Split('\r')) if (x.Contains("AutoRouter") && !seen.Contains(x)) seen.Add(x); return string.Join(" | ", seen); }
    static readonly List<string> seen = new List<string>();
    static string Bs() => "planned " + ((HashSet<string>)Get("backgroundPlanned")).Count + " idle " + Get("backgroundIdleSeconds") + " worker " + (Get("backgroundWorker") != null) + " failed " + Get("backgroundPlansFailed");
    static string Sim() => (string)Ui(() => "timer " + f.timerSim.Enabled + " panel " + ((Control)Get("panelSim")).Visible + " mark " + ((ToolStripMenuItem)Get("simulatorOnToolStripMenuItem")).Checked + " setting " + Settings.Default.setMenu_isSimulatorOn + " steer " + f.isBtnAutoSteerOn + " manual " + f.manualBtnState + " job " + f.isJobStarted);
    static void Hints()
    {
        try
        {
            string root = RegistrySettings.fieldsDirectory, d = Path.Combine(root, "Test");
            Ui(() => { Call("FileCreateField"); Call("FileSaveBoundary"); return null; });
            // a second field near by, a third one far away
            foreach (string n in new[] { "Test2", "Daleko" }) { Directory.CreateDirectory(Path.Combine(root, n)); foreach (string x in new[] { "Field.txt", "Boundary.txt" }) File.Copy(Path.Combine(d, x), Path.Combine(root, n, x), true); }
            string far = Path.Combine(root, "Daleko", "Field.txt"); var l = File.ReadAllLines(far).ToList(); int k = l.FindIndex(x => x.StartsWith("StartFix")); l[k + 1] = "10.5,20.5"; File.WriteAllLines(far, l);
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            string b2 = Path.Combine(root, "Test2", "Boundary.txt"); File.WriteAllLines(b2, File.ReadAllLines(b2).Select(x => { var p = x.Split(','); if (p.Length < 3) return x; p[0] = (double.Parse(p[0], inv) * 1.2 + 300).ToString("F3", inv); return string.Join(",", p); }));
            Ui(() => { Call("RestartBackgroundPlans"); return null; }); Log("shot sim before " + Sim());
            for (int i = 0; i < 75; i++) { Wait(1000); Ui(() => Bg("")); if (i % 10 == 9) Log("shot state " + Ui(() => Bs())); if (((HashSet<string>)Get("backgroundPlanned")).Count > 1) break; }
            Wait(1500); Log("shot planned " + Ui(() => Bg("")) + " " + Bs());
            f.BeginInvoke(new Action(() => Click("btnAutoRouter"))); Wait(8000); See("r_window"); Wait(15000); Ui(() => { SendKeys.SendWait(""); return null; }); See("r_window2"); Log("shot " + Bs());
            Ui(() => { Application.OpenForms.Cast<Form>().Last(x => x.Modal).DialogResult = DialogResult.Cancel; return null; }); Wait(1000);
            // closed at once: no error message
            f.BeginInvoke(new Action(() => Click("btnAutoRouter"))); Wait(700); Ui(() => { Application.OpenForms.Cast<Form>().Last(x => x.Modal).DialogResult = DialogResult.Cancel; return null; }); Wait(1500); Log("shot quick close, modal " + Ui(() => Application.OpenForms.Cast<Form>().Count(x => x.Modal)));
            // steering stops the background work, afterwards it goes on
            Work(); Ui(() => { Set("isBtnAutoSteerOn", true); return null; }); Wait(2500); Log("shot steering, idle seconds " + Get("backgroundIdleSeconds") + " worker " + (Get("backgroundWorker") != null)); Ui(() => { Set("isBtnAutoSteerOn", false); return null; });
            Wait(30000); Log("shot again " + Ui(() => Bg("")));
            Ui(() => { Click("btnSectionMasterManual"); return null; }); See("s_on");
            var item = (ToolStripMenuItem)Get("simulatorOnToolStripMenuItem");
            Ui(() => { item.PerformClick(); return null; }); Wait(1500); See("s_off"); Log("shot sim off " + Sim());
            Ui(() => { item.PerformClick(); return null; }); Wait(300); Log("shot sim on refused " + Sim()); Wait(3500);
            f.BeginInvoke(new Action(() => Click("btnFieldClose"))); Wait(5000); Log("shot closed " + Sim());
            // the same parcel once more, moved by 2 m, and in a folder with many parcels
            Directory.CreateDirectory(Path.Combine(root, "Kopija")); Directory.CreateDirectory(Path.Combine(root, "Zbirka"));
            var b = File.ReadAllLines(Path.Combine(d, "Boundary.txt")).ToList(); b = b.Take(b.FindIndex(x => x.Split(',').Length > 2) + int.Parse(b[b.FindIndex(x => x.Split(',').Length > 2) - 1])).ToList();
            Func<double, IEnumerable<string>> mv = m => b.Skip(1).Select(x => { var p = x.Split(','); if (p.Length < 3) return x; p[0] = (double.Parse(p[0], inv) + m).ToString("F3", inv); return string.Join(",", p); });
            File.WriteAllLines(Path.Combine(root, "Kopija", "Boundary.txt"), new[] { b[0] }.Concat(mv(2))); File.SetLastWriteTimeUtc(Path.Combine(root, "Kopija", "Boundary.txt"), new DateTime(2020, 1, 1));
            File.WriteAllLines(Path.Combine(root, "Zbirka", "Boundary.txt"), new[] { b[0] }.Concat(Enumerable.Range(0, 7).SelectMany(m => mv(3 - m * 250))));
            foreach (string n in new[] { "Kopija", "Zbirka" }) File.Copy(Path.Combine(d, "Field.txt"), Path.Combine(root, n, "Field.txt"), true);
            var rs = (System.Collections.IEnumerable)typeof(FormGPS).GetMethod("ReadSavedFields", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { root, null });
            foreach (object o in rs) Log("shot outline " + o.GetType().GetField("Name").GetValue(o) + " rings " + ((System.Collections.ICollection)o.GetType().GetField("RingsWgs").GetValue(o)).Count);
            Ui(() => { item.PerformClick(); return null; }); Wait(6000); See("s_again"); Log("shot sim on again " + Sim());
            // the state from before: mark gone, simulator running, no field open
            Ui(() => { item.Checked = false; item.PerformClick(); return null; }); Wait(1000); See("s_closedoff"); Log("shot sim off, no field " + Sim());
        }
        catch (Exception x) { Log("STEP hints " + x); }
        Environment.Exit(0);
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
            Settings.Default.setWindow_Maximized = true;
            Settings.Default.setWindow_Location = new Point(1500, 100);
            Settings.Default.setWindow_Size = new Size(1500, 900);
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
            case 0: Shot("0_start"); Log("shot start " + f.Bounds + " " + f.WindowState); f.WindowState = FormWindowState.Normal; f.Bounds = new Rectangle(0, 0, 1024, 768); Call("FormGPS_ResizeEnd", f, EventArgs.Empty); break;
            case 1:
                f.currentFieldDirectory = "Test";
                Directory.CreateDirectory(Path.Combine(RegistrySettings.fieldsDirectory, "Test"));
                f.JobNew();
                double e = f.pivotAxlePos.easting, n = f.pivotAxlePos.northing;
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                var b = new CBoundaryList();
                foreach (string l in File.ReadAllLines("bnd.txt")) { var p = l.Split(','); b.fenceLine.Add(new vec3(e + double.Parse(p[0], inv), n + double.Parse(p[1], inv), 0)); }
                b.CalculateFenceArea(0); b.FixFenceLine(0);
                f.bnd.bndList.Add(b); f.bnd.BuildTurnLines();
                string rec = string.Join("\r\n", File.ReadAllLines("rec.txt").Select((l, i) => { if (i < 2 || l == "") return l; var p = l.Split(','); p[0] = (e + double.Parse(p[0], inv)).ToString("F3", inv); p[1] = (n + double.Parse(p[1], inv)).ToString("F3", inv); return string.Join(",", p); }));
                Call("ApplyAutoRouterPlan", rec, "", "");
                f.camera.PitchInDegrees = 0;
                f.recPath.isFollowingRecPath = true; f.recPath.currentPositonIndex = 856;
                f.sim.stepDistance = 0;
                break;
            case 2: f.camera.PitchInDegrees = 0; new System.Threading.Thread(Hints).Start(); break;
            default: break;
        }
    }
}
// v3
// v2
// v3
// v4
// v5
