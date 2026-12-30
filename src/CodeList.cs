using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace TotpTray
{
    /// <summary>Lista de contas desenhada à mão: nome, código, anel de tempo e estrela.</summary>
    internal class CodeList : Control
    {
        private static readonly Font NameFont = new Font("Segoe UI", 9f);
        private static readonly Font CodeFont = new Font("Segoe UI Semibold", 17f);
        private static readonly Font RingFont = new Font("Segoe UI", 7f);
        private const TextFormatFlags Line = TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis
            | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;

        private List<Account> items = new List<Account>();
        private int current = -1; // linha sob o mouse ou escolhida pelas setas
        private Account copied;
        private DateTime copiedUntil;

        public bool Interactive;
        public event Action<Account> CopyRequested;
        public event Action<Account> FavoriteToggled;
        public event Action<Account, Point> MenuRequested;
        public event Action<Rectangle> CurrentMoved;

        public static int RowHeight { get { return Ui.S(62); } }
        private static int StarWidth { get { return Ui.S(44); } }

        public CodeList()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                   | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            AccessibleRole = AccessibleRole.List;
            AccessibleName = "Contas";
        }

        public void SetItems(IEnumerable<Account> accounts)
        {
            items = accounts.ToList();
            current = Math.Min(current, items.Count - 1);
            BackColor = Ui.Colors.Sheet;
            Height = Math.Max(1, items.Count) * RowHeight;
            Invalidate();
        }

        public void ShowCopied(Account account)
        {
            copied = account;
            copiedUntil = DateTime.UtcNow.AddSeconds(2);
            Invalidate();
        }

        public void ClearCurrent() { SetCurrent(-1); }

        public void MoveCurrent(int step)
        {
            if (items.Count == 0) return;
            SetCurrent(Math.Max(0, Math.Min(items.Count - 1, current + step)));
            if (CurrentMoved != null) CurrentMoved(new Rectangle(0, current * RowHeight, Width, RowHeight));
        }

        public void CopyCurrent()
        {
            if (current >= 0 && CopyRequested != null) CopyRequested(items[current]);
        }

        private void SetCurrent(int index)
        {
            if (index == current) return;
            current = index;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (items.Count == 0)
            {
                TextRenderer.DrawText(e.Graphics,
                    Interactive ? "Nenhuma conta ainda" : "Marque uma estrela no painel\npara ver o código aqui",
                    NameFont, ClientRectangle, Ui.Colors.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }
            long now = Totp.UnixNow();
            for (int i = 0; i < items.Count; i++) PaintRow(e.Graphics, items[i], i * RowHeight, Interactive && i == current, now);
        }

        private void PaintRow(Graphics g, Account a, int top, bool isCurrent, long now)
        {
            Palette c = Ui.Colors;
            if (isCurrent) Ui.FillRounded(g, c.Raised, new Rectangle(Ui.S(6), top, Width - Ui.S(12), RowHeight), Ui.S(8));

            int pad = Ui.S(18), size = Ui.S(24);
            int ringLeft = Width - (Interactive ? StarWidth : pad) - size;
            int textWidth = ringLeft - Ui.S(10) - pad;
            int left = Totp.SecondsLeft(a.Period, now);
            bool ending = left <= 5;
            bool justCopied = a == copied && DateTime.UtcNow < copiedUntil;

            TextRenderer.DrawText(g, justCopied ? "Copiado, limpa em 30 s" : a.Name, NameFont,
                new Rectangle(pad, top + Ui.S(8), textWidth, Ui.S(18)), justCopied ? c.Active : c.Muted, Line);
            TextRenderer.DrawText(g, Totp.Pretty(Totp.Code(a, now)), CodeFont,
                new Rectangle(pad - Ui.S(1), top + Ui.S(25), textWidth, Ui.S(32)), ending ? c.Red : c.Ink, Line);

            Rectangle ring = new Rectangle(ringLeft, top + (RowHeight - size) / 2, size, size);
            SmoothingMode before = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen track = new Pen(c.Line, Ui.S(2)))
            using (Pen rest = new Pen(ending ? c.Red : c.Muted, Ui.S(2)))
            {
                g.DrawEllipse(track, ring);
                g.DrawArc(rest, ring, -90, -360f * left / a.Period);
            }
            if (Interactive && (a.Favorite || isCurrent)) PaintStar(g, a.Favorite, top + RowHeight / 2f);
            g.SmoothingMode = before;
            TextRenderer.DrawText(g, left.ToString(), RingFont, ring, ending ? c.Red : c.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        private void PaintStar(Graphics g, bool filled, float middle)
        {
            float x = Width - StarWidth / 2f - Ui.S(2), outer = Ui.S(8), inner = outer * 0.45f;
            PointF[] points = new PointF[10];
            for (int i = 0; i < points.Length; i++)
            {
                double angle = -Math.PI / 2 + i * Math.PI / 5;
                float radius = i % 2 == 0 ? outer : inner;
                points[i] = new PointF(x + radius * (float)Math.Cos(angle), middle + radius * (float)Math.Sin(angle));
            }
            using (Brush brush = new SolidBrush(Ui.Colors.Active))
            using (Pen pen = new Pen(filled ? Ui.Colors.Active : Ui.Colors.Muted, Ui.S(1)) { LineJoin = LineJoin.Round })
            {
                if (filled) g.FillPolygon(brush, points);
                g.DrawPolygon(pen, points);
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
            SetCurrent(IndexAt(e.Y));
            Cursor = Interactive && current >= 0 ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            ClearCurrent();
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            int index = IndexAt(e.Y);
            if (!Interactive || index < 0) return;
            Account a = items[index];
            if (e.Button == MouseButtons.Right) { if (MenuRequested != null) MenuRequested(a, e.Location); }
            else if (e.Button != MouseButtons.Left) return;
            else if (e.X >= Width - StarWidth) { if (FavoriteToggled != null) FavoriteToggled(a); }
            else if (CopyRequested != null) CopyRequested(a);
        }

        protected override bool IsInputKey(Keys key)
        {
            return key == Keys.Up || key == Keys.Down || key == Keys.Enter || base.IsInputKey(key);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Down) MoveCurrent(1);
            else if (e.KeyCode == Keys.Up) MoveCurrent(-1);
            else if (e.KeyCode == Keys.Enter) CopyCurrent();
        }
    }
}
