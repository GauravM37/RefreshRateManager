using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Management;
using System.Reflection;
using System.Windows.Forms;
using Newtonsoft.Json;

namespace RefreshRateManagerWrapper
{
    static class Program
    {
        // Configurable values (defaults, will be overridden by settings.json if present)
        static string ResolutionArgs = "/X:1920 /Y:1080 /C:32";
        static int BatteryRate = 60;
        static int ACRate = 120;
        static bool EnableMonitoring = true;
        static int ConfirmDelaySeconds = 30;
        static int LoopDelaySeconds = 10;

        // Internal state
        static string lastState = "";
        static int lastAppliedRate = 0;
        static Timer monitorTimer;
        static Timer confirmTimer;
        static string pendingState = "";
        static bool isPromptOpen = false;
        static string logFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "RefreshRateManager.log");
        static string qresPath;

        [STAThread]
        static void Main()
        {
            AppDomain.CurrentDomain.AssemblyResolve += (sender, args) =>
            {
                if (args.Name.StartsWith("Newtonsoft.Json"))
                {
                    string dllPath = ExtractNewtonsoft();
                    return Assembly.LoadFile(dllPath);
                }
                return null;
            };

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // Load persisted settings
            (string resArgs, int battery, int ac, bool monitoring) = SettingsForm.LoadSettings();
            ResolutionArgs = resArgs;
            BatteryRate = battery;
            ACRate = ac;
            EnableMonitoring = monitoring;

            // Extract QRes once at startup
            qresPath = ExtractQRes();

            NotifyIcon trayIcon = new NotifyIcon
            {
                Icon = LoadEmbeddedIcon(),
                Text = "RefreshRateManager Running",
                Visible = true
            };

            ContextMenu menu = new ContextMenu();
            menu.MenuItems.Add("Apply AC Rate", (s, e) =>
            {
                ApplyRefreshRate(ACRate, trayIcon);
                lastAppliedRate = ACRate;
                lastState = "AC";
                Log("User manually applied AC refresh rate from tray.");
            });

            menu.MenuItems.Add("Apply Battery Rate", (s, e) =>
            {
                ApplyRefreshRate(BatteryRate, trayIcon);
                lastAppliedRate = BatteryRate;
                lastState = "Battery";
                Log("User manually applied Battery refresh rate from tray.");
            });

            menu.MenuItems.Add("Settings", (s, e) =>
            {
                // Pass current monitoring state to form
                SettingsForm settingsForm = new SettingsForm(ResolutionArgs, BatteryRate, ACRate, EnableMonitoring);

                if (settingsForm.ShowDialog() == DialogResult.OK)
                {
                    ResolutionArgs = settingsForm.ResolutionArgs;
                    BatteryRate = settingsForm.BatteryRate;
                    ACRate = settingsForm.ACRate;
                    EnableMonitoring = settingsForm.EnableMonitoring;
                    Log($"Settings updated via tray menu. Monitoring Enabled: {EnableMonitoring}");

                    // Runtime Toggle Logic
                    if (EnableMonitoring)
                    {
                        if (monitorTimer != null && !monitorTimer.Enabled)
                        {
                            monitorTimer.Start();
                            Log("Monitoring timer started via Settings.");
                        }
                    }
                    else
                    {
                        if (monitorTimer != null && monitorTimer.Enabled)
                        {
                            monitorTimer.Stop();
                            Log("Monitoring timer stopped via Settings.");
                        }
                    }
                }
            });

            menu.MenuItems.Add("Exit", (s, e) =>
            {
                trayIcon.Visible = false;
                trayIcon.Dispose();
                Log("User exited via tray menu.");
                Application.Exit();
            });
            trayIcon.ContextMenu = menu;

            // Startup check
            lastState = GetPowerState();
            int targetRate = lastState == "Battery" ? BatteryRate : ACRate;
            Log($"Startup detected power mode: {lastState}, recommended rate: {targetRate} Hz");

            string startupResponse = ShowPrompt(
                $"Current power mode: {lastState}\n\nRecommended refresh rate: {targetRate} Hz",
                "Startup Check",
                30 // 30-second timeout
            );

            switch (startupResponse)
            {
                case "Y":
                    ApplyRefreshRate(targetRate, trayIcon);
                    lastAppliedRate = targetRate;
                    break;
                case "N":
                    Log("User skipped startup refresh rate change.");
                    lastState = GetPowerState();
                    break;
                case "YQ":
                    ApplyRefreshRate(targetRate, trayIcon);
                    lastAppliedRate = targetRate;
                    Log("User applied startup refresh rate and quit.");
                    Application.Exit();
                    return;
                case "NQ":
                    Log("User quit at startup without applying.");
                    Application.Exit();
                    return;
            }

            // Initialize Timer
            monitorTimer = new Timer { Interval = LoopDelaySeconds * 1000 };
            monitorTimer.Tick += (s, e) => MonitorPowerState(trayIcon);

            // Only start monitoring if enabled
            if (EnableMonitoring)
            {
                monitorTimer.Start();
                Log("Monitoring started automatically.");
            }
            else
            {
                Log("Monitoring disabled in settings, timer not started.");
            }

            Application.Run();
        }

        static string GetPowerState()
        {
            try
            {
                using (var searcher = new ManagementObjectSearcher("SELECT BatteryStatus FROM Win32_Battery"))
                {
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        int status = Convert.ToInt32(obj["BatteryStatus"]);
                        return status == 1 ? "Battery" : "AC";
                    }
                }
            }
            catch
            {
                return "AC";
            }
            return "AC";
        }

        static string ExtractQRes()
        {
            string exePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "QRes.exe");

            if (!File.Exists(exePath))
            {
                try
                {
                    using (Stream stream = Assembly.GetExecutingAssembly()
                        .GetManifestResourceStream("RefreshRateManager.QRes.exe"))
                    using (FileStream fs = new FileStream(exePath, FileMode.Create, FileAccess.Write))
                    {
                        stream.CopyTo(fs);
                    }
                    Log("Extracted embedded QRes.exe to application folder.");
                }
                catch (Exception ex)
                {
                    Log($"Failed to extract QRes.exe: {ex.Message}");
                }
            }

            return exePath;
        }

        static string ExtractNewtonsoft()
        {
            string dllPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Newtonsoft.Json.dll");

            if (!File.Exists(dllPath))
            {
                try
                {
                    using (Stream stream = Assembly.GetExecutingAssembly()
                        .GetManifestResourceStream("RefreshRateManager.Newtonsoft.Json.dll"))
                    using (FileStream fs = new FileStream(dllPath, FileMode.Create, FileAccess.Write))
                    {
                        stream.CopyTo(fs);
                    }
                    Log("Extracted embedded Newtonsoft.Json.dll to application folder.");
                }
                catch (Exception ex)
                {
                    Log($"Failed to extract Newtonsoft.Json.dll: {ex.Message}");
                }
            }

            return dllPath;
        }

        public static Icon LoadEmbeddedIcon()
        {
            try
            {
                var asm = Assembly.GetExecutingAssembly();
                using (var stream = asm.GetManifestResourceStream("RefreshRateManager.RefreshRateManager.ico"))
                {
                    if (stream != null)
                        return new Icon(stream);
                }
            }
            catch
            {
                // swallow errors
            }
            return SystemIcons.Application;
        }

        static void ApplyRefreshRate(int rate, NotifyIcon trayIcon)
        {
            string args = $"{ResolutionArgs} /R:{rate}";
            var psi = new ProcessStartInfo(qresPath, args)
            {
                CreateNoWindow = true,
                UseShellExecute = false
            };
            try
            {
                Process.Start(psi);
                trayIcon.ShowBalloonTip(1000, "RefreshRateManager", $"Applied refresh rate: {rate} Hz", ToolTipIcon.Info);
                Log($"Applied refresh rate: {rate} Hz");
                lastAppliedRate = rate;
            }
            catch (Exception ex)
            {
                trayIcon.ShowBalloonTip(2000, "RefreshRateManager Error", $"Failed to apply rate: {ex.Message}", ToolTipIcon.Error);
                Log($"Error applying refresh rate: {ex.Message}");
            }
        }

        static void MonitorPowerState(NotifyIcon trayIcon)
        {
            string currentState = GetPowerState();

            if (currentState != lastState && confirmTimer == null && !isPromptOpen)
            {
                pendingState = currentState;
                Log($"Detected change from {lastState} to {pendingState}, waiting {ConfirmDelaySeconds}s to confirm.");

                confirmTimer = new Timer { Interval = ConfirmDelaySeconds * 1000 };
                confirmTimer.Tick += (s, e) =>
                {
                    confirmTimer.Stop();
                    confirmTimer.Dispose();
                    confirmTimer = null;

                    string confirmedState = GetPowerState();
                    if (confirmedState == lastState)
                    {
                        Log($"Power reverted to {lastState}, no action taken.");
                        return;
                    }

                    int targetRate = confirmedState == "Battery" ? BatteryRate : ACRate;

                    if (lastAppliedRate == targetRate)
                    {
                        Log($"Power state changed to {confirmedState}, but refresh rate {targetRate} Hz is already active. No prompt needed.");
                        lastState = confirmedState;
                        return;
                    }

                    Log($"Confirmed power state change to {confirmedState}, target rate {targetRate} Hz");

                    isPromptOpen = true;
                    string response = ShowPrompt(
                        $"Power state changed to {confirmedState}\n\nTarget refresh rate: {targetRate} Hz",
                        "Confirm Refresh Rate"
                    );
                    isPromptOpen = false;

                    switch (response)
                    {
                        case "Y":
                            ApplyRefreshRate(targetRate, trayIcon);
                            lastState = confirmedState;
                            break;
                        case "N":
                            Log("User skipped refresh rate change.");
                            lastState = confirmedState;
                            break;
                        case "YQ":
                            ApplyRefreshRate(targetRate, trayIcon);
                            Log("User applied refresh rate and quit.");
                            Application.Exit();
                            return;
                        case "NQ":
                            Log("User quit without applying refresh rate.");
                            Application.Exit();
                            return;
                    }
                };
                confirmTimer.Start();
            }
        }

        static string ShowPrompt(string message, string title, int timeoutSeconds = 0)
        {
            Form prompt = new Form()
            {
                Width = 420,
                Height = 180,
                Text = title,
                StartPosition = FormStartPosition.CenterScreen,
                Icon = LoadEmbeddedIcon()
            };

            Label textLabel = new Label()
            {
                Left = 20,
                Top = 20,
                Width = 360,
                AutoSize = true,
                MaximumSize = new Size(360, 0),
                Text = message,
                TextAlign = ContentAlignment.MiddleLeft
            };

            Button applyButton = new Button() { Text = "Apply", Left = 20, Width = 80, Top = 80, DialogResult = DialogResult.OK };
            Button skipButton = new Button() { Text = "Skip", Left = 110, Width = 80, Top = 80, DialogResult = DialogResult.Ignore };
            Button applyQuitButton = new Button() { Text = "Apply & Quit", Left = 200, Width = 100, Top = 80, DialogResult = DialogResult.Yes };
            Button quitButton = new Button() { Text = "Quit", Left = 310, Width = 80, Top = 80, DialogResult = DialogResult.Cancel };

            prompt.Controls.Add(textLabel);
            prompt.Controls.Add(applyButton);
            prompt.Controls.Add(skipButton);
            prompt.Controls.Add(applyQuitButton);
            prompt.Controls.Add(quitButton);

            prompt.AcceptButton = applyButton;
            prompt.CancelButton = quitButton;

            Timer timeoutTimer = null;

            if (timeoutSeconds > 0)
            {
                timeoutTimer = new Timer { Interval = timeoutSeconds * 1000 };
                timeoutTimer.Tick += (s, e) =>
                {
                    timeoutTimer.Stop();
                    timeoutTimer.Dispose();
                    Log($"Startup prompt auto-skipped after {timeoutSeconds} seconds.");
                    prompt.DialogResult = DialogResult.Ignore;
                    prompt.Close();
                };

                prompt.FormClosed += (s, e) =>
                {
                    timeoutTimer?.Stop();
                    timeoutTimer?.Dispose();
                };

                timeoutTimer.Start();
            }

            DialogResult result = prompt.ShowDialog();

            if (result == DialogResult.OK) return "Y";
            if (result == DialogResult.Ignore) return "N";
            if (result == DialogResult.Yes) return "YQ";
            if (result == DialogResult.Cancel) return "NQ";
            return "";
        }

        static void Log(string message)
        {
            try
            {
                File.AppendAllText(logFile, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} - {message}{Environment.NewLine}");
            }
            catch
            {
                // Fail silently
            }
        }
    }
}