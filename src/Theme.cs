using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace TotpTray
{
    internal static class Native
    {
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint affinity);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr handle);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hWnd, int attribute, ref int value, int size);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] private static extern int SetWindowTheme(IntPtr hWnd, string app, string ids);
        public const uint ExcludeFromCapture = 0x11; // Windows 10 2004+

        // Versões antigas do Windows recusam o atributo e a janela fica com o visual padrão.
        public static void RoundCorners(IntPtr hWnd) { SetAttribute(hWnd, 33, 2); }
        public static void DarkTitle(IntPtr hWnd, bool dark) { SetAttribute(hWnd, 20, dark ? 1 : 0); }
        public static void DarkScrollBar(IntPtr hWnd, bool dark) { SetWindowTheme(hWnd, dark ? "DarkMode_Explorer" : "Explorer", null); }

        private static void SetAttribute(IntPtr hWnd, int attribute, int value)
        {
            DwmSetWindowAttribute(hWnd, attribute, ref value, sizeof(int));
        }
    }

    internal class Palette
    {
        public Color Sheet, Raised, Line, Ink, Muted, Active, OnActive, Red;

        public static readonly Palette Light = new Palette
        {
            Sheet = Rgb(0xFDFDFD), Raised = Rgb(0xF0F0F2), Line = Rgb(0xDADADD), Ink = Rgb(0x1D1D1F),
            Muted = Rgb(0x64646A), Active = Rgb(0x2563EB), OnActive = Rgb(0xFFFFFF), Red = Rgb(0xB42318)
        };
        public static readonly Palette Dark = new Palette
        {
            Sheet = Rgb(0x1E1E20), Raised = Rgb(0x2C2C2F), Line = Rgb(0x46464A), Ink = Rgb(0xF5F5F7),
            Muted = Rgb(0xA9A9AF), Active = Rgb(0x8AB0FF), OnActive = Rgb(0x10182B), Red = Rgb(0xFF8F85)
        };

        private static Color Rgb(int value) { return Color.FromArgb(255, Color.FromArgb(value)); }
    }

    internal static class Ui
    {
        private static Palette forced;
        public static Palette Colors { get; private set; }
        public static bool IsDark { get { return Colors == Palette.Dark; } }

        private static readonly float Scale = ReadScale();
        static Ui() { Refresh(); }

        private static float ReadScale()
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) return g.DpiX / 96f;
        }
        public static int S(int value) { return (int)Math.Round(value * Scale); }

        /// <summary>Segue o tema de aplicativos do Windows.</summary>
        public static void Refresh()
        {
            object light = Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1);
            Colors = forced ?? (light is int && (int)light == 0 ? Palette.Dark : Palette.Light);
        }

        public static void Force(Palette palette) { forced = palette; Refresh(); }

        public static GraphicsPath Rounded(Rectangle r, int radius)
        {
            int d = radius * 2;
            GraphicsPath path = new GraphicsPath();
            path.AddArc(r.Left, r.Top, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void FillRounded(Graphics g, Color color, Rectangle r, int radius)
        {
            SmoothingMode before = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Brush brush = new SolidBrush(color))
            using (GraphicsPath path = Rounded(r, radius)) g.FillPath(brush, path);
            g.SmoothingMode = before;
        }
    }

    internal class ThemedMenu : ContextMenuStrip
    {
        public ThemedMenu()
        {
            Font = new Font("Segoe UI", 9f);
            ShowImageMargin = false;
        }

        protected override void OnOpening(System.ComponentModel.CancelEventArgs e)
        {
            Ui.Refresh();
            Renderer = new ToolStripProfessionalRenderer(new MenuColors()) { RoundedEdges = false };
            BackColor = Ui.Colors.Sheet;
            foreach (ToolStripItem item in Items) item.ForeColor = Ui.Colors.Ink;
            Native.RoundCorners(Handle);
            base.OnOpening(e);
        }

        private class MenuColors : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground { get { return Ui.Colors.Sheet; } }
            public override Color MenuBorder { get { return Ui.Colors.Line; } }
            public override Color MenuItemBorder { get { return Ui.Colors.Raised; } }
            public override Color MenuItemSelected { get { return Ui.Colors.Raised; } }
            public override Color SeparatorDark { get { return Ui.Colors.Line; } }
            public override Color SeparatorLight { get { return Ui.Colors.Sheet; } }
        }
    }
}
