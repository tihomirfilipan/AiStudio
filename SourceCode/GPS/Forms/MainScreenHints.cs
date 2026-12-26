using AgOpenGPS.Helpers;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace AgOpenGPS
{
    /// <summary>
    /// Short descriptions of the buttons of the main screen, shown when the mouse rests on them or a finger is held on them.
    /// </summary>
    public partial class FormGPS
    {
        private ButtonHints buttonHints;
        private Dictionary<string, string[]> hintTexts;

        private void AddButtonHints()
        {
            hintTexts = BuildHintTexts();
            buttonHints = new ButtonHints(FindButtonHint);
            Application.AddMessageFilter(buttonHints);
            FormFit.Watch(this);
            MessagePlace.Watch();
            FormFit.WatchMenu(fileToolStripMenuItem);
            foreach (ToolStrip bar in new ToolStrip[] { statusStrip1, statusStrip2, statusStripLeft })
                foreach (ToolStripDropDownItem menu in bar.Items.OfType<ToolStripDropDownItem>()) FormFit.WatchMenu(menu);
            FormClosed += (s, e) => { Application.RemoveMessageFilter(buttonHints); buttonHints.Dispose(); };
        }

        private ButtonHint FindButtonHint(Control c, Point screen)
        {
            if (c is ToolStrip strip)
            {
                ToolStripItem item = strip.GetItemAt(strip.PointToClient(screen));
                return item == null ? null : HintOf(item.Name, strip.RectangleToScreen(item.Bounds));
            }
            if (c == oglMain) return MapHint(oglMain.PointToClient(screen));
            if (c.FindForm() != this) return null;

            string name = c.Name;
            if (btnSimTime != null && Array.IndexOf(btnSimTime, c as Button) >= 0) name = "btnSimTime";
            else if (c is Button && name.StartsWith("btnSection") && name.EndsWith("Man")) name = "btnSectionMan";
            else if (c is Button && name.StartsWith("btnZone")) name = "btnZone";
            else if (c == btnAutoSteer && (recPath.isDrivingRecordedPath || (panelDrag.Visible && !recPath.isRecordOn))) name = "btnAutoSteer.path";
            else if (c == btnCycleLinesBk && ct.isContourBtnOn) name = "btnContourLock";
            else if (c == btnStartAgIO && timerSim.Enabled) name = "btnStartAgIO.sim";
            return HintOf(name, c.RectangleToScreen(c.ClientRectangle));
        }

        private ButtonHint HintOf(string name, Rectangle bounds)
        {
            if (string.IsNullOrEmpty(name) || !hintTexts.TryGetValue(name, out string[] t)) return null;
            return new ButtonHint { Title = T(t[0], t[2]), Text = T(t[1], t[3]), Bounds = bounds };
        }

        // the touch buttons drawn in the map
        private ButtonHint MapHint(Point p)
        {
            int x = p.X - HudSide, y = p.Y;
            string name = null;
            var r = new Rectangle(p.X - 24, p.Y - 24, 48, 48);
            if (x > HudWidth - 80 && x < HudWidth && y > 30 && y < 120) { name = "map.zoomIn"; r = new Rectangle(HudSide + HudWidth - 80, 30, 80, 90); }
            else if (x > HudWidth - 80 && x < HudWidth && y > 170 && y < 260) { name = "map.zoomOut"; r = new Rectangle(HudSide + HudWidth - 80, 170, 80, 90); }
            else if (isJobStarted && IsPanIcon(x, y)) name = "map.pan";
            else if (isJobStarted && IsHideBarIcon(x, y)) name = "map.hide";
            if (name != null) return HintOf(name, oglMain.RectangleToScreen(r));

            // number of a pass
            int pass = PassNumberAt(p, out Rectangle place);
            if (pass < 0) return null;
            string number = recPathLabels[pass].Text;
            return new ButtonHint
            {
                Title = T("Pass ", "Traka ") + number,
                Text = T("Hold the number: the tractor is guided to this pass and the plan goes on from there.",
                    "Drži broj: traktor se navodi na tu traku i plan se nastavlja od nje."),
                Bounds = oglMain.RectangleToScreen(place),
                Held = () => DriveToPass(number)
            };
        }

        // name of the button -> English name and description, Croatian name and description
        private static Dictionary<string, string[]> BuildHintTexts()
        {
            var d = new Dictionary<string, string[]>();
            void Add(string name, string en, string enText, string hr, string hrText) => d[name] = new[] { en, enText, hr, hrText };

            // right side
            Add("btnAutoSteer", "Autosteer", "Switches steering along the guidance line on or off.",
                "Autosteer", "Uključuje ili isključuje vođenje traktora po liniji.");
            Add("btnAutoSteer.path", "Drive the path", "Starts or stops driving along the selected path (plan).",
                "Vožnja po putanji", "Pokreće ili zaustavlja vožnju po odabranoj putanji (planu).");
            Add("btnAutoYouTurn", "Automatic U-turn", "The tractor turns into the next pass by itself at the end of the field. Needs a boundary.",
                "Automatski okret", "Traktor se na kraju polja sam okrene u sljedeći prolaz. Treba međa.");
            Add("btnSectionMasterAuto", "Sections automatic", "The implement switches on and off by itself, so nothing is worked twice.",
                "Sekcije automatski", "Priključak se sam pali i gasi, da se ništa ne radi dvaput.");
            Add("btnSectionMasterManual", "Sections by hand", "Switches all sections on or off, also over worked ground.",
                "Sekcije ručno", "Pali ili gasi sve sekcije, i preko obrađenog.");
            Add("btnAutoTrack", "AutoTrack", "While autosteer is off, the line nearest to the tractor is selected by itself.",
                "AutoTrack", "Dok je autosteer isključen, sam odabire liniju najbližu traktoru.");
            Add("btnCycleLines", "Next line", "Selects the next guidance line. Switches autosteer off.",
                "Sljedeća linija", "Odabire sljedeću liniju vođenja. Isključuje autosteer.");
            Add("btnCycleLinesBk", "Previous line", "Selects the previous guidance line. Switches autosteer off.",
                "Prethodna linija", "Odabire prethodnu liniju vođenja. Isključuje autosteer.");
            Add("btnContour", "Contour", "Guides beside the worked track, without a guidance line.",
                "Kontura", "Vodi uz već obrađeni trag, bez linije vođenja.");
            Add("btnContourLock", "Lock contour", "Stays on the current contour line, does not jump to another one.",
                "Zaključaj konturu", "Ostaje na trenutnoj konturi, ne skače na drugu.");

            // bottom
            Add("btnTrack", "Guidance lines", "Grey: switches to the guidance line, the path goes off. Coloured: opens the menu for new lines and moving them.",
                "Linije vođenja", "Siva: prebacuje na liniju vođenja, putanja se gasi. U boji: otvara izbornik za nove linije i pomicanje.");
            Add("btnAutoPlan", "Automatic plan", "Grey: switches to the saved path, the guidance line goes off. Coloured: makes a new plan for the field.",
                "Automatski plan", "Siva: prebacuje na spremljenu putanju, linija vođenja se gasi. U boji: izrađuje novi plan za polje.");
            Add("btnAutoRouter", "AutoRouter", "Grey: switches to the saved path, the guidance line goes off. Coloured, or no saved path: opens the AutoRouter.",
                "AutoRouter", "Siva: prebacuje na spremljenu putanju, linija vođenja se gasi. U boji, ili kad nema putanje: otvara AutoRouter.");
            Add("btnFieldClose", "Close the field", "Saves everything and closes the open field.",
                "Zatvori polje", "Sprema sve i zatvara otvoreno polje.");
            Add("btnDeleteApplied", "Delete the work", "Deletes the worked area of this field, after a question. The boundary, lines and plans stay.",
                "Obriši obrađeno", "Uz potvrdu briše obrađenu površinu ovog polja. Međa, linije i planovi ostaju.");
            Add("btnFlag", "Flag", "Puts a flag at the place of the tractor.",
                "Zastavica", "Stavlja zastavicu na mjesto gdje je traktor.");
            Add("btnSnapToPivot", "Line to the tractor", "Moves the guidance line to where the tractor is now.",
                "Linija na traktor", "Pomiče liniju vođenja tamo gdje je traktor sada.");
            Add("btnAdjLeft", "Line to the left", "Moves the guidance line a little to the left.",
                "Pomak ulijevo", "Pomiče liniju vođenja malo ulijevo.");
            Add("btnAdjRight", "Line to the right", "Moves the guidance line a little to the right.",
                "Pomak udesno", "Pomiče liniju vođenja malo udesno.");
            Add("btnHeadlandOnOff", "Headland", "Switches the headland on or off.",
                "Uvratina", "Uključuje ili isključuje uvratinu.");
            Add("cboxIsSectionControlled", "Sections at the headland", "When on, the headland switches the sections off and on.",
                "Sekcije na uvratini", "Kad je uključeno, uvratina gasi i pali sekcije.");
            Add("btnHydLift", "Implement lift", "Lifts and lowers the implement by itself at the headland.",
                "Podizanje priključka", "Na uvratini sam diže i spušta priključak.");
            Add("btnTramDisplayMode", "Tram lines", "Changes which tram lines are shown: all, lines only, outer only or none.",
                "Stalni tragovi", "Mijenja prikaz stalnih tragova: svi, samo linije, samo vanjski ili ništa.");
            Add("btnResetToolHeading", "Implement straight", "Puts the drawn trailed implement straight behind the tractor.",
                "Poravnaj priključak", "Crtež vučenog priključka poravna ravno iza traktora.");
            Add("btnChangeMappingColor", "Colour of the work", "Choose the colour of the worked area.",
                "Boja obrađenog", "Odabir boje kojom se crta obrađena površina.");
            Add("btnYouSkipEnable", "Skipping passes", "How passes are skipped at a turn: normal, alternating or past the worked ones.",
                "Preskakanje prolaza", "Kako se kod okreta preskaču prolazi: obično, naizmjenično ili preko obrađenih.");
            Add("cboxpRowWidth", "Passes to skip", "How many passes are skipped at a U-turn.",
                "Broj preskočenih prolaza", "Koliko se prolaza preskoči kod okreta.");

            // menu of the guidance lines
            Add("btnNudge", "Move the line", "Opens the window for moving the guidance line to the left or right.",
                "Pomakni liniju", "Otvara prozor za pomicanje linije vođenja lijevo ili desno.");
            Add("btnRefNudge", "Move the original line", "Moves the saved line itself, not only the pass being driven.",
                "Pomakni osnovnu liniju", "Pomiče samu spremljenu liniju, ne samo trenutni prolaz.");
            Add("btnABDraw", "Lines from the boundary", "Makes guidance lines along the boundary on the field map.",
                "Linije iz međe", "Na karti polja izrađuje linije vođenja uz među.");
            Add("btnPlusAB", "New line quickly", "Makes a new guidance line while driving.",
                "Brza nova linija", "Nova linija vođenja tijekom vožnje.");
            Add("btnBuildTracks", "List of lines", "All guidance lines: select, add, rename or delete.",
                "Popis linija", "Sve linije vođenja: odabir, nova, preimenovanje i brisanje.");
            Add("btnTracksOff", "Line off", "Switches the guidance line off. It stays saved.",
                "Isključi liniju", "Isključuje liniju vođenja. Linija ostaje spremljena.");
            Add("cboxAutoSnapToPivot", "Line to the tractor by itself", "When autosteer is switched on, the line moves to the tractor by itself.",
                "Linija sama na traktor", "Kad uključiš autosteer, linija se sama pomakne na traktor.");

            // recorded path
            Add("btnPathGoStop", "Drive the path", "Starts or stops driving along the path.",
                "Vožnja po putanji", "Pokreće ili zaustavlja vožnju po putanji.");
            Add("btnResumePath", "Where to start", "Where the path starts: at the beginning, at the last stop or at the nearest point.",
                "Odakle krenuti", "Odakle počinje putanja: od početka, od zadnjeg mjesta ili od najbliže točke.");
            Add("btnPathRecordStop", "Record a path", "Records the drive. Press again to stop and save it under a name.",
                "Snimi putanju", "Snima vožnju. Drugi pritisak zaustavlja i sprema pod imenom.");
            Add("btnPickPath", "Saved paths", "Opens the list of the saved paths and plans of the field.",
                "Spremljene putanje", "Otvara popis spremljenih putanja i planova za polje.");
            Add("btnSwapABRecordedPath", "Reverse the path", "Drives the path the other way, from the end to the beginning.",
                "Okreni putanju", "Putanja se vozi u suprotnom smjeru, od kraja prema početku.");

            // left side
            Add("btnLeftMenu", "Menu", "Opens or closes the menu on the left side.",
                "Izbornik", "Otvara ili zatvara izbornik na lijevoj strani.");
            Add("btnNavigationSettings", "View", "2D or 3D view, tilt, grid, brightness, day and night.",
                "Prikaz", "2D ili 3D prikaz, nagib, mreža, svjetlina, dan i noć.");
            Add("toolStripDropDownButton1", "Settings", "Tractor, implement, steering, colours, folders and all other settings.",
                "Postavke", "Traktor, priključak, upravljanje, boje, mape i sve ostale postavke.");
            Add("toolStripDropDownButton4", "Special functions", "Wizards, charts, boundary tool, contour deletion, camera and position offset.",
                "Posebne funkcije", "Čarobnjaci, grafikoni, alat za među, brisanje kontura, kamera i pomak položaja.");
            Add("btnJobMenu", "Fields", "Open, make or close a field.",
                "Polja", "Otvaranje, izrada i zatvaranje polja.");
            Add("toolStripBtnFieldTools", "Field tools", "Boundary, headland, tram lines, paths, plan and deletion of the work. Needs an open field.",
                "Alati za polje", "Međa, uvratina, stalni tragovi, putanje, plan i brisanje obrađenog. Treba otvoreno polje.");
            Add("btnAutoSteerConfig", "Steering settings", "Settings and tuning of the autosteer.",
                "Postavke upravljanja", "Podešavanje autosteera i osjetljivosti upravljanja.");
            Add("btnStartAgIO", "AgIO", "Starts AgIO: the connection with the GPS, NTRIP and the modules.",
                "AgIO", "Pokreće AgIO: veza s GPS-om, NTRIP-om i modulima.");
            Add("btnStartAgIO.sim", "AgIO", "Off, because the simulator is on.",
                "AgIO", "Isključeno jer radi simulator.");

            // view panel
            Add("btnTiltUp", "Tilt", "Looks more from above.", "Nagib", "Pogled više odozgo.");
            Add("btnTiltDn", "Tilt", "Looks more from the side.", "Nagib", "Pogled više sa strane.");
            Add("btn2D", "2D, driving direction up", "From above, the map turns with the tractor.", "2D, smjer vožnje gore", "Odozgo, karta se okreće s traktorom.");
            Add("btnN2D", "2D, north up", "From above, north is always up.", "2D, sjever gore", "Odozgo, sjever je uvijek gore.");
            Add("btn3D", "3D view", "From behind the tractor, at an angle.", "3D prikaz", "Pogled iza traktora, pod kutom.");
            Add("btnGrid", "Grid", "Settings of the grid on the map. Needs an open field.", "Mreža", "Postavke mreže na karti. Treba otvoreno polje.");
            Add("btnBrightnessUp", "Brighter", "Makes the screen brighter.", "Svjetlije", "Pojačava svjetlinu ekrana.");
            Add("btnBrightnessDn", "Darker", "Makes the screen darker.", "Tamnije", "Smanjuje svjetlinu ekrana.");
            Add("btnDayNightMode", "Day / night", "Changes between day and night colours.", "Dan / noć", "Mijenja dnevne i noćne boje.");

            // top
            Add("fileToolStripMenuItem", "Main menu", "Vehicle profile, language, simulator, reset, updates and help.",
                "Glavni izbornik", "Profil vozila, jezik, simulator, resetiranje, nadogradnja i pomoć.");
            Add("btnFieldStats", "Field data", "Shows the area, the work done and what is left. Needs an open field.",
                "Podaci o polju", "Prikazuje površinu, obrađeno i preostalo. Treba otvoreno polje.");
            Add("btnGPSData", "GPS data", "Shows the position, satellites and accuracy.",
                "GPS podaci", "Prikazuje položaj, satelite i točnost.");
            Add("btnChargeStatus", "Battery", "Shows whether the tablet is charging.",
                "Baterija", "Pokazuje puni li se tablet.");
            Add("btnMinimizeMainForm", "Minimize", "Puts the program down to the taskbar.",
                "Smanji", "Spušta program na traku zadataka.");
            Add("btnMaximizeMainForm", "Full screen", "Changes between the full screen and a window.",
                "Cijeli ekran", "Mijenja između cijelog ekrana i prozora.");
            Add("btnShutdown", "Exit", "Closes the program.",
                "Izlaz", "Zatvara program.");

            // sections
            Add("btnSectionMan", "Section", "Changes this section: off, automatic, always on.",
                "Sekcija", "Mijenja ovu sekciju: isključena, automatska, stalno uključena.");
            Add("btnZone", "Zone", "Changes this group of sections: off, automatic, always on.",
                "Zona", "Mijenja ovu grupu sekcija: isključena, automatska, stalno uključena.");

            // simulator
            Add("btnSimTime", "Simulator speed", "Runs the simulation at normal, 10 or 50 times the speed.",
                "Brzina simulacije", "Simulacija ide normalno, 10 ili 50 puta brže.");
            Add("btnSpeedDn", "Slower", "Slows the simulated tractor down, then drives backwards.",
                "Sporije", "Usporava traktor u simulatoru, zatim vozi unazad.");
            Add("btnSimSpeedUp", "Faster", "Speeds the simulated tractor up.",
                "Brže", "Ubrzava traktor u simulatoru.");
            Add("btnSimSetSpeedToZero", "Stop", "Stops the simulated tractor.",
                "Stani", "Zaustavlja traktor u simulatoru.");
            Add("btnSimReverseDirection", "Turn round", "Turns the simulated tractor round on the spot.",
                "Okreni", "Okreće traktor u simulatoru na mjestu za 180°.");
            Add("btnResetSim", "Reset position", "Puts the simulated tractor back to the start position.",
                "Početni položaj", "Vraća traktor u simulatoru na početni položaj.");
            Add("btnResetSteerAngle", "Wheels straight", "Puts the wheels of the simulated tractor straight.",
                "Kotači ravno", "Ravna kotače traktora u simulatoru.");
            Add("hsbarSteerAngle", "Steering", "Steers the simulated tractor by hand.",
                "Volan", "Ručno upravljanje traktorom u simulatoru.");

            // map
            Add("map.zoomIn", "Closer", "Makes the map larger.", "Približi", "Povećava kartu.");
            Add("map.zoomOut", "Farther", "Shows more of the field.", "Udalji", "Prikazuje više polja.");
            Add("map.pan", "Move the map", "Opens the arrows for moving the map.", "Pomicanje karte", "Otvara strelice za pomicanje karte.");
            Add("map.hide", "Hide the bars", "Hides or shows the buttons at the bottom.", "Sakrij tipke", "Skriva ili prikazuje tipke na dnu.");
            return d;
        }
    }
}
