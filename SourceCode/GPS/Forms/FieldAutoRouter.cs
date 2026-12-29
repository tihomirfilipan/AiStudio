using AgLibrary.Logging;
using AgOpenGPS.AutoPlan;
using AgOpenGPS.Core.Translations;
using AgOpenGPS.Forms;
using AgOpenGPS.IO;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace AgOpenGPS
{
    /// <summary>
    /// The AutoRouter (Tools/AutoRouter/AutoRouter.html) inside the program: it gets the open field and
    /// the implement, its plan becomes the recorded path and its headlands the tracks uvratina1, 2 ...
    /// </summary>
    public partial class FormGPS
    {
        private Button btnAutoRouter;
        private Bitmap routerIconOn, routerIconOff;

        private void AddAutoRouter(int menuIndex)
        {
            var item = new ToolStripMenuItem
            {
                Font = recordedPathStripMenu.Font,
                Image = AutoPlanIcon(48, "R"),
                Name = "autoRouterStripMenu",
                Size = recordedPathStripMenu.Size,
                Text = "AutoRouter"
            };
            item.Click += (s, e) => OpenAutoRouter();
            toolStripBtnFieldTools.DropDownItems.Insert(menuIndex, item);

            btnAutoRouter = new Button
            {
                Name = "btnAutoRouter",
                Anchor = AnchorStyles.None,
                BackColor = Color.Transparent,
                FlatStyle = FlatStyle.Flat,
                Margin = new Padding(0),
                Size = btnTrack.Size,
                ImageAlign = ContentAlignment.MiddleCenter,
                UseVisualStyleBackColor = false
            };
            btnAutoRouter.FlatAppearance.BorderSize = 0;
            routerIconOn = AutoPlanIcon(48, "R");
            routerIconOff = GreyIcon(routerIconOn);
            btnAutoRouter.Image = routerIconOff;
            // grey: to the saved path, like the A button; in colour, or no path yet: a plan
            btnAutoRouter.Click += (s, e) => { if (IsAutoPathActive || !SwitchToPath()) OpenAutoRouter(); };
            panelBottom.Controls.Add(btnAutoRouter);
            panelBottom.Controls.SetChildIndex(btnAutoRouter, panelBottom.Controls.GetChildIndex(btnAutoPlan) + 1);

            AddFieldButtons();
            AddBackgroundPlans();
        }

        private DateTime coveredMapDrawn = DateTime.MinValue;

        /// <summary>Under the AutoRouter window the map is drawn once a second: its calculation gets the computer.</summary>
        private bool IsMapCovered()
        {
            if (!isAutoRouterOpen) return false;
            if ((DateTime.UtcNow - coveredMapDrawn).TotalSeconds < 1) return true;
            coveredMapDrawn = DateTime.UtcNow;
            return false;
        }

        private void OpenAutoRouter()
        {
            const string title = "AutoRouter";
            if (!isJobStarted)
            {
                TimedMessageBox(3000, gStr.gsFieldNotOpen, gStr.gsStartNewField);
                return;
            }
            if (bnd.bndList.Count == 0 || bnd.bndList[0].fenceLine.Count < 3)
            {
                FormDialog.Show(title, T("Create an outer field boundary first.", "Prvo napravite vanjsku među parcele."), DialogSeverity.Error);
                return;
            }
            if (bnd.bndList.Count > 1)
            {
                FormDialog.Show(title, T("Fields with inner boundaries are not supported yet.",
                    "Parcele s unutarnjim međama (prepreke) još nisu podržane."), DialogSeverity.Error);
                return;
            }
            if (recPath.isDrivingRecordedPath || recPath.isRecordOn)
            {
                FormDialog.Show(title, T("Stop the recorded path first.", "Prvo zaustavite snimljenu putanju."), DialogSeverity.Warning);
                return;
            }

            var field = new
            {
                type = "field",
                name = currentFieldDirectory,
                boundary = FenceText(bnd.bndList[0].fenceLine),
                note = Math.Abs(tool.offset) > 0.01 ? "bočni pomak priključka se ne uzima u obzir" : "",
                values = AutoRouterValues()
            };

            StopBackgroundPlans();
            StopOtherStart();
            isAutoRouterOpen = true;
            using (var form = new Forms.Field.FormAutoRouter(field))
            {
                DialogResult answer;
                try { answer = form.ShowDialog(this); }
                finally
                {
                    isAutoRouterOpen = false;
                    RestartBackgroundPlans();   // the options may be others now
                }
                if (answer != DialogResult.OK) return;
                // the field may have been closed meanwhile
                if (!isJobStarted) return;
                if (ApplyAutoRouterPlan(form.RecPathText, form.TracksText, form.HeadlandText, false))
                    SaveMachinePlan(form.RecPathText, form.TracksText, form.HeadlandText);
            }
        }

        /// <summary>The boundary as the AutoRouter page reads it: lines "easting,northing".</summary>
        private static string FenceText(IEnumerable<vec3> line)
        {
            var fence = new StringBuilder();
            foreach (vec3 p in line)
                // rounded as in Boundary.txt: a plan made from the file fits the open field too
                fence.Append(FileIoUtils.FormatDouble(p.easting, 3)).Append(',')
                    .Append(FileIoUtils.FormatDouble(p.northing, 3)).Append('\n');
            return fence.ToString();
        }

        /// <summary>The implement for the AutoRouter page.</summary>
        private object AutoRouterValues()
        {
            return new
            {
                W = Math.Round(tool.width - tool.overlap, 2),
                R = Math.Round(yt.youTurnRadius, 1),
                behind = Math.Round(MachineBehindAxle(), 2),
                hitch = tool.isToolTrailing ? "trailed" : "mounted"
            };
        }

        // lines "easting,northing"; empty when anything in it cannot be read
        private static List<V2> ReadHeadlandText(string text)
        {
            var points = new List<V2>();
            foreach (string line in (text ?? "").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] p = line.Split(',');
                if (p.Length != 2
                    || !double.TryParse(p[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double e)
                    || !double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double n))
                    return new List<V2>();
                points.Add(new V2(e, n));
            }
            return points;
        }

        // isStored: a plan saved in the field, taken by itself
        private bool ApplyAutoRouterPlan(string recText, string tracksText, string headlandText, bool isStored)
        {
            List<CRecPathPt> path;
            List<CTrk> tracks;
            // read with the readers of the field files, nothing of the field is touched before both are fine
            string dir = Path.Combine(Path.GetTempPath(), "AutoRouter_" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, "RecPath.txt"), recText ?? "");
                if (!string.IsNullOrEmpty(tracksText)) File.WriteAllText(Path.Combine(dir, "TrackLines.txt"), tracksText);
                path = RecPathFiles.Load(dir);
                tracks = TrackFiles.Load(dir);
                if (path.Count < 5) throw new InvalidDataException("path with " + path.Count + " points");
            }
            catch (Exception ex)
            {
                Log.EventWriter("AutoRouter: plan not taken over: " + ex);
                if (!isStored) FormDialog.Show("AutoRouter", T("The plan could not be taken over: ", "Plan nije preuzet: ") + ex.Message, DialogSeverity.Error);
                return false;
            }
            finally
            {
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
                catch (Exception ex) { Log.EventWriter("AutoRouter: temporary folder: " + ex.Message); }
            }

            // headland tracks of an earlier plan are replaced, all other tracks stay
            if (tracks.Count > 0)
            {
                CTrk active = trk.idx >= 0 && trk.idx < trk.gArr.Count ? trk.gArr[trk.idx] : null;
                trk.gArr.RemoveAll(t => IsHeadlandTrackName(t.name));
                trk.gArr.AddRange(tracks);
                trk.idx = active == null ? -1 : trk.gArr.IndexOf(active);
                curve.isCurveValid = false;
                ABLine.isABValid = false;
                FileSaveTracks();
            }

            // the plan switches the sections: the headland of the program must not switch them off
            if (cboxIsSectionControlled.Checked)
            {
                cboxIsSectionControlled.Checked = false;
                cboxIsSectionControlled_Click(cboxIsSectionControlled, EventArgs.Empty);
                Log.EventWriter("AutoRouter: section control by headland switched off (the plan switches the sections)");
            }

            // the headland line of the plan replaces the one that is there (left from an earlier plan or drawn by hand)
            List<V2> headland = ReadHeadlandText(headlandText);
            if (headland.Count >= 10)
            {
                planHeadlandDashed = false;
                planDashCache = null;
                if (SetHeadlandLine(headland))
                {
                    if (!bnd.isHeadlandOn) btnHeadlandOnOff.PerformClick();
                    Log.EventWriter("AutoRouter: headland line of the plan, " + headland.Count + " points");
                }
            }

            recPath.StopDrivingRecordedPath();
            recPath.recList.Clear();
            recPath.recList.AddRange(path);
            FileSaveRecPath("RecPath.txt");
            DeleteOtherStart();
            // a copy under its own name stays in the path picker
            if (!isStored) FileSaveRecPath("AutoRouter " + DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss", CultureInfo.InvariantCulture) + ".rec");

            recPath.resumeState = 0;
            recPath.currentPositonIndex = 0;
            btnResumePath.Image = Properties.Resources.pathResumeStart;
            panelDrag.Visible = true;
            PanelUpdateRightAndBottom();
            Log.EventWriter("AutoRouter: path with " + path.Count + " points, " + tracks.Count + " headland tracks");
            if (!isStored) TimedMessageBox(3000, "AutoRouter", T("Plan saved, start it with Play", "Plan je spremljen, pokreni ga s Play"));
            return true;
        }
    }
}
