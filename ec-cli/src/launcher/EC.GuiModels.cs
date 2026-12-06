// EC.GuiModels.cs - Selector rapido de modelo para el composer (local o API).
// Lista los modelos de config/models.json, de config/ec.config.json (apiProviders)
// y los GGUF presentes en models/, para cambiar sin salir del campo de mensaje.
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
        private readonly CheckBox onlyAvailable;
        private readonly Font commandFont = new Font("Segoe UI Semibold", 9.5F);
        private readonly Font descriptionFont = new Font("Segoe UI", 9F);
        private readonly Font metaFont = new Font("Segoe UI", 8F);

        internal ModelPickerForm(List<EcModelEntry> entries)
        {
            if (entries != null) { allEntries.AddRange(entries); }

            Text = "EC CLI - Cambiar de modelo";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(700, 470);
            MinimumSize = new Size(600, 400);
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
            root.RowCount = 5;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 58F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 54F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
            root.BackColor = EcTheme.Surface;
            card.Controls.Add(root);

            // Cabecera
            Panel headerHost = new Panel();
            headerHost.Dock = DockStyle.Fill;
            headerHost.BackColor = EcTheme.SurfaceRaised;
            root.Controls.Add(headerHost, 0, 0);

            Label title = new Label();
            title.AutoSize = true;
            title.Location = new Point(16, 14);
            title.Text = "Cambiar de modelo";
            title.Font = new Font("Segoe UI Semibold", 13F);
            title.ForeColor = EcTheme.Text;
            title.BackColor = EcTheme.SurfaceRaised;
            headerHost.Controls.Add(title);

            Label subtitle = new Label();
            subtitle.AutoSize = true;
            subtitle.Location = new Point(17, 36);
            subtitle.Text = "MODELOS LOCALES Y POR API   /   ELEGI Y PULSA USAR MODELO";
            subtitle.Font = new Font("Segoe UI Semibold", 7.5F);
            subtitle.ForeColor = EcTheme.Cyan;
            subtitle.BackColor = EcTheme.SurfaceRaised;
            headerHost.Controls.Add(subtitle);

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
            onlyAvailable.Bounds = new Rectangle(420, 12, 190, 22);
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
            listBox.ItemHeight = 34;
            listBox.Font = new Font("Segoe UI", 9F);
            listBox.AccessibleName = "Modelos disponibles";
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
            detailLabel.Padding = new Padding(16, 8, 16, 6);
            detailLabel.ForeColor = EcTheme.Muted;
            detailLabel.Font = new Font("Segoe UI", 9F);
            detailLabel.BackColor = EcTheme.SurfaceRaised;
            detailHost.Controls.Add(detailLabel);

            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.FlowDirection = FlowDirection.RightToLeft;
            buttons.Dock = DockStyle.Bottom;
            buttons.Padding = new Padding(0, 0, 16, 12);
            buttons.BackColor = EcTheme.SurfaceRaised;

            Button closeButton = EcControls.SecondaryButton("CANCELAR");
            closeButton.DialogResult = DialogResult.Cancel;
            Button useButton = EcControls.PrimaryButton("USAR MODELO");
            useButton.Click += delegate { AcceptSelection(); };
            buttons.Controls.Add(closeButton);
            buttons.Controls.Add(useButton);
            detailHost.Controls.Add(buttons);

            // Pie
            Panel footerHost = new Panel();
            footerHost.Dock = DockStyle.Fill;
            footerHost.BackColor = EcTheme.Surface;
            root.Controls.Add(footerHost, 0, 4);

            Label footer = new Label();
            footer.Dock = DockStyle.Fill;
            footer.Padding = new Padding(16, 6, 16, 6);
            footer.Text = "Doble clic o Enter usa el modelo   |   los modelos API necesitan la clave en variables de entorno";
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

        private void ApplyFilter()
        {
            string filter = searchBox.Text.Trim().ToLowerInvariant();
            searchPlaceholder.Visible = searchBox.Text.Length == 0;

            visibleEntries.Clear();
            listBox.Items.Clear();
            foreach (EcModelEntry entry in allEntries)
            {
                if (onlyAvailable.Checked && entry.Kind == "api" && !entry.ApiKeyReady) { continue; }
                if (filter.Length > 0)
                {
                    string haystack = (entry.Id + " " + entry.Name + " " + entry.ProviderName).ToLowerInvariant();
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
                detailLabel.Text = "Ningun modelo coincide con el filtro.";
                return;
            }
            EcModelEntry entry = visibleEntries[listBox.SelectedIndex];
            StringBuilder text = new StringBuilder();
            text.Append(entry.Name).Append("   [").Append(entry.Kind == "api" ? "API" : "local").AppendLine("]");
            text.Append("Id: ").AppendLine(entry.Id);
            text.Append("Proveedor: ").Append(entry.ProviderName);
            if (entry.Kind == "api")
            {
                text.Append("   Clave: ");
                text.AppendLine(entry.ApiKeyReady ? ("lista (" + entry.ApiKeyEnv + ")") : ("FALTA " + entry.ApiKeyEnv));
            }
            else
            {
                text.Append("   Tamano: ").AppendLine(entry.SizeLabel);
            }
            text.Append("Contexto: ").Append(entry.ContextLabel).Append("   Licencia: ").AppendLine(entry.License);
            detailLabel.Text = text.ToString();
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

            // Insignia de tipo: local en cian, API en verde.
            Color badgeColor = isApi ? EcTheme.Success : EcTheme.Cyan;
            Rectangle badge = new Rectangle(e.Bounds.Left + 14, e.Bounds.Top + 9, 38, 16);
            using (SolidBrush badgeBrush = new SolidBrush(badgeColor))
            {
                e.Graphics.FillRectangle(badgeBrush, badge);
            }
            TextRenderer.DrawText(e.Graphics, isApi ? "API" : "LOC", new Font("Segoe UI Semibold", 7F, FontStyle.Bold),
                badge, EcTheme.OnAccent, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            Rectangle nameBounds = new Rectangle(e.Bounds.Left + 60, e.Bounds.Top + 4, 300, e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, entry.Name, commandFont, nameBounds,
                isSelected ? EcTheme.Text : EcTheme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            Rectangle idBounds = new Rectangle(e.Bounds.Left + 364, e.Bounds.Top + 4, 200, e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, entry.Id, metaFont, idBounds, EcTheme.Muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            string right = isApi
                ? (entry.ApiKeyReady ? entry.ContextLabel + " ctx" : "falta " + entry.ApiKeyEnv)
                : entry.SizeLabel;
            Color rightColor = isApi && !entry.ApiKeyReady ? EcTheme.Warning : EcTheme.MutedDim;
            Rectangle rightBounds = new Rectangle(e.Bounds.Right - 130, e.Bounds.Top + 4, 116, e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, right, metaFont, rightBounds, rightColor,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }

        private void AcceptSelection()
        {
            if (listBox.SelectedIndex < 0 || listBox.SelectedIndex >= visibleEntries.Count) { return; }
            SelectedModelId = visibleEntries[listBox.SelectedIndex].Id;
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

        /// <summary>
        /// Lee los modelos disponibles sin tocar el worker: catalogos de config
        /// mas los GGUF presentes en models/. Es una lectura de solo lectura.
        /// </summary>
        internal static List<EcModelEntry> ReadAvailableModels()
        {
            List<EcModelEntry> entries = new List<EcModelEntry>();
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            JavaScriptSerializer serializer = new JavaScriptSerializer();

            // --- Proveedores API declarados en ec.config.json ---
            string configPath = Path.Combine(baseDir, "config", "ec.config.json");
            if (File.Exists(configPath))
            {
                try
                {
                    Dictionary<string, object> config = serializer.DeserializeObject(File.ReadAllText(configPath)) as Dictionary<string, object>;
                    if (config != null && config.ContainsKey("apiProviders"))
                    {
                        foreach (Dictionary<string, object> provider in (object[])config["apiProviders"])
                        {
                            if (provider == null) { continue; }
                            string providerId = provider.ContainsKey("id") ? provider["id"].ToString() : "";
                            string providerName = provider.ContainsKey("name") ? provider["name"].ToString() : providerId;
                            string apiKeyEnv = provider.ContainsKey("apiKeyEnv") ? provider["apiKeyEnv"].ToString() : "";
                            if (string.IsNullOrEmpty(providerId) || !provider.ContainsKey("models")) { continue; }
                            foreach (Dictionary<string, object> model in (object[])provider["models"])
                            {
                                if (model == null || !model.ContainsKey("id")) { continue; }
                                int context = 0;
                                if (model.ContainsKey("context")) { int.TryParse(model["context"].ToString(), out context); }
                                string contextLabel = context >= 1000 ? ((context / 1000.0).ToString("0.#") + "K") : context.ToString();
                                entries.Add(new EcModelEntry
                                {
                                    Id = providerId + "/" + model["id"].ToString(),
                                    Name = model.ContainsKey("name") ? model["name"].ToString() : model["id"].ToString(),
                                    Kind = "api",
                                    ProviderName = providerName,
                                    ApiKeyEnv = apiKeyEnv,
                                    ApiKeyReady = TestEnvironmentKey(apiKeyEnv),
                                    ContextLabel = contextLabel + " ctx",
                                    License = model.ContainsKey("license") ? model["license"].ToString() : "revisar terminos"
                                });
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Program.LogGuiException("ModelPickerApiConfig", ex);
                }
            }

            // --- GGUF presentes en models/ ---
            string modelsDir = Path.Combine(baseDir, "models");
            if (Directory.Exists(modelsDir))
            {
                try
                {
                    foreach (string file in Directory.GetFiles(modelsDir, "*.gguf", SearchOption.AllDirectories))
                    {
                        string name = Path.GetFileName(file);
                        System.Text.RegularExpressions.Match shard = System.Text.RegularExpressions.Regex.Match(name, @"-(\d{5})-of-(\d{5})\.gguf$");
                        if (shard.Success && int.Parse(shard.Groups[1].Value) > 1) { continue; }
                        string modelId = System.Text.RegularExpressions.Regex.Replace(Path.GetFileNameWithoutExtension(file), @"-\d{5}-of-\d{5}$", "");
                        string relative = file.Substring(modelsDir.Length).TrimStart('\\', '/').Replace('\\', '/');
                        double sizeMb = new FileInfo(file).Length / (1024.0 * 1024.0);
                        entries.Add(new EcModelEntry
                        {
                            Id = "local/" + modelId,
                            Name = modelId,
                            Kind = "local",
                            ProviderName = "EC Local (llama.cpp)",
                            SizeLabel = sizeMb >= 1024 ? ((sizeMb / 1024.0).ToString("0.0") + " GB") : (sizeMb.ToString("0") + " MB"),
                            License = "modelo local",
                            Path = "models/" + relative
                        });
                    }
                }
                catch (Exception ex)
                {
                    Program.LogGuiException("ModelPickerLocal", ex);
                }
            }

            return entries;
        }

        private static bool TestEnvironmentKey(string name)
        {
            if (string.IsNullOrEmpty(name)) { return false; }
            try
            {
                return !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(name));
            }
            catch { return false; }
        }
    }
}