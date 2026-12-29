using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Xml.Serialization;

[assembly: System.Reflection.AssemblyTitle("SmartByMarco - Lightweigt Screen Recorder")]
[assembly: System.Reflection.AssemblyProduct("SmartByMarco - Lightweigt Screen Recorder")]
[assembly: System.Reflection.AssemblyCompany("SmartByMarco")]
[assembly: System.Reflection.AssemblyCopyright("SmartByMarco")]
[assembly: System.Reflection.AssemblyVersion("1.0.3.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.0.3.0")]

namespace SmartByMarco
{
    static class Program
    {
        internal const string Name = "SmartByMarco - Lightweigt Screen Recorder";
        internal const string Version = "1.0.3";
        internal const string Website = "https://smartbymarco.de/";
        internal const string SupportWebsite = "https://buymeacoffee.com/smartbymarco";

        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var toolbar = new Toolbar(Preferences.Load()))
                Application.Run(toolbar);
        }

        internal static string T(bool german, string de, string en) { return german ? de : en; }
    }

    public sealed class Preferences
    {
        public bool German = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de";
        public string Monitor = "";
        public int Mode;
        public int Scale = 100;
        public int Width = 1920;
        public int Height = 1080;
        public bool Center = true;
        public int X;
        public int Y;
        public bool Hevc;
        public bool Cursor = true;
        public string AudioDevice = "";
        public bool AudioLoopback;
        public string Folder = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
        public string Watermark = "";
        public int WatermarkSize = 15;
        public int WatermarkPosition = 8;

        internal Preferences Copy() { return (Preferences)MemberwiseClone(); }

        static string SettingsFile
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "SmartByMarco", "ScreenRecorder", "settings.xml");
            }
        }

        internal static Preferences Load()
        {
            try
            {
                using (var file = File.OpenRead(SettingsFile))
                    return (Preferences)new XmlSerializer(typeof(Preferences)).Deserialize(file);
            }
            catch (Exception ex)
            {
                if (!(ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException)) throw;
                return new Preferences();
            }
        }

        internal void Save()
        {
            string path = SettingsFile;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var file = File.Create(temporary))
                    new XmlSerializer(typeof(Preferences)).Serialize(file, this);
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }
    }

    sealed class CapturePlan : IDisposable
    {
        internal readonly Rectangle Monitor;
        internal readonly Rectangle Source;
        internal readonly Size Output;
        internal readonly bool Hevc;
        internal readonly bool Cursor;
        internal readonly Bitmap Mark;
        internal readonly string AudioDevice;
        internal readonly bool AudioLoopback;
        internal bool HasAudio { get { return !String.IsNullOrEmpty(AudioDevice); } }
        readonly int markPercent;
        readonly int markPosition;

        internal CapturePlan(Preferences p)
        {
            Screen screen = Array.Find(Screen.AllScreens, s => s.DeviceName == p.Monitor) ?? Screen.PrimaryScreen;
            Monitor = screen.Bounds;
            Hevc = p.Hevc;
            Cursor = p.Cursor;
            AudioDevice = p.AudioDevice;
            AudioLoopback = p.AudioLoopback;
            int width = Monitor.Width, height = Monitor.Height;
            if (p.Mode == 1 || p.Mode == 2)
            {
                int ratio = p.Mode == 1 ? 16 : 21;
                width = Math.Min(width, height * ratio / 9);
                height = Math.Min(height, width * 9 / ratio);
            }
            if (p.Mode == 3)
            {
                width = Math.Min(width, Math.Max(2, p.Width));
                height = Math.Min(height, Math.Max(2, p.Height));
            }
            width &= ~1;
            height &= ~1;
            int x = (Monitor.Width - width) / 2, y = (Monitor.Height - height) / 2;
            if (p.Mode == 3 && !p.Center)
            {
                x = Clamp(p.X, 0, Monitor.Width - width);
                y = Clamp(p.Y, 0, Monitor.Height - height);
            }
            Source = new Rectangle(Monitor.Left + x, Monitor.Top + y, width, height);
            int scale = Clamp(p.Scale, 10, 100);
            Output = new Size(Math.Max(2, (width * scale / 100) & ~1),
                              Math.Max(2, (height * scale / 100) & ~1));
            markPercent = Clamp(p.WatermarkSize, 1, 100);
            markPosition = Clamp(p.WatermarkPosition, 0, 8);
            if (!String.IsNullOrWhiteSpace(p.Watermark))
            {
                using (var file = Image.FromFile(p.Watermark))
                {
                    if (file.RawFormat.Guid != System.Drawing.Imaging.ImageFormat.Png.Guid)
                        throw new ArgumentException(Program.T(p.German, "Bitte eine PNG-Datei wählen.", "Select a PNG file."));
                    Mark = new Bitmap(file);
                }
            }
        }

        internal Rectangle MarkBounds(Size canvas)
        {
            int pad = Math.Min(canvas.Width, canvas.Height) / 50;
            double scale = Math.Min(canvas.Width * markPercent / 100.0 / Mark.Width,
                                    (canvas.Height - 2 * pad) / (double)Mark.Height);
            int width = Math.Min(canvas.Width, Math.Max(1, (int)Math.Round(Mark.Width * scale)));
            int height = Math.Max(1, (int)Math.Round(Mark.Height * scale));
            int padX = Math.Min(pad, (canvas.Width - width) / 2);
            int x = markPosition % 3 == 0 ? padX : markPosition % 3 == 1
                ? (canvas.Width - width) / 2 : canvas.Width - width - padX;
            int y = markPosition / 3 == 0 ? pad : markPosition / 3 == 1
                ? (canvas.Height - height) / 2 : canvas.Height - height - pad;
            return new Rectangle(x, y, width, height);
        }

        internal static int Clamp(int value, int min, int max) { return Math.Min(max, Math.Max(min, value)); }
        public void Dispose() { if (Mark != null) Mark.Dispose(); }
    }

    sealed class ExcludedForm : Form
    {
        internal static bool Modern { get { return Environment.OSVersion.Version.Build >= 19041; } }
        internal static bool Exclude(IntPtr hwnd)
        {
            return Modern && Native.SetWindowDisplayAffinity(hwnd, 0x11);
        }
    }
}
