// EC.GuiPalette.cs - Paleta de comandos de EC CLI (Ctrl+P).
// Ventana modal sin marco, con busqueda instantanea y navegacion por teclado.
// Compila con csc.exe de .NET Framework 4.x.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Estalingrado.EcCli
{
    internal sealed class EcCommandEntry
    {
        internal string Command;
        internal string Description;
        internal string Category;

        internal EcCommandEntry(string command, string description, string category)
        {
            Command = command ?? "";
            Description = description ?? "";
            Category = category ?? "";
        }

        public override string ToString()
        {
            return Command + "   " + Description;
        }
    }

    internal sealed class CommandPaletteForm : Form
    {
        private readonly List<EcCommandEntry> allEntries = new List<EcCommandEntry>();
        private readonly List<EcCommandEntry> visibleEntries = new List<EcCommandEntry>();
        private readonly TextBox searchBox;
        private readonly Label searchPlaceholder;
        private readonly ListBox listBox;
        private readonly Label detailLabel;
        private readonly Font commandFont = new Font("Segoe UI Semibold", 9.5F);
        private readonly Font descriptionFont = new Font("Segoe UI", 9F);
        private readonly Font metaFont = new Font("Segoe UI", 8F);

        internal CommandPaletteForm(IEnumerable<EcCommandEntry> entries)
        {
            if (entries != null) { allEntries.AddRange(entries); }

            Text = "EC CLI - Paleta de comandos";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(660, 470);
            MinimumSize = new Size(560, 420);
            ShowInTaskbar = false;
            MinimizeBox = false;
            MaximizeBox = false;
            BackColor = EcTheme.Background;
            ForeColor = EcTheme.Text;
            Font = new Font("Segoe UI", 9F);
            KeyPreview = true;

            EcCardPanel card = new EcCardPanel();
            card.Dock = DockStyle.Fill;
            card.BackColor = EcTheme.Surface;
            card.CornerRadius = 14;
            Controls.Add(card);

            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.ColumnCount = 1;
            root.RowCount = 4;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 58F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 54F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
            root.BackColor = EcTheme.Surface;
            card.Controls.Add(root);

            Panel searchHost = new Panel();
            searchHost.Dock = DockStyle.Fill;
            searchHost.BackColor = EcTheme.SurfaceRaised;
            root.Controls.Add(searchHost, 0, 0);

            Label searchMark = new Label();
            searchMark.AutoSize = true;
            searchMark.Location = new Point(16, 18);
            searchMark.Text = ">";
            searchMark.Font = new Font("Consolas", 11F, FontStyle.Bold);
            searchMark.ForeColor = EcTheme.Cyan;
            searchMark.BackColor = EcTheme.SurfaceRaised;
            searchHost.Controls.Add(searchMark);

            searchBox = new TextBox();
            searchBox.Bounds = new Rectangle(36, 17, 560, 24);
            searchBox.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            searchBox.BackColor = EcTheme.SurfaceRaised;
            searchBox.ForeColor = EcTheme.Text;
            searchBox.BorderStyle = BorderStyle.None;
            searchBox.Font = new Font("Segoe UI", 11F);
            searchBox.AccessibleName = "Buscar comando";
            searchBox.TextChanged += delegate { ApplyFilter(); };
            searchBox.KeyDown += OnSearchKeyDown;
            searchHost.Controls.Add(searchBox);

            searchPlaceholder = new Label();
            searchPlaceholder.AutoSize = true;
            searchPlaceholder.Location = new Point(38, 19);
            searchPlaceholder.Text = "Buscar comando o accion...";
            searchPlaceholder.Font = new Font("Segoe UI", 11F);
            searchPlaceholder.ForeColor = EcTheme.MutedDim;
            searchPlaceholder.BackColor = EcTheme.SurfaceRaised;
            searchPlaceholder.Click += delegate { searchBox.Focus(); };
            searchHost.Controls.Add(searchPlaceholder);
            searchPlaceholder.BringToFront();

            listBox = new ListBox();
            listBox.Dock = DockStyle.Fill;
            listBox.BackColor = EcTheme.Surface;
            listBox.ForeColor = EcTheme.Text;
            listBox.BorderStyle = BorderStyle.None;
            listBox.IntegralHeight = false;
            listBox.DrawMode = DrawMode.OwnerDrawFixed;
            listBox.ItemHeight = 32;
            listBox.Font = new Font("Segoe UI", 9F);
            listBox.AccessibleName = "Lista de comandos";
            listBox.DrawItem += OnDrawCommand;
            listBox.SelectedIndexChanged += delegate { UpdateDetail(); };
            listBox.MouseDoubleClick += delegate { AcceptSelection(); };
            listBox.HandleCreated += delegate { EcTheme.ApplyNativeDarkMode(listBox); };
            root.Controls.Add(listBox, 0, 1);

            Panel detailHost = new Panel();
            detailHost.Dock = DockStyle.Fill;
            detailHost.BackColor = EcTheme.SurfaceRaised;
            root.Controls.Add(detailHost, 0, 2);

            detailLabel = new Label();
            detailLabel.Dock = DockStyle.Fill;
            detailLabel.Padding = new Padding(16, 8, 16, 6);
            detailLabel.ForeColor = EcTheme.Muted;
            detailLabel.Font = new Font("Segoe UI", 9F);
            detailLabel.BackColor = EcTheme.SurfaceRaised;
            detailHost.Controls.Add(detailLabel);

            Panel footerHost = new Panel();
            footerHost.Dock = DockStyle.Fill;
            footerHost.BackColor = EcTheme.Surface;
            root.Controls.Add(footerHost, 0, 3);

            Label footer = new Label();
            footer.Dock = DockStyle.Fill;
            footer.Padding = new Padding(16, 4, 16, 4);
            footer.Text = "Enter ejecuta   Esc cierra   los comandos personalizados del proyecto se invocan con /<nombre>";
            footer.ForeColor = EcTheme.MutedDim;
            footer.Font = new Font("Segoe UI", 8F);
            footer.BackColor = EcTheme.Surface;
            footerHost.Controls.Add(footer);

            ApplyFilter();
            Shown += delegate { searchBox.Focus(); };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            EcTheme.ApplyNativeDarkTitleBar(this);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (Pen pen = new Pen(EcTheme.Border))
            {
                e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            }
        }

        internal string SelectedCommand { get; private set; }

        private void ApplyFilter()
        {
            string filter = searchBox.Text.Trim().ToLowerInvariant();
            searchPlaceholder.Visible = searchBox.Text.Length == 0;

            visibleEntries.Clear();
            listBox.Items.Clear();
            foreach (EcCommandEntry entry in allEntries)
            {
                if (filter.Length > 0)
                {
                    string haystack = (entry.Command + " " + entry.Description + " " + entry.Category).ToLowerInvariant();
                    if (haystack.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) { continue; }
                }
                visibleEntries.Add(entry);
                listBox.Items.Add(entry);
            }
            if (listBox.Items.Count > 0) { listBox.SelectedIndex = 0; }
            UpdateDetail();
        }

        private void UpdateDetail()
        {
            if (listBox.SelectedIndex < 0 || listBox.SelectedIndex >= visibleEntries.Count)
            {
                detailLabel.Text = "No hay comandos que coincidan con la busqueda.";
                return;
            }
            EcCommandEntry entry = visibleEntries[listBox.SelectedIndex];
            detailLabel.Text = entry.Description + "    [" + entry.Category + "]";
        }

        private void OnDrawCommand(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= visibleEntries.Count) { return; }
            EcCommandEntry entry = visibleEntries[e.Index];
            bool isSelected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;

            using (SolidBrush background = new SolidBrush(isSelected ? EcTheme.CyanSubtle : EcTheme.Surface))
            {
                e.Graphics.FillRectangle(background, e.Bounds);
            }
            if (isSelected)
            {
                Rectangle marker = new Rectangle(e.Bounds.Left + 1, e.Bounds.Top + 8, 3, e.Bounds.Height - 16);
                using (SolidBrush accent = new SolidBrush(EcTheme.Cyan))
                {
                    e.Graphics.FillRectangle(accent, marker);
                }
            }
            using (Pen pen = new Pen(EcTheme.Border))
            {
                e.Graphics.DrawLine(pen, e.Bounds.Left + 14, e.Bounds.Bottom - 1, e.Bounds.Right - 8, e.Bounds.Bottom - 1);
            }

            Rectangle commandBounds = new Rectangle(e.Bounds.Left + 14, e.Bounds.Top, 150, e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, entry.Command, commandFont, commandBounds,
                isSelected ? EcTheme.CyanBright : EcTheme.Cyan,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

            Rectangle descriptionBounds = new Rectangle(e.Bounds.Left + 168, e.Bounds.Top,
                Math.Max(40, e.Bounds.Width - 168 - 96), e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, entry.Description, descriptionFont, descriptionBounds,
                isSelected ? EcTheme.Text : EcTheme.Muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            Rectangle categoryBounds = new Rectangle(e.Bounds.Right - 92, e.Bounds.Top, 84, e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, entry.Category, metaFont, categoryBounds, EcTheme.MutedDim,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        private void OnSearchKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                AcceptSelection();
                return;
            }
            if (e.KeyCode == Keys.Escape)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                DialogResult = DialogResult.Cancel;
                Close();
                return;
            }
            if (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                MoveSelection(e.KeyCode == Keys.Down ? 1 : -1);
            }
        }

        private void MoveSelection(int delta)
        {
            if (listBox.Items.Count == 0) { return; }
            int index = listBox.SelectedIndex + delta;
            if (index < 0) { index = listBox.Items.Count - 1; }
            if (index >= listBox.Items.Count) { index = 0; }
            listBox.SelectedIndex = index;
            listBox.TopIndex = Math.Max(0, index - 2);
        }

        private void AcceptSelection()
        {
            if (listBox.SelectedIndex < 0 || listBox.SelectedIndex >= visibleEntries.Count) { return; }
            SelectedCommand = visibleEntries[listBox.SelectedIndex].Command;
            DialogResult = DialogResult.OK;
            Close();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                commandFont.Dispose();
                descriptionFont.Dispose();
                metaFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
