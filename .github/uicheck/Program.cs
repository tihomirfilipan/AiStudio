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
    static void Hints()
    {
        try
        {
            Ui(() => { double e = f.pivotAxlePos.easting - 0, n = f.pivotAxlePos.northing; var hd = f.bnd.bndList[0].hdLine; hd.Clear();
                var c = f.bnd.bndList[0].fenceLine; double me = c.Average(p => p.easting), mn = c.Average(p => p.northing);
                foreach (var p in c) hd.Add(new vec3(me + (p.easting - me) * 0.78, mn + (p.northing - mn) * 0.78, p.heading)); f.bnd.isHeadlandOn = true; return null; });
            foreach (int at in new[] { 47, 55, 62, 70, 76 })
            {
                Ui(() => { var l = f.recPath.recList; double de = f.pivotAxlePos.easting - l[at].easting, dn = f.pivotAxlePos.northing - l[at].northing;
                    foreach (var p in l) { p.easting += de; p.northing += dn; }
                    foreach (var q in f.bnd.bndList) foreach (var w in new[] { q.fenceLine, q.hdLine }) for (int k = 0; k < w.Count; k++) { var v = w[k]; w[k] = new vec3(v.easting + de, v.northing + dn, v.heading); }
                    f.recPath.isFollowingRecPath = true; f.recPath.currentPositonIndex = at; f.sim.headingTrue = l[at].heading; f.sim.stepDistance = 0; return null; });
                Wait(2000); See("t" + at);
            }
            f.BeginInvoke(new Action(() => new FormHelp(f).ShowDialog(f)));
            Wait(2500); See("help");
            Ui(() => { Application.OpenForms.Cast<Form>().Last(x => x.Modal).Close(); f.JobClose(); return null; });
            Wait(500); Ui(() => { f.GetType().GetMethod("StartUpdater", All).Invoke(f, null); return null; });
            Wait(12000); See("updater_old");
            foreach (var p in System.Diagnostics.Process.GetProcessesByName("AgOpenGPS.Updater")) p.Kill();
            Wait(1000);
            Directory.CreateDirectory("inst"); foreach (string x in Directory.GetFiles(".")) if (!x.Contains("shot") && !x.Contains("uicheck") && !x.Contains("mesa")) File.Copy(x, Path.Combine("inst", Path.GetFileName(x)), true);
            string inst = Path.GetFullPath("inst") + "\\"; Log("shot before " + new FileInfo(inst + "AgOpenGPS.Updater.exe").Length + " " + File.GetLastWriteTime(inst + "AgOpenGPS.exe"));
            var up = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(inst + "AgOpenGPS.Updater.exe", "--current-version 9.9.9") { UseShellExecute = false });
            Wait(9000); See("updater_current"); up.Kill(); Wait(500);
            // the update itself: service of the updater, on the copy
            var asm = Assembly.LoadFrom(inst + "AgOpenGPS.Updater.exe"); var st = asm.GetType("AgOpenGPS.Updater.Services.UpdateService"); dynamic sv = Activator.CreateInstance(st);
            var chk = sv.CheckForUpdate("0.1.1", false); chk.Wait(); var rel = chk.Result.Item2; Log("shot check " + chk.Result.Item1 + " " + chk.Result.Item3);
            var dl = sv.DownloadUpdate(rel, Path.GetFullPath("dl"), null); dl.Wait(); Log("shot download " + dl.Result.Item1 + " " + dl.Result.Item3);
            var ins = sv.InstallUpdateAsync((string)dl.Result.Item2, inst, "0.1.1", null); ins.Wait(); Log("shot install " + ins.Result.Item1 + " " + ((string)ins.Result.Item2).Replace("\n", " / "));
            Log("shot after " + new FileInfo(inst + "AgOpenGPS.Updater.exe").Length + " " + File.Exists(inst + "AgOpenGPS.Updater.exe.old") + " " + File.GetLastWriteTime(inst + "AgOpenGPS.exe") + " hr " + Directory.Exists(inst + "hr"));
            Environment.Exit(0);
        }
        catch (Exception x) { Log("STEP hints " + x); }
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
            case 3: case 4: case 5: case 6: case 7: case 8: case 9: case 10: case 11: case 12: break;
            default: if (step > 19) Environment.Exit(0); break;
        }
    }
}
// v3
// v2
// v3
// v7
// v9
