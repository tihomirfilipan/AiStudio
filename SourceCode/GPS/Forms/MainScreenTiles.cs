using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Windows.Forms;
using AgLibrary.Controls;
using AgOpenGPS.Controls;
using AgOpenGPS.Properties;

namespace AgOpenGPS
{
    /// <summary>
    /// Modern look of the main screen (with the dark theme on): the map fills the window, the buttons
    /// are dark rounded tiles on top of it (green border = switched on) and a dark bar on top shows
    /// speed, heading, GPS state and field data. With the dark theme off nothing here is used.
    /// </summary>
    public partial class FormGPS
    {
        private static readonly Color MapTile = Color.FromArgb(22, 30, 44);
        private static readonly Color MapTileHover = Color.FromArgb(40, 53, 74);
        private static readonly Color MapTileDisabled = Color.FromArgb(17, 22, 31);
        private static readonly Color MapTileBorder = Color.FromArgb(56, 70, 94);
        private static readonly Color MapTileOn = Color.FromArgb(104, 224, 84);
        private static readonly Color TopBarBack = Color.FromArgb(12, 16, 24);
        private static readonly Color TopBarFieldText = Color.FromArgb(104, 176, 255);

        private const int TopBarHeight = 50;

        private static bool IsMapLayout => ModernTheme.Enabled;

        // The part of the map that is not under the buttons, in map pixels: the instruments and touch
        // buttons drawn in the map live there. Both sides are equal, so its middle is the middle of the map.
        private int HudSide => IsMapLayout ? 84 : 0;
        private int HudBottom => !IsMapLayout ? 0
            : MapBarHeight + (panelSim.Visible ? MapSimHeight + 6 : 0) + (isJobStarted ? MapSectionHeight + 6 : 0);

        // sizes for fingers on a 1024 x 768 tablet
        private const int MapTileHeight = 68, MapSimHeight = 52, MapSectionHeight = 48, MapTouchIcon = 54;
        private int MapBarHeight => isJobStarted && !isPanelBottomHidden ? MapTileHeight + 10 : 4;

        // touch areas of the pan and hide icons on the left side of the map
        private int PanIconY => IsMapLayout && IsMiniMapShown ? Math.Max(50, Math.Min(MiniMapHeight + 10, HudHeight - 78 - MapTouchIcon - 16)) : 50;   // below the mini map, above the hide icon
        private bool IsPanIcon(int x, int y) => IsMapLayout ? x > 0 && x < 84 && y > PanIconY - 10 && y < PanIconY + MapTouchIcon + 10 : x > 30 && x < 60 && y > 50 && y < 80;
        private bool IsHideBarIcon(int x, int y) => IsMapLayout
            ? x > 0 && x < 84 && y > HudHeight - 78 && y < HudHeight
            : x > 30 && x < 60 && y > oglMain.Height - 60 && y < oglMain.Height - 30;
        private int HudWidth => Math.Max(200, oglMain.Width - 2 * HudSide);
        private int HudHeight => Math.Max(200, oglMain.Height - HudBottom);

        private Color SimPanelBack => IsMapLayout ? MapTile : Color.Transparent;
        private static Color SectionOffColor => IsMapLayout ? Color.FromArgb(224, 82, 66) : Color.Red;

        private Button btnLeftMenu;
        private TopInfoBar topInfoBar;
        private bool isLeftMenuOpen, simShown;
        private bool startSizeSet;
        private Timer mapLayoutTimer;
        private readonly Dictionary<ButtonBase, Func<bool>> tileStates = new Dictionary<ButtonBase, Func<bool>>();
        private readonly Dictionary<ButtonBase, bool> tileShown = new Dictionary<ButtonBase, bool>();

        /// <summary>The program always starts as a 1024 x 768 window, whole on the screen where it was last.</summary>
        private void StartInTabletSize()
        {
            // the settings are also loaded again later, the window then stays as it is
            if (startSizeSet) return;
            startSizeSet = true;
            Point last = Settings.Default.setWindow_Location;
            FitMainToScreen(Screen.FromPoint(last));
            Rectangle area = Screen.FromPoint(last).WorkingArea;
            WindowState = FormWindowState.Normal;
            Size = new Size(Math.Min(1024, area.Width), Math.Min(768, area.Height));
            Location = new Point(
                Math.Max(area.Left, Math.Min(last.X, area.Right - Width)),
                Math.Max(area.Top, Math.Min(last.Y, area.Bottom - Height)));
            LocationChanged += (s, e) => { if (WindowState == FormWindowState.Normal) FitMainToScreen(Screen.FromControl(this)); };
            // a small screen is used whole
            if (area.Width < 1024 || area.Height < 700) WindowState = FormWindowState.Maximized;
        }

        /// <summary>The window may be as small as the screen, and at full size it leaves the task bar free (not in kiosk mode).</summary>
        private void FitMainToScreen(Screen screen)
        {
            Rectangle area = screen.WorkingArea, all = screen.Bounds;
            var least = new Size(Math.Min(1024, area.Width), Math.Min(768, area.Height));
            if (MinimumSize != least) MinimumSize = least;
            Rectangle full = isKioskMode ? Rectangle.Empty : new Rectangle(area.X - all.X, area.Y - all.Y, area.Width, area.Height);
            if (MaximizedBounds != full) MaximizedBounds = full;
        }

        private void ApplyMainScreenTiles()
        {
            if (!IsMapLayout) return;

            foreach (Control panel in new Control[] { panelRight, panelBottom, flp1 })
            {
                Control p = panel;
                p.BackColor = MapTile;
                foreach (Control c in p.Controls) MakeTile(c);
                p.ControlAdded += (s, e) => MakeTile(e.Control);
                // only the buttons are there, the map shows between them
                bool card = p != panelBottom;
                if (card) p.BackColor = TopBarBack;
                // (the layout event comes before the buttons are moved, so the cut is done after it)
                bool waiting = false;
                p.Layout += (s, e) =>
                {
                    if (waiting || !IsHandleCreated) return;
                    waiting = true;
                    BeginInvoke(new Action(() => { waiting = false; if (!p.IsDisposed) CutToChildren(p, card); }));
                };
                CutToChildren(p, card);
            }
            foreach (FlowLayoutPanel bar in new[] { panelRight, panelBottom })
            {
                bar.AutoSize = false;
                bar.WrapContents = false;
                bar.Padding = Padding.Empty;
            }
            lblNumCu.BackColor = TopBarBack;
            cboxpRowWidth.FlatStyle = FlatStyle.Flat;
            cboxpRowWidth.BackColor = MapTile;
            cboxpRowWidth.ForeColor = ModernTheme.Text;

            foreach (Control card in new Control[] { panelLeft, panelSim, panelNavigation })
            {
                Control p = card;
                p.BackColor = MapTile;
                p.SizeChanged += (s, e) => RoundCorners(p, 12);
                RoundCorners(p, 12);
            }
            BuildPathPanel();
            panelSim.CellBorderStyle = TableLayoutPanelCellBorderStyle.None;
            // these are larger than their pictures now
            foreach (Control c in panelSim.Controls)
                if (c is Button) c.BackgroundImageLayout = ImageLayout.Zoom;
            foreach (Button b in new[] { btnMinimizeMainForm, btnMaximizeMainForm, btnShutdown }) b.BackgroundImageLayout = ImageLayout.Center;
            btnSimSetSpeedToZero.Dock = DockStyle.Fill;
            if (btnSimTime != null)
            {
                foreach (Button b in btnSimTime) MakeTile(b);
                SetSimTimeFactor(simTimeFactor);
            }

            tileStates[btnAutoSteer] = () => isBtnAutoSteerOn || recPath.isDrivingRecordedPath;
            tileStates[btnAutoYouTurn] = () => yt.isYouTurnBtnOn;
            tileStates[btnSectionMasterAuto] = () => autoBtnState == btnStates.Auto;
            tileStates[btnSectionMasterManual] = () => manualBtnState == btnStates.On;
            tileStates[btnAutoTrack] = () => trk.isAutoTrack;
            tileStates[btnContour] = () => ct.isContourBtnOn;
            tileStates[btnContourLock] = () => ct.isLocked;
            tileStates[btnHeadlandOnOff] = () => bnd.isHeadlandOn;
            tileStates[cboxIsSectionControlled] = () => cboxIsSectionControlled.Checked;
            tileStates[cboxAutoSnapToPivot] = () => cboxAutoSnapToPivot.Checked;
            tileStates[btnHydLift] = () => vehicle.isHydLiftOn;
            tileStates[btnPathGoStop] = () => recPath.isDrivingRecordedPath;
            tileStates[btnPathRecordStop] = () => recPath.isRecordOn;
            tileStates[btnTramDisplayMode] = () => tram.displayMode != 0;

            // opens and closes the left menu while a field is open
            btnLeftMenu = new Button
            {
                Name = "btnLeftMenu",
                Size = new Size(72, 60),
                Location = new Point(4, TopBarHeight + 6),
                Font = new Font("Segoe UI Symbol", 17F),
                Visible = false
            };
            MakeTile(btnLeftMenu);
            btnLeftMenu.Click += (s, e) =>
            {
                isLeftMenuOpen = !isLeftMenuOpen;
                PanelsAndOGLSize();
            };
            Controls.Add(btnLeftMenu);
            btnLeftMenu.BringToFront();

            BuildTopBar();

            mapLayoutTimer = new Timer { Interval = 250 };
            mapLayoutTimer.Tick += (s, e) => UpdateMapLayout();
            mapLayoutTimer.Start();

            ApplyMapLayoutColors();
            PanelsAndOGLSize();
        }

        private void BuildTopBar()
        {
            // the speed and the GPS state move from the right box into the bar
            lblFix.Visible = false;
            lblSpeed.Visible = false;
            btnGPSData.Visible = false;

            int x = 0;
            panelControlBox.Bounds = new Rectangle(panelControlBox.Left, 1, panelControlBox.Width, TopBarHeight - 2);
            foreach (Control c in new Control[] { btnFieldStats, btnChargeStatus, btnMinimizeMainForm, btnMaximizeMainForm, btnShutdown })
            {
                c.Anchor = AnchorStyles.Top | AnchorStyles.Left;
                if (c == btnMinimizeMainForm || c == btnMaximizeMainForm || c == btnShutdown) c.Size = new Size(58, panelControlBox.Height);
                c.Location = new Point(x, (panelControlBox.Height - c.Height) / 2);
                x += c.Width + 10;
            }
            RoundCorners(btnChargeStatus, 8);
            panelControlBox.Width = x;
            panelControlBox.Left = ClientSize.Width - x;

            menuStrip1.Left = 12;
            topInfoBar = new TopInfoBar { Location = new Point(78, 0), Size = new Size(330, TopBarHeight), BackColor = TopBarBack, Cursor = Cursors.Hand };
            topInfoBar.Click += (s, e) => btnGPSData_Click(btnGPSData, EventArgs.Empty);
            Controls.Add(topInfoBar);

            lblCurrentField.AutoSize = false;
            lblCurrentField.AutoEllipsis = true;
            lblCurrentField.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            lblCurrentField.TextAlign = ContentAlignment.MiddleLeft;
            lblCurrentField.Font = new Font("Segoe UI", 12F, FontStyle.Bold);

            foreach (Control c in new Control[] { topInfoBar, lblCurrentField, panelControlBox }) DragsWindow(c);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool ReleaseCapture();
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        /// <summary>Dragging this part of the top bar moves the window; a tap keeps its own meaning.</summary>
        private void DragsWindow(Control c)
        {
            Point down = Point.Empty;
            bool pressed = false;
            c.MouseDown += (s, e) => { pressed = e.Button == MouseButtons.Left; down = Cursor.Position; };
            c.MouseUp += (s, e) => pressed = false;
            c.MouseMove += (s, e) =>
            {
                if (!pressed || isKioskMode) return;
                Point now = Cursor.Position;
                bool full = WindowState == FormWindowState.Maximized;
                // a full screen window needs a longer pull, so it is not shrunk by accident
                if (Math.Max(Math.Abs(now.X - down.X), Math.Abs(now.Y - down.Y)) < (full ? 40 : 10)) return;
                pressed = false;
                if (full)
                {
                    double part = (double)(now.X - Left) / Math.Max(1, Width);
                    WindowState = FormWindowState.Normal;
                    Location = new Point(now.X - (int)(part * Width), now.Y - TopBarHeight / 2);
                    PanelsAndOGLSize();
                }
                ReleaseCapture();
                SendMessage(Handle, 0x00A1 /*WM_NCLBUTTONDOWN*/, (IntPtr)2 /*HTCAPTION*/, IntPtr.Zero);
            };
        }

        /// <summary>The recorded path buttons as tiles in one column in the lower left corner.</summary>
        private void BuildPathPanel()
        {
            panelDrag.Draggable(false);
            panelDrag.BackColor = TopBarBack;
            panelDrag.RowStyles[panelDrag.RowStyles.Count - 1].Height = 0;
            foreach (Control c in panelDrag.Controls)
            {
                MakeTile(c);
                c.Dock = DockStyle.Fill;
            }
            btnPathRecordStop.Image = PathRecordImage;
            panelDrag.SizeChanged += (s, e) => RoundCorners(panelDrag, 14);
            panelDrag.VisibleChanged += (s, e) => PlacePathPanel();

            // closing the field and deleting the work: their own card above the path buttons
            fieldButtonCard = new Panel { Name = "fieldButtonCard", BackColor = TopBarBack, Visible = false };
            foreach (Button b in new[] { btnFieldClose, btnDeleteApplied })
            {
                fieldButtonCard.Controls.Add(b);
                b.Anchor = AnchorStyles.Top | AnchorStyles.Left;
                MakeTile(b);
            }
            fieldButtonCard.SizeChanged += (s, e) => RoundCorners(fieldButtonCard, 14);
            Controls.Add(fieldButtonCard);
            PlacePathPanel();
        }

        private readonly Dictionary<Control, int> trackTileHeights = new Dictionary<Control, int>();

        /// <summary>The buttons of the track panel become lower on a small screen, so the whole column is between the top bar and the bottom bar.</summary>
        private void SizeTrackPanel()
        {
            var tiles = flp1.Controls.Cast<Control>().Where(c => c.Visible).ToList();
            if (tiles.Count == 0) return;
            foreach (Control c in tiles)
                if (!trackTileHeights.ContainsKey(c)) trackTileHeights[c] = c.Height;
            int room = Height - 70 - (TopBarHeight + 6) - flp1.Padding.Vertical - tiles.Sum(c => c.Margin.Vertical);
            // the low ones keep their height, the others share the rest
            int h = Math.Max(trackTileHeights.Values.Max(), 1);
            while (h > 34 && tiles.Sum(c => Math.Min(h, trackTileHeights[c])) > room) h--;
            flp1.WrapContents = false;
            foreach (Control c in tiles) c.Height = Math.Min(h, trackTileHeights[c]);
            flp1.PerformLayout();
        }

        private Panel fieldButtonCard;

        private void PlacePathPanel()
        {
            // in the lower left corner of the screen; when the left menu is open, beside it and the touch icons of the map
            int x = 2, top = TopBarHeight + 72, bottom = Height - 6;
            if (isLeftMenuOpen)
            {
                x = 156;
                top = TopBarHeight + 6;
                bottom = TopBarHeight + HudHeight - 4;
            }
            int h = isLeftMenuOpen ? Math.Max(44, Math.Min(78, (bottom - top) / 5)) : Math.Max(40, Math.Min(78, (bottom - top - 6) / 7));
            panelDrag.Bounds = new Rectangle(x, bottom - h * 5, 78, h * 5);
            if (panelDrag.Visible) panelDrag.BringToFront();

            // always at the same place, also while the path buttons are not shown; not while the left menu is open, which has both
            if (fieldButtonCard == null) return;
            int y = 0;
            foreach (Button b in new[] { btnFieldClose, btnDeleteApplied })
            {
                b.Visible = !IsBottomPanelHidden(b);
                if (IsBottomPanelHidden(b)) continue;
                b.Bounds = new Rectangle(3, y + 3, 72, h - 6);
                y += h;
            }
            fieldButtonCard.Bounds = new Rectangle(x, bottom - h * 5 - 6 - y, 78, Math.Max(1, y));
            fieldButtonCard.Visible = isJobStarted && !isPanelBottomHidden && !isLeftMenuOpen && y > 0;
            if (fieldButtonCard.Visible) fieldButtonCard.BringToFront();
        }

        private Image pathRecordImage;

        /// <summary>The record picture; its black letters are light on the dark tile.</summary>
        private Image PathRecordImage
        {
            get
            {
                if (!IsMapLayout) return Properties.Resources.BoundaryRecord;
                if (pathRecordImage != null) return pathRecordImage;
                var bmp = new Bitmap(Properties.Resources.BoundaryRecord);
                for (int y = bmp.Height / 2; y < bmp.Height; y++)
                    for (int x = 0; x < bmp.Width; x++)
                    {
                        Color p = bmp.GetPixel(x, y);
                        if (p.A > 0 && Math.Max(p.R, Math.Max(p.G, p.B)) - Math.Min(p.R, Math.Min(p.G, p.B)) < 40)
                            bmp.SetPixel(x, y, Color.FromArgb(p.A, 236, 240, 246));
                    }
                return pathRecordImage = bmp;
            }
        }

        /// <summary>Colours that the day / night switch and the theme set again on their own.</summary>
        private void ApplyMapLayoutColors()
        {
            if (!IsMapLayout || topInfoBar == null) return;
            if (BackColor != TopBarBack) BackColor = TopBarBack;
            if (lblCurrentField.ForeColor != TopBarFieldText) lblCurrentField.ForeColor = TopBarFieldText;
            if (lblNumCu.ForeColor != ModernTheme.Text) lblNumCu.ForeColor = ModernTheme.Text;
            foreach (Control c in new Control[] { btnLeftMenu, btnFlag, btnChangeMappingColor })
                if (c.ForeColor != ModernTheme.Text) c.ForeColor = ModernTheme.Text;
            // this text stands on a light picture
            if (btnAutoSteerConfig.ForeColor != TopBarBack) btnAutoSteerConfig.ForeColor = TopBarBack;
            if (btnSimTime != null)
                foreach (Button b in btnSimTime)
                    if (b.ForeColor != ModernTheme.Text) b.ForeColor = ModernTheme.Text;
            if (lblFertStatus != null && lblFertStatus.BackColor != MapTile)
            {
                lblFertStatus.BackColor = MapTile;
                lblFertStatus.Padding = new Padding(8, 4, 8, 4);
                lblFertStatus.SizeChanged += (s, e) => RoundCorners(lblFertStatus, 10);
                RoundCorners(lblFertStatus, 10);
            }
        }

        private void UpdateMapLayout()
        {
            if (IsDisposed || topInfoBar == null || trk == null || recPath == null) return;
            ApplyMapLayoutColors();
            if (simShown != panelSim.Visible)
            {
                // the section strip moves up or down with the simulator bar
                simShown = panelSim.Visible;
                PanelsAndOGLSize();
            }

            foreach (var t in tileStates)
            {
                bool on = t.Value();
                if (tileShown.TryGetValue(t.Key, out bool shown) && shown == on) continue;
                tileShown[t.Key] = on;
                t.Key.Invalidate();
            }

            double heading = glm.toDegrees(fixHeading);
            if (heading > 359.9) heading = 359.9;
            topInfoBar.SetValues(
                lblSpeed.Text, isMetric ? "km/h" : "mph",
                heading.ToString("000.0") + "\u00B0", T("Heading", "Smjer"),
                FixQuality.Trim().TrimEnd(':'), T("Age ", "Starost ") + pn.age.ToString("N1"),
                pn.fixQuality == 4 ? Color.FromArgb(84, 214, 98)
                    : pn.fixQuality == 5 ? Color.Orange
                    : pn.fixQuality == 2 ? Color.Gold
                    : Color.FromArgb(240, 80, 70));
        }

        /// <summary>Positions with the map under the buttons; called from PanelsAndOGLSize.</summary>
        private void PlaceMapLayout()
        {
            bool job = isJobStarted;
            if (isPanelBottomHidden) isLeftMenuOpen = false;

            oglMain.Bounds = new Rectangle(0, TopBarHeight, Width, Math.Max(100, Height - TopBarHeight));

            panelBottom.Visible = job && !isPanelBottomHidden;
            panelRight.Visible = job;

            if (btnLeftMenu == null) return;
            btnLeftMenu.Visible = job;
            btnLeftMenu.Text = isLeftMenuOpen ? "\u25C0" : "\u25B6";
            int top = TopBarHeight + 6 + (job ? btnLeftMenu.Height + 6 : 0);
            panelLeft.Bounds = new Rectangle(4, top, 72, Math.Max(200, Height - top - 6));
            panelLeft.Visible = !job || isLeftMenuOpen;

            lblCurrentField.Bounds = new Rectangle(topInfoBar.Right + 6, 0, Math.Max(40, panelControlBox.Left - topInfoBar.Right - 12), TopBarHeight);
            if (lblFertStatus != null) lblFertStatus.Location = new Point(HudSide, TopBarHeight + 6);

            PlacePathPanel();

            // the simulator bar with its speed buttons in the middle of the free width
            int timeWidth = 0;
            if (btnSimTime != null)
                foreach (Button b in btnSimTime) timeWidth += b.Width + 2;
            timeWidth += 6;
            panelSim.Width = Math.Min(700, HudWidth - timeWidth);
            panelSim.Height = MapSimHeight;
            panelSim.Left = (Width - panelSim.Width - timeWidth) / 2 + timeWidth;
        }

        /// <summary>Sizes of the tiles in the right column and the bottom bar.</summary>
        private void SizeMapTiles()
        {
            const int gap = 6;
            var right = new List<Control>();
            foreach (Control c in panelRight.Controls)
                if (c.Visible && c is Button) right.Add(c);
            if (right.Count > 0)
            {
                panelRight.Bounds = new Rectangle(Width - 80, TopBarHeight + 6, 78, Height - TopBarHeight - 12);
                int free = panelRight.Height - (lblNumCu.Visible ? lblNumCu.Height + gap : 0);
                int h = Math.Max(36, Math.Min(84, free / right.Count - gap));
                foreach (Control c in right) c.Size = new Size(72, h);
                panelRight.PerformLayout();
                CutToChildren(panelRight, true);
            }

            PlacePathPanel();
            if (!panelBottom.Visible) return;
            ApplyBottomPanelHidden();
            btnResetToolHeading.Visible = false;
            var bottom = new List<Control>();
            int others = 0;
            foreach (Control c in panelBottom.Controls)
            {
                if (!c.Visible) continue;
                if (c is ButtonBase) bottom.Add(c);
                else others += c.Width + c.Margin.Horizontal;
            }
            if (bottom.Count == 0) return;
            int w = Math.Max(40, Math.Min(92, (HudWidth - others) / bottom.Count - gap));
            foreach (Control c in bottom) c.Size = new Size(w, MapTileHeight);
            int total = bottom.Count * (w + gap) + others;
            panelBottom.Bounds = new Rectangle((Width - total) / 2, Height - MapTileHeight - 8, total, MapTileHeight + 6);
            panelBottom.PerformLayout();
            CutToChildren(panelBottom, false);
        }

        /// <summary>The strip of section buttons and the simulator above the bottom bar. Returns the top of the strip.</summary>
        private int PlaceSectionStrip()
        {
            int y = Height - MapBarHeight;
            if (panelSim.Visible)
            {
                y -= MapSimHeight;
                panelSim.Top = y;
                y -= 6;
            }
            return y - MapSectionHeight;
        }

        /// <summary>Dark lines between the section buttons, which make one strip.</summary>
        private static void StyleSectionButton(Button b)
        {
            if (!IsMapLayout) return;
            b.FlatAppearance.BorderSize = 2;
            b.FlatAppearance.BorderColor = TopBarBack;
            b.Font = SectionFont;
        }

        private static readonly Font SectionFont = new Font("Segoe UI", 12F, FontStyle.Bold);

        private static GraphicsPath RoundedPath(float x, float y, float w, float h, float r)
        {
            r = Math.Max(1, Math.Min(r, Math.Min(w, h) / 2));
            var path = new GraphicsPath();
            path.AddArc(x, y, r * 2, r * 2, 180, 90);
            path.AddArc(x + w - r * 2, y, r * 2, r * 2, 270, 90);
            path.AddArc(x + w - r * 2, y + h - r * 2, r * 2, r * 2, 0, 90);
            path.AddArc(x, y + h - r * 2, r * 2, r * 2, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static void SetRegion(Control c, Region region)
        {
            Region old = c.Region;
            c.Region = region;
            old?.Dispose();
        }

        private static void RoundCorners(Control c, int radius)
        {
            if (c.Width < 8 || c.Height < 8) return;
            using (GraphicsPath path = RoundedPath(0, 0, c.Width, c.Height, radius)) SetRegion(c, new Region(path));
        }

        /// <summary>The panel exists only where its visible controls are, or (card) as one rounded plate behind them.</summary>
        private static void CutToChildren(Control panel, bool card)
        {
            if (!panel.Visible) return;
            var region = new Region();
            region.MakeEmpty();
            Rectangle all = Rectangle.Empty;
            foreach (Control c in panel.Controls)
            {
                if (!c.Visible || c.Width < 8 || c.Height < 8) continue;
                using (GraphicsPath path = RoundedPath(c.Left, c.Top, c.Width, c.Height, TileRadius(c))) region.Union(path);
                all = all.IsEmpty ? c.Bounds : Rectangle.Union(all, c.Bounds);
            }
            if (card && !all.IsEmpty)
            {
                all.Inflate(3, 3);
                using (GraphicsPath path = RoundedPath(all.X, all.Y, all.Width, all.Height, 14)) region.Union(path);
            }
            SetRegion(panel, region);
        }

        private static int TileRadius(Control c) => c is ButtonBase ? Math.Min(12, Math.Min(c.Width, c.Height) / 4) : 6;

        private void MakeTile(Control c)
        {
            if (!(c is ButtonBase b) || tileShown.ContainsKey(b)) return;
            if (b is CheckBox cb && cb.Appearance != Appearance.Button) return;
            tileShown[b] = false;

            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = MapTileHover;
            b.FlatAppearance.MouseDownBackColor = MapTileHover;
            if (b is CheckBox) b.FlatAppearance.CheckedBackColor = MapTile;
            b.UseVisualStyleBackColor = false;
            b.BackColor = b.Enabled ? MapTile : MapTileDisabled;
            b.ForeColor = ModernTheme.Text;
            b.Margin = new Padding(3);
            b.EnabledChanged += (s, e) => b.BackColor = b.Enabled ? MapTile : MapTileDisabled;
            b.SizeChanged += (s, e) => RoundCorners(b, TileRadius(b));
            b.Paint += (s, e) =>
            {
                if (b.Image != null && (b.Image.Height > b.Height - 2 || b.Image.Width > b.Width - 2)) PaintSmallTile(e.Graphics, b);
                bool on = b.Enabled && tileShown.TryGetValue(b, out bool v) && v;
                float pen = on ? 3f : 1.5f;
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath path = RoundedPath(pen / 2 + 0.5f, pen / 2 + 0.5f, b.Width - pen - 1.5f, b.Height - pen - 1.5f, TileRadius(b) - 1))
                using (var p = new Pen(on ? MapTileOn : MapTileBorder, pen)) e.Graphics.DrawPath(p, path);
            };
            RoundCorners(b, TileRadius(b));
        }

        /// <summary>A tile smaller than its picture shows the whole picture, made smaller.</summary>
        private static void PaintSmallTile(Graphics g, ButtonBase b)
        {
            using (var back = new SolidBrush(b.BackColor)) g.FillRectangle(back, b.ClientRectangle);
            float k = Math.Min((b.Width - 8f) / b.Image.Width, (b.Height - 8f) / b.Image.Height);
            int w = Math.Max(1, (int)(b.Image.Width * k)), h = Math.Max(1, (int)(b.Image.Height * k));
            var place = new Rectangle((b.Width - w) / 2, (b.Height - h) / 2, w, h);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            using (var look = new System.Drawing.Imaging.ImageAttributes())
            {
                if (!b.Enabled) look.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = 0.35f });
                g.DrawImage(b.Image, place, 0, 0, b.Image.Width, b.Image.Height, GraphicsUnit.Pixel, look);
            }
            if (string.IsNullOrEmpty(b.Text)) return;
            string align = b.TextAlign.ToString();
            TextFormatFlags flags = TextFormatFlags.WordBreak;
            flags |= align.StartsWith("Bottom", StringComparison.Ordinal) ? TextFormatFlags.Bottom : align.StartsWith("Middle", StringComparison.Ordinal) ? TextFormatFlags.VerticalCenter : TextFormatFlags.Top;
            flags |= align.EndsWith("Center", StringComparison.Ordinal) ? TextFormatFlags.HorizontalCenter : align.EndsWith("Right", StringComparison.Ordinal) ? TextFormatFlags.Right : TextFormatFlags.Left;
            TextRenderer.DrawText(g, b.Text, b.Font, b.ClientRectangle, b.Enabled ? b.ForeColor : SystemColors.GrayText, flags);
        }

        /// <summary>Speed, heading and GPS state in the top bar. A tap opens the GPS data window.</summary>
        private sealed class TopInfoBar : Control
        {
            private string[] values = { "", "", "", "", "", "" };
            private Color dot = Color.Gray;
            private readonly Font big = new Font("Segoe UI", 15F, FontStyle.Bold);
            private readonly Font middle = new Font("Segoe UI", 11.5F, FontStyle.Bold);
            private readonly Font small = new Font("Segoe UI", 8F);

            public TopInfoBar()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            }

            public void SetValues(string speed, string speedUnit, string heading, string headingName, string fix, string age, Color state)
            {
                var next = new[] { speed, speedUnit, heading, headingName, fix, age };
                bool same = state == dot;
                for (int i = 0; i < next.Length && same; i++) same = next[i] == values[i];
                if (same) return;
                values = next;
                dot = state;
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                Pair(g, 0, 90, values[0], values[1], Color.FromArgb(255, 176, 84));
                Pair(g, 90, 90, values[2], values[3], Color.FromArgb(232, 128, 226));
                using (var b = new SolidBrush(dot)) g.FillEllipse(b, 190, 10, 12, 12);
                using (var b = new SolidBrush(Color.White)) g.DrawString(values[4], middle, b, 206, 4);
                using (var b = new SolidBrush(Color.FromArgb(178, 190, 206))) g.DrawString(values[5], small, b, 207, 29);
            }

            private void Pair(Graphics g, int x, int width, string value, string name, Color color)
            {
                using (var centre = new StringFormat { Alignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                {
                    using (var b = new SolidBrush(color)) g.DrawString(value, big, b, new RectangleF(x, 1, width, 30), centre);
                    using (var b = new SolidBrush(Color.FromArgb(178, 190, 206))) g.DrawString(name, small, b, new RectangleF(x, 29, width, 18), centre);
                }
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) { big.Dispose(); middle.Dispose(); small.Dispose(); }
                base.Dispose(disposing);
            }
        }
    }
}
