using AgLibrary.Logging;
using AgOpenGPS.AutoPlan;
using AgOpenGPS.Core.Translations;
using AgOpenGPS.Forms;
using OpenTK.Graphics.OpenGL;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace AgOpenGPS
{
    /// <summary>
    /// Menu entry that plans one recorded path covering the whole field
    /// (curved passes along the longest edge, smart turns, headland laps).
    /// </summary>
    public partial class FormGPS
    {
        private ToolStripMenuItem autoPlanStripMenu;

        // Speeds stored in the path (only used by the simulator), km/h
        private const double AutoPlanWorkSpeed = 10.0;
        private const double AutoPlanTurnSpeed = 6.0;
        // reverse parts of a turn: negative speed, the simulator drives backwards there
        private const double AutoPlanReverseSpeed = -4.0;
        // Headland laps/strips are stored with this speed so they can be recognised after loading
        public const double AutoPlanHeadlandSpeed = 8.0;

        private static bool IsCroatian => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "hr";
        internal static string T(string en, string hr) => IsCroatian ? hr : en;

        private void AddAutoPlanMenu()
        {
            autoPlanStripMenu = new ToolStripMenuItem
            {
                Font = recordedPathStripMenu.Font,
                Image = Properties.Resources.RecPath,
                Name = "autoPlanStripMenu",
                Size = recordedPathStripMenu.Size,
                Text = T("Auto Field Plan", "Automatski plan parcele")
            };
            autoPlanStripMenu.Click += (s, e) => AutoPlanField(null);

            int idx = toolStripBtnFieldTools.DropDownItems.IndexOf(recordedPathStripMenu);
            toolStripBtnFieldTools.DropDownItems.Insert(idx + 1, autoPlanStripMenu);

            AddAutoPlanBottomButton();
            AddAutoRouter(idx + 2);
            AddPlanCardMenu();
        }

        private Button btnAutoPlan;

        /// <summary>Auto plan button in the bottom bar, next to the track button.</summary>
        private void AddAutoPlanBottomButton()
        {
            btnAutoPlan = new Button
            {
                Name = "btnAutoPlan",
                Anchor = AnchorStyles.None,
                BackColor = Color.Transparent,
                FlatStyle = FlatStyle.Flat,
                Margin = new Padding(0),
                Size = btnTrack.Size,
                Image = AutoPlanIcon(48),
                ImageAlign = ContentAlignment.MiddleCenter,
                UseVisualStyleBackColor = false
            };
            btnAutoPlan.FlatAppearance.BorderSize = 0;
            btnAutoPlan.Click += (s, e) => { if (IsAutoPathActive || !SwitchToPath()) AutoPlanField(null); };
            panelBottom.Controls.Add(btnAutoPlan);
            panelBottom.Controls.SetChildIndex(btnAutoPlan, panelBottom.Controls.GetChildIndex(btnTrack) + 1);

            // the icon is in colour while a path is selected (loaded in the path panel or being
            // driven) and grey otherwise; the autosteer button shows "on" while the path is driven
            autoPlanIconOn = AutoPlanIcon(48);
            autoPlanIconOff = GreyIcon(autoPlanIconOn);
            btnAutoPlan.Image = autoPlanIconOff;
            // the tracks button too: coloured while a track is selected, grey otherwise
            trackIconOn = new Bitmap(Properties.Resources.TrackOn);
            trackIconOff = GreyIcon(trackIconOn);
            // (the track object does not exist yet at this point of the start: grey until the timer sets it)
            btnTrack.Image = trackIconOff;
            var stateTimer = new Timer { Interval = 400 };
            stateTimer.Tick += (s, e) => UpdateAutoPlanButtons();
            stateTimer.Start();
        }

        private Bitmap autoPlanIconOn, autoPlanIconOff, trackIconOn, trackIconOff;
        private int autoPlanButtonState = -1, trackButtonState = -1;
        private bool autoPlanSteerLit;
        private bool autoPathStarting;
        private Bitmap autoSteerGreyIcon;
        private bool autoSteerGrey;

        /// <summary>A path is selected: it is loaded and its panel is open, or it is being driven.</summary>
        private bool IsAutoPathActive => recPath.recList.Count > 4 && !recPath.isRecordOn
            && (panelDrag.Visible || recPath.isDrivingRecordedPath);

        /// <summary>The path is on the map unless a guidance line is on in place of it.</summary>
        private bool IsPathShown => trk.idx < 0 && !ct.isContourBtnOn || IsAutoPathActive || recPath.isRecordOn;

        private void UpdateAutoPlanButtons()
        {
            if (btnAutoPlan == null || btnAutoPlan.IsDisposed) return;
            if (trk == null || recPath == null) return;

            // only one of the two at a time: what was switched on last stays, a path being driven always
            bool line = trk.idx > -1;
            if (line && IsAutoPathActive)
            {
                if (wasLineOn || recPath.isDrivingRecordedPath) GuidanceLineOff();
                else panelDrag.Visible = false;
            }
            wasLineOn = trk.idx > -1;
            if (wasLineOn) lastLine = trk.gArr[trk.idx];

            int state = IsAutoPathActive ? 1 : 0;
            if (state != autoPlanButtonState)
            {
                autoPlanButtonState = state;
                btnAutoPlan.Image = state == 1 ? autoPlanIconOn : autoPlanIconOff;
                if (btnAutoRouter != null) btnAutoRouter.Image = state == 1 ? routerIconOn : routerIconOff;
            }

            int trackState = trk.idx > -1 ? 1 : 0;
            if (trackState != trackButtonState)
            {
                trackButtonState = trackState;
                btnTrack.Image = trackState == 1 ? trackIconOn : trackIconOff;
            }

            // the autosteer button must be pressable in path mode even with no track selected (it is
            // Play there); the track based rule of the panel update would grey it out
            if ((panelDrag.Visible && !recPath.isRecordOn || recPath.isDrivingRecordedPath) && !btnAutoSteer.Enabled)
                btnAutoSteer.Enabled = true;

            // autosteer button in path mode (path panel open) with no path to drive: grey
            bool grey = panelDrag.Visible && !recPath.isRecordOn && recPath.recList.Count <= 4;
            if (grey)
            {
                if (autoSteerGreyIcon == null) autoSteerGreyIcon = GreyIcon(new Bitmap(Properties.Resources.AutoSteerOff));
                if (btnAutoSteer.Image != autoSteerGreyIcon) btnAutoSteer.Image = autoSteerGreyIcon;
                autoSteerGrey = true;
                return;
            }
            if (autoSteerGrey)
            {
                autoSteerGrey = false;
                autoPlanSteerLit = !recPath.isDrivingRecordedPath;      // force the icon below to be set again
                if (isBtnAutoSteerOn)
                    btnAutoSteer.Image = trk.isAutoSnapToPivot ? Properties.Resources.AutoSteerOnSnapToPivot : Properties.Resources.AutoSteerOn;
                else
                    btnAutoSteer.Image = trk.isAutoSnapToPivot ? Properties.Resources.AutoSteerOffSnapToPivot : Properties.Resources.AutoSteerOff;
            }

            // autosteer button: lit while the path is driven (it starts and stops the path)
            bool driving = recPath.isDrivingRecordedPath;
            if (driving != autoPlanSteerLit)
            {
                autoPlanSteerLit = driving;
                if (driving)
                    btnAutoSteer.Image = trk.isAutoSnapToPivot ? Properties.Resources.AutoSteerOnSnapToPivot : Properties.Resources.AutoSteerOn;
                else if (!isBtnAutoSteerOn)
                    btnAutoSteer.Image = trk.isAutoSnapToPivot ? Properties.Resources.AutoSteerOffSnapToPivot : Properties.Resources.AutoSteerOff;
            }
        }

        private bool wasLineOn;
        private CTrk lastLine;      // the guidance line that was on last

        /// <summary>
        /// From the guidance line to the loaded path or plan (the saved one of the field when none is loaded). It does not start
        /// driving. False when there is no path.
        /// </summary>
        private bool SwitchToPath()
        {
            if (!isJobStarted || recPath.isRecordOn) return false;
            if (recPath.recList.Count < 5)
            {
                FileLoadRecPath();
                recPath.currentPositonIndex = 0;
                if (recPath.recList.Count < 5) { panelDrag.Visible = false; return false; }
            }
            GuidanceLineOff();
            // goes on where it was left
            if (recPath.currentPositonIndex > 0 && recPath.resumeState == 0)
            {
                recPath.resumeState = 1;
                btnResumePath.Image = Properties.Resources.pathResumeLast;
            }
            panelDrag.Visible = true;
            UpdateAutoPlanButtons();
            return true;
        }

        /// <summary>From the path to a guidance line: the path is stopped, but stays loaded.</summary>
        private void PathOff()
        {
            if (recPath.isDrivingRecordedPath) recPath.StopDrivingRecordedPath();
            if (!recPath.isRecordOn) panelDrag.Visible = false;
        }

        /// <summary>Index of the guidance line that was on last, -1 when it is gone.</summary>
        private int LastLineIndex => lastLine != null && lastLine.isVisible ? trk.gArr.IndexOf(lastLine) : -1;

        private void GuidanceLineOff()
        {
            if (ct.isContourBtnOn) btnContour.PerformClick();
            if (yt.isYouTurnBtnOn) btnAutoYouTurn.PerformClick();
            if (isBtnAutoSteerOn)
            {
                // this press must not start the path
                autoPathStarting = true;
                try { btnAutoSteer.PerformClick(); }
                finally { autoPathStarting = false; }
            }
            DisableYouTurnButtons();
            trk.idx = -1;
            flp1.Visible = false;
            PanelUpdateRightAndBottom();
        }

        /// <summary>Grey, faded copy of an icon (the button of an inactive function).</summary>
        private static Bitmap GreyIcon(Bitmap src)
        {
            var grey = new Bitmap(src.Width, src.Height);
            var m = new System.Drawing.Imaging.ColorMatrix(new[]
            {
                new[] { 0.30f, 0.30f, 0.30f, 0f, 0f },
                new[] { 0.59f, 0.59f, 0.59f, 0f, 0f },
                new[] { 0.11f, 0.11f, 0.11f, 0f, 0f },
                new[] { 0f, 0f, 0f, 0.45f, 0f },
                new[] { 0f, 0f, 0f, 0f, 1f }
            });
            using (var attr = new System.Drawing.Imaging.ImageAttributes())
            using (Graphics g = Graphics.FromImage(grey))
            {
                attr.SetColorMatrix(m);
                g.DrawImage(src, new Rectangle(0, 0, src.Width, src.Height), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, attr);
            }
            return grey;
        }

        /// <summary>Icon: field with passes and a U-turn at the edge.</summary>
        private static Bitmap AutoPlanIcon(int size, string letter = "A")
        {
            var bmp = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                float s = size / 48f;
                var field = new[] { new PointF(4 * s, 44 * s), new PointF(4 * s, 8 * s), new PointF(32 * s, 4 * s), new PointF(44 * s, 44 * s) };
                // lit from the top left with a soft shadow, like the other icons
                for (int i = 3; i >= 1; i--)
                    using (var p = new Pen(Color.FromArgb(28, 0, 0, 0), (1.5f + i) * s))
                    {
                        g.TranslateTransform(0.8f * s, 1.4f * s);
                        g.DrawPolygon(p, field);
                        g.ResetTransform();
                    }
                using (var b = new System.Drawing.Drawing2D.LinearGradientBrush(new RectangleF(0, 0, size, size), Color.FromArgb(124, 204, 118), Color.FromArgb(27, 94, 32), 60f)) g.FillPolygon(b, field);
                using (var p = new Pen(Color.FromArgb(191, 54, 12), 3f * s)) g.DrawPolygon(p, field);
                using (var p = new Pen(Color.FromArgb(255, 158, 110), 1.3f * s)) g.DrawPolygon(p, field);
                using (var p = new Pen(Color.FromArgb(255, 224, 102), 2.2f * s))
                    for (int i = 0; i < 4; i++) g.DrawLine(p, (11 + i * 8) * s, 40 * s, (11 + i * 8) * s, (16 - i) * s);
                using (var p = new Pen(Color.White, 2.6f * s))
                {
                    g.DrawArc(p, 11 * s, 9 * s, 8 * s, 10 * s, 180, 180);
                    g.DrawArc(p, 27 * s, 7 * s, 8 * s, 10 * s, 180, 180);
                }
                using (var b = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) g.FillEllipse(b, 26.8f * s, 27.4f * s, 20 * s, 20 * s);
                using (var b = new System.Drawing.Drawing2D.LinearGradientBrush(new RectangleF(25 * s, 25 * s, 22 * s, 22 * s), Color.FromArgb(100, 181, 246), Color.FromArgb(13, 71, 161), 60f)) g.FillEllipse(b, 26 * s, 26 * s, 20 * s, 20 * s);
                using (var b = new System.Drawing.Drawing2D.LinearGradientBrush(new RectangleF(28 * s, 26 * s, 16 * s, 10 * s), Color.FromArgb(150, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f)) g.FillEllipse(b, 29 * s, 27 * s, 14 * s, 8 * s);
                using (var f = new Font("Tahoma", 9f * s, FontStyle.Bold))
                using (var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString(letter, f, Brushes.White, new RectangleF(26 * s, 26 * s, 20 * s, 20 * s), fmt);
            }
            return bmp;
        }

        /// <summary>Distance of the machine behind the rear axle, from the hitch settings of the tool.</summary>
        private double MachineBehindAxle()
        {
            double behind = 0;
            if (tool.isToolRearFixed || tool.isToolTrailing || tool.isToolTBT)
            {
                behind = -tool.hitchLength;
                if (tool.isToolTrailing) behind -= tool.trailingHitchLength;
                if (tool.isToolTBT && tool.isToolTrailing) behind -= tool.tankTrailingHitchLength;
            }
            return Math.Max(0.0, behind);
        }

        private bool IsPlanCardShown => Properties.Settings.Default.setDisplay_planCard;

        private void AddPlanCardMenu()
        {
            var item = new ToolStripMenuItem
            {
                Text = T("Plan progress card", "Kartica napretka plana"),
                Font = menustripLanguage.Font,
                Size = menustripLanguage.Size,
                CheckOnClick = true,
                Checked = Properties.Settings.Default.setDisplay_planCard
            };
            item.Click += (s, e) =>
            {
                Properties.Settings.Default.setDisplay_planCard = item.Checked;
                Properties.Settings.Default.Save();
            };
            int i = fileToolStripMenuItem.DropDownItems.IndexOf(menustripLanguage);
            fileToolStripMenuItem.DropDownItems.Insert(i + 1, item);
            AddBackgroundPlanMenu(i + 2);
        }

        /// <summary>
        /// Builds the whole-field plan. refEdge: part of the boundary the passes follow
        /// (picked in the AB draw window), or null for the longest edge.
        /// </summary>
        public void AutoPlanField(List<V2> refEdge = null)
        {
            string title = T("Auto Field Plan", "Automatski plan parcele");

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

            var fence = new List<V2>(bnd.bndList[0].fenceLine.Count);
            foreach (vec3 pt in bnd.bndList[0].fenceLine) fence.Add(new V2(pt.easting, pt.northing));
            GetPlanStart(out V2Start start);

            // Options dialog with live preview, prefilled with the tool width and turning radius from the app
            FieldPlanSettings settings;
            FieldPlanResult plan;
            bool addTrack, guidanceMode;
            // the machine behind the tractor (from the hitch settings of the tool) and the wheelbase of the vehicle
            using (var form = new Forms.Field.FormAutoPlanOptions(tool.width, tool.overlap, yt.youTurnRadius,
                fence, new V2(start.E, start.N), start.Heading, refEdge,
                MachineBehindAxle(), Properties.VehicleSettings.Default.setVehicle_wheelbase,
                () => recPath.recList.Count > 0,
                () =>
                {
                    // only the path is loaded or cleared, the panel of the path is not opened
                    recPath.resumeState = 0;
                    btnResumePath.Image = Properties.Resources.pathResumeStart;
                    recPath.currentPositonIndex = 0;
                    if (recPath.recList.Count > 0)
                    {
                        recPath.StopDrivingRecordedPath();
                        recPath.recList.Clear();
                        panelDrag.Visible = false;
                    }
                    else
                    {
                        FileLoadRecPath();
                    }
                }))
            {
                if (form.ShowDialog(this) != DialogResult.OK) return;
                settings = form.Settings;
                plan = form.Plan;
                addTrack = form.AddTrack;
                guidanceMode = form.GuidanceMode;
            }

            if (plan == null)
            {
                Cursor old = Cursor.Current;
                try
                {
                    Cursor.Current = Cursors.WaitCursor;
                    ApplyVehicleTurn(settings);
                    plan = FieldPlanner.Build(fence, settings, new V2(start.E, start.N), start.Heading);
                }
                finally
                {
                    Cursor.Current = old;
                }
            }

            if (!plan.Ok)
            {
                Log.EventWriter("Auto field plan failed: " + plan.Error);
                FormDialog.Show(title, T("The plan could not be made: ", "Plan nije moguće napraviti: ") + plan.Error, DialogSeverity.Error);
                return;
            }

            Log.EventWriter($"Auto field plan: {plan.Passes} passes, {plan.Turns} turns, {plan.HeadlandLaps} headland laps, " +
                $"{plan.TotalLength:F0} m, order '{plan.OrderDescription}', turns leaving field {plan.TurnsLeavingField}");

            string msg = T("Passes: ", "Prohoda: ") + plan.Passes +
                "\r\n" + T("Turns: ", "Okreta: ") + plan.Turns +
                "\r\n" + T("Headland laps: ", "Krugova po uvratinama: ") + plan.HeadlandLaps +
                "\r\n" + T("Length: ", "Duljina: ") + (plan.TotalLength / 1000.0).ToString("0.0", CultureInfo.CurrentCulture) + " km" +
                T(" (working ", " (rad ") + (plan.WorkLength / 1000.0).ToString("0.0", CultureInfo.CurrentCulture) + " km)" +
                "\r\n" + T("Order: ", "Raspored: ") + OrderText(plan.OrderDescription);

            if (plan.TurnsLeavingField > 0)
                msg += "\r\n\r\n" + T("WARNING: ", "UPOZORENJE: ") + plan.TurnsLeavingField +
                    T(" turn(s) leave the boundary - check the map!", " okreta izlazi izvan međe - provjerite na karti!");
            if (plan.SkippedPieces > 0)
                msg += "\r\n" + plan.SkippedPieces + T(" field part(s) are not covered (irregular shape).", " dijelova parcele nije pokriveno (nepravilan oblik).");
            if (plan.ExtraSidePass)
                msg += "\r\n" + T("An extra overlapping pass covers the strip left after the last pass.",
                    "Dodan je prohod s preklapanjem da se pokrije traka koja ostaje iza zadnjeg prohoda.");
            if (Math.Abs(tool.offset) > 0.01)
                msg += "\r\n" + T("Tool offset is not taken into account.", "Bočni pomak priključka se ne uzima u obzir.");

            if (guidanceMode)
            {
                msg += "\r\n\r\n" + T("Save: the curve of the first pass (dashed line) becomes the active guidance line and the automatic U-turn is switched on. The planned headland replaces the app's headland line and switches the sections off in it. Switch on autosteer as usual. The app's own U-turn settings (skip, distance) are used; the recorded path is not changed.",
                    "Spremi: krivulja prvog prohoda (isprekidana linija) postaje aktivna linija za navođenje i uključuje se automatsko okretanje. Uvratina iz plana postaje linija uvratine aplikacije i u njoj se sekcije gase. Autopilot uključite normalno. Koriste se postavke okretanja iz aplikacije (preskakanje, udaljenost); snimljena putanja se ne mijenja.");
            }
            else
            {
                if (addTrack && plan.TrackLine.Count > 2)
                    msg += "\r\n" + T("A new curve track of the first pass will be added (dashed line).", "Bit će dodan novi trag - krivulja prvog prohoda (isprekidana linija).");

                msg += "\r\n" + T("'Sections controlled by headland' will be switched off: the plan switches the sections.",
                    "'Sekcije kontrolira uvratina' će se isključiti: sekcije uključuje i isključuje plan.");

                msg += "\r\n\r\n" + T("Save: the plan becomes the recorded path. Start it with Play in the recorded path panel or with the autosteer button - steering switches on by itself.",
                    "Spremi: plan postaje snimljena putanja. Pokrenite je gumbom Play u panelu snimljene putanje ili gumbom autopilota - upravljanje se uključuje samo.");
            }

            // Preview with the plan drawn, save or cancel
            using (var preview = new Forms.Field.FormAutoPlanPreview(plan, fence, msg,
                new V2(pivotAxlePos.easting, pivotAxlePos.northing), pivotAxlePos.heading, addTrack))
            {
                if (preview.ShowDialog(this) != DialogResult.OK) return;
            }

            if (guidanceMode)
            {
                int idx = plan.TrackLine.Count > 2 ? AddAutoPlanTrack(plan.TrackLine) : -1;
                if (idx < 0)
                {
                    FormDialog.Show(title, T("No guidance line could be made.", "Linija za navođenje nije napravljena."), DialogSeverity.Error);
                    return;
                }
                // the app's headland line = inner edge of the planned headland, sections off there,
                // so U-turns along the boundary do not work the headland
                ApplyPlanHeadland(plan.WorkArea);
                ActivateTrackWithUTurn(idx);
                return;
            }

            if (addTrack && plan.TrackLine.Count > 2)
            {
                // the new track becomes the active one: its guide lines lie on the planned passes
                int ti;
                if (plan.TrackLine2.Count > 2)
                {
                    // wedge field: a track along each long side, Auto_L (left) and Auto_D (right),
                    // seen along the first track; the ones of an earlier plan are replaced
                    V2 a = plan.TrackLine[0], b = plan.TrackLine[plan.TrackLine.Count - 1];
                    V2 m1 = plan.TrackLine[plan.TrackLine.Count / 2], m2 = plan.TrackLine2[plan.TrackLine2.Count / 2];
                    double cross = (b.E - a.E) * (m2.N - m1.N) - (b.N - a.N) * (m2.E - m1.E);
                    bool firstIsLeft = cross < 0;   // the second one lies to the right
                    string firstName = firstIsLeft ? "Auto_L" : "Auto_D";
                    AddAutoPlanTrack(plan.TrackLine, false, firstName);
                    AddAutoPlanTrack(plan.TrackLine2, true, firstIsLeft ? "Auto_D" : "Auto_L");
                    ti = trk.gArr.FindIndex(t => t.name == firstName);
                }
                else ti = AddAutoPlanTrack(plan.TrackLine);
                CTrk activeTrack = ti >= 0 ? trk.gArr[ti] : null;
                // tracks along the headlands: uvratina1, uvratina2 (replacing earlier ones)
                // headland all around: one closed track uvratina1 around the whole field
                for (int h = 0; h < plan.HeadlandTracks.Count && h < 2; h++)
                    AddAutoPlanTrack(plan.HeadlandTracks[h], true, "uvratina" + (h + 1), plan.HeadlandTrackClosed);
                // a second headland track of an earlier plan does not belong to this one
                if (plan.HeadlandTracks.Count < 2)
                {
                    for (int i = trk.gArr.Count - 1; i >= 0; i--)
                    {
                        if (trk.gArr[i].name != "uvratina2" || trk.gArr[i] == activeTrack) continue;
                        trk.gArr.RemoveAt(i);
                        if (trk.idx == i) trk.idx = -1;
                        else if (trk.idx > i) trk.idx--;
                    }
                }
                if (activeTrack != null) ti = trk.gArr.IndexOf(activeTrack);
                if (ti >= 0)
                {
                    trk.idx = ti;
                    curve.isCurveValid = false;
                    ABLine.isABValid = false;
                }
            }

            // The plan drives the headland itself: section control by headland would switch the
            // sections off there and leave unworked stripes between the headland strips
            // the plan switches the sections (also in the straight part of turns out to the
            // boundary): the app's headland must not switch them off
            // Without worked headland: the app's headland line is the plan's switch line at the
            // pass ends, every section switches there by itself (a straight end of the work)
            bool sectionLine = plan.SectionLine.Count >= 10;
            if (sectionLine)
            {
                ApplyPlanHeadland(plan.SectionLine);
                planHeadlandDashed = true;
            }
            else
            {
                // a field without a headland gets one from the plan: only at the pass ends or
                // all around, as set in the plan
                if (bnd.bndList.Count > 0 && bnd.bndList[0].hdLine.Count == 0
                    && plan.WorkAreaIsWholeField && SetHeadlandLine(plan.WorkArea))
                {
                    if (!bnd.isHeadlandOn) btnHeadlandOnOff.PerformClick();
                    Log.EventWriter("Auto field plan: field had no headland, headland made from the plan");
                }
                if (cboxIsSectionControlled.Checked)
                {
                    cboxIsSectionControlled.Checked = false;
                    cboxIsSectionControlled_Click(cboxIsSectionControlled, EventArgs.Empty);
                    Log.EventWriter("Auto field plan: section control by headland switched off (plan works the headland)");
                }
            }

            recPath.StopDrivingRecordedPath();
            recPath.recList.Clear();

            // sections follow the tool, which is behind (or in front of) the pivot the path is for
            double toolBehind = -(tool.hitchLength
                + (tool.isToolTrailing ? tool.trailingHitchLength + (tool.isToolTBT ? tool.tankTrailingHitchLength : 0) : 0));
            toolBehind = Math.Max(-20.0, Math.Min(30.0, toolBehind));
            // (with the switch line the master stays on a tool width longer on the straight, the
            // sections are cut at the line one by one)
            var planPoints = FieldPlanner.ShiftWorkFlags(
                sectionLine ? FieldPlanner.ExtendWorkStraight(plan.Points, tool.width) : plan.Points, toolBehind);
            Log.EventWriter("Auto field plan: section switching shifted by " + toolBehind.ToString("0.0", CultureInfo.InvariantCulture) + " m");

            // a trailed implement cuts the inside of a curve: the tractor drives its path shifted to the
            // outside by L * L * curvature / 2 (L = hitch length behind the pivot), so the implement
            // covers the planned pass; the offset follows the curvature of the planned path
            // distance from the pivot to the implement, taken from the implement now attached (its
            // hitch and trailing settings), the same value the section switching uses
            double trailL = Math.Max(0.0, -toolBehind);
            var shifted = new List<PlanPoint>(planPoints.Count);
            // turns with a reversing part (three point turns) are driven exactly as planned: the
            // shift changes side where the driving direction changes, which broke the path at the
            // cusp (the reversing part started metres beside the end of the forward arc)
            var inReverseTurn = new bool[planPoints.Count];
            for (int k = 0; k < planPoints.Count;)
            {
                if (planPoints[k].IsWork) { k++; continue; }
                int k1 = k;
                bool hasReverse = false;
                while (k1 < planPoints.Count && !planPoints[k1].IsWork) { hasReverse |= planPoints[k1].IsReverse; k1++; }
                if (hasReverse) for (int q = k; q < k1; q++) inReverseTurn[q] = true;
                k = k1;
            }
            for (int k = 0; k < planPoints.Count; k++)
            {
                PlanPoint p = planPoints[k];
                if (trailL > 0.5 && planPoints.Count > 2 && !inReverseTurn[k])
                {
                    // curvature over +-3 points, smoothed: straight parts (and parts with a gentle bend)
                    // get no shift, so the passes beside each other keep their spacing there
                    int ka = Math.Max(0, k - 3), kb = Math.Min(planPoints.Count - 1, k + 3);
                    double dh = FieldPlanner.AngleDiff(planPoints[kb].Heading, planPoints[ka].Heading);
                    double arc = Math.Max(0.5, Math.Sqrt(Math.Pow(planPoints[kb].E - planPoints[ka].E, 2) + Math.Pow(planPoints[kb].N - planPoints[ka].N, 2)));
                    double kappa = dh / arc;
                    if (Math.Abs(kappa) < 1.0 / 40.0) kappa = 0.0;
                    double delta = trailL * trailL * kappa / 2.0;
                    // left normal of the heading (sin h, cos h): turning right (kappa > 0) the outside is left
                    double nE = -Math.Cos(p.Heading), nN = Math.Sin(p.Heading);
                    // reverse parts: the heading stored there is the nose (motion + 180 degrees), so the
                    // normal of the driving direction is the opposite one
                    double dir = p.IsReverse ? -1.0 : 1.0;
                    p.E += nE * delta * dir;
                    p.N += nN * delta * dir;
                }
                shifted.Add(p);
            }

            foreach (PlanPoint p in shifted)
            {
                double speed = p.IsReverse ? AutoPlanReverseSpeed
                    : !p.IsWork ? AutoPlanTurnSpeed : (p.IsHeadland ? AutoPlanHeadlandSpeed : AutoPlanWorkSpeed);
                recPath.recList.Add(new CRecPathPt(p.E, p.N, p.Heading, speed, p.IsWork));
            }

            // Active path of the field, plus a named copy for the path picker
            FileSaveRecPath("RecPath.txt");
            FileSaveRecPath("AutoPlan.rec");
            // and a copy under its own name (date and time), so earlier plans of the field stay in
            // the path picker and can be loaded later
            FileSaveRecPath("AutoPlan " + DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss", CultureInfo.InvariantCulture) + ".rec");

            recPath.resumeState = 0;
            recPath.currentPositonIndex = 0;
            btnResumePath.Image = Properties.Resources.pathResumeStart;
            panelDrag.Visible = true;
        }

        // Pass number labels of the recorded path, rebuilt when the path changes
        private List<RunLabel> recPathLabels;
        private int recPathLabelKey;

        private double[] recPathCumLength;

        // thin digits as lines, in units of 10 x 16 (y downwards)
        private static readonly double[][][] ThinDigits =
        {
            new[] { new double[] { 5,0, 2,1.5, 1,5, 1,11, 2,14.5, 5,16, 8,14.5, 9,11, 9,5, 8,1.5, 5,0 } },
            new[] { new double[] { 2,3.5, 6,0, 6,16 } },
            new[] { new double[] { 1,4, 2,1.2, 5,0, 8,1.2, 9,4, 8,7, 1,16, 9,16 } },
            new[] { new double[] { 1,2.5, 3,0.4, 6,0, 8.5,1.5, 8.5,5.5, 6.5,7.5, 4,7.5, 6.5,7.5, 9,9.5, 9,13, 7,15.5, 4,16, 1,14 } },
            new[] { new double[] { 7,16, 7,0, 1,11, 9.5,11 } },
            new[] { new double[] { 8.5,0, 2,0, 1.5,7, 5,6, 8,7.5, 9,11, 8,14.5, 5,16, 1,14.5 } },
            new[] { new double[] { 8,0.5, 5,1, 2,5, 1,10, 2,14.5, 5,16, 8,14.5, 9,11, 8,8, 5,7, 2,8, 1,10.5 } },
            new[] { new double[] { 1,0, 9,0, 4,16 } },
            new[] { new double[] { 5,0, 2,1.2, 1.7,4, 3,6.5, 5,7.5, 7,6.5, 8.3,4, 8,1.2, 5,0 },
                    new double[] { 5,7.5, 2,9, 1,12, 2,15, 5,16, 8,15, 9,12, 8,9, 5,7.5 } },
            new[] { new double[] { 9,5.5, 8,8.5, 5,9.3, 2,8, 1,5, 2,1.5, 5,0, 8,1.5, 9,5.5, 8.5,11, 5.5,15.5, 2,16 } }
        };

        // height of a pass number on the screen in pixels (smaller only where the passes are very close together)
        private const double PassNumberHeight = 17;

        // row of the pass numbers of the last frame: place (index of the step) and whether it is a column; -1 = none yet
        private int passRowIndex = -1;
        private bool passRowIsColumn;

        // Where a pass crosses the line at "wanted" (a row: y = wanted, or a column: x = wanted), as the other coordinate:
        // the crossing nearest to "near" that lies in the free part of the map. NaN = none.
        private static double PassCrossing(double[] px, double wanted, bool column, double near, Func<double, double, bool> allowed, bool runOn)
        {
            double best = double.NaN;
            int a = column ? 0 : 1, skip = runOn ? 0 : 2;     // the first and the last piece are the pass run straight on
            for (int k = skip; k + 3 < px.Length - skip; k += 2)
            {
                double p = px[k + a], q = px[k + 2 + a];
                if (double.IsNaN(px[k]) || double.IsNaN(px[k + 2]) || (p > wanted) == (q > wanted)) continue;
                double other = px[k + 1 - a] + (px[k + 3 - a] - px[k + 1 - a]) * (wanted - p) / (q - p);
                if (!double.IsNaN(best) && Math.Abs(other - near) >= Math.Abs(best - near)) continue;
                if (column ? allowed(wanted, other) : allowed(other, wanted)) best = other;
            }
            return best;
        }

        /// <summary>
        /// While the tractor is not driving along a pass (turn, way to the start, headland): the straight line in the field that the pass numbers stand on, right beside the headland line
        /// where it turns and along its slant.
        /// "inward" is one screen pixel into the field, in metres. False while it drives along a pass.
        /// </summary>
        private bool TurnNumberLine(int idx, out vec2 origin, out vec2 direction, out vec2 inward)
        {
            origin = new vec2();
            inward = new vec2();
            direction = new vec2();
            var list = recPath.recList;
            if (!FieldEndOfPasses(idx, out CRecPathPt end, out CRecPathPt before)) return false;

            // u: out of the field along that pass, v: across the passes
            double length = glm.Distance(before.easting, before.northing, end.easting, end.northing);
            if (length < 0.1) return false;
            double ue = (end.easting - before.easting) / length, un = (end.northing - before.northing) / length, ve = -un, vn = ue;

            // where the passes meet the headland line (without one: their ends) on this side: x across, y outwards
            List<vec3> headland = bnd.bndList.Count > 0 ? bnd.bndList[0].hdLine : null;
            var ends = new List<PointF>();
            double shortest = double.MaxValue;
            foreach (RunLabel l in recPathLabels)
            {
                if (l.IsHeadland || l.StartIndex < 0 || l.EndIndex >= list.Count) continue;
                CRecPathPt a = list[l.StartIndex], b = list[l.EndIndex];
                double ya = (a.easting - end.easting) * ue + (a.northing - end.northing) * un;
                double yb = (b.easting - end.easting) * ue + (b.northing - end.northing) * un;
                CRecPathPt p = ya > yb ? a : b;
                double x = (p.easting - end.easting) * ve + (p.northing - end.northing) * vn, y = Math.Max(ya, yb);
                if (Math.Abs(x) > 60 || Math.Abs(y) > 60) continue;
                ends.Add(new PointF((float)x, (float)HeadlandCrossing(headland, end, ue, un, x, y)));
                shortest = Math.Min(shortest, Math.Abs(ya - yb));
            }
            if (ends.Count < 2) return false;

            // the line through the ends by medians, so one odd end does not turn it
            var values = new List<double>();
            for (int i = 0; i < ends.Count; i++)
                for (int k = i + 1; k < ends.Count; k++)
                    if (Math.Abs(ends[k].X - ends[i].X) > 0.5) values.Add((ends[k].Y - ends[i].Y) / (ends[k].X - ends[i].X));
            if (values.Count == 0) return false;
            values.Sort();
            double slope = Math.Max(-1.5, Math.Min(1.5, values[values.Count / 2]));
            values.Clear();
            foreach (PointF p in ends) values.Add(p.Y - slope * p.X);
            values.Sort();

            // the plates of the numbers right beside the line, on the side of the passes
            if ((!ProjectToScreen(end.easting, end.northing, out double x0, out double y0)
                    || !ProjectToScreen(end.easting - ue, end.northing - un, out double x1, out double y1))
                && (!ProjectToScreen(pivotAxlePos.easting, pivotAxlePos.northing, out x0, out y0)
                    || !ProjectToScreen(pivotAxlePos.easting - ue, pivotAxlePos.northing - un, out x1, out y1))) return false;
            double pixels = Math.Max(0.5, Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0)));
            double inside = Math.Min(18 / pixels, Math.Max(1, shortest * 0.4));
            double along = values[values.Count / 2] - inside;

            origin = new vec2(end.easting + ue * along, end.northing + un * along);
            direction = new vec2(ve + ue * slope, vn + un * slope);
            inward = new vec2(-ue / pixels, -un / pixels);
            return true;
        }

        // The end of a pass on the side of the field where the tractor is or is going to: "end" itself and "before", a point of the
        // same pass farther inside. False while the tractor drives along a pass.
        private bool FieldEndOfPasses(int idx, out CRecPathPt end, out CRecPathPt before)
        {
            end = before = null;
            var list = recPath.recList;
            bool following = recPath.isFollowingRecPath;
            Predicate<RunLabel> isPass = l => !l.IsHeadland && l.StartIndex >= 0 && l.EndIndex < list.Count && l.EndIndex > l.StartIndex;
            int next = recPathLabels.FindIndex(l => l.EndIndex >= idx);
            RunLabel label = default(RunLabel);
            bool atStart = true;

            if (next >= 0 && isPass(recPathLabels[next]))
            {
                label = recPathLabels[next];
                if (following && idx < label.StartIndex)
                {
                    // turn from one pass to the next: the end of the last one
                    if (next > 0 && isPass(recPathLabels[next - 1])) { label = recPathLabels[next - 1]; atStart = false; }
                }
                else if (!recPath.isFollowingDubinsToPath && IsAlongPass(label, idx)) return false;
                else if (following) atStart = idx - label.StartIndex < label.EndIndex - idx;
            }
            else
            {
                // on the headland: the nearest end of a pass
                double nearest = double.MaxValue;
                foreach (RunLabel l in recPathLabels)
                {
                    if (!isPass(l)) continue;
                    for (int side = 0; side < 2; side++)
                    {
                        CRecPathPt p = list[side == 0 ? l.StartIndex : l.EndIndex];
                        double d = glm.Distance(p.easting, p.northing, pivotAxlePos.easting, pivotAxlePos.northing);
                        if (d < nearest) { nearest = d; label = l; atStart = side == 0; }
                    }
                }
                if (nearest == double.MaxValue) return false;
            }

            end = list[atStart ? label.StartIndex : label.EndIndex];
            before = list[atStart ? Math.Min(label.EndIndex, label.StartIndex + 10) : Math.Max(label.StartIndex, label.EndIndex - 10)];
            return true;
        }

        // Does the tractor point along the pass (within 15 degrees, either way) at the place "idx"?
        private bool IsAlongPass(RunLabel label, int idx)
        {
            int a = Math.Max(label.StartIndex, Math.Min(label.EndIndex - 1, idx)), b = Math.Min(label.EndIndex, a + 5);
            CRecPathPt p = recPath.recList[a], q = recPath.recList[b];
            double length = glm.Distance(p.easting, p.northing, q.easting, q.northing);
            if (length < 0.01) return true;
            return Math.Abs((q.easting - p.easting) * Math.Sin(fixHeading) + (q.northing - p.northing) * Math.Cos(fixHeading)) > 0.966 * length;
        }

        // 25 m straight on from b, coming from a
        private static vec2 RunOn(CRecPathPt a, CRecPathPt b)
        {
            double length = Math.Max(0.01, glm.Distance(a.easting, a.northing, b.easting, b.northing));
            return new vec2(b.easting + (b.easting - a.easting) / length * 25, b.northing + (b.northing - a.northing) / length * 25);
        }

        // How far outwards (y) a pass "x" beside the last one meets the headland line, nearest to its end at "y"; "y" itself when
        // the line is not near
        private static double HeadlandCrossing(List<vec3> line, CRecPathPt end, double ue, double un, double x, double y)
        {
            double best = y, distance = 25;
            if (line == null) return best;
            for (int i = 0; i < line.Count; i++)
            {
                vec3 a = line[i], b = line[(i + 1) % line.Count];
                double xa = -(a.easting - end.easting) * un + (a.northing - end.northing) * ue - x;
                double xb = -(b.easting - end.easting) * un + (b.northing - end.northing) * ue - x;
                if ((xa > 0) == (xb > 0)) continue;
                double ya = (a.easting - end.easting) * ue + (a.northing - end.northing) * un;
                double yb = (b.easting - end.easting) * ue + (b.northing - end.northing) * un;
                double at = ya + (yb - ya) * xa / (xa - xb);
                if (Math.Abs(at - y) >= distance) continue;
                distance = Math.Abs(at - y);
                best = at;
            }
            return best;
        }

        // the numbers on the screen: index in recPathLabels, place (x from the middle of the map)
        private readonly List<KeyValuePair<int, RectangleF>> passNumberPlaces = new List<KeyValuePair<int, RectangleF>>();
        private int passNumbersDrawn;

        /// <summary>The pass (index in recPathLabels) whose number is at this point of the map, -1 if there is none.</summary>
        private int PassNumberAt(Point p, out Rectangle place)
        {
            place = Rectangle.Empty;
            if (recPath.recList.Count < 5 || recPath.isRecordOn || recPathLabels == null || unchecked(Environment.TickCount - passNumbersDrawn) > 2000) return -1;
            float x = (float)(p.X - HudSide - HudWidth / 2.0);
            int found = -1;
            double nearest = double.MaxValue;
            foreach (KeyValuePair<int, RectangleF> n in passNumberPlaces)
            {
                // a finger needs more room than the plate has
                RectangleF box = RectangleF.Inflate(n.Value, 8, 12);
                if (n.Key >= recPathLabels.Count || !box.Contains(x, p.Y)) continue;
                double d = Math.Abs(x - box.X - box.Width / 2) + Math.Abs(p.Y - box.Y - box.Height / 2);
                if (d >= nearest) continue;
                nearest = d;
                found = n.Key;
                place = new Rectangle((int)(box.X + HudSide + HudWidth / 2.0), (int)box.Y, (int)box.Width, (int)box.Height);
            }
            return found;
        }

        private bool isPassChosen;      // a pass chosen by its number is driven also when it is worked already

        /// <summary>Is all the work of the path from this point on done already (green on the map)?</summary>
        public bool IsRestOfPathWorked(int index)
        {
            return WorkedPath.IsRestWorked(recPath.recList, index, WorkedPatches());
        }

        public void TellAllWorked()
        {
            TimedMessageBox(4000, T("All passes are worked", "Sve trake su obrađene"),
                T("The drive is finished.", "Vožnja je završena."));
        }

        /// <summary>
        /// Guides the tractor to a pass of the plan and goes on with the plan from there: onto the pass a little ahead when the
        /// tractor is beside it and faces its driving direction, otherwise to the start of the pass.
        /// </summary>
        private void DriveToPass(string number)
        {
            if (!isJobStarted || recPath.isRecordOn || turnWorker != null || !UpdateRecPathLabels()) return;
            int i = recPathLabels.FindIndex(l => !l.IsHeadland && l.Text == number);
            if (i < 0) return;
            var list = recPath.recList;
            int from = Math.Max(0, recPathLabels[i].StartIndex), to = Math.Min(list.Count - 1, recPathLabels[i].EndIndex);
            if (to <= from) return;
            bool isTurned = IsAtOtherEnd(from, to);
            if ((isTurned || IsWorkLeftBefore(i)) && TurnPlan(number, from, to, isTurned)) return;
            DriveToPass(number, from, to);
        }

        private void DriveToPass(string number, int from, int to)
        {
            var list = recPath.recList;

            // the point of the pass beside the tractor
            int near = from;
            double nearest = double.MaxValue;
            for (int k = from; k <= to; k++)
            {
                double d = glm.Distance(list[k].easting, list[k].northing, pivotAxlePos.easting, pivotAxlePos.northing);
                if (d < nearest) { nearest = d; near = k; }
            }
            int start = from;
            if (near > from && near < to && Math.Cos(list[near].heading - pivotAxlePos.heading) > 0.7)
            {
                // room for the curve over to it
                double radius = yt.youTurnRadius * 1.2, room = 6 + Math.Max(8, Math.Min(2 * radius, Math.Sqrt(4 * radius * nearest)));
                int k = near;
                for (double on = 0; k < to && on < room; k++)
                    on += glm.Distance(list[k].easting, list[k].northing, list[k + 1].easting, list[k + 1].northing);
                if (k < to) start = k;
            }

            if (recPath.isDrivingRecordedPath) recPath.StopDrivingRecordedPath();
            // no work on the way there; the plan switches it on again
            if (autoBtnState == btnStates.Auto) btnSectionMasterAuto.PerformClick();
            // also from a guidance line: path mode is switched on, the line and its steering are switched off (that presses the
            // autosteer button, which must not start the path by itself)
            panelDrag.Visible = true;
            autoPathStarting = isPassChosen = true;
            try { recPath.SetStartPoint(start, () => btnPathGoStop_Click(this, EventArgs.Empty)); }
            finally { autoPathStarting = isPassChosen = false; }
            if (recPath.isDrivingRecordedPath) TimedMessageBox(1500, T("Pass ", "Traka ") + number, T("The tractor is guided to this pass.", "Traktor se navodi na tu traku."));
        }

        /// <summary>
        /// Numbers of the passes (1, 2, 3... in driving order) in thin small digits on round plates, all in one straight line:
        /// a level row in front of the tractor (a column where the passes lie across the screen), and while the tractor is not along a pass
        /// a line that stays in the field beside the headland line. The digits are always upright. Numbers that have no room in the line are left out.
        /// </summary>
        private void DrawRecPathPassNumbers()
        {
            passNumberPlaces.Clear();
            if (!fbMatricesValid || !IsPathShown || !UpdateRecPathLabels()) return;
            var list = recPath.recList;

            int idx = recPath.PlanIndex;
            int current = recPathLabels.FindIndex(l => !l.IsHeadland && l.EndIndex >= idx);

            // free part of the map: below the plan card, beside the touch buttons
            const double top = 132, rowStep = 14;
            double halfW = HudWidth / 2.0, bottom = HudHeight - 30, gaugeLeft = halfW - HudWidth / 15 - 68;
            bool mini = IsMapLayout && IsMiniMapShown;
            Func<double, double, bool> allowed = (x, y) =>
                Math.Abs(x) < halfW - 18 && y >= top - 1 && y < bottom
                && !(mini && x < -halfW + 90 && y > PanIconY - 16 && y < PanIconY + MapTouchIcon + 16)   // pan icon; the mini map itself is only background
                && !(x > halfW - 90 && y > 170 && y < 262)            // zoom button
                && !(x > gaugeLeft && y > HudHeight - 100)             // tilt gauge and clock
                && !(x < -halfW + 90 && y > HudHeight - 90);           // button that hides the bars

            // the passes on the screen: x from the middle of the map, y from its upper edge
            var passes = new List<int>();
            var points = new List<double[]>();
            for (int i = 0; i < recPathLabels.Count; i++)
            {
                RunLabel label = recPathLabels[i];
                int from = Math.Max(0, label.StartIndex), to = Math.Min(list.Count - 1, label.EndIndex);
                if (label.IsHeadland || to < from) continue;
                // with one more point at both ends: the pass run straight on, for numbers on the headland
                bool runOn = to > from;
                var px = new double[(to - from + 3) * 2];
                bool inView = false;
                for (int k = from - 1; k <= to + 1; k++)
                {
                    vec2 at = k < from ? (runOn ? RunOn(list[from + 1], list[from]) : new vec2(list[from].easting, list[from].northing))
                        : k > to ? (runOn ? RunOn(list[to - 1], list[to]) : new vec2(list[to].easting, list[to].northing))
                        : new vec2(list[k].easting, list[k].northing);
                    bool seen = ProjectToScreen(at.easting, at.northing, out double sx, out double sy);
                    double x = sx - HudSide - halfW;
                    px[(k - from + 1) * 2] = seen ? x : double.NaN;
                    px[(k - from + 1) * 2 + 1] = sy;
                    if (seen && allowed(x, sy)) inView = true;
                }
                if (inView) { passes.Add(i); points.Add(px); }
            }
            if (passes.Count == 0) { passRowIndex = -1; return; }

            double tractorX = 0, tractorY = bottom;
            if (ProjectToScreen(pivotAxlePos.easting, pivotAxlePos.northing, out double tx, out double ty)) { tractorX = tx - HudSide - halfW; tractorY = ty; }

            // places of the numbers: X, Y = place on the screen, Key = index in "passes"
            var places = new List<KeyValuePair<int, PointF>>();
            // never over the tractor
            Predicate<KeyValuePair<int, PointF>> onTractor = p => Math.Abs(p.Value.X - tractorX) < 35 && p.Value.Y > tractorY - 85 && p.Value.Y < tractorY + 50;
            bool turning = TurnNumberLine(idx, out vec2 origin, out vec2 direction, out vec2 inward);
            // the line beside the headland; when that is not on the screen, one across the passes beside the tractor
            for (int attempt = 0; turning && attempt < 3; attempt++)
            {
                places.Clear();
                if (attempt > 0)
                {
                    double shift = attempt == 1 ? 110 : -110;
                    origin = new vec2(pivotAxlePos.easting + inward.easting * shift, pivotAxlePos.northing + inward.northing * shift);
                    direction = new vec2(-inward.northing, inward.easting);
                }
                for (int q = 0; q < passes.Count; q++)
                {
                    RunLabel label = recPathLabels[passes[q]];
                    int from = Math.Max(0, label.StartIndex), to = Math.Min(list.Count - 1, label.EndIndex);
                    if (to <= from) continue;
                    // the pass, run straight on at both ends: the headland line can lie beyond them
                    for (int k = from - 1; k <= to; k++)
                    {
                        vec2 p = k < from ? RunOn(list[from + 1], list[from]) : new vec2(list[k].easting, list[k].northing);
                        vec2 n = k == to ? RunOn(list[to - 1], list[to]) : new vec2(list[k + 1].easting, list[k + 1].northing);
                        // the side of the line on which the two points lie
                        double a = (p.easting - origin.easting) * direction.northing - (p.northing - origin.northing) * direction.easting;
                        double b = (n.easting - origin.easting) * direction.northing - (n.northing - origin.northing) * direction.easting;
                        if ((a > 0) == (b > 0)) continue;
                        double t = a / (a - b);
                        if (!ProjectToScreen(p.easting + (n.easting - p.easting) * t, p.northing + (n.northing - p.northing) * t,
                            out double sx, out double sy)) continue;
                        double x = sx - HudSide - halfW;
                        if (!allowed(x, sy)) continue;
                        places.Add(new KeyValuePair<int, PointF>(q, new PointF((float)x, (float)sy)));
                        break;
                    }
                }
                if (places.FindAll(p => !onTractor(p)).Count >= Math.Min(2, passes.Count)) break;
            }

            // when the tractor reaches the line on its new pass, the level row in front of it takes over
            if (current >= 0 && recPath.isFollowingRecPath && IsAlongPass(recPathLabels[current], idx)
                && places.Exists(p => passes[p.Key] == current && (onTractor(p) || Math.Abs(p.Value.X - tractorX) < 25 && p.Value.Y > tractorY))) places.Clear();
            places.RemoveAll(onTractor);

            // the level row, also when the line of the turn is not on the screen
            if (places.Count < Math.Min(2, passes.Count))
            {
                places.Clear();
                // the row that meets the most passes; in front of the tractor and far ahead when equal, never over the
                // tractor, and the row of the last frame stays unless another one is clearly better
                double bestValue = double.MinValue;
                int bestIndex = -1;
                bool isColumn = false;
                for (int c = 0; c < 2; c++)
                {
                    bool column = c == 1;
                    double start = column ? -halfW + 24 : top + 12, end = column ? halfW - 24 : bottom - 12;
                    for (int r = 0; start + r * rowStep <= end; r++)
                    {
                        double at = start + r * rowStep;
                        if (!column && at > tractorY - 90 && at < tractorY + 50) continue;
                        int count = 0;
                        for (int q = 0; q < points.Count; q++)
                            if (!double.IsNaN(PassCrossing(points[q], at, column, column ? tractorY : tractorX, allowed, false))) count++;
                        if (count == 0) continue;
                        double value = count * 10 - (column ? 25 + Math.Abs(at - tractorX) * 0.004 : (at > tractorY ? 35 : 0) + r * 0.06);
                        if (r == passRowIndex && column == passRowIsColumn) value += 12;
                        if (value > bestValue) { bestValue = value; bestIndex = r; isColumn = column; }
                    }
                }
                passRowIndex = bestIndex;
                passRowIsColumn = isColumn;
                if (bestIndex < 0) return;
                double row = (isColumn ? -halfW + 24 : top + 12) + bestIndex * rowStep;
                for (int q = 0; q < passes.Count; q++)
                {
                    double other = PassCrossing(points[q], row, isColumn, isColumn ? tractorY : tractorX, allowed, false);
                    // a pass that ends before the row: straight on from its end, so its number is not missing
                    if (double.IsNaN(other)) other = PassCrossing(points[q], row, isColumn, isColumn ? tractorY : tractorX, allowed, true);
                    if (!double.IsNaN(other)) places.Add(new KeyValuePair<int, PointF>(q, isColumn ? new PointF((float)row, (float)other) : new PointF((float)other, (float)row)));
                }
            }
            if (places.Count == 0) return;

            // digits as large as the distance of the passes allows, but never tiny
            double full = PassNumberHeight / 16.0, unit = full;
            Func<int, double> plateWidth = q => Math.Max(21, recPathLabels[passes[q]].Text.Length * 12 + 6);
            var sorted = new List<KeyValuePair<int, PointF>>(places);
            double spreadX = 0, spreadY = 0;
            foreach (KeyValuePair<int, PointF> p in places)
            {
                spreadX = Math.Max(spreadX, Math.Abs(p.Value.X - places[0].Value.X));
                spreadY = Math.Max(spreadY, Math.Abs(p.Value.Y - places[0].Value.Y));
            }
            sorted.Sort((a, b) => spreadX >= spreadY ? a.Value.X.CompareTo(b.Value.X) : a.Value.Y.CompareTo(b.Value.Y));
            if (sorted.Count > 1)
            {
                var gaps = new List<double>();
                for (int q = 1; q < sorted.Count; q++)
                {
                    PointF a = sorted[q - 1].Value, b = sorted[q].Value;
                    double w = (plateWidth(sorted[q - 1].Key) + plateWidth(sorted[q].Key)) / 2 + 1;
                    gaps.Add(Math.Max(Math.Abs(b.X - a.X) / w, Math.Abs(b.Y - a.Y) / 22));
                }
                gaps.Sort();
                unit = Math.Max(full * 0.7, Math.Min(full, Math.Floor(gaps[gaps.Count / 6] * 20) / 20));
            }

            // the pass being driven and the next ones first, so they keep their place; what then has no room is left out
            places.Sort((a, b) =>
            {
                bool doneA = passes[a.Key] < current, doneB = passes[b.Key] < current;
                return doneA != doneB ? doneA.CompareTo(doneB) : doneA ? b.Key.CompareTo(a.Key) : a.Key.CompareTo(b.Key);
            });

            GL.Disable(EnableCap.Texture2D);
            GL.Enable(EnableCap.Blend);
            GL.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
            var taken = new List<RectangleF>(places.Count);
            foreach (KeyValuePair<int, PointF> place in places)
            {
                int i = passes[place.Key];
                double w = plateWidth(place.Key) * unit, h = 21 * unit;
                var box = new RectangleF((float)(place.Value.X - w / 2), (float)(place.Value.Y - h / 2), (float)w, (float)h);
                if (taken.Exists(o => o.IntersectsWith(box))) continue;
                taken.Add(box);
                passNumberPlaces.Add(new KeyValuePair<int, RectangleF>(i, box));
                DrawPassNumber(recPathLabels[i].Text, box, unit, i == current ? 0 : current >= 0 && i > current ? 1 : 2);
            }
            passNumbersDrawn = Environment.TickCount;
            GL.LineWidth(1.0f);
        }

        // A plate with round ends (a circle where it is as wide as high), larger by "grow" on every side
        private static void DrawRoundPlate(RectangleF box, double grow)
        {
            double r = box.Height / 2.0 + grow, middle = box.Top + box.Height / 2.0;
            double left = box.Left + box.Height / 2.0, right = box.Right - box.Height / 2.0;
            GL.Begin(PrimitiveType.TriangleFan);
            GL.Vertex2((left + right) / 2, middle);
            for (int k = 0; k <= 34; k++)
            {
                int step = k == 34 ? 0 : k;
                double angle = Math.PI / 2 + (step > 16 ? step - 1 : step) * Math.PI / 16;
                GL.Vertex2((step <= 16 ? left : right) + r * Math.Cos(angle), middle - r * Math.Sin(angle));
            }
            GL.End();
        }

        // One pass number on its dark round plate with a soft shadow. state: 0 = the pass being driven, 1 = still to come, 2 = done
        private static void DrawPassNumber(string text, RectangleF box, double unit, int state)
        {
            GL.Color4(0.0, 0.0, 0.0, 0.13);
            for (int k = 3; k > 0; k--) DrawRoundPlate(box, k);
            GL.Color4(0.06, 0.08, 0.12, 0.72);
            DrawRoundPlate(box, 0);

            if (state == 0) GL.Color3(1.0f, 0.84f, 0.31f);
            else if (state == 1) GL.Color3(1.0f, 1.0f, 1.0f);
            else GL.Color3(0.62f, 0.66f, 0.70f);
            GL.LineWidth(1.6f);
            double left = box.Left + box.Width / 2 - (text.Length * 12 - 2) * unit / 2, up = box.Top + 2.5 * unit;
            foreach (char c in text)
            {
                if (c >= '0' && c <= '9')
                    foreach (double[] line in ThinDigits[c - '0'])
                    {
                        GL.Begin(PrimitiveType.LineStrip);
                        for (int k = 0; k + 1 < line.Length; k += 2) GL.Vertex2(left + line[k] * unit, up + line[k + 1] * unit);
                        GL.End();
                    }
                left += 12 * unit;
            }
        }

        /// <summary>
        /// Rebuilds the pass labels when the recorded path changed.
        /// Returns false if there is nothing to number (no path or a single plain recording).
        /// </summary>
        private bool UpdateRecPathLabels()
        {
            var list = recPath.recList;
            int n = list.Count;
            if (n < 5 || recPath.isRecordOn) return false;

            int key = n ^ list[0].easting.GetHashCode() ^ (list[n - 1].northing.GetHashCode() * 31);
            if (recPathLabels == null || key != recPathLabelKey)
            {
                var pts = new List<PlanPoint>(n);
                foreach (CRecPathPt p in list)
                    pts.Add(new PlanPoint
                    {
                        E = p.easting,
                        N = p.northing,
                        Heading = p.heading,
                        IsWork = p.autoBtnState,
                        IsHeadland = p.autoBtnState && Math.Abs(p.speed - AutoPlanHeadlandSpeed) < 0.05
                    });
                recPathLabels = FieldPlanner.GetRunLabels(pts);
                recPathLabelKey = key;

                // cumulative distance along the path, for progress
                recPathCumLength = new double[n];
                for (int i = 1; i < n; i++)
                    recPathCumLength[i] = recPathCumLength[i - 1] + glm.Distance(list[i - 1].easting, list[i - 1].northing, list[i].easting, list[i].northing);
            }

            // Nothing to number on a single plain recording
            return recPathLabels.Count >= 2;
        }

        /// <summary>
        /// 2D card with the plan progress: current pass, next pass, passes done, remaining distance.
        /// Shown while the recorded path panel is open. Text is ASCII only (OpenGL font).
        /// </summary>
        private void DrawAutoPlanCard()
        {
            if (!IsPlanCardShown) return;
            if (!panelDrag.Visible && !recPath.isDrivingRecordedPath) return;
            if (!UpdateRecPathLabels()) return;

            int n = recPath.recList.Count;
            int idx = recPath.PlanIndex;
            if (idx < 0) idx = 0;
            if (idx >= n) idx = n - 1;

            int totalPasses = 0, donePasses = 0;
            foreach (RunLabel l in recPathLabels)
            {
                if (l.IsHeadland) continue;
                totalPasses++;
                if (l.EndIndex < idx) donePasses++;
            }

            double total = recPathCumLength[n - 1];
            double done = recPathCumLength[idx];
            int percent = total > 0 ? (int)Math.Round(done * 100.0 / total) : 0;
            int passNo = Math.Min(totalPasses, donePasses + 1);

            string[] lines =
            {
                T("Pass ", "Prohod ") + passNo + "/" + totalPasses,
                "km " + (done / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + "/" + (total / 1000.0).ToString("0.0", CultureInfo.InvariantCulture)
            };

            // small card in the upper right corner, below the name of the active track, left of
            // the zoom buttons
            double size = 0.9;
            int lineH = 30;
            int width = 210;
            int height = lineH * lines.Length + 16;
            double left = HudWidth / 2.0 - 75 - width;
            double top = 36;

            GL.Color4(0.12, 0.14, 0.17, 0.85);
            GL.Begin(PrimitiveType.Quads);
            GL.Vertex2(left, top);
            GL.Vertex2(left + width, top);
            GL.Vertex2(left + width, top + height);
            GL.Vertex2(left, top + height);
            GL.End();

            // progress bar along the bottom edge of the card
            GL.Color4(0.25, 0.49, 0.31, 0.95);
            GL.Begin(PrimitiveType.Quads);
            GL.Vertex2(left, top + height - 6);
            GL.Vertex2(left + width * percent / 100.0, top + height - 6);
            GL.Vertex2(left + width * percent / 100.0, top + height);
            GL.Vertex2(left, top + height);
            GL.End();

            GL.Color3(1.0f, 1.0f, 1.0f);
            for (int i = 0; i < lines.Length; i++)
                font.DrawText(left + 12, top + 6 + i * lineH, lines[i], size);
        }

        /// <summary>
        /// Full lock turning radius and front reach of the vehicle for the short three point turn
        /// (KK): radius of the rear axle at the maximum steer angle, with a small margin so the
        /// steering can still correct.
        /// </summary>
        public static void ApplyVehicleTurn(FieldPlanSettings settings)
        {
            double wheelbase = Properties.VehicleSettings.Default.setVehicle_wheelbase;
            double maxSteer = Properties.VehicleSettings.Default.setVehicle_maxSteerAngle;
            if (wheelbase < 0.5 || maxSteer < 10 || maxSteer > 80) return;
            settings.FullLockRadius = 1.15 * wheelbase / Math.Tan(maxSteer * Math.PI / 180.0);
            settings.FrontReach = wheelbase + 1.0;
            settings.Wheelbase = wheelbase;
        }

        /// <summary>Big "REVERSE" sign while the recorded path goes backwards (driver shifts gear).</summary>
        private void DrawReverseHint()
        {
            if (!recPath.isFollowingRecPath || recPath.recList.Count == 0) return;
            int c = Math.Max(0, Math.Min(recPath.recList.Count - 1, recPath.currentPositonIndex));
            // also warn a few metres before the direction changes
            bool now = recPath.recList[c].speed < 0;
            bool soon = false;
            for (int i = c; i < Math.Min(recPath.recList.Count, c + 6) && !now; i++)
                if (recPath.recList[i].speed < 0) soon = true;
            if (!now && !soon) return;

            string text = now ? T("< REVERSE", "< VOŽNJA UNAZAD") : T("STOP - REVERSE NEXT", "STANI - SLIJEDI UNAZAD");
            double size = 2.2;
            double w = text.Length * AgOpenGPS.Core.DrawLib.Font.CharXSpacing * size + 30;
            double h = AgOpenGPS.Core.DrawLib.Font.GlyphHeight * size + 16;
            double left = -w / 2, top = HudHeight * 0.22;
            GL.Enable(EnableCap.Blend);
            if (now) GL.Color4(0.75, 0.1, 0.1, 0.85); else GL.Color4(0.85, 0.55, 0.05, 0.85);
            GL.Begin(PrimitiveType.Quads);
            GL.Vertex2(left, top);
            GL.Vertex2(left + w, top);
            GL.Vertex2(left + w, top + h);
            GL.Vertex2(left, top + h);
            GL.End();
            GL.Color3(1.0f, 1.0f, 1.0f);
            font.DrawText(left + 15, top + 8, text, size);
        }

        private const int MiniMapWidth = 300;
        private const int MiniMapHeight = 280;
        private bool miniMapDragging;
        private Point miniMapDragOffset;

        // Mini map position in map pixels (left/top), kept inside the map; with the modern layout it lies in the upper left
        // corner of the map, behind the buttons
        private int MiniMapX => IsMapLayout ? -HudSide : Math.Max(0, Math.Min(HudWidth - MiniMapWidth, Properties.Settings.Default.setDisplay_miniMapX));
        private int MiniMapY => IsMapLayout ? 0 : Math.Max(0, Math.Min(HudHeight - MiniMapHeight, Properties.Settings.Default.setDisplay_miniMapY));
        private int MiniMapLeftOffset => MiniMapX;
        private int MiniMapTop => MiniMapY;

        private bool IsMiniMapShown =>
            Properties.Settings.Default.setDisplay_planMiniMap && (panelDrag.Visible || recPath.isDrivingRecordedPath)
            && recPath.recList.Count > 4 && !recPath.isRecordOn;

        /// <summary>
        /// Overview of the whole field like the main map: boundary, worked area (coverage),
        /// the plan, the vehicle. Turns with the vehicle (driving direction up) and can be dragged.
        /// Drawn in its own viewport with its own projection.
        /// </summary>
        private void DrawPlanMiniMap()
        {
            if (!IsMiniMapShown) return;

            var list = recPath.recList;
            int n = list.Count;

            // field centre and radius (rotation proof fit)
            double minE = double.MaxValue, maxE = double.MinValue, minN = double.MaxValue, maxN = double.MinValue;
            var fence = bnd.bndList.Count > 0 ? bnd.bndList[0].fenceLine : null;
            if (fence != null && fence.Count > 2)
            {
                foreach (vec3 p in fence)
                {
                    minE = Math.Min(minE, p.easting); maxE = Math.Max(maxE, p.easting);
                    minN = Math.Min(minN, p.northing); maxN = Math.Max(maxN, p.northing);
                }
            }
            else
            {
                foreach (CRecPathPt p in list)
                {
                    minE = Math.Min(minE, p.easting); maxE = Math.Max(maxE, p.easting);
                    minN = Math.Min(minN, p.northing); maxN = Math.Max(maxN, p.northing);
                }
            }
            if (maxE - minE < 1 || maxN - minN < 1) return;
            double cx = (minE + maxE) / 2, cy = (minN + maxN) / 2;
            double radius = 0.5 * Math.Sqrt((maxE - minE) * (maxE - minE) + (maxN - minN) * (maxN - minN)) * 1.05;

            int x = MiniMapX, y = MiniMapY;

            double left = -HudWidth / 2.0 + x;

            // own viewport and projection: field fitted, vehicle heading up
            GL.Viewport(HudSide + x, HudBottom + HudHeight - y - MiniMapHeight, MiniMapWidth, MiniMapHeight);
            GL.MatrixMode(MatrixMode.Projection);
            GL.PushMatrix();
            GL.LoadIdentity();
            double aspect = (double)MiniMapWidth / MiniMapHeight;
            GL.Ortho(-radius * aspect, radius * aspect, -radius, radius, -10, 10);
            GL.MatrixMode(MatrixMode.Modelview);
            GL.PushMatrix();
            GL.LoadIdentity();

            // background
            GL.Disable(EnableCap.Texture2D);
            GL.Enable(EnableCap.Blend);
            GL.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
            GL.Color4(0.12, 0.14, 0.17, IsMapLayout ? 0.72 : 0.88);
            GL.Begin(PrimitiveType.Quads);
            GL.Vertex2(-radius * aspect, -radius);
            GL.Vertex2(radius * aspect, -radius);
            GL.Vertex2(radius * aspect, radius);
            GL.Vertex2(-radius * aspect, radius);
            GL.End();

            // rotating with the vehicle (vehicle heading up) or north up
            if (Properties.Settings.Default.setDisplay_miniMapRotate)
                GL.Rotate(glm.toDegrees(pivotAxlePos.heading), 0, 0, 1);
            GL.Translate(-cx, -cy, 0);

            // worked area, like the main map (first entry of each patch holds the colour)
            for (int j = 0; j < triStrip.Count; j++)
            {
                foreach (var triList in triStrip[j].patchList)
                {
                    int count = triList.Count;
                    if (count < 4) continue;
                    GL.Color4((byte)triList[0].easting, (byte)triList[0].northing, (byte)triList[0].heading, (byte)200);
                    GL.Begin(PrimitiveType.TriangleStrip);
                    for (int i = 1; i < count; i++) GL.Vertex3(triList[i].easting, triList[i].northing, 0);
                    GL.End();
                }
            }

            // boundary
            if (fence != null && fence.Count > 2)
            {
                GL.LineWidth(2);
                GL.Color3(0.92f, 0.92f, 0.92f);
                GL.Begin(PrimitiveType.LineLoop);
                foreach (vec3 p in fence) GL.Vertex3(p.easting, p.northing, 0);
                GL.End();
            }

            // plan: what is still ahead, passes yellow, turns grey
            int idx = recPath.PlanIndex;
            int step = Math.Max(1, n / 4000);
            GL.LineWidth(1.2f);
            GL.Begin(PrimitiveType.LineStrip);
            for (int i = Math.Max(0, idx); i < n; i += step)
            {
                CRecPathPt p = list[i];
                if (p.autoBtnState) GL.Color3(0.98f, 0.88f, 0.40f);
                else GL.Color3(0.60f, 0.63f, 0.67f);
                GL.Vertex3(p.easting, p.northing, 0);
            }
            GL.End();

            // vehicle
            GL.PointSize(10.0f);
            GL.Begin(PrimitiveType.Points);
            GL.Color3(1.0f, 0.32f, 0.32f);
            GL.Vertex3(pivotAxlePos.easting, pivotAxlePos.northing, 0);
            GL.End();
            GL.PointSize(1.0f);
            GL.LineWidth(1);

            // back to the full map
            GL.PopMatrix();
            GL.MatrixMode(MatrixMode.Projection);
            GL.PopMatrix();
            GL.MatrixMode(MatrixMode.Modelview);
            GL.Viewport(HudSide, HudBottom, HudWidth, HudHeight);

            DrawMiniMapRotateButton(left, y);
        }

        private const int MiniMapButton = 40;

        private Rectangle MiniMapRotateButtonRect =>
            new Rectangle(MiniMapX + MiniMapWidth - MiniMapButton - 4, MiniMapY + 4, MiniMapButton, MiniMapButton);

        /// <summary>
        /// Compass button in the corner of the mini map: the arrow shows north; green = map locked
        /// north up, dark = map turns with the vehicle. Tap to switch.
        /// </summary>
        private void DrawMiniMapRotateButton(double mapLeft, int mapTop)
        {
            bool rotate = Properties.Settings.Default.setDisplay_miniMapRotate;
            double bx = mapLeft + MiniMapWidth - MiniMapButton - 4, by = mapTop + 4;
            if (rotate) GL.Color4(0.20, 0.24, 0.28, 0.95); else GL.Color4(0.18, 0.49, 0.20, 0.95);
            GL.Begin(PrimitiveType.Quads);
            GL.Vertex2(bx, by);
            GL.Vertex2(bx + MiniMapButton, by);
            GL.Vertex2(bx + MiniMapButton, by + MiniMapButton);
            GL.Vertex2(bx, by + MiniMapButton);
            GL.End();

            // north arrow (screen y grows downwards)
            double cxs = bx + MiniMapButton / 2.0, cys = by + MiniMapButton / 2.0;
            double a = rotate ? pivotAxlePos.heading : 0.0;   // north turns with the map
            double sa = Math.Sin(a), ca = Math.Cos(a);
            Vector2Point(cxs, cys, sa, ca, 0, -15, out double tx, out double ty);
            Vector2Point(cxs, cys, sa, ca, -7, 8, out double lx, out double ly);
            Vector2Point(cxs, cys, sa, ca, 7, 8, out double rx, out double ry);
            GL.Color3(1.0f, 0.32f, 0.32f);
            GL.Begin(PrimitiveType.Triangles);
            GL.Vertex2(tx, ty); GL.Vertex2(lx, ly); GL.Vertex2(cxs, cys);
            GL.End();
            GL.Color3(0.92f, 0.92f, 0.92f);
            GL.Begin(PrimitiveType.Triangles);
            GL.Vertex2(tx, ty); GL.Vertex2(cxs, cys); GL.Vertex2(rx, ry);
            GL.End();
        }

        // point (dx, dy) around the centre, rotated by the angle (screen coordinates)
        private static void Vector2Point(double cx, double cy, double sa, double ca, double dx, double dy, out double x, out double y)
        {
            // map rotation is clockwise by the heading on screen, so north turns anticlockwise
            x = cx + dx * ca + dy * sa;
            y = cy - dx * sa + dy * ca;
        }

        private void ToggleMiniMapRotate()
        {
            Properties.Settings.Default.setDisplay_miniMapRotate = !Properties.Settings.Default.setDisplay_miniMapRotate;
            Properties.Settings.Default.Save();
            if (miniMapRotateItem != null) miniMapRotateItem.Checked = Properties.Settings.Default.setDisplay_miniMapRotate;
            oglMain.Invalidate();
        }

        private ToolStripMenuItem miniMapRotateItem;

        // Dragging the mini map (left button / finger inside it)
        private void HookMiniMapDrag()
        {
            oglMain.MouseDown += (s, e) =>
            {
                if (e.Button != MouseButtons.Left || !IsMiniMapShown) return;
                if (MiniMapRotateButtonRect.Contains(e.X - HudSide, e.Y))
                {
                    ToggleMiniMapRotate();
                    return;
                }
                if (IsMapLayout) return;   // it has its fixed place there
                int hx = e.X - HudSide;
                if (hx >= MiniMapX && hx <= MiniMapX + MiniMapWidth && e.Y >= MiniMapY && e.Y <= MiniMapY + MiniMapHeight)
                {
                    miniMapDragging = true;
                    miniMapDragOffset = new Point(hx - MiniMapX, e.Y - MiniMapY);
                }
            };
            oglMain.MouseMove += (s, e) =>
            {
                if (!miniMapDragging) return;
                Properties.Settings.Default.setDisplay_miniMapX = e.X - HudSide - miniMapDragOffset.X;
                Properties.Settings.Default.setDisplay_miniMapY = e.Y - miniMapDragOffset.Y;
                oglMain.Invalidate();
            };
            oglMain.MouseUp += (s, e) =>
            {
                if (!miniMapDragging) return;
                miniMapDragging = false;
                Properties.Settings.Default.setDisplay_miniMapX = MiniMapX;
                Properties.Settings.Default.setDisplay_miniMapY = MiniMapY;
                Properties.Settings.Default.Save();
            };
        }

        private void AddMiniMapMenu()
        {
            var item = new ToolStripMenuItem
            {
                Text = T("Plan mini map", "Mala karta plana"),
                Font = menustripLanguage.Font,
                Size = menustripLanguage.Size,
                CheckOnClick = true,
                Checked = Properties.Settings.Default.setDisplay_planMiniMap
            };
            item.Click += (s, e) =>
            {
                Properties.Settings.Default.setDisplay_planMiniMap = item.Checked;
                Properties.Settings.Default.Save();
            };
            int i = fileToolStripMenuItem.DropDownItems.IndexOf(menustripLanguage);
            fileToolStripMenuItem.DropDownItems.Insert(i + 1, item);

            miniMapRotateItem = new ToolStripMenuItem
            {
                Text = T("Mini map: turn with the vehicle", "Mala karta: okretanje s vozilom"),
                Font = menustripLanguage.Font,
                Size = menustripLanguage.Size,
                Checked = Properties.Settings.Default.setDisplay_miniMapRotate
            };
            miniMapRotateItem.Click += (s, e) => ToggleMiniMapRotate();
            fileToolStripMenuItem.DropDownItems.Insert(i + 2, miniMapRotateItem);

            HookMiniMapDrag();
        }

        private static string RunName(RunLabel l)
        {
            return l.IsHeadland ? T("Headland ", "Uvratine ") + l.Text : T("Pass ", "Prohod ") + l.Text;
        }

        /// <summary>Adds the first pass line as a new curve track (not activated).</summary>
        /// <summary>
        /// After the recorded path of a plan is finished: the nearest of the headland tracks
        /// (uvratina1, uvratina2, ... also from the AutoRouter export) becomes the active guidance line.
        /// </summary>
        public void SwitchToNearestHeadlandTrack()
        {
            int best = -1;
            double bestDist = double.MaxValue;
            for (int i = 0; i < trk.gArr.Count; i++)
            {
                CTrk t = trk.gArr[i];
                if (!IsHeadlandTrackName(t.name)) continue;
                foreach (vec3 p in t.curvePts)
                {
                    double d = glm.Distance(p.easting, p.northing, pivotAxlePos.easting, pivotAxlePos.northing);
                    if (d < bestDist) { bestDist = d; best = i; }
                }
            }
            if (best < 0) return;
            trk.gArr[best].isVisible = true;
            trk.idx = best;
            curve.isCurveValid = false;
            ABLine.isABValid = false;
            yt.ResetYouTurn();
            PanelUpdateRightAndBottom();
            Log.EventWriter("Auto field plan: path finished, guidance on " + trk.gArr[best].name);
        }

        private DateTime lastHeadlandSwitchCheck = DateTime.MinValue;

        // Distance from the vehicle to a track's points
        private double DistanceToTrack(CTrk t)
        {
            double best = double.MaxValue;
            foreach (vec3 p in t.curvePts)
                best = Math.Min(best, glm.Distance(p.easting, p.northing, pivotAxlePos.easting, pivotAxlePos.northing));
            return best;
        }

        // headland tracks: "uvratina" followed by a number (uvratina1, uvratina2, uvratina3 ...)
        private static bool IsHeadlandTrackName(string name)
        {
            if (string.IsNullOrEmpty(name) || !name.StartsWith("uvratina", StringComparison.Ordinal) || name.Length == 8) return false;
            for (int i = 8; i < name.Length; i++) if (!char.IsDigit(name[i])) return false;
            return true;
        }

        /// <summary>
        /// Guidance on a headland track (uvratinaN): when the vehicle comes to another headland (much
        /// nearer to its track than to the active one), the nearest such track becomes the active one.
        /// Checked once a second.
        /// </summary>
        private void AutoSwitchHeadlandTrack()
        {
            // never under a steering autopilot: the line would jump
            if (recPath.isDrivingRecordedPath || isBtnAutoSteerOn) return;
            if (trk.idx < 0 || trk.idx >= trk.gArr.Count) return;
            if (!IsHeadlandTrackName(trk.gArr[trk.idx].name)) return;
            if ((DateTime.Now - lastHeadlandSwitchCheck).TotalSeconds < 1.0) return;
            lastHeadlandSwitchCheck = DateTime.Now;

            int other = -1;
            double dOther = double.MaxValue;
            for (int i = 0; i < trk.gArr.Count; i++)
            {
                if (i == trk.idx || !IsHeadlandTrackName(trk.gArr[i].name)) continue;
                double d = DistanceToTrack(trk.gArr[i]);
                if (d < dOther) { dOther = d; other = i; }
            }
            if (other < 0) return;
            double dCur = DistanceToTrack(trk.gArr[trk.idx]);
            double w = Math.Max(1.0, tool.width);
            // clearly at the other headland: near its track, well away from the active one
            if (dOther < 3.0 * w && dCur > dOther + 4.0 * w)
            {
                trk.gArr[other].isVisible = true;
                trk.idx = other;
                curve.isCurveValid = false;
                ABLine.isABValid = false;
                yt.ResetYouTurn();
                PanelUpdateRightAndBottom();
                Log.EventWriter("Auto field plan: headland reached, guidance on " + trk.gArr[other].name);
            }
        }

        private int AddAutoPlanTrack(List<V2> line, bool second = false, string fixedName = null, bool closed = false)
        {
            var des = new List<vec3>(line.Count);
            foreach (V2 p in line) des.Add(new vec3(p.E, p.N, 0));
            CABCurve.MakePointMinimumSpacing(ref des, 1.6);
            CABCurve.CalculateHeadings(ref des);
            if (des.Count < 4) return -1;

            double x = 0, y = 0;
            foreach (vec3 pt in des) { x += Math.Cos(pt.heading); y += Math.Sin(pt.heading); }
            double heading = Math.Atan2(y, x);
            if (heading < 0) heading += glm.twoPI;

            var track = new CTrk
            {
                mode = closed ? TrackMode.bndCurve : TrackMode.Curve,
                heading = heading,
                ptA = new vec2(des[0].easting, des[0].northing),
                ptB = new vec2(des[des.Count - 1].easting, des[des.Count - 1].northing),
                isVisible = true,
                name = (second ? "Auto plan 2 " : "Auto plan ") + Math.Round(glm.toDegrees(heading), 1).ToString(CultureInfo.InvariantCulture) + "\u00B0"
            };

            // tail extensions like every curve track
            // (a closed loop around the field has none)
            if (!closed) curve.AddFirstLastPoints(ref des);
            CABCurve.CalculateHeadings(ref des);
            track.curvePts.AddRange(des);

            // tracks of earlier plans would not match these passes: kept, but hidden (in the
            // background, they can be switched visible again in the track list)
            if (!second)
                foreach (CTrk old in trk.gArr)
                    if (old.name != null && (old.name.StartsWith("Auto plan ") || old.name == "Auto_L" || old.name == "Auto_D")) old.isVisible = false;
            // a track with this fixed name from an earlier plan is replaced
            if (fixedName != null)
            {
                track.name = fixedName;
                for (int i = trk.gArr.Count - 1; i >= 0; i--)
                {
                    if (trk.gArr[i].name != fixedName) continue;
                    trk.gArr.RemoveAt(i);
                    if (trk.idx == i) trk.idx = -1;
                    else if (trk.idx > i) trk.idx--;
                }
            }
            trk.gArr.Add(track);
            FileSaveTracks();
            Log.EventWriter("Auto field plan: track added " + track.name);
            return trk.gArr.Count - 1;
        }

        /// <summary>
        /// Uses the inner edge of the planned headland as the app's headland line, switches the
        /// headland on and lets it switch the sections off (they stay off in the headland).
        /// </summary>
        // the headland line set by the auto plan is drawn dashed, only where it is off the boundary
        public bool planHeadlandDashed;

        private List<vec3> planDashCache;
        private List<vec3> planDashSource;
        private int planDashSourceCount;

        private void DrawPlanHeadlandDashed()
        {
            if (bnd.bndList.Count == 0) return;
            var hd = bnd.bndList[0].hdLine;
            var fence = bnd.bndList[0].fenceLine;
            int n = hd.Count;
            if (n < 3 || fence.Count < 3) return;

            // dashes worked out once per headland line
            if (planDashCache == null || !ReferenceEquals(planDashSource, hd) || planDashSourceCount != n)
            {
                planDashCache = new List<vec3>();
                planDashSource = hd;
                planDashSourceCount = n;
                const double dash = 3.0, gap = 2.0;
                double phase = 0;
                for (int i = 0; i < n; i++)
                {
                    vec3 a = hd[i], b = hd[(i + 1) % n];
                    if (DistToFence(a, fence) < 0.5 && DistToFence(b, fence) < 0.5) { phase = 0; continue; }
                    double len = Math.Sqrt((b.easting - a.easting) * (b.easting - a.easting) + (b.northing - a.northing) * (b.northing - a.northing));
                    if (len < 1e-6) continue;
                    double t = 0;
                    while (t < len)
                    {
                        double cycle = phase % (dash + gap);
                        double stepLen = cycle < dash ? Math.Min(dash - cycle, len - t) : Math.Min(dash + gap - cycle, len - t);
                        if (cycle < dash)
                        {
                            planDashCache.Add(new vec3(a.easting + (b.easting - a.easting) * t / len, a.northing + (b.northing - a.northing) * t / len, 0));
                            planDashCache.Add(new vec3(a.easting + (b.easting - a.easting) * (t + stepLen) / len, a.northing + (b.northing - a.northing) * (t + stepLen) / len, 0));
                        }
                        t += stepLen;
                        phase += stepLen;
                    }
                }
            }

            GL.Begin(PrimitiveType.Lines);
            foreach (vec3 p in planDashCache) GL.Vertex3(p.easting, p.northing, 0);
            GL.End();
        }

        private static double DistToFence(vec3 p, List<vec3> fence)
        {
            double best = double.MaxValue;
            int n = fence.Count;
            for (int i = 0; i < n; i++)
            {
                vec3 a = fence[i], b = fence[(i + 1) % n];
                double dx = b.easting - a.easting, dy = b.northing - a.northing;
                double l2 = dx * dx + dy * dy;
                double u = l2 > 1e-12 ? ((p.easting - a.easting) * dx + (p.northing - a.northing) * dy) / l2 : 0;
                u = Math.Max(0, Math.Min(1, u));
                double ex = a.easting + u * dx - p.easting, ey = a.northing + u * dy - p.northing;
                best = Math.Min(best, ex * ex + ey * ey);
            }
            return Math.Sqrt(best);
        }

        /// <summary>Sets the app's headland line of the outer boundary to a closed loop and saves it.</summary>
        private bool SetHeadlandLine(List<V2> work)
        {
            if (work == null || work.Count < 10 || bnd.bndList.Count == 0) return false;

            var hd = bnd.bndList[0].hdLine;
            hd.Clear();
            int n = work.Count;
            for (int i = 0; i < n; i++)
            {
                V2 a = work[i], b = work[(i + 1) % n];
                double heading = Math.Atan2(b.E - a.E, b.N - a.N);
                if (heading < 0) heading += glm.twoPI;
                hd.Add(new vec3(a.E, a.N, heading));
            }
            FileSaveHeadland();
            return true;
        }

        private void ApplyPlanHeadland(List<V2> work)
        {
            planHeadlandDashed = false;
            planDashCache = null;
            if (!SetHeadlandLine(work)) return;

            if (!bnd.isHeadlandOn) btnHeadlandOnOff.PerformClick();
            if (!cboxIsSectionControlled.Checked)
            {
                cboxIsSectionControlled.Checked = true;
                cboxIsSectionControlled_Click(cboxIsSectionControlled, EventArgs.Empty);
            }
            Log.EventWriter("Auto field plan: headland line set from the plan, sections controlled by headland");
        }

        /// <summary>Makes a track the active guidance line and switches the automatic U-turn on.</summary>
        private void ActivateTrackWithUTurn(int idx)
        {
            // a running recorded path would fight the guidance line
            if (recPath.isDrivingRecordedPath) btnPathGoStop.PerformClick();
            if (panelDrag.Visible) panelDrag.Visible = false;

            curve.isCurveValid = false;
            ABLine.isABValid = false;
            curve.desList?.Clear();
            if (yt.isYouTurnBtnOn) btnAutoYouTurn.PerformClick();

            trk.idx = idx;
            yt.ResetYouTurn();
            PanelUpdateRightAndBottom();

            if (!yt.isYouTurnBtnOn) btnAutoYouTurn.PerformClick();
            Log.EventWriter("Auto field plan: guidance line active " + trk.gArr[idx].name);
        }

        private static string OrderText(string order)
        {
            if (!IsCroatian) return order;
            if (order == "neighbour passes") return "susjedni prohodi (omega okreti)";
            if (order == "shortest turns") return "najkraći okreti (preskakanje redova)";
            if (order != null && order.StartsWith("skip passes")) return "preskakanje redova";
            return order;
        }
    }
}
