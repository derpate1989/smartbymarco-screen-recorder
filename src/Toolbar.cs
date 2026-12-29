using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SmartByMarco
{
    static class Theme
    {
        internal static readonly Color Canvas = Color.FromArgb(22, 23, 28);
        internal static readonly Color Field = Color.FromArgb(38, 40, 48);
        internal static readonly Color Text = Color.FromArgb(243, 244, 249);
        internal static readonly Color Muted = Color.FromArgb(181, 185, 198);
        internal static readonly Color Red = Color.FromArgb(165, 37, 51);

        internal static Button Button(string text, int x, int y, int width, int height, bool accent = false)
        {
            var button = new Button
            {
                Text = text, Location = new Point(x, y), Size = new Size(width, height),
                FlatStyle = FlatStyle.Flat, BackColor = accent ? Red : Field,
                ForeColor = Text, Cursor = Cursors.Hand, UseVisualStyleBackColor = false
            };
            button.FlatAppearance.BorderSize = 0;
            return button;
        }

        internal static Label Label(string text, int x, int y, int width, int height)
        {
            return new Label { Text = text, Location = new Point(x, y), Size = new Size(width, height),
                TextAlign = ContentAlignment.MiddleLeft, ForeColor = Text };
        }
    }

    sealed class Preview : Form
    {
        internal bool CanExclude { get; private set; }

        internal Preview()
        {
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var value = base.CreateParams;
                value.ExStyle |= Native.Layered | Native.Transparent | Native.ToolWindow | Native.NoActivate;
                return value;
            }
        }

        internal void Render(CapturePlan plan)
        {
            if (plan.Source == plan.Monitor && plan.Mark == null) { Hide(); return; }
            var inside = plan.Source;
            inside.Offset(-plan.Monitor.Left, -plan.Monitor.Top);
            if (!Visible) { Bounds = plan.Monitor; Show(); }
            using (var buffer = new Surface(plan.Monitor.Size))
            {
                using (var image = buffer.ImageWithAlpha())
                using (var graphics = Graphics.FromImage(image))
                using (var shade = new SolidBrush(Color.FromArgb(43, 0, 0, 0)))
                using (var outline = new SolidBrush(Color.FromArgb(143, 13, 30)))
                {
                    graphics.Clear(Color.Transparent);
                    if (plan.Source != plan.Monitor)
                    {
                        using (var surround = new Region(new Rectangle(Point.Empty, plan.Monitor.Size)))
                        {
                            surround.Exclude(inside);
                            graphics.FillRegion(shade, surround);
                            var border = Rectangle.Inflate(inside, 2, 2);
                            using (var edge = new Region(border))
                            {
                                edge.Exclude(inside);
                                graphics.FillRegion(outline, edge);
                            }
                        }
                    }
                    MarkPainter.Draw(graphics, plan, inside, 0.26f);
                }

                var origin = new Native.PointI();
                var position = new Native.PointI { X = plan.Monitor.X, Y = plan.Monitor.Y };
                var size = new Native.SizeI { Width = plan.Monitor.Width, Height = plan.Monitor.Height };
                var blend = new Native.Blend { Alpha = 255, Format = 1 };
                if (!Native.UpdateLayeredWindow(Handle, IntPtr.Zero, ref position, ref size, buffer.Dc, ref origin, 0, ref blend, 2))
                    throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            }
            CanExclude = ExcludedForm.Exclude(Handle);
        }
    }

    sealed class Toolbar : Form
    {
        Preferences preferences;
        readonly Preview preview = new Preview();
        readonly Button record, settings, language, exit;
        readonly Label header, status, clock;
        readonly ToolTip tips = new ToolTip();
        readonly System.Windows.Forms.Timer ticker = new System.Windows.Forms.Timer { Interval = 200 };
        readonly Stopwatch elapsed = new Stopwatch();
        ManualResetEvent stop;
        NotifyIcon tray;
        SettingsWindow dialog;
        bool withheld, closing;
        bool hotkey;
        string lastFile;
        Point dragOrigin;
        const int HotkeyId = 51;

        internal Toolbar(Preferences preferences)
        {
            this.preferences = preferences;
            Text = Program.Name;
            Font = new Font("Segoe UI", 9);
            BackColor = Theme.Canvas;
            ForeColor = Theme.Text;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            Opacity = 0.985;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(468, 100);

            header = Theme.Label(Program.Name, 12, 4, 346, 26);
            header.Font = new Font("Segoe UI Semibold", 10);
            header.Cursor = Cursors.SizeAll;
            header.MouseDown += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) dragOrigin = Point.Subtract(Cursor.Position, (Size)Location);
            };
            header.MouseMove += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) Location = Point.Subtract(Cursor.Position, (Size)dragOrigin);
            };

            exit = Theme.Button("×", 432, 5, 25, 24);
            language = Theme.Button("", 358, 5, 68, 24);
            record = Theme.Button("", 12, 34, 218, 35, true);
            settings = Theme.Button("", 237, 34, 220, 35);
            status = Theme.Label("", 13, 72, 345, 23);
            status.ForeColor = Theme.Muted;
            status.AutoEllipsis = true;
            clock = Theme.Label("00:00", 373, 72, 84, 23);
            clock.ForeColor = Theme.Muted;
            clock.TextAlign = ContentAlignment.MiddleRight;
            Controls.AddRange(new Control[] { header, language, exit, record, settings, status, clock });

            exit.Click += delegate { Close(); };
            language.Click += delegate
            {
                preferences.German = !preferences.German;
                UpdateText();
                StorePreferences();
            };
            record.Click += delegate { ToggleRecording(); };
            settings.Click += delegate { OpenSettings(); };
            status.Click += delegate
            {
                if (stop == null && lastFile != null && File.Exists(lastFile))
                {
                    try { Process.Start("explorer.exe", "/select,\"" + lastFile + "\""); }
                    catch (Exception ex) { Error(ex, T("Ordner konnte nicht geöffnet werden.", "Could not open the folder.")); }
                }
            };
            ticker.Tick += delegate { clock.Text = elapsed.Elapsed.ToString(elapsed.Elapsed.TotalHours >= 1 ? @"hh\:mm\:ss" : @"mm\:ss"); };
            Shown += delegate { PositionToolbar(); UpdateText(); };
            SystemEvents.DisplaySettingsChanged += DisplaysChanged;
            UpdateText();
        }

        string T(string de, string en) { return Program.T(preferences.German, de, en); }

        void PositionToolbar()
        {
            var screen = Array.Find(Screen.AllScreens, s => s.DeviceName == preferences.Monitor) ?? Screen.PrimaryScreen;
            Rectangle work = screen.WorkingArea;
            Location = new Point(work.Left + Math.Max(0, (work.Width - Width) / 2), work.Top + 12);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ExcludedForm.Exclude(Handle);
            hotkey = RegisterHotKey(Handle, HotkeyId, 0x4006, 0x78);
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (hotkey) UnregisterHotKey(Handle, HotkeyId);
            base.OnHandleDestroyed(e);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312 && m.WParam.ToInt32() == HotkeyId && dialog == null)
                ToggleRecording();
            base.WndProc(ref m);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (stop != null)
            {
                closing = true;
                stop.Set();
                e.Cancel = true;
            }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            SystemEvents.DisplaySettingsChanged -= DisplaysChanged;
            ticker.Dispose();
            tips.Dispose();
            preview.Dispose();
            base.OnFormClosed(e);
        }

        void DisplaysChanged(object sender, EventArgs e)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke((Action)delegate
                {
                    if (stop != null)
                    {
                        status.Text = T("Bildschirm geändert. Speichert …", "Display changed. Saving …");
                        stop.Set();
                    }
                    else
                    {
                        PositionToolbar();
                        UpdateText();
                    }
                });
            }
            catch (InvalidOperationException) { }
        }

        string HotkeyText { get { return T("Strg+Umschalt+F9", "Ctrl+Shift+F9"); } }

        void UpdateText()
        {
            if (stop != null) return;
            record.Text = T("●  Aufnahme", "●  Record");
            settings.Text = T("Einstellungen", "Settings");
            exit.AccessibleName = T("Schließen", "Close");
            language.Text = T("DE → EN", "EN → DE");
            language.AccessibleName = T("Auf Englisch umschalten", "Switch to German");
            tips.SetToolTip(language, language.AccessibleName);
            tips.SetToolTip(record, hotkey ? HotkeyText : record.Text);
            if (lastFile != null)
            {
                status.Text = T("Gespeichert · ", "Saved · ") + Path.GetFileName(lastFile);
                status.Cursor = Cursors.Hand;
                tips.SetToolTip(status, lastFile);
                return;
            }
            status.Cursor = Cursors.Default;
            tips.SetToolTip(status, null);
            try
            {
                var summary = preferences.Copy();
                summary.Watermark = "";
                using (var plan = new CapturePlan(summary))
                    status.Text = plan.Output.Width + " × " + plan.Output.Height + "   ·   " +
                        (plan.Hevc ? "H.265" : "H.264") + (plan.HasAudio ? " + AAC" : "") + (hotkey ? "   ·   " + HotkeyText : "");
            }
            catch (Exception) { status.Text = T("Bildschirm nicht verfügbar", "Display unavailable"); }
        }

        void OpenSettings()
        {
            if (dialog != null || stop != null) return;
            string previousMonitor = preferences.Monitor;
            using (dialog = new SettingsWindow(preferences, RenderSettingsPreview))
            {
                dialog.Shown += delegate { RenderSettingsPreview(dialog.Current()); };
                DialogResult result = dialog.ShowDialog(this);
                if (result == DialogResult.OK)
                {
                    preferences = dialog.Current();
                    StorePreferences();
                    lastFile = null;
                }
            }
            dialog = null;
            if (previousMonitor != preferences.Monitor) PositionToolbar();
            preview.Hide();
            UpdateText();
        }

        void StorePreferences()
        {
            try { preferences.Save(); }
            catch (Exception ex) { Error(ex, T("Einstellungen konnten nicht gespeichert werden.", "Settings could not be saved.")); }
        }

        void RenderSettingsPreview(Preferences draft)
        {
            try
            {
                using (var plan = new CapturePlan(draft))
                {
                    preview.Render(plan);
                    if (dialog.Visible) dialog.BringToFront();
                }
            }
            catch { preview.Hide(); }
        }

        async void ToggleRecording()
        {
            if (closing || dialog != null) return;
            if (stop != null)
            {
                status.Text = T("MP4 wird gespeichert …", "Saving MP4 …");
                record.Enabled = false;
                stop.Set();
                return;
            }

            CapturePlan plan = null;
            string path = null;
            try
            {
                plan = new CapturePlan(preferences);
                string folder = Path.GetFullPath(preferences.Folder);
                Directory.CreateDirectory(folder);
                path = Path.Combine(folder, "SmartByMarco_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss-fff") +
                    "_" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".mp4");
                preview.Render(plan);
                bool layered = ExcludedForm.Exclude(Handle) && (!preview.Visible || preview.CanExclude);
                withheld = !layered;
                if (withheld)
                {
                    preview.Hide();
                    Hide();
                    tray = new NotifyIcon
                    {
                        Icon = SystemIcons.Application,
                        Text = T("Aufnahme stoppen (Doppelklick)", "Stop recording (double-click)"),
                        Visible = true
                    };
                    tray.DoubleClick += delegate { ToggleRecording(); };
                }
                Native.DwmFlush();

                stop = new ManualResetEvent(false);
                var token = stop;
                settings.Enabled = language.Enabled = false;
                record.Text = T("■  Stopp", "■  Stop");
                status.Text = T("Aufnahme startet …", "Starting recording …");
                clock.Text = "00:00";
                lastFile = null;
                await Task.Run(() => Recording.Run(plan, path, token, delegate
                {
                    BeginInvoke((Action)delegate
                    {
                        if (token.WaitOne(0)) return;
                        status.Text = plan.Output.Width + " × " + plan.Output.Height + "   ·   " + (plan.Hevc ? "H.265" : "H.264") + (plan.HasAudio ? " + AAC" : "");
                        elapsed.Restart();
                        ticker.Start();
                    });
                }));
                lastFile = path;
            }
            catch (Exception ex)
            {
                if (path != null && File.Exists(path)) lastFile = path;
                string detail = ex is AudioCaptureException
                    ? T("Audioaufnahme fehlgeschlagen. Prüfe das Gerät und den Mikrofonzugriff in Windows oder wähle eine andere Audioquelle.",
                        "Audio capture failed. Check the device and Windows microphone access or choose another audio source.")
                    : preferences.Hevc ?
                    T("H.265-Aufnahme fehlgeschlagen. Prüfe den Windows-HEVC-Encoder oder wähle H.264.",
                    "H.265 recording failed. Check the Windows HEVC encoder or select H.264.") :
                    T("Aufnahme fehlgeschlagen.", "Recording failed.");
                RestoreToolbar();
                Error(ex, detail);
            }
            finally
            {
                if (plan != null) plan.Dispose();
                if (stop != null) stop.Dispose();
                stop = null;
                RestoreToolbar();
                ticker.Stop();
                elapsed.Stop();
                record.Enabled = settings.Enabled = language.Enabled = true;
                if (closing) Close();
                else { preview.Hide(); UpdateText(); }
            }
        }

        void RestoreToolbar()
        {
            if (tray != null)
            {
                tray.Visible = false;
                tray.Dispose();
                tray = null;
            }
            if (!withheld) return;
            withheld = false;
            Show();
        }

        void Error(Exception ex, string text)
        {
            MessageBox.Show(this, text + Environment.NewLine + Environment.NewLine + ex.Message,
                Program.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr window, int id, int modifiers, int key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr window, int id);
    }
}
