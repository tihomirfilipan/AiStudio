using AgLibrary.Logging;
using AgOpenGPS.Core.DrawLib;
using AgOpenGPS.Core.Drawing;
using AgOpenGPS.Core.Models;
using AgOpenGPS.IO;
using OpenTK.Graphics.OpenGL;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AgOpenGPS
{
    /// <summary>
    /// Map shown on the main screen while no field is open:
    /// satellite background around the view, outlines and names of all saved fields
    /// (click a field to open it), and a free view mode to pan (drag) and rotate the map.
    /// </summary>
    public partial class FormGPS
    {
        private class SavedFieldOutline
        {
            public string Name;
            public string FieldFile;
            public List<List<Wgs84>> RingsWgs = new List<List<Wgs84>>();
            // rings in the current local plane, rebuilt when the plane changes
            public List<List<vec2>> Rings = new List<List<vec2>>();
            public double MinE, MaxE, MinN, MaxN;
            public double LabelE, LabelN;   // a point inside the field for the name
            public double LongSide;         // longer side of the bounding box, m
            public double Area => (MaxE - MinE) * (MaxN - MinN);
        }

        // ---- saved fields ----
        private List<SavedFieldOutline> savedFields;
        private LocalPlane savedFieldsPlane;
        private bool savedFieldsLoading;
        private bool fieldBrowserWasJobStarted = true;

        // ---- free view (pan / rotate) ----
        public bool isFreeView;
        private double freeE, freeN, freeHeadingDeg;
        private bool freeViewSavedFollow;
        private bool freeViewDefault = true;   // moving the map is on whenever no field is open
        private bool freeViewFollows;          // the view stays with the vehicle until the map is moved

        // ---- picking ----
        private readonly double[] fbModel = new double[16];
        private readonly double[] fbProj = new double[16];
        private bool fbMatricesValid;
        private Point fbDownPoint;
        private bool fbMouseDown, fbDragging;
        private double[] fbDownInverse;
        private double fbDownE, fbDownN;

        // ---- buttons ----
        private FlowLayoutPanel panelFieldBrowser;
        private Button btnFreeView;

        private static readonly Color FbButtonColor = Color.FromArgb(38, 50, 56);
        private static readonly Color FbButtonActive = Color.FromArgb(46, 125, 50);

        private bool IsFieldBrowserOn => Properties.Settings.Default.setDisplay_fieldBrowser;

        /// <summary>Camera look-at used by the main OpenGL view.</summary>
        private void SetMainCameraLookAt()
        {
            if (isFreeView && !isJobStarted && freeViewFollows)
            {
                freeE = pivotAxlePos.easting;
                freeN = pivotAxlePos.northing;
                freeHeadingDeg = freeViewSavedFollow ? camHeading : 0;
            }
            if (isFreeView && !isJobStarted)
                camera.SetLookAt(freeE, freeN, freeHeadingDeg);
            else
                camera.SetLookAt(pivotAxlePos.easting, pivotAxlePos.northing, camHeading);
        }

        /// <summary>View buttons: driving direction up, or north up.</summary>
        private void SetViewFollowsDirection(bool follow)
        {
            if (!isFreeView)
            {
                camera.FollowDirectionHint = follow;
                return;
            }
            freeViewSavedFollow = follow;
            freeHeadingDeg = follow ? camHeading : 0;
        }

        /// <summary>Heading to use for 3D text, so it reads upright on screen.</summary>
        private double ViewHeadingDeg => (isFreeView && !isJobStarted) ? freeHeadingDeg : camHeading;

        #region Menu and buttons

        private void AddFieldBrowserMenu()
        {
            var item = new ToolStripMenuItem
            {
                Text = T("Fields on map (no field open)", "Polja na karti (bez otvorenog polja)"),
                Font = menustripLanguage.Font,
                Size = menustripLanguage.Size,
                CheckOnClick = true,
                Checked = Properties.Settings.Default.setDisplay_fieldBrowser
            };
            item.Click += (s, e) =>
            {
                Properties.Settings.Default.setDisplay_fieldBrowser = item.Checked;
                Properties.Settings.Default.Save();
                if (!item.Checked) SetFreeView(false);
                savedFields = null;
            };
            int i = fileToolStripMenuItem.DropDownItems.IndexOf(menustripLanguage);
            fileToolStripMenuItem.DropDownItems.Insert(i + 1, item);

            CreateFieldBrowserButtons();

            oglMain.MouseDown += FieldBrowser_MouseDown;
            oglMain.MouseMove += FieldBrowser_MouseMove;
            oglMain.MouseUp += FieldBrowser_MouseUp;
            oglMain.MouseLeave += (s, e) =>
            {
                if (hoverField == null) return;
                hoverField = null;
                oglMain.Invalidate();
            };
        }

        private void CreateFieldBrowserButtons()
        {
            panelFieldBrowser = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                BackColor = Color.FromArgb(20, 26, 30),
                Padding = new Padding(4),
                Visible = false,
                Tag = "modern-themed"
            };

            btnFreeView = MakeFbButton("✥ " + T("Move map", "Pomicanje"), 170, "Segoe UI");
            btnFreeView.Click += (s, e) => SetFreeView(!isFreeView);

            Button left = MakeFbButton("↺", 60, "Segoe UI Symbol");
            left.Click += (s, e) => RotateFreeView(-15);
            Button right = MakeFbButton("↻", 60, "Segoe UI Symbol");
            right.Click += (s, e) => RotateFreeView(15);
            Button north = MakeFbButton("N", 60, "Segoe UI");
            north.Click += (s, e) =>
            {
                if (!isFreeView) SetFreeView(true);
                freeViewFollows = false;
                freeHeadingDeg = 0;
                oglMain.Invalidate();
            };
            Button home = MakeFbButton("⌖ " + T("Vehicle", "Vozilo"), 130, "Segoe UI");
            home.Click += (s, e) =>
            {
                freeViewFollows = true;
                oglMain.Invalidate();
            };

            panelFieldBrowser.Controls.AddRange(new Control[] { btnFreeView, left, right, north, home });
            Controls.Add(panelFieldBrowser);
            panelFieldBrowser.BringToFront();
        }

        private Button MakeFbButton(string text, int width, string fontName)
        {
            var b = new Button
            {
                Text = text,
                Size = new Size(width, 52),
                Margin = new Padding(3),
                FlatStyle = FlatStyle.Flat,
                BackColor = FbButtonColor,
                ForeColor = Color.White,
                Font = new System.Drawing.Font(fontName, 14F, FontStyle.Bold),
                Tag = "modern-themed",
                TabStop = false
            };
            b.FlatAppearance.BorderColor = Color.FromArgb(84, 110, 122);
            return b;
        }

        private void RotateFreeView(double deg)
        {
            if (!isFreeView) SetFreeView(true);
            freeViewFollows = false;
            freeHeadingDeg = (freeHeadingDeg + deg) % 360.0;
            if (freeHeadingDeg < 0) freeHeadingDeg += 360.0;
            oglMain.Invalidate();
        }

        private void SetFreeView(bool on)
        {
            if (on == isFreeView) return;
            if (on)
            {
                freeViewFollows = true;
                freeE = pivotAxlePos.easting;
                freeN = pivotAxlePos.northing;
                freeHeadingDeg = camera.FollowDirectionHint ? camHeading : 0;
                freeViewSavedFollow = camera.FollowDirectionHint;
                camera.FollowDirectionHint = true;
            }
            else
            {
                camera.FollowDirectionHint = freeViewSavedFollow;
            }
            isFreeView = on;
            if (btnFreeView != null) btnFreeView.BackColor = on ? FbButtonActive : FbButtonColor;
            oglMain.Invalidate();
        }

        private void UpdateFieldBrowserPanel(bool show)
        {
            if (panelFieldBrowser == null) return;
            if (panelFieldBrowser.Visible != show) panelFieldBrowser.Visible = show;
            if (!show) return;

            int x = oglMain.Left + (oglMain.Width - panelFieldBrowser.Width) / 2;
            int y = oglMain.Top + 8;
            if (panelFieldBrowser.Left != x || panelFieldBrowser.Top != y) panelFieldBrowser.Location = new Point(x, y);
            if (Controls.GetChildIndex(panelFieldBrowser) != 0) panelFieldBrowser.BringToFront();
        }

        #endregion

        #region Drawing

        /// <summary>
        /// Called in the 3D part of the main paint, right after the world grid.
        /// Draws only while no field is open.
        /// </summary>
        private void DrawFieldBrowser()
        {
            try
            {
                DrawFieldBrowserCore();
            }
            catch (Exception ex)
            {
                // never break the main view because of the field map
                Log.EventWriter("Field browser: draw failed " + ex.Message);
                FreeAllSatChunks();
                GL.Disable(EnableCap.Texture2D);
                GL.LineWidth(1);
            }
        }

        private void DrawFieldBrowserCore()
        {
            GL.GetDouble(GetPName.ModelviewMatrix, fbModel);
            GL.GetDouble(GetPName.ProjectionMatrix, fbProj);
            fbMatricesValid = true;

            if (isJobStarted || !IsFieldBrowserOn)
            {
                if (isFreeView) SetFreeView(false);
                if (pickStartField != null) EndPickStart();
                UpdateFieldBrowserPanel(false);
                fieldBrowserWasJobStarted = isJobStarted;
                freeViewDefault = true;
                return;
            }

            // reload the field list each time a field was closed (new or changed fields)
            if (fieldBrowserWasJobStarted)
            {
                fieldBrowserWasJobStarted = false;
                savedFields = null;
            }

            if (freeViewDefault)
            {
                freeViewDefault = false;
                SetFreeView(true);
            }

            UpdateFieldBrowserPanel(true);

            LocalPlane plane = AppModel.LocalPlane;
            if (plane == null) return;

            DrawBrowserSatellite(plane);

            if (savedFields == null)
            {
                LoadSavedFieldsAsync();
                return;
            }
            if (!ReferenceEquals(savedFieldsPlane, plane)) ConvertSavedFields(plane);

            double heading = ViewHeadingDeg;

            // line width follows the zoom: thin when far out, thicker close up
            double ppm = PixelsPerMeterAt(isFreeView ? freeE : pivotAxlePos.easting, isFreeView ? freeN : pivotAxlePos.northing, heading);
            float width = (float)Math.Max(1.5, Math.Min(4.0, 1.2 + ppm * 1.2));

            foreach (SavedFieldOutline f in savedFields)
            {
                bool special = f == pickStartField || f == hoverField;
                float lw = special ? width + 1.5f : width;
                foreach (List<vec2> ring in f.Rings)
                {
                    // dark outline under a bright one, readable on any satellite image
                    GL.LineWidth(lw + 2.5f);
                    GL.Color3(0.05f, 0.05f, 0.05f);
                    GL.Begin(PrimitiveType.LineLoop);
                    foreach (vec2 p in ring) GL.Vertex3(p.easting, p.northing, 0);
                    GL.End();

                    GL.LineWidth(lw);
                    if (f == pickStartField) GL.Color3(0.0f, 0.9f, 1.0f);
                    else if (f == hoverField) GL.Color3(1.0f, 1.0f, 1.0f);
                    else GL.Color3(1.0f, 0.84f, 0.2f);
                    GL.Begin(PrimitiveType.LineLoop);
                    foreach (vec2 p in ring) GL.Vertex3(p.easting, p.northing, 0);
                    GL.End();
                }
            }

            DrawSavedFieldLabels(heading);
            GL.LineWidth(1);
        }


        #endregion

        /// <summary>
        /// Field names inside the field, sized to the field on screen, never overlapping.
        /// The field under the mouse and the chosen field come first, then bigger fields.
        /// </summary>
        private void DrawSavedFieldLabels(double heading)
        {
            int w = oglMain.Width, h = oglMain.Height;
            var order = new List<SavedFieldOutline>(savedFields);
            order.Sort((a, b) =>
            {
                int pa = (a == hoverField || a == pickStartField) ? 1 : 0;
                int pb = (b == hoverField || b == pickStartField) ? 1 : 0;
                if (pa != pb) return pb.CompareTo(pa);
                return b.Area.CompareTo(a.Area);
            });

            // world size of the text at scale 1 (same formula as Font.DrawText3D)
            double dist = -camera.camSetDistance;
            double unit = camera.PitchInDegrees < -45 ? Math.Pow(dist, 0.8) / 800 : Math.Pow(dist, 0.85) / 1000;
            const double charW = AgOpenGPS.Core.DrawLib.Font.CharXSpacing;
            const double charH = AgOpenGPS.Core.DrawLib.Font.GlyphHeight;

            var shown = new List<RectangleF>();
            foreach (SavedFieldOutline f in order)
            {
                if (f.Rings.Count == 0) continue;
                bool important = f == hoverField || f == pickStartField;
                if (!ProjectToScreen(f.LabelE, f.LabelN, out double cx, out double cy)) continue;
                if (cx < -50 || cx > w + 50 || cy < -20 || cy > h + 20) continue;

                double ppm = PixelsPerMeterAt(f.LabelE, f.LabelN, heading);
                if (ppm <= 0) continue;
                double fieldPx = f.LongSide * ppm;
                if (!important && fieldPx < 30) continue;   // too small on screen: outline only

                // text as wide as the field, within limits
                double textPx1 = f.Name.Length * charW * unit * ppm;   // width at scale 1
                double scale = textPx1 > 0 ? fieldPx * 0.9 / textPx1 : 0.8;
                scale = Math.Max(0.45, Math.Min(important ? 0.9 : 0.8, scale));
                if (important) scale = Math.Max(scale, 0.7);

                double tw = textPx1 * scale + 6;
                double th = charH * unit * ppm * scale + 4;
                var r = new RectangleF((float)(cx - tw / 2), (float)(cy - th / 2), (float)tw, (float)th);
                bool free = true;
                foreach (RectangleF o in shown)
                    if (o.IntersectsWith(r)) { free = false; break; }
                if (!free) continue;
                shown.Add(r);

                if (f == pickStartField) GL.Color3(0.0f, 0.9f, 1.0f);
                else GL.Color3(1.0f, 1.0f, 1.0f);
                font.DrawText3D(f.LabelE, f.LabelN, f.Name, heading, scale, true);
            }
        }

        // Screen pixels per meter along the screen's horizontal direction at a ground point
        private double PixelsPerMeterAt(double e, double n, double headingDeg)
        {
            double hr = headingDeg * Math.PI / 180.0;
            double rx = Math.Cos(hr), ry = -Math.Sin(hr);
            if (!ProjectToScreen(e, n, out double x0, out double y0)
                || !ProjectToScreen(e + rx * 10, n + ry * 10, out double x1, out double y1))
                return 0;
            return Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0)) / 10.0;
        }

        // World point (z = 0) to window pixels, using the matrices of this frame
        private bool ProjectToScreen(double e, double n, out double sx, out double sy)
        {
            sx = sy = 0;
            double cx = 0, cy = 0, cw = 0;
            for (int k = 0; k < 4; k++)
            {
                // eye = model * (e, n, 0, 1)
                double eye = fbModel[k] * e + fbModel[4 + k] * n + fbModel[12 + k];
                cx += fbProj[k * 4 + 0] * eye;
                cy += fbProj[k * 4 + 1] * eye;
                cw += fbProj[k * 4 + 3] * eye;
            }
            if (cw <= 1e-9) return false;
            sx = (cx / cw + 1) / 2 * oglMain.Width;
            sy = (1 - cy / cw) / 2 * oglMain.Height;
            return true;
        }

        #region Saved fields

        private void LoadSavedFieldsAsync()
        {
            if (savedFieldsLoading) return;
            savedFieldsLoading = true;
            string root = RegistrySettings.fieldsDirectory;

            Task.Run(() => ReadSavedFields(root))
                .ContinueWith(task =>
                {
                    savedFieldsLoading = false;
                    savedFields = task.IsFaulted ? new List<SavedFieldOutline>() : task.Result;
                    savedFieldsPlane = null;
                    oglMain.Invalidate();
                }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        // Runs on a background thread
        private static List<SavedFieldOutline> ReadSavedFields(string root, string first = null)
        {
            var list = new List<SavedFieldOutline>();
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return list;

            foreach (string dir in Directory.GetDirectories(root))
            {
                try
                {
                    string fieldFile = Path.Combine(dir, "Field.txt");
                    if (!File.Exists(fieldFile) || !File.Exists(Path.Combine(dir, "Boundary.txt"))) continue;

                    Wgs84 origin = FieldPlaneFiles.LoadOrigin(dir);
                    List<CBoundaryList> bnds = BoundaryFiles.Load(dir);
                    if (bnds.Count == 0) continue;

                    var plane = new LocalPlane(origin, new SharedFieldProperties());
                    var f = new SavedFieldOutline { Name = Path.GetFileName(dir), FieldFile = fieldFile };
                    foreach (CBoundaryList b in bnds)
                    {
                        if (b.fenceLine.Count < 3) continue;
                        var ring = new List<Wgs84>(b.fenceLine.Count);
                        foreach (vec3 p in b.fenceLine)
                            ring.Add(plane.ConvertGeoCoordToWgs84(new GeoCoord(p.northing, p.easting)));
                        f.RingsWgs.Add(ring);
                    }
                    if (f.RingsWgs.Count > 0) list.Add(f);
                }
                catch (Exception ex)
                {
                    Log.EventWriter("Field browser: skipped " + dir + " " + ex.Message);
                }
            }
            RemoveDoubleOutlines(list, first);
            return list;
        }

        /// <summary>
        /// The same parcel may be saved in several folders (a copy under another name, a folder with all parcels of a KML),
        /// often with slightly different boundaries. Only one outline of it stays: a field of its own goes before a collection
        /// of parcels, then the boundary saved last. The files are not touched.
        /// </summary>
        private static void RemoveDoubleOutlines(List<SavedFieldOutline> list, string first)
        {
            const int collection = 5;       // more rings than that: many parcels in one folder
            var kept = new List<Tuple<SavedFieldOutline, double, double, double>>();   // field, lat, lon, area
            var saved = new Dictionary<SavedFieldOutline, DateTime>();
            foreach (SavedFieldOutline f in list)
                saved[f] = File.GetLastWriteTimeUtc(Path.Combine(Path.GetDirectoryName(f.FieldFile), "Boundary.txt"));

            foreach (SavedFieldOutline f in list.OrderBy(x => x.Name == first ? 0 : x.RingsWgs.Count <= collection ? 1 : 2)
                .ThenByDescending(x => saved[x]).ToList())
            {
                f.RingsWgs.RemoveAll(ring =>
                {
                    if (!RingCentre(ring, out double lat, out double lon, out double area)) return false;
                    double mLon = 111320 * Math.Cos(lat * Math.PI / 180);
                    foreach (var k in kept)
                    {
                        double dn = (k.Item2 - lat) * 111132, de = (k.Item3 - lon) * mLon;
                        if (k.Item1 != f && dn * dn + de * de < 64 && k.Item4 > 0.88 * area && area > 0.88 * k.Item4) return true;
                    }
                    kept.Add(Tuple.Create(f, lat, lon, area));
                    return false;
                });
            }
            list.RemoveAll(f => f.RingsWgs.Count == 0);
        }

        // Centre of the area and the area in m2; false for a line without an area
        private static bool RingCentre(List<Wgs84> ring, out double lat, out double lon, out double area)
        {
            double lat0 = ring[0].Latitude, lon0 = ring[0].Longitude, mLon = 111320 * Math.Cos(lat0 * Math.PI / 180);
            double a2 = 0, se = 0, sn = 0;
            for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            {
                double e1 = (ring[j].Longitude - lon0) * mLon, n1 = (ring[j].Latitude - lat0) * 111132;
                double e2 = (ring[i].Longitude - lon0) * mLon, n2 = (ring[i].Latitude - lat0) * 111132;
                double c = e1 * n2 - e2 * n1;
                a2 += c;
                se += (e1 + e2) * c;
                sn += (n1 + n2) * c;
            }
            lat = lat0;
            lon = lon0;
            area = Math.Abs(a2) / 2;
            if (area < 1) return false;
            lat += sn / (3 * a2) / 111132;
            lon += se / (3 * a2) / mLon;
            return true;
        }

        private void ConvertSavedFields(LocalPlane plane)
        {
            foreach (SavedFieldOutline f in savedFields)
            {
                f.Rings.Clear();
                f.MinE = f.MinN = double.MaxValue;
                f.MaxE = f.MaxN = double.MinValue;
                foreach (List<Wgs84> ringWgs in f.RingsWgs)
                {
                    var ring = new List<vec2>(ringWgs.Count);
                    foreach (Wgs84 w in ringWgs)
                    {
                        GeoCoord g = plane.ConvertWgs84ToGeoCoord(w);
                        ring.Add(new vec2(g.Easting, g.Northing));
                        // label and quick hit test use the outer boundary only
                        if (f.Rings.Count == 0)
                        {
                            f.MinE = Math.Min(f.MinE, g.Easting); f.MaxE = Math.Max(f.MaxE, g.Easting);
                            f.MinN = Math.Min(f.MinN, g.Northing); f.MaxN = Math.Max(f.MaxN, g.Northing);
                        }
                    }
                    f.Rings.Add(ring);
                }
                if (f.Rings.Count > 0)
                {
                    LabelPoint(f.Rings[0], f, out f.LabelE, out f.LabelN);
                    f.LongSide = Math.Max(f.MaxE - f.MinE, f.MaxN - f.MinN);
                }
            }
            savedFieldsPlane = plane;
        }

        /// <summary>
        /// Point for the field name: the area centroid if it lies inside the field,
        /// otherwise the middle of the longest inside piece of a few horizontal lines.
        /// </summary>
        private static void LabelPoint(List<vec2> ring, SavedFieldOutline f, out double le, out double ln)
        {
            double a2 = 0, sx = 0, sy = 0;
            for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            {
                double cr = ring[j].easting * ring[i].northing - ring[i].easting * ring[j].northing;
                a2 += cr;
                sx += (ring[j].easting + ring[i].easting) * cr;
                sy += (ring[j].northing + ring[i].northing) * cr;
            }
            if (Math.Abs(a2) > 1e-6)
            {
                le = sx / (3 * a2);
                ln = sy / (3 * a2);
                if (InsideRing(ring, le, ln)) return;
            }

            le = (f.MinE + f.MaxE) / 2;
            ln = (f.MinN + f.MaxN) / 2;
            double best = 0;
            for (int k = 1; k <= 9; k++)
            {
                double y = f.MinN + (f.MaxN - f.MinN) * k / 10.0;
                var xs = new List<double>();
                for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
                {
                    if ((ring[i].northing > y) != (ring[j].northing > y))
                        xs.Add(ring[j].easting + (ring[i].easting - ring[j].easting)
                            * (y - ring[j].northing) / (ring[i].northing - ring[j].northing));
                }
                xs.Sort();
                for (int i = 0; i + 1 < xs.Count; i += 2)
                {
                    double len = xs[i + 1] - xs[i];
                    // prefer pieces near the middle height
                    double score = len * (1.0 - 0.3 * Math.Abs(k - 5) / 5.0);
                    if (score > best) { best = score; le = (xs[i] + xs[i + 1]) / 2; ln = y; }
                }
            }
        }

        private SavedFieldOutline FieldAt(double e, double n)
        {
            if (savedFields == null || !ReferenceEquals(savedFieldsPlane, AppModel.LocalPlane)) return null;
            SavedFieldOutline best = null;
            double bestArea = double.MaxValue;
            foreach (SavedFieldOutline f in savedFields)
            {
                if (f.Rings.Count == 0 || e < f.MinE || e > f.MaxE || n < f.MinN || n > f.MaxN) continue;
                if (!InsideRing(f.Rings[0], e, n)) continue;
                // overlapping fields: take the smaller one
                double area = (f.MaxE - f.MinE) * (f.MaxN - f.MinN);
                if (area < bestArea) { best = f; bestArea = area; }
            }
            return best;
        }

        private static bool InsideRing(List<vec2> ring, double e, double n)
        {
            bool inside = false;
            for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            {
                if ((ring[i].northing > n) != (ring[j].northing > n)
                    && e < (ring[j].easting - ring[i].easting) * (n - ring[i].northing)
                        / (ring[j].northing - ring[i].northing) + ring[i].easting)
                    inside = !inside;
            }
            return inside;
        }

        #endregion

        #region Mouse

        private bool FieldBrowserActive =>
            !isJobStarted && IsFieldBrowserOn && fbMatricesValid && isGPSPositionInitialized;

        // Screen areas that keep their own meaning (zoom buttons, pan button)
        private bool IsReservedScreenArea(Point p)
        {
            int x = p.X - HudSide;
            return x > HudWidth - 80 && x < HudWidth || IsPanIcon(x, p.Y);
        }

        /// <summary>
        /// True when the main mouse handler must ignore this click
        /// (free view drag, or a click on a saved field).
        /// </summary>
        private bool FieldBrowserCapturesClick(Point p)
        {
            if (!FieldBrowserActive || IsReservedScreenArea(p)) return false;
            if (isFreeView || pickStartField != null) return true;
            return ScreenToGround(InverseViewProjection(), p, out double e, out double n) && FieldAt(e, n) != null;
        }

        private void FieldBrowser_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || !FieldBrowserActive || IsReservedScreenArea(e.Location)) return;
            fbMouseDown = true;
            fbDragging = false;
            fbDownPoint = e.Location;
            fbDownInverse = InverseViewProjection();
            fbDownE = freeE;
            fbDownN = freeN;
        }

        private SavedFieldOutline hoverField;

        private void FieldBrowser_MouseMove(object sender, MouseEventArgs e)
        {
            if (!fbMouseDown && FieldBrowserActive)
            {
                SavedFieldOutline over = null;
                if (!IsReservedScreenArea(e.Location)
                    && ScreenToGround(InverseViewProjection(), e.Location, out double he, out double hn))
                    over = FieldAt(he, hn);
                if (over != hoverField)
                {
                    hoverField = over;
                    oglMain.Invalidate();
                }
            }
            if (!fbMouseDown || !isFreeView || fbDownInverse == null) return;
            int dx = e.X - fbDownPoint.X, dy = e.Y - fbDownPoint.Y;
            if (!fbDragging && dx * dx + dy * dy < 100) return;
            fbDragging = true;
            freeViewFollows = false;

            // both points with the matrices of the mouse down, so the grabbed spot follows the finger
            if (ScreenToGround(fbDownInverse, fbDownPoint, out double e0, out double n0)
                && ScreenToGround(fbDownInverse, e.Location, out double e1, out double n1))
            {
                freeE = fbDownE - (e1 - e0);
                freeN = fbDownN - (n1 - n0);
                oglMain.Invalidate();
            }
        }

        private void FieldBrowser_MouseUp(object sender, MouseEventArgs e)
        {
            if (!fbMouseDown) return;
            fbMouseDown = false;
            if (fbDragging || !FieldBrowserActive) return;

            if (!ScreenToGround(InverseViewProjection(), e.Location, out double ge, out double gn)) return;

            // waiting for the start point of a chosen field
            if (pickStartField != null)
            {
                SavedFieldOutline pf = pickStartField;
                double cE = (pf.MinE + pf.MaxE) / 2, cN = (pf.MinN + pf.MaxN) / 2;
                double heading = Math.Atan2(cE - ge, cN - gn);   // facing the middle of the field
                if (heading < 0) heading += glm.twoPI;
                Wgs84 start = AppModel.LocalPlane.ConvertGeoCoordToWgs84(new GeoCoord(gn, ge));
                EndPickStart();
                OpenBrowserField(pf, true, start, heading);
                return;
            }

            SavedFieldOutline f = FieldAt(ge, gn);
            if (f == null) return;

            switch (AskFieldOpenMode(f.Name))
            {
                case DialogResult.Yes:
                    BeginPickStart(f);
                    break;
                case DialogResult.No:
                    OpenBrowserField(f, false, default, 0);
                    break;
            }
        }

        #endregion

        #region Start point

        private SavedFieldOutline pickStartField;
        private Label lblPickStart;
        private Button btnPickCancel;

        // Start point chosen on the field map, used by the auto field plan of that field
        private bool hasPlanStart;
        private string planStartField;
        private Wgs84 planStartWgs;
        private double planStartHeading;

        /// <summary>Yes = choose start point, No = open without, Cancel = nothing.</summary>
        private DialogResult AskFieldOpenMode(string name)
        {
            using (var form = new Form
            {
                Text = name,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterParent,
                MinimizeBox = false,
                MaximizeBox = false,
                ShowInTaskbar = false,
                ClientSize = new Size(560, 190),
                Font = new System.Drawing.Font("Tahoma", 13F)
            })
            {
                var lbl = new Label
                {
                    Text = T("Open field", "Otvori polje") + " \"" + name + "\"\r\n"
                        + T("Choose the start point on the map?", "Odabrati početnu točku na karti?"),
                    Location = new Point(16, 14),
                    Size = new Size(530, 70)
                };
                Button MakeBtn(string text, DialogResult r, int x, Color back)
                {
                    var b = new Button
                    {
                        Text = text,
                        DialogResult = r,
                        Location = new Point(x, 110),
                        Size = new Size(170, 64),
                        FlatStyle = FlatStyle.Flat,
                        BackColor = back,
                        ForeColor = Color.White
                    };
                    form.Controls.Add(b);
                    return b;
                }
                Button pick = MakeBtn(T("Start point", "Početna točka"), DialogResult.Yes, 12, Color.FromArgb(31, 122, 58));
                MakeBtn(T("Open", "Otvori"), DialogResult.No, 194, Color.FromArgb(21, 101, 192));
                Button cancel = MakeBtn(T("Cancel", "Odustani"), DialogResult.Cancel, 376, Color.FromArgb(97, 97, 97));
                form.Controls.Add(lbl);
                form.AcceptButton = pick;
                form.CancelButton = cancel;
                return form.ShowDialog(this);
            }
        }

        private void BeginPickStart(SavedFieldOutline f)
        {
            pickStartField = f;
            if (lblPickStart == null)
            {
                lblPickStart = new Label
                {
                    AutoSize = true,
                    ForeColor = Color.FromArgb(0, 229, 255),
                    BackColor = Color.Transparent,
                    Font = new System.Drawing.Font("Segoe UI", 14F, FontStyle.Bold),
                    Margin = new Padding(10, 14, 6, 6),
                    Tag = "modern-themed"
                };
                btnPickCancel = MakeFbButton("✕", 60, "Segoe UI");
                btnPickCancel.Click += (s, e) => EndPickStart();
                panelFieldBrowser.Controls.Add(lblPickStart);
                panelFieldBrowser.Controls.Add(btnPickCancel);
            }
            lblPickStart.Text = T("Tap the start point", "Kliknite početnu točku") + ": " + f.Name;
            lblPickStart.Visible = btnPickCancel.Visible = true;
            oglMain.Invalidate();
        }

        private void EndPickStart()
        {
            pickStartField = null;
            if (lblPickStart != null) lblPickStart.Visible = btnPickCancel.Visible = false;
            oglMain.Invalidate();
        }

        private void OpenBrowserField(SavedFieldOutline f, bool withStart, Wgs84 start, double heading)
        {
            Log.EventWriter("Field browser: open " + f.Name + (withStart ? " with start point" : ""));
            SetFreeView(false);
            BeginInvoke((Action)(async () =>
            {
                try
                {
                    await FileOpenField(f.FieldFile);
                    if (!isJobStarted) freeViewDefault = true;
                    if (!isJobStarted || !withStart) return;

                    hasPlanStart = true;
                    planStartField = currentFieldDirectory;
                    planStartWgs = start;
                    planStartHeading = heading;

                    // simulator: put the vehicle on the start point, facing the field
                    if (timerSim.Enabled)
                    {
                        sim.CurrentLatLon = start;
                        AppModel.CurrentLatLon = start;
                        sim.headingTrue = heading;
                    }
                }
                catch (Exception ex)
                {
                    Log.EventWriter("Field browser: open failed " + ex.Message);
                }
            }));
        }

        /// <summary>
        /// Where the auto field plan starts: the start point chosen on the field map
        /// for this field, otherwise the vehicle.
        /// </summary>
        private void GetPlanStart(out V2Start pos)
        {
            if (hasPlanStart && isJobStarted && planStartField == currentFieldDirectory)
            {
                GeoCoord g = AppModel.LocalPlane.ConvertWgs84ToGeoCoord(planStartWgs);
                pos = new V2Start(g.Easting, g.Northing, planStartHeading);
                return;
            }
            pos = new V2Start(pivotAxlePos.easting, pivotAxlePos.northing, pivotAxlePos.heading);
        }

        private struct V2Start
        {
            public double E, N, Heading;
            public V2Start(double e, double n, double h) { E = e; N = n; Heading = h; }
        }

        // Inverse of (projection * modelview) of the last drawn frame, column-major
        private double[] InverseViewProjection()
        {
            var m = new double[16];
            for (int c = 0; c < 4; c++)
                for (int r = 0; r < 4; r++)
                {
                    double s = 0;
                    for (int k = 0; k < 4; k++) s += fbProj[k * 4 + r] * fbModel[c * 4 + k];
                    m[c * 4 + r] = s;
                }
            return Invert4(m);
        }

        // Intersects the view ray through a screen point with the ground (z = 0)
        private bool ScreenToGround(double[] inv, Point p, out double e, out double n)
        {
            e = n = 0;
            if (inv == null || oglMain.Width <= 0 || oglMain.Height <= 0) return false;
            double x = 2.0 * p.X / oglMain.Width - 1.0;
            double y = 1.0 - 2.0 * p.Y / oglMain.Height;

            double[] a = Transform(inv, x, y, -1);
            double[] b = Transform(inv, x, y, 1);
            if (a == null || b == null || Math.Abs(a[2] - b[2]) < 1e-9) return false;
            double t = a[2] / (a[2] - b[2]);
            if (t < 0) return false;
            e = a[0] + t * (b[0] - a[0]);
            n = a[1] + t * (b[1] - a[1]);
            return true;
        }

        private static double[] Transform(double[] m, double x, double y, double z)
        {
            double ox = m[0] * x + m[4] * y + m[8] * z + m[12];
            double oy = m[1] * x + m[5] * y + m[9] * z + m[13];
            double oz = m[2] * x + m[6] * y + m[10] * z + m[14];
            double ow = m[3] * x + m[7] * y + m[11] * z + m[15];
            if (Math.Abs(ow) < 1e-12) return null;
            return new[] { ox / ow, oy / ow, oz / ow };
        }

        // General 4x4 inverse (cofactor expansion)
        private static double[] Invert4(double[] m)
        {
            var inv = new double[16];
            inv[0] = m[5] * m[10] * m[15] - m[5] * m[11] * m[14] - m[9] * m[6] * m[15] + m[9] * m[7] * m[14] + m[13] * m[6] * m[11] - m[13] * m[7] * m[10];
            inv[4] = -m[4] * m[10] * m[15] + m[4] * m[11] * m[14] + m[8] * m[6] * m[15] - m[8] * m[7] * m[14] - m[12] * m[6] * m[11] + m[12] * m[7] * m[10];
            inv[8] = m[4] * m[9] * m[15] - m[4] * m[11] * m[13] - m[8] * m[5] * m[15] + m[8] * m[7] * m[13] + m[12] * m[5] * m[11] - m[12] * m[7] * m[9];
            inv[12] = -m[4] * m[9] * m[14] + m[4] * m[10] * m[13] + m[8] * m[5] * m[14] - m[8] * m[6] * m[13] - m[12] * m[5] * m[10] + m[12] * m[6] * m[9];
            inv[1] = -m[1] * m[10] * m[15] + m[1] * m[11] * m[14] + m[9] * m[2] * m[15] - m[9] * m[3] * m[14] - m[13] * m[2] * m[11] + m[13] * m[3] * m[10];
            inv[5] = m[0] * m[10] * m[15] - m[0] * m[11] * m[14] - m[8] * m[2] * m[15] + m[8] * m[3] * m[14] + m[12] * m[2] * m[11] - m[12] * m[3] * m[10];
            inv[9] = -m[0] * m[9] * m[15] + m[0] * m[11] * m[13] + m[8] * m[1] * m[15] - m[8] * m[3] * m[13] - m[12] * m[1] * m[11] + m[12] * m[3] * m[9];
            inv[13] = m[0] * m[9] * m[14] - m[0] * m[10] * m[13] - m[8] * m[1] * m[14] + m[8] * m[2] * m[13] + m[12] * m[1] * m[10] - m[12] * m[2] * m[9];
            inv[2] = m[1] * m[6] * m[15] - m[1] * m[7] * m[14] - m[5] * m[2] * m[15] + m[5] * m[3] * m[14] + m[13] * m[2] * m[7] - m[13] * m[3] * m[6];
            inv[6] = -m[0] * m[6] * m[15] + m[0] * m[7] * m[14] + m[4] * m[2] * m[15] - m[4] * m[3] * m[14] - m[12] * m[2] * m[7] + m[12] * m[3] * m[6];
            inv[10] = m[0] * m[5] * m[15] - m[0] * m[7] * m[13] - m[4] * m[1] * m[15] + m[4] * m[3] * m[13] + m[12] * m[1] * m[7] - m[12] * m[3] * m[5];
            inv[14] = -m[0] * m[5] * m[14] + m[0] * m[6] * m[13] + m[4] * m[1] * m[14] - m[4] * m[2] * m[13] - m[12] * m[1] * m[6] + m[12] * m[2] * m[5];
            inv[3] = -m[1] * m[6] * m[11] + m[1] * m[7] * m[10] + m[5] * m[2] * m[11] - m[5] * m[3] * m[10] - m[9] * m[2] * m[7] + m[9] * m[3] * m[6];
            inv[7] = m[0] * m[6] * m[11] - m[0] * m[7] * m[10] - m[4] * m[2] * m[11] + m[4] * m[3] * m[10] + m[8] * m[2] * m[7] - m[8] * m[3] * m[6];
            inv[11] = -m[0] * m[5] * m[11] + m[0] * m[7] * m[9] + m[4] * m[1] * m[11] - m[4] * m[3] * m[9] - m[8] * m[1] * m[7] + m[8] * m[3] * m[5];
            inv[15] = m[0] * m[5] * m[10] - m[0] * m[6] * m[9] - m[4] * m[1] * m[10] + m[4] * m[2] * m[9] + m[8] * m[1] * m[6] - m[8] * m[2] * m[5];

            double det = m[0] * inv[0] + m[1] * inv[4] + m[2] * inv[8] + m[3] * inv[12];
            if (Math.Abs(det) < 1e-18) return null;
            det = 1.0 / det;
            for (int i = 0; i < 16; i++) inv[i] *= det;
            return inv;
        }

        #endregion
    }
}
