// EC.GuiApiQuickAdd.cs - Dialogo guiado para agregar modelos por API.
// Tres pasos visibles: proveedor, clave y modelos. La clave se guarda en el
// perfil del usuario de Windows para que el worker la vea sin reiniciar.
// Compatible con .NET Framework 4.x. Codigo ASCII puro, sin BOM, finales LF.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Estalingrado.EcCli
{
    /// <summary>
    /// Dialogo rapido para agregar modelos API sin tocar la configuracion a mano.
    /// Permite elegir varios modelos a la vez, filtrar el catalogo del proveedor y
    /// guardar la clave para futuras sesiones.
    /// </summary>
    internal sealed class ApiQuickAddForm : Form
    {
        private sealed class ProviderPreset
        {
            internal readonly string Id;
            internal readonly string Name;
            internal readonly string BaseUrl;
            internal readonly string Env;
            internal readonly string KeyPage;

            internal ProviderPreset(string id, string name, string baseUrl, string env, string keyPage)
            {
                Id = id;
                Name = name;
                BaseUrl = baseUrl;
                Env = env;
                KeyPage = keyPage;
            }

            public override string ToString()
            {
                return Name;
            }
        }

        private sealed class ModelChoice
        {
            internal readonly string Id;
            internal readonly string Name;
            internal readonly int Context;

            internal ModelChoice(string id, string name, int context)
            {
                Id = id;
                Name = name;
                Context = context;
            }

            public override string ToString()
            {
                string text = Id;
                if (!String.IsNullOrEmpty(Name) && !String.Equals(Name, Id, StringComparison.Ordinal))
                {
                    text = Name + "  (" + Id + ")";
                }
                if (Context > 0) { text += "  [" + EcApiConfig.FormatContext(Context) + "]"; }
                return text;
            }
        }

        private static readonly ProviderPreset[] Presets = new ProviderPreset[]
        {
            new ProviderPreset("nvidia", "NVIDIA", "https://integrate.api.nvidia.com/v1", "NVIDIA_API_KEY", "https://build.nvidia.com/settings/api-keys"),
            new ProviderPreset("openrouter", "OpenRouter", "https://openrouter.ai/api/v1", "OPENROUTER_API_KEY", "https://openrouter.ai/keys"),
            new ProviderPreset("groq", "Groq", "https://api.groq.com/openai/v1", "GROQ_API_KEY", "https://console.groq.com/keys"),
            new ProviderPreset("openai", "OpenAI", "https://api.openai.com/v1", "OPENAI_API_KEY", "https://platform.openai.com/api-keys"),
            new ProviderPreset("deepseek", "DeepSeek", "https://api.deepseek.com/v1", "DEEPSEEK_API_KEY", "https://platform.deepseek.com/api_keys"),
            new ProviderPreset("mistral", "Mistral", "https://api.mistral.ai/v1", "MISTRAL_API_KEY", "https://console.mistral.ai/api-keys"),
            new ProviderPreset("together", "Together AI", "https://api.together.xyz/v1", "TOGETHER_API_KEY", "https://api.together.xyz/settings/api-keys"),
            new ProviderPreset("custom", "Otro proveedor compatible OpenAI", "", "", "")
        };

        private readonly TableLayoutPanel root;
        private readonly ComboBox providerCombo;
        private readonly Panel customHost;
        private readonly TextBox customUrlBox;
        private readonly TextBox customEnvBox;
        private readonly Label providerInfoLabel;
        private readonly TextBox keyBox;
        private readonly Button showKeyButton;
        private readonly Button getKeyButton;
        private readonly Button loadButton;
        private readonly TextBox filterBox;
        private readonly CheckedListBox modelList;
        private readonly Button addButton;
        private readonly Label modelCountLabel;
        private readonly Label statusLabel;

        private readonly List<ModelChoice> loadedModels = new List<ModelChoice>();
        private readonly HashSet<string> checkedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private bool rebuildingList;
        private bool keyVisible;

        internal string LastAddedProviderId { get; private set; }

        internal ApiQuickAddForm()
        {
            Text = "EC CLI - Agregar modelos por API";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(700, 650);
            MinimumSize = new Size(640, 600);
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

            root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.ColumnCount = 1;
            root.RowCount = 10;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 56F));   // cabecera
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 86F));   // proveedor
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 0F));    // custom (se abre solo si hace falta)
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 80F));   // clave
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46F));   // cargar
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 26F));   // titulo de modelos
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));   // filtro
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));   // lista
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 48F));   // acciones
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44F));   // estado
            root.BackColor = EcTheme.Surface;
            card.Controls.Add(root);

            // Cabecera con cierre propio.
            TableLayoutPanel header = new TableLayoutPanel();
            header.Dock = DockStyle.Fill;
            header.ColumnCount = 2;
            header.RowCount = 1;
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 56F));
            header.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            header.Margin = new Padding(0);
            header.BackColor = EcTheme.SurfaceRaised;
            root.Controls.Add(header, 0, 0);

            Panel headerText = new Panel();
            headerText.Dock = DockStyle.Fill;
            headerText.BackColor = EcTheme.SurfaceRaised;
            header.Controls.Add(headerText, 0, 0);

            Label title = new Label();
            title.AutoSize = true;
            title.Location = new Point(16, 10);
            title.Text = "Agregar modelos por API";
            title.Font = new Font("Segoe UI Semibold", 13F);
            title.ForeColor = EcTheme.Text;
            title.BackColor = EcTheme.SurfaceRaised;
            headerText.Controls.Add(title);

            Label subtitle = new Label();
            subtitle.AutoSize = true;
            subtitle.Location = new Point(17, 34);
            subtitle.Text = "PROVEEDOR, CLAVE Y MODELOS EN 3 PASOS";
            subtitle.Font = new Font("Segoe UI Semibold", 7.5F);
            subtitle.ForeColor = EcTheme.Cyan;
            subtitle.BackColor = EcTheme.SurfaceRaised;
            headerText.Controls.Add(subtitle);

            Button headerClose = EcControls.SecondaryButton("X");
            headerClose.Size = new Size(40, 28);
            headerClose.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            headerClose.Margin = new Padding(0, 14, 12, 0);
            headerClose.AccessibleName = "Cerrar";
            headerClose.Click += delegate { CloseWithCancel(); };
            header.Controls.Add(headerClose, 1, 0);

            // 1. Proveedor.
            Panel providerHost = new Panel();
            providerHost.Dock = DockStyle.Fill;
            providerHost.BackColor = EcTheme.Surface;
            providerHost.Padding = new Padding(16, 4, 16, 4);
            root.Controls.Add(providerHost, 0, 1);

            TableLayoutPanel providerGrid = new TableLayoutPanel();
            providerGrid.Dock = DockStyle.Fill;
            providerGrid.ColumnCount = 2;
            providerGrid.RowCount = 3;
            providerGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            providerGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150F));
            providerGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 20F));
            providerGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 28F));
            providerGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 22F));
            providerGrid.BackColor = EcTheme.Surface;
            providerHost.Controls.Add(providerGrid);

            Label providerLabel = new Label();
            providerLabel.Dock = DockStyle.Fill;
            providerLabel.Text = "1. Proveedor";
            providerLabel.TextAlign = ContentAlignment.MiddleLeft;
            providerLabel.Font = new Font("Segoe UI Semibold", 9F);
            providerLabel.ForeColor = EcTheme.Muted;
            providerLabel.BackColor = EcTheme.Surface;
            providerGrid.Controls.Add(providerLabel, 0, 0);
            providerGrid.SetColumnSpan(providerLabel, 2);

            providerCombo = new ComboBox();
            providerCombo.Dock = DockStyle.Fill;
            providerCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            providerCombo.Font = new Font("Segoe UI", 9.5F);
            providerCombo.BackColor = EcTheme.Terminal;
            providerCombo.ForeColor = EcTheme.Text;
            providerCombo.AccessibleName = "Proveedor API";
            foreach (ProviderPreset preset in Presets) { providerCombo.Items.Add(preset); }
            providerCombo.SelectedIndexChanged += delegate { OnProviderChanged(); };
            providerGrid.Controls.Add(providerCombo, 0, 1);

            getKeyButton = EcControls.SecondaryButton("OBTENER CLAVE");
            getKeyButton.Dock = DockStyle.Fill;
            getKeyButton.Margin = new Padding(6, 0, 0, 0);
            getKeyButton.Font = new Font("Segoe UI Semibold", 7.5F);
            getKeyButton.AccessibleName = "Abrir la pagina oficial de claves del proveedor";
            getKeyButton.Click += delegate { OpenKeyPage(); };
            providerGrid.Controls.Add(getKeyButton, 1, 1);

            providerInfoLabel = new Label();
            providerInfoLabel.Dock = DockStyle.Fill;
            providerInfoLabel.TextAlign = ContentAlignment.MiddleLeft;
            providerInfoLabel.AutoEllipsis = true;
            providerInfoLabel.Font = new Font("Segoe UI", 8F);
            providerInfoLabel.ForeColor = EcTheme.MutedDim;
            providerInfoLabel.BackColor = EcTheme.Surface;
            providerGrid.Controls.Add(providerInfoLabel, 0, 2);
            providerGrid.SetColumnSpan(providerInfoLabel, 2);

            // Proveedor personalizado: URL y variable editables.
            customHost = new Panel();
            customHost.Dock = DockStyle.Fill;
            customHost.BackColor = EcTheme.Surface;
            customHost.Padding = new Padding(16, 0, 16, 4);
            customHost.Visible = false;
            root.Controls.Add(customHost, 0, 2);

            TableLayoutPanel customGrid = new TableLayoutPanel();
            customGrid.Dock = DockStyle.Fill;
            customGrid.ColumnCount = 2;
            customGrid.RowCount = 2;
            customGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62F));
            customGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38F));
            customGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 18F));
            customGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 28F));
            customGrid.BackColor = EcTheme.Surface;
            customHost.Controls.Add(customGrid);

            Label customUrlLabel = new Label();
            customUrlLabel.Dock = DockStyle.Fill;
            customUrlLabel.Text = "URL base (ej. https://servidor/v1)";
            customUrlLabel.Font = new Font("Segoe UI", 8F);
            customUrlLabel.ForeColor = EcTheme.MutedDim;
            customUrlLabel.BackColor = EcTheme.Surface;
            customGrid.Controls.Add(customUrlLabel, 0, 0);

            Label customEnvLabel = new Label();
            customEnvLabel.Dock = DockStyle.Fill;
            customEnvLabel.Text = "Variable de la clave";
            customEnvLabel.Font = new Font("Segoe UI", 8F);
            customEnvLabel.ForeColor = EcTheme.MutedDim;
            customEnvLabel.BackColor = EcTheme.Surface;
            customGrid.Controls.Add(customEnvLabel, 1, 0);

            customUrlBox = new TextBox();
            customUrlBox.Dock = DockStyle.Fill;
            customUrlBox.BackColor = EcTheme.Terminal;
            customUrlBox.ForeColor = EcTheme.Text;
            customUrlBox.BorderStyle = BorderStyle.FixedSingle;
            customUrlBox.Font = new Font("Consolas", 8.5F);
            customGrid.Controls.Add(customUrlBox, 0, 1);

            customEnvBox = new TextBox();
            customEnvBox.Dock = DockStyle.Fill;
            customEnvBox.BackColor = EcTheme.Terminal;
            customEnvBox.ForeColor = EcTheme.Text;
            customEnvBox.BorderStyle = BorderStyle.FixedSingle;
            customEnvBox.Font = new Font("Consolas", 8.5F);
            customEnvBox.Margin = new Padding(6, 0, 0, 0);
            customGrid.Controls.Add(customEnvBox, 1, 1);

            // 2. Clave.
            Panel keyHost = new Panel();
            keyHost.Dock = DockStyle.Fill;
            keyHost.BackColor = EcTheme.Surface;
            keyHost.Padding = new Padding(16, 2, 16, 2);
            root.Controls.Add(keyHost, 0, 3);

            TableLayoutPanel keyGrid = new TableLayoutPanel();
            keyGrid.Dock = DockStyle.Fill;
            keyGrid.ColumnCount = 2;
            keyGrid.RowCount = 3;
            keyGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            keyGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 82F));
            keyGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 20F));
            keyGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 28F));
            keyGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 22F));
            keyGrid.BackColor = EcTheme.Surface;
            keyHost.Controls.Add(keyGrid);

            Label keyLabel = new Label();
            keyLabel.Dock = DockStyle.Fill;
            keyLabel.Text = "2. Clave de API   (se guarda en tu usuario de Windows, no en el proyecto)";
            keyLabel.TextAlign = ContentAlignment.MiddleLeft;
            keyLabel.Font = new Font("Segoe UI Semibold", 9F);
            keyLabel.ForeColor = EcTheme.Muted;
            keyLabel.BackColor = EcTheme.Surface;
            keyGrid.Controls.Add(keyLabel, 0, 0);
            keyGrid.SetColumnSpan(keyLabel, 2);

            keyBox = new TextBox();
            keyBox.Dock = DockStyle.Fill;
            keyBox.BackColor = EcTheme.Terminal;
            keyBox.ForeColor = EcTheme.Text;
            keyBox.BorderStyle = BorderStyle.FixedSingle;
            keyBox.Font = new Font("Consolas", 9F);
            keyBox.PasswordChar = '*';
            keyBox.AccessibleName = "Clave de API";
            keyGrid.Controls.Add(keyBox, 0, 1);

            showKeyButton = EcControls.SecondaryButton("VER");
            showKeyButton.Dock = DockStyle.Fill;
            showKeyButton.Margin = new Padding(6, 0, 0, 0);
            showKeyButton.Font = new Font("Segoe UI Semibold", 7.5F);
            showKeyButton.AccessibleName = "Mostrar u ocultar la clave";
            showKeyButton.Click += delegate { ToggleKeyVisibility(); };
            keyGrid.Controls.Add(showKeyButton, 1, 1);

            Label keyHint = new Label();
            keyHint.Dock = DockStyle.Fill;
            keyHint.Text = "La clave no se guarda en el proyecto. Para NVIDIA, generala en build.nvidia.com (boton OBTENER CLAVE).";
            keyHint.TextAlign = ContentAlignment.MiddleLeft;
            keyHint.AutoEllipsis = true;
            keyHint.Font = new Font("Segoe UI", 8F);
            keyHint.ForeColor = EcTheme.MutedDim;
            keyHint.BackColor = EcTheme.Surface;
            keyGrid.Controls.Add(keyHint, 0, 2);
            keyGrid.SetColumnSpan(keyHint, 2);

            // Cargar modelos.
            Panel loadHost = new Panel();
            loadHost.Dock = DockStyle.Fill;
            loadHost.BackColor = EcTheme.Surface;
            loadHost.Padding = new Padding(16, 4, 16, 4);
            root.Controls.Add(loadHost, 0, 4);

            loadButton = EcControls.PrimaryButton("CARGAR MODELOS DISPONIBLES");
            loadButton.Dock = DockStyle.Fill;
            loadButton.Font = new Font("Segoe UI Semibold", 9F);
            loadButton.AccessibleName = "Consultar los modelos que ofrece el proveedor";
            loadButton.Click += delegate { LoadModels(); };
            loadHost.Controls.Add(loadButton);

            // 3. Modelos.
            Panel modelTitleHost = new Panel();
            modelTitleHost.Dock = DockStyle.Fill;
            modelTitleHost.BackColor = EcTheme.Surface;
            modelTitleHost.Padding = new Padding(16, 6, 16, 0);
            root.Controls.Add(modelTitleHost, 0, 5);

            TableLayoutPanel modelTitleGrid = new TableLayoutPanel();
            modelTitleGrid.Dock = DockStyle.Fill;
            modelTitleGrid.ColumnCount = 2;
            modelTitleGrid.RowCount = 1;
            modelTitleGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            modelTitleGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190F));
            modelTitleGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            modelTitleGrid.Margin = new Padding(0);
            modelTitleGrid.BackColor = EcTheme.Surface;
            modelTitleHost.Controls.Add(modelTitleGrid);

            Label modelTitle = new Label();
            modelTitle.Dock = DockStyle.Fill;
            modelTitle.Text = "3. Elige los modelos que quieras agregar";
            modelTitle.TextAlign = ContentAlignment.MiddleLeft;
            modelTitle.Font = new Font("Segoe UI Semibold", 9F);
            modelTitle.ForeColor = EcTheme.Muted;
            modelTitle.BackColor = EcTheme.Surface;
            modelTitleGrid.Controls.Add(modelTitle, 0, 0);

            modelCountLabel = new Label();
            modelCountLabel.Dock = DockStyle.Fill;
            modelCountLabel.Text = "Sin cargar";
            modelCountLabel.TextAlign = ContentAlignment.MiddleRight;
            modelCountLabel.Font = new Font("Segoe UI", 8F);
            modelCountLabel.ForeColor = EcTheme.MutedDim;
            modelCountLabel.BackColor = EcTheme.Surface;
            modelTitleGrid.Controls.Add(modelCountLabel, 1, 0);

            Panel filterHost = new Panel();
            filterHost.Dock = DockStyle.Fill;
            filterHost.BackColor = EcTheme.Surface;
            filterHost.Padding = new Padding(16, 2, 16, 4);
            root.Controls.Add(filterHost, 0, 6);

            TableLayoutPanel filterGrid = new TableLayoutPanel();
            filterGrid.Dock = DockStyle.Fill;
            filterGrid.ColumnCount = 2;
            filterGrid.RowCount = 1;
            filterGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 46F));
            filterGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            filterGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            filterGrid.Margin = new Padding(0);
            filterGrid.BackColor = EcTheme.Surface;
            filterHost.Controls.Add(filterGrid);

            Label filterLabel = new Label();
            filterLabel.Dock = DockStyle.Fill;
            filterLabel.Text = "Filtrar";
            filterLabel.TextAlign = ContentAlignment.MiddleLeft;
            filterLabel.Font = new Font("Segoe UI", 8F);
            filterLabel.ForeColor = EcTheme.MutedDim;
            filterLabel.BackColor = EcTheme.Surface;
            filterGrid.Controls.Add(filterLabel, 0, 0);

            filterBox = new TextBox();
            filterBox.Dock = DockStyle.Fill;
            filterBox.BackColor = EcTheme.Terminal;
            filterBox.ForeColor = EcTheme.Text;
            filterBox.BorderStyle = BorderStyle.FixedSingle;
            filterBox.Font = new Font("Segoe UI", 9F);
            filterBox.AccessibleName = "Filtrar modelos";
            filterBox.TextChanged += delegate { RebuildModelList(); };
            filterGrid.Controls.Add(filterBox, 1, 0);

            Panel listHost = new Panel();
            listHost.Dock = DockStyle.Fill;
            listHost.BackColor = EcTheme.Surface;
            listHost.Padding = new Padding(16, 0, 16, 4);
            root.Controls.Add(listHost, 0, 7);

            modelList = new CheckedListBox();
            modelList.Dock = DockStyle.Fill;
            modelList.BackColor = EcTheme.Terminal;
            modelList.ForeColor = EcTheme.Text;
            modelList.BorderStyle = BorderStyle.FixedSingle;
            modelList.Font = new Font("Consolas", 8.5F);
            modelList.IntegralHeight = false;
            modelList.CheckOnClick = true;
            modelList.AccessibleName = "Modelos disponibles";
            modelList.ItemCheck += OnModelItemCheck;
            modelList.HandleCreated += delegate { EcTheme.ApplyNativeDarkMode(modelList); };
            listHost.Controls.Add(modelList);

            // Acciones.
            Panel actionHost = new Panel();
            actionHost.Dock = DockStyle.Fill;
            actionHost.BackColor = EcTheme.Surface;
            actionHost.Padding = new Padding(16, 4, 16, 8);
            root.Controls.Add(actionHost, 0, 8);

            FlowLayoutPanel actions = new FlowLayoutPanel();
            actions.Dock = DockStyle.Right;
            actions.AutoSize = true;
            actions.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            actions.FlowDirection = FlowDirection.RightToLeft;
            actions.WrapContents = false;
            actions.BackColor = EcTheme.Surface;
            actionHost.Controls.Add(actions);

            Button closeButton = EcControls.SecondaryButton("CERRAR");
            closeButton.Size = new Size(110, 32);
            closeButton.DialogResult = DialogResult.Cancel;
            closeButton.AccessibleName = "Cerrar";
            actions.Controls.Add(closeButton);

            addButton = EcControls.PrimaryButton("AGREGAR MODELO");
            addButton.Size = new Size(210, 32);
            addButton.Margin = new Padding(0, 0, 8, 0);
            addButton.Enabled = false;
            addButton.AccessibleName = "Agregar los modelos seleccionados";
            addButton.Click += delegate { AddModels(); };
            actions.Controls.Add(addButton);

            // Estado e instrucciones.
            Panel statusHost = new Panel();
            statusHost.Dock = DockStyle.Fill;
            statusHost.BackColor = EcTheme.Surface;
            statusHost.Padding = new Padding(16, 4, 16, 10);
            root.Controls.Add(statusHost, 0, 9);

            statusLabel = new Label();
            statusLabel.Dock = DockStyle.Fill;
            statusLabel.TextAlign = ContentAlignment.MiddleLeft;
            statusLabel.Font = new Font("Segoe UI", 8.5F);
            statusLabel.ForeColor = EcTheme.MutedDim;
            statusLabel.BackColor = EcTheme.Surface;
            statusLabel.AutoEllipsis = true;
            statusHost.Controls.Add(statusLabel);

            providerCombo.SelectedIndex = 0;
            OnProviderChanged();

            AcceptButton = loadButton;
            CancelButton = closeButton;
            Shown += delegate { keyBox.Focus(); };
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
            }
        }

        private void CloseWithCancel()
        {
            DialogResult = DialogResult.Cancel;
            Close();
        }

        private ProviderPreset SelectedPreset()
        {
            int index = providerCombo.SelectedIndex;
            if (index < 0 || index >= Presets.Length) { return null; }
            return Presets[index];
        }

        private bool IsCustom(ProviderPreset preset)
        {
            return preset != null && String.Equals(preset.Id, "custom", StringComparison.OrdinalIgnoreCase);
        }

        private void OnProviderChanged()
        {
            ProviderPreset preset = SelectedPreset();
            if (preset == null) { return; }

            bool custom = IsCustom(preset);
            customHost.Visible = custom;
            root.RowStyles[2].Height = custom ? 56F : 0F;
            if (custom)
            {
                customUrlBox.Text = "";
                customEnvBox.Text = "";
                providerInfoLabel.Text = "Escribe la URL base y el nombre de la variable de entorno de la clave.";
            }
            else
            {
                providerInfoLabel.Text = "Endpoint: " + preset.BaseUrl + "   |   Variable de la clave: " + preset.Env;
            }

            string existingKey = custom ? "" : EcApiKeys.Get(preset.Env);
            keyBox.Text = existingKey;
            keyVisible = false;
            keyBox.PasswordChar = '*';
            showKeyButton.Text = "VER";
            getKeyButton.Enabled = !String.IsNullOrEmpty(preset.KeyPage);

            loadedModels.Clear();
            checkedIds.Clear();
            filterBox.Text = "";
            RebuildModelList();

            if (custom)
            {
                SetStatus("Completa la URL base y la variable de entorno, pega la clave y pulsa CARGAR MODELOS.", EcTheme.MutedDim);
            }
            else if (existingKey.Length > 0)
            {
                SetStatus("Clave detectada para " + preset.Name + ". Pulsa CARGAR MODELOS para consultar su catalogo.", EcTheme.Cyan);
            }
            else
            {
                SetStatus("Pega la clave de " + preset.Name + " y pulsa CARGAR MODELOS. Si no la tienes, usa OBTENER CLAVE.", EcTheme.MutedDim);
            }
        }

        private void OpenKeyPage()
        {
            ProviderPreset preset = SelectedPreset();
            if (preset == null) { return; }
            string url = EcApiKeys.KeyPage(preset.Id, preset.BaseUrl);
            if (String.IsNullOrWhiteSpace(url))
            {
                SetStatus("Este proveedor no tiene una pagina de claves predefinida. Consulta su documentacion.", EcTheme.Warning);
                return;
            }
            try
            {
                Process.Start(url);
                SetStatus("Se abrio la pagina de claves en el navegador.", EcTheme.Cyan);
            }
            catch (Exception ex)
            {
                SetStatus("No se pudo abrir el navegador: " + ex.Message, EcTheme.Danger);
            }
        }

        private void ToggleKeyVisibility()
        {
            keyVisible = !keyVisible;
            keyBox.PasswordChar = keyVisible ? '\0' : '*';
            showKeyButton.Text = keyVisible ? "OCULTAR" : "VER";
        }

        private void SetBusy(bool busy, string message)
        {
            loadButton.Enabled = !busy;
            providerCombo.Enabled = !busy;
            keyBox.Enabled = !busy;
            showKeyButton.Enabled = !busy;
            ProviderPreset current = SelectedPreset();
            getKeyButton.Enabled = !busy && current != null && !String.IsNullOrEmpty(current.KeyPage);
            customUrlBox.Enabled = !busy;
            customEnvBox.Enabled = !busy;
            filterBox.Enabled = !busy;
            modelList.Enabled = !busy;
            if (busy) { addButton.Enabled = false; }
            else { UpdateSelectionState(); }
            loadButton.Text = busy ? "CONSULTANDO..." : "CARGAR MODELOS DISPONIBLES";
            Cursor = busy ? Cursors.WaitCursor : Cursors.Default;
            if (!String.IsNullOrEmpty(message)) { SetStatus(message, busy ? EcTheme.Cyan : EcTheme.MutedDim); }
        }

        private void SetStatus(string text, Color color)
        {
            statusLabel.Text = text;
            statusLabel.ForeColor = color;
        }

        private async void LoadModels()
        {
            ProviderPreset preset = SelectedPreset();
            if (preset == null) { return; }

            bool custom = IsCustom(preset);
            string providerId = custom ? "custom" : preset.Id;
            string providerName = custom ? "Proveedor personalizado" : preset.Name;
            string baseUrl = custom ? (customUrlBox.Text ?? "").Trim() : preset.BaseUrl;
            string envName = custom ? (customEnvBox.Text ?? "").Trim() : preset.Env;

            if (String.IsNullOrWhiteSpace(baseUrl) ||
                (baseUrl.IndexOf("https://", StringComparison.OrdinalIgnoreCase) < 0 &&
                 baseUrl.IndexOf("http://", StringComparison.OrdinalIgnoreCase) < 0))
            {
                SetStatus("La URL base debe empezar por https:// (o http:// para un servidor local).", EcTheme.Warning);
                if (custom) { customUrlBox.Focus(); }
                return;
            }
            if (String.IsNullOrWhiteSpace(envName))
            {
                SetStatus("Falta el nombre de la variable de entorno de la clave.", EcTheme.Warning);
                if (custom) { customEnvBox.Focus(); }
                return;
            }

            string key = EcApiKeys.Normalize(keyBox.Text);
            if (key.Length == 0 && !EcApiKeys.Has(envName))
            {
                SetStatus("Falta la clave de " + providerName + ". Pegala en el campo Clave de API.", EcTheme.Warning);
                keyBox.Focus();
                return;
            }

            string error = "";
            if (key.Length > 0 && !EcApiKeys.Save(envName, key, out error))
            {
                SetStatus("No se pudo guardar la clave: " + error, EcTheme.Danger);
                return;
            }

            EcApiProviderInfo provider = new EcApiProviderInfo();
            provider.Id = providerId;
            provider.Name = providerName;
            provider.BaseUrl = baseUrl.TrimEnd('/');
            provider.ApiKeyEnv = envName;

            SetBusy(true, "Consultando " + provider.BaseUrl + "/models ...");
            EcApiModelList result = null;
            try
            {
                result = await Task.Run(delegate { return EcApiConfig.FetchProviderModels(provider); });
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                {
                    SetBusy(false, "");
                    SetStatus("No se pudo consultar el proveedor: " + ex.Message, EcTheme.Danger);
                }
                return;
            }
            if (IsDisposed) { return; }
            SetBusy(false, "");

            if (!String.IsNullOrEmpty(result.Error))
            {
                SetStatus("No se pudo cargar el catalogo: " + result.Error, EcTheme.Danger);
                return;
            }

            loadedModels.Clear();
            checkedIds.Clear();
            foreach (string entry in result.Entries)
            {
                string[] parts = entry.Split('|');
                string id = parts.Length > 0 ? parts[0] : "";
                if (String.IsNullOrWhiteSpace(id)) { continue; }
                string name = (parts.Length > 1 && !String.IsNullOrEmpty(parts[1])) ? parts[1] : id;
                int context = 0;
                if (parts.Length > 2 && parts[2].StartsWith("ctx:", StringComparison.OrdinalIgnoreCase))
                {
                    int.TryParse(parts[2].Substring(4), out context);
                }
                loadedModels.Add(new ModelChoice(id, name, context));
            }

            filterBox.Text = "";
            RebuildModelList();
            if (loadedModels.Count == 0)
            {
                SetStatus(providerName + " respondio pero no devolvio modelos. Revisa la URL base o los permisos de la clave.", EcTheme.Warning);
                return;
            }

            SetStatus(providerName + " ofrece " + loadedModels.Count + " modelos. Marca uno o varios y pulsa AGREGAR.", EcTheme.Success);
            modelList.Focus();
        }

        private void OnModelItemCheck(object sender, ItemCheckEventArgs e)
        {
            if (rebuildingList) { return; }
            if (e.Index < 0 || e.Index >= modelList.Items.Count) { return; }
            ModelChoice choice = modelList.Items[e.Index] as ModelChoice;
            if (choice == null) { return; }
            if (e.NewValue == CheckState.Checked) { checkedIds.Add(choice.Id); }
            else { checkedIds.Remove(choice.Id); }
            UpdateSelectionState();
        }

        private void RebuildModelList()
        {
            if (modelList == null) { return; }
            string filter = (filterBox.Text ?? "").Trim();
            rebuildingList = true;
            modelList.BeginUpdate();
            try
            {
                modelList.Items.Clear();
                foreach (ModelChoice choice in loadedModels)
                {
                    if (filter.Length > 0)
                    {
                        string haystack = choice.Id + " " + choice.Name;
                        if (haystack.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) { continue; }
                    }
                    modelList.Items.Add(choice, checkedIds.Contains(choice.Id));
                }
            }
            finally
            {
                modelList.EndUpdate();
                rebuildingList = false;
            }
            UpdateSelectionState();
        }

        private void UpdateSelectionState()
        {
            int count = checkedIds.Count;
            if (loadedModels.Count == 0) { modelCountLabel.Text = "Sin cargar"; }
            else { modelCountLabel.Text = count + " marcados de " + loadedModels.Count; }
            addButton.Enabled = count > 0;
            addButton.Text = count > 1 ? ("AGREGAR " + count + " MODELOS") : "AGREGAR MODELO";
        }

        private void AddModels()
        {
            ProviderPreset preset = SelectedPreset();
            if (preset == null) { return; }

            List<ModelChoice> selection = new List<ModelChoice>();
            foreach (ModelChoice choice in loadedModels)
            {
                if (checkedIds.Contains(choice.Id)) { selection.Add(choice); }
            }
            if (selection.Count == 0)
            {
                SetStatus("Marca al menos un modelo de la lista.", EcTheme.Warning);
                return;
            }

            bool custom = IsCustom(preset);
            string providerId = custom ? "custom" : preset.Id;
            string providerName = custom ? "Proveedor personalizado" : preset.Name;
            string baseUrl = custom ? (customUrlBox.Text ?? "").Trim() : preset.BaseUrl;
            string envName = custom ? (customEnvBox.Text ?? "").Trim() : preset.Env;
            if (String.IsNullOrWhiteSpace(baseUrl) || String.IsNullOrWhiteSpace(envName))
            {
                SetStatus("Completa la URL base y la variable de entorno antes de agregar.", EcTheme.Warning);
                return;
            }

            string key = EcApiKeys.Normalize(keyBox.Text);
            if (key.Length > 0)
            {
                string keyError = "";
                if (!EcApiKeys.Save(envName, key, out keyError))
                {
                    SetStatus("No se pudo guardar la clave: " + keyError, EcTheme.Danger);
                    return;
                }
            }
            else if (!EcApiKeys.Has(envName))
            {
                SetStatus("Falta la clave de " + providerName + ". Pegala antes de agregar el modelo.", EcTheme.Warning);
                keyBox.Focus();
                return;
            }

            List<EcApiProviderInfo> providers = EcApiConfig.ReadProviders();
            EcApiProviderInfo target = null;
            foreach (EcApiProviderInfo provider in providers)
            {
                if (String.Equals(provider.Id, providerId, StringComparison.OrdinalIgnoreCase)) { target = provider; }
            }
            if (target == null)
            {
                target = new EcApiProviderInfo();
                target.Id = providerId;
                providers.Add(target);
            }

            target.Name = providerName;
            target.BaseUrl = baseUrl.TrimEnd('/');
            target.ApiKeyEnv = envName;

            int added = 0;
            int skipped = 0;
            foreach (ModelChoice choice in selection)
            {
                bool exists = false;
                foreach (EcApiModelInfo model in target.Models)
                {
                    if (String.Equals(model.Id, choice.Id, StringComparison.OrdinalIgnoreCase)) { exists = true; break; }
                }
                if (exists) { skipped++; continue; }

                EcApiModelInfo info = new EcApiModelInfo();
                info.Id = choice.Id;
                info.Name = String.IsNullOrWhiteSpace(choice.Name) ? choice.Id : choice.Name;
                info.Context = choice.Context > 0 ? choice.Context : 8192;
                info.Tools = true;
                info.License = "revisar terminos de " + providerName;
                target.Models.Add(info);
                added++;
            }

            string error = "";
            if (!EcApiConfig.SaveProviders(providers, out error))
            {
                SetStatus("No se pudo guardar la configuracion: " + error, EcTheme.Danger);
                return;
            }

            LastAddedProviderId = providerId;
            if (added == 0)
            {
                SetStatus("Los modelos seleccionados ya estaban configurados en " + providerName + ".", EcTheme.Warning);
            }
            else
            {
                SetStatus(added + (added == 1 ? " modelo agregado" : " modelos agregados") + " a " + providerName +
                    ". Ya aparecen en el selector Ctrl+K." + (skipped > 0 ? " (" + skipped + " ya existian)" : ""), EcTheme.Success);
            }
        }
    }
}
