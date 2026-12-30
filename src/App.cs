using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace TotpTray
{
    internal static class Native
    {
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint affinity);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr handle);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
        public const uint ExcludeFromCapture = 0x11; // Windows 10 2004+
    }

    internal static class Ui
    {
        public static readonly Color Back = Color.FromArgb(32, 33, 36);
        public static readonly Color RowHover = Color.FromArgb(48, 50, 54);
        public static readonly Color TextColor = Color.FromArgb(232, 234, 237);
        public static readonly Color Muted = Color.FromArgb(154, 160, 166);
        public static readonly Color Accent = Color.FromArgb(138, 180, 248);
        public static readonly Color Warn = Color.FromArgb(242, 139, 130);

        private static readonly float Scale = ReadScale();
        private static float ReadScale()
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) return g.DpiX / 96f;
        }
        public static int S(int value) { return (int)Math.Round(value * Scale); }
    }

    /// <summary>Lista de contas desenhada à mão: nome, código e segundos restantes.</summary>
    internal class CodeList : Control
    {
        private static readonly Font NameFont = new Font("Segoe UI", 9f);
        private static readonly Font CodeFont = new Font("Consolas", 16f, FontStyle.Bold);
        private static readonly Font StarFont = new Font("Segoe UI Symbol", 11f);

        private List<Account> items = new List<Account>();
        private int hover = -1;
        private Account copied;
        private DateTime copiedUntil;

        public bool Interactive;
        public event Action<Account> CopyRequested;
        public event Action<Account> FavoriteToggled;
        public event Action<Account, Point> MenuRequested;

        public static int RowHeight { get { return Ui.S(58); } }
        private static int StarWidth { get { return Ui.S(36); } }

        public CodeList()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                   | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Ui.Back;
        }

        public void SetItems(IEnumerable<Account> accounts)
        {
            items = accounts.ToList();
            hover = -1;
            Height = Math.Max(1, items.Count) * RowHeight;
            Invalidate();
        }

        public void ShowCopied(Account account)
        {
            copied = account;
            copiedUntil = DateTime.UtcNow.AddSeconds(2);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis
                | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
            int pad = Ui.S(12);
            if (items.Count == 0)
            {
                TextRenderer.DrawText(e.Graphics, Interactive ? "Nenhuma conta cadastrada" : "Sem favoritas. Clique para abrir.",
                    NameFont, ClientRectangle, Ui.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }

            long now = Totp.UnixNow();
            for (int i = 0; i < items.Count; i++)
            {
                Account a = items[i];
                int top = i * RowHeight;
                if (Interactive && i == hover)
                    using (Brush b = new SolidBrush(Ui.RowHover))
                        e.Graphics.FillRectangle(b, 0, top, Width, RowHeight);

                int right = Width - pad - (Interactive ? StarWidth : 0);
                int left = Totp.SecondsLeft(a.Period, now);
                Color codeColor = left <= 5 ? Ui.Warn : Ui.Accent;
                bool justCopied = a == copied && DateTime.UtcNow < copiedUntil;

                TextRenderer.DrawText(e.Graphics, justCopied ? "Copiado (limpa em 30s)" : a.Name, NameFont,
                    new Rectangle(pad, top + Ui.S(6), right - pad, Ui.S(18)), justCopied ? Ui.Accent : Ui.Muted, flags);
                TextRenderer.DrawText(e.Graphics, Totp.Pretty(Totp.Code(a, now)), CodeFont,
                    new Rectangle(pad, top + Ui.S(24), right - pad - Ui.S(34), Ui.S(30)), codeColor, flags);
                TextRenderer.DrawText(e.Graphics, left + "s", NameFont,
                    new Rectangle(right - Ui.S(34), top + Ui.S(24), Ui.S(34), Ui.S(30)), codeColor,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

                if (Interactive)
                    TextRenderer.DrawText(e.Graphics, a.Favorite ? "\u2605" : "\u2606", StarFont,
                        new Rectangle(Width - StarWidth - pad / 2, top, StarWidth, RowHeight),
                        a.Favorite ? Ui.Accent : Ui.Muted,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }

        private int IndexAt(int y)
        {
            int index = y / RowHeight;
            return y >= 0 && index < items.Count ? index : -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int index = IndexAt(e.Y);
            if (index != hover) { hover = index; Invalidate(); }
            Cursor = Interactive && index >= 0 ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hover = -1;
            Invalidate();
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            int index = IndexAt(e.Y);
            if (!Interactive || index < 0) return;
            Account a = items[index];
            if (e.Button == MouseButtons.Right) { if (MenuRequested != null) MenuRequested(a, e.Location); }
            else if (e.Button != MouseButtons.Left) return;
            else if (e.X >= Width - StarWidth - Ui.S(6)) { if (FavoriteToggled != null) FavoriteToggled(a); }
            else if (CopyRequested != null) CopyRequested(a);
        }
    }

    /// <summary>Janela sem borda, sempre visível e fora de capturas de tela.</summary>
    internal class PopupForm : Form
    {
        private readonly bool activates;

        public PopupForm(bool activates)
        {
            this.activates = activates;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Ui.Back;
            TopMost = true;
        }

        protected override bool ShowWithoutActivation { get { return !activates; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                p.ExStyle |= 0x80;                         // WS_EX_TOOLWINDOW
                if (!activates) p.ExStyle |= 0x08000000;   // WS_EX_NOACTIVATE
                p.ClassStyle |= 0x20000;                   // CS_DROPSHADOW
                return p;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.SetWindowDisplayAffinity(Handle, Native.ExcludeFromCapture);
        }

        public void PlaceNear(Point anchor)
        {
            Rectangle area = Screen.FromPoint(anchor).WorkingArea;
            int gap = Ui.S(8);
            int x = Math.Max(area.Left + gap, Math.Min(anchor.X - Width / 2, area.Right - Width - gap));
            int y = Math.Max(area.Top + gap, Math.Min(anchor.Y - Height - Ui.S(20), area.Bottom - Height - gap));
            Location = new Point(x, y);
        }
    }

    internal class AddForm : Form
    {
        private readonly TextBox name = new TextBox();
        private readonly TextBox secret = new TextBox();
        public Account Result { get; private set; }

        public AddForm()
        {
            Text = "Adicionar conta";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            Font = new Font("Segoe UI", 9f);
            TopMost = true;
            ClientSize = new Size(Ui.S(380), Ui.S(176));

            int x = Ui.S(16), w = Ui.S(348);
            Controls.Add(new Label { Text = "Nome", Left = x, Top = Ui.S(12), Width = w, Height = Ui.S(18) });
            name.SetBounds(x, Ui.S(32), w, Ui.S(24));
            Controls.Add(name);
            Controls.Add(new Label { Text = "Chave em texto ou endereço otpauth://", Left = x, Top = Ui.S(66), Width = w, Height = Ui.S(18) });
            secret.SetBounds(x, Ui.S(86), w, Ui.S(24));
            secret.UseSystemPasswordChar = true;
            Controls.Add(secret);

            Button ok = new Button { Text = "Salvar" };
            ok.SetBounds(Ui.S(188), Ui.S(130), Ui.S(84), Ui.S(30));
            ok.Click += delegate
            {
                try
                {
                    Result = Totp.Parse(name.Text, secret.Text);
                    DialogResult = DialogResult.OK;
                }
                catch (FormatException ex)
                {
                    MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            };
            Button cancel = new Button { Text = "Cancelar", DialogResult = DialogResult.Cancel };
            cancel.SetBounds(Ui.S(280), Ui.S(130), Ui.S(84), Ui.S(30));
            Controls.Add(ok);
            Controls.Add(cancel);
            AcceptButton = ok;
            CancelButton = cancel;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.SetWindowDisplayAffinity(Handle, Native.ExcludeFromCapture);
        }
    }

    internal class TrayContext : ApplicationContext
    {
        private readonly Store store;
        private readonly NotifyIcon tray = new NotifyIcon();
        private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        private readonly PopupForm hoverForm = new PopupForm(false);
        private readonly PopupForm panel = new PopupForm(true);
        private readonly CodeList hoverList = new CodeList();
        private readonly CodeList panelList = new CodeList { Interactive = true };
        private readonly Panel scroll = new Panel { AutoScroll = true };
        private readonly Button add = new Button();
        private Point lastIconPoint;
        private DateTime panelHiddenAt = DateTime.MinValue;
        private string clipboardCode;
        private DateTime clipboardClearAt;
        private bool dialogOpen;

        public PopupForm PanelForm { get { return panel; } }
        public PopupForm HoverForm { get { return hoverForm; } }

        public TrayContext(Store store, bool demo)
        {
            this.store = store;

            hoverForm.Controls.Add(hoverList);
            scroll.Controls.Add(panelList);
            add.Text = "+ Adicionar conta";
            add.FlatStyle = FlatStyle.Flat;
            add.FlatAppearance.BorderSize = 0;
            add.ForeColor = Ui.TextColor;
            add.BackColor = Ui.RowHover;
            add.Font = new Font("Segoe UI", 9f);
            add.Click += delegate { AddAccount(); };
            panel.Controls.Add(scroll);
            panel.Controls.Add(add);
            panel.Deactivate += delegate { if (!dialogOpen) HidePanel(); };
            panel.KeyPreview = true;
            panel.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) HidePanel(); };

            panelList.CopyRequested += Copy;
            panelList.FavoriteToggled += delegate(Account a) { a.Favorite = !a.Favorite; Persist(); };
            panelList.MenuRequested += ShowRowMenu;

            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add("Abrir", null, delegate { ShowPanel(); });
            menu.Items.Add("Adicionar conta...", null, delegate { AddAccount(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Sair", null, delegate { ExitThread(); });

            tray.Icon = DrawIcon();
            tray.ContextMenuStrip = menu;
            tray.MouseMove += OnTrayMouseMove;
            tray.MouseClick += OnTrayClick;
            tray.Visible = true;
            if (demo) tray.ShowBalloonTip(4000, "TotpTray (demo)", "Contas de teste. Nada é gravado em disco.", ToolTipIcon.Info);

            timer.Interval = 200;
            timer.Tick += OnTick;
            timer.Start();
            LayoutForms();
        }

        public void LayoutForms()
        {
            hoverList.SetItems(store.Accounts.Where(a => a.Favorite));
            hoverList.Width = Ui.S(230);
            hoverForm.ClientSize = hoverList.Size;

            int width = Ui.S(300), footer = Ui.S(40);
            panelList.SetItems(store.Accounts);
            int visible = Math.Min(panelList.Height, CodeList.RowHeight * 7);
            bool scrolls = panelList.Height > visible;
            panelList.Width = width - (scrolls ? SystemInformation.VerticalScrollBarWidth : 0);
            scroll.SetBounds(0, 0, width, visible);
            add.SetBounds(0, visible, width, footer);
            panel.ClientSize = new Size(width, visible + footer);
        }

        private void OnTrayMouseMove(object sender, MouseEventArgs e)
        {
            lastIconPoint = Cursor.Position;
            if (panel.Visible || hoverForm.Visible) return;
            hoverForm.PlaceNear(lastIconPoint);
            hoverForm.Show();
        }

        private void OnTrayClick(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) { hoverForm.Hide(); return; }
            // O clique no ícone já fechou o painel por perda de foco: não reabrir.
            if ((DateTime.UtcNow - panelHiddenAt).TotalMilliseconds < 400) return;
            ShowPanel();
        }

        private void ShowPanel()
        {
            hoverForm.Hide();
            LayoutForms();
            panel.PlaceNear(Cursor.Position);
            panel.Show();
            Native.SetForegroundWindow(panel.Handle);
            panel.Activate();
        }

        private void HidePanel()
        {
            if (!panel.Visible) return;
            panel.Hide();
            panelHiddenAt = DateTime.UtcNow;
        }

        private void OnTick(object sender, EventArgs e)
        {
            if (hoverForm.Visible)
            {
                // Sobre o ícone, todo movimento atualiza lastIconPoint. Diferença = o mouse saiu.
                Point p = Cursor.Position;
                if (Math.Abs(p.X - lastIconPoint.X) > 3 || Math.Abs(p.Y - lastIconPoint.Y) > 3) hoverForm.Hide();
                else hoverList.Invalidate();
            }
            if (panel.Visible) panelList.Invalidate();
            if (clipboardCode != null && DateTime.UtcNow >= clipboardClearAt) ClearClipboard();
        }

        private void Copy(Account a)
        {
            string code = Totp.Code(a, Totp.UnixNow());
            DataObject data = new DataObject();
            data.SetText(code);
            // Mantém o código fora do histórico (Win+V) e da nuvem do Windows.
            data.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(new byte[4]));
            data.SetData("CanIncludeInClipboardHistory", new MemoryStream(new byte[4]));
            data.SetData("CanUploadToCloudClipboard", new MemoryStream(new byte[4]));
            try { Clipboard.SetDataObject(data, true, 5, 50); }
            catch (ExternalException)
            {
                tray.ShowBalloonTip(3000, "TotpTray", "Área de transferência ocupada. Tente de novo.", ToolTipIcon.Warning);
                return;
            }
            clipboardCode = code;
            clipboardClearAt = DateTime.UtcNow.AddSeconds(30);
            panelList.ShowCopied(a);
        }

        private void ClearClipboard()
        {
            try
            {
                // Só limpa se ainda for o nosso código.
                if (Clipboard.GetText() == clipboardCode) Clipboard.Clear();
                clipboardCode = null;
            }
            catch (ExternalException) { /* ocupada: tenta no próximo tick */ }
        }

        private void ShowRowMenu(Account a, Point location)
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add("Remover...", null, delegate
            {
                WithDialog(delegate
                {
                    if (MessageBox.Show(panel, "Remover \"" + a.Name + "\"? A chave não pode ser recuperada depois.",
                        "TotpTray", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                    store.Accounts.Remove(a);
                    Persist();
                });
            });
            menu.Show(panelList, location);
        }

        private void AddAccount()
        {
            if (dialogOpen) return;
            WithDialog(delegate
            {
                using (AddForm form = new AddForm())
                {
                    if (form.ShowDialog() != DialogResult.OK) return;
                    store.Accounts.Add(form.Result);
                    Persist();
                }
            });
        }

        private void WithDialog(Action action)
        {
            dialogOpen = true;
            try { action(); }
            finally { dialogOpen = false; }
        }

        private void Persist()
        {
            try { store.Save(); }
            catch (Exception ex)
            {
                MessageBox.Show("Não consegui salvar as contas: " + ex.Message, "TotpTray", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            LayoutForms();
        }

        private static Icon DrawIcon()
        {
            using (Bitmap bmp = new Bitmap(32, 32))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                using (Brush back = new SolidBrush(Ui.Accent))
                using (Pen pen = new Pen(Ui.Back, 4))
                {
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    g.FillEllipse(back, 1, 1, 30, 30);
                    g.DrawLine(pen, 16, 8, 16, 17);
                    g.DrawLine(pen, 16, 16, 22, 20);
                }
                IntPtr handle = bmp.GetHicon();
                try { using (Icon icon = Icon.FromHandle(handle)) return (Icon)icon.Clone(); }
                finally { Native.DestroyIcon(handle); }
            }
        }

        protected override void ExitThreadCore()
        {
            timer.Stop();
            if (clipboardCode != null) ClearClipboard();
            tray.Visible = false;
            tray.Dispose();
            base.ExitThreadCore();
        }
    }

    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            bool first;
            using (Mutex mutex = new Mutex(true, "Local\\TotpTray", out first))
            {
                if (!first) return;
                Native.SetProcessDPIAware();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                bool demo = args.Contains("--demo");
                Store store;
                try { store = demo ? Store.Demo() : Store.Open(Store.DefaultPath); }
                catch (Exception ex)
                {
                    // Não abre vazio: salvar depois apagaria as chaves existentes.
                    MessageBox.Show("Não consegui abrir " + Store.DefaultPath + "\n\n" + ex.Message, "TotpTray",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
                Application.Run(new TrayContext(store, demo));
            }
        }
    }
}
