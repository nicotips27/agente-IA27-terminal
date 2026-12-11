// EC.GuiAgents.cs - Selector grafico de agente (Ctrl+4 y boton Agente).
// Lee config/agents.json y muestra label, modo (all/primary/subagent), herramientas
// y temperatura de cada agente, para elegirlo sin escribir comandos.
// Compila con csc.exe de .NET Framework 4.x. Codigo ASCII puro, sin BOM, finales LF.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Estalingrado.EcCli
{
    internal sealed class EcAgentEntry
    {
        internal string Name = "";
        internal string Label = "";
        internal string Description = "";
        internal string Mode = "primary";
        internal string Prompt = "";
        internal double Temperature = 0.2;
        internal List<string> Tools = new List<string>();

        public override string ToString()
        {
            return Name;
        }

        /// <summary>true si el agente se puede seleccionar desde la interfaz.</summary>
        internal bool IsSelectable
        {
            get { return Mode.Equals("primary", StringComparison.OrdinalIgnoreCase) || Mode.Equals("all", StringComparison.OrdinalIgnoreCase); }
        }

        internal string ModeBadge
        {
            get
            {
                if (Mode.Equals("all", StringComparison.OrdinalIgnoreCase)) { return "ALL"; }
                if (Mode.Equals("subagent", StringComparison.OrdinalIgnoreCase)) { return "SUB"; }
                return "PRI";
            }
        }

        internal string ToolsLabel
        {
            get
            {
                if (Tools.Count == 0) { return "sin herramientas"; }
                return Tools.Count + (Tools.Count == 1 ? " herramienta" : " herramientas");
            }
        }
    }

    internal sealed class AgentPickerForm : Form
    {
        private readonly List<EcAgentEntry> allEntries = new List<EcAgentEntry>();
        private readonly List<EcAgentEntry> visibleEntries = new List<EcAgentEntry>();
        private readonly TextBox searchBox;
        private readonly Label searchPlaceholder;
        private readonly ListBox listBox;
        private readonly Label detailLabel;
        private readonly Label headerHint;
        private readonly CheckBox selectableOnly;
        private readonly Button useButton;
        private readonly string activeAgent;
        private readonly Font nameFont = new Font("Segoe UI Semibold", 9.5F);
        private readonly Font noteFont = new Font("Segoe UI", 8F);
        private readonly Font metaFont = new Font("Segoe UI", 8F);
        private readonly Font badgeFont = new Font("Segoe UI Semibold", 7F, FontStyle.Bold);

        /// <summary>
        /// allowCustom = true cuando el worker espera una respuesta de la GUI: la
        /// respuesta lleva el nombre del agente, que coincide con el valor de la
        /// opcion del worker.
        /// </summary>
        internal AgentPickerForm(List<EcAgentEntry> entries, string activeAgent, bool allowCustom)
        {
            if (entries != null) { allEntries.AddRange(entries); }
            this.activeAgent = activeAgent ?? "";

            Text = "EC CLI - Cambiar de agente";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(760, 560);
            MinimumSize = new Size(680, 500);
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
            root.RowCount = 6;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 58F));   // cabecera
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44F));   // buscador
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));   // lista
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 92F));   // detalle
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 48F));   // botones
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 26F));   // pie
            root.BackColor = EcTheme.Surface;
            card.Controls.Add(root);

            // Cabecera
            TableLayoutPanel header = new TableLayoutPanel();
            header.Dock = DockStyle.Fill;
            header.ColumnCount = 2;
            header.RowCount = 1;
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 56F));
            header.BackColor = EcTheme.SurfaceRaised;
            root.Controls.Add(header, 0, 0);

            Panel headerText = new Panel();
            headerText.Dock = DockStyle.Fill;
            headerText.BackColor = EcTheme.SurfaceRaised;
            header.Controls.Add(headerText, 0, 0);

            Label title = new Label();
            title.AutoSize = true;
            title.Location = new Point(16, 11);
            title.Text = "Cambiar de agente";
            title.Font = new Font("Segoe UI Semibold", 13F);
            title.ForeColor = EcTheme.Text;
            title.BackColor = EcTheme.SurfaceRaised;
            headerText.Controls.Add(title);

            headerHint = new Label();
            headerHint.AutoSize = false;
            headerHint.Bounds = new Rectangle(17, 34, 580, 16);
            headerHint.Text = BuildHeaderHint();
            headerHint.Font = new Font("Segoe UI Semibold", 7.5F);
            headerHint.ForeColor = EcTheme.Cyan;
            headerHint.BackColor = EcTheme.SurfaceRaised;
            headerText.Controls.Add(headerHint);

            Button headerClose = EcControls.SecondaryButton("X");
            headerClose.Size = new Size(40, 28);
            headerClose.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            headerClose.Margin = new Padding(0, 14, 12, 0);
            headerClose.AccessibleName = "Cerrar selector de agente";
            headerClose.Click += delegate { CloseWithCancel(); };
            header.Controls.Add(headerClose, 1, 0);

            // Buscador + filtro de seleccionables
            Panel searchHost = new Panel();
            searchHost.Dock = DockStyle.Fill;
            searchHost.BackColor = EcTheme.Surface;
            root.Controls.Add(searchHost, 0, 1);

            Label searchMark = new Label();
            searchMark.AutoSize = true;
            searchMark.Location = new Point(16, 14);
            searchMark.Text = ">";
            searchMark.Font = new Font("Consolas", 11F, FontStyle.Bold);
            searchMark.ForeColor = EcTheme.Cyan;
            searchMark.BackColor = EcTheme.Terminal;
            searchHost.Controls.Add(searchMark);

            searchBox = new TextBox();
            searchBox.Bounds = new Rectangle(34, 11, 420, 24);
            searchBox.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            searchBox.BackColor = EcTheme.Terminal;
            searchBox.ForeColor = EcTheme.Text;
            searchBox.BorderStyle = BorderStyle.FixedSingle;
            searchBox.Font = new Font("Segoe UI", 10F);
            searchBox.AccessibleName = "Buscar agente";
            searchBox.TextChanged += delegate { ApplyFilter(); };
            searchHost.Controls.Add(searchBox);

            searchPlaceholder = new Label();
            searchPlaceholder.AutoSize = true;
            searchPlaceholder.Location = new Point(38, 13);
            searchPlaceholder.Text = "Buscar por nombre, etiqueta o descripcion...";
            searchPlaceholder.Font = new Font("Segoe UI", 9.5F);
            searchPlaceholder.ForeColor = EcTheme.MutedDim;
            searchPlaceholder.BackColor = EcTheme.Terminal;
            searchPlaceholder.Click += delegate { searchBox.Focus(); };
            searchHost.Controls.Add(searchPlaceholder);
            searchPlaceholder.BringToFront();

            selectableOnly = new CheckBox();
            selectableOnly.AutoSize = true;
            selectableOnly.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            selectableOnly.Bounds = new Rectangle(510, 13, 230, 20);
            selectableOnly.Text = "Solo agentes seleccionables";
            selectableOnly.Font = new Font("Segoe UI", 8.5F);
            selectableOnly.ForeColor = EcTheme.Muted;
            selectableOnly.BackColor = EcTheme.Surface;
            selectableOnly.Checked = true;
            selectableOnly.CheckedChanged += delegate { ApplyFilter(); };
            searchHost.Controls.Add(selectableOnly);

            // Lista
            listBox = new ListBox();
            listBox.Dock = DockStyle.Fill;
            listBox.BackColor = EcTheme.Terminal;
            listBox.ForeColor = EcTheme.Text;
            listBox.BorderStyle = BorderStyle.None;
            listBox.IntegralHeight = false;
            listBox.DrawMode = DrawMode.OwnerDrawFixed;
            listBox.ItemHeight = 38;
            listBox.Font = new Font("Segoe UI", 9F);
            listBox.AccessibleName = "Agentes disponibles";
            listBox.DrawItem += OnDrawEntry;
            listBox.SelectedIndexChanged += delegate { UpdateDetail(); };
            listBox.MouseDoubleClick += delegate { AcceptSelection(); };
            listBox.HandleCreated += delegate { EcTheme.ApplyNativeDarkMode(listBox); };
            root.Controls.Add(listBox, 0, 2);

            // Detalle
            Panel detailHost = new Panel();
            detailHost.Dock = DockStyle.Fill;
            detailHost.BackColor = EcTheme.SurfaceRaised;
            root.Controls.Add(detailHost, 0, 3);

            detailLabel = new Label();
            detailLabel.Dock = DockStyle.Fill;
            detailLabel.Padding = new Padding(16, 8, 16, 8);
            detailLabel.ForeColor = EcTheme.Muted;
            detailLabel.Font = new Font("Segoe UI", 9F);
            detailLabel.BackColor = EcTheme.SurfaceRaised;
            detailHost.Controls.Add(detailLabel);

            // Botones
            Panel actionsHost = new Panel();
            actionsHost.Dock = DockStyle.Fill;
            actionsHost.BackColor = EcTheme.SurfaceRaised;
            root.Controls.Add(actionsHost, 0, 4);

            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.FlowDirection = FlowDirection.RightToLeft;
            buttons.Dock = DockStyle.Right;
            buttons.AutoSize = true;
            buttons.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            buttons.Padding = new Padding(0, 6, 16, 6);
            buttons.Margin = new Padding(0);
            buttons.BackColor = EcTheme.SurfaceRaised;
            buttons.WrapContents = false;

            Button closeButton = EcControls.SecondaryButton("CANCELAR");
            closeButton.DialogResult = DialogResult.Cancel;
            closeButton.AccessibleName = "Cerrar sin cambiar de agente";
            closeButton.Click += delegate { CloseWithCancel(); };

            useButton = EcControls.PrimaryButton("USAR AGENTE");
            useButton.Size = new Size(140, 34);
            useButton.AccessibleName = "Usar el agente seleccionado";
            useButton.Click += delegate { AcceptSelection(); };

            buttons.Controls.Add(closeButton);
            buttons.Controls.Add(useButton);
            actionsHost.Controls.Add(buttons);
            buttons.BringToFront();

            // Pie
            Panel footerHost = new Panel();
            footerHost.Dock = DockStyle.Fill;
            footerHost.BackColor = EcTheme.Surface;
            root.Controls.Add(footerHost, 0, 5);

            Label footer = new Label();
            footer.Dock = DockStyle.Fill;
            footer.Padding = new Padding(16, 5, 16, 5);
            footer.Text = "Doble clic o Enter usa el agente   |   Esc cancela   |   los subagentes (SUB) solo los invoca otro agente";
            footer.ForeColor = EcTheme.MutedDim;
            footer.Font = new Font("Segoe UI", 8F);
            footer.BackColor = EcTheme.Surface;
            footerHost.Controls.Add(footer);

            ApplyFilter();
            Shown += delegate { searchBox.Focus(); };
            AcceptButton = useButton;
            CancelButton = closeButton;
        }

        /// <summary>Nombre del agente elegido (vacio si se cancelo).</summary>
        internal string SelectedAgent { get; private set; }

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

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                CloseWithCancel();
                return;
            }
            if (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                MoveSelection(e.KeyCode == Keys.Down ? 1 : -1);
                return;
            }
            if (e.Control && e.KeyCode == Keys.L)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                searchBox.Focus();
                searchBox.SelectAll();
            }
        }

        private void CloseWithCancel()
        {
            DialogResult = DialogResult.Cancel;
            Close();
        }

        private string BuildHeaderHint()
        {
            string current = string.IsNullOrEmpty(activeAgent) ? "(sin agente activo)" : activeAgent;
            return "AGENTES DEFINIDOS EN config/agents.json   /   ACTIVO: " + current;
        }

        private void ApplyFilter()
        {
            string filter = searchBox.Text.Trim().ToLowerInvariant();
            searchPlaceholder.Visible = searchBox.Text.Length == 0;

            visibleEntries.Clear();
            listBox.Items.Clear();
            foreach (EcAgentEntry entry in allEntries)
            {
                if (selectableOnly.Checked && !entry.IsSelectable) { continue; }
                if (filter.Length > 0)
                {
                    string haystack = (entry.Name + " " + entry.Label + " " + entry.Description + " " + entry.Mode).ToLowerInvariant();
                    if (haystack.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) { continue; }
                }
                visibleEntries.Add(entry);
                listBox.Items.Add(entry);
            }

            if (listBox.Items.Count == 0)
            {
                listBox.Items.Add(new EcAgentEntry
                {
                    Name = "",
                    Label = "Ningun agente coincide con el filtro.",
                    Description = "Desmarca 'Solo agentes seleccionables' para ver los subagentes."
                });
            }
            SelectCurrentOrFirst();
            UpdateDetail();
        }

        private void SelectCurrentOrFirst()
        {
            int index = -1;
            for (int i = 0; i < visibleEntries.Count; i++)
            {
                if (visibleEntries[i].Name.Equals(activeAgent, StringComparison.OrdinalIgnoreCase)) { index = i; break; }
            }
            if (index < 0 && visibleEntries.Count > 0) { index = 0; }
            listBox.SelectedIndex = index;
        }

        private EcAgentEntry SelectedRow()
        {
            if (listBox.SelectedIndex < 0 || listBox.SelectedIndex >= visibleEntries.Count) { return null; }
            return visibleEntries[listBox.SelectedIndex];
        }

        private void UpdateDetail()
        {
            EcAgentEntry entry = SelectedRow();
            if (entry == null || entry.Name.Length == 0)
            {
                useButton.Enabled = false;
                detailLabel.Text = "Selecciona un agente de la lista.";
                return;
            }
            useButton.Enabled = entry.IsSelectable;

            StringBuilder text = new StringBuilder();
            text.Append(IsActive(entry) ? "* " : "").Append(entry.Label).Append("   [").Append(entry.Name).AppendLine("]");
            text.Append(entry.Description).AppendLine();
            text.Append("Modo: ").Append(ModeLabel(entry.Mode)).Append("   |   ").Append(entry.ToolsLabel).Append("   |   temp ").AppendLine(entry.Temperature.ToString("0.0"));
            if (!entry.IsSelectable)
            {
                text.Append("Este es un subagente: no se puede seleccionar directamente, solo lo invoca otro agente.");
            }
            else if (entry.Tools.Count > 0)
            {
                text.Append("Herramientas: ").AppendLine(string.Join(", ", entry.Tools.ToArray()));
            }
            detailLabel.Text = text.ToString();
        }

        private static string ModeLabel(string mode)
        {
            string key = (mode ?? "").Trim().ToLowerInvariant();
            if (key == "all") { return "all"; }
            if (key == "subagent") { return "subagent"; }
            return "primary";
        }

        private void AcceptSelection()
        {
            EcAgentEntry entry = SelectedRow();
            if (entry == null || entry.Name.Length == 0) { return; }
            if (!entry.IsSelectable)
            {
                MessageBox.Show(this,
                    entry.Label + " es un subagente: no se puede seleccionar directamente." + Environment.NewLine +
                    "Solo lo puede invocar otro agente con la herramienta subagent.",
                    "EC CLI", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            SelectedAgent = entry.Name;
            DialogResult = DialogResult.OK;
            Close();
        }

        private void MoveSelection(int delta)
        {
            if (visibleEntries.Count == 0) { return; }
            int index = listBox.SelectedIndex + delta;
            if (index < 0) { index = visibleEntries.Count - 1; }
            if (index >= visibleEntries.Count) { index = 0; }
            listBox.SelectedIndex = index;
            listBox.TopIndex = Math.Max(0, index - 1);
        }

        private void OnDrawEntry(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= visibleEntries.Count) { return; }
            EcAgentEntry entry = visibleEntries[e.Index];
            bool isSelected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            bool isEmpty = entry.Name.Length == 0;

            using (SolidBrush background = new SolidBrush(isSelected ? EcTheme.CyanSubtle : EcTheme.Terminal))
            {
                e.Graphics.FillRectangle(background, e.Bounds);
            }
            if (isEmpty)
            {
                Rectangle emptyBounds = new Rectangle(e.Bounds.Left + 14, e.Bounds.Top + 6, e.Bounds.Width - 24, 18);
                TextRenderer.DrawText(e.Graphics, entry.Label, noteFont, emptyBounds, EcTheme.MutedDim,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                Rectangle emptyNote = new Rectangle(e.Bounds.Left + 14, e.Bounds.Top + 22, e.Bounds.Width - 24, 14);
                TextRenderer.DrawText(e.Graphics, entry.Description, noteFont, emptyNote, EcTheme.MutedDim,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                return;
            }

            if (isSelected)
            {
                Rectangle marker = new Rectangle(e.Bounds.Left + 1, e.Bounds.Top + 6, 3, e.Bounds.Height - 12);
                using (SolidBrush accent = new SolidBrush(EcTheme.Cyan))
                {
                    e.Graphics.FillRectangle(accent, marker);
                }
            }
            using (Pen pen = new Pen(EcTheme.Border))
            {
                e.Graphics.DrawLine(pen, e.Bounds.Left + 14, e.Bounds.Bottom - 1, e.Bounds.Right - 8, e.Bounds.Bottom - 1);
            }

            // Insignia de modo: ALL (cian), PRI (verde), SUB (ambar).
            Color badgeColor = entry.Mode.Equals("all", StringComparison.OrdinalIgnoreCase) ? EcTheme.Cyan
                : (entry.Mode.Equals("subagent", StringComparison.OrdinalIgnoreCase) ? EcTheme.Warning : EcTheme.Success);
            Rectangle badge = new Rectangle(e.Bounds.Left + 14, e.Bounds.Top + 7, 40, 15);
            using (SolidBrush badgeBrush = new SolidBrush(badgeColor))
            {
                e.Graphics.FillRectangle(badgeBrush, badge);
            }
            TextRenderer.DrawText(e.Graphics, entry.ModeBadge, badgeFont, badge, EcTheme.OnAccent,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            string displayName = (IsActive(entry) ? "* " : "") + entry.Label;
            Rectangle nameBounds = new Rectangle(e.Bounds.Left + 62, e.Bounds.Top + 4, 240, 14);
            TextRenderer.DrawText(e.Graphics, displayName, nameFont, nameBounds,
                entry.IsSelectable ? EcTheme.Text : EcTheme.MutedDim,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            Rectangle idBounds = new Rectangle(e.Bounds.Left + 306, e.Bounds.Top + 5, 120, 13);
            TextRenderer.DrawText(e.Graphics, entry.Name, metaFont, idBounds, EcTheme.Cyan,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            Rectangle rightBounds = new Rectangle(e.Bounds.Right - 230, e.Bounds.Top + 5, 216, 13);
            TextRenderer.DrawText(e.Graphics, entry.ToolsLabel + "  |  temp " + entry.Temperature.ToString("0.0"),
                metaFont, rightBounds, EcTheme.Muted,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            Rectangle descBounds = new Rectangle(e.Bounds.Left + 62, e.Bounds.Top + 20, e.Bounds.Width - 76, 14);
            TextRenderer.DrawText(e.Graphics, entry.Description, noteFont, descBounds, EcTheme.MutedDim,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                nameFont.Dispose();
                noteFont.Dispose();
                metaFont.Dispose();
                badgeFont.Dispose();
            }
            base.Dispose(disposing);
        }

        /// <summary>Lee config/agents.json sin tocar el worker.</summary>
        internal static List<EcAgentEntry> ReadAgents()
        {
            List<EcAgentEntry> entries = new List<EcAgentEntry>();
            string configPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config", "agents.json");
            if (!File.Exists(configPath)) { return entries; }
            try
            {
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                object[] items = serializer.DeserializeObject(File.ReadAllText(configPath)) as object[];
                if (items == null) { return entries; }
                foreach (object item in items)
                {
                    Dictionary<string, object> raw = item as Dictionary<string, object>;
                    if (raw == null || !raw.ContainsKey("name")) { continue; }
                    EcAgentEntry entry = new EcAgentEntry();
                    entry.Name = raw["name"].ToString();
                    if (raw.ContainsKey("label")) { entry.Label = raw["label"].ToString(); }
                    if (entry.Label.Length == 0) { entry.Label = entry.Name; }
                    if (raw.ContainsKey("description")) { entry.Description = raw["description"].ToString(); }
                    if (entry.Description.Length == 0) { entry.Description = "Sin descripcion."; }
                    if (raw.ContainsKey("mode") && raw["mode"] != null) { entry.Mode = raw["mode"].ToString(); }
                    if (raw.ContainsKey("prompt") && raw["prompt"] != null) { entry.Prompt = raw["prompt"].ToString(); }
                    if (raw.ContainsKey("temperature") && raw["temperature"] != null)
                    {
                        double parsed;
                        if (double.TryParse(raw["temperature"].ToString(), out parsed)) { entry.Temperature = parsed; }
                    }
                    if (raw.ContainsKey("tools") && raw["tools"] != null)
                    {
                        object[] tools = raw["tools"] as object[];
                        if (tools != null)
                        {
                            foreach (object tool in tools) { entry.Tools.Add(tool.ToString()); }
                        }
                    }
                    entries.Add(entry);
                }
            }
            catch (Exception ex)
            {
                Program.LogGuiException("AgentPickerRead", ex);
            }

            // Mismo orden que el worker: all/primary primero, luego subagentes, por nombre.
            entries.Sort(delegate(EcAgentEntry a, EcAgentEntry b)
            {
                int left = a.IsSelectable ? 0 : 1;
                int right = b.IsSelectable ? 0 : 1;
                if (left != right) { return left - right; }
                return String.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            return entries;
        }

        private bool IsActive(EcAgentEntry entry)
        {
            return entry != null && !string.IsNullOrEmpty(activeAgent) &&
                String.Equals(entry.Name, activeAgent, StringComparison.OrdinalIgnoreCase);
        }
    }
}