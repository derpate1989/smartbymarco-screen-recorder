using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SmartByMarco
{
    class DarkDialog : Form
    {
        readonly Label caption;
        internal DarkDialog(string title, Size size, string closeLabel)
        {
            Text = title;
            Font = new Font("Segoe UI", 9);
            BackColor = Theme.Canvas;
            ForeColor = Theme.Text;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            TopMost = true;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = size;

            caption = Theme.Label(title, 1, 1, size.Width - 39, 32);
            caption.BackColor = Theme.Field;
            caption.Padding = new Padding(12, 0, 0, 0);
            caption.MouseDown += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                ReleaseCapture();
                SendMessage(Handle, 0x00A1, (IntPtr)2, IntPtr.Zero);
            };
            Controls.Add(caption);

            var close = Theme.Button("×", size.Width - 36, 4, 30, 25);
            close.AccessibleName = closeLabel;
            close.TabStop = false;
            close.FlatAppearance.MouseOverBackColor = Theme.Red;
            close.DialogResult = DialogResult.Cancel;
            close.Click += delegate { Close(); };
            Controls.Add(close);
            close.BringToFront();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var title = new SolidBrush(Theme.Field))
                e.Graphics.FillRectangle(title, 0, 0, ClientSize.Width, caption.Bottom);
            using (var border = new Pen(Theme.Field))
                e.Graphics.DrawRectangle(border, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        }

        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);
    }

    sealed class HelpWindow : DarkDialog
    {
        readonly bool german;

        internal HelpWindow(bool german)
            : base(Program.T(german, "Hilfe · SmartByMarco", "Help · SmartByMarco"),
                  new Size(530, 553), Program.T(german, "Schließen", "Close"))
        {
            this.german = german;
            AddTopic(49, T("Aufnahme starten und stoppen", "Start and stop a recording"),
                T("Klicke in der Bedienleiste auf Aufnahme oder Stopp. Alternativ drücke Strg+Umschalt+F9. Die MP4 wird nach dem Stopp gespeichert.",
                  "Click Record or Stop in the toolbar, or press Ctrl+Shift+F9. The MP4 is saved after you stop."));
            AddTopic(124, T("Bildschirm und Ausschnitt wählen", "Choose a display and capture area"),
                T("Wähle den Bildschirm und den gewünschten Bereich. Mit Benutzerdefiniert lassen sich z. B. 1920 × 1080 Pixel zentrieren oder über X und Y positionieren.",
                  "Select the display and capture area. Under Custom, you can center a 1920 × 1080 area, for example, or position it using X and Y."));
            AddTopic(199, T("Ausgabegröße und Format", "Output size and format"),
                T("100 % übernimmt die Größe des gewählten Ausschnitts. Kleinere Werte verkleinern die Ausgabe proportional. H.264 wird von mehr Abspielgeräten unterstützt.",
                  "100% uses the selected area's size. Lower percentages scale it proportionally. H.264 is supported by more playback devices."));
            AddTopic(274, T("Vorschau und Wasserzeichen", "Preview and watermark"),
                T("Beim Einstellen zeigt ein roter Rahmen den Ausschnitt. Wähle eine PNG-Datei und stelle Position und Breite ein. Das Wasserzeichen erscheint schwach in der Vorschau.",
                  "While you adjust the area, a red border shows the crop. Choose a PNG and set its position and width. The preview shows the watermark faintly."));
            AddTopic(349, T("Ton aufnehmen", "Record audio"),
                T("Wähle unter Audioquelle ein Mikrofon, auch per Bluetooth, oder ein Ausgabegerät für Systemton. Die MP4 enthält dann eine AAC-Tonspur.",
                  "Under Audio source, choose a microphone, including a Bluetooth mic, or a playback device for system audio. The MP4 then includes an AAC audio track."));
            AddTopic(424, T("Datei wiederfinden", "Find your recording"),
                T("Standardmäßig speichert der Recorder im Ordner Videos. Nach dem Stopp kannst du unten in der Bedienleiste auf den Dateinamen klicken, um die Datei im Explorer zu markieren.",
                  "Recordings go to your Videos folder by default. After stopping, click the filename at the bottom of the toolbar to select the file in Explorer."));

            var done = Theme.Button(T("Schließen", "Close"), 393, 502, 115, 34, true);
            done.DialogResult = DialogResult.Cancel;
            CancelButton = AcceptButton = done;
            Controls.Add(done);
            ActiveControl = done;
        }

        string T(string de, string en) { return Program.T(german, de, en); }

        void AddTopic(int y, string heading, string body)
        {
            var title = Theme.Label(heading, 21, y, 485, 21);
            title.Font = new Font("Segoe UI Semibold", 10);
            var description = Theme.Label(body, 21, y + 23, 485, 45);
            description.ForeColor = Theme.Muted;
            description.TextAlign = ContentAlignment.TopLeft;
            Controls.Add(title);
            Controls.Add(description);
        }
    }
}
