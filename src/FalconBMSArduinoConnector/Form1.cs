using F4SharedMem;
using F4SharedMem.Headers;
using FalconBMSArduinoConnector.Sim;
using FalconBMSArduinoConnector.Sim.DcsBios;
using FalconBMSArduinoConnector.VJoy;
using MetroFramework;
using MetroFramework.Components;
using MetroFramework.Controls;
using MetroFramework.Forms;
using Microsoft.VisualBasic;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Text;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using System.Xml.Serialization;

namespace FalconBMSArduinoConnector
{
    public partial class FalconBMSArduinoConnector : MetroForm
    {
        #region Variables
        ISimSource sim = new BmsSimSource();
        List<ArduinoConnector> arduinoConnections = new List<ArduinoConnector>();
        private Timer falconCheckTimer;
        private MetroStyleManager metroStyleManager;
        private PrivateFontCollection privateFonts = new PrivateFontCollection();
        private IntPtr fontMemory = IntPtr.Zero; // GDI+ needs this kept alive while the font is in use
        private Font DEDFont = null;
        private ToolStripMenuItem falconConnectionMenuStatus;
        public class ArduinoTabInfo
        {
            public string PortName { get; set; }
            public string TabName { get; set; }
            public int BaudRate { get; set; } = 115200;
            // 0 = off, so tab files written before vJoy support load with it off.
            public int VJoyDevice { get; set; }
        }
        public class UserSettings
        {
            public MetroThemeStyle Theme { get; set; }
            public MetroColorStyle Style { get; set; }
            // Bms is 0, so settings files written before DCS support keep deserialising to BMS.
            public SimBackend Backend { get; set; } = SimBackend.Bms;
            // Defaults to true, so settings files written before auto-update keep it on.
            public bool CheckForUpdates { get; set; } = true;
        }
        #endregion
       
        public FalconBMSArduinoConnector()
        {
            InitializeComponent();
            // Title comes from AssemblyVersion so it cannot drift from the release number
            Text = "Falcon BMS Arduino Connector v" + CurrentVersion;
            SetupNotifyIcon();
            metroStyleManager = new MetroStyleManager();
            metroStyleManager.Owner = this;
            metroStyleManager.Theme = MetroThemeStyle.Dark;
            metroStyleManager.Style = MetroColorStyle.Blue;
            this.StyleManager = metroStyleManager;
        }

        #region Form
        private void Form1_Load(object sender, EventArgs e)
        {

            var resourceNames = Assembly.GetExecutingAssembly().GetManifestResourceNames();
            foreach (var res in resourceNames)
            {
                Console.WriteLine("Embedded resource: " + res);
            }

            LoadSettings();     // sets this.Theme and the sim backend before anything reads them
            sim.Start();        // idempotent: SetBackend has already started a non-default backend
            LoadCustomFont();   // must precede BuildDataPanel: the DED/PFL labels take DEDFont at construction
            BuildDataPanel();
            ApplyThemeToControls(this.Controls);   // normalise the freshly generated tree, incl. MetroFramework's internal scrollbars
            CheckFalconStatus();
            LoadArduinoTabs();

            falconCheckTimer = new Timer();
            falconCheckTimer.Interval = 50;
            falconCheckTimer.Tick += (s, args) => CheckFalconStatus();
            falconCheckTimer.Tick += (s, args) => PromptForPendingUpdate();
            falconCheckTimer.Tick += (s, args) => UpdateVJoyStatus();
            falconCheckTimer.Start();

            CheckForUpdatesAtStartup();
        }
        //SYSTEM TRAY ICON
        private NotifyIcon notifyIcon;
        private void SetupNotifyIcon()
        {
            notifyIcon = new NotifyIcon();
            try
            {
                notifyIcon.Icon = new Icon(Path.Combine(Application.StartupPath, "Resources", "FBAC_ICON.ico"));
            }
            catch (Exception ex)
            {
                Debug.WriteLine("Tray icon not found, using app icon: " + ex.Message);
                notifyIcon.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            notifyIcon.Text = "FBAC";
            notifyIcon.Visible = true;

            // Optional context menu
            var contextMenu = new ContextMenuStrip();
            falconConnectionMenuStatus = new ToolStripMenuItem("FalconBMS: Not Running", null, ToggleArduinos);
            contextMenu.Items.Add(falconConnectionMenuStatus);
            contextMenu.Items.Add("Connect All Arduinos", null, (s, e) => this.ConnectAllArduinos());
            contextMenu.Items.Add("Disconnect All Arduinos", null, (s, e) => this.DisconnectAllArduinos());
            contextMenu.Items.Add("Exit", null, (s, e) => Application.Exit());

            notifyIcon.ContextMenuStrip = contextMenu;

            // Optional: Double-click restores the window
            notifyIcon.DoubleClick += (s, e) =>
            {
                this.Show();
                this.WindowState = FormWindowState.Normal;
            };
        }
        public void LoadCustomFont()
        {

            try
            {
                var fontStream = Assembly.GetExecutingAssembly()
                    .GetManifestResourceStream("FalconBMSArduinoConnector.Resources.falconded.ttf");

                if (fontStream != null)
                {
                    byte[] fontData = new byte[fontStream.Length];
                    fontStream.Read(fontData, 0, (int)fontStream.Length);
                    fontStream.Close();

                    fontMemory = System.Runtime.InteropServices.Marshal.AllocCoTaskMem(fontData.Length);
                    System.Runtime.InteropServices.Marshal.Copy(fontData, 0, fontMemory, fontData.Length);

                    // Freed in Form_Closing: freeing it now corrupts glyphs or crashes GDI+
                    privateFonts.AddMemoryFont(fontMemory, fontData.Length);

                    DEDFont = new Font(privateFonts.Families[0], 12f);
                }
                else
                {
                    Console.WriteLine("Failed to load font stream: resource not found.");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error loading custom font: {ex.Message}");
            }

            // Without a monospace fallback the DED inversion remapping renders as apparently
            // random lowercase letters in a proportional font, which reads as a data bug
            // rather than the font-load failure it actually is.
            if (DEDFont == null)
                DEDFont = new Font(FontFamily.GenericMonospace, 12f);
        }
        private void LoadSettingsPanel()
        {
            metroSettingsPanel.Controls.Clear(); // Clear old controls if needed

            // Label for Theme
            var themeLabel = new MetroFramework.Controls.MetroLabel()
            {
                Text = "Theme:",
                Location = new Point(20, 20)
            };
            metroSettingsPanel.Controls.Add(themeLabel);

            // ComboBox for Theme Selection
            var themeComboBox = new MetroFramework.Controls.MetroComboBox()
            {
                Location = new Point(150, 20),
                Width = 150,
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            themeComboBox.Items.AddRange(new string[] { "Light", "Dark" });
            themeComboBox.SelectedIndexChanged += ThemeComboBox_SelectedIndexChanged;
            metroSettingsPanel.Controls.Add(themeComboBox);

            // Label for Style
            var styleLabel = new MetroFramework.Controls.MetroLabel()
            {
                Text = "Style:",
                Location = new Point(20, 60)
            };
            metroSettingsPanel.Controls.Add(styleLabel);

            // ComboBox for Style Selection
            var styleComboBox = new MetroFramework.Controls.MetroComboBox()
            {
                Location = new Point(150, 60),
                Width = 150,
                DropDownStyle = ComboBoxStyle.DropDownList
            };

            // Add MetroColorStyle enum names
            foreach (var style in Enum.GetNames(typeof(MetroFramework.MetroColorStyle)))
                styleComboBox.Items.Add(style);

            styleComboBox.SelectedIndexChanged += StyleComboBox_SelectedIndexChanged;
            metroSettingsPanel.Controls.Add(styleComboBox);

            // Label for the simulator backend
            var simLabel = new MetroFramework.Controls.MetroLabel()
            {
                Text = "Simulator:",
                Location = new Point(20, 100)
            };
            metroSettingsPanel.Controls.Add(simLabel);

            var simComboBox = new MetroFramework.Controls.MetroComboBox()
            {
                Location = new Point(150, 100),
                Width = 150,
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            simComboBox.Items.AddRange(new object[] { "Falcon BMS", "DCS World (F-16C)" });
            simComboBox.SelectedIndex = BackendOf(sim) == SimBackend.Dcs ? 1 : 0;
            simComboBox.SelectedIndexChanged += SimComboBox_SelectedIndexChanged;
            metroSettingsPanel.Controls.Add(simComboBox);

            // DCS needs the DCS-BIOS Lua export installed; say so rather than leaving the user
            // staring at a dark panel wondering whether FBAC is broken.
            var simHint = new MetroFramework.Controls.MetroLabel()
            {
                Text = "DCS requires DCS-BIOS to be installed. F-16C only.",
                Location = new Point(150, 130),
                Width = 400
            };
            metroSettingsPanel.Controls.Add(simHint);

            AddUpdateSettings(180);

            // Optionally, preload current settings
            themeComboBox.SelectedItem = this.Theme.ToString();
            styleComboBox.SelectedItem = this.Style.ToString();
        }

        private void SimComboBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            var combo = sender as MetroFramework.Controls.MetroComboBox;
            SetBackend(combo.SelectedIndex == 1 ? SimBackend.Dcs : SimBackend.Bms);
            SaveSettings();
        }
        private void ShowPanel(MetroPanel panelToShow)
        {
            metroHomePanel.Visible = false;
            metroSettingsPanel.Visible = false;
            metroDataPanel.Visible = false;

            panelToShow.Visible = true;
        }

        private void AddArduinoConnectionTab(string selectedPort = null, string tabName = null, int baudRate = 115200, int vJoyDevice = 0)
        {
           // Console.WriteLine(selectedPort);
            var connector = new ArduinoConnector();
            arduinoConnections.Add(connector);

            var tabPage = new MetroTabPage
            {
                Text = string.IsNullOrEmpty(tabName) ? $"Arduino {arduinoConnections.Count}" : tabName,
                Tag = connector
            };


            var comboBox = new MetroComboBox() { Name = "portComboBox", Left = 5, Top = 15, Width = 121, Theme = this.Theme };
            var button = new MetroButton() { Name = "connectButton", Text = "Connect", Left = 150, Top = 20, Theme = this.Theme };
            var removeButton = new MetroButton() { Text = "Remove", Left = 5, Top = 150, Theme = this.Theme };
            var DTRcheckbox = new MetroCheckBox() { Name = "dtrCheckBox", Width = 220, Left = 150, Top = 55, Text = "Micro/ProMicro/Leonardo_Device", Theme = this.Theme };
            var renameButton = new MetroButton() { Text = "Rename", Left = 100, Top = 150, Theme = this.Theme };

            // Baud rate label and combobox
            var baudLabel = new MetroLabel() { Text = "Baud Rate:", Left = 5, Top = 55, Width = 70, Theme = this.Theme };
            var baudComboBox = new MetroComboBox() { Name = "baudComboBox", Left = 5, Top = 75, Width = 121, Theme = this.Theme, DropDownStyle = ComboBoxStyle.DropDownList };
            baudComboBox.Items.AddRange(new object[] { 9600, 19200, 38400, 57600, 115200, 230400, 250000, 500000, 1000000 });
            baudComboBox.SelectedItem = baudRate;

            // vJoy: where this board's buttons and axes go
            var vJoyLabel = new MetroLabel() { Text = "vJoy device for its buttons and axes:", Left = 150, Top = 80, Width = 260, Theme = this.Theme };
            var vJoyComboBox = new MetroComboBox() { Name = "vJoyComboBox", Left = 150, Top = 105, Width = 121, Theme = this.Theme, DropDownStyle = ComboBoxStyle.DropDownList };
            vJoyComboBox.Items.Add("Off");
            for (int i = 1; i <= VJoyManager.MaxDevices; i++)
                vJoyComboBox.Items.Add(i);
            vJoyComboBox.SelectedIndex = vJoyDevice >= 0 && vJoyDevice <= VJoyManager.MaxDevices ? vJoyDevice : 0;
            connector.VJoyDevice = vJoyComboBox.SelectedIndex;
            vJoyComboBox.SelectedIndexChanged += (s, e) =>
            {
                connector.VJoyDevice = vJoyComboBox.SelectedIndex;
                SaveArduinoTabs();
            };
            var vJoyStatus = new MetroLabel() { Name = "vJoyStatusLabel", Left = 5, Top = 190, Width = 700, Theme = this.Theme };

            FillPortList(comboBox, selectedPort);
            comboBox.DropDown += (s, e) => FillPortList(comboBox, comboBox.Text);

            button.Click += (s, args) =>
            {
                if (!connector.IsConnected)
                {
                    int selectedBaud = 115200;
                    if (baudComboBox.SelectedItem != null)
                    {
                        int.TryParse(baudComboBox.SelectedItem.ToString(), out selectedBaud);
                    }
                    if (connector.ConnectSerial(comboBox.Text, DTRcheckbox.Checked, selectedBaud))
                    {
                        button.Text = "Disconnect";
                        Console.WriteLine($"Connected to {comboBox.Text} at {selectedBaud} baud");
                    }
                    else
                    {
                        MessageBox.Show("Failed to connect: " + comboBox.Text);
                    }
                }
                else
                {
                    connector.Disconnect();
                    button.Text = "Connect";
                    Console.WriteLine($"Disconnected from {comboBox.Text}");
                }
            };

            removeButton.Click += (s, args) =>
            {
                if (connector.IsConnected)
                {
                    connector.Disconnect();
                    Console.WriteLine("Disconnected before removal.");
                }

                connector.VJoyDevice = 0;
                arduinoConnections.Remove(connector);
                metroTabControl1.TabPages.Remove(tabPage);
                SaveArduinoTabs();
            };

            connector.OnDataReceived += (s, msg) =>
            {
                // Raised from the serial thread; the form may already be closing
                if (msg == "Disconnected" && IsHandleCreated && !IsDisposed)
                {
                    BeginInvoke((Action)(() =>
                    {
                        button.Text = "Connect";
                        button.Enabled = true;
                    }));
                }
            };


            renameButton.Click += (s, e) =>
            {
                string input = Interaction.InputBox("Enter new tab name:", "Rename Tab", tabPage.Text);

                if (!string.IsNullOrEmpty(input))
                {
                    tabPage.Text = input;
                    SaveArduinoTabs(); // Save new name
                }
            };
            
            tabPage.Controls.Add(removeButton);
            tabPage.Controls.Add(DTRcheckbox);
            tabPage.Controls.Add(baudLabel);
            tabPage.Controls.Add(baudComboBox);
            tabPage.Controls.Add(button);
            tabPage.Controls.Add(comboBox);
            tabPage.Controls.Add(renameButton);
            tabPage.Controls.Add(vJoyLabel);
            tabPage.Controls.Add(vJoyComboBox);
            tabPage.Controls.Add(vJoyStatus);


            tabPage.Theme = this.Theme;
            metroTabControl1.TabPages.Add(tabPage);
        }


        /// <summary>
        /// Lists the ports present now and selects <paramref name="port"/>. A port that is currently
        /// missing (Arduino unplugged) stays listed and selected: falling back to another one would
        /// be saved on exit and lose the tab's assignment.
        /// </summary>
        private static void FillPortList(ComboBox comboBox, string port)
        {
            var ports = SerialPort.GetPortNames().Distinct().ToList();
            if (string.IsNullOrEmpty(port))
                port = ports.FirstOrDefault();
            else if (!ports.Contains(port))
                ports.Add(port);

            comboBox.BeginUpdate();
            comboBox.Items.Clear();
            comboBox.Items.AddRange(ports.ToArray());
            comboBox.SelectedItem = port;
            comboBox.EndUpdate();
        }

        private void Form_Closing(object sender, FormClosingEventArgs e)
        {
            foreach (var connector in arduinoConnections)
            {
                connector.Disconnect();
            }
            Console.WriteLine("All Arduino connections closed.");
            SaveArduinoTabs();
            SaveSettings(); // Save theme/style on exit

            falconCheckTimer?.Stop();
            sim?.Stop();   // closes the DCS-BIOS socket and joins its receive thread
            if (notifyIcon != null)
            {
                notifyIcon.Visible = false; // otherwise a ghost icon stays in the tray
                notifyIcon.Dispose();
            }
            DEDFont?.Dispose();
            privateFonts.Dispose();
            if (fontMemory != IntPtr.Zero)
            {
                System.Runtime.InteropServices.Marshal.FreeCoTaskMem(fontMemory);
                fontMemory = IntPtr.Zero;
            }
        }
        #endregion

        #region Arduino Connect/Disconnect
        private void ConnectAllArduinos()
        {
            foreach (TabPage tabPage in metroTabControl1.TabPages)
            {
                if (!(tabPage.Tag is ArduinoConnector connector) || connector.IsConnected)
                    continue;

                var portCombo = tabPage.Controls.OfType<MetroComboBox>().FirstOrDefault(c => c.Name == "portComboBox");
                var baudCombo = tabPage.Controls.OfType<MetroComboBox>().FirstOrDefault(c => c.Name == "baudComboBox");
                var button = tabPage.Controls.OfType<MetroButton>().FirstOrDefault(b => b.Name == "connectButton");
                var dtrCheckbox = tabPage.Controls.OfType<MetroCheckBox>().FirstOrDefault(c => c.Name == "dtrCheckBox");

                if (portCombo == null)
                    continue;

                string selectedPort = portCombo.Text;
                bool useDtr = dtrCheckbox != null && dtrCheckbox.Checked;
                int baudRate = 115200; // default
                if (baudCombo?.SelectedItem != null && !int.TryParse(baudCombo.SelectedItem.ToString(), out baudRate))
                {
                    baudRate = 115200; // fallback to default if parse fails
                }

                if (connector.ConnectSerial(selectedPort, useDtr, baudRate))
                {
                    if (button != null) button.Text = "Disconnect";
                    Console.WriteLine($"Auto-connected to {selectedPort} at {baudRate} baud");
                }
                else
                {
                    Console.WriteLine($"Failed to connect to {selectedPort}");
                }
            }
            metroConnect_All.Text = "Disconnect All Arduinos";
            connectButtonState = 1;

        }

        private void DisconnectAllArduinos()
        {
            foreach (TabPage tabPage in metroTabControl1.TabPages)
            {
                if (!(tabPage.Tag is ArduinoConnector connector))
                    continue;

                connector.Disconnect();
                var button = tabPage.Controls.OfType<MetroButton>().FirstOrDefault(b => b.Name == "connectButton");
                if (button != null) button.Text = "Connect";
            }
            metroConnect_All.Text = "Connect All Arduinos";
            connectButtonState = 0;
        }
        #endregion

        /// <summary>Shows the buttons as they are pressed, on the tab that is open.</summary>
        private void UpdateVJoyStatus()
        {
            if (!metroHomePanel.Visible || !(metroTabControl1.SelectedTab is TabPage page) || !(page.Tag is ArduinoConnector connector))
                return;
            var label = page.Controls.OfType<MetroLabel>().FirstOrDefault(c => c.Name == "vJoyStatusLabel");
            string text = VJoyManager.Shared.Describe(connector);
            if (label != null && label.Text != text) label.Text = text;
        }

        #region Falcon
        private void ToggleArduinos(object sender, EventArgs e)
        {
            // Status only; the sim is sampled by the timer, not here.
            falconConnectionMenuStatus.Text = sim.DisplayName + (sim.IsRunning ? ": Running" : ": Not Running");
        }

        private bool wasFalconRunning;

        private void CheckFalconStatus()
        {
            // One sample per tick, shared by the status labels, the Data panel and every serial
            // thread via SnapshotProvider.
            FlightData fd = sim.Poll();
            SnapshotProvider.Publish(fd);

            metroProcessLabel.Text = sim.ProcessName;
            metroVersionLabel.Text = sim.VersionString;
            metroStatusLabel.Text = sim.StateText;

            if (fd == null)
            {
                if (wasFalconRunning)
                {
                    // Exactly once on the running -> not-running transition, so stale readings
                    // do not linger on screen the way they used to.
                    wasFalconRunning = false;
                    ResetDisplays();
                }
                return;
            }

            wasFalconRunning = true;

            // Only the visible tab is worth updating; on Home/Settings the status labels above
            // are the whole of the live UI.
            if (!metroDataPanel.Visible) return;
            UpdateVisibleDataView(fd);
        }

        /// <summary>
        /// Swaps the active backend. The old source is torn down first so two listeners never
        /// contend for the same socket, and the snapshot is cleared so the panel cannot show the
        /// other sim's last frame.
        /// </summary>
        private void SetBackend(SimBackend backend)
        {
            if (sim != null && BackendOf(sim) == backend) return;

            sim?.Stop();
            SnapshotProvider.Publish(null);
            ResetDisplays();
            wasFalconRunning = false;

            sim = backend == SimBackend.Dcs ? (ISimSource)new DcsBiosSimSource() : new BmsSimSource();
            sim.Start();
        }

        private static SimBackend BackendOf(ISimSource source) =>
            source is DcsBiosSimSource ? SimBackend.Dcs : SimBackend.Bms;
        #endregion
        
        #region Theming
        //THEMING
        private void ApplyThemeToControls(Control.ControlCollection controls)
        {
            foreach (Control control in controls)
            {
                // Fast path for the 150+ generated lamps. The reflection fallback below still
                // runs for everything else, which is what makes new control types theme for free.
                var led = control as Controls.LedIndicator;
                if (led != null)
                {
                    led.Theme = this.Theme;
                    continue;
                }

                // Plain layout containers have no Theme property for the reflection pass below to
                // find, so they keep SystemColors.Control and show as a light slab over the themed
                // panel behind them. They are generated by DataPanelBuilder, which sets the same
                // colour at construction; this keeps them correct when the theme changes at runtime.
                if (control is TableLayoutPanel || control is FlowLayoutPanel)
                {
                    control.BackColor = MetroFramework.Drawing.MetroPaint.BackColor.Form(this.Theme);
                }

                var type = control.GetType();

                // Check if the control has Theme property
                var themeProp = type.GetProperty("Theme");
                if (themeProp != null && themeProp.CanWrite)
                {
                    themeProp.SetValue(control, this.Theme);
                }

                // Check if the control has Style property
                var styleProp = type.GetProperty("Style");
                if (styleProp != null && styleProp.CanWrite)
                {
                    styleProp.SetValue(control, this.Style);
                }

                // Recurse for child controls
                if (control.HasChildren)
                {
                    ApplyThemeToControls(control.Controls);
                }
            }
        }
        private void ThemeComboBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            var combo = sender as MetroFramework.Controls.MetroComboBox;
            var newTheme = combo.SelectedItem.ToString() == "Dark"
                ? MetroThemeStyle.Dark
                : MetroThemeStyle.Light;

            metroStyleManager.Theme = newTheme;
            this.Theme = newTheme;
            this.StyleManager = metroStyleManager;

            ApplyThemeToControls(this.Controls);
            this.Refresh();
        }
        private void StyleComboBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            var combo = sender as MetroFramework.Controls.MetroComboBox;
            var newStyle = (MetroColorStyle)Enum.Parse(typeof(MetroColorStyle), combo.SelectedItem.ToString());

            metroStyleManager.Style = newStyle;
            this.Style = newStyle;
            this.StyleManager = metroStyleManager;

            ApplyThemeToControls(this.Controls);
            this.Refresh();
        }


        #endregion

        #region Click Events
        private int connectButtonState = 0;
        private void metroConnect_All_Click(object sender, EventArgs e)
        {
            if (connectButtonState == 0)
            {
                ConnectAllArduinos();
            }
            else
            {
                DisconnectAllArduinos();
            }
        }
        // CLICK EVENTS 
        private void metroSettingsButton_Click(object sender, EventArgs e)
        {
            ShowPanel(metroSettingsPanel);
            LoadSettingsPanel();
        }
        private void metroHomeButton_Click(object sender, EventArgs e)
        {
            ShowPanel(metroHomePanel);
        }
        private void metroDataButton_Click(object sender, EventArgs e)
        {
            ShowPanel(metroDataPanel);
            RefreshVisibleDataView();   // do not leave the tab blank until the next tick
        }
        private void addArduinoButton_Click(object sender, EventArgs e)
        {
            AddArduinoConnectionTab();
            SaveArduinoTabs();
        }

        #endregion


        #region Save/Load 
        // Get path to Saved Games
        private static readonly string SavedGamesFolder =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "My Games", "FBAC");

        // File paths inside Saved Games
        private readonly string SettingsFilePath = Path.Combine(SavedGamesFolder, "user_settings.xml");
        private readonly string SaveFilePath = Path.Combine(SavedGamesFolder, "arduino_tabs.xml");

        // Ensure folder exists before saving
        private void EnsureSaveFolder()
        {
            if (!Directory.Exists(SavedGamesFolder))
            {
                Directory.CreateDirectory(SavedGamesFolder);
            }
        }
        private void SaveSettings()
        {
            try
            {
                EnsureSaveFolder();
                var settings = new UserSettings
                {
                    Theme = metroStyleManager.Theme,
                    Style = metroStyleManager.Style,
                    Backend = BackendOf(sim),
                    CheckForUpdates = checkForUpdates
                };

                var serializer = new XmlSerializer(typeof(UserSettings));
                using (var stream = File.Create(SettingsFilePath))
                {
                    serializer.Serialize(stream, settings);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to save settings: {ex.Message}");
            }
        }

        private void LoadSettings()
        {
            if (!File.Exists(SettingsFilePath))
                return;

            try
            {
                var serializer = new XmlSerializer(typeof(UserSettings));
                using (var stream = File.OpenRead(SettingsFilePath))
                {
                    var settings = (UserSettings)serializer.Deserialize(stream);
                    metroStyleManager.Theme = settings.Theme;
                    metroStyleManager.Style = settings.Style;
                    SetBackend(settings.Backend);
                    checkForUpdates = settings.CheckForUpdates;

                    this.Theme = metroStyleManager.Theme;
                    this.Style = metroStyleManager.Style;
                    this.StyleManager = metroStyleManager;
                    ApplyThemeToControls(this.Controls);
                    this.Refresh();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to load settings: {ex.Message}");
            }
        }

        private void SaveArduinoTabs()
        {
            var data = new List<ArduinoTabInfo>();

            foreach (MetroTabPage page in metroTabControl1.TabPages)
            {
                var portCombo = page.Controls.OfType<MetroComboBox>().FirstOrDefault(c => c.Name == "portComboBox");
                var baudCombo = page.Controls.OfType<MetroComboBox>().FirstOrDefault(c => c.Name == "baudComboBox");

                if (portCombo != null)
                {
                    int baudRate = 115200; // default
                    if (baudCombo != null && baudCombo.SelectedItem != null)
                    {
                        if (!int.TryParse(baudCombo.SelectedItem.ToString(), out baudRate))
                        {
                            baudRate = 115200; // fallback to default if parse fails
                        }
                    }

                    data.Add(new ArduinoTabInfo
                    {
                        PortName = portCombo.Text,
                        TabName = page.Text,
                        BaudRate = baudRate,
                        VJoyDevice = (page.Tag as ArduinoConnector)?.VJoyDevice ?? 0
                    });
                }
            }

            try
            {
                EnsureSaveFolder();
                var serializer = new XmlSerializer(typeof(List<ArduinoTabInfo>));
                using (var stream = File.Create(SaveFilePath))
                {
                    serializer.Serialize(stream, data);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to save tabs: {ex.Message}");
            }
        }

        private void LoadArduinoTabs()
        {
            if (File.Exists(SaveFilePath))
            {
                try
                {
                    var serializer = new XmlSerializer(typeof(List<ArduinoTabInfo>));
                    using (var stream = File.OpenRead(SaveFilePath))
                    {
                        var tabs = (List<ArduinoTabInfo>)serializer.Deserialize(stream);
                        foreach (var tab in tabs)
                        {
                            //Console.WriteLine("Port :" + tab.PortName + " Name: " + tab.TabName);
                            AddArduinoConnectionTab(tab.PortName, tab.TabName, tab.BaudRate, tab.VJoyDevice);
                        }
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Failed to load saved tabs: {ex.Message}");
                }
            }
            else
            {
                AddArduinoConnectionTab();
            }
        }

        #endregion
    }
}
