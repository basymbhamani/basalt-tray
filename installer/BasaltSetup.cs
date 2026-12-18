// Basalt Tray Windows Installer (zero dependencies; C# 5 / .NET Framework 4.x compatible)

using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace BasaltSetup
{
    internal static class Native
    {
        private const ushort IMAGE_FILE_MACHINE_ARM64 = 0xAA64;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool IsWow64Process2(IntPtr hProcess, out ushort processMachine, out ushort nativeMachine);

        public static void ApplyDarkTitleBar(IntPtr hwnd)
        {
            try
            {
                int val = 1;
                DwmSetWindowAttribute(hwnd, 20, ref val, sizeof(int));
            }
            catch { }
        }

        public static bool IsWindowsArm64()
        {
            try
            {
                ushort procMachine, nativeMachine;
                if (IsWow64Process2(Process.GetCurrentProcess().Handle, out procMachine, out nativeMachine))
                {
                    return nativeMachine == IMAGE_FILE_MACHINE_ARM64;
                }
            }
            catch { }

            string archW64 = (Environment.GetEnvironmentVariable("PROCESSOR_ARCHITEW6432") ?? "").ToUpperInvariant();
            string arch = (Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE") ?? "").ToUpperInvariant();
            return archW64 == "ARM64" || arch == "ARM64";
        }
    }

    internal static class Program
    {
        public const string AppName = "Basalt Tray";
        public const string AppVersion = "1.0.2";
        public const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\BasaltTray";
        public const string ResourceName = "BasaltSetup.payload.zip";

        public static bool IsArm64 { get { return Native.IsWindowsArm64(); } }
        public static string ArchLabel { get { return IsArm64 ? "ARM64" : "x64"; } }

        [STAThread]
        static void Main(string[] args)
        {
            Native.SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            foreach (string a in args)
            {
                if (a.Equals("/uninstall", StringComparison.OrdinalIgnoreCase) ||
                    a.Equals("--uninstall", StringComparison.OrdinalIgnoreCase))
                {
                    RunUninstall();
                    return;
                }
            }

            Application.Run(new SetupForm());
        }

        private static void RunUninstall()
        {
            var res = MessageBox.Show(
                "Uninstall Basalt Tray?\n\nThis will remove the tray scripts and shortcuts.\nYour basalt_config.json and models will be kept.",
                "Uninstall Basalt Tray",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question
            );
            if (res != DialogResult.Yes) return;

            string installDir = "";
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(UninstallKey))
                {
                    if (k != null) installDir = (k.GetValue("InstallLocation") as string) ?? "";
                }
            }
            catch { }
            if (string.IsNullOrWhiteSpace(installDir))
            {
                installDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "BasaltTray"
                );
            }

            try
            {
                string psKill = "Get-CimInstance Win32_Process | Where-Object { $_.CommandLine -like '*BasaltTray.ps1*' } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }";
                var pKill = Process.Start(new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = "-NoProfile -WindowStyle Hidden -Command \"" + psKill + "\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                });
                if (pKill != null) pKill.WaitForExit(3000);
            }
            catch { }

            RemoveShortcut(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Basalt Tray.lnk");
            RemoveShortcut(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "Basalt Tray.lnk");
            try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false); } catch { }

            if (Directory.Exists(installDir))
            {
                foreach (string f in new[] { "BasaltTray.ps1", "BasaltTray.vbs", "basalt.ico", "basalt_config.example.json", "install-shortcut.ps1" })
                {
                    try { File.Delete(Path.Combine(installDir, f)); } catch { }
                }
                string uninst = Path.Combine(installDir, "Uninstall.exe");
                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "cmd.exe",
                        Arguments = "/c ping 127.0.0.1 -n 3 > nul & del /f /q \"" + uninst + "\"",
                        WindowStyle = ProcessWindowStyle.Hidden,
                        CreateNoWindow = true,
                    });
                }
                catch { }
            }

            MessageBox.Show("Basalt Tray has been uninstalled.", "Uninstall Complete", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private static void RemoveShortcut(string folder, string name)
        {
            try
            {
                string p = Path.Combine(folder, name);
                if (File.Exists(p)) File.Delete(p);
            }
            catch { }
        }
    }

    internal sealed class SetupForm : Form
    {
        private static readonly Color BgMain = Color.FromArgb(31, 30, 29);
        private static readonly Color BgHeader = Color.FromArgb(22, 21, 20);
        private static readonly Color BgCard = Color.FromArgb(38, 37, 35);
        private static readonly Color BgInput = Color.FromArgb(27, 26, 24);
        private static readonly Color BorderCol = Color.FromArgb(59, 57, 53);
        private static readonly Color TextPrimary = Color.FromArgb(250, 249, 245);
        private static readonly Color TextSecondary = Color.FromArgb(156, 154, 146);
        private static readonly Color Accent = Color.FromArgb(96, 165, 250);
        private static readonly Color SuccessCol = Color.FromArgb(52, 211, 153);
        private static readonly Color WarnCol = Color.FromArgb(251, 191, 36);

        private readonly TextBox _dirBox;
        private readonly Button _browseBtn;
        private readonly CheckBox _chkStartMenu;
        private readonly CheckBox _chkStartup;
        private readonly CheckBox _chkLaunch;
        private readonly Label _basaltStatusLbl;
        private readonly Label _stepLbl;
        private readonly ProgressBar _progress;
        private readonly Button _installBtn;
        private readonly Button _cancelBtn;

        private bool _finished;

        public SetupForm()
        {
            Text = Program.AppName + " Setup";
            ClientSize = new Size(540, 412);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = BgMain;
            ForeColor = TextPrimary;
            Font = new Font("Segoe UI", 9.5f);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            var header = new Panel
            {
                Dock = DockStyle.Top,
                Height = 72,
                BackColor = BgHeader,
            };
            header.Controls.Add(new Label
            {
                Text = "Basalt Tray Setup",
                Font = new Font("Segoe UI Semibold", 15f),
                ForeColor = TextPrimary,
                AutoSize = true,
                Location = new Point(22, 12),
            });
            header.Controls.Add(new Label
            {
                Text = "Silent Windows System Tray launcher & model switcher  •  " + Program.ArchLabel + "  •  v" + Program.AppVersion,
                Font = new Font("Segoe UI", 9f),
                ForeColor = TextSecondary,
                AutoSize = true,
                UseMnemonic = false,
                Location = new Point(22, 42),
            });
            header.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = 1, BackColor = BorderCol });
            Controls.Add(header);

            int y = 88;
            var statusCard = new Panel
            {
                Location = new Point(22, y),
                Size = new Size(496, 46),
                BackColor = BgCard,
            };
            statusCard.Paint += (s, e) => ControlPaint.DrawBorder(e.Graphics, statusCard.ClientRectangle, BorderCol, ButtonBorderStyle.Solid);
            _basaltStatusLbl = new Label
            {
                Text = "Checking for Basalt installation...",
                ForeColor = TextSecondary,
                Location = new Point(14, 13),
                Size = new Size(468, 22),
                AutoEllipsis = true,
                UseMnemonic = false,
            };
            statusCard.Controls.Add(_basaltStatusLbl);
            Controls.Add(statusCard);
            y += 60;

            Controls.Add(new Label
            {
                Text = "Install Location:",
                ForeColor = TextPrimary,
                Font = new Font("Segoe UI Semibold", 9.5f),
                Location = new Point(22, y),
                AutoSize = true,
            });
            y += 24;

            string defaultDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "BasaltTray"
            );
            _dirBox = new TextBox
            {
                Text = defaultDir,
                Location = new Point(22, y),
                Size = new Size(398, 28),
                BackColor = BgInput,
                ForeColor = TextPrimary,
                BorderStyle = BorderStyle.FixedSingle,
            };
            Controls.Add(_dirBox);

            _browseBtn = MakeButton("Browse...", new Point(428, y - 1), new Size(90, 27), BgCard, TextPrimary);
            _browseBtn.Click += (s, e) =>
            {
                using (var dlg = new FolderBrowserDialog())
                {
                    dlg.Description = "Choose install folder for Basalt Tray";
                    dlg.SelectedPath = _dirBox.Text;
                    if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedPath))
                        _dirBox.Text = dlg.SelectedPath;
                }
            };
            Controls.Add(_browseBtn);
            y += 40;

            _chkStartMenu = new CheckBox
            {
                Text = "Create Start Menu shortcut (pin to Taskbar from Start)",
                Checked = true,
                ForeColor = TextPrimary,
                Location = new Point(24, y),
                AutoSize = true,
            };
            Controls.Add(_chkStartMenu);
            y += 26;

            _chkStartup = new CheckBox
            {
                Text = "Launch automatically on Windows startup",
                Checked = false,
                ForeColor = TextPrimary,
                Location = new Point(24, y),
                AutoSize = true,
            };
            Controls.Add(_chkStartup);
            y += 26;

            _chkLaunch = new CheckBox
            {
                Text = "Launch Basalt Tray after installation",
                Checked = false,
                ForeColor = TextPrimary,
                Location = new Point(24, y),
                AutoSize = true,
            };
            Controls.Add(_chkLaunch);
            y += 34;

            _stepLbl = new Label
            {
                Text = "Ready. Setup preserves any existing basalt_config.json.",
                ForeColor = TextSecondary,
                Location = new Point(22, y),
                Size = new Size(496, 20),
            };
            Controls.Add(_stepLbl);
            y += 24;

            _progress = new ProgressBar
            {
                Location = new Point(22, y),
                Size = new Size(496, 16),
                Minimum = 0,
                Maximum = 100,
            };
            Controls.Add(_progress);

            _cancelBtn = MakeButton("Cancel", new Point(22, 358), new Size(96, 36), BgCard, TextPrimary);
            _cancelBtn.Click += (s, e) => Close();
            Controls.Add(_cancelBtn);

            _installBtn = MakeButton("Install", new Point(398, 358), new Size(120, 36), Accent, Color.FromArgb(17, 24, 39));
            _installBtn.Font = new Font("Segoe UI Semibold", 10f);
            _installBtn.Click += async (s, e) => await OnInstallClick();
            Controls.Add(_installBtn);

            Load += (s, e) =>
            {
                Native.ApplyDarkTitleBar(Handle);
                CheckBasaltExe();
            };
        }

        private void CheckBasaltExe()
        {
            string basaltDir = Environment.GetEnvironmentVariable("BASALT_DIR");
            if (string.IsNullOrWhiteSpace(basaltDir))
                basaltDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "basalt");
            string exe = Path.Combine(basaltDir, "bin", "basalt.exe");
            if (File.Exists(exe))
            {
                _basaltStatusLbl.Text = "✓  Basalt detected at " + basaltDir;
                _basaltStatusLbl.ForeColor = SuccessCol;
            }
            else
            {
                _basaltStatusLbl.Text = "•  Basalt not found at " + basaltDir + " (install Basalt or set BASALT_DIR)";
                _basaltStatusLbl.ForeColor = WarnCol;
            }
        }

        private static Button MakeButton(string text, Point loc, Size size, Color bg, Color fg)
        {
            var btn = new Button
            {
                Text = text,
                Location = loc,
                Size = size,
                BackColor = bg,
                ForeColor = fg,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
            };
            btn.FlatAppearance.BorderColor = BorderCol;
            btn.FlatAppearance.BorderSize = 1;
            return btn;
        }

        private async Task OnInstallClick()
        {
            if (_finished)
            {
                if (_chkLaunch.Checked)
                {
                    string vbs = Path.Combine(_dirBox.Text.Trim(), "BasaltTray.vbs");
                    if (File.Exists(vbs))
                        Process.Start(new ProcessStartInfo { FileName = "wscript.exe", Arguments = "\"" + vbs + "\"", WorkingDirectory = _dirBox.Text.Trim(), UseShellExecute = false });
                }
                Close();
                return;
            }

            string installDir = _dirBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(installDir)) return;

            _installBtn.Enabled = false;
            _browseBtn.Enabled = false;
            _dirBox.Enabled = false;

            try
            {
                _stepLbl.Text = "Extracting Basalt Tray files...";
                _progress.Value = 40;
                await Task.Run(() =>
                {
                    Directory.CreateDirectory(installDir);
                    var asm = Assembly.GetExecutingAssembly();
                    using (Stream stream = asm.GetManifestResourceStream(Program.ResourceName))
                    {
                        if (stream == null) throw new Exception("Embedded payload missing.");
                        using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
                        {
                            foreach (var entry in zip.Entries)
                            {
                                if (string.IsNullOrEmpty(entry.Name)) continue;
                                string dest = Path.GetFullPath(Path.Combine(installDir, entry.FullName.Replace('/', Path.DirectorySeparatorChar)));
                                if (!dest.StartsWith(Path.GetFullPath(installDir), StringComparison.OrdinalIgnoreCase)) continue;
                                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                                entry.ExtractToFile(dest, true);
                            }
                        }
                    }

                    // Copy starter basalt_config.json only if user does not already have one
                    string cfg = Path.Combine(installDir, "basalt_config.json");
                    string ex = Path.Combine(installDir, "basalt_config.example.json");
                    if (!File.Exists(cfg) && File.Exists(ex)) File.Copy(ex, cfg, false);

                    string vbs = Path.Combine(installDir, "BasaltTray.vbs");
                    string ico = Path.Combine(installDir, "basalt.ico");
                    if (_chkStartMenu.Checked)
                    {
                        string sm = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
                        CreateShortcut(Path.Combine(sm, "Basalt Tray.lnk"), vbs, installDir, ico, "Basalt Local LLM Server (System Tray)");
                    }
                    if (_chkStartup.Checked)
                    {
                        string st = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
                        CreateShortcut(Path.Combine(st, "Basalt Tray.lnk"), vbs, installDir, ico, "Basalt Local LLM Server (System Tray)");
                    }

                    string uninstExe = Path.Combine(installDir, "Uninstall.exe");
                    try
                    {
                        string selfExe = Application.ExecutablePath;
                        if (!selfExe.Equals(uninstExe, StringComparison.OrdinalIgnoreCase))
                            File.Copy(selfExe, uninstExe, true);
                    }
                    catch { }

                    using (var k = Registry.CurrentUser.CreateSubKey(Program.UninstallKey))
                    {
                        if (k != null)
                        {
                            k.SetValue("DisplayName", Program.AppName);
                            k.SetValue("DisplayVersion", Program.AppVersion);
                            k.SetValue("Publisher", "Basym Bhamani");
                            k.SetValue("InstallLocation", installDir);
                            k.SetValue("DisplayIcon", ico);
                            k.SetValue("UninstallString", "\"" + uninstExe + "\" /uninstall");
                            k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                            k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                        }
                    }
                });

                _progress.Value = 100;
                _stepLbl.Text = "Installed! Edit basalt_config.json in your install folder with your .basalt model paths.";
                _stepLbl.ForeColor = SuccessCol;
                _finished = true;
                _installBtn.Text = _chkLaunch.Checked ? "Finish & Launch" : "Finish";
                _installBtn.Enabled = true;
                _cancelBtn.Visible = false;
            }
            catch (Exception ex)
            {
                _stepLbl.Text = "Setup failed: " + ex.Message;
                _stepLbl.ForeColor = WarnCol;
                _installBtn.Enabled = true;
                _browseBtn.Enabled = true;
                _dirBox.Enabled = true;
                MessageBox.Show(ex.Message, Program.AppName + " Setup Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static void CreateShortcut(string lnkPath, string targetPath, string workDir, string iconPath, string desc)
        {
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            dynamic shell = Activator.CreateInstance(shellType);
            dynamic sc = shell.CreateShortcut(lnkPath);
            sc.TargetPath = targetPath;
            sc.WorkingDirectory = workDir;
            if (File.Exists(iconPath)) sc.IconLocation = iconPath + ",0";
            sc.Description = desc;
            sc.Save();
        }
    }
}
