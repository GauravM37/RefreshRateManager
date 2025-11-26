using Newtonsoft.Json;
using System;
using System.IO;
using System.Windows.Forms;

namespace RefreshRateManagerWrapper
{
    public partial class SettingsForm : Form
    {
        public string ResolutionArgs { get; private set; }
        public int BatteryRate { get; private set; }
        public int ACRate { get; private set; }
        public bool EnableMonitoring { get; private set; }

        private string settingsFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "settings.json");

        // UI fields
        private TextBox txtX, txtY, txtC, txtBattery, txtAC;
        private CheckBox chkMonitoring; // New Checkbox

        public SettingsForm(string currentArgs, int currentBattery, int currentAC, bool monitoringEnabled)
        {
            Text = "Settings";
            this.Icon = Program.LoadEmbeddedIcon();
            Width = 480;
            Height = 350;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;

            // Resolution labels + inputs
            Label lblRes = new Label() { Text = "Resolution:", Left = 20, Top = 20, Width = 120 };
            Label lblX = new Label() { Text = "X:", Left = 150, Top = 20, Width = 20 };
            txtX = new TextBox() { Left = 170, Top = 18, Width = 60, Text = ExtractValue(currentArgs, "X", "1920") };

            Label lblY = new Label() { Text = "Y:", Left = 240, Top = 20, Width = 20 };
            txtY = new TextBox() { Left = 260, Top = 18, Width = 60, Text = ExtractValue(currentArgs, "Y", "1080") };

            Label lblC = new Label() { Text = "C:", Left = 330, Top = 20, Width = 20 };
            txtC = new TextBox() { Left = 350, Top = 18, Width = 60, Text = ExtractValue(currentArgs, "C", "32") };

            // Battery + AC
            Label lblBattery = new Label() { Text = "Battery Rate (Hz):", Left = 20, Top = 60, Width = 120 };
            txtBattery = new TextBox() { Left = 150, Top = 58, Width = 200, Text = currentBattery.ToString() };

            Label lblAC = new Label() { Text = "AC Rate (Hz):", Left = 20, Top = 100, Width = 120 };
            txtAC = new TextBox() { Left = 150, Top = 98, Width = 200, Text = currentAC.ToString() };

            // Monitoring Checkbox
            chkMonitoring = new CheckBox()
            {
                Text = "Enable Automatic Monitoring",
                Left = 150,
                Top = 135,
                Width = 250,
                Checked = monitoringEnabled
            };

            // Buttons
            Button btnSave = new Button() { Text = "Save", Left = 150, Top = 170, Width = 100 };
            Button btnCancel = new Button() { Text = "Cancel", Left = 270, Top = 170, Width = 100 };

            // Warning label
            Label lblWarning = new Label()
            {
                Text = "⚠ Only enter values that your monitor supports — incorrect values may cause display issues.",
                Left = 20,
                Top = 210,
                Width = 420,
                Height = 40,
                ForeColor = System.Drawing.Color.Red,
                AutoSize = false
            };

            // Developer credit label
            LinkLabel linkDev = new LinkLabel()
            {
                Text = "Developed by @GauravM37 (Visit GitHub)",
                Left = 20,
                Top = 250,
                Width = 360,
                AutoSize = true,
                LinkBehavior = LinkBehavior.HoverUnderline,
                LinkColor = System.Drawing.Color.DarkBlue,
                Cursor = Cursors.Hand
            };

            linkDev.LinkArea = new LinkArea(0, linkDev.Text.Length);

            // Version Label
            Label lblVersion = new Label()
            {
                Text = "v1.0",
                AutoSize = true,
                ForeColor = System.Drawing.Color.Gray,
                Font = new System.Drawing.Font("Segoe UI", 8, System.Drawing.FontStyle.Regular),
                // Align it to the bottom-right
                Left = 410,
                Top = 255
            };

            // Handle the click event to open the browser
            linkDev.LinkClicked += (s, e) =>
            {
                try
                {
                    string url = "https://github.com/GauravM37";

                    // This command forces Windows to open the default web browser
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = url,
                        UseShellExecute = true
                    });
                }
                catch { } // Ignore errors if browser fails to open
            };

            btnSave.Click += (s, e) =>
            {
                ResolutionArgs = $"/X:{txtX.Text} /Y:{txtY.Text} /C:{txtC.Text}";
                BatteryRate = int.TryParse(txtBattery.Text, out int b) ? b : 60;
                ACRate = int.TryParse(txtAC.Text, out int a) ? a : 120;
                EnableMonitoring = chkMonitoring.Checked;

                SaveSettings();
                DialogResult = DialogResult.OK;
                Close();
            };

            btnCancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };

            // Add controls
            Controls.Add(lblRes);
            Controls.Add(lblX);
            Controls.Add(txtX);
            Controls.Add(lblY);
            Controls.Add(txtY);
            Controls.Add(lblC);
            Controls.Add(txtC);
            Controls.Add(lblBattery);
            Controls.Add(txtBattery);
            Controls.Add(lblAC);
            Controls.Add(txtAC);
            Controls.Add(chkMonitoring);
            Controls.Add(btnSave);
            Controls.Add(btnCancel);
            Controls.Add(lblWarning);
            Controls.Add(linkDev);
            Controls.Add(lblVersion);
        }

        private static string ExtractValue(string args, string key, string fallback)
        {
            try
            {
                var parts = args.Split(' ');
                foreach (var p in parts)
                {
                    if (p.StartsWith($"/{key}:"))
                        return p.Substring(key.Length + 2);
                }
            }
            catch { }
            return fallback;
        }

        private void SaveSettings()
        {
            var settings = new
            {
                ResolutionArgs,
                BatteryRate,
                ACRate,
                EnableMonitoring
            };

            File.WriteAllText(settingsFile,
                JsonConvert.SerializeObject(settings, Newtonsoft.Json.Formatting.Indented));
        }

        public static (string resolutionArgs, int batteryRate, int acRate, bool enableMonitoring) LoadSettings()
        {
            string settingsFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "settings.json");
            if (File.Exists(settingsFile))
            {
                try
                {
                    var json = File.ReadAllText(settingsFile);
                    dynamic s = JsonConvert.DeserializeObject(json);

                    bool mon = true;
                    if (s.EnableMonitoring != null)
                    {
                        mon = (bool)s.EnableMonitoring;
                    }

                    return ((string)s.ResolutionArgs, (int)s.BatteryRate, (int)s.ACRate, mon);
                }
                catch
                {
                    // Fallback on error
                }
            }
            return ("/X:1920 /Y:1080 /C:32", 60, 120, true); // defaults
        }
    }
}