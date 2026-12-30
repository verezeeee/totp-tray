using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace TotpTray
{
    internal class TrayContext : ApplicationContext
    {
        private readonly Store store;
        private readonly NotifyIcon tray = new NotifyIcon();
        private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        private readonly PopupForm hoverForm = new PopupForm(false);
        private readonly PopupForm panel = new PopupForm(true);
        private readonly CodeList hoverList = new CodeList();
        private readonly CodeList panelList = new CodeList { Interactive = true };
        private readonly ScrollPanel scroll = new ScrollPanel();
        private readonly FlatButton add = new FlatButton(ButtonKind.Row) { Text = "Adicionar conta" };
        private Point lastIconPoint;
        private DateTime panelHiddenAt = DateTime.MinValue;
        private string clipboardCode;
        private DateTime clipboardClearAt;
        private bool dialogOpen;

        public PopupForm PanelForm { get { return panel; } }
        public PopupForm HoverForm { get { return hoverForm; } }
        public CodeList PanelList { get { return panelList; } }

        public TrayContext(Store store, bool demo)
        {
            this.store = store;

            hoverForm.Controls.Add(hoverList);
            scroll.Controls.Add(panelList);
            add.Click += delegate { AddAccount(); };
            panel.Controls.Add(scroll);
            panel.Controls.Add(add);
            panel.Deactivate += delegate { if (!dialogOpen) HidePanel(); };
            panel.KeyPreview = true;
            panel.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) HidePanel(); };

            panelList.CopyRequested += Copy;
            panelList.FavoriteToggled += delegate(Account a) { a.Favorite = !a.Favorite; Persist(); };
            panelList.MenuRequested += ShowRowMenu;
            panelList.CurrentMoved += scroll.Reveal;

            ContextMenuStrip menu = new ThemedMenu();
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
            int edge = Ui.S(6);
            hoverForm.ApplyTheme();
            panel.ApplyTheme();

            hoverList.SetItems(store.Accounts.Where(a => a.Favorite));
            hoverList.SetBounds(0, edge, Ui.S(256), hoverList.Height);
            hoverForm.ClientSize = new Size(hoverList.Width, hoverList.Height + edge * 2);

            int width = Ui.S(320), footer = Ui.S(40);
            panelList.SetItems(store.Accounts);
            int visible = Math.Min(panelList.Height, CodeList.RowHeight * 7);
            bool scrolls = panelList.Height > visible;
            panelList.Width = width - (scrolls ? SystemInformation.VerticalScrollBarWidth : 0);
            scroll.SetBounds(0, edge, width, visible);
            add.SetBounds(edge, edge + visible + edge, width - edge * 2, footer);
            panel.ClientSize = new Size(width, add.Bottom + edge);
        }

        private void OnTrayMouseMove(object sender, MouseEventArgs e)
        {
            lastIconPoint = Cursor.Position;
            if (panel.Visible || hoverForm.Visible) return;
            LayoutForms();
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
            panelList.ClearCurrent();
            LayoutForms();
            panel.PlaceNear(Cursor.Position);
            panel.Show();
            Native.SetForegroundWindow(panel.Handle);
            panel.Activate();
            panelList.Focus();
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
            ContextMenuStrip menu = new ThemedMenu();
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
                using (Brush back = new SolidBrush(Palette.Light.Active))
                using (GraphicsPath tile = Ui.Rounded(new Rectangle(1, 1, 30, 30), 8))
                using (Pen track = new Pen(Color.FromArgb(90, Color.White), 4))
                using (Pen left = new Pen(Color.White, 4))
                {
                    // O mesmo anel de tempo que aparece em cada conta.
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.FillPath(back, tile);
                    g.DrawEllipse(track, 9, 9, 14, 14);
                    g.DrawArc(left, 9, 9, 14, 14, -90, 250);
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
