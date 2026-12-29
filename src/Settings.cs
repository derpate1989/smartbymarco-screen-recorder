using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace SmartByMarco
{
    sealed class SettingsWindow : DarkDialog
    {
        readonly bool german;
        readonly ComboBox monitor, mode, codec, position, audio;
        List<AudioSource> audioSources;
        readonly NumericUpDown scale, width, height, x, y, markSize;
        readonly CheckBox center, cursor;
        readonly TextBox folder, watermark;
        readonly Label areaInfo, livePreviewLabel, widthLabel, heightLabel, xLabel, yLabel;
        readonly Screen[] screens;
        readonly Timer debounce = new Timer { Interval = 130 };
        readonly Action<Preferences> preview;
        readonly Bitmap coffeeBadge;

        internal SettingsWindow(Preferences settings, Action<Preferences> preview)
            : base(Program.T(settings.German, "Einstellungen · SmartByMarco", "Settings · SmartByMarco"),
                  new Size(544, 619), Program.T(settings.German, "Schließen", "Close"))
        {
            this.preview = preview;
            german = settings.German;

            AddLabel(T("Aufnahme", "Capture"), 20, 45, 260, 26).Font = new Font("Segoe UI Semibold", 13);
            livePreviewLabel = AddLabel(T("Live-Vorschau am Bildschirm", "Live preview on the display"), 285, 47, 237, 25);
            livePreviewLabel.ForeColor = Theme.Muted;
            livePreviewLabel.TextAlign = ContentAlignment.MiddleRight;
            Row(T("Bildschirm", "Display"), 83);
            screens = Screen.AllScreens;
            var displayNames = Array.ConvertAll(screens, s => s.DeviceName.TrimStart((char)92, '.') + "  ·  " +
                s.Bounds.Width + " × " + s.Bounds.Height + (s.Primary ? T("  (Hauptbildschirm)", "  (Primary)") : ""));
            int display = Array.FindIndex(screens, s => s.DeviceName == settings.Monitor);
            if (display < 0) display = Array.FindIndex(screens, s => s.Primary);
            monitor = Combo(166, 83, 356, display, displayNames);
            Row(T("Aufnahmebereich", "Capture area"), 117);
            mode = Combo(166, 117, 356, settings.Mode, T("Ganzer Bildschirm", "Full display"),
                T("16:9 · zentriert", "16:9 · centered"), T("21:9 · zentriert", "21:9 · centered"),
                T("Benutzerdefiniert", "Custom"));
            widthLabel = AddLabel(T("Breite", "Width"), 166, 153, 43, 26);
            width = Number(211, 153, 67, 2, 32768, settings.Width, 2);
            heightLabel = AddLabel(T("Höhe", "Height"), 292, 153, 45, 26);
            height = Number(337, 153, 67, 2, 32768, settings.Height, 2);
            center = Check(T("Zentrieren", "Center"), 416, 151, 110, settings.Center);
            xLabel = AddLabel("X", 166, 184, 20, 26);
            x = Number(186, 184, 74, 0, 32768, settings.X, 1);
            yLabel = AddLabel("Y", 277, 184, 20, 26);
            y = Number(297, 184, 74, 0, 32768, settings.Y, 1);

            Row(T("Ausgabegröße", "Output scale"), 223);
            scale = Number(166, 223, 67, 10, 100, settings.Scale, 5);
            AddLabel("%", 239, 223, 24, 26);
            areaInfo = AddLabel("", 272, 222, 251, 26);
            areaInfo.ForeColor = Theme.Muted;
            Row(T("Videoformat", "Video format"), 257);
            codec = Combo(166, 257, 165, settings.Hevc ? 1 : 0, "MP4 · H.264 (AVC)", "MP4 · H.265 (HEVC)");
            cursor = Check(T("Mauszeiger aufnehmen", "Record mouse pointer"), 344, 257, 178, settings.Cursor);
            Row(T("Speicherordner", "Save folder"), 291);
            folder = Field(166, 291, 316, settings.Folder);
            var pickFolder = AddButton("…", 488, 289, 34, 27);
            pickFolder.AccessibleName = T("Ordner wählen", "Choose folder");
            pickFolder.Click += delegate
            {
                using (var picker = new FolderBrowserDialog())
                {
                    picker.Description = T("Speicherordner für Aufnahmen", "Recording folder");
                    if (Directory.Exists(folder.Text)) picker.SelectedPath = folder.Text;
                    if (picker.ShowDialog(this) == DialogResult.OK) folder.Text = picker.SelectedPath;
                }
            };

            Row(T("Audioquelle", "Audio source"), 325);
            audio = Combo(166, 325, 356, 0, T("Ohne Ton", "No audio"));
            audio.AccessibleName = T("Audioquelle", "Audio source");
            LoadAudioChoices(settings.AudioDevice, settings.AudioLoopback);
            audio.DropDown += delegate
            {
                string id;
                bool loopback;
                SelectedAudio(out id, out loopback);
                LoadAudioChoices(id, loopback);
            };

            Controls.Add(new Panel { BackColor = Theme.Field, Location = new Point(20, 370), Size = new Size(502, 1) });
            AddLabel(T("Wasserzeichen", "Watermark"), 20, 381, 340, 27).Font = new Font("Segoe UI Semibold", 13);
            Row(T("PNG-Datei", "PNG file"), 420);
            watermark = Field(166, 420, 274, settings.Watermark);
            var pickMark = AddButton("…", 446, 418, 34, 27);
            pickMark.AccessibleName = T("PNG wählen", "Choose PNG");
            var clearMark = AddButton("×", 488, 418, 34, 27);
            clearMark.AccessibleName = T("Wasserzeichen entfernen", "Remove watermark");
            pickMark.Click += delegate
            {
                using (var picker = new OpenFileDialog { Filter = "PNG (*.png)|*.png", CheckFileExists = true })
                    if (picker.ShowDialog(this) == DialogResult.OK) watermark.Text = picker.FileName;
            };
            clearMark.Click += delegate { watermark.Clear(); };
            Row(T("Position und Breite", "Position and width"), 454);
            position = Combo(166, 454, 217, settings.WatermarkPosition,
                T("Oben links", "Top left"), T("Oben mittig", "Top center"), T("Oben rechts", "Top right"),
                T("Mittig links", "Middle left"), T("Zentriert", "Center"), T("Mittig rechts", "Middle right"),
                T("Unten links", "Bottom left"), T("Unten mittig", "Bottom center"), T("Unten rechts", "Bottom right"));
            markSize = Number(397, 454, 66, 1, 100, settings.WatermarkSize, 1);
            AddLabel("%", 470, 454, 24, 26);

            Controls.Add(new Panel { BackColor = Theme.Field, Location = new Point(20, 504), Size = new Size(502, 1) });
            AddLabel("Version " + Program.Version, 20, 522, 195, 21).ForeColor = Theme.Muted;
            var link = new LinkLabel
            {
                Text = T("Erstellt von SmartByMarco", "Created by SmartByMarco"), AutoSize = true,
                Location = new Point(20, 550), LinkColor = Color.FromArgb(244, 156, 162),
                VisitedLinkColor = Color.FromArgb(244, 156, 162), ActiveLinkColor = Color.White
            };
            link.LinkClicked += delegate { OpenLink(Program.Website); };
            Controls.Add(link);
            using (var stream = typeof(SettingsWindow).Assembly.GetManifestResourceStream("SupportButton.png"))
            using (var image = Image.FromStream(stream))
                coffeeBadge = new Bitmap(image);
            var support = AddButton("", 355, 519, 167, 46);
            support.BackColor = Theme.Canvas;
            support.FlatAppearance.MouseOverBackColor = Theme.Field;
            support.BackgroundImage = coffeeBadge;
            support.BackgroundImageLayout = ImageLayout.Zoom;
            support.AccessibleName = T("SmartByMarco auf Buy Me a Coffee unterstützen", "Support SmartByMarco on Buy Me a Coffee");
            support.Click += delegate { OpenLink(Program.SupportWebsite); };

            var help = AddButton(T("Hilfe", "Help"), 20, 571, 88, 34);
            help.Click += delegate
            {
                using (var guide = new HelpWindow(german))
                    guide.ShowDialog(this);
            };
            var cancel = AddButton(T("Abbrechen", "Cancel"), 288, 571, 110, 34);
            cancel.DialogResult = DialogResult.Cancel;
            CancelButton = cancel;
            var save = AddButton(T("Speichern", "Save"), 406, 571, 116, 34, true);
            save.Click += delegate
            {
                try
                {
                    Preferences p = Current();
                    if (String.IsNullOrWhiteSpace(p.Folder))
                        throw new ArgumentException(T("Bitte einen Speicherordner wählen.", "Select a save folder."));
                    Path.GetFullPath(p.Folder);
                    using (var plan = new CapturePlan(p))
                    {
                        if (plan.Output.Width < 16 || plan.Output.Height < 16)
                            throw new ArgumentException(T("Die Ausgabe muss mindestens 16 × 16 Pixel groß sein.",
                                "Output must be at least 16 × 16 pixels."));
                    }
                    DialogResult = DialogResult.OK;
                    Close();
                }
                catch (Exception ex) { ShowError(ex.Message); }
            };
            AcceptButton = save;

            foreach (var list in new[] { monitor, mode, position })
                list.SelectedIndexChanged += delegate { Changed(); };
            foreach (var number in new[] { scale, width, height, x, y, markSize })
                number.ValueChanged += delegate { Changed(); };
            center.CheckedChanged += delegate { Changed(); };
            watermark.TextChanged += delegate { Changed(); };
            debounce.Tick += delegate { debounce.Stop(); this.preview(Current()); };

            UpdateArea();
        }

        string T(string de, string en) { return Program.T(german, de, en); }

        void Changed()
        {
            UpdateArea();
            debounce.Stop();
            debounce.Start();
        }

        void UpdateArea()
        {
            bool custom = mode.SelectedIndex == 3;
            width.Visible = height.Visible = center.Visible = widthLabel.Visible = heightLabel.Visible = custom;
            x.Visible = y.Visible = xLabel.Visible = yLabel.Visible = custom && !center.Checked;
            var planSettings = Current();
            planSettings.Watermark = "";
            using (var plan = new CapturePlan(planSettings))
            {
                livePreviewLabel.Visible = plan.Source != plan.Monitor || !String.IsNullOrWhiteSpace(watermark.Text);
                areaInfo.Text = plan.Source.Width + " × " + plan.Source.Height + "  →  " + plan.Output.Width + " × " + plan.Output.Height + " px";
            }
        }

        internal Preferences Current()
        {
            string audioId;
            bool loopback;
            SelectedAudio(out audioId, out loopback);
            return new Preferences
            {
                German = german, AudioDevice = audioId, AudioLoopback = loopback,
                Monitor = screens[monitor.SelectedIndex].DeviceName,
                Mode = mode.SelectedIndex, Scale = (int)scale.Value, Width = (int)width.Value,
                Height = (int)height.Value, Center = center.Checked, X = (int)x.Value, Y = (int)y.Value,
                Hevc = codec.SelectedIndex == 1, Cursor = cursor.Checked, Folder = folder.Text.Trim(),
                Watermark = watermark.Text.Trim(), WatermarkSize = (int)markSize.Value, WatermarkPosition = position.SelectedIndex
            };
        }

        void LoadAudioChoices(string selectedId, bool loopback)
        {
            try { audioSources = AudioSource.List(); }
            catch (System.Runtime.InteropServices.COMException) { audioSources = new List<AudioSource>(); }

            audio.BeginUpdate();
            try
            {
                audio.Items.Clear();
                audio.Items.Add(T("Ohne Ton", "No audio"));
                foreach (var source in audioSources)
                    audio.Items.Add((source.Loopback ? T("Systemton", "System audio") : T("Mikrofon", "Microphone"))
                        + " · " + (source.Name ?? T("Audiogerät", "Audio device")));

                int selected = audioSources.FindIndex(source => source.Id == selectedId && source.Loopback == loopback);
                if (selected < 0 && !String.IsNullOrEmpty(selectedId))
                {
                    audio.Items.Add(T("Gewählte Quelle nicht verfügbar", "Selected source unavailable"));
                    savedAudioDevice = selectedId;
                    savedAudioLoopback = loopback;
                    audio.SelectedIndex = audio.Items.Count - 1;
                }
                else audio.SelectedIndex = selected + 1;
            }
            finally { audio.EndUpdate(); }
        }

        string savedAudioDevice;
        bool savedAudioLoopback;

        void SelectedAudio(out string id, out bool loopback)
        {
            id = "";
            loopback = false;
            int index = audio.SelectedIndex - 1;
            if (index < 0) return;
            if (index >= audioSources.Count)
            {
                id = savedAudioDevice;
                loopback = savedAudioLoopback;
                return;
            }
            id = audioSources[index].Id;
            loopback = audioSources[index].Loopback;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                debounce.Dispose();
                if (coffeeBadge != null) coffeeBadge.Dispose();
            }
            base.Dispose(disposing);
        }

        void OpenLink(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception ex) { ShowError(ex.Message); }
        }

        void ShowError(string reason)
        {
            MessageBox.Show(this, reason, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        void Row(string text, int y) { AddLabel(text, 20, y, 142, 25); }

        Label AddLabel(string text, int x, int y, int width, int height)
        {
            Label label = Theme.Label(text, x, y, width, height);
            Controls.Add(label);
            return label;
        }

        Button AddButton(string text, int x, int y, int width, int height, bool accent = false)
        {
            Button button = Theme.Button(text, x, y, width, height, accent);
            Controls.Add(button);
            return button;
        }

        ComboBox Combo(int x, int y, int width, int selected, params string[] choices)
        {
            var box = new ComboBox
            {
                BackColor = Theme.Field, ForeColor = Theme.Text, FlatStyle = FlatStyle.Flat,
                DropDownStyle = ComboBoxStyle.DropDownList, DrawMode = DrawMode.OwnerDrawFixed,
                Location = new Point(x, y), Width = width
            };
            box.DrawItem += delegate(object sender, DrawItemEventArgs e)
            {
                bool dropDownItem = (e.State & DrawItemState.ComboBoxEdit) == 0;
                bool highlighted = (e.State & DrawItemState.Selected) != 0;
                using (var background = new SolidBrush(dropDownItem && highlighted ? Color.FromArgb(68, 70, 82) : Theme.Field))
                    e.Graphics.FillRectangle(background, e.Bounds);
                if (e.Index >= 0)
                    TextRenderer.DrawText(e.Graphics, box.GetItemText(box.Items[e.Index]), e.Font, e.Bounds,
                        Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            };
            box.Items.AddRange(choices);
            box.SelectedIndex = CapturePlan.Clamp(selected, 0, choices.Length - 1);
            Controls.Add(box);
            return box;
        }

        NumericUpDown Number(int x, int y, int width, int min, int max, int value, int step)
        {
            var number = new NumericUpDown
            {
                BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Field, ForeColor = Theme.Text,
                Location = new Point(x, y), Width = width, Minimum = min, Maximum = max,
                Value = CapturePlan.Clamp(value, min, max), Increment = step
            };
            Controls.Add(number);
            return number;
        }

        CheckBox Check(string text, int x, int y, int width, bool value)
        {
            var check = new CheckBox
            {
                Text = text, Location = new Point(x, y), Size = new Size(width, 25), Checked = value,
                ForeColor = Theme.Text
            };
            Controls.Add(check);
            return check;
        }

        TextBox Field(int x, int y, int width, string text)
        {
            var input = new TextBox
            {
                BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Field, ForeColor = Theme.Text,
                Location = new Point(x, y), Width = width, Text = text
            };
            Controls.Add(input);
            return input;
        }
    }
}
