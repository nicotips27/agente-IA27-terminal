// EC.GuiModels.cs - Selector rapido de modelo para el composer (local o API).
// Lista los modelos locales reales (config/models.json + GGUF presentes en models/)
// y los modelos API declarados en config/ec.config.json, para cambiar de modelo
// sin salir del campo de mensaje.
// Compila con csc.exe de .NET Framework 4.x. Codigo ASCII puro, sin BOM, finales LF.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Estalingrado.EcCli
{
    internal sealed class EcModelEntry
    {
        internal string Id;
        internal string Name;
        internal string Kind = "local";
        internal string ProviderName = "";
        internal string ApiKeyEnv = "";
        internal bool ApiKeyReady = true;
        internal string ContextLabel = "";
        internal string SizeLabel = "";
        internal string License = "";
        internal string Path = "";
        internal string Parameters = "";
        internal string Quantization = "";

        public override string ToString()
        {
            return Id;
        }
    }

    internal sealed class ModelPickerForm : Form
    {
        private readonly List<EcModelEntry> allEntries = new List<EcModelEntry>();
        private readonly List<EcModelEntry> visibleEntries = new List<EcModelEntry>();
        private readonly TextBox searchBox;
        private readonly Label searchPlaceholder;
        private readonly ListBox listBox;
        private readonly Label detailLabel;
        private readonly Label headerHint;
        private readonly CheckBox onlyAvailable;
        private readonly Button useButton;
        private readonly Action configureAction;
        private readonly string activeModelId;
        private readonly Font commandFont = new Font("Segoe UI Semibold", 9.5F);
        private readonly Font descriptionFont = new Font("Segoe UI", 9F);
        private readonly Font metaFont = new Font("Segoe UI", 8F);
        private readonly Font badgeFont = new Font("Segoe UI Semibold", 7F, FontStyle.Bold);

        internal ModelPickerForm(List<EcModelEntry> entries, string activeModelId, Action configureAction)
        {
            if (entries != null) { allEntries.AddRange(entries); }
            this.activeModelId = activeModelId ?? "";
            this.configureAction = configureAction;

            Text = "EC CLI - Cambiar de modelo";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(840, 580);
            MinimumSize = new Size(720, 500);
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
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));   // buscador
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));   // lista
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 88F));   // detalle
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46F));   // botones
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 26F));   // pie
            root.BackColor = EcTheme.Surface;
            root.Padding = new Padding(0, 0, 0, 0);
            card.Controls.Add(root);

            // Cabecera: titulo + boton de cierre propio (la ventana no tiene marco).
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
            title.Location = new Point(16, 12);
            title.Text = "Cambiar de modelo";
            title.Font = new Font("Segoe UI Semibold", 13F);
            title.ForeColor = EcTheme.Text;
            title.BackColor = EcTheme.SurfaceRaised;
            headerText.Controls.Add(title);

            headerHint = new Label();
            headerHint.AutoSize = true;
            headerHint.Location = new Point(17, 36);
            headerHint.Text = "MODELOS LOCALES Y POR API   /   ELEGI Y PULSA USAR MODELO";
            headerHint.Font = new Font("Segoe UI Semibold", 7.5F);
            headerHint.ForeColor = EcTheme.Cyan;
            headerHint.BackColor = EcTheme.SurfaceRaised;
            headerText.Controls.Add(headerHint);

            Button headerClose = EcControls.SecondaryButton("X");
            headerClose.Size = new Size(40, 28);
            headerClose.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            headerClose.Margin = new Padding(0, 14, 12, 0);
            headerClose.AccessibleName = "Cerrar selector de modelos";
            headerClose.Click += delegate { CloseWithCancel(); };
            header.Controls.Add(headerClose, 1, 0);

            // Buscador + filtro
            Panel searchHost = new Panel();
            searchHost.Dock = DockStyle.Fill;
            searchHost.BackColor = EcTheme.Surface;
            root.Controls.Add(searchHost, 0, 1);

            Label searchMark = new Label();
            searchMark.AutoSize = true;
            searchMark.Location = new Point(16, 13);
            searchMark.Text = ">";
            searchMark.Font = new Font("Consolas", 11F, FontStyle.Bold);
            searchMark.ForeColor = EcTheme.Cyan;
            searchMark.BackColor = EcTheme.Terminal;
            searchHost.Controls.Add(searchMark);

            searchBox = new TextBox();
            searchBox.Bounds = new Rectangle(34, 11, 380, 24);
            searchBox.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            searchBox.BackColor = EcTheme.Terminal;
            searchBox.ForeColor = EcTheme.Text;
            searchBox.BorderStyle = BorderStyle.FixedSingle;
            searchBox.Font = new Font("Segoe UI", 10F);
            searchBox.AccessibleName = "Buscar modelo";
            searchBox.TextChanged += delegate { ApplyFilter(); };
            searchHost.Controls.Add(searchBox);

            searchPlaceholder = new Label();
            searchPlaceholder.AutoSize = true;
            searchPlaceholder.Location = new Point(38, 13);
            searchPlaceholder.Text = "Buscar por nombre, id o proveedor...";
            searchPlaceholder.Font = new Font("Segoe UI", 9.5F);
            searchPlaceholder.ForeColor = EcTheme.MutedDim;
            searchPlaceholder.BackColor = EcTheme.Terminal;
            searchPlaceholder.Click += delegate { searchBox.Focus(); };
            searchHost.Controls.Add(searchPlaceholder);
            searchPlaceholder.BringToFront();

            onlyAvailable = new CheckBox();
            onlyAvailable.AutoSize = true;
            onlyAvailable.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            onlyAvailable.Bounds = new Rectangle(430, 12, 190, 22);
            onlyAvailable.Text = "Solo con clave lista";
            onlyAvailable.Font = new Font("Segoe UI", 9F);
            onlyAvailable.ForeColor = EcTheme.Text;
            onlyAvailable.BackColor = EcTheme.Surface;
            onlyAvailable.Checked = false;
            onlyAvailable.CheckedChanged += delegate { ApplyFilter(); };
            searchHost.Controls.Add(onlyAvailable);

            // Lista
            listBox = new ListBox();
            listBox.Dock = DockStyle.Fill;
            listBox.BackColor = EcTheme.Terminal;
            listBox.ForeColor = EcTheme.Text;
            listBox.BorderStyle = BorderStyle.None;
            listBox.IntegralHeight = false;
            listBox.DrawMode = DrawMode.OwnerDrawFixed;
            listBox.ItemHeight = 48;
            listBox.Font = new Font("Segoe UI", 9F);
            listBox.AccessibleName = "Modelos disponibles";
            listBox.DrawItem += OnDrawEntry;
            listBox.SelectedIndexChanged += delegate { UpdateDetail(); };
            listBox.MouseDoubleClick += delegate { AcceptSelection(); };
            listBox.HandleCreated += delegate { EcTheme.ApplyNativeDarkMode(listBox); };
            root.Controls.Add(listBox, 0, 2);

            // Detalle (fila propia: nunca puede quedar tapado por los botones).
            Panel detailHost = new Panel();
            detailHost.Dock = DockStyle.Fill;
            detailHost.BackColor = EcTheme.SurfaceRaised;
            root.Controls.Add(detailHost, 0, 3);

            detailLabel = new Label();
            detailLabel.Dock = DockStyle.Fill;
            detailLabel.Padding = new Padding(16, 6, 16, 6);
            detailLabel.ForeColor = EcTheme.Muted;
            detailLabel.Font = new Font("Segoe UI", 9F);
            detailLabel.BackColor = EcTheme.SurfaceRaised;
            detailHost.Controls.Add(detailLabel);

            // Botones: panel con autoajuste a la derecha de su propia fila. Antes se
            // anclaban al fondo de la fila de detalle y se solapaban con la lista, por
            // lo que el clic en CANCELAR lo recibia la lista y la ventana no cerraba.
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
            closeButton.AccessibleName = "Cerrar sin cambiar de modelo";
            closeButton.Click += delegate { CloseWithCancel(); };

            useButton = EcControls.PrimaryButton("USAR MODELO");
            useButton.AccessibleName = "Usar el modelo seleccionado";
            useButton.Click += delegate { AcceptSelection(); };

            Button configureButton = EcControls.SecondaryButton("CONFIGURAR MODELOS API");
            configureButton.Size = new Size(190, 34);
            configureButton.AccessibleName = "Abrir configuracion de modelos API";
            configureButton.Click += delegate { OpenConfiguration(); };

            buttons.Controls.Add(closeButton);
            buttons.Controls.Add(useButton);
            buttons.Controls.Add(configureButton);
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
            footer.Text = "Doble clic o Enter usa el modelo   |   Esc o CANCELAR cierra   |   las claves se guardan en tu usuario de Windows";
            footer.ForeColor = EcTheme.MutedDim;
            footer.Font = new Font("Segoe UI", 8F);
            footer.BackColor = EcTheme.Surface;
            footerHost.Controls.Add(footer);

            ApplyFilter();
            Shown += delegate { searchBox.Focus(); };
            AcceptButton = useButton;
            CancelButton = closeButton;
        }

        internal string SelectedModelId { get; private set; }
        internal EcModelEntry SelectedEntry { get; private set; }

        /// <summary>Recarga la lista sin cerrar la ventana (tras cambiar la configuracion).</summary>
        internal void ReloadEntries(List<EcModelEntry> entries)
        {
            allEntries.Clear();
            if (entries != null) { allEntries.AddRange(entries); }
            ApplyFilter();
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
            if (e.KeyCode == Keys.Enter)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                AcceptSelection();
                return;
            }
            if (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                MoveSelection(e.KeyCode == Keys.Down ? 1 : -1);
            }
        }

        private void CloseWithCancel()
        {
            DialogResult = DialogResult.Cancel;
            Close();
        }

        private void OpenConfiguration()
        {
            if (configureAction == null) { return; }
            try
            {
                configureAction();
                ReloadEntries(ReadAvailableModels());
                headerHint.Text = "LISTA ACTUALIZADA   /   MODELOS LOCALES Y POR API";
            }
            catch (Exception ex)
            {
                Program.LogGuiException("ModelPickerConfigure", ex);
                headerHint.Text = "NO SE PUDO ABRIR LA CONFIGURACION";
            }
        }

        private void ApplyFilter()
        {
            string filter = searchBox.Text.Trim().ToLowerInvariant();
            searchPlaceholder.Visible = searchBox.Text.Length == 0;
            string preferredId = null;
            if (listBox.SelectedIndex >= 0 && listBox.SelectedIndex < visibleEntries.Count)
            {
                preferredId = visibleEntries[listBox.SelectedIndex].Id;
            }

            visibleEntries.Clear();
            listBox.Items.Clear();
            foreach (EcModelEntry entry in allEntries)
            {
                if (onlyAvailable.Checked && entry.Kind == "api" && !entry.ApiKeyReady) { continue; }
                if (filter.Length > 0)
                {
                    string haystack = (entry.Id + " " + entry.Name + " " + entry.ProviderName + " " + entry.License).ToLowerInvariant();
                    if (haystack.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) { continue; }
                }
                visibleEntries.Add(entry);
                listBox.Items.Add(entry);
            }

            if (listBox.Items.Count > 0)
            {
                int selected = -1;
                for (int i = 0; i < visibleEntries.Count; i++)
                {
                    if ((!String.IsNullOrEmpty(preferredId) && String.Equals(preferredId, visibleEntries[i].Id, StringComparison.OrdinalIgnoreCase)) ||
                        (String.IsNullOrEmpty(preferredId) && IsActive(visibleEntries[i])))
                    {
                        selected = i;
                        break;
                    }
                }
                listBox.SelectedIndex = selected >= 0 ? selected : 0;
            }
            UpdateDetail();
        }

        private void UpdateDetail()
        {
            if (allEntries.Count == 0)
            {
                useButton.Enabled = false;
                detailLabel.Text = "No hay modelos disponibles.\r\nPulsa CONFIGURAR MODELOS API para agregar un proveedor o un modelo remoto.";
                return;
            }
            if (listBox.SelectedIndex < 0 || listBox.SelectedIndex >= visibleEntries.Count)
            {
                useButton.Enabled = false;
                detailLabel.Text = "Ningun modelo coincide con el filtro.\r\nPrueba con otro nombre, id o proveedor.";
                return;
            }

            useButton.Enabled = true;
            EcModelEntry entry = visibleEntries[listBox.SelectedIndex];
            StringBuilder text = new StringBuilder();
            text.Append(entry.Name).Append("   [").Append(entry.Kind == "api" ? "API" : "LOCAL").Append("]");
            if (IsActive(entry)) { text.Append("   ACTIVO"); }
            text.AppendLine();
            text.Append("Id: ").AppendLine(entry.Id);
            if (entry.Kind == "api")
            {
                text.Append("Proveedor: ").Append(entry.ProviderName);
                text.Append("   |   Contexto: ").AppendLine(entry.ContextLabel);
                text.Append("Clave: ").Append(entry.ApiKeyReady ? ("lista (" + entry.ApiKeyEnv + ")") : ("FALTA " + entry.ApiKeyEnv));
                text.Append("   |   Licencia: ").Append(entry.License);
            }
            else
            {
                text.Append("Tamano: ").Append(entry.SizeLabel);
                if (!String.IsNullOrEmpty(entry.Quantization)) { text.Append("   |   ").Append(entry.Quantization); }
                if (!String.IsNullOrEmpty(entry.Parameters)) { text.Append("   |   ").Append(entry.Parameters); }
                text.Append("   |   Contexto: ").AppendLine(entry.ContextLabel);
                text.Append("Licencia: ").Append(entry.License);
                if (!String.IsNullOrEmpty(entry.Path)) { text.Append("   |   Archivo: ").Append(entry.Path); }
            }
            detailLabel.Text = text.ToString();
        }

        private bool IsActive(EcModelEntry entry)
        {
            return !String.IsNullOrEmpty(activeModelId) &&
                String.Equals(activeModelId, entry.Id, StringComparison.OrdinalIgnoreCase);
        }

        private void MoveSelection(int delta)
        {
            if (listBox.Items.Count == 0) { return; }
            int index = listBox.SelectedIndex + delta;
            if (index < 0) { index = listBox.Items.Count - 1; }
            if (index >= listBox.Items.Count) { index = 0; }
            listBox.SelectedIndex = index;
            listBox.TopIndex = Math.Max(0, index - 1);
        }

        private void OnDrawEntry(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= visibleEntries.Count) { return; }
            EcModelEntry entry = visibleEntries[e.Index];
            bool isSelected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            bool isApi = entry.Kind == "api";

            using (SolidBrush background = new SolidBrush(isSelected ? EcTheme.CyanSubtle : EcTheme.Terminal))
            {
                e.Graphics.FillRectangle(background, e.Bounds);
            }
            if (isSelected)
            {
                Rectangle marker = new Rectangle(e.Bounds.Left + 1, e.Bounds.Top + 7, 3, e.Bounds.Height - 14);
                using (SolidBrush accent = new SolidBrush(EcTheme.Cyan))
                {
                    e.Graphics.FillRectangle(accent, marker);
                }
            }
            using (Pen pen = new Pen(EcTheme.Border))
            {
                e.Graphics.DrawLine(pen, e.Bounds.Left + 14, e.Bounds.Bottom - 1, e.Bounds.Right - 8, e.Bounds.Bottom - 1);
            }

            // Dos lineas por entrada: nombre/proveedor e id, sin columnas fijas que se solapen.
            Color badgeColor = isApi ? EcTheme.Success : EcTheme.Cyan;
            Rectangle badge = new Rectangle(e.Bounds.Left + 14, e.Bounds.Top + 15, 38, 18);
            using (SolidBrush badgeBrush = new SolidBrush(badgeColor))
            {
                e.Graphics.FillRectangle(badgeBrush, badge);
            }
            TextRenderer.DrawText(e.Graphics, isApi ? "API" : "LOC", badgeFont,
                badge, EcTheme.OnAccent, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            int rightWidth = Math.Max(132, Math.Min(170, e.Bounds.Width / 5));
            int contentRight = e.Bounds.Right - rightWidth - 14;
            int nameLeft = e.Bounds.Left + 62;
            int nameWidth = Math.Max(150, (int)((contentRight - nameLeft - 12) * 0.43));
            int idLeft = nameLeft + nameWidth + 12;
            int idWidth = Math.Max(80, contentRight - idLeft);
            string displayName = IsActive(entry) ? "* " + entry.Name : entry.Name;

            Rectangle nameBounds = new Rectangle(nameLeft, e.Bounds.Top + 3, nameWidth, 21);
            TextRenderer.DrawText(e.Graphics, displayName, commandFont, nameBounds, EcTheme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            Rectangle providerBounds = new Rectangle(nameLeft, e.Bounds.Top + 25, nameWidth, 18);
            TextRenderer.DrawText(e.Graphics, entry.ProviderName, metaFont, providerBounds, EcTheme.Muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            Rectangle idTitleBounds = new Rectangle(idLeft, e.Bounds.Top + 3, idWidth, 21);
            TextRenderer.DrawText(e.Graphics, entry.Kind == "api" ? "Modelo remoto" : "Modelo local", descriptionFont,
                idTitleBounds, EcTheme.Muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            Rectangle idBounds = new Rectangle(idLeft, e.Bounds.Top + 25, idWidth, 18);
            TextRenderer.DrawText(e.Graphics, entry.Id, metaFont, idBounds, EcTheme.Muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            string rightTop = isApi ? entry.ContextLabel : entry.SizeLabel;
            string rightBottom = IsActive(entry) ? "ACTIVO" : (isApi
                ? (entry.ApiKeyReady ? "clave lista" : "falta " + entry.ApiKeyEnv)
                : entry.Quantization);
            Color rightColor = isApi && !entry.ApiKeyReady ? EcTheme.Warning :
                (IsActive(entry) ? EcTheme.CyanBright : EcTheme.MutedDim);
            Rectangle rightTopBounds = new Rectangle(contentRight + 8, e.Bounds.Top + 3, rightWidth, 21);
            TextRenderer.DrawText(e.Graphics, rightTop, metaFont, rightTopBounds, EcTheme.Text,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            Rectangle rightBottomBounds = new Rectangle(contentRight + 8, e.Bounds.Top + 25, rightWidth, 18);
            TextRenderer.DrawText(e.Graphics, rightBottom, metaFont, rightBottomBounds, rightColor,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }

        private void AcceptSelection()
        {
            if (listBox.SelectedIndex < 0 || listBox.SelectedIndex >= visibleEntries.Count) { return; }
            EcModelEntry entry = visibleEntries[listBox.SelectedIndex];

            // Un modelo API sin clave fallaria al enviar el primer mensaje. En vez de
            // eso, se ofrece abrir la configuracion para pegarla en el momento.
            if (entry.Kind == "api" && !entry.ApiKeyReady)
            {
                DialogResult answer = MessageBox.Show(this,
                    "El modelo " + entry.Id + " necesita la clave " + entry.ApiKeyEnv + ".\r\n\r\n" +
                    "Quieres abrir la configuracion para pegarla ahora?",
                    "Falta la clave API", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (answer == DialogResult.Yes) { OpenConfiguration(); }
                return;
            }

            SelectedEntry = entry;
            SelectedModelId = entry.Id;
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
                badgeFont.Dispose();
            }
            base.Dispose(disposing);
        }

        /// <summary>
        /// Lee los modelos disponibles sin tocar el worker: metadatos locales de
        /// config/models.json + GGUF presentes en models/ + modelos API declarados en
        /// config/ec.config.json. Los ids coinciden con Get-ECModelCatalog del worker,
        /// asi que /model siempre resuelve.
        /// </summary>
        internal static List<EcModelEntry> ReadAvailableModels()
        {
            List<EcModelEntry> entries = new List<EcModelEntry>();
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            JavaScriptSerializer serializer = new JavaScriptSerializer();

            // --- Modelos API declarados en ec.config.json ---
            foreach (EcApiProviderInfo provider in EcApiConfig.ReadProviders())
            {
                foreach (EcApiModelInfo model in provider.Models)
                {
                    entries.Add(new EcModelEntry
                    {
                        Id = provider.Id + "/" + model.Id,
                        Name = String.IsNullOrEmpty(model.Name) ? model.Id : model.Name,
                        Kind = "api",
                        ProviderName = String.IsNullOrEmpty(provider.Name) ? provider.Id : provider.Name,
                        ApiKeyEnv = provider.ApiKeyEnv,
                        ApiKeyReady = provider.ApiKeyReady,
                        ContextLabel = EcApiConfig.FormatContext(model.Context),
                        License = String.IsNullOrEmpty(model.License) ? "revisar terminos" : model.License
                    });
                }
            }

            // --- Metadatos locales (config/models.json) indexados por archivo ---
            Dictionary<string, Dictionary<string, object>> metadata = ReadLocalMetadata(serializer);
            int defaultContext = ReadDefaultContext(serializer);

            // --- GGUF presentes en models/ ---
            string modelsDir = Path.Combine(baseDir, "models");
            if (Directory.Exists(modelsDir))
            {
                try
                {
                    string[] files = Directory.GetFiles(modelsDir, "*.gguf", SearchOption.AllDirectories);
                    foreach (string file in files)
                    {
                        string fileName = Path.GetFileName(file);
                        Match shard = Regex.Match(fileName, @"-(\d{5})-of-(\d{5})\.gguf$");
                        if (shard.Success && int.Parse(shard.Groups[1].Value) > 1) { continue; }

                        string modelId = Regex.Replace(Path.GetFileNameWithoutExtension(file), @"-\d{5}-of-\d{5}$", "");
                        string name = modelId;
                        string license = "Revisar";
                        string quantization = "";
                        string parameters = "";
                        int context = 0;

                        Dictionary<string, object> meta;
                        if (metadata.TryGetValue(fileName.ToLowerInvariant(), out meta))
                        {
                            if (meta.ContainsKey("id")) { modelId = meta["id"].ToString(); }
                            if (meta.ContainsKey("name")) { name = meta["name"].ToString(); }
                            if (meta.ContainsKey("license")) { license = meta["license"].ToString(); }
                            if (meta.ContainsKey("quantization")) { quantization = meta["quantization"].ToString(); }
                            if (meta.ContainsKey("parameters")) { parameters = meta["parameters"].ToString(); }
                            int parsed;
                            if (meta.ContainsKey("context") && int.TryParse(meta["context"].ToString(), out parsed)) { context = parsed; }
                        }
                        if (context <= 0) { context = defaultContext > 0 ? defaultContext : 8192; }

                        double sizeMb = SumShardSizeMb(files, file, fileName);
                        string relative = file.Substring(modelsDir.Length).TrimStart('\\', '/').Replace('\\', '/');

                        entries.Add(new EcModelEntry
                        {
                            Id = "local/" + modelId,
                            Name = name,
                            Kind = "local",
                            ProviderName = "EC Local (llama.cpp)",
                            SizeLabel = sizeMb >= 1024 ? ((sizeMb / 1024.0).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " GB") : (sizeMb.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " MB"),
                            ContextLabel = EcApiConfig.FormatContext(context),
                            License = license,
                            Quantization = quantization,
                            Parameters = parameters,
                            Path = "models/" + relative
                        });
                    }
                }
                catch (Exception ex)
                {
                    Program.LogGuiException("ModelPickerLocal", ex);
                }
            }

            // Mismo orden que Get-ECModelCatalog del worker: Kind, ProviderName, Name, Id.
            entries.Sort(delegate(EcModelEntry a, EcModelEntry b)
            {
                int kind = String.Compare(a.Kind, b.Kind, StringComparison.OrdinalIgnoreCase);
                if (kind != 0) { return kind; }
                int provider = String.Compare(a.ProviderName, b.ProviderName, StringComparison.OrdinalIgnoreCase);
                if (provider != 0) { return provider; }
                int name = String.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                if (name != 0) { return name; }
                return String.Compare(a.Id, b.Id, StringComparison.OrdinalIgnoreCase);
            });

            return entries;
        }

        /// <summary>
        /// Lee config/models.json y devuelve los metadatos por nombre de archivo.
        /// La clave del diccionario es el id canonico que usa el worker.
        /// </summary>
        private static Dictionary<string, Dictionary<string, object>> ReadLocalMetadata(JavaScriptSerializer serializer)
        {
            Dictionary<string, Dictionary<string, object>> map = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config", "models.json");
            if (!File.Exists(path)) { return map; }
            try
            {
                Dictionary<string, object> root = serializer.DeserializeObject(File.ReadAllText(path)) as Dictionary<string, object>;
                if (root == null || !root.ContainsKey("providers")) { return map; }
                Dictionary<string, object> providers = root["providers"] as Dictionary<string, object>;
                if (providers == null) { return map; }

                foreach (KeyValuePair<string, object> providerEntry in providers)
                {
                    Dictionary<string, object> provider = providerEntry.Value as Dictionary<string, object>;
                    if (provider == null || !provider.ContainsKey("models")) { continue; }
                    Dictionary<string, object> models = provider["models"] as Dictionary<string, object>;
                    if (models == null) { continue; }

                    foreach (KeyValuePair<string, object> modelEntry in models)
                    {
                        Dictionary<string, object> meta = modelEntry.Value as Dictionary<string, object>;
                        if (meta == null || !meta.ContainsKey("file")) { continue; }
                        string fileName = Path.GetFileName(meta["file"].ToString().Replace('\\', '/'));
                        if (String.IsNullOrEmpty(fileName)) { continue; }

                        Dictionary<string, object> copy = new Dictionary<string, object>(meta);
                        copy["id"] = modelEntry.Key;
                        map[fileName] = copy;
                    }
                }
            }
            catch (Exception ex)
            {
                Program.LogGuiException("ModelPickerMetadata", ex);
            }
            return map;
        }

        /// <summary>Contexto por defecto del proveedor local (config/ec.config.json).</summary>
        private static int ReadDefaultContext(JavaScriptSerializer serializer)
        {
            try
            {
                string path = EcApiConfig.ConfigPath;
                if (!File.Exists(path)) { return 0; }
                Dictionary<string, object> config = serializer.DeserializeObject(File.ReadAllText(path)) as Dictionary<string, object>;
                if (config == null || !config.ContainsKey("provider")) { return 0; }
                Dictionary<string, object> provider = config["provider"] as Dictionary<string, object>;
                if (provider == null || !provider.ContainsKey("ctx")) { return 0; }
                int ctx;
                return int.TryParse(provider["ctx"].ToString(), out ctx) ? ctx : 0;
            }
            catch { return 0; }
        }

        /// <summary>Tamano total del modelo, sumando los shards del mismo grupo.</summary>
        private static double SumShardSizeMb(string[] files, string file, string fileName)
        {
            long bytes = new FileInfo(file).Length;
            Match shard = Regex.Match(fileName, @"-(\d{5})-of-(\d{5})\.gguf$");
            if (shard.Success)
            {
                string prefix = Regex.Replace(fileName, @"-\d{5}-of-\d{5}\.gguf$", "");
                long total = 0;
                int found = 0;
                foreach (string other in files)
                {
                    string otherName = Path.GetFileName(other);
                    if (!otherName.StartsWith(prefix + "-", StringComparison.OrdinalIgnoreCase)) { continue; }
                    if (!Regex.IsMatch(otherName, @"-\d{5}-of-\d{5}\.gguf$")) { continue; }
                    total += new FileInfo(other).Length;
                    found++;
                }
                if (found > 0) { bytes = total; }
            }
            return bytes / (1024.0 * 1024.0);
        }
    }
}
