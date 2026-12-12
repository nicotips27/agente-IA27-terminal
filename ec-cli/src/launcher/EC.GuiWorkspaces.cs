// EC.GuiWorkspaces.cs - Selector grafico de workspace (Ctrl+2 y boton Workspace).
// Explora carpetas por grupos (actual, recientes, padre, atajos y subcarpetas),
// permite entrar en una subcarpeta sin cerrar la ventana, escribir una ruta a
// mano o elegirla con el dialogo nativo de Windows.
// Compila con csc.exe de .NET Framework 4.x. Codigo ASCII puro, sin BOM, finales LF.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Estalingrado.EcCli
{
    internal sealed class EcWorkspaceEntry
    {
        internal string Path = "";
        internal string Name = "";
        internal string Group = "";
        internal string Description = "";
        internal bool Exists = true;
        internal bool IsCurrent = false;
        internal bool IsHeader = false;
        internal bool IsGit = false;
        internal int Subfolders = 0;
        internal int Files = 0;
        internal string LastUsed = "";
        /// <summary>true si la fila no vino de la lista original del worker.</summary>
        internal bool IsCustom = false;

        /// <summary>
        /// Lo que lee la automatizacion (Narrator, pruebas de UI) de cada fila.
        /// Antes devolvia la ruta: los encabezados de grupo aparecian como filas
        /// vacias para cualquier lector de pantalla. Ahora devuelve el nombre
        /// que ya se pinta, asi la fila se anuncia tal como se ve.
        /// </summary>
        public override string ToString()
        {
            return Name;
        }

        /// <summary>Segunda linea de la fila: subcarpetas, repo git y antiguedad.</summary>
        internal string BuildNote()
        {
            List<string> parts = new List<string>();
            if (IsGit) { parts.Add("repo git"); }
            if (Subfolders > 0) { parts.Add(Subfolders + (Subfolders == 1 ? " subcarpeta" : " subcarpetas")); }
            if (Files > 0) { parts.Add(Files + (Files == 1 ? " archivo" : " archivos")); }
            if (!string.IsNullOrEmpty(LastUsed)) { parts.Add("usada " + LastUsed); }
            return string.Join("  |  ", parts.ToArray());
        }
    }

    internal sealed class WorkspacePickerForm : Form
    {
        private readonly List<EcWorkspaceEntry> allEntries = new List<EcWorkspaceEntry>();
        private readonly List<EcWorkspaceEntry> visibleEntries = new List<EcWorkspaceEntry>();
        private readonly TextBox searchBox;
        private readonly Label searchPlaceholder;
        private readonly ListBox listBox;
        private readonly Label detailLabel;
        private readonly Label headerHint;
        private readonly TextBox manualBox;
        private readonly Label manualStatus;
        private readonly CheckBox nestedBox;
        private readonly Button useButton;
        private readonly string sessionWorkspace;
        private readonly bool allowCustom;
        private string browseRoot = "";
        private readonly Font nameFont = new Font("Segoe UI Semibold", 9.5F);
        private readonly Font noteFont = new Font("Segoe UI", 8F);
        private readonly Font metaFont = new Font("Segoe UI", 8F);
        private readonly Font badgeFont = new Font("Segoe UI Semibold", 7F, FontStyle.Bold);
        private readonly Font headFont = new Font("Segoe UI Semibold", 7.5F);

        /// <summary>
        /// allowCustom = true cuando el worker espera una respuesta de la GUI: en ese
        /// caso la ruta elegida fuera de la lista vuelve como valor libre, para que
        /// el worker la aplique sin depender de la lista.
        /// </summary>
        internal WorkspacePickerForm(List<EcWorkspaceEntry> entries, string activeWorkspace, bool allowCustom)
        {
            if (entries != null)
            {
                allEntries.AddRange(entries);
                foreach (EcWorkspaceEntry item in allEntries) { item.IsCustom = false; }
            }
            sessionWorkspace = activeWorkspace ?? "";
            browseRoot = sessionWorkspace;
            this.allowCustom = allowCustom;

            Text = "EC CLI - Cambiar de workspace";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(820, 610);
            MinimumSize = new Size(720, 540);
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
            root.RowCount = 8;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 58F));   // cabecera
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44F));   // buscador + opciones
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));   // lista
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 88F));   // detalle
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46F));   // ruta manual
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 48F));   // botones
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 26F));   // pie
            root.BackColor = EcTheme.Surface;
            card.Controls.Add(root);

            // Cabecera: titulo + carpeta en exploracion + cierre propio.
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
            title.Text = "Cambiar de workspace";
            title.Font = new Font("Segoe UI Semibold", 13F);
            title.ForeColor = EcTheme.Text;
            title.BackColor = EcTheme.SurfaceRaised;
            headerText.Controls.Add(title);

            headerHint = new Label();
            headerHint.AutoSize = false;
            headerHint.Bounds = new Rectangle(17, 34, 620, 16);
            headerHint.Text = BuildHeaderHint();
            headerHint.Font = new Font("Segoe UI Semibold", 7.5F);
            headerHint.ForeColor = EcTheme.Cyan;
            headerHint.BackColor = EcTheme.SurfaceRaised;
            headerText.Controls.Add(headerHint);

            Button headerClose = EcControls.SecondaryButton("X");
            headerClose.Size = new Size(40, 28);
            headerClose.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            headerClose.Margin = new Padding(0, 14, 12, 0);
            headerClose.AccessibleName = "Cerrar selector de workspace";
            headerClose.Click += delegate { CloseWithCancel(); };
            header.Controls.Add(headerClose, 1, 0);

            // Buscador + conmutador de subcarpetas anidadas.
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
            searchBox.Bounds = new Rectangle(34, 11, 470, 24);
            searchBox.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            searchBox.BackColor = EcTheme.Terminal;
            searchBox.ForeColor = EcTheme.Text;
            searchBox.BorderStyle = BorderStyle.FixedSingle;
            searchBox.Font = new Font("Segoe UI", 10F);
            searchBox.AccessibleName = "Buscar carpeta por nombre o ruta";
            searchBox.TextChanged += delegate { ApplyFilter(); };
            searchHost.Controls.Add(searchBox);

            searchPlaceholder = new Label();
            searchPlaceholder.AutoSize = true;
            searchPlaceholder.Location = new Point(38, 13);
            searchPlaceholder.Text = "Buscar carpeta por nombre o ruta...";
            searchPlaceholder.Font = new Font("Segoe UI", 9.5F);
            searchPlaceholder.ForeColor = EcTheme.MutedDim;
            searchPlaceholder.BackColor = EcTheme.Terminal;
            searchPlaceholder.Click += delegate { searchBox.Focus(); };
            searchHost.Controls.Add(searchPlaceholder);
            searchPlaceholder.BringToFront();

            nestedBox = new CheckBox();
            nestedBox.AutoSize = true;
            nestedBox.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            nestedBox.Bounds = new Rectangle(560, 13, 240, 20);
            nestedBox.Text = "Incluir subcarpetas anidadas";
            nestedBox.Font = new Font("Segoe UI", 8.5F);
            nestedBox.ForeColor = EcTheme.Muted;
            nestedBox.BackColor = EcTheme.Surface;
            nestedBox.Checked = false;
            nestedBox.CheckedChanged += delegate { ReloadCandidates(); };
            searchHost.Controls.Add(nestedBox);

            // Lista
            listBox = new ListBox();
            listBox.Dock = DockStyle.Fill;
            listBox.BackColor = EcTheme.Terminal;
            listBox.ForeColor = EcTheme.Text;
            listBox.BorderStyle = BorderStyle.None;
            listBox.IntegralHeight = false;
            listBox.DrawMode = DrawMode.OwnerDrawVariable;
            listBox.Font = new Font("Segoe UI", 9F);
            listBox.AccessibleName = "Carpetas disponibles para el workspace";
            listBox.DrawItem += OnDrawItem;
            listBox.MeasureItem += OnMeasureItem;
            listBox.SelectedIndexChanged += delegate { UpdateDetail(); };
            listBox.MouseDoubleClick += delegate { AcceptSelection(); };
            listBox.MouseDown += OnListMouseDown;
            listBox.HandleCreated += delegate { EcTheme.ApplyNativeDarkMode(listBox); };
            root.Controls.Add(listBox, 0, 2);

            ToolTip listToolTip = new ToolTip();
            listToolTip.InitialDelay = 400;
            listToolTip.ReshowDelay = 120;
            listBox.MouseMove += delegate(object sender, MouseEventArgs e)
            {
                int index = listBox.IndexFromPoint(e.Location);
                if (index < 0 || index >= visibleEntries.Count) { listToolTip.SetToolTip(listBox, ""); return; }
                EcWorkspaceEntry row = visibleEntries[index];
                listToolTip.SetToolTip(listBox, row.IsHeader ? row.Name : (row.Path + "  (doble clic usa, boton derecho mas opciones)"));
            };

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

            // Ruta manual: pegar o escribir una ruta que no este en la lista.
            TableLayoutPanel manualHost = new TableLayoutPanel();
            manualHost.Dock = DockStyle.Fill;
            manualHost.ColumnCount = 4;
            manualHost.RowCount = 1;
            manualHost.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96F));
            manualHost.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            manualHost.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 118F));
            manualHost.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 122F));
            manualHost.BackColor = EcTheme.Surface;
            manualHost.Padding = new Padding(16, 6, 16, 4);
            root.Controls.Add(manualHost, 0, 4);

            Label manualLabel = new Label();
            manualLabel.Dock = DockStyle.Fill;
            manualLabel.Text = "Ruta manual";
            manualLabel.TextAlign = ContentAlignment.MiddleLeft;
            manualLabel.ForeColor = EcTheme.Muted;
            manualLabel.Font = new Font("Segoe UI Semibold", 8.5F);
            manualLabel.BackColor = EcTheme.Surface;
            manualHost.Controls.Add(manualLabel, 0, 0);

            manualBox = new TextBox();
            manualBox.Dock = DockStyle.Fill;
            manualBox.BackColor = EcTheme.Terminal;
            manualBox.ForeColor = EcTheme.Text;
            manualBox.BorderStyle = BorderStyle.FixedSingle;
            manualBox.Font = new Font("Consolas", 9.5F);
            manualBox.AccessibleName = "Escribir la ruta del workspace";
            manualBox.Margin = new Padding(0, 4, 8, 4);
            manualBox.TextChanged += delegate { UpdateManualStatus(); };
            manualBox.KeyDown += OnManualKeyDown;
            manualHost.Controls.Add(manualBox, 1, 0);

            manualStatus = new Label();
            manualStatus.Dock = DockStyle.Fill;
            manualStatus.Text = "";
            manualStatus.TextAlign = ContentAlignment.MiddleLeft;
            manualStatus.ForeColor = EcTheme.MutedDim;
            manualStatus.Font = new Font("Segoe UI", 8F);
            manualStatus.BackColor = EcTheme.Surface;
            manualHost.Controls.Add(manualStatus, 2, 0);

            Button manualButton = EcControls.SecondaryButton("USAR RUTA");
            manualButton.Size = new Size(112, 28);
            manualButton.Dock = DockStyle.Right;
            manualButton.Margin = new Padding(0, 2, 0, 2);
            manualButton.AccessibleName = "Usar la ruta escrita a mano";
            manualButton.Click += delegate { UseManualPath(); };
            manualHost.Controls.Add(manualButton, 3, 0);

            // Botones de accion
            Panel actionsHost = new Panel();
            actionsHost.Dock = DockStyle.Fill;
            actionsHost.BackColor = EcTheme.SurfaceRaised;
            root.Controls.Add(actionsHost, 0, 5);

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
            closeButton.AccessibleName = "Cerrar sin cambiar de workspace";
            closeButton.Click += delegate { CloseWithCancel(); };

            useButton = EcControls.PrimaryButton("USAR WORKSPACE");
            useButton.Size = new Size(148, 34);
            useButton.AccessibleName = "Usar la carpeta seleccionada";
            useButton.Click += delegate { AcceptSelection(); };

            Button upButton = EcControls.SecondaryButton("SUBIR NIVEL");
            upButton.Size = new Size(130, 34);
            upButton.AccessibleName = "Ver la carpeta padre";
            upButton.Click += delegate { GoUpOneLevel(); };

            Button exploreButton = EcControls.SecondaryButton("EXPLORAR CARPETA");
            exploreButton.Size = new Size(150, 34);
            exploreButton.AccessibleName = "Explorar el disco y elegir una carpeta";
            exploreButton.Click += delegate { ExploreFolder(); };

            buttons.Controls.Add(closeButton);
            buttons.Controls.Add(useButton);
            buttons.Controls.Add(upButton);
            buttons.Controls.Add(exploreButton);
            actionsHost.Controls.Add(buttons);
            buttons.BringToFront();

            // Pie: atajos + cantidad de carpetas.
            Panel footerHost = new Panel();
            footerHost.Dock = DockStyle.Fill;
            footerHost.BackColor = EcTheme.Surface;
            root.Controls.Add(footerHost, 0, 6);

            Label footer = new Label();
            footer.Dock = DockStyle.Fill;
            footer.Padding = new Padding(16, 5, 16, 5);
            footer.Text = "Doble clic o Enter usa la carpeta   |   boton derecho: abrir, copiar, entrar   |   Ctrl+E escribe una ruta   |   Esc cancela";
            footer.ForeColor = EcTheme.MutedDim;
            footer.Font = new Font("Segoe UI", 8F);
            footer.BackColor = EcTheme.Surface;
            footerHost.Controls.Add(footer);

            ApplyFilter();
            Shown += delegate { searchBox.Focus(); };
            AcceptButton = useButton;
            CancelButton = closeButton;
        }

        /// <summary>Carpeta elegida. Vacia si el usuario cancelo.</summary>
        internal string SelectedPath { get; private set; }

        /// <summary>
        /// true cuando la ruta no venia de la lista original del worker (se entro en
        /// otra carpeta o se escribio a mano) y debe aceptarse como valor libre.
        /// </summary>
        internal bool SelectedIsCustom { get; private set; }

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
            if (e.KeyCode == Keys.Enter)
            {
                EcWorkspaceEntry row = SelectedRow();
                if (row != null && row.IsHeader)
                {
                    // Enter sobre un encabezado baja a la primera carpeta del grupo.
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    for (int i = listBox.SelectedIndex + 1; i < visibleEntries.Count; i++)
                    {
                        if (!visibleEntries[i].IsHeader)
                        {
                            listBox.SelectedIndex = i;
                            break;
                        }
                    }
                    return;
                }
                return;
            }
            if (e.Control && e.KeyCode == Keys.E)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                manualBox.Focus();
                manualBox.SelectAll();
                return;
            }
            if (e.Control && e.KeyCode == Keys.L)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                searchBox.Focus();
                searchBox.SelectAll();
                return;
            }
            if (e.Control && e.KeyCode == Keys.U)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                GoUpOneLevel();
            }
        }

        private void CloseWithCancel()
        {
            DialogResult = DialogResult.Cancel;
            Close();
        }

        private string BuildHeaderHint()
        {
            string browse = string.IsNullOrEmpty(browseRoot) ? "(sin carpeta)" : browseRoot;
            string hint = "EXPLORANDO   /   " + browse;
            if (!string.IsNullOrEmpty(sessionWorkspace) &&
                !string.Equals(browseRoot, sessionWorkspace, StringComparison.OrdinalIgnoreCase))
            {
                hint += "   /   SESION: " + LeafName(sessionWorkspace);
            }
            return hint;
        }

        private void ReloadCandidates()
        {
            List<EcWorkspaceEntry> fresh = ReadWorkspaceCandidates(browseRoot, sessionWorkspace, nestedBox.Checked);
            if (fresh.Count == 0) { return; }
            foreach (EcWorkspaceEntry item in fresh) { item.IsCustom = true; }
            allEntries.Clear();
            allEntries.AddRange(fresh);
            headerHint.Text = BuildHeaderHint();
            ApplyFilter();
        }

        private void GoUpOneLevel()
        {
            string parent = ReadParent(browseRoot);
            if (string.IsNullOrEmpty(parent) || parent.Equals(browseRoot, StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show(this, browseRoot + Environment.NewLine + "ya es la carpeta mas alta.",
                    "EC CLI", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            browseRoot = parent;
            ReloadCandidates();
        }

        // ------------------------------------------------------------------
        // Filtro y encabezados de grupo
        // ------------------------------------------------------------------

        private static readonly string[] GroupOrder = new string[]
        {
            "Actual", "Recientes", "Carpetas", "Atajos", "Subcarpetas"
        };

        private void ApplyFilter()
        {
            string filter = searchBox.Text.Trim().ToLowerInvariant();
            searchPlaceholder.Visible = searchBox.Text.Length == 0;

            List<EcWorkspaceEntry> matched = new List<EcWorkspaceEntry>();
            foreach (EcWorkspaceEntry entry in allEntries)
            {
                if (filter.Length > 0)
                {
                    string haystack = (entry.Name + " " + entry.Path + " " + entry.Group).ToLowerInvariant();
                    if (haystack.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) { continue; }
                }
                matched.Add(entry);
            }

            visibleEntries.Clear();
            listBox.Items.Clear();

            // Grupos en el orden conocido y, al final, cualquiera que no lo este.
            List<string> orderedGroups = new List<string>(GroupOrder);
            foreach (EcWorkspaceEntry entry in matched)
            {
                bool known = false;
                foreach (string group in orderedGroups)
                {
                    if (entry.Group.Equals(group, StringComparison.OrdinalIgnoreCase)) { known = true; }
                }
                if (!known) { orderedGroups.Add(entry.Group); }
            }

            foreach (string group in orderedGroups)
            {
                List<EcWorkspaceEntry> groupEntries = new List<EcWorkspaceEntry>();
                foreach (EcWorkspaceEntry entry in matched)
                {
                    if (entry.Group.Equals(group, StringComparison.OrdinalIgnoreCase)) { groupEntries.Add(entry); }
                }
                if (groupEntries.Count == 0) { continue; }
                EcWorkspaceEntry header = MakeHeader(group, groupEntries.Count);
                visibleEntries.Add(header);
                listBox.Items.Add(header);
                foreach (EcWorkspaceEntry entry in groupEntries)
                {
                    visibleEntries.Add(entry);
                    listBox.Items.Add(entry);
                }
            }

            if (listBox.Items.Count == 0)
            {
                EcWorkspaceEntry empty = new EcWorkspaceEntry();
                empty.Group = "__empty__";
                empty.Name = filter.Length > 0
                    ? "Ninguna carpeta coincide con '" + searchBox.Text.Trim() + "'."
                    : "No hay carpetas para mostrar. Escribe una ruta abajo o usa EXPLORAR CARPETA.";
                visibleEntries.Add(empty);
                listBox.Items.Add(empty);
            }

            SelectCurrentOrFirst();
            UpdateDetail();
        }

        private EcWorkspaceEntry MakeHeader(string group, int count)
        {
            EcWorkspaceEntry header = new EcWorkspaceEntry();
            header.Group = group;
            header.IsHeader = true;
            header.Name = (GroupLabel(group) + "   (" + count + (count == 1 ? " carpeta)" : " carpetas)")).ToUpperInvariant();
            return header;
        }

        private void SelectCurrentOrFirst()
        {
            int index = -1;
            for (int i = 0; i < visibleEntries.Count; i++)
            {
                if (visibleEntries[i].IsCurrent) { index = i; break; }
            }
            if (index < 0)
            {
                for (int i = 0; i < visibleEntries.Count; i++)
                {
                    if (!visibleEntries[i].IsHeader) { index = i; break; }
                }
            }
            if (index < 0 && listBox.Items.Count > 0) { index = 0; }
            listBox.SelectedIndex = index;
        }

        private EcWorkspaceEntry SelectedRow()
        {
            if (listBox.SelectedIndex < 0 || listBox.SelectedIndex >= visibleEntries.Count) { return null; }
            return visibleEntries[listBox.SelectedIndex];
        }

        private void UpdateDetail()
        {
            EcWorkspaceEntry entry = SelectedRow();
            if (entry == null || entry.IsHeader)
            {
                useButton.Enabled = false;
                detailLabel.Text = "Selecciona una carpeta de la lista para ver su ruta completa.";
                return;
            }

            StringBuilder text = new StringBuilder();
            text.Append(entry.IsCurrent ? "* " : "").Append(entry.Name).Append("   [").Append(GroupLabel(entry.Group)).AppendLine("]");
            text.Append("Ruta: ").AppendLine(entry.Path);
            List<string> state = new List<string>();
            state.Add(entry.Exists ? "carpeta disponible" : "NO EXISTE");
            if (entry.IsGit) { state.Add("repo git"); }
            if (entry.Subfolders > 0) { state.Add(entry.Subfolders + " subcarpetas"); }
            if (entry.Files > 0) { state.Add(entry.Files + " archivos"); }
            if (!string.IsNullOrEmpty(entry.LastUsed)) { state.Add("usada " + entry.LastUsed); }
            text.Append("Estado: ").AppendLine(string.Join("   |   ", state.ToArray()));
            text.Append("El agente solo lee y escribe dentro del workspace elegido.");
            detailLabel.Text = text.ToString();
            useButton.Enabled = entry.Exists;
        }

        private void UpdateManualStatus()
        {
            string value = manualBox.Text.Trim();
            if (value.Length == 0)
            {
                manualStatus.Text = "";
                manualStatus.ForeColor = EcTheme.MutedDim;
                return;
            }
            string resolved = NormalizePath(value);
            if (Directory.Exists(resolved))
            {
                manualStatus.Text = "existe";
                manualStatus.ForeColor = EcTheme.Success;
                return;
            }
            manualStatus.Text = "no existe";
            manualStatus.ForeColor = EcTheme.Warning;
        }

        private void OnManualKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Enter) { return; }
            e.Handled = true;
            e.SuppressKeyPress = true;
            UseManualPath();
        }

        private void UseManualPath()
        {
            string value = manualBox.Text.Trim();
            if (value.Length == 0)
            {
                manualStatus.Text = "escribe una ruta";
                manualStatus.ForeColor = EcTheme.Warning;
                return;
            }
            string resolved = NormalizePath(value);
            if (!Directory.Exists(resolved))
            {
                manualStatus.Text = "no existe";
                manualStatus.ForeColor = EcTheme.Warning;
                MessageBox.Show(this, "La carpeta no existe:" + Environment.NewLine + resolved,
                    "EC CLI", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            SelectedPath = resolved;
            SelectedIsCustom = allowCustom;
            DialogResult = DialogResult.OK;
            Close();
        }

        private void ExploreFolder()
        {
            try
            {
                using (FolderBrowserDialog dialog = new FolderBrowserDialog())
                {
                    dialog.Description = "Elige la carpeta de trabajo (workspace)";
                    dialog.ShowNewFolderButton = true;
                    string start = string.IsNullOrEmpty(browseRoot) ? manualBox.Text.Trim() : browseRoot;
                    if (!string.IsNullOrEmpty(start) && Directory.Exists(start)) { dialog.SelectedPath = start; }
                    if (dialog.ShowDialog(this) == DialogResult.OK && !string.IsNullOrEmpty(dialog.SelectedPath))
                    {
                        SelectedPath = dialog.SelectedPath;
                        SelectedIsCustom = allowCustom;
                        DialogResult = DialogResult.OK;
                        Close();
                    }
                }
            }
            catch (Exception ex)
            {
                Program.LogGuiException("WorkspacePickerExplore", ex);
                MessageBox.Show(this, "No se pudo abrir el explorador de carpetas:" + Environment.NewLine + ex.Message,
                    "EC CLI", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void AcceptSelection()
        {
            EcWorkspaceEntry entry = SelectedRow();
            if (entry == null || entry.IsHeader) { return; }
            if (!entry.Exists)
            {
                MessageBox.Show(this, "La carpeta no existe:" + Environment.NewLine + entry.Path,
                    "EC CLI", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            SelectedPath = entry.Path;
            SelectedIsCustom = entry.IsCustom;
            DialogResult = DialogResult.OK;
            Close();
        }

        private void MoveSelection(int delta)
        {
            if (visibleEntries.Count == 0 || listBox.Items.Count == 0) { return; }
            int index = listBox.SelectedIndex;
            if (index < 0) { index = 0; }
            int target = index;
            for (int i = 0; i < visibleEntries.Count; i++)
            {
                int next = target + delta;
                if (next < 0) { next = visibleEntries.Count - 1; }
                if (next > visibleEntries.Count - 1) { next = 0; }
                target = next;
                if (!visibleEntries[target].IsHeader) { break; }
            }
            listBox.SelectedIndex = target;
            listBox.TopIndex = Math.Max(0, target - 1);
        }

        // ------------------------------------------------------------------
        // Menu contextual de la lista
        // ------------------------------------------------------------------

        private void OnListMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Right) { return; }
            int index = listBox.IndexFromPoint(e.Location);
            if (index >= 0 && index < visibleEntries.Count && !visibleEntries[index].IsHeader)
            {
                listBox.SelectedIndex = index;
            }
            EcWorkspaceEntry row = SelectedRow();
            ContextMenuStrip menu = BuildContextMenu(row);
            menu.Show(listBox, e.Location);
        }

        private ContextMenuStrip BuildContextMenu(EcWorkspaceEntry row)
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.BackColor = EcTheme.SurfaceRaised;
            menu.ForeColor = EcTheme.Muted;
            menu.ShowImageMargin = false;
            menu.Font = new Font("Segoe UI", 9F);
            menu.Renderer = new EcToolStripRenderer(false);

            ToolStripMenuItem useItem = new ToolStripMenuItem("Usar como workspace");
            useItem.Enabled = row != null && row.Exists;
            useItem.Click += delegate { AcceptSelection(); };

            ToolStripMenuItem openItem = new ToolStripMenuItem("Abrir en el explorador");
            openItem.Enabled = row != null && row.Exists;
            openItem.Click += delegate { OpenSelectedInExplorer(); };

            ToolStripMenuItem copyItem = new ToolStripMenuItem("Copiar ruta");
            copyItem.Enabled = row != null;
            copyItem.Click += delegate { CopySelectedPath(); };

            ToolStripMenuItem insideItem = new ToolStripMenuItem("Ver subcarpetas de esta carpeta");
            insideItem.Enabled = row != null && row.Exists &&
                !string.Equals(browseRoot, row.Path, StringComparison.OrdinalIgnoreCase);
            insideItem.Click += delegate { browseRoot = row.Path; ReloadCandidates(); };

            ToolStripMenuItem tailItem = new ToolStripMenuItem("Pegar en ruta manual");
            tailItem.Enabled = row != null;
            tailItem.Click += delegate
            {
                manualBox.Text = row.Path;
                manualBox.Focus();
                manualBox.SelectAll();
                UpdateManualStatus();
            };

            menu.Items.Add(useItem);
            menu.Items.Add(insideItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(openItem);
            menu.Items.Add(copyItem);
            menu.Items.Add(tailItem);
            return menu;
        }

        private void OpenSelectedInExplorer()
        {
            EcWorkspaceEntry row = SelectedRow();
            if (row == null || row.IsHeader || !row.Exists) { return; }
            try
            {
                Process.Start("explorer.exe", "\"" + row.Path + "\"");
            }
            catch (Exception ex)
            {
                Program.LogGuiException("WorkspacePickerOpenExplorer", ex);
                MessageBox.Show(this, "No se pudo abrir el explorador:" + Environment.NewLine + ex.Message,
                    "EC CLI", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void CopySelectedPath()
        {
            EcWorkspaceEntry row = SelectedRow();
            if (row == null || row.IsHeader) { return; }
            try
            {
                Clipboard.SetText(row.Path);
            }
            catch
            {
                try { Clipboard.SetDataObject(row.Path, false); }
                catch (Exception ex) { Program.LogGuiException("WorkspacePickerCopy", ex); }
            }
        }

        // ------------------------------------------------------------------
        // Dibujo de la lista (encabezado de grupo + fila de carpeta)
        // ------------------------------------------------------------------

        private void OnMeasureItem(object sender, MeasureItemEventArgs e)
        {
            EcWorkspaceEntry row = (e.Index < 0 || e.Index >= visibleEntries.Count) ? null : visibleEntries[e.Index];
            if (row == null) { e.ItemHeight = 20; return; }
            if (row.IsHeader) { e.ItemHeight = 22; return; }
            e.ItemHeight = string.IsNullOrEmpty(row.BuildNote()) ? 32 : 42;
        }

        private void OnDrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= visibleEntries.Count) { return; }
            EcWorkspaceEntry entry = visibleEntries[e.Index];
            bool isSelected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;

            using (SolidBrush background = new SolidBrush(isSelected ? EcTheme.CyanSubtle : EcTheme.Terminal))
            {
                e.Graphics.FillRectangle(background, e.Bounds);
            }
            if (entry.IsHeader)
            {
                Rectangle text = new Rectangle(e.Bounds.Left + 14, e.Bounds.Top + 3, e.Bounds.Width - 24, e.Bounds.Height - 6);
                TextRenderer.DrawText(e.Graphics, entry.Name, headFont, text, EcTheme.Cyan,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                using (Pen pen = new Pen(EcTheme.Border))
                {
                    e.Graphics.DrawLine(pen, e.Bounds.Left + 14, e.Bounds.Top, e.Bounds.Right - 8, e.Bounds.Top);
                }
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

            bool empty = entry.Group.Equals("__empty__", StringComparison.OrdinalIgnoreCase);
            if (empty)
            {
                Rectangle emptyBounds = new Rectangle(e.Bounds.Left + 14, e.Bounds.Top, e.Bounds.Width - 24, e.Bounds.Height);
                TextRenderer.DrawText(e.Graphics, entry.Name, noteFont, emptyBounds, EcTheme.MutedDim,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                return;
            }

            // Insignia del grupo: ACT, REC, PAD, ATJ, SUB...
            Color badgeColor = entry.IsCurrent ? EcTheme.Cyan : GroupColor(entry.Group);
            Rectangle badge = new Rectangle(e.Bounds.Left + 14, e.Bounds.Top + 7, 40, 15);
            using (SolidBrush badgeBrush = new SolidBrush(badgeColor))
            {
                e.Graphics.FillRectangle(badgeBrush, badge);
            }
            TextRenderer.DrawText(e.Graphics, GroupBadge(entry.Group), badgeFont,
                badge, EcTheme.OnAccent,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            string displayName = (entry.IsCurrent ? "* " : "") + entry.Name;
            if (!entry.Exists) { displayName = displayName + "  (no existe)"; }
            Rectangle nameBounds = new Rectangle(e.Bounds.Left + 62, e.Bounds.Top + 3, 260, 17);
            TextRenderer.DrawText(e.Graphics, displayName, nameFont, nameBounds,
                entry.Exists ? EcTheme.Text : EcTheme.Warning,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            Rectangle pathBounds = new Rectangle(e.Bounds.Left + 330, e.Bounds.Top + 4, e.Bounds.Width - 344, 15);
            TextRenderer.DrawText(e.Graphics, entry.Path, metaFont, pathBounds, EcTheme.Muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            string note = entry.BuildNote();
            if (!string.IsNullOrEmpty(note))
            {
                Rectangle noteBounds = new Rectangle(e.Bounds.Left + 62, e.Bounds.Top + 21, e.Bounds.Width - 76, 15);
                TextRenderer.DrawText(e.Graphics, note, noteFont, noteBounds, EcTheme.MutedDim,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                nameFont.Dispose();
                noteFont.Dispose();
                metaFont.Dispose();
                badgeFont.Dispose();
                headFont.Dispose();
            }
            base.Dispose(disposing);
        }

        // ------------------------------------------------------------------
        // Grupos
        // ------------------------------------------------------------------

        internal static string GroupBadge(string group)
        {
            string key = (group ?? "").Trim().ToUpperInvariant();
            if (key == "ACTUAL") { return "ACT"; }
            if (key == "RECIENTES") { return "REC"; }
            if (key == "CARPETAS") { return "PAD"; }
            if (key == "ATAJOS") { return "ATJ"; }
            if (key == "SUBCARPETAS") { return "SUB"; }
            if (key == "ACCIONES") { return "ACC"; }
            return "DIR";
        }

        private static Color GroupColor(string group)
        {
            string key = (group ?? "").Trim().ToUpperInvariant();
            if (key == "ACTUAL") { return EcTheme.Cyan; }
            if (key == "RECIENTES") { return EcTheme.Success; }
            if (key == "CARPETAS") { return EcTheme.Muted; }
            if (key == "ATAJOS") { return EcTheme.Warning; }
            if (key == "SUBCARPETAS") { return EcTheme.MutedDim; }
            if (key == "ACCIONES") { return EcTheme.CyanBright; }
            return EcTheme.Muted;
        }

        private static string GroupLabel(string group)
        {
            string key = (group ?? "").Trim().ToUpperInvariant();
            if (key == "ACTUAL") { return "actual"; }
            if (key == "RECIENTES") { return "recientes"; }
            if (key == "CARPETAS") { return "carpeta padre"; }
            if (key == "ATAJOS") { return "atajo"; }
            if (key == "SUBCARPETAS") { return "subcarpeta"; }
            if (key == "ACCIONES") { return "accion"; }
            if (key.Length == 0) { return "carpeta"; }
            return key.ToLowerInvariant();
        }

        // ------------------------------------------------------------------
        // Utilidades de rutas
        // ------------------------------------------------------------------

        /// <summary>Nombre legible de una carpeta (las raices no tienen nombre de archivo).</summary>
        internal static string LeafName(string path)
        {
            if (string.IsNullOrEmpty(path)) { return ""; }
            string trimmed = path.TrimEnd('\\', '/');
            if (trimmed.Length == 0) { return path; }
            string name = Path.GetFileName(trimmed);
            return string.IsNullOrEmpty(name) ? trimmed : name;
        }

        /// <summary>Normaliza una ruta escrita a mano (comillas, variables y separadores).</summary>
        internal static string NormalizePath(string path)
        {
            if (string.IsNullOrEmpty(path)) { return ""; }
            string value = path.Trim();
            if (value.Length >= 2)
            {
                char first = value[0];
                char last = value[value.Length - 1];
                if ((first == '"' && last == '"') || (first == '\'' && last == '\''))
                {
                    value = value.Substring(1, value.Length - 2).Trim();
                }
            }
            try { value = Environment.ExpandEnvironmentVariables(value); }
            catch { }
            if (value == "~") { value = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); }
            else if (value.StartsWith("~\\", StringComparison.Ordinal))
            {
                value = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), value.Substring(2));
            }
            try { return Path.GetFullPath(value); }
            catch { return value; }
        }

        private static string ReadParent(string path)
        {
            try
            {
                DirectoryInfo info = new DirectoryInfo(path);
                if (info.Parent == null) { return ""; }
                return info.Parent.FullName;
            }
            catch { return ""; }
        }

        private static bool IsGitRepository(string path)
        {
            try { return Directory.Exists(Path.Combine(path, ".git")); }
            catch { return false; }
        }

        private static int CountDirectories(string path)
        {
            try { return Directory.GetDirectories(path).Length; }
            catch { return 0; }
        }

        private static int CountFiles(string path)
        {
            try
            {
                string[] files = Directory.GetFiles(path);
                int hidden = 0;
                foreach (string file in files)
                {
                    string name = Path.GetFileName(file);
                    if (name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("Thumbs.db", StringComparison.OrdinalIgnoreCase)) { hidden++; }
                }
                return files.Length - hidden;
            }
            catch { return 0; }
        }

        private static string RelativeTime(DateTime when)
        {
            TimeSpan span = DateTime.Now - when;
            if (span.TotalMinutes < 1) { return "hace instantes"; }
            if (span.TotalHours < 1) { return "hace " + (int)Math.Round(span.TotalMinutes) + " min"; }
            if (span.TotalDays < 1) { return "hace " + (int)Math.Round(span.TotalHours) + " h"; }
            int days = (int)Math.Floor(span.TotalDays);
            if (days < 30) { return "hace " + days + (days == 1 ? " dia" : " dias"); }
            int months = (int)Math.Floor(days / 30.0);
            if (months < 12) { return "hace " + months + (months == 1 ? " mes" : " meses"); }
            int years = (int)Math.Floor(days / 365.0);
            return "hace " + years + (years == 1 ? " anio" : " anios");
        }

        // ------------------------------------------------------------------
        // Armado de la lista
        // ------------------------------------------------------------------

        /// <summary>Lista de carpetas de la sesion (sin navegar dentro de la lista).</summary>
        internal static List<EcWorkspaceEntry> ReadWorkspaceCandidates(string currentWorkspace)
        {
            return ReadWorkspaceCandidates(currentWorkspace, currentWorkspace, false);
        }

        /// <summary>
        /// Arma la lista sin tocar el worker: carpeta en exploracion, workspace de la
        /// sesion, recientes (data/ui-state.json), carpeta padre, atajos del sistema y
        /// subcarpetas. Con includeNested tambien se agregn las subcarpetas de las
        /// subcarpetas (un nivel mas).
        /// </summary>
        internal static List<EcWorkspaceEntry> ReadWorkspaceCandidates(string browseRoot, string sessionWorkspace, bool includeNested)
        {
            List<EcWorkspaceEntry> entries = new List<EcWorkspaceEntry>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, DateTime> recentTimes = ReadRecentWorkspaces();

            string root = NormalizePath(browseRoot);
            if (string.IsNullOrEmpty(root)) { root = NormalizePath(sessionWorkspace); }
            if (string.IsNullOrEmpty(root)) { root = ReadConfiguredRoot(); }
            if (string.IsNullOrEmpty(root)) { root = NormalizePath(AppDomain.CurrentDomain.BaseDirectory); }

            string session = NormalizePath(sessionWorkspace);
            bool sessionInRoot = string.Equals(session, root, StringComparison.OrdinalIgnoreCase);

            AddEntry(entries, seen, root, "Actual",
                sessionInRoot ? "Carpeta de trabajo activa de la sesion" : "Carpeta que estas explorando",
                sessionInRoot, recentTimes);

            if (!string.IsNullOrEmpty(session) && !sessionInRoot)
            {
                AddEntry(entries, seen, session, "Actual", "Workspace activo de la sesion", false, recentTimes);
            }

            foreach (KeyValuePair<string, DateTime> recent in recentTimes)
            {
                if (!Directory.Exists(recent.Key)) { continue; }
                AddEntry(entries, seen, recent.Key, "Recientes", "Usada recientemente", false, recentTimes);
            }

            string parent = ReadParent(root);
            if (!string.IsNullOrEmpty(parent)) { AddEntry(entries, seen, parent, "Carpetas", "Carpeta padre", false, recentTimes); }

            foreach (string shortcut in ReadShortcuts())
            {
                if (!Directory.Exists(shortcut)) { continue; }
                AddEntry(entries, seen, shortcut, "Atajos", "Atajo del sistema", false, recentTimes);
            }

            if (Directory.Exists(root))
            {
                List<string> children = new List<string>();
                try
                {
                    children.AddRange(Directory.GetDirectories(root));
                }
                catch { }
                children.Sort(StringComparer.OrdinalIgnoreCase);
                int limit = Math.Min(children.Count, 60);
                for (int i = 0; i < limit; i++)
                {
                    AddEntry(entries, seen, children[i], "Subcarpetas", "Subcarpeta de la carpeta abierta", false, recentTimes);
                }

                if (includeNested)
                {
                    for (int i = 0; i < limit; i++)
                    {
                        string child = children[i];
                        List<string> grandchildren = new List<string>();
                        try { grandchildren.AddRange(Directory.GetDirectories(child)); }
                        catch { }
                        grandchildren.Sort(StringComparer.OrdinalIgnoreCase);
                        int inner = Math.Min(grandchildren.Count, 20);
                        for (int j = 0; j < inner; j++)
                        {
                            AddEntry(entries, seen, grandchildren[j], "Subcarpetas", "Subcarpeta anidada", false, recentTimes);
                        }
                    }
                }
            }

            DisambiguateNames(entries);
            return entries;
        }

        /// <summary>
        /// Windows puede tener dos carpetas con el mismo nombre (por ejemplo, el
        /// escritorio local y el de OneDrive). Cuando eso pasa se agrega el nombre
        /// de la carpeta padre, para que las dos filas se distingan de un vistazo.
        /// </summary>
        internal static void DisambiguateNames(List<EcWorkspaceEntry> entries)
        {
            if (entries == null || entries.Count < 2) { return; }
            Dictionary<string, int> counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (EcWorkspaceEntry entry in entries)
            {
                string key = (entry.Name ?? "").Trim();
                if (key.Length == 0) { continue; }
                if (counts.ContainsKey(key)) { counts[key] = counts[key] + 1; }
                else { counts[key] = 1; }
            }
            foreach (EcWorkspaceEntry entry in entries)
            {
                string key = (entry.Name ?? "").Trim();
                if (key.Length == 0) { continue; }
                if (!counts.ContainsKey(key) || counts[key] < 2) { continue; }
                string parent = LeafName(ReadParent(entry.Path));
                if (string.IsNullOrEmpty(parent) || parent.Equals(key, StringComparison.OrdinalIgnoreCase)) { continue; }
                entry.Name = key + "  (" + parent + ")";
            }
        }

        /// <summary>Convierte las opciones que envia el worker en filas del selector.</summary>
        internal static List<EcWorkspaceEntry> ReadBridgeEntries(SelectOption[] options, string activeWorkspace)
        {
            List<EcWorkspaceEntry> entries = new List<EcWorkspaceEntry>();
            if (options == null) { return entries; }
            foreach (SelectOption option in options)
            {
                if (option == null) { continue; }
                string value = option.value ?? "";
                // El worker ofrece '__manual__' para la consola; la GUI tiene su propio
                // campo de ruta, asi que esa opcion no se muestra.
                if (value.Length == 0 || value == "__manual__") { continue; }
                EcWorkspaceEntry entry = new EcWorkspaceEntry();
                entry.Path = value;
                entry.Name = LeafName(value);
                if (entry.Name.Length == 0) { entry.Name = value; }
                entry.Group = option.group ?? "";
                entry.Description = option.description ?? value;
                entry.Exists = Directory.Exists(value);
                entry.IsCurrent = !string.IsNullOrEmpty(activeWorkspace) &&
                    string.Equals(NormalizePath(value), NormalizePath(activeWorkspace), StringComparison.OrdinalIgnoreCase);
                if (entry.Exists)
                {
                    entry.IsGit = IsGitRepository(entry.Path);
                    entry.Subfolders = CountDirectories(entry.Path);
                    entry.Files = CountFiles(entry.Path);
                }
                entries.Add(entry);
            }
            DisambiguateNames(entries);
            return entries;
        }

        private static void AddEntry(List<EcWorkspaceEntry> entries, HashSet<string> seen,
            string path, string group, string description, bool isCurrent,
            Dictionary<string, DateTime> recentTimes)
        {
            if (string.IsNullOrEmpty(path)) { return; }
            string full = NormalizePath(path);
            if (!seen.Add(full)) { return; }
            EcWorkspaceEntry entry = new EcWorkspaceEntry();
            entry.Path = full;
            entry.Name = LeafName(full);
            if (entry.Name.Length == 0) { entry.Name = full; }
            entry.Group = group;
            entry.Description = description;
            entry.Exists = Directory.Exists(full);
            entry.IsCurrent = isCurrent;
            entry.IsGit = entry.Exists && IsGitRepository(full);
            entry.Subfolders = entry.Exists ? CountDirectories(full) : 0;
            entry.Files = entry.Exists ? CountFiles(full) : 0;
            DateTime when;
            if (recentTimes.TryGetValue(full, out when)) { entry.LastUsed = RelativeTime(when); }
            entries.Add(entry);
        }

        private static List<string> ReadShortcuts()
        {
            List<string> shortcuts = new List<string>();
            string profile = "";
            try { profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); } catch { }
            if (!string.IsNullOrEmpty(profile)) { shortcuts.Add(profile); }
            try { shortcuts.Add(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)); } catch { }
            try { shortcuts.Add(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)); } catch { }
            try { shortcuts.Add(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)); } catch { }
            // .NET Framework no tiene SpecialFolder.Downloads: se arma a mano.
            if (!string.IsNullOrEmpty(profile))
            {
                string downloads = Path.Combine(profile, "Downloads");
                if (Directory.Exists(downloads)) { shortcuts.Add(downloads); }
            }
            return shortcuts;
        }

        private static string ReadConfiguredRoot()
        {
            try
            {
                string configPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config", "ec.config.json");
                if (!File.Exists(configPath)) { return ""; }
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                Dictionary<string, object> config = serializer.DeserializeObject(File.ReadAllText(configPath)) as Dictionary<string, object>;
                if (config == null || !config.ContainsKey("workspace")) { return ""; }
                Dictionary<string, object> workspace = config["workspace"] as Dictionary<string, object>;
                if (workspace == null || !workspace.ContainsKey("roots")) { return ""; }
                object[] roots = workspace["roots"] as object[];
                if (roots == null || roots.Length == 0) { return ""; }
                string root = roots[0].ToString();
                if (Path.IsPathRooted(root)) { return root; }
                string baseDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\', '/');
                return Path.GetFullPath(Path.Combine(baseDir, root));
            }
            catch { return ""; }
        }

        private static Dictionary<string, DateTime> ReadRecentWorkspaces()
        {
            Dictionary<string, DateTime> paths = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string statePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data", "ui-state.json");
                if (!File.Exists(statePath)) { return paths; }
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                Dictionary<string, object> state = serializer.DeserializeObject(File.ReadAllText(statePath)) as Dictionary<string, object>;
                if (state == null || !state.ContainsKey("recentWorkspaces")) { return paths; }
                object[] recent = state["recentWorkspaces"] as object[];
                if (recent == null) { return paths; }
                foreach (object item in recent)
                {
                    Dictionary<string, object> entry = item as Dictionary<string, object>;
                    if (entry == null || !entry.ContainsKey("path")) { continue; }
                    string path = entry["path"].ToString();
                    if (string.IsNullOrEmpty(path)) { continue; }
                    string full = NormalizePath(path);
                    DateTime when = DateTime.MinValue;
                    if (entry.ContainsKey("lastUsed"))
                    {
                        try { when = DateTime.Parse(entry["lastUsed"].ToString()); }
                        catch { when = DateTime.MinValue; }
                    }
                    if (!paths.ContainsKey(full)) { paths[full] = when; }
                }
            }
            catch { }
            return paths;
        }
    }
}