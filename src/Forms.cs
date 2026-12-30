using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace TotpTray
{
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

        public void ApplyTheme()
        {
            Ui.Refresh();
            BackColor = Ui.Colors.Sheet;
            Invalidate(true);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.SetWindowDisplayAffinity(Handle, Native.ExcludeFromCapture);
            Native.RoundCorners(Handle);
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

    internal class ScrollPanel : Panel
    {
        public ScrollPanel() { AutoScroll = true; }

        // Sem isto, focar a lista (mais alta que a janela) rolaria tudo de volta ao topo.
        protected override Point ScrollToControl(Control active) { return DisplayRectangle.Location; }

        protected override void OnBackColorChanged(EventArgs e)
        {
            base.OnBackColorChanged(e);
            if (IsHandleCreated) Native.DarkScrollBar(Handle, Ui.IsDark);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.DarkScrollBar(Handle, Ui.IsDark);
        }

        public void Reveal(Rectangle row)
        {
            int top = -AutoScrollPosition.Y;
            if (row.Top < top) AutoScrollPosition = new Point(0, row.Top);
            else if (row.Bottom > top + ClientSize.Height) AutoScrollPosition = new Point(0, row.Bottom - ClientSize.Height);
        }
    }

    internal enum ButtonKind { Primary, Quiet, Row }

    internal class FlatButton : Button
    {
        private readonly ButtonKind kind;
        private bool over;

        public FlatButton(ButtonKind kind)
        {
            this.kind = kind;
            Font = new Font("Segoe UI", 9f);
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { over = true; base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { over = false; base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Palette c = Ui.Colors;
            Graphics g = e.Graphics;
            Rectangle box = new Rectangle(0, 0, Width - 1, Height - 1);
            g.Clear(Parent.BackColor);
            Color fore = kind == ButtonKind.Primary ? c.OnActive : c.Ink;
            if (kind == ButtonKind.Primary) Ui.FillRounded(g, c.Active, box, Ui.S(8));
            else if (over) Ui.FillRounded(g, c.Raised, box, Ui.S(8));

            Rectangle text = ClientRectangle;
            TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (kind == ButtonKind.Row)
            {
                // Alinha com o texto das contas: 18 da borda da janela menos 6 da margem do botão.
                int x = Ui.S(12), arm = Ui.S(10), middle = Height / 2;
                using (Pen pen = new Pen(c.Ink, 1.5f * Ui.S(10) / 10f))
                {
                    g.DrawLine(pen, x, middle, x + arm, middle);
                    g.DrawLine(pen, x + arm / 2f, middle - arm / 2f, x + arm / 2f, middle + arm / 2f);
                }
                text = new Rectangle(x + arm + Ui.S(10), 0, Width, Height);
            }
            else flags |= TextFormatFlags.HorizontalCenter;
            if (Focused && ShowFocusCues)
                using (Pen pen = new Pen(kind == ButtonKind.Primary ? c.Ink : c.Active, Ui.S(2)))
                using (GraphicsPath path = Ui.Rounded(Rectangle.Inflate(box, -Ui.S(1), -Ui.S(1)), Ui.S(7))) g.DrawPath(pen, path);
            TextRenderer.DrawText(g, Text, Font, text, fore, flags);
        }
    }

    /// <summary>Campo com borda arredondada em volta de um TextBox sem borda.</summary>
    internal class Field : Control
    {
        public readonly TextBox Box = new TextBox { BorderStyle = BorderStyle.None };

        public Field(string label)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                   | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            Cursor = Cursors.IBeam;
            Box.AccessibleName = label;
            Box.BackColor = Ui.Colors.Sheet;
            Box.ForeColor = Ui.Colors.Ink;
            Box.GotFocus += delegate { Invalidate(); };
            Box.LostFocus += delegate { Invalidate(); };
            Controls.Add(Box);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            Box.SetBounds(Ui.S(10), (Height - Box.Height) / 2, Width - Ui.S(20), Box.Height);
        }

        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Box.Focus(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            int width = Box.Focused ? Ui.S(2) : Ui.S(1);
            using (Pen pen = new Pen(Box.Focused ? Ui.Colors.Active : Ui.Colors.Muted, width))
            using (GraphicsPath path = Ui.Rounded(new Rectangle(1, 1, Width - 3, Height - 3), Ui.S(7)))
                e.Graphics.DrawPath(pen, path);
        }
    }

    internal class AddForm : Form
    {
        private readonly Field name = new Field("Nome");
        private readonly Field secret = new Field("Chave");
        private readonly Label error = new Label();
        public Account Result { get; private set; }
        public string ErrorText { get { return error.Text; } }

        public AddForm()
        {
            Ui.Refresh();
            Text = "Adicionar conta";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowIcon = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            Font = new Font("Segoe UI", 9.5f);
            BackColor = Ui.Colors.Sheet;
            ForeColor = Ui.Colors.Ink;
            TopMost = true;
            ClientSize = new Size(Ui.S(400), Ui.S(244));

            int x = Ui.S(20), w = Ui.S(360);
            AddLabel("Nome", Ui.S(16));
            name.SetBounds(x, Ui.S(38), w, Ui.S(36));
            AddLabel("Chave ou endereço otpauth://", Ui.S(88));
            secret.SetBounds(x, Ui.S(110), w, Ui.S(36));
            secret.Box.UseSystemPasswordChar = true;
            error.SetBounds(x, Ui.S(152), w, Ui.S(36));
            error.ForeColor = Ui.Colors.Red;

            FlatButton cancel = new FlatButton(ButtonKind.Quiet) { Text = "Cancelar", DialogResult = DialogResult.Cancel };
            cancel.SetBounds(Ui.S(192), Ui.S(194), Ui.S(90), Ui.S(34));
            FlatButton ok = new FlatButton(ButtonKind.Primary) { Text = "Salvar" };
            ok.SetBounds(Ui.S(290), Ui.S(194), Ui.S(90), Ui.S(34));
            ok.Click += delegate { if (TrySave()) DialogResult = DialogResult.OK; };
            Controls.AddRange(new Control[] { name, secret, error, ok, cancel });
            AcceptButton = ok;
            CancelButton = cancel;
        }

        public void Fill(string accountName, string key)
        {
            name.Box.Text = accountName;
            secret.Box.Text = key;
        }

        public bool TrySave()
        {
            try
            {
                Result = Totp.Parse(name.Box.Text, secret.Box.Text);
                error.Text = "";
                return true;
            }
            catch (FormatException ex)
            {
                error.Text = ex.Message;
                return false;
            }
        }

        private void AddLabel(string text, int top)
        {
            Controls.Add(new Label { Text = text, Left = Ui.S(17), Top = top, Width = Ui.S(360), Height = Ui.S(20), ForeColor = Ui.Colors.Muted });
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.SetWindowDisplayAffinity(Handle, Native.ExcludeFromCapture);
            Native.DarkTitle(Handle, Ui.IsDark);
        }
    }
}
