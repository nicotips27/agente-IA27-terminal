// EC.GuiTheme.cs - Sistema visual de EC CLI.
// Modo oscuro predeterminado inspirado en macOS: grafito, acento azul y radios suaves
// y controles dibujados localmente. Compatible con .NET Framework 4.x / WinForms.

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Estalingrado.EcCli
{
    internal static class EcTheme
    {
        public static readonly Color Background = ColorTranslator.FromHtml("#1C1C1E");
        public static readonly Color Surface = ColorTranslator.FromHtml("#2C2C2E");
        public static readonly Color SurfaceRaised = ColorTranslator.FromHtml("#3A3A3C");
        public static readonly Color SurfaceHover = ColorTranslator.FromHtml("#48484A");
        public static readonly Color Terminal = ColorTranslator.FromHtml("#1B1B1D");
        public static readonly Color TitleBar = ColorTranslator.FromHtml("#1C1C1E");
        public static readonly Color Sidebar = ColorTranslator.FromHtml("#242426");
        public static readonly Color Cyan = ColorTranslator.FromHtml("#0A84FF");
        public static readonly Color CyanBright = ColorTranslator.FromHtml("#409CFF");
        public static readonly Color CyanSubtle = ColorTranslator.FromHtml("#163A5F");
        public static readonly Color Text = ColorTranslator.FromHtml("#F5F5F7");
        public static readonly Color Muted = ColorTranslator.FromHtml("#B9B9BE");
        public static readonly Color MutedDim = ColorTranslator.FromHtml("#A1A1A6");
        public static readonly Color Border = ColorTranslator.FromHtml("#48484A");
        public static readonly Color Success = ColorTranslator.FromHtml("#30D158");
        public static readonly Color Warning = ColorTranslator.FromHtml("#FFD60A");
        public static readonly Color Danger = ColorTranslator.FromHtml("#FF453A");
        public static readonly Color DangerBright = ColorTranslator.FromHtml("#FF6961");
        public static readonly Color OnAccent = ColorTranslator.FromHtml("#071521");

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr hWnd, string subAppName, string subIdList);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hWnd, int attribute, ref int value, int size);

        [DllImport("user32.dll")]
        private static extern bool EnumChildWindows(IntPtr parent, EnumWindowsProc callback, IntPtr state);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder className, int maxCount);

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr state);

        internal static void ApplyNativeDarkMode(Control control)
        {
            if (control == null || !control.IsHandleCreated) { return; }
            try { SetWindowTheme(control.Handle, "DarkMode_Explorer", null); }
            catch { }
            ApplyDarkScrollbars(control);
        }

        /// <summary>
        /// Las barras de scroll nativas de WinForms son claras y rompen el modo oscuro.
        /// Se localizan las ventanas hijas de clase ScrollBar y se les aplica el tema oscuro.
        /// </summary>
        internal static void ApplyDarkScrollbars(Control control)
        {
            if (control == null || !control.IsHandleCreated) { return; }
            try
            {
                EnumChildWindows(control.Handle, delegate(IntPtr child, IntPtr state)
                {
                    System.Text.StringBuilder name = new System.Text.StringBuilder(64);
                    GetClassName(child, name, name.Capacity);
                    if (!String.Equals(name.ToString(), "ScrollBar", StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                    try { SetWindowTheme(child, "DarkMode_Explorer", null); }
                    catch { }
                    try
                    {
                        int enabled = 1;
                        DwmSetWindowAttribute(child, 20, ref enabled, sizeof(int));
                    }
                    catch { }
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
        }

        internal static void ApplyNativeDarkTitleBar(Form form)
        {
            if (form == null || !form.IsHandleCreated) { return; }
            try
            {
                int enabled = 1;
                if (DwmSetWindowAttribute(form.Handle, 20, ref enabled, sizeof(int)) != 0)
                {
                    DwmSetWindowAttribute(form.Handle, 19, ref enabled, sizeof(int));
                }
                int corners = 2;
                DwmSetWindowAttribute(form.Handle, 33, ref corners, sizeof(int));
            }
            catch { }
        }
    }

    internal enum EcGlyphKind
    {
        Chat,
        Folder,
        Cube,
        User,
        Globe,
        Book,
        List,
        Question,
        Bell,
        Gear
    }

    internal static class EcGlyphs
    {
        internal static void Draw(Graphics graphics, EcGlyphKind kind, Rectangle bounds, Color color)
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen pen = new Pen(color, 1.5F))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;

                switch (kind)
                {
                    case EcGlyphKind.Chat:
                        {
                            Rectangle bubble = new Rectangle(bounds.Left, bounds.Top, bounds.Width, bounds.Height - 4);
                            graphics.DrawRectangle(pen, bubble);
                            graphics.DrawLine(pen, bubble.Left + 4, bubble.Bottom, bubble.Left + 2, bounds.Bottom);
                        }
                        break;
                    case EcGlyphKind.Folder:
                        {
                            graphics.DrawLine(pen, bounds.Left, bounds.Top + 4, bounds.Left + 6, bounds.Top + 4);
                            graphics.DrawLine(pen, bounds.Left + 6, bounds.Top + 4, bounds.Left + 8, bounds.Top + 7);
                            graphics.DrawLine(pen, bounds.Left + 8, bounds.Top + 7, bounds.Right, bounds.Top + 7);
                            graphics.DrawLine(pen, bounds.Right, bounds.Top + 7, bounds.Right, bounds.Bottom);
                            graphics.DrawLine(pen, bounds.Right, bounds.Bottom, bounds.Left, bounds.Bottom);
                            graphics.DrawLine(pen, bounds.Left, bounds.Bottom, bounds.Left, bounds.Top + 4);
                        }
                        break;
                    case EcGlyphKind.Cube:
                        {
                            int midY = bounds.Top + (bounds.Height / 2);
                            graphics.DrawLine(pen, bounds.Left, bounds.Top + 4, bounds.Left + (bounds.Width / 2), bounds.Top);
                            graphics.DrawLine(pen, bounds.Left + (bounds.Width / 2), bounds.Top, bounds.Right, bounds.Top + 4);
                            graphics.DrawLine(pen, bounds.Right, bounds.Top + 4, bounds.Right, bounds.Bottom - 4);
                            graphics.DrawLine(pen, bounds.Right, bounds.Bottom - 4, bounds.Left + (bounds.Width / 2), bounds.Bottom);
                            graphics.DrawLine(pen, bounds.Left + (bounds.Width / 2), bounds.Bottom, bounds.Left, bounds.Bottom - 4);
                            graphics.DrawLine(pen, bounds.Left, bounds.Bottom - 4, bounds.Left, bounds.Top + 4);
                            graphics.DrawLine(pen, bounds.Left, midY, bounds.Right, midY);
                            graphics.DrawLine(pen, bounds.Left + (bounds.Width / 2), bounds.Top, bounds.Left + (bounds.Width / 2), midY);
                        }
                        break;
                    case EcGlyphKind.User:
                        {
                            Rectangle head = new Rectangle(bounds.Left + 5, bounds.Top, bounds.Width - 10, bounds.Width - 10);
                            graphics.DrawEllipse(pen, head);
                            Rectangle body = new Rectangle(bounds.Left, bounds.Bottom - 6, bounds.Width, 8);
                            graphics.DrawArc(pen, body, 200, 140);
                        }
                        break;
                    case EcGlyphKind.Globe:
                        {
                            Rectangle oval = new Rectangle(bounds.Left, bounds.Top, bounds.Width, bounds.Height);
                            graphics.DrawEllipse(pen, oval);
                            Rectangle meridian = new Rectangle(bounds.Left + (bounds.Width / 4), bounds.Top, bounds.Width / 2, bounds.Height);
                            graphics.DrawEllipse(pen, meridian);
                            graphics.DrawLine(pen, bounds.Left, bounds.Top + (bounds.Height / 2), bounds.Right, bounds.Top + (bounds.Height / 2));
                        }
                        break;
                    case EcGlyphKind.Book:
                        {
                            graphics.DrawLine(pen, bounds.Left, bounds.Top + 2, bounds.Left + (bounds.Width / 2), bounds.Top);
                            graphics.DrawLine(pen, bounds.Left + (bounds.Width / 2), bounds.Top, bounds.Left + (bounds.Width / 2), bounds.Bottom - 2);
                            graphics.DrawLine(pen, bounds.Left + (bounds.Width / 2), bounds.Bottom - 2, bounds.Left, bounds.Bottom - 4);
                            graphics.DrawLine(pen, bounds.Left, bounds.Bottom - 4, bounds.Left, bounds.Top + 2);
                            graphics.DrawLine(pen, bounds.Left + (bounds.Width / 2) + 1, bounds.Top, bounds.Right, bounds.Top + 2);
                            graphics.DrawLine(pen, bounds.Right, bounds.Top + 2, bounds.Right, bounds.Bottom - 4);
                            graphics.DrawLine(pen, bounds.Right, bounds.Bottom - 4, bounds.Left + (bounds.Width / 2) + 1, bounds.Bottom - 2);
                        }
                        break;
                    case EcGlyphKind.List:
                        {
                            int step = Math.Max(3, bounds.Height / 3);
                            for (int i = 0; i < 3; i++)
                            {
                                int y = bounds.Top + 2 + (i * step);
                                graphics.DrawEllipse(pen, bounds.Left, y - 1, 3, 3);
                                graphics.DrawLine(pen, bounds.Left + 6, y, bounds.Right, y);
                            }
                        }
                        break;
                    case EcGlyphKind.Question:
                        {
                            Rectangle oval = new Rectangle(bounds.Left, bounds.Top, bounds.Width, bounds.Height);
                            graphics.DrawEllipse(pen, oval);
                            using (Font font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Pixel))
                            {
                                TextRenderer.DrawText(graphics, "?", font, bounds, color,
                                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                            }
                        }
                        break;
                    case EcGlyphKind.Bell:
                        {
                            int center = bounds.Left + (bounds.Width / 2);
                            Rectangle bell = new Rectangle(bounds.Left + 3, bounds.Top + 1, bounds.Width - 6, bounds.Height - 4);
                            graphics.DrawArc(pen, bell, 180, 180);
                            graphics.DrawLine(pen, bell.Left + 1, bell.Top + (bell.Height / 2), bell.Left + 1, bell.Bottom - 2);
                            graphics.DrawLine(pen, bell.Right - 1, bell.Top + (bell.Height / 2), bell.Right - 1, bell.Bottom - 2);
                            graphics.DrawLine(pen, bell.Left - 1, bell.Bottom - 2, bell.Right + 1, bell.Bottom - 2);
                            graphics.DrawLine(pen, center, bounds.Top, center, bounds.Top + 1);
                            graphics.DrawArc(pen, new Rectangle(center - 3, bell.Bottom - 2, 6, 5), 0, 180);
                        }
                        break;
                    case EcGlyphKind.Gear:
                        {
                            int cx = bounds.Left + bounds.Width / 2;
                            int cy = bounds.Top + bounds.Height / 2;
                            int outer = Math.Min(bounds.Width, bounds.Height) / 2 - 2;
                            int inner = outer / 2;
                            int teeth = 8;
                            Point[] points = new Point[teeth * 4];
                            for (int i = 0; i < teeth; i++)
                            {
                                double angle = i * 2 * Math.PI / teeth;
                                double angleMid = angle + Math.PI / teeth;
                                points[i * 4] = new Point(cx + (int)(outer * Math.Cos(angle)), cy + (int)(outer * Math.Sin(angle)));
                                points[i * 4 + 1] = new Point(cx + (int)(inner * Math.Cos(angleMid)), cy + (int)(inner * Math.Sin(angleMid)));
                                points[i * 4 + 2] = new Point(cx + (int)(outer * Math.Cos(angle + 2 * Math.PI / teeth)), cy + (int)(outer * Math.Sin(angle + 2 * Math.PI / teeth)));
                                points[i * 4 + 3] = new Point(cx + (int)(inner * Math.Cos(angleMid + 2 * Math.PI / teeth)), cy + (int)(inner * Math.Sin(angleMid + 2 * Math.PI / teeth)));
                            }
                            graphics.DrawPolygon(pen, points);
                            graphics.DrawEllipse(pen, cx - inner / 2, cy - inner / 2, inner, inner);
                        }
                        break;
                }
            }
        }
    }

    internal sealed class EcProfessionalColorTable : ProfessionalColorTable
    {
        public override Color MenuItemSelected { get { return EcTheme.CyanSubtle; } }
        public override Color MenuItemSelectedGradientBegin { get { return EcTheme.CyanSubtle; } }
        public override Color MenuItemSelectedGradientEnd { get { return EcTheme.CyanSubtle; } }
        public override Color MenuItemBorder { get { return EcTheme.Border; } }
        public override Color MenuItemPressedGradientBegin { get { return EcTheme.SurfaceHover; } }
        public override Color MenuItemPressedGradientEnd { get { return EcTheme.SurfaceHover; } }
        public override Color ToolStripDropDownBackground { get { return EcTheme.Surface; } }
        public override Color ToolStripGradientBegin { get { return EcTheme.Surface; } }
        public override Color ToolStripGradientEnd { get { return EcTheme.Surface; } }
        public override Color ImageMarginGradientBegin { get { return EcTheme.Surface; } }
        public override Color ImageMarginGradientMiddle { get { return EcTheme.Surface; } }
        public override Color ImageMarginGradientEnd { get { return EcTheme.Surface; } }
        public override Color SeparatorDark { get { return EcTheme.Border; } }
        public override Color SeparatorLight { get { return EcTheme.Border; } }
    }

    internal sealed class EcToolStripRenderer : ToolStripProfessionalRenderer
    {
        private readonly bool accentBottomBorder;

        internal EcToolStripRenderer(bool accentBottomBorder)
            : base(new EcProfessionalColorTable())
        {
            this.accentBottomBorder = accentBottomBorder;
            RoundedEdges = false;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using (SolidBrush brush = new SolidBrush(e.ToolStrip.BackColor))
            {
                e.Graphics.FillRectangle(brush, e.AffectedBounds);
            }
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            Rectangle bounds = e.ToolStrip.ClientRectangle;
            Color borderColor = accentBottomBorder ? EcTheme.Cyan : EcTheme.Border;
            using (Pen pen = new Pen(borderColor))
            {
                e.Graphics.DrawLine(pen, bounds.Left, bounds.Bottom - 1, bounds.Right, bounds.Bottom - 1);
            }
        }

        protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e)
        {
            ToolStripButton button = e.Item as ToolStripButton;
            if (button == null || !button.Enabled)
            {
                base.OnRenderButtonBackground(e);
                return;
            }
            DrawButtonBackground(e.Graphics, button.Bounds, button.Selected, button.Pressed);
        }

        protected override void OnRenderDropDownButtonBackground(ToolStripItemRenderEventArgs e)
        {
            ToolStripDropDownButton button = e.Item as ToolStripDropDownButton;
            if (button == null || !button.Enabled)
            {
                base.OnRenderDropDownButtonBackground(e);
                return;
            }
            DrawButtonBackground(e.Graphics, button.Bounds, button.Selected, button.Pressed);
        }

        private static void DrawButtonBackground(Graphics graphics, Rectangle itemBounds, bool selected, bool pressed)
        {
            Rectangle bounds = new Rectangle(itemBounds.X + 2, itemBounds.Y + 3,
                Math.Max(1, itemBounds.Width - 4), Math.Max(1, itemBounds.Height - 6));
            Color fill = pressed ? EcTheme.SurfaceHover : EcTheme.Surface;
            using (GraphicsPath path = EcGraphics.RoundedRectangle(bounds, 7))
            using (SolidBrush brush = new SolidBrush(fill))
            {
                graphics.FillPath(brush, path);
            }
            if (selected || pressed)
            {
                using (GraphicsPath path = EcGraphics.RoundedRectangle(bounds, 7))
                using (Pen pen = new Pen(EcTheme.Border))
                {
                    graphics.DrawPath(pen, path);
                }
            }
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? e.Item.ForeColor : EcTheme.MutedDim;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            Color fill = e.Item.Selected || e.Item.Pressed ? EcTheme.CyanSubtle : EcTheme.Surface;
            using (SolidBrush brush = new SolidBrush(fill))
            {
                e.Graphics.FillRectangle(brush, e.Item.Bounds);
            }
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            ToolStripSeparator separator = e.Item as ToolStripSeparator;
            if (separator == null || separator.Bounds.Width >= separator.Bounds.Height)
            {
                base.OnRenderSeparator(e);
                return;
            }
            int centerX = separator.Bounds.Left + (separator.Bounds.Width / 2);
            using (Pen pen = new Pen(EcTheme.Border))
            {
                e.Graphics.DrawLine(pen, centerX, separator.Bounds.Top + 5,
                    centerX, separator.Bounds.Bottom - 5);
            }
        }
    }

    internal sealed class EcCardPanel : Panel
    {
        private Color borderColor = EcTheme.Border;
        private int cornerRadius = 12;

        internal EcCardPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            BackColor = EcTheme.Surface;
            Padding = new Padding(1);
        }

        internal Color BorderColor
        {
            get { return borderColor; }
            set { borderColor = value; Invalidate(); }
        }

        internal int CornerRadius
        {
            get { return cornerRadius; }
            set { cornerRadius = Math.Max(2, value); UpdateRegion(); Invalidate(); }
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            UpdateRegion();
        }

        private void UpdateRegion()
        {
            if (Width <= 0 || Height <= 0) { return; }
            Rectangle bounds = new Rectangle(0, 0, Width, Height);
            using (GraphicsPath path = EcGraphics.RoundedRectangle(bounds, cornerRadius))
            {
                Region previous = Region;
                Region = new Region(path);
                if (previous != null) { previous.Dispose(); }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle bounds = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            using (GraphicsPath path = EcGraphics.RoundedRectangle(bounds, cornerRadius))
            using (Pen pen = new Pen(borderColor))
            {
                e.Graphics.DrawPath(pen, path);
            }
        }
    }

    internal sealed class EcBrandMark : Panel
    {
        private Image logo;

        internal EcBrandMark(Image logo)
        {
            this.logo = logo;
            Size = new Size(40, 40);
            BackColor = EcTheme.Sidebar;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle bounds = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            using (GraphicsPath path = EcGraphics.RoundedRectangle(bounds, 11))
            using (SolidBrush brush = new SolidBrush(EcTheme.Surface))
            {
                e.Graphics.FillPath(brush, path);
            }
            using (GraphicsPath path = EcGraphics.RoundedRectangle(bounds, 11))
            using (Pen pen = new Pen(EcTheme.Border))
            {
                e.Graphics.DrawPath(pen, path);
            }

            if (logo != null)
            {
                Rectangle imageBounds = new Rectangle(6, 6, Math.Max(1, Width - 12), Math.Max(1, Height - 12));
                e.Graphics.DrawImage(logo, imageBounds);
            }
            else
            {
                using (Font font = new Font("Segoe UI", 10F, FontStyle.Bold, GraphicsUnit.Pixel))
                {
                    TextRenderer.DrawText(e.Graphics, "EC", font, ClientRectangle, EcTheme.Cyan,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && logo != null)
            {
                logo.Dispose();
                logo = null;
            }
            base.Dispose(disposing);
        }
    }

    internal static class EcGraphics
    {
        internal static GraphicsPath RoundedRectangle(Rectangle bounds, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int diameter = Math.Max(2, radius * 2);
            diameter = Math.Min(diameter, Math.Max(2, Math.Min(bounds.Width, bounds.Height)));

            if (bounds.Width <= 0 || bounds.Height <= 0)
            {
                path.AddRectangle(bounds);
                return path;
            }

            path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal sealed class EcActionButton : Button
    {
        private readonly bool primary;
        private readonly Timer hoverTimer = new Timer();
        private float hoverProgress;
        private float hoverTarget;
        private bool pressed;

        internal EcActionButton(string text, bool primary)
        {
            this.primary = primary;
            Text = text ?? "";
            AccessibleName = Text;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            BackColor = primary ? EcTheme.Cyan : EcTheme.Surface;
            ForeColor = primary ? EcTheme.OnAccent : EcTheme.Text;
            Font = new Font("Segoe UI", 9F, primary ? FontStyle.Bold : FontStyle.Regular);
            Size = new Size(112, 34);
            Margin = new Padding(6, 0, 0, 0);
            Cursor = Cursors.Hand;
            UseVisualStyleBackColor = false;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            hoverTimer.Interval = 15;
            hoverTimer.Tick += delegate
            {
                float delta = hoverTarget - hoverProgress;
                if (Math.Abs(delta) < 0.06F)
                {
                    hoverProgress = hoverTarget;
                    hoverTimer.Stop();
                }
                else
                {
                    hoverProgress += delta * 0.42F;
                }
                Invalidate();
            };
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            AccessibleName = Text;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            SetHoverTarget(1F);
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            pressed = false;
            SetHoverTarget(0F);
            Invalidate();
        }

        private void SetHoverTarget(float target)
        {
            hoverTarget = target;
            if (!SystemInformation.UIEffectsEnabled)
            {
                hoverProgress = target;
                hoverTimer.Stop();
                return;
            }
            hoverTimer.Start();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) { pressed = true; Invalidate(); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            pressed = false;
            Invalidate();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Color parentColor = Parent == null ? EcTheme.Surface : Parent.BackColor;
            using (SolidBrush brush = new SolidBrush(parentColor))
            {
                e.Graphics.FillRectangle(brush, ClientRectangle);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Color fill = Enabled ? BackColor : EcTheme.SurfaceRaised;
            if (Enabled && pressed) { fill = ControlPaint.Dark(fill, 0.06F); }
            else if (Enabled && hoverProgress > 0F)
            {
                Color hoverColor = primary ? ControlPaint.Light(BackColor, 0.12F) : EcTheme.SurfaceHover;
                fill = Blend(BackColor, hoverColor, hoverProgress);
            }

            Rectangle bounds = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            using (GraphicsPath path = EcGraphics.RoundedRectangle(bounds, 8))
            using (SolidBrush brush = new SolidBrush(fill))
            {
                e.Graphics.FillPath(brush, path);
            }
            if (!primary || Focused)
            {
                using (GraphicsPath path = EcGraphics.RoundedRectangle(bounds, 8))
                using (Pen pen = new Pen(Focused ? EcTheme.Cyan : EcTheme.Border))
                {
                    e.Graphics.DrawPath(pen, path);
                }
            }

            Color textColor = !Enabled ? EcTheme.MutedDim : (primary ? EcTheme.OnAccent : EcTheme.Text);
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, textColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }

        private static Color Blend(Color from, Color to, float amount)
        {
            float value = Math.Max(0F, Math.Min(1F, amount));
            return Color.FromArgb(
                from.A + (int)((to.A - from.A) * value),
                from.R + (int)((to.R - from.R) * value),
                from.G + (int)((to.G - from.G) * value),
                from.B + (int)((to.B - from.B) * value));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { hoverTimer.Dispose(); }
            base.Dispose(disposing);
        }
    }

    internal sealed class EcSidebarButton : Panel
    {
        private bool selected;
        private bool hovered;
        private bool pressed;
        private bool compact;
        private EcGlyphKind glyph = EcGlyphKind.Chat;
        private string hint = "";

        internal EcSidebarButton(string text)
        {
            Text = text ?? "";
            AccessibleName = Text;
            Size = new Size(190, 34);
            Margin = new Padding(4, 2, 4, 2);
            BackColor = EcTheme.Sidebar;
            ForeColor = EcTheme.Muted;
            Font = new Font("Segoe UI", 9.5F);
            Cursor = Cursors.Hand;
            TabStop = true;
            AccessibleRole = AccessibleRole.PushButton;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.Selectable, true);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
            {
                OnClick(EventArgs.Empty);
                e.Handled = true;
            }
        }

        internal bool Selected
        {
            get { return selected; }
            set { selected = value; Invalidate(); }
        }

        internal bool Compact
        {
            get { return compact; }
            set { compact = value; Invalidate(); }
        }

        internal EcGlyphKind Glyph
        {
            get { return glyph; }
            set { glyph = value; Invalidate(); }
        }

        internal string Hint
        {
            get { return hint; }
            set { hint = value ?? ""; Invalidate(); }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            hovered = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hovered = false;
            pressed = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) { pressed = true; Invalidate(); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            pressed = false;
            Invalidate();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            using (SolidBrush brush = new SolidBrush(EcTheme.Sidebar))
            {
                e.Graphics.FillRectangle(brush, ClientRectangle);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Color fill = selected ? EcTheme.CyanSubtle : EcTheme.Sidebar;
            if (hovered && Enabled) { fill = selected ? EcTheme.CyanSubtle : EcTheme.SurfaceHover; }
            if (pressed && Enabled) { fill = ControlPaint.Dark(fill, 0.03F); }
            Rectangle bounds = new Rectangle(1, 0, Math.Max(1, Width - 2), Math.Max(1, Height - 1));
            using (GraphicsPath path = EcGraphics.RoundedRectangle(bounds, 7))
            using (SolidBrush brush = new SolidBrush(fill))
            {
                e.Graphics.FillPath(brush, path);
            }
            if (Focused)
            {
                using (GraphicsPath path = EcGraphics.RoundedRectangle(bounds, 7))
                using (Pen pen = new Pen(EcTheme.Cyan))
                {
                    e.Graphics.DrawPath(pen, path);
                }
            }
            if (selected)
            {
                using (SolidBrush brush = new SolidBrush(EcTheme.Cyan))
                {
                    e.Graphics.FillRectangle(brush, 5, 9, 3, 16);
                }
            }
            Color textColor = !Enabled ? EcTheme.MutedDim : (selected ? EcTheme.Cyan : EcTheme.Text);
            Color iconColor = !Enabled ? EcTheme.MutedDim : (selected ? EcTheme.CyanBright : EcTheme.Muted);
            Rectangle glyphBounds = compact
                ? new Rectangle((Width - 20) / 2, (Height - 20) / 2, 20, 20)
                : new Rectangle(13, (Height - 18) / 2, 18, 18);
            EcGlyphs.Draw(e.Graphics, glyph, glyphBounds, iconColor);
            if (compact) { return; }

            int hintWidth = String.IsNullOrEmpty(hint) ? 0 : 44;
            Rectangle textBounds = new Rectangle(40, 0, Math.Max(1, Width - 40 - hintWidth - 4), Height);
            TextRenderer.DrawText(e.Graphics, Text, Font, textBounds, textColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            if (!String.IsNullOrEmpty(hint))
            {
                Rectangle hintBounds = new Rectangle(Width - hintWidth - 6, 0, hintWidth, Height);
                using (Font hintFont = new Font("Segoe UI", 7.5F))
                {
                    TextRenderer.DrawText(e.Graphics, hint, hintFont, hintBounds, EcTheme.MutedDim,
                        TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                }
            }
        }
    }

    internal enum EcWindowButtonKind
    {
        Close,
        Minimize,
        Maximize
    }

    internal sealed class EcWindowButton : Panel
    {
        private readonly EcWindowButtonKind kind;
        private bool hovered;

        internal EcWindowButton(EcWindowButtonKind kind)
        {
            this.kind = kind;
            Size = new Size(30, 32);
            Margin = new Padding(0);
            BackColor = EcTheme.TitleBar;
            TabStop = true;
            Text = "";
            Cursor = Cursors.Hand;
            AccessibleName = kind.ToString();
            AccessibleDescription = kind == EcWindowButtonKind.Close ? "Cerrar ventana" :
                kind == EcWindowButtonKind.Minimize ? "Minimizar ventana" : "Maximizar o restaurar ventana";
            AccessibleRole = AccessibleRole.PushButton;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.Selectable, true);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
            {
                OnClick(EventArgs.Empty);
                e.Handled = true;
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            hovered = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hovered = false;
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            using (SolidBrush brush = new SolidBrush(EcTheme.TitleBar))
            {
                e.Graphics.FillRectangle(brush, ClientRectangle);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Color fill = kind == EcWindowButtonKind.Close ? ColorTranslator.FromHtml("#FF5F57") :
                kind == EcWindowButtonKind.Minimize ? ColorTranslator.FromHtml("#FEBC2E") :
                ColorTranslator.FromHtml("#28C840");
            if (hovered) { fill = ControlPaint.Dark(fill, 0.05F); }
            Rectangle circle = new Rectangle((Width - 13) / 2, (Height - 13) / 2, 13, 13);
            using (SolidBrush brush = new SolidBrush(fill))
            {
                e.Graphics.FillEllipse(brush, circle);
            }
            using (Pen pen = new Pen(ControlPaint.Dark(fill, 0.12F)))
            {
                e.Graphics.DrawEllipse(pen, circle);
            }
            if (Focused)
            {
                Rectangle focusBounds = new Rectangle(2, 2, Math.Max(1, Width - 5), Math.Max(1, Height - 5));
                using (GraphicsPath path = EcGraphics.RoundedRectangle(focusBounds, 6))
                using (Pen pen = new Pen(EcTheme.CyanBright))
                {
                    e.Graphics.DrawPath(pen, path);
                }
            }
            if (!hovered) { return; }

            int cx = circle.Left + (circle.Width / 2);
            int cy = circle.Top + (circle.Height / 2);
            using (Pen pen = new Pen(Color.FromArgb(105, 0, 0, 0), 1.2F))
            {
                if (kind == EcWindowButtonKind.Minimize)
                {
                    e.Graphics.DrawLine(pen, cx - 3, cy, cx + 3, cy);
                }
                else if (kind == EcWindowButtonKind.Maximize)
                {
                    e.Graphics.DrawLine(pen, cx - 3, cy, cx + 3, cy);
                    e.Graphics.DrawLine(pen, cx, cy - 3, cx, cy + 3);
                }
                else
                {
                    e.Graphics.DrawLine(pen, cx - 3, cy - 3, cx + 3, cy + 3);
                    e.Graphics.DrawLine(pen, cx + 3, cy - 3, cx - 3, cy + 3);
                }
            }
        }
    }

    internal enum EcTone
    {
        Neutral,
        Cyan,
        Success,
        Warning,
        Danger
    }

    /// <summary>Etiqueta compacta tipo pastilla: estados, proveedor y nivel de actividad.</summary>
    internal sealed class EcChipLabel : Control
    {
        private string caption;
        private EcTone tone = EcTone.Neutral;

        internal EcChipLabel(string text)
        {
            caption = text ?? "";
            AutoSize = false;
            Size = new Size(120, 22);
            BackColor = EcTheme.Background;
            ForeColor = EcTheme.Muted;
            Font = new Font("Segoe UI Semibold", 7.5F);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Color parentColor = Parent == null ? EcTheme.Background : Parent.BackColor;
            using (SolidBrush brush = new SolidBrush(parentColor))
            {
                e.Graphics.FillRectangle(brush, ClientRectangle);
            }
        }

        internal string Caption
        {
            get { return caption; }
            set { caption = value ?? ""; Invalidate(); }
        }

        internal EcTone Tone
        {
            get { return tone; }
            set { tone = value; Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Color fill = EcTheme.SurfaceRaised;
            Color border = EcTheme.Border;
            Color text = EcTheme.Muted;
            if (tone == EcTone.Cyan) { fill = EcTheme.CyanSubtle; border = EcTheme.Cyan; text = EcTheme.CyanBright; }
            else if (tone == EcTone.Success) { fill = ColorTranslator.FromHtml("#12351C"); border = ColorTranslator.FromHtml("#1E7A3C"); text = EcTheme.Success; }
            else if (tone == EcTone.Warning) { fill = ColorTranslator.FromHtml("#3A2E10"); border = ColorTranslator.FromHtml("#7A5B00"); text = EcTheme.Warning; }
            else if (tone == EcTone.Danger) { fill = ColorTranslator.FromHtml("#3A1A18"); border = ColorTranslator.FromHtml("#8C2B22"); text = EcTheme.DangerBright; }

            Rectangle bounds = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            using (GraphicsPath path = EcGraphics.RoundedRectangle(bounds, bounds.Height / 2))
            using (SolidBrush brush = new SolidBrush(fill))
            {
                e.Graphics.FillPath(brush, path);
            }
            using (GraphicsPath path = EcGraphics.RoundedRectangle(bounds, bounds.Height / 2))
            using (Pen pen = new Pen(border))
            {
                e.Graphics.DrawPath(pen, path);
            }
            TextRenderer.DrawText(e.Graphics, caption, Font,
                new Rectangle(0, 0, Width, Height), text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>
    /// Pestana de conversacion dibujada localmente: estado activo, hover y cierre con la X.
    /// </summary>
    internal sealed class EcTabButton : Control
    {
        private string caption = "";
        private bool active;
        private bool hovered;
        private bool closeHovered;
        private bool pressed;

        internal EcTabButton(string title)
        {
            caption = title ?? "";
            Size = new Size(140, 26);
            BackColor = EcTheme.Background;
            ForeColor = EcTheme.Text;
            Font = new Font("Segoe UI Semibold", 8.5F);
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Color parentColor = Parent == null ? EcTheme.Background : Parent.BackColor;
            using (SolidBrush brush = new SolidBrush(parentColor))
            {
                e.Graphics.FillRectangle(brush, ClientRectangle);
            }
        }

        internal event Action Activated;

        internal event Action CloseRequested;

        internal string Caption
        {
            get { return caption; }
            set { caption = value ?? ""; Invalidate(); }
        }

        internal bool Active
        {
            get { return active; }
            set { active = value; Invalidate(); }
        }

        private Rectangle CloseBounds
        {
            get { return new Rectangle(Width - 21, 6, 14, Math.Max(8, Height - 12)); }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            hovered = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hovered = false;
            closeHovered = false;
            pressed = false;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool overClose = CloseBounds.Contains(e.Location);
            if (overClose != closeHovered)
            {
                closeHovered = overClose;
                Cursor = overClose ? Cursors.Hand : Cursors.Hand;
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) { return; }
            pressed = true;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            pressed = false;
            Invalidate();
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (closeHovered)
            {
                if (CloseRequested != null) { CloseRequested(); }
                return;
            }
            if (Activated != null) { Activated(); }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
            {
                if (Activated != null) { Activated(); }
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Delete)
            {
                if (CloseRequested != null) { CloseRequested(); }
                e.Handled = true;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle bounds = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));

            if (active)
            {
                using (GraphicsPath path = EcGraphics.RoundedRectangle(bounds, 9))
                using (SolidBrush brush = new SolidBrush(EcTheme.Surface))
                {
                    e.Graphics.FillPath(brush, path);
                }
                using (GraphicsPath path = EcGraphics.RoundedRectangle(bounds, 9))
                using (Pen pen = new Pen(EcTheme.Border))
                {
                    e.Graphics.DrawPath(pen, path);
                }
                using (GraphicsPath path = EcGraphics.RoundedRectangle(
                    new Rectangle(10, 0, Math.Max(4, Width - 20), 3), 2))
                using (SolidBrush brush = new SolidBrush(EcTheme.Cyan))
                {
                    e.Graphics.FillPath(brush, path);
                }
            }
            else if (hovered || pressed)
            {
                Color fill = pressed ? EcTheme.SurfaceHover : EcTheme.SurfaceRaised;
                using (GraphicsPath path = EcGraphics.RoundedRectangle(bounds, 9))
                using (SolidBrush brush = new SolidBrush(fill))
                {
                    e.Graphics.FillPath(brush, path);
                }
            }

            bool showClose = active || hovered;
            int titleWidth = showClose ? Width - 32 : Width - 12;
            Color textColor = active ? EcTheme.Text : EcTheme.MutedDim;
            TextRenderer.DrawText(e.Graphics, caption, Font,
                new Rectangle(10, 0, Math.Max(10, titleWidth), Height), textColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            if (!showClose) { return; }
            Rectangle close = CloseBounds;
            Color closeColor = closeHovered ? EcTheme.DangerBright : EcTheme.MutedDim;
            using (Pen pen = new Pen(closeColor, 1.4F))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                int inset = 3;
                e.Graphics.DrawLine(pen, close.Left + inset, close.Top + inset,
                    close.Right - inset, close.Bottom - inset);
                e.Graphics.DrawLine(pen, close.Right - inset, close.Top + inset,
                    close.Left + inset, close.Bottom - inset);
            }
        }
    }

    internal static class EcControls
    {
        internal static Button PrimaryButton(string text)
        {
            return new EcActionButton(text, true);
        }

        internal static Button SecondaryButton(string text)
        {
            return new EcActionButton(text, false);
        }
    }
}
