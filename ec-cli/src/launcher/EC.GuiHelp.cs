// EC.GuiHelp.cs - Ventana de ayuda de EC CLI (boton Ayuda y Ctrl+/).
// Muestra comandos y atajos en una ventana modal con texto seleccionable,
// filtro instantaneo, copiado al portapapeles e insercion en el campo de entrada.
// Compila con csc.exe de .NET Framework 4.x. Codigo ASCII puro, sin BOM, finales LF.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using System.Windows.Forms;

namespace Estalingrado.EcCli
{
    internal sealed class EcHelpEntry
    {
        internal string Command;
        internal string Description;

        internal EcHelpEntry(string command, string description)
        {
            Command = command ?? "";
            Description = description ?? "";
        }
    }

    internal sealed class EcHelpSection
    {
        internal string Title;
        internal List<EcHelpEntry> Entries;

        internal EcHelpSection(string title)
        {
            Title = title ?? "";
            Entries = new List<EcHelpEntry>();
        }

        internal void Add(string command, string description)
        {
            Entries.Add(new EcHelpEntry(command, description));
        }
    }

    internal sealed class HelpDialogForm : Form
    {
        private readonly List<EcHelpSection> sections = new List<EcHelpSection>();
        private readonly TextBox filterBox;
        private readonly Label filterPlaceholder;
        private readonly RichTextBox body;
        private readonly Label counterLabel;
        private readonly Font monoFont = new Font("Consolas", 9.5F);
        private int totalLines;

        internal HelpDialogForm()
        {
            BuildSections();

            Text = "EC CLI - Ayuda";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(820, 600);
            MinimumSize = new Size(640, 460);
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
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 62F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 62F));
            root.BackColor = EcTheme.Surface;
            card.Controls.Add(root);

            // Cabecera
            Panel headerHost = new Panel();
            headerHost.Dock = DockStyle.Fill;
            headerHost.BackColor = EcTheme.SurfaceRaised;
            root.Controls.Add(headerHost, 0, 0);

            Label title = new Label();
            title.AutoSize = true;
            title.Location = new Point(18, 12);
            title.Text = "Ayuda de EC CLI";
            title.Font = new Font("Segoe UI Semibold", 13F);
            title.ForeColor = EcTheme.Text;
            title.BackColor = EcTheme.SurfaceRaised;
            headerHost.Controls.Add(title);

            Label subtitle = new Label();
            subtitle.AutoSize = true;
            subtitle.Location = new Point(19, 36);
            subtitle.Text = "ATAJOS, COMANDOS Y HERRAMIENTAS   /   SELECCIONA Y COPIA LO QUE NECESITES";
            subtitle.Font = new Font("Segoe UI Semibold", 7.5F);
            subtitle.ForeColor = EcTheme.Cyan;
            subtitle.BackColor = EcTheme.SurfaceRaised;
            headerHost.Controls.Add(subtitle);

            // Filtro
            Panel filterHost = new Panel();
            filterHost.Dock = DockStyle.Fill;
            filterHost.BackColor = EcTheme.Surface;
            root.Controls.Add(filterHost, 0, 1);

            Label filterMark = new Label();
            filterMark.AutoSize = true;
            filterMark.Location = new Point(18, 11);
            filterMark.Text = ">";
            filterMark.Font = new Font("Consolas", 10F, FontStyle.Bold);
            filterMark.ForeColor = EcTheme.Cyan;
            filterMark.BackColor = EcTheme.Terminal;
            filterHost.Controls.Add(filterMark);

            filterBox = new TextBox();
            filterBox.Bounds = new Rectangle(34, 8, 400, 24);
            filterBox.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            filterBox.BackColor = EcTheme.Terminal;
            filterBox.ForeColor = EcTheme.Text;
            filterBox.BorderStyle = BorderStyle.FixedSingle;
            filterBox.Font = new Font("Segoe UI", 10F);
            filterBox.AccessibleName = "Filtrar ayuda";
            filterBox.TextChanged += delegate { ApplyFilter(); };
            filterHost.Controls.Add(filterBox);

            filterPlaceholder = new Label();
            filterPlaceholder.AutoSize = true;
            filterPlaceholder.Location = new Point(38, 11);
            filterPlaceholder.Text = "Filtrar por comando, descripcion o seccion...";
            filterPlaceholder.Font = new Font("Segoe UI", 9.5F);
            filterPlaceholder.ForeColor = EcTheme.MutedDim;
            filterPlaceholder.BackColor = EcTheme.Terminal;
            filterPlaceholder.Click += delegate { filterBox.Focus(); };
            filterHost.Controls.Add(filterPlaceholder);
            filterPlaceholder.BringToFront();

            // Cuerpo: texto seleccionable y copiable
            body = new RichTextBox();
            body.Dock = DockStyle.Fill;
            body.BackColor = EcTheme.Terminal;
            body.ForeColor = EcTheme.Text;
            body.BorderStyle = BorderStyle.None;
            body.Font = monoFont;
            body.ReadOnly = true;
            body.ShortcutsEnabled = true;
            body.HideSelection = false;
            body.DetectUrls = false;
            body.WordWrap = true;
            body.ScrollBars = RichTextBoxScrollBars.Vertical;
            body.AccessibleName = "Ayuda de EC CLI";
            body.AccessibleDescription = "Lista de comandos y atajos. Se puede seleccionar, copiar y pegar.";
            body.MouseDoubleClick += delegate { InsertCurrentLine(); };
            body.HandleCreated += delegate { EcTheme.ApplyNativeDarkMode(body); };
            root.Controls.Add(body, 0, 2);

            // Pie con acciones: dos columnas para que el texto nunca monte sobre los botones.
            TableLayoutPanel footer = new TableLayoutPanel();
            footer.Dock = DockStyle.Fill;
            footer.ColumnCount = 2;
            footer.RowCount = 1;
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            footer.BackColor = EcTheme.Surface;
            root.Controls.Add(footer, 0, 3);

            // Texto del pie: una sola etiqueta de dos lineas, con tamano fijo, para que
// ninguna fila de tabla pueda colapsar ni solaparse con los botones.
            counterLabel = new Label();
            counterLabel.Bounds = new Rectangle(18, 14, 330, 36);
            counterLabel.AutoSize = false;
            counterLabel.TextAlign = ContentAlignment.TopLeft;
            counterLabel.ForeColor = EcTheme.Muted;
            counterLabel.Font = new Font("Segoe UI", 8F);
            counterLabel.BackColor = EcTheme.Surface;
            footer.Controls.Add(counterLabel, 0, 0);

            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.FlowDirection = FlowDirection.RightToLeft;
            buttons.Dock = DockStyle.Right;
            buttons.AutoSize = true;
            buttons.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            buttons.Padding = new Padding(0, 8, 14, 8);
            buttons.Margin = new Padding(0);
            buttons.BackColor = EcTheme.Surface;
            buttons.WrapContents = false;

            Button closeButton = EcControls.SecondaryButton("CERRAR");
            closeButton.DialogResult = DialogResult.Cancel;
            Button insertButton = EcControls.SecondaryButton("INSERTAR");
            insertButton.Click += delegate { InsertCurrentLine(); };
            Button copySelection = EcControls.SecondaryButton("COPIAR SELECCION");
            copySelection.Click += delegate { CopySelection(); };
            Button copyAll = EcControls.PrimaryButton("COPIAR TODO");
            copyAll.Click += delegate { CopyAll(); };

            buttons.Controls.Add(closeButton);
            buttons.Controls.Add(insertButton);
            buttons.Controls.Add(copySelection);
            buttons.Controls.Add(copyAll);
            footer.Controls.Add(buttons, 1, 0);

            BuildContextMenu();

            totalLines = CountLines("");
            ApplyFilter();
            Shown += delegate { filterBox.Focus(); };
            AcceptButton = copyAll;
            CancelButton = closeButton;
        }

        /// <summary>Comando elegido para insertar en el campo de entrada de la ventana principal.</summary>
        internal string SelectedCommand { get; private set; }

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
                DialogResult = DialogResult.Cancel;
                Close();
                return;
            }
            if (e.KeyCode == Keys.Enter && e.Control)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                InsertCurrentLine();
                return;
            }
            bool control = (e.Modifiers & Keys.Control) == Keys.Control;
            if (control && !e.Shift && !e.Alt)
            {
                if (e.KeyCode == Keys.A)
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    body.SelectAll();
                    body.Focus();
                    return;
                }
                if (e.KeyCode == Keys.C)
                {
                    // Sin seleccion copia la linea completa: es el gesto mas comun.
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    if (body.SelectionLength > 0) { body.Copy(); }
                    else { CopyCurrentLine(); }
                    return;
                }
            }
        }

        private void BuildContextMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Renderer = new EcToolStripRenderer(false);
            menu.BackColor = EcTheme.Surface;
            menu.ForeColor = EcTheme.Text;

            ToolStripMenuItem copySelectionItem = new ToolStripMenuItem("Copiar seleccion");
            copySelectionItem.ShortcutKeyDisplayString = "Ctrl+C";
            copySelectionItem.Click += delegate { CopySelection(); };

            ToolStripMenuItem copyLineItem = new ToolStripMenuItem("Copiar linea actual");
            copyLineItem.Click += delegate { CopyCurrentLine(); };

            ToolStripMenuItem copyAllItem = new ToolStripMenuItem("Copiar todo");
            copyAllItem.Click += delegate { CopyAll(); };

            ToolStripMenuItem selectAllItem = new ToolStripMenuItem("Seleccionar todo");
            selectAllItem.ShortcutKeyDisplayString = "Ctrl+A";
            selectAllItem.Click += delegate { body.SelectAll(); };

            ToolStripMenuItem insertItem = new ToolStripMenuItem("Insertar comando en el campo de entrada");
            insertItem.Click += delegate { InsertCurrentLine(); };

            menu.Items.Add(copySelectionItem);
            menu.Items.Add(copyLineItem);
            menu.Items.Add(copyAllItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(selectAllItem);
            menu.Items.Add(insertItem);
            body.ContextMenuStrip = menu;
        }

        private void BuildSections()
        {
            List<EcCommandEntry> catalog = MainForm.GetEcCommandCatalog();

            // Seccion de atajos propios de la ventana grafica.
            EcHelpSection shortcuts = new EcHelpSection("Atajos de teclado");
            shortcuts.Add("Ctrl+1 .. Ctrl+4", "Navega entre Conversacion, Workspace, Modelos y Agente");
            shortcuts.Add("Ctrl+P", "Abre la paleta de comandos con busqueda");
            shortcuts.Add("Ctrl+L", "Limpia la consola");
            shortcuts.Add("Ctrl+M", "Activa o silencia los avisos de sonido");
            shortcuts.Add("Ctrl+/", "Abre esta ventana de ayuda");
            shortcuts.Add("Esc", "Cancela la generacion en curso");
            shortcuts.Add("Enter / Shift+Enter", "Envia el mensaje / inserta una nueva linea");
            shortcuts.Add("Ctrl+C / Ctrl+Shift+C", "Copia la seleccion / copia toda la consola");
            shortcuts.Add("Ctrl+S", "Exporta la conversacion a un archivo de texto");
            shortcuts.Add("@archivo", "Adjunta un archivo del workspace al mensaje");
            shortcuts.Add("!comando", "Ejecuta un comando local sin pasar por el modelo");
            sections.Add(shortcuts);

            // Comandos agrupados por categoria, tomados del mismo catalogo que la paleta.
            string[] order = new string[] {
                "General", "Agentes", "Modelos", "Workspace", "Red", "Conocimiento",
                "Seguridad", "Contexto"
            };
            Dictionary<string, EcHelpSection> byCategory = new Dictionary<string, EcHelpSection>(StringComparer.OrdinalIgnoreCase);
            foreach (string category in order)
            {
                EcHelpSection empty = new EcHelpSection(category);
                byCategory[category] = empty;
            }
            foreach (EcCommandEntry entry in catalog)
            {
                string category = String.IsNullOrEmpty(entry.Category) ? "General" : entry.Category;
                if (!byCategory.ContainsKey(category)) { byCategory[category] = new EcHelpSection(category); }
                byCategory[category].Add(entry.Command, entry.Description);
            }
            foreach (string category in order)
            {
                if (byCategory.ContainsKey(category) && byCategory[category].Entries.Count > 0)
                {
                    sections.Add(byCategory[category]);
                }
            }

            EcHelpSection extras = new EcHelpSection("Comandos personalizados");
            extras.Add("/commands", "Lista los comandos del proyecto y del espacio de trabajo");
            extras.Add("/<nombre>", "Un comando propio se invoca con su nombre, por ejemplo /review");
            sections.Add(extras);
        }

        private int CountLines(string filter)
        {
            int total = 0;
            foreach (EcHelpSection section in sections)
            {
                foreach (EcHelpEntry entry in section.Entries)
                {
                    if (Matches(entry, filter)) { total++; }
                }
            }
            return total;
        }

        private static bool Matches(EcHelpEntry entry, string filter)
        {
            if (String.IsNullOrEmpty(filter)) { return true; }
            string haystack = (entry.Command + "  " + entry.Description);
            return haystack.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string FormatLine(EcHelpEntry entry)
        {
            // Consolas es monoespaciada: el relleno mantiene la columna alineada.
            string command = entry.Command;
            if (command.Length > 24) { command = command.Substring(0, 24); }
            return command.PadRight(24, ' ') + "  " + entry.Description;
        }

        private string BuildText(string filter)
        {
            StringBuilder builder = new StringBuilder();
            foreach (EcHelpSection section in sections)
            {
                List<string> lines = new List<string>();
                foreach (EcHelpEntry entry in section.Entries)
                {
                    if (Matches(entry, filter)) { lines.Add(FormatLine(entry)); }
                }
                if (lines.Count == 0) { continue; }

                if (builder.Length > 0) { builder.Append("\r\n"); }
                builder.Append("-- ");
                builder.Append(section.Title.ToUpperInvariant());
                builder.Append(" --\r\n");
                foreach (string line in lines) { builder.Append(line); builder.Append("\r\n"); }
            }
            if (builder.Length == 0) { builder.Append("Sin resultados para \"" + filter + "\"."); }
            return builder.ToString();
        }

        private void ApplyFilter()
        {
            string filter = filterBox.Text.Trim();
            filterPlaceholder.Visible = filterBox.Text.Length == 0;
            body.Text = BuildText(filter);
            body.Select(0, 0);

            int shown = CountLines(filter);
            string summary = String.IsNullOrEmpty(filter)
                ? (shown + " comandos y atajos")
                : (shown + " de " + totalLines + " coincidencias");
            counterLabel.Text = summary + Environment.NewLine +
                "Doble clic o Enter: inserta el comando en el campo";
        }

        private string LineAtCaret()
        {
            if (body.Text.Length == 0) { return ""; }
            int index = body.SelectionStart;
            if (index < 0) { index = 0; }
            if (index >= body.Text.Length) { index = body.Text.Length - 1; }
            int line = body.GetLineFromCharIndex(index);
            if (line < 0 || line >= body.Lines.Length) { return ""; }
            return body.Lines[line] ?? "";
        }

        private string CommandFromLine(string line)
        {
            if (String.IsNullOrEmpty(line)) { return ""; }
            string text = line.Trim();
            if (text.StartsWith("--") || text.StartsWith("Sin resultados")) { return ""; }
            int cut = text.IndexOf("  ", StringComparison.Ordinal);
            string command = cut > 0 ? text.Substring(0, cut) : text;
            command = command.Trim();
            if (command.StartsWith("/", StringComparison.Ordinal)) { return command; }
            return "";
        }

        private string CurrentCommand()
        {
            return CommandFromLine(LineAtCaret());
        }

        private void CopySelection()
        {
            try
            {
                if (body.SelectionLength > 0) { body.Copy(); return; }
                string command = CurrentCommand();
                if (!String.IsNullOrEmpty(command)) { Clipboard.SetText(command); return; }
                CopyCurrentLine();
            }
            catch (Exception ex)
            {
                Program.LogGuiException("HelpCopy", ex);
            }
        }

        private void CopyCurrentLine()
        {
            try
            {
                string line = LineAtCaret().Trim();
                if (!String.IsNullOrEmpty(line)) { Clipboard.SetText(line); }
            }
            catch (Exception ex)
            {
                Program.LogGuiException("HelpCopy", ex);
            }
        }

        private void CopyAll()
        {
            try
            {
                StringBuilder all = new StringBuilder();
                all.Append("EC CLI - ayuda\r\n");
                all.Append(body.Text);
                Clipboard.SetText(all.ToString());
            }
            catch (Exception ex)
            {
                Program.LogGuiException("HelpCopy", ex);
            }
        }

        private void InsertCurrentLine()
        {
            string command = CurrentCommand();
            if (String.IsNullOrEmpty(command)) { return; }
            SelectedCommand = command;
            DialogResult = DialogResult.OK;
            Close();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && monoFont != null) { monoFont.Dispose(); }
            base.Dispose(disposing);
        }
    }
}