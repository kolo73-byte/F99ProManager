// Finestra principale di F99 Pro Manager.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace F99ProManager
{
    public class MainForm : Form
    {
        // ---- stato
        private AulaKeyboard kb;
        private bool busy, guardRunning;
        private int tick, failCount;
        private byte[] config;
        private readonly byte[][] matrix = new byte[4][];
        private readonly byte[][] pending = new byte[4][];
        private byte[][] original;
        private byte[] rgb, rgbEdit;
        private List<Macro> macros = new List<Macro>();
        private bool macrosLoaded;
        private int[] battery;

        // ---- controlli comuni
        private TabControl tabs;
        private TabPage tabDevice, tabLight, tabKeys, tabMacro, tabTest, tabProfiles;
        private ToolStripStatusLabel stConn, stBat, stMsg;
        private System.Windows.Forms.Timer guardTimer, flashTimer;

        // ---- dispositivo
        private Label lblDevice;
        private CheckBox chkGuard;
        private ComboBox cmbSleep, cmbLink;
        private TextBox txtLog;

        // ---- illuminazione
        private ComboBox cmbEffect, cmbColor;
        private TrackBar trkBright, trkSpeed;
        private Label lblBrightVal, lblSpeedVal;
        private KeyboardView kvRgb;
        private Panel pnlSwatch;
        private Color paint = Color.FromArgb(0, 160, 255);
        private bool suppress;

        // ---- tasti
        private ComboBox cmbLayer, cmbType, cmbValue, cmbMacroMode;
        private KeyboardView kvKeys;
        private Label lblSel, lblPending, lblValue, lblMode, lblParam;
        private CheckBox chkCtrl, chkShift, chkAlt, chkWin, chkFn;
        private NumericUpDown numParam;
        private TextBox txtHex;
        private int selSlot = -1;

        // ---- macro
        private ListBox lstMacros;
        private TextBox txtMacroName;
        private ListView lvSteps;
        private CapturePad padRec;
        private Button btnRecord;
        private bool recording, recStarted;
        private long lastRecMs;
        private readonly Stopwatch recWatch = new Stopwatch();
        private CheckBox chkRealDelay;
        private NumericUpDown numFixedDelay, numStepDelay;
        private Label lblBank;

        // ---- test
        private KeyboardView kvTest;
        private ListBox lstTest;
        private Label lblTestStats;
        private readonly HashSet<int> tested = new HashSet<int>();
        private readonly Dictionary<int, long> lastUp = new Dictionary<int, long>();
        private readonly Dictionary<int, int> pressCount = new Dictionary<int, int>();
        private int chatter, knobUp, knobDown, knobMute, knobFw = -1;
        private readonly Stopwatch testWatch = Stopwatch.StartNew();
        private long knobFlashUntil;

        public MainForm()
        {
            Text = "F99 Pro Manager";
            Font = new Font("Segoe UI", 9f);
            ClientSize = new Size(1180, 790);
            MinimumSize = new Size(1000, 700);
            StartPosition = FormStartPosition.CenterScreen;

            var status = new StatusStrip();
            stConn = new ToolStripStatusLabel("Non connessa");
            stBat = new ToolStripStatusLabel("");
            stMsg = new ToolStripStatusLabel("");
            stMsg.Spring = true;
            stMsg.TextAlign = ContentAlignment.MiddleRight;
            status.Items.Add(stConn);
            status.Items.Add(new ToolStripSeparator());
            status.Items.Add(stBat);
            status.Items.Add(stMsg);

            tabs = new TabControl();
            tabs.Dock = DockStyle.Fill;
            tabDevice = new TabPage("Dispositivo");
            tabLight = new TabPage("Illuminazione");
            tabKeys = new TabPage("Tasti");
            tabMacro = new TabPage("Macro");
            tabTest = new TabPage("Test tasti");
            tabProfiles = new TabPage("Profili e backup");
            tabs.TabPages.AddRange(new TabPage[] { tabDevice, tabLight, tabKeys, tabMacro, tabTest, tabProfiles });
            tabs.SelectedIndexChanged += (s, e) =>
            {
                if (tabs.SelectedTab == tabTest) kvTest.Focus();
            };

            Controls.Add(tabs);
            Controls.Add(status);

            BuildDeviceTab();
            BuildLightTab();
            BuildKeysTab();
            BuildMacroTab();
            BuildTestTab();
            BuildProfilesTab();

            guardTimer = new System.Windows.Forms.Timer();
            guardTimer.Interval = 2000;
            guardTimer.Tick += (s, e) => GuardTick();
            guardTimer.Start();

            flashTimer = new System.Windows.Forms.Timer();
            flashTimer.Interval = 80;
            flashTimer.Tick += (s, e) =>
            {
                if (knobFlashUntil > 0 && testWatch.ElapsedMilliseconds > knobFlashUntil)
                {
                    knobFlashUntil = 0;
                    kvTest.Pressed.Remove(KeyDb.KnobSlot);
                    kvTest.Invalidate();
                }
            };
            flashTimer.Start();

            Shown += (s, e) => DoConnect();
            FormClosing += (s, e) =>
            {
                guardTimer.Stop();
                var k = kb;
                kb = null;
                if (k != null)
                {
                    lock (k.Sync) k.Dispose();
                }
            };
            RefreshAll();
        }

        // =================================================================== helper UI

        private static T Place<T>(Control parent, T c, int x, int y, int w, int h) where T : Control
        {
            c.Location = new Point(x, y);
            c.Size = new Size(w, h);
            parent.Controls.Add(c);
            return c;
        }

        private static Button Btn(Control p, string text, int x, int y, int w, EventHandler click)
        {
            var b = Place(p, new Button(), x, y, w, 30);
            b.Text = text;
            b.Click += click;
            return b;
        }

        /// <summary>Allarga (e/o allunga) il controllo fino al bordo della scheda, ricalcolando a ogni ridimensionamento.</summary>
        private static void Stretch(Control c, bool horizontal, bool vertical)
        {
            Control parent = c.Parent;
            int x = c.Left, y = c.Top;
            EventHandler layout = (s, e) =>
            {
                int w = horizontal ? Math.Max(200, parent.ClientSize.Width - x - 16) : c.Width;
                int h = vertical ? Math.Max(80, parent.ClientSize.Height - y - 12) : c.Height;
                if (c.Width != w || c.Height != h) c.Size = new Size(w, h);
            };
            parent.Resize += layout;
            parent.VisibleChanged += layout;
        }

        private static Label Lbl(Control p, string text, int x, int y, int w, int h)
        {
            var l = Place(p, new Label(), x, y, w, h);
            l.Text = text;
            return l;
        }

        private static ComboBox Combo(Control p, int x, int y, int w)
        {
            var c = Place(p, new ComboBox(), x, y, w, 24);
            c.DropDownStyle = ComboBoxStyle.DropDownList;
            return c;
        }

        private void SetMsg(string text)
        {
            stMsg.Text = text;
        }

        private void Log(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            string line = DateTime.Now.ToString("HH:mm:ss") + "  " + text.TrimEnd().Replace("\n", "\r\n          ");
            txtLog.AppendText(line + "\r\n");
            txtLog.SelectionStart = txtLog.TextLength;
            txtLog.ScrollToCaret();
        }

        private void Ui(Action a)
        {
            try
            {
                if (!IsDisposed && IsHandleCreated) BeginInvoke(a);
            }
            catch (InvalidOperationException)
            {
            }
        }

        private static void Info(IWin32Window owner, string text)
        {
            MessageBox.Show(owner, text, "F99 Pro Manager", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private static bool Confirm(IWin32Window owner, string text)
        {
            return MessageBox.Show(owner, text, "F99 Pro Manager", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
        }

        private bool NeedWired(string what)
        {
            if (kb == null)
            {
                Info(this, "Tastiera non connessa. Vai nella scheda \"Dispositivo\" e premi Connetti.");
                return false;
            }
            if (!kb.IsWired)
            {
                Info(this, "Per " + what + " serve il cavo USB.\n\nIn 2.4 GHz il firmware della F99 Pro accetta solo letture e il cambio di effetto.");
                return false;
            }
            return true;
        }

        private async Task<bool> RunOp(string desc, Action<AulaKeyboard> op)
        {
            var k = kb;
            if (k == null)
            {
                Info(this, "Tastiera non connessa. Vai nella scheda \"Dispositivo\" e premi Connetti.");
                return false;
            }
            if (busy)
            {
                SetMsg("Attendi: un'altra operazione è in corso");
                return false;
            }
            busy = true;
            SetMsg(desc + "…");
            UseWaitCursor = true;
            try
            {
                await Task.Run(() =>
                {
                    lock (k.Sync) op(k);
                });
                SetMsg(desc + ": completato");
                return true;
            }
            catch (Exception ex)
            {
                SetMsg(desc + ": errore");
                Log(desc + " - errore: " + ex.Message);
                MessageBox.Show(this, ex.Message, desc, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            finally
            {
                busy = false;
                UseWaitCursor = false;
            }
        }

        // =================================================================== connessione

        private async void DoConnect()
        {
            if (busy) return;
            busy = true;
            var old = kb;
            kb = null;
            if (old != null)
            {
                lock (old.Sync) old.Dispose();
            }
            var sb = new StringBuilder();
            AulaKeyboard k = null;
            SetMsg("Ricerca della tastiera…");
            try
            {
                LinkType pref = cmbLink.SelectedIndex == 1 ? LinkType.Wired : cmbLink.SelectedIndex == 2 ? LinkType.Wireless : LinkType.None;
                sb.AppendLine("Collegamento richiesto: " + cmbLink.Text);
                k = await Task.Run(() => AulaKeyboard.Connect(sb, pref));
            }
            catch (Exception ex)
            {
                sb.AppendLine("Errore: " + ex.Message);
            }
            finally
            {
                busy = false;
            }
            Log(sb.ToString());
            if (k == null)
            {
                SetMsg("Tastiera non trovata");
                RefreshAll();
                return;
            }
            kb = k;
            failCount = 0;
            await LoadAll();
        }

        private async Task LoadAll()
        {
            var k = kb;
            if (k == null) return;
            bool wired = k.IsWired;
            byte[] cfg = null, rg = null, mc = null;
            var mx = new byte[4][];
            int[] bat = null;
            var sb = new StringBuilder();
            bool ok = await RunOp("Lettura della configurazione", kk =>
            {
                try { bat = kk.ReadBattery(); }
                catch (Exception ex) { sb.AppendLine("Batteria: " + ex.Message); }
                cfg = kk.ReadConfig();
                int layers = wired ? 4 : 1;
                for (int l = 0; l < layers; l++)
                {
                    try { mx[l] = kk.ReadMatrix(l); }
                    catch (Exception ex) { sb.AppendLine("Tasti livello " + l + ": " + ex.Message); }
                }
                try { rg = kk.ReadRgb(); }
                catch (Exception ex) { sb.AppendLine("Colori: " + ex.Message); }
                if (wired)
                {
                    try { mc = kk.ReadMacros(); }
                    catch (Exception ex) { sb.AppendLine("Macro: " + ex.Message); }
                }
            });
            Log(sb.ToString());
            if (!ok)
            {
                RefreshAll();
                return;
            }

            config = cfg;
            battery = bat;
            for (int l = 0; l < 4; l++)
            {
                matrix[l] = mx[l];
                pending[l] = mx[l] == null ? null : (byte[])mx[l].Clone();
            }
            rgb = rg;
            rgbEdit = rg == null ? new byte[AulaKeyboard.RgbLen] : (byte[])rg.Clone();
            macrosLoaded = mc != null;
            macros = mc != null ? MacroCodec.Parse(mc) : new List<Macro>();

            if (wired && rg != null && mc != null && mx[0] != null && mx[1] != null && mx[2] != null && mx[3] != null &&
                !File.Exists(Store.OriginalProfile))
            {
                try
                {
                    var p = new Profile();
                    p.Config = cfg;
                    for (int l = 0; l < 4; l++) p.Matrix[l] = mx[l];
                    p.Rgb = rg;
                    p.Macros = mc;
                    p.Save(Store.OriginalProfile);
                    Log("Salvata la copia della configurazione originale: " + Store.OriginalProfile);
                }
                catch (Exception ex)
                {
                    Log("Impossibile salvare la copia originale: " + ex.Message);
                }
            }
            LoadOriginal();
            Log("Configurazione letta" + (wired ? " (cavo USB)." : " (2.4 GHz: solo lettura)."));
            RefreshAll();
        }

        private void LoadOriginal()
        {
            original = null;
            try
            {
                if (File.Exists(Store.OriginalProfile))
                {
                    var p = Profile.Load(Store.OriginalProfile);
                    original = p.Matrix;
                }
            }
            catch (Exception ex)
            {
                Log("Copia originale non leggibile: " + ex.Message);
            }
        }

        private void RefreshAll()
        {
            RefreshDevice();
            RefreshEffectUi();
            RefreshRgbView();
            RefreshKeysView();
            RefreshMacroList();
        }

        // =================================================================== controllo periodico

        private void GuardTick()
        {
            var k = kb;
            if (k == null || busy || guardRunning) return;
            bool doGuard = chkGuard.Checked;
            bool doBattery = (++tick % 15) == 0;
            guardRunning = true;
            Task.Run(() =>
            {
                string msg = null;
                int knob = -1;
                int[] bat = null;
                bool failed = false;
                if (!Monitor.TryEnter(k.Sync)) return;
                try
                {
                    if (k.DeviceInfo == null) return;
                    byte[] c = k.ReadConfig();
                    knob = c[0x38];
                    if (doGuard && c[0x1A] == 1)
                    {
                        c[0x1A] = 0;
                        k.WriteConfig(c, false);
                        msg = "La manopola era entrata in modalità firmware (pressione lunga): ripristinata automaticamente.";
                    }
                    if (doBattery)
                    {
                        try { bat = k.ReadBattery(); }
                        catch { }
                    }
                }
                catch
                {
                    failed = true;
                }
                finally
                {
                    Monitor.Exit(k.Sync);
                }
                Ui(() =>
                {
                    if (kb != k) return;
                    if (failed)
                    {
                        failCount++;
                        if (failCount == 3)
                        {
                            stConn.Text = "Nessuna risposta: tastiera scollegata o in standby?";
                            Log("La tastiera non risponde. Se l'hai scollegata, premi Connetti nella scheda Dispositivo.");
                        }
                        return;
                    }
                    if (failCount >= 3) RefreshDevice();
                    failCount = 0;
                    if (msg != null) Log(msg);
                    if (knob >= 0 && knob != knobFw)
                    {
                        knobFw = knob;
                        UpdateTestStats();
                    }
                    if (bat != null)
                    {
                        battery = bat;
                        RefreshDevice();
                    }
                });
            }).ContinueWith(t => { guardRunning = false; });
        }

        // =================================================================== scheda Dispositivo

        private void BuildDeviceTab()
        {
            var p = tabDevice;
            Lbl(p, "Leggi da:", 16, 22, 62, 22);
            cmbLink = Combo(p, 80, 19, 250);
            cmbLink.Items.AddRange(new object[] { "Automatico (prima il cavo USB)", "Cavo USB", "Ricevitore 2.4 GHz" });
            string linkFile = Path.Combine(Store.Root, "collegamento.txt");
            int savedLink = 0;
            try { if (File.Exists(linkFile)) int.TryParse(File.ReadAllText(linkFile).Trim(), out savedLink); }
            catch { }
            cmbLink.SelectedIndex = savedLink >= 0 && savedLink <= 2 ? savedLink : 0;
            cmbLink.SelectedIndexChanged += (s, e) =>
            {
                try { File.WriteAllText(linkFile, cmbLink.SelectedIndex.ToString()); }
                catch { }
                if (!busy) DoConnect();
            };
            Btn(p, "Connetti / ricollega", 340, 16, 170, (s, e) => DoConnect());
            Btn(p, "Rileggi tutto", 520, 16, 120, async (s, e) => { if (kb != null) await LoadAll(); });
            Btn(p, "Diagnostica HID", 650, 16, 140, (s, e) => DoDiagnostics());
            Lbl(p, "Con il ricevitore: luci ed effetti sì; tasti, colori per tasto e macro solo via cavo. " +
                   "Se il cavo è collegato, la tastiera ignora il ricevitore: per usarlo scollega il cavo.", 800, 14, 346, 40).ForeColor = Color.DimGray;

            lblDevice = Lbl(p, "", 16, 60, 760, 130);
            lblDevice.Font = new Font("Segoe UI", 10f);

            chkGuard = Place(p, new CheckBox(), 16, 196, 900, 24);
            chkGuard.Text = "Esci automaticamente dalla \"modalità firmware\" della manopola (si attiva tenendola premuta 2 secondi e blocca il volume)";
            chkGuard.Checked = true;

            Lbl(p, "Standby della tastiera dopo:", 16, 234, 190, 24).TextAlign = ContentAlignment.MiddleLeft;
            cmbSleep = Combo(p, 210, 234, 120);
            foreach (int sec in KeyDb.SleepSeconds)
                cmbSleep.Items.Add(sec < 60 ? sec + " s" : (sec % 60 == 0 ? (sec / 60) + " min" : (sec / 60.0).ToString("0.#") + " min"));
            Btn(p, "Applica", 340, 231, 90, (s, e) => DoApplySleep());
            var lblSys = Lbl(p, "I tasti F1\u2013F12 fanno luminosit\u00e0/volume invece di F1\u2013F12? La tastiera \u00e8 in modalit\u00e0 macOS: " +
                "premi Fn + W per tornare a Windows.   (Fn + E macOS \u00b7 Fn + Q Android \u00b7 Fn + R Linux)", 446, 229, 700, 36);
            lblSys.ForeColor = Color.FromArgb(0, 90, 160);

            Lbl(p, "Registro (scorri con la rotella o la barra a destra):", 16, 276, 400, 20);
            Btn(p, "Copia registro", 846, 264, 140, (s, e) =>
            {
                if (txtLog.TextLength > 0) Clipboard.SetText(txtLog.Text);
                SetMsg("Registro copiato negli appunti");
            });
            Btn(p, "Pulisci registro", 996, 264, 140, (s, e) => txtLog.Clear());
            txtLog = Place(p, new TextBox(), 16, 298, 1130, 400);
            txtLog.Multiline = true;
            txtLog.ReadOnly = true;
            txtLog.ScrollBars = ScrollBars.Vertical;
            txtLog.Font = new Font("Consolas", 9f);
            txtLog.WordWrap = true;
            Stretch(txtLog, true, true);
            txtLog.BackColor = Color.White;
            Log("F99 Pro Manager avviato. Backup e profili in: " + Store.Root);
        }

        private void RefreshDevice()
        {
            if (kb == null)
            {
                lblDevice.Text = "Nessuna tastiera connessa.\n\n" +
                    "Collega la F99 Pro con il cavo USB (consigliato: abilita tutte le funzioni) oppure usa il ricevitore 2.4 GHz, poi premi \"Connetti\".\n" +
                    "Chiudi il driver ufficiale AULA prima di usare questa app: due programmi insieme possono disturbarsi.\n" +
                    "In Bluetooth la configurazione non è disponibile.";
                stConn.Text = "Non connessa";
                stBat.Text = "";
                return;
            }
            var sb = new StringBuilder();
            sb.AppendLine("Collegamento: " + (kb.IsWired ? "cavo USB (tutte le funzioni)" : "ricevitore 2.4 GHz (lettura, effetti; per tasti, colori e macro serve il cavo)"));
            var info = kb.DeviceInfo;
            if (info != null) sb.AppendLine(string.Format("Dispositivo USB: {0:X4}:{1:X4}", info.Vid, info.Pid));
            sb.AppendLine("Modello: " + (kb.IsF99Pro ? "AULA / EPOMAKER F99 Pro (riconosciuto)" : "non confermato (identità: " + AulaKeyboard.Hex(kb.Identity) + ")"));
            if (battery != null)
                sb.AppendLine("Batteria: " + battery[0] + "%" + ((battery[1] & 0x10) != 0 ? "  (alimentata via USB / in carica)" : ""));
            if (config != null)
            {
                int e = config[0x0A];
                sb.AppendLine("Effetto luci attivo: " + (e < KeyDb.Effects.Length ? KeyDb.Effects[e] : "#" + e));
            }
            lblDevice.Text = sb.ToString();
            stConn.Text = kb.IsWired ? "Connessa via cavo USB" : "Connessa via 2.4 GHz";
            stBat.Text = battery != null ? ("Batteria " + battery[0] + "%" + ((battery[1] & 0x10) != 0 ? " ⚡" : "")) : "";

            if (config != null)
            {
                int code = config[0x18];
                int idx = Array.IndexOf(KeyDb.SleepCodes, code);
                cmbSleep.SelectedIndex = idx;
            }
        }

        private async void DoApplySleep()
        {
            if (cmbSleep.SelectedIndex < 0) return;
            int code = KeyDb.SleepCodes[cmbSleep.SelectedIndex];
            byte[] result = null;
            if (await RunOp("Impostazione dello standby", k => { result = k.PatchConfig(p => { p[0x18] = (byte)code; }); }))
            {
                config = result;
                RefreshDevice();
            }
        }

        private async void DoDiagnostics()
        {
            var sb = new StringBuilder();
            await Task.Run(() =>
            {
                try
                {
                    var all = HidDevice.Enumerate(0, 0);
                    sb.AppendLine("Interfacce HID con VID AULA/SinoWealth (258A) o del ricevitore (3554):");
                    int n = 0;
                    foreach (var d in all)
                    {
                        if (d.Vid != 0x258A && d.Vid != 0x3554) continue;
                        sb.AppendLine("  " + d);
                        n++;
                    }
                    if (n == 0) sb.AppendLine("  nessuna");
                    sb.AppendLine("Totale interfacce HID nel sistema: " + all.Count);
                }
                catch (Exception ex)
                {
                    sb.AppendLine("Errore: " + ex.Message);
                }
            });
            if (kb != null)
            {
                sb.AppendLine("Identità: " + AulaKeyboard.Hex(kb.Identity));
                if (config != null) sb.AppendLine("Pagina di configurazione:\n" + AulaKeyboard.Hex(config));
            }
            Log(sb.ToString());
        }

        // =================================================================== scheda Illuminazione

        private void BuildLightTab()
        {
            var p = tabLight;
            Lbl(p, "Effetto:", 16, 20, 60, 22);
            cmbEffect = Combo(p, 78, 17, 250);
            foreach (string e in KeyDb.Effects) cmbEffect.Items.Add(e);
            cmbEffect.SelectedIndexChanged += (s, e) => { if (!suppress) LoadEffectParams(); };

            Lbl(p, "Luminosità:", 345, 20, 75, 22);
            trkBright = Place(p, new TrackBar(), 420, 12, 150, 40);
            trkBright.Minimum = 0;
            trkBright.Maximum = 9;
            trkBright.TickStyle = TickStyle.BottomRight;
            lblBrightVal = Lbl(p, "", 572, 20, 30, 22);
            trkBright.ValueChanged += (s, e) => { lblBrightVal.Text = trkBright.Value.ToString(); };

            Lbl(p, "Velocità:", 612, 20, 60, 22);
            trkSpeed = Place(p, new TrackBar(), 672, 12, 120, 40);
            trkSpeed.Minimum = 0;
            trkSpeed.Maximum = 4;
            trkSpeed.TickStyle = TickStyle.BottomRight;
            lblSpeedVal = Lbl(p, "", 794, 20, 30, 22);
            trkSpeed.ValueChanged += (s, e) => { lblSpeedVal.Text = trkSpeed.Value.ToString(); };

            Lbl(p, "Colore:", 832, 20, 50, 22);
            cmbColor = Combo(p, 884, 17, 110);
            foreach (string c in KeyDb.EffectColors) cmbColor.Items.Add(c);

            Btn(p, "Applica effetto", 1006, 14, 140, (s, e) => DoApplyEffect());

            kvRgb = Place(p, new KeyboardView(), 16, 62, 1130, 420);
            Stretch(kvRgb, true, false);
            kvRgb.Hint = "Colori per tasto: clic sinistro (anche trascinando) = colora · clic destro = preleva il colore";
            kvRgb.SlotMouse += OnRgbSlot;

            int y = 494;
            Btn(p, "Scegli colore…", 16, y, 130, (s, e) => PickColor());
            pnlSwatch = Place(p, new Panel(), 152, y, 46, 30);
            pnlSwatch.BorderStyle = BorderStyle.FixedSingle;
            pnlSwatch.BackColor = paint;
            pnlSwatch.Click += (s, e) => PickColor();

            int x = 214;
            Color[] quick =
            {
                Color.Red, Color.FromArgb(255, 120, 0), Color.Yellow, Color.Lime, Color.Cyan,
                Color.FromArgb(0, 120, 255), Color.FromArgb(150, 0, 255), Color.Magenta, Color.White
            };
            foreach (Color c in quick)
            {
                var sw = Place(p, new Panel(), x, y + 3, 24, 24);
                sw.BackColor = c;
                sw.BorderStyle = BorderStyle.FixedSingle;
                sw.Cursor = Cursors.Hand;
                Color cc = c;
                sw.Click += (s, e) => SetPaint(cc);
                x += 28;
            }

            Btn(p, "Colora tutti", 480, y, 110, (s, e) => FillAll(paint));
            Btn(p, "Spegni tutti", 596, y, 110, (s, e) => FillAll(Color.Black));
            Btn(p, "Annulla modifiche", 712, y, 140, (s, e) =>
            {
                rgbEdit = rgb == null ? new byte[AulaKeyboard.RgbLen] : (byte[])rgb.Clone();
                RefreshRgbView();
            });
            Btn(p, "Applica colori per tasto", 966, y, 180, (s, e) => DoWriteRgb());

            Lbl(p, "Gli effetti integrati funzionano anche in 2.4 GHz se il firmware lo consente; i colori per tasto richiedono il cavo USB. " +
                   "Applicando i colori per tasto la tastiera passa all'effetto \"Personalizzato\". Prima di ogni scrittura viene salvato un backup.",
                16, 536, 1130, 44).ForeColor = Color.DimGray;
        }

        private void RefreshEffectUi()
        {
            suppress = true;
            try
            {
                if (config == null)
                {
                    cmbEffect.SelectedIndex = -1;
                    return;
                }
                int e = config[0x0A];
                cmbEffect.SelectedIndex = e >= 0 && e < KeyDb.Effects.Length ? e : -1;
            }
            finally
            {
                suppress = false;
            }
            LoadEffectParams();
        }

        private void LoadEffectParams()
        {
            int e = cmbEffect.SelectedIndex;
            if (config == null || e < 1)
            {
                trkBright.Value = 0;
                trkSpeed.Value = 0;
                cmbColor.SelectedIndex = -1;
                lblBrightVal.Text = "0";
                lblSpeedVal.Text = "0";
                return;
            }
            int slot = (e - 1) * 2 + 0x3A;
            trkBright.Value = Math.Max(0, Math.Min(9, (int)config[slot]));
            trkSpeed.Value = Math.Max(0, Math.Min(4, config[slot + 1] >> 4));
            cmbColor.SelectedIndex = Math.Max(0, Math.Min(7, config[slot + 1] & 0x0F));
            lblBrightVal.Text = trkBright.Value.ToString();
            lblSpeedVal.Text = trkSpeed.Value.ToString();
        }

        private async void DoApplyEffect()
        {
            int e = cmbEffect.SelectedIndex;
            if (e < 0) return;
            int b = trkBright.Value, sp = trkSpeed.Value, c = Math.Max(0, cmbColor.SelectedIndex);
            byte[] result = null;
            bool ok = await RunOp("Applicazione dell'effetto", k =>
            {
                result = k.PatchConfig(p =>
                {
                    p[0x0A] = (byte)e;
                    p[0x09] = (byte)(e == 19 ? 1 : 0);
                    if (e >= 1)
                    {
                        int slot = (e - 1) * 2 + 0x3A;
                        p[slot] = (byte)b;
                        p[slot + 1] = (byte)((sp << 4) | c);
                    }
                });
            });
            if (ok)
            {
                config = result;
                RefreshDevice();
            }
        }

        private Color SlotColor(int slot)
        {
            if (rgbEdit == null || slot < 0 || slot >= AulaKeyboard.LedSlots) return Color.Black;
            return Color.FromArgb(rgbEdit[slot], rgbEdit[126 + slot], rgbEdit[252 + slot]);
        }

        private void SetSlotColor(int slot, Color c)
        {
            if (rgbEdit == null || slot < 0 || slot >= AulaKeyboard.LedSlots) return;
            rgbEdit[slot] = c.R;
            rgbEdit[126 + slot] = c.G;
            rgbEdit[252 + slot] = c.B;
        }

        private void RefreshRgbView()
        {
            kvRgb.Fill.Clear();
            kvRgb.Marked.Clear();
            if (rgbEdit == null)
            {
                kvRgb.Invalidate();
                return;
            }
            foreach (var k in KeyDb.Keys)
            {
                if (k.Slot >= AulaKeyboard.LedSlots) continue;
                kvRgb.Fill[k.Slot] = SlotColor(k.Slot);
                if (rgb != null && rgbEdit != null &&
                    (rgb[k.Slot] != rgbEdit[k.Slot] || rgb[126 + k.Slot] != rgbEdit[126 + k.Slot] || rgb[252 + k.Slot] != rgbEdit[252 + k.Slot]))
                    kvRgb.Marked.Add(k.Slot);
            }
            kvRgb.Invalidate();
        }

        private void OnRgbSlot(int slot, MouseButtons button)
        {
            if (slot >= AulaKeyboard.LedSlots) return;
            if (button == MouseButtons.Right)
            {
                SetPaint(SlotColor(slot));
                return;
            }
            if (button != MouseButtons.Left) return;
            SetSlotColor(slot, paint);
            RefreshRgbView();
        }

        private void SetPaint(Color c)
        {
            paint = Color.FromArgb(c.R, c.G, c.B);
            pnlSwatch.BackColor = paint;
        }

        private void PickColor()
        {
            using (var dlg = new ColorDialog())
            {
                dlg.Color = paint;
                dlg.FullOpen = true;
                if (dlg.ShowDialog(this) == DialogResult.OK) SetPaint(dlg.Color);
            }
        }

        private void FillAll(Color c)
        {
            if (rgbEdit == null) rgbEdit = new byte[AulaKeyboard.RgbLen];
            for (int s = 0; s < AulaKeyboard.LedSlots; s++) SetSlotColor(s, c);
            RefreshRgbView();
        }

        private async void DoWriteRgb()
        {
            if (!NeedWired("i colori per tasto")) return;
            if (rgbEdit == null) return;
            var data = (byte[])rgbEdit.Clone();
            byte[] newRgb = null, newCfg = null;
            bool ok = await RunOp("Scrittura dei colori per tasto", k =>
            {
                newRgb = k.WriteRgb(data);
                newCfg = k.PatchConfig(p =>
                {
                    p[0x09] = 1;
                    p[0x0A] = 19;
                });
            });
            if (ok)
            {
                rgb = newRgb;
                rgbEdit = (byte[])newRgb.Clone();
                config = newCfg;
                RefreshRgbView();
                RefreshEffectUi();
                RefreshDevice();
            }
        }

        // =================================================================== scheda Tasti

        private void BuildKeysTab()
        {
            var p = tabKeys;
            Lbl(p, "Livello:", 16, 20, 55, 22);
            cmbLayer = Combo(p, 72, 17, 220);
            cmbLayer.Items.AddRange(new object[] { "1 - Base", "2 - Fn", "3 - Fn 2", "4 - Tap (sperimentale)" });
            cmbLayer.SelectedIndex = 0;
            cmbLayer.SelectedIndexChanged += (s, e) => { selSlot = -1; RefreshKeysView(); UpdateFnState(); };

            Btn(p, "Rileggi dalla tastiera", 306, 14, 170, async (s, e) => { if (kb != null) await LoadAll(); });
            Btn(p, "Annulla modifiche del livello", 486, 14, 210, (s, e) =>
            {
                int l = cmbLayer.SelectedIndex;
                if (matrix[l] != null) pending[l] = (byte[])matrix[l].Clone();
                RefreshKeysView();
            });
            Btn(p, "Ripristina livello originale", 706, 14, 200, (s, e) =>
            {
                int l = cmbLayer.SelectedIndex;
                if (original == null || original[l] == null)
                {
                    Info(this, "Copia originale non disponibile (viene creata alla prima connessione via cavo).");
                    return;
                }
                pending[l] = (byte[])original[l].Clone();
                RefreshKeysView();
            });
            Btn(p, "Scrivi sulla tastiera", 966, 14, 180, (s, e) => DoWriteMatrix());

            kvKeys = Place(p, new KeyboardView(), 16, 56, 1130, 420);
            Stretch(kvKeys, true, false);
            kvKeys.Hint = "Clicca un tasto per vederne e cambiarne la funzione · in arancione le modifiche non ancora scritte";
            kvKeys.SlotMouse += (slot, b) =>
            {
                if (b != MouseButtons.Left) return;
                selSlot = slot;
                LoadEditorFromSlot();
                RefreshKeysView();
            };

            lblPending = Lbl(p, "", 16, 480, 1130, 20);
            lblPending.ForeColor = Color.FromArgb(200, 90, 0);

            lblSel = Lbl(p, "Nessun tasto selezionato.", 16, 502, 1130, 22);
            lblSel.Font = new Font("Segoe UI", 10f, FontStyle.Bold);

            int y = 534;
            Lbl(p, "Nuova funzione:", 16, y + 3, 100, 22);
            cmbType = Combo(p, 118, y, 170);
            cmbType.Items.AddRange(new object[]
            {
                "Tasto / combinazione", "Multimediale", "Pulsante mouse", "Macro", "Funzione tastiera", "Disattivato", "Valore grezzo (esperti)"
            });
            cmbType.SelectedIndex = 0;
            cmbType.SelectedIndexChanged += (s, e) => { if (!suppress) PopulateValues(); };

            lblValue = Lbl(p, "Valore:", 302, y + 3, 50, 22);
            cmbValue = Combo(p, 354, y, 260);
            cmbValue.MaxDropDownItems = 25;

            chkCtrl = Place(p, new CheckBox(), 626, y, 52, 24);
            chkCtrl.Text = "Ctrl";
            chkShift = Place(p, new CheckBox(), 680, y, 60, 24);
            chkShift.Text = "Shift";
            chkAlt = Place(p, new CheckBox(), 742, y, 48, 24);
            chkAlt.Text = "Alt";
            chkWin = Place(p, new CheckBox(), 792, y, 52, 24);
            chkWin.Text = "Win";
            chkFn = Place(p, new CheckBox(), 980, y, 180, 24);
            chkFn.Text = "Fn sempre premuto";
            new ToolTip().SetToolTip(chkFn, "Il tasto fa direttamente la funzione che ha premuto insieme a Fn (presa dal livello Fn)");
            chkFn.CheckedChanged += (s, e) => { if (!suppress) UpdateFnState(); };

            lblMode = Lbl(p, "Modo:", 626, y + 3, 44, 22);
            cmbMacroMode = Combo(p, 672, y, 200);
            cmbMacroMode.Items.Add(new Item("1 - esegui N volte", 1));
            cmbMacroMode.Items.Add(new Item("2 - ripeti finché premuto", 2));
            cmbMacroMode.Items.Add(new Item("4 - attiva/disattiva ripetizione", 4));
            cmbMacroMode.SelectedIndex = 0;
            lblParam = Lbl(p, "N:", 880, y + 3, 22, 22);
            numParam = Place(p, new NumericUpDown(), 904, y, 60, 24);
            numParam.Minimum = 0;
            numParam.Maximum = 255;
            numParam.Value = 1;

            txtHex = Place(p, new TextBox(), 354, y, 160, 24);
            txtHex.Font = new Font("Consolas", 10f);

            Btn(p, "Assegna al tasto", 16, y + 40, 150, (s, e) => DoAssign());
            Btn(p, "Ripristina tasto originale", 176, y + 40, 190, (s, e) => DoRestoreKey());
            Lbl(p, "Le modifiche diventano effettive solo con \"Scrivi sulla tastiera\" (serve il cavo USB). Ogni scrittura viene verificata " +
                   "rileggendo la tastiera; se qualcosa non torna, la configurazione precedente viene ripristinata. " +
                   "I modi delle macro sono stati ricostruiti dalla community e non sono confermati ufficialmente.",
                380, y + 38, 766, 60).ForeColor = Color.DimGray;

            PopulateValues();
            UpdateFnState();
        }

        private int CurLayer { get { return Math.Max(0, cmbLayer.SelectedIndex); } }

        private byte[] Record(byte[] m, int slot)
        {
            if (m == null || slot < 0 || slot * 4 + 3 >= m.Length) return null;
            return new byte[] { m[slot * 4], m[slot * 4 + 1], m[slot * 4 + 2], m[slot * 4 + 3] };
        }

        private static bool SameRecord(byte[] a, byte[] b)
        {
            if (a == null || b == null) return a == b;
            for (int i = 0; i < 4; i++) if (a[i] != b[i]) return false;
            return true;
        }

        private static string RecordText(byte[] r)
        {
            return r == null ? "?" : KeyDb.Describe(r[0], r[1], r[2], r[3]);
        }

        private void RefreshKeysView()
        {
            int l = CurLayer;
            kvKeys.Fill.Clear();
            kvKeys.SubLabels.Clear();
            kvKeys.Marked.Clear();
            kvKeys.Selected = selSlot;
            byte[] pm = pending[l], dm = matrix[l];
            byte[] om = original != null ? original[l] : null;
            int changes = 0;
            if (pm != null)
            {
                foreach (var k in KeyDb.Keys)
                {
                    byte[] pr = Record(pm, k.Slot);
                    byte[] dr = Record(dm, k.Slot);
                    byte[] or = Record(om, k.Slot);
                    bool notWritten = !SameRecord(pr, dr);
                    if (notWritten)
                    {
                        kvKeys.Marked.Add(k.Slot);
                        changes++;
                    }
                    bool customized = or != null ? !SameRecord(pr, or) : (l == 0 && notWritten);
                    if (customized || notWritten || l > 0)
                    {
                        string sub = KeyDb.ShortDescribe(pr[0], pr[1], pr[2], pr[3]);
                        if (l > 0 && pr[0] == 0 && pr[1] == 0 && pr[2] == 0 && pr[3] == 0 && !notWritten) sub = "";
                        if (sub.Length > 0) kvKeys.SubLabels[k.Slot] = sub;
                    }
                    if (customized) kvKeys.Fill[k.Slot] = Color.FromArgb(255, 236, 200);
                }
            }
            if (pm == null)
                lblPending.Text = kb == null ? "Connetti la tastiera per leggere i tasti." :
                    (kb.IsWired ? "Livello non letto." : "In 2.4 GHz è leggibile solo il livello base.");
            else
                lblPending.Text = changes == 0 ? "" : (changes + " tast" + (changes == 1 ? "o modificato" : "i modificati") + " da scrivere sulla tastiera.");

            if (selSlot >= 0)
            {
                byte[] pr = Record(pm, selSlot), dr = Record(dm, selSlot), or = Record(om, selSlot);
                string t = KeyDb.SlotName(selSlot) + ":  " + RecordText(pr);
                if (!SameRecord(pr, dr)) t += "   (sulla tastiera: " + RecordText(dr) + ")";
                if (or != null && !SameRecord(pr, or)) t += "   · originale: " + RecordText(or);
                lblSel.Text = t;
            }
            else
            {
                lblSel.Text = "Nessun tasto selezionato.";
            }
            kvKeys.Invalidate();
        }

        private void PopulateValues()
        {
            int t = cmbType.SelectedIndex;
            cmbValue.Items.Clear();
            bool showValue = t >= 0 && t <= 4;
            cmbValue.Visible = showValue;
            lblValue.Visible = showValue || t == 6;
            txtHex.Visible = t == 6;
            bool mods = t == 0;
            chkCtrl.Visible = chkShift.Visible = chkAlt.Visible = chkWin.Visible = mods;
            bool macro = t == 3;
            lblMode.Visible = cmbMacroMode.Visible = lblParam.Visible = numParam.Visible = macro;

            switch (t)
            {
                case 0:
                    foreach (var i in KeyDb.HidUsages) cmbValue.Items.Add(i);
                    break;
                case 1:
                    foreach (var i in KeyDb.Consumer) cmbValue.Items.Add(i);
                    break;
                case 2:
                    cmbValue.Items.Add(new Item("Clic sinistro", 1));
                    cmbValue.Items.Add(new Item("Clic destro", 2));
                    cmbValue.Items.Add(new Item("Clic centrale", 4));
                    break;
                case 3:
                    for (int i = 0; i < macros.Count; i++)
                        cmbValue.Items.Add(new Item((i + 1) + " - " + (macros[i].Name.Length > 0 ? macros[i].Name : "(senza nome)"), i));
                    if (macros.Count == 0) cmbValue.Items.Add(new Item("(nessuna macro: creale nella scheda Macro)", -1));
                    break;
                case 4:
                    foreach (var i in KeyDb.Builtin) cmbValue.Items.Add(i);
                    break;
            }
            if (cmbValue.Items.Count > 0) cmbValue.SelectedIndex = 0;
        }

        private void SelectValue(int value)
        {
            for (int i = 0; i < cmbValue.Items.Count; i++)
            {
                var it = cmbValue.Items[i] as Item;
                if (it != null && it.Value == value)
                {
                    cmbValue.SelectedIndex = i;
                    return;
                }
            }
        }

        /// <summary>Funzione del tasto selezionato sul livello Fn (livello 2), oppure null.</summary>
        private byte[] FnLayerRecord()
        {
            byte[] r = Record(pending[1], selSlot);
            if (r == null) return null;
            if (r[0] == 0 && r[1] == 0 && r[2] == 0 && r[3] == 0) return null;
            if (r[0] == 0x0D) return null;
            return r;
        }

        private void UpdateFnState()
        {
            bool available = CurLayer == 0 && selSlot != KeyDb.FnSlot;
            chkFn.Visible = available;
            bool on = available && chkFn.Checked;
            cmbType.Enabled = cmbValue.Enabled = txtHex.Enabled = !on;
            chkCtrl.Enabled = chkShift.Enabled = chkAlt.Enabled = chkWin.Enabled = !on;
            cmbMacroMode.Enabled = numParam.Enabled = !on;
            if (on && selSlot >= 0)
            {
                byte[] f = FnLayerRecord();
                chkFn.ForeColor = f == null ? Color.Firebrick : Color.FromArgb(0, 100, 0);
                chkFn.Text = f == null ? "Fn: nessuna funzione" : "Fn → " + KeyDb.ShortDescribe(f[0], f[1], f[2], f[3]);
            }
            else
            {
                chkFn.ForeColor = SystemColors.ControlText;
                chkFn.Text = "Fn sempre premuto";
            }
        }

        private void LoadEditorFromSlot()
        {
            byte[] r = Record(pending[CurLayer], selSlot);
            if (r == null) return;
            suppress = true;
            try
            {
                int type;
                switch (r[0])
                {
                    case 0: type = (r[1] == 0 && r[3] == 0) ? 5 : 0; break;
                    case 2: type = 1; break;
                    case 3: type = 3; break;
                    case 5: type = 2; break;
                    case 7: type = r[3] == 0x04 ? 6 : 4; break;
                    default: type = 6; break;
                }
                cmbType.SelectedIndex = type;
            }
            finally
            {
                suppress = false;
            }
            PopulateValues();
            txtHex.Text = string.Format("{0:X2} {1:X2} {2:X2} {3:X2}", r[0], r[1], r[2], r[3]);
            switch (cmbType.SelectedIndex)
            {
                case 0:
                    SelectValue(r[3]);
                    chkCtrl.Checked = (r[1] & 0x11) != 0;
                    chkShift.Checked = (r[1] & 0x22) != 0;
                    chkAlt.Checked = (r[1] & 0x44) != 0;
                    chkWin.Checked = (r[1] & 0x08) != 0;
                    break;
                case 1:
                    SelectValue((r[2] << 8) | r[3]);
                    break;
                case 2:
                    SelectValue(r[1]);
                    break;
                case 3:
                    SelectValue(r[3]);
                    for (int i = 0; i < cmbMacroMode.Items.Count; i++)
                        if (((Item)cmbMacroMode.Items[i]).Value == r[1]) cmbMacroMode.SelectedIndex = i;
                    numParam.Value = r[2];
                    break;
                case 4:
                    SelectValue(r[3]);
                    break;
            }
            byte[] fnRec = CurLayer == 0 ? FnLayerRecord() : null;
            suppress = true;
            try { chkFn.Checked = fnRec != null && SameRecord(r, fnRec); }
            finally { suppress = false; }
            UpdateFnState();
        }

        private byte[] BuildRecord()
        {
            if (chkFn.Visible && chkFn.Checked)
            {
                if (pending[1] == null) throw new AulaException("Il livello Fn non \u00e8 stato letto dalla tastiera (serve il cavo USB).");
                byte[] f = FnLayerRecord();
                if (f == null) throw new AulaException("Sul livello Fn questo tasto non ha una funzione da copiare.");
                if (f[0] == 7 && f[3] == 0x04) throw new AulaException("Il ripristino di fabbrica non \u00e8 assegnabile da questa app.");
                return (byte[])f.Clone();
            }
            int t = cmbType.SelectedIndex;
            var it = cmbValue.SelectedItem as Item;
            switch (t)
            {
                case 0:
                    {
                        if (it == null) throw new AulaException("Scegli il tasto da assegnare.");
                        int mods = (chkCtrl.Checked ? 0x01 : 0) | (chkShift.Checked ? 0x02 : 0) | (chkAlt.Checked ? 0x04 : 0) | (chkWin.Checked ? 0x08 : 0);
                        return new byte[] { 0, (byte)mods, 0, (byte)it.Value };
                    }
                case 1:
                    if (it == null) throw new AulaException("Scegli la funzione multimediale.");
                    return new byte[] { 2, 0, (byte)(it.Value >> 8), (byte)(it.Value & 0xFF) };
                case 2:
                    if (it == null) throw new AulaException("Scegli il pulsante del mouse.");
                    return new byte[] { 5, (byte)it.Value, 0, 0 };
                case 3:
                    {
                        if (it == null || it.Value < 0) throw new AulaException("Crea prima una macro nella scheda Macro e scrivila sulla tastiera.");
                        var mode = cmbMacroMode.SelectedItem as Item;
                        return new byte[] { 3, (byte)(mode == null ? 1 : mode.Value), (byte)numParam.Value, (byte)it.Value };
                    }
                case 4:
                    if (it == null) throw new AulaException("Scegli la funzione.");
                    return new byte[] { 7, 0, 0, (byte)it.Value };
                case 5:
                    return new byte[] { 0, 0, 0, 0 };
                case 6:
                    {
                        string h = txtHex.Text.Replace(" ", "").Replace("-", "");
                        if (h.Length != 8) throw new AulaException("Scrivi 4 byte esadecimali, per esempio: 00 00 00 04");
                        var r = new byte[4];
                        for (int i = 0; i < 4; i++) r[i] = Convert.ToByte(h.Substring(i * 2, 2), 16);
                        if (r[0] == 7 && r[3] == 0x04) throw new AulaException("Il ripristino di fabbrica non è assegnabile da questa app.");
                        return r;
                    }
            }
            throw new AulaException("Scegli il tipo di funzione.");
        }

        private void DoAssign()
        {
            int l = CurLayer;
            if (selSlot < 0)
            {
                Info(this, "Clicca prima un tasto sulla tastiera disegnata.");
                return;
            }
            if (pending[l] == null)
            {
                Info(this, "Questo livello non è stato letto dalla tastiera.");
                return;
            }
            byte[] r;
            try
            {
                r = BuildRecord();
            }
            catch (Exception ex)
            {
                Info(this, ex.Message);
                return;
            }
            if (selSlot == KeyDb.FnSlot && l == 0 &&
                !Confirm(this, "Stai cambiando il tasto Fn del livello base.\nSenza Fn non potrai usare le combinazioni Fn della tastiera " +
                               "(Bluetooth, luci, ecc.) finché non lo ripristini da qui.\n\nContinuare?"))
                return;
            if (selSlot == KeyDb.KnobSlot && l == 0 &&
                !Confirm(this, "Stai cambiando la pressione della manopola (di serie: muto / tasto modalità). Continuare?"))
                return;
            Array.Copy(r, 0, pending[l], selSlot * 4, 4);
            RefreshKeysView();
        }

        private void DoRestoreKey()
        {
            int l = CurLayer;
            if (selSlot < 0 || pending[l] == null) return;
            byte[] src = original != null && original[l] != null ? original[l] : matrix[l];
            if (src == null) return;
            Array.Copy(src, selSlot * 4, pending[l], selSlot * 4, 4);
            LoadEditorFromSlot();
            RefreshKeysView();
        }

        private async void DoWriteMatrix()
        {
            if (!NeedWired("modificare i tasti")) return;
            int l = CurLayer;
            if (pending[l] == null) return;
            if (AulaKeyboard.Same(pending[l], matrix[l], AulaKeyboard.MatrixLen))
            {
                SetMsg("Nessuna modifica da scrivere su questo livello");
                return;
            }
            var data = (byte[])pending[l].Clone();
            byte[] back = null;
            if (await RunOp("Scrittura dei tasti (livello " + (l + 1) + ")", k => { back = k.WriteMatrix(l, data); }))
            {
                matrix[l] = back;
                pending[l] = (byte[])back.Clone();
                Log("Tasti del livello " + (l + 1) + " scritti e verificati.");
            }
            RefreshKeysView();
        }

        // =================================================================== scheda Macro

        private void BuildMacroTab()
        {
            var p = tabMacro;
            Lbl(p, "Macro salvate nella tastiera:", 16, 14, 250, 20);
            lstMacros = Place(p, new ListBox(), 16, 36, 260, 470);
            lstMacros.IntegralHeight = false;
            lstMacros.SelectedIndexChanged += (s, e) => { if (!suppress) LoadMacroEditor(); };
            Btn(p, "Nuova", 16, 512, 80, (s, e) => NewMacro());
            Btn(p, "Elimina", 102, 512, 80, (s, e) => DeleteMacro());
            Btn(p, "Duplica", 188, 512, 88, (s, e) => DuplicateMacro());

            Lbl(p, "Nome:", 296, 17, 45, 22);
            txtMacroName = Place(p, new TextBox(), 342, 14, 300, 24);
            txtMacroName.MaxLength = MacroCodec.NameMax;
            txtMacroName.TextChanged += (s, e) =>
            {
                if (suppress) return;
                var m = CurMacro();
                if (m == null) return;
                m.Name = txtMacroName.Text;
                int idx = lstMacros.SelectedIndex;
                suppress = true;
                try { lstMacros.Items[idx] = MacroLabel(idx); }
                finally { suppress = false; }
                UpdateBankLabel();
            };

            lvSteps = Place(p, new ListView(), 296, 48, 560, 380);
            lvSteps.View = View.Details;
            lvSteps.FullRowSelect = true;
            lvSteps.HideSelection = false;
            lvSteps.Columns.Add("#", 44);
            lvSteps.Columns.Add("Azione", 100);
            lvSteps.Columns.Add("Tasto", 240);
            lvSteps.Columns.Add("Attesa dopo (ms)", 140);
            lvSteps.SelectedIndexChanged += (s, e) =>
            {
                var m = CurMacro();
                if (m == null || lvSteps.SelectedIndices.Count == 0) return;
                int i = lvSteps.SelectedIndices[0];
                if (i < m.Steps.Count) numStepDelay.Value = Math.Min(numStepDelay.Maximum, m.Steps[i].Delay);
            };

            padRec = Place(p, new CapturePad(), 296, 436, 560, 64);
            padRec.IdleText = "Premi \"Registra\", poi i tasti da registrare (verranno registrati qui, non inviati ad altre finestre)";
            padRec.RawKey += OnRecordKey;

            btnRecord = Btn(p, "● Registra", 296, 510, 130, (s, e) => ToggleRecording());
            chkRealDelay = Place(p, new CheckBox(), 436, 513, 200, 24);
            chkRealDelay.Text = "Registra i tempi reali";
            chkRealDelay.Checked = true;
            Lbl(p, "altrimenti attesa fissa (ms):", 640, 516, 160, 20);
            numFixedDelay = Place(p, new NumericUpDown(), 800, 513, 56, 24);
            numFixedDelay.Minimum = 0;
            numFixedDelay.Maximum = 10000;
            numFixedDelay.Value = 20;

            int x = 876;
            Lbl(p, "Passo selezionato:", x, 52, 200, 20);
            Lbl(p, "Attesa dopo (ms):", x, 78, 110, 22);
            numStepDelay = Place(p, new NumericUpDown(), x + 112, 76, 90, 24);
            numStepDelay.Minimum = 0;
            numStepDelay.Maximum = 0xFFFFF;
            Btn(p, "Imposta attesa", x, 108, 130, (s, e) => SetStepDelay(false));
            Btn(p, "Su tutti i passi", x + 136, 108, 130, (s, e) => SetStepDelay(true));
            Btn(p, "Elimina passo", x, 146, 130, (s, e) => DeleteStep());
            Btn(p, "Svuota macro", x + 136, 146, 130, (s, e) =>
            {
                var m = CurMacro();
                if (m != null && Confirm(this, "Eliminare tutti i passi della macro?"))
                {
                    m.Steps.Clear();
                    RefreshSteps();
                }
            });

            Btn(p, "Rileggi dalla tastiera", x, 214, 266, async (s, e) => { if (kb != null) await LoadAll(); });
            Btn(p, "Scrivi macro sulla tastiera", x, 252, 266, (s, e) => DoWriteMacros());
            lblBank = Lbl(p, "", x, 292, 270, 40);
            Lbl(p, "Per usare una macro: scrivila sulla tastiera, poi nella scheda \"Tasti\" scegli un tasto, tipo \"Macro\" e il numero della macro. " +
                   "Se elimini una macro, quelle successive cambiano numero: ricontrolla i tasti assegnati.",
                x, 340, 270, 130).ForeColor = Color.DimGray;
        }

        private string MacroLabel(int i)
        {
            var m = macros[i];
            return (i + 1) + ". " + (m.Name.Length > 0 ? m.Name : "(senza nome)") + "  [" + m.Steps.Count + " passi]";
        }

        private Macro CurMacro()
        {
            int i = lstMacros.SelectedIndex;
            return i >= 0 && i < macros.Count ? macros[i] : null;
        }

        private void RefreshMacroList()
        {
            int sel = lstMacros.SelectedIndex;
            suppress = true;
            try
            {
                lstMacros.Items.Clear();
                for (int i = 0; i < macros.Count; i++) lstMacros.Items.Add(MacroLabel(i));
                if (macros.Count > 0) lstMacros.SelectedIndex = Math.Max(0, Math.Min(sel, macros.Count - 1));
            }
            finally
            {
                suppress = false;
            }
            LoadMacroEditor();
            if (cmbType.SelectedIndex == 3) PopulateValues();
        }

        private void LoadMacroEditor()
        {
            var m = CurMacro();
            suppress = true;
            try { txtMacroName.Text = m == null ? "" : m.Name; }
            finally { suppress = false; }
            txtMacroName.Enabled = m != null;
            RefreshSteps();
        }

        private static string StepName(MacroStep s)
        {
            switch (s.Type)
            {
                case MacroStep.TypeKey:
                case MacroStep.TypeMod:
                    return KeyDb.ShortHidName(s.Code);
                case MacroStep.TypeMouseButton:
                    return "Mouse " + (s.Code == 1 ? "sinistro" : s.Code == 2 ? "destro" : s.Code == 4 ? "centrale" : ("0x" + s.Code.ToString("X2")));
                case MacroStep.TypeMouseX:
                    return "Mouse X " + (sbyte)s.Code;
                case MacroStep.TypeMouseY:
                    return "Mouse Y " + (sbyte)s.Code;
                case MacroStep.TypeWheel:
                    return "Rotella " + (sbyte)s.Code;
                default:
                    return "tipo " + s.Type + " valore 0x" + s.Code.ToString("X2");
            }
        }

        private void RefreshSteps()
        {
            var m = CurMacro();
            lvSteps.BeginUpdate();
            lvSteps.Items.Clear();
            if (m != null)
            {
                for (int i = 0; i < m.Steps.Count; i++)
                {
                    var s = m.Steps[i];
                    var it = new ListViewItem((i + 1).ToString());
                    bool axis = s.Type >= MacroStep.TypeMouseX;
                    it.SubItems.Add(axis ? "Movimento" : (s.Press ? "Premi" : "Rilascia"));
                    it.SubItems.Add(StepName(s));
                    it.SubItems.Add(s.Delay.ToString());
                    lvSteps.Items.Add(it);
                }
                if (m.Steps.Count > 0) lvSteps.EnsureVisible(m.Steps.Count - 1);
            }
            lvSteps.EndUpdate();
            UpdateBankLabel();
        }

        private void UpdateBankLabel()
        {
            if (!macrosLoaded)
            {
                lblBank.Text = "Macro non lette (servono il cavo USB e una lettura).";
                return;
            }
            try
            {
                int size = MacroCodec.Encode(macros).Length;
                lblBank.Text = "Spazio usato: " + size + " / " + AulaKeyboard.MacroLen + " byte";
                lblBank.ForeColor = Color.Black;
            }
            catch (Exception ex)
            {
                lblBank.Text = ex.Message;
                lblBank.ForeColor = Color.Firebrick;
            }
        }

        private void NewMacro()
        {
            if (!macrosLoaded && !Confirm(this, "Le macro della tastiera non sono state lette (serve il cavo USB).\n" +
                                                "Se scrivi le macro adesso, sostituirai quelle presenti. Continuare?"))
                return;
            macrosLoaded = true;
            var m = new Macro();
            m.Name = "Macro " + (macros.Count + 1);
            macros.Add(m);
            RefreshMacroList();
            lstMacros.SelectedIndex = macros.Count - 1;
        }

        private void DuplicateMacro()
        {
            var m = CurMacro();
            if (m == null) return;
            var c = new Macro();
            c.Name = (m.Name + " (copia)");
            if (c.Name.Length > MacroCodec.NameMax) c.Name = c.Name.Substring(0, MacroCodec.NameMax);
            foreach (var s in m.Steps)
            {
                var n = new MacroStep();
                n.Type = s.Type;
                n.Press = s.Press;
                n.Delay = s.Delay;
                n.Code = s.Code;
                c.Steps.Add(n);
            }
            macros.Add(c);
            RefreshMacroList();
            lstMacros.SelectedIndex = macros.Count - 1;
        }

        private void DeleteMacro()
        {
            int i = lstMacros.SelectedIndex;
            if (i < 0) return;
            if (!Confirm(this, "Eliminare la macro \"" + macros[i].Name + "\"?\nLe macro successive cambiano numero: ricontrolla i tasti a cui sono assegnate."))
                return;
            macros.RemoveAt(i);
            RefreshMacroList();
        }

        private void ToggleRecording()
        {
            if (recording)
            {
                recording = false;
                btnRecord.Text = "● Registra";
                padRec.ActiveText = "In ascolto: premi i tasti…";
                padRec.Invalidate();
                SetMsg("Registrazione terminata");
                return;
            }
            if (CurMacro() == null) NewMacro();
            if (CurMacro() == null) return;
            recording = true;
            recStarted = false;
            recWatch.Reset();
            recWatch.Start();
            btnRecord.Text = "■ Ferma";
            padRec.ActiveText = "REGISTRAZIONE: premi i tasti, poi clicca \"Ferma\"";
            padRec.Focus();
            padRec.Invalidate();
            SetMsg("Registrazione in corso…");
        }

        private void OnRecordKey(object sender, RawKeyEventArgs e)
        {
            if (!recording) return;
            var m = CurMacro();
            if (m == null) return;
            var d = KeyDb.Lookup(e.Scan, e.Ext, e.Vk);
            if (d == null || d.Hid < 0) return;
            long now = recWatch.ElapsedMilliseconds;
            int fixedDelay = (int)numFixedDelay.Value;
            if (recStarted && m.Steps.Count > 0)
            {
                var prev = m.Steps[m.Steps.Count - 1];
                prev.Delay = chkRealDelay.Checked ? (int)Math.Min(now - lastRecMs, 0xFFFFF) : fixedDelay;
            }
            var st = new MacroStep();
            st.Type = d.Hid >= 0xE0 && d.Hid <= 0xE7 ? MacroStep.TypeMod : MacroStep.TypeKey;
            st.Press = e.Down;
            st.Code = (byte)d.Hid;
            st.Delay = chkRealDelay.Checked ? 0 : fixedDelay;
            m.Steps.Add(st);
            lastRecMs = now;
            recStarted = true;
            RefreshSteps();
            int idx = lstMacros.SelectedIndex;
            suppress = true;
            try { lstMacros.Items[idx] = MacroLabel(idx); }
            finally { suppress = false; }
        }

        private void SetStepDelay(bool all)
        {
            var m = CurMacro();
            if (m == null) return;
            int d = (int)numStepDelay.Value;
            if (all)
            {
                foreach (var s in m.Steps) s.Delay = d;
            }
            else
            {
                if (lvSteps.SelectedIndices.Count == 0) return;
                foreach (int i in lvSteps.SelectedIndices) m.Steps[i].Delay = d;
            }
            RefreshSteps();
        }

        private void DeleteStep()
        {
            var m = CurMacro();
            if (m == null || lvSteps.SelectedIndices.Count == 0) return;
            var idx = new List<int>();
            foreach (int i in lvSteps.SelectedIndices) idx.Add(i);
            idx.Sort();
            for (int j = idx.Count - 1; j >= 0; j--) m.Steps.RemoveAt(idx[j]);
            RefreshSteps();
        }

        private async void DoWriteMacros()
        {
            if (!NeedWired("scrivere le macro")) return;
            if (recording) ToggleRecording();
            byte[] bank;
            try
            {
                bank = MacroCodec.Encode(macros);
            }
            catch (Exception ex)
            {
                Info(this, ex.Message);
                return;
            }
            foreach (var m in macros)
            {
                int downs = 0;
                foreach (var s in m.Steps)
                    if (s.Type <= MacroStep.TypeMouseButton) downs += s.Press ? 1 : -1;
                if (downs > 0 && !Confirm(this, "Nella macro \"" + m.Name + "\" alcuni tasti vengono premuti ma non rilasciati.\n" +
                                                "Potrebbero restare \"bloccati\" quando la esegui. Scrivere comunque?"))
                    return;
            }
            if (await RunOp("Scrittura delle macro", k => k.WriteMacros(bank)))
            {
                Log("Macro scritte e verificate (" + macros.Count + " macro, " + bank.Length + " byte).");
                if (cmbType.SelectedIndex == 3) PopulateValues();
            }
        }

        // =================================================================== scheda Test

        private void BuildTestTab()
        {
            var p = tabTest;
            kvTest = Place(p, new KeyboardView(), 16, 12, 1130, 430);
            Stretch(kvTest, true, false);
            kvTest.CaptureKeys = true;
            kvTest.Hint = "Clicca qui sulla tastiera disegnata, poi premi i tasti: verde = premuto ora, verde chiaro = già provato";
            kvTest.RawKey += OnTestKey;

            lstTest = Place(p, new ListBox(), 16, 452, 600, 250);
            lstTest.IntegralHeight = false;
            lstTest.Font = new Font("Consolas", 9f);
            Stretch(lstTest, false, true);

            lblTestStats = Lbl(p, "", 632, 452, 514, 200);
            lblTestStats.Font = new Font("Segoe UI", 10f);
            Btn(p, "Azzera il test", 632, 664, 140, (s, e) => ResetTest());
            Lbl(p, "Fn non invia nulla al PC, quindi non compare. Il tasto Win può aprire il menu Start.", 784, 664, 362, 40).ForeColor = Color.DimGray;
            UpdateTestStats();
        }

        private void OnTestKey(object sender, RawKeyEventArgs e)
        {
            long now = testWatch.ElapsedMilliseconds;
            var d = KeyDb.Lookup(e.Scan, e.Ext, e.Vk);
            if (d == null)
            {
                if (e.Down) AddTestLine(string.Format("Tasto sconosciuto  vk=0x{0:X2} scan=0x{1:X2}{2}", e.Vk, e.Scan, e.Ext ? " ext" : ""));
                return;
            }
            if (d.Special != 0)
            {
                if (!e.Down) return;
                if (d.Special == 1) knobUp++;
                else if (d.Special == 2) knobDown++;
                else knobMute++;
                AddTestLine("Manopola: " + d.Name);
                kvTest.Pressed.Add(KeyDb.KnobSlot);
                knobFlashUntil = now + 150;
                kvTest.Invalidate();
                UpdateTestStats();
                return;
            }
            string name = d.Slot >= 0 ? KeyDb.SlotName(d.Slot) : (d.Name ?? KeyDb.ShortHidName(d.Hid));
            if (d.Slot < 0)
            {
                if (e.Down) AddTestLine(name + " (non presente sulla F99 Pro: arriva da un'altra tastiera?)");
                return;
            }
            if (e.Down)
            {
                long up;
                if (lastUp.TryGetValue(d.Slot, out up) && now - up < 35)
                {
                    chatter++;
                    AddTestLine("⚠ " + name + ": nuova pressione " + (now - up) + " ms dopo il rilascio (possibile doppio input)");
                }
                int c;
                pressCount.TryGetValue(d.Slot, out c);
                pressCount[d.Slot] = c + 1;
                kvTest.Pressed.Add(d.Slot);
                tested.Add(d.Slot);
                kvTest.Fill[d.Slot] = Color.FromArgb(190, 240, 200);
                AddTestLine("↓ " + name);
            }
            else
            {
                lastUp[d.Slot] = now;
                kvTest.Pressed.Remove(d.Slot);
                AddTestLine("↑ " + name);
            }
            kvTest.Invalidate();
            UpdateTestStats();
        }

        private void AddTestLine(string text)
        {
            lstTest.Items.Add(DateTime.Now.ToString("HH:mm:ss.fff") + "  " + text);
            while (lstTest.Items.Count > 400) lstTest.Items.RemoveAt(0);
            lstTest.TopIndex = Math.Max(0, lstTest.Items.Count - 1);
        }

        private void UpdateTestStats()
        {
            int total = 0;
            foreach (var k in KeyDb.Keys)
                if (k.Slot != KeyDb.FnSlot && k.Slot != KeyDb.KnobSlot) total++;
            int done = 0;
            foreach (int s in tested)
                if (s != KeyDb.FnSlot && s != KeyDb.KnobSlot) done++;
            var sb = new StringBuilder();
            sb.AppendLine("Tasti provati: " + done + " / " + total);
            sb.AppendLine();
            sb.AppendLine("Manopola:  volume + " + knobUp + "   ·   volume - " + knobDown + "   ·   pressioni " + knobMute);
            if (knobFw >= 0) sb.AppendLine("Contatore scatti nel firmware: " + knobFw);
            sb.AppendLine();
            sb.AppendLine(chatter == 0 ? "Nessun doppio input rilevato." : ("Possibili doppi input: " + chatter + " (vedi elenco a sinistra)"));
            if (done < total && done > 0)
            {
                var missing = new List<string>();
                foreach (var k in KeyDb.Keys)
                {
                    if (k.Slot == KeyDb.FnSlot || k.Slot == KeyDb.KnobSlot || tested.Contains(k.Slot)) continue;
                    missing.Add(k.Label);
                    if (missing.Count >= 25) break;
                }
                sb.AppendLine();
                sb.AppendLine("Da provare: " + string.Join(" ", missing.ToArray()) + (total - done > 25 ? " …" : ""));
            }
            lblTestStats.Text = sb.ToString();
        }

        private void ResetTest()
        {
            tested.Clear();
            lastUp.Clear();
            pressCount.Clear();
            chatter = knobUp = knobDown = knobMute = 0;
            kvTest.Fill.Clear();
            kvTest.Pressed.Clear();
            lstTest.Items.Clear();
            kvTest.Invalidate();
            UpdateTestStats();
            kvTest.Focus();
        }

        // =================================================================== scheda Profili

        private void BuildProfilesTab()
        {
            var p = tabProfiles;
            Lbl(p, "Un profilo contiene tutto: effetti luce, colori per tasto, i 4 livelli dei tasti e le macro. " +
                   "Esportare e importare richiede il cavo USB.", 16, 16, 1100, 22);
            Btn(p, "Esporta profilo…", 16, 48, 200, (s, e) => DoExport());
            Btn(p, "Importa profilo…", 226, 48, 200, (s, e) => DoImport(null));
            Btn(p, "Ripristina configurazione originale", 16, 104, 300, (s, e) =>
            {
                if (!File.Exists(Store.OriginalProfile))
                {
                    Info(this, "La copia originale viene creata automaticamente alla prima connessione via cavo USB, e non è ancora presente.");
                    return;
                }
                DoImport(Store.OriginalProfile);
            });
            Lbl(p, "Riporta la tastiera com'era la prima volta che l'hai collegata a questa app.", 326, 110, 700, 22);
            Btn(p, "Apri cartella backup", 16, 152, 200, (s, e) =>
            {
                try { Process.Start("explorer.exe", "\"" + Store.Root + "\""); }
                catch (Exception ex) { Info(this, ex.Message); }
            });
            Lbl(p, Store.Root, 226, 158, 900, 22).ForeColor = Color.DimGray;

            Lbl(p,
                "Note sulla sicurezza\n" +
                "• Questa app non tocca mai il firmware: legge e scrive solo la configurazione (le stesse aree che usa il driver ufficiale).\n" +
                "• Prima di ogni scrittura salva un backup nella cartella qui sopra; dopo ogni scrittura rilegge la tastiera e, se i dati non " +
                "coincidono, ripristina la versione precedente.\n" +
                "• Il protocollo non è documentato da AULA: è stato ricostruito dalla community (progetto open source aula-f99-pro-hub, " +
                "licenza MIT). Alcune funzioni, come i modi delle macro e il livello \"Tap\", sono segnate come sperimentali.\n" +
                "• Se qualcosa va storto, puoi sempre usare \"Ripristina configurazione originale\" oppure il ripristino di fabbrica " +
                "della tastiera (vedi il manuale: di solito tenendo premuto Fn + Esc).",
                16, 210, 1120, 200);
        }

        private static Profile ReadProfile(AulaKeyboard k)
        {
            var p = new Profile();
            p.Config = k.ReadConfig();
            for (int l = 0; l < 4; l++) p.Matrix[l] = k.ReadMatrix(l);
            p.Rgb = k.ReadRgb();
            p.Macros = k.ReadMacros();
            return p;
        }

        private async void DoExport()
        {
            if (!NeedWired("esportare un profilo completo")) return;
            string file;
            using (var dlg = new SaveFileDialog())
            {
                dlg.Filter = "Profilo F99 Pro (*.f99)|*.f99";
                dlg.FileName = "profilo_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".f99";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                file = dlg.FileName;
            }
            Profile prof = null;
            if (await RunOp("Lettura per l'esportazione", k => { prof = ReadProfile(k); }))
            {
                try
                {
                    prof.Save(file);
                    Log("Profilo esportato: " + file);
                    SetMsg("Profilo esportato");
                }
                catch (Exception ex)
                {
                    Info(this, "Salvataggio non riuscito: " + ex.Message);
                }
            }
        }

        private async void DoImport(string file)
        {
            if (!NeedWired("importare un profilo")) return;
            if (file == null)
            {
                using (var dlg = new OpenFileDialog())
                {
                    dlg.Filter = "Profilo F99 Pro (*.f99)|*.f99|Tutti i file|*.*";
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
                    file = dlg.FileName;
                }
            }
            Profile prof;
            try
            {
                prof = Profile.Load(file);
            }
            catch (Exception ex)
            {
                Info(this, "Profilo non valido: " + ex.Message);
                return;
            }
            if (!Confirm(this, "Scrivere sulla tastiera il profilo \"" + Path.GetFileName(file) + "\"?\n" +
                               "Sostituirà luci, tasti e macro attuali (viene salvato un backup prima)."))
                return;
            bool ok = await RunOp("Importazione del profilo", k =>
            {
                Store.SaveBackup("profilo_prima_import", Encoding.ASCII.GetBytes(file));
                if (prof.Macros != null) k.WriteMacros(prof.Macros);
                for (int l = 0; l < 4; l++)
                    if (prof.Matrix[l] != null) k.WriteMatrix(l, prof.Matrix[l]);
                if (prof.Rgb != null) k.WriteRgb(prof.Rgb);
                if (prof.Config != null)
                {
                    byte[] c = (byte[])prof.Config.Clone();
                    c[0x1A] = 0;
                    k.PatchConfig(p => Array.Copy(c, p, AulaKeyboard.ConfigLen));
                }
            });
            if (ok) Log("Profilo importato: " + file);
            await LoadAll();
        }
    }
}
