// EC.GuiLauncher.cs - Ventana grafica de EC CLI (Estalingrado Corp).
// Worker PowerShell local + Named Pipe + terminal WinForms.
// Compila con csc.exe de .NET Framework 4.x.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Pipes;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("EC CLI")]
[assembly: System.Reflection.AssemblyDescription("Consola grafica local de codigo y seguridad - Estalingrado Corp")]
[assembly: System.Reflection.AssemblyCompany("Estalingrado Corp")]
[assembly: System.Reflection.AssemblyProduct("EC CLI")]
[assembly: System.Reflection.AssemblyInformationalVersion("0.2.0")]
[assembly: System.Reflection.AssemblyVersion("0.2.0.0")]

namespace Estalingrado.EcCli
{
    internal sealed class BridgeEvent
    {
        public int v;
        public string type;
        public string id;
        public string message;
        public string text;
        public string title;
        public string agent;
        public string model;
        public string workspace;
        public string network;
        public int providerPid;
        public string providerKind;
        public bool apiKeyReady;
        public int pid;
        public string nonce;
        public string color;
        public bool newline;
        public string web;
        public SelectOption[] options;
    }

    internal sealed class SelectOption
    {
        public string label;
        public string description;
        public string group;
        public string marker;
        public string value;
    }

    internal sealed class ConsoleSegment
    {
        public string text;
        public string color;
        public bool newline;
    }

    internal sealed class ConsoleColorRun
    {
        public Color color;
        public int start;
        public int length;
    }

    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
            {
                LogGuiException("UI", e.Exception);
                MessageBox.Show("[EC] Ocurrio un error en la interfaz grafica:\r\n\r\n" + e.Exception.Message,
                    "EC CLI", MessageBoxButtons.OK, MessageBoxIcon.Error);
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
            {
                LogGuiException("AppDomain", e.ExceptionObject as Exception);
            };
            try
            {
                Application.Run(new MainForm(args));
                return 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show("[EC] No se pudo iniciar la interfaz grafica:\r\n\r\n" + ex.Message,
                    "EC CLI", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        internal static void LogGuiException(string source, Exception exception)
        {
            try
            {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string dataDir = Path.Combine(baseDir, "data");
                if (!Directory.Exists(dataDir)) { Directory.CreateDirectory(dataDir); }
                string path = Path.Combine(dataDir, "gui-error.log");
                string entry = "[" + DateTime.Now.ToString("o") + "] " + source + Environment.NewLine +
                    (exception == null ? "Error desconocido." : exception.ToString()) + Environment.NewLine + Environment.NewLine;
                File.AppendAllText(path, entry, new UTF8Encoding(false));
            }
            catch { }
        }
    }

    internal sealed class MainForm : Form
    {
        private readonly string[] launchArgs;
        private readonly JavaScriptSerializer serializer = new JavaScriptSerializer();
        private readonly object pipeWriteLock = new object();

        private FlowLayoutPanel navBar;
        private readonly List<Control> navButtons = new List<Control>();
        private readonly List<Control> quickActionButtons = new List<Control>();
        private readonly ToolTip uiToolTip = new ToolTip();
        private bool completionNotificationPending;
        private ToolStrip statusBar;
        private ToolStripStatusLabel agentLabel;
        private ToolStripStatusLabel modelLabel;
        private ToolStripStatusLabel workspaceLabel;
        private ToolStripStatusLabel networkLabel;
        private RichTextBox consoleBox;
        private TextBox inputBox;
        private Button modelChip;
        private string providerKind = "local";
        private Button sendButton;
        private Label thinkingLabel;
        private readonly System.Windows.Forms.Timer thinkingTimer = new System.Windows.Forms.Timer();
        private int thinkingFrame;
        private string thinkingReason = "PENSANDO";

        private readonly List<ConsoleSegment> pendingConsoleSegments = new List<ConsoleSegment>();
        private readonly System.Windows.Forms.Timer consoleFlushTimer = new System.Windows.Forms.Timer();
        private string activeAgent = "-";
        private string activeWorkspace = "";
        private string lastModel = "";
        private bool consoleUserScrolled = false;
        private bool consoleFlushInProgress;

        // Scroll en pixeles del RichEdit (unidades de EM_GETSCROLLPOS / EM_SETSCROLLPOS).
        private const int EM_GETSCROLLPOS = 0x04DD;
        private const int EM_SETSCROLLPOS = 0x04DE;
        private const int SB_VERT = 1;
        private const int WM_NCHITTEST = 0x0084;
        private const int WM_NCLBUTTONDOWN = 0x00A1;
        private const int HTCAPTION = 2;
        private const int HTLEFT = 10;
        private const int HTRIGHT = 11;
        private const int HTTOP = 12;
        private const int HTTOPLEFT = 13;
        private const int HTTOPRIGHT = 14;
        private const int HTBOTTOM = 15;
        private const int HTBOTTOMLEFT = 16;
        private const int HTBOTTOMRIGHT = 17;
        private const uint SIF_RANGE = 0x1;
        private const uint SIF_PAGE = 0x2;
        private const uint SIF_POS = 0x4;

        [StructLayout(LayoutKind.Sequential)]
        private struct NativePoint
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ScrollInfo
        {
            public uint cbSize;
            public uint fMask;
            public int nMin;
            public int nMax;
            public uint nPage;
            public int nPos;
            public int nTrack;
        }

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int message, IntPtr wParam, ref NativePoint lParam);

        [DllImport("user32.dll")]
        private static extern bool GetScrollInfo(IntPtr hWnd, int bar, ref ScrollInfo scrollInfo);

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll", EntryPoint = "SendMessage")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int message, IntPtr wParam, IntPtr lParam);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hWnd, int attribute, ref int value, int size);

        private Process worker;
        private NamedPipeServerStream pipeServer;
        private StreamReader pipeReader;
        private StreamWriter pipeWriter;
        private readonly string pipeName;
        private readonly string pipeNonce;
        private bool handshakeReceived;
        private bool fatalError;
        private bool errorDialogVisible;
        private bool exitReceived;
        private bool busy = true;
        private bool shutdownStarted;
        private bool allowClose;
        private int providerPid;
        private string activeModel = "";

        internal MainForm(string[] args)
        {
            launchArgs = args ?? new string[0];
            pipeName = "ec-cli-" + Guid.NewGuid().ToString("N");
            pipeNonce = Guid.NewGuid().ToString("N");
            consoleFlushTimer.Interval = 120;
            consoleFlushTimer.Tick += delegate { FlushConsoleSegments(); };
            thinkingTimer.Interval = 140;
            thinkingTimer.Tick += delegate { AdvanceThinkingIndicator(); };
            BuildInterface();
            Shown += delegate { StartWorker(); };
            FormClosing += OnFormClosing;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                MaximizedBounds = Screen.FromHandle(Handle).WorkingArea;
                int cornerPreference = 2;
                DwmSetWindowAttribute(Handle, 33, ref cornerPreference, sizeof(int));
            }
            catch { }
        }

        private void BuildInterface()
        {
            Text = "EC CLI - Estalingrado Corp";
            StartPosition = FormStartPosition.Manual;
            Rectangle workArea = Screen.PrimaryScreen.WorkingArea;
            int targetWidth = Math.Min(1440, Math.Max(900, workArea.Width - 48));
            int targetHeight = Math.Min(860, Math.Max(600, workArea.Height - 48));
            ClientSize = new Size(targetWidth, targetHeight);
            Location = new Point(workArea.Left + Math.Max(0, (workArea.Width - Width) / 2),
                workArea.Top + Math.Max(0, (workArea.Height - Height) / 2));
            MinimumSize = new Size(960, 620);
            FormBorderStyle = FormBorderStyle.None;
            BackColor = EcTheme.Background;
            ForeColor = EcTheme.Text;
            Font = new Font("Segoe UI", 9F);
            DoubleBuffered = true;
            KeyPreview = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch { }

            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.Margin = new Padding(0);
            root.Padding = new Padding(0);
            root.ColumnCount = 1;
            root.RowCount = 2;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 50F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.BackColor = EcTheme.Background;
            Controls.Add(root);

            Panel titleBar = new Panel();
            titleBar.Dock = DockStyle.Fill;
            titleBar.Margin = new Padding(0);
            titleBar.BackColor = EcTheme.TitleBar;
            titleBar.Paint += delegate(object sender, PaintEventArgs e)
            {
                using (Pen pen = new Pen(EcTheme.Border))
                {
                    e.Graphics.DrawLine(pen, 0, titleBar.Height - 1, titleBar.Width, titleBar.Height - 1);
                }
            };
            root.Controls.Add(titleBar, 0, 0);

            TableLayoutPanel titleLayout = new TableLayoutPanel();
            titleLayout.Dock = DockStyle.Fill;
            titleLayout.Margin = new Padding(0);
            titleLayout.ColumnCount = 3;
            titleLayout.RowCount = 1;
            titleLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 102F));
            titleLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            titleLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 220F));
            titleLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            titleLayout.BackColor = EcTheme.TitleBar;
            titleBar.Controls.Add(titleLayout);

            FlowLayoutPanel windowControls = new FlowLayoutPanel();
            windowControls.Dock = DockStyle.Fill;
            windowControls.FlowDirection = FlowDirection.LeftToRight;
            windowControls.WrapContents = false;
            windowControls.Margin = new Padding(0);
            windowControls.Padding = new Padding(15, 11, 0, 0);
            windowControls.BackColor = EcTheme.TitleBar;
            titleLayout.Controls.Add(windowControls, 0, 0);

            EcWindowButton closeButton = new EcWindowButton(EcWindowButtonKind.Close);
            closeButton.Click += delegate { Close(); };
            windowControls.Controls.Add(closeButton);
            EcWindowButton minimizeButton = new EcWindowButton(EcWindowButtonKind.Minimize);
            minimizeButton.Click += delegate { WindowState = FormWindowState.Minimized; };
            windowControls.Controls.Add(minimizeButton);
            EcWindowButton maximizeButton = new EcWindowButton(EcWindowButtonKind.Maximize);
            maximizeButton.Click += delegate { ToggleMaximize(); };
            windowControls.Controls.Add(maximizeButton);

            Label windowTitle = new Label();
            windowTitle.Dock = DockStyle.Fill;
            windowTitle.Text = "EC CLI";
            windowTitle.TextAlign = ContentAlignment.MiddleCenter;
            windowTitle.Font = new Font("Segoe UI Semibold", 9F);
            windowTitle.ForeColor = EcTheme.Text;
            windowTitle.BackColor = EcTheme.TitleBar;
            titleLayout.Controls.Add(windowTitle, 1, 0);

            Label titleRight = new Label();
            titleRight.Dock = DockStyle.Fill;
            titleRight.Text = "Estalingrado Corp";
            titleRight.TextAlign = ContentAlignment.MiddleRight;
            titleRight.Padding = new Padding(0, 0, 18, 0);
            titleRight.Font = new Font("Segoe UI", 8.5F);
            titleRight.ForeColor = EcTheme.Muted;
            titleRight.BackColor = EcTheme.TitleBar;
            titleLayout.Controls.Add(titleRight, 2, 0);
            AttachTitleBarInteraction(titleBar);
            AttachTitleBarInteraction(titleLayout);
            AttachTitleBarInteraction(windowTitle);
            AttachTitleBarInteraction(titleRight);

            TableLayoutPanel content = new TableLayoutPanel();
            content.Dock = DockStyle.Fill;
            content.Margin = new Padding(0);
            content.Padding = new Padding(0);
            content.ColumnCount = 2;
            content.RowCount = 1;
            content.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 218F));
            content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            content.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            content.BackColor = EcTheme.Background;
            root.Controls.Add(content, 0, 1);

            Panel sidebarHost = new Panel();
            sidebarHost.Dock = DockStyle.Fill;
            sidebarHost.Margin = new Padding(0);
            sidebarHost.BackColor = EcTheme.Sidebar;
            sidebarHost.Paint += delegate(object sender, PaintEventArgs e)
            {
                using (Pen pen = new Pen(EcTheme.Border))
                {
                    e.Graphics.DrawLine(pen, sidebarHost.Width - 1, 0, sidebarHost.Width - 1, sidebarHost.Height);
                }
            };
            content.Controls.Add(sidebarHost, 0, 0);

            TableLayoutPanel sidebar = new TableLayoutPanel();
            sidebar.Dock = DockStyle.Fill;
            sidebar.Margin = new Padding(0);
            sidebar.ColumnCount = 1;
            sidebar.RowCount = 3;
            sidebar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            sidebar.RowStyles.Add(new RowStyle(SizeType.Absolute, 82F));
            sidebar.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            sidebar.RowStyles.Add(new RowStyle(SizeType.Absolute, 72F));
            sidebar.BackColor = EcTheme.Sidebar;
            sidebarHost.Controls.Add(sidebar);

            Panel brandPanel = new Panel();
            brandPanel.Dock = DockStyle.Fill;
            brandPanel.BackColor = EcTheme.Sidebar;
            sidebar.Controls.Add(brandPanel, 0, 0);

            EcBrandMark brandMark = new EcBrandMark(LoadBrandImage());
            brandMark.Location = new Point(16, 20);
            brandPanel.Controls.Add(brandMark);

            Label brandTitle = new Label();
            brandTitle.AutoSize = true;
            brandTitle.Location = new Point(66, 18);
            brandTitle.Text = "EC CLI";
            brandTitle.Font = new Font("Segoe UI Semibold", 13F);
            brandTitle.ForeColor = EcTheme.Text;
            brandTitle.BackColor = EcTheme.Sidebar;
            brandPanel.Controls.Add(brandTitle);

            Label brandSubtitle = new Label();
            brandSubtitle.AutoSize = true;
            brandSubtitle.Location = new Point(67, 44);
            brandSubtitle.Text = "Estalingrado Corp";
            brandSubtitle.Font = new Font("Segoe UI", 8F);
            brandSubtitle.ForeColor = EcTheme.Muted;
            brandSubtitle.BackColor = EcTheme.Sidebar;
            brandPanel.Controls.Add(brandSubtitle);

            navBar = new FlowLayoutPanel();
            navBar.Dock = DockStyle.Fill;
            navBar.FlowDirection = FlowDirection.TopDown;
            navBar.WrapContents = false;
            navBar.AutoScroll = true;
            navBar.Margin = new Padding(0);
            navBar.BackColor = EcTheme.Sidebar;
            navBar.Padding = new Padding(10, 2, 10, 4);
            sidebar.Controls.Add(navBar, 0, 1);

            AddSidebarSection("GENERAL");
            AddToolbarButton("Conversacion", delegate { inputBox.Focus(); }, "Ctrl+1", EcGlyphKind.Chat,
                "Vuelve al campo de mensaje (Ctrl+1)");
            AddToolbarButton("Workspace", delegate { QueueCommand("/workspace"); }, "Ctrl+2", EcGlyphKind.Folder,
                "Abre el selector de rutas de trabajo (Ctrl+2)");
            AddToolbarButton("Modelos", delegate { QueueCommand("/models"); }, "Ctrl+3", EcGlyphKind.Cube,
                "Abre el selector de modelos (Ctrl+3)");
            AddToolbarButton("Agente", delegate { QueueCommand("/agent"); }, "Ctrl+4", EcGlyphKind.User,
                "Cambia el agente activo (Ctrl+4)");

            AddSidebarSection("RECURSOS");
            ContextMenuStrip networkMenu = CreateContextMenu();
            EcSidebarButton networkButton = AddMenuButton("Red  \u25BE", networkMenu, "", EcGlyphKind.Globe,
                "Estado, prueba y activacion de la red web de la sesion");
            AddMenuCommand(networkMenu, "Estado y prueba", "/network test");
            AddMenuCommand(networkMenu, "Activar red", "/network on");
            AddMenuCommand(networkMenu, "Desactivar red", "/network off");
            networkButton.Click += delegate { networkMenu.Show(networkButton, new Point(0, networkButton.Height + 4)); };

            ContextMenuStrip knowledgeMenu = CreateContextMenu();
            EcSidebarButton knowledgeButton = AddMenuButton("Conocimiento  \u25BE", knowledgeMenu, "", EcGlyphKind.Book,
                "Base local de seguridad: descarga, estado y reindexado");
            AddMenuCommand(knowledgeMenu, "Estado", "/knowledge status");
            AddMenuCommand(knowledgeMenu, "Descargar seleccion", "/knowledge download");
            AddMenuCommand(knowledgeMenu, "Reindexar", "/knowledge reindex");
            knowledgeButton.Click += delegate { knowledgeMenu.Show(knowledgeButton, new Point(0, knowledgeButton.Height + 4)); };

            ContextMenuStrip commandMenu = CreateContextMenu();
            EcSidebarButton commandButton = AddMenuButton("Comandos  \u25BE", commandMenu, "", EcGlyphKind.List,
                "Estado, permisos, sesiones, auditoria y contexto");
            AddMenuCommand(commandMenu, "Estado", "/status");
            AddMenuCommand(commandMenu, "Comandos", "/commands");
            AddMenuCommand(commandMenu, "Permisos", "/permissions");
            AddMenuCommand(commandMenu, "Herramientas", "/tools");
            AddMenuCommand(commandMenu, "Compactar contexto", "/compact");
            AddMenuCommand(commandMenu, "Deshacer turno", "/undo");
            AddMenuCommand(commandMenu, "Rehacer turno", "/redo");
            AddMenuCommand(commandMenu, "Sesiones", "/session list");
            AddMenuCommand(commandMenu, "Nueva sesion", "/session new");
            AddMenuCommand(commandMenu, "Guardar sesion", "/session save");
            AddMenuCommand(commandMenu, "Auditoria", "/audit 20");
            AddMenuCommand(commandMenu, "Configuracion", "/config");
            AddMenuCommand(commandMenu, "Historial", "/history");
            AddMenuCommand(commandMenu, "Limpiar consola", "/clear");
            commandMenu.Items.Add(new ToolStripSeparator());
            AddMenuCommand(commandMenu, "Salir", "/exit");
            commandButton.Click += delegate { commandMenu.Show(commandButton, new Point(0, commandButton.Height + 4)); };

            AddSidebarSection("SOPORTE");
            AddToolbarButton("Ayuda", delegate { ShowHelpWindow(); }, "Ctrl+/", EcGlyphKind.Question,
                "Abre la ventana de ayuda con comandos y atajos (Ctrl+/)");
            AddToolbarButton("Configuracion", delegate { ShowSettingsWindow(); }, "", EcGlyphKind.Gear,
                "Abre la ventana de configuracion: sonido, modelos y mas");

            EcCardPanel localCard = new EcCardPanel();
            localCard.Dock = DockStyle.Fill;
            localCard.Margin = new Padding(12, 6, 12, 12);
            localCard.BackColor = EcTheme.Surface;
            localCard.CornerRadius = 10;
            sidebar.Controls.Add(localCard, 0, 2);

            Label localTitle = new Label();
            localTitle.AutoSize = true;
            localTitle.Location = new Point(12, 8);
            localTitle.Text = "100% LOCAL";
            localTitle.ForeColor = EcTheme.Success;
            localTitle.BackColor = EcTheme.Surface;
            localTitle.Font = new Font("Segoe UI Semibold", 8F);
            localCard.Controls.Add(localTitle);

            Label localSubtitle = new Label();
            localSubtitle.AutoSize = true;
            localSubtitle.Location = new Point(12, 29);
            localSubtitle.Text = "Privado por defecto";
            localSubtitle.ForeColor = EcTheme.Muted;
            localSubtitle.BackColor = EcTheme.Surface;
            localSubtitle.Font = new Font("Segoe UI", 8F);
            localCard.Controls.Add(localSubtitle);

            TableLayoutPanel mainLayout = new TableLayoutPanel();
            mainLayout.Dock = DockStyle.Fill;
            mainLayout.Margin = new Padding(0);
            mainLayout.Padding = new Padding(0);
            mainLayout.ColumnCount = 1;
            mainLayout.RowCount = 4;
            mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 76F));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 158F));
            mainLayout.BackColor = EcTheme.Background;
            content.Controls.Add(mainLayout, 1, 0);

            Panel mainHeader = new Panel();
            mainHeader.Dock = DockStyle.Fill;
            mainHeader.BackColor = EcTheme.Background;
            mainLayout.Controls.Add(mainHeader, 0, 0);

            Label conversationTitle = new Label();
            conversationTitle.AutoSize = true;
            conversationTitle.Location = new Point(26, 10);
            conversationTitle.Text = "Conversacion";
            conversationTitle.Font = new Font("Segoe UI Semibold", 18F);
            conversationTitle.ForeColor = EcTheme.Text;
            conversationTitle.BackColor = EcTheme.Background;
            mainHeader.Controls.Add(conversationTitle);

            Label conversationSubtitle = new Label();
            conversationSubtitle.AutoSize = true;
            conversationSubtitle.Location = new Point(29, 46);
            conversationSubtitle.Text = "Asistente local de codigo y seguridad";
            conversationSubtitle.Font = new Font("Segoe UI", 9F);
            conversationSubtitle.ForeColor = EcTheme.Muted;
            conversationSubtitle.BackColor = EcTheme.Background;
            mainHeader.Controls.Add(conversationSubtitle);

            Label sessionBadge = new Label();
            sessionBadge.Dock = DockStyle.Right;
            sessionBadge.Width = 148;
            sessionBadge.Padding = new Padding(0, 0, 26, 0);
            sessionBadge.Text = "IR3C5.CORE";
            sessionBadge.TextAlign = ContentAlignment.MiddleRight;
            sessionBadge.Font = new Font("Segoe UI Semibold", 8.5F);
            sessionBadge.ForeColor = EcTheme.Cyan;
            sessionBadge.BackColor = EcTheme.Background;
            mainHeader.Controls.Add(sessionBadge);

            Panel consoleArea = new Panel();
            consoleArea.Dock = DockStyle.Fill;
            consoleArea.BackColor = EcTheme.Background;
            consoleArea.Padding = new Padding(24, 2, 24, 8);
            mainLayout.Controls.Add(consoleArea, 0, 1);

            EcCardPanel consoleCard = new EcCardPanel();
            consoleCard.Dock = DockStyle.Fill;
            consoleCard.BackColor = EcTheme.Surface;
            consoleArea.Controls.Add(consoleCard);

            TableLayoutPanel consoleLayout = new TableLayoutPanel();
            consoleLayout.Dock = DockStyle.Fill;
            consoleLayout.ColumnCount = 1;
            consoleLayout.RowCount = 2;
            consoleLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            consoleLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));
            consoleLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            consoleLayout.BackColor = EcTheme.Surface;
            consoleCard.Controls.Add(consoleLayout);

            Panel consoleHeader = new Panel();
            consoleHeader.Dock = DockStyle.Fill;
            consoleHeader.BackColor = EcTheme.Surface;
            consoleLayout.Controls.Add(consoleHeader, 0, 0);

            Label consoleTitle = new Label();
            consoleTitle.AutoSize = true;
            consoleTitle.Location = new Point(16, 12);
            consoleTitle.Text = "Terminal";
            consoleTitle.Font = new Font("Segoe UI Semibold", 9F);
            consoleTitle.ForeColor = EcTheme.Text;
            consoleTitle.BackColor = EcTheme.Surface;
            consoleHeader.Controls.Add(consoleTitle);

            Label consoleBadge = new Label();
            consoleBadge.AutoSize = true;
            consoleBadge.Location = new Point(91, 13);
            consoleBadge.Text = "SALIDA EN VIVO";
            consoleBadge.Font = new Font("Segoe UI Semibold", 7.5F);
            consoleBadge.ForeColor = EcTheme.Cyan;
            consoleBadge.BackColor = EcTheme.Surface;
            consoleHeader.Controls.Add(consoleBadge);

            thinkingLabel = new Label();
            thinkingLabel.Dock = DockStyle.Right;
            thinkingLabel.Width = 148;
            thinkingLabel.TextAlign = ContentAlignment.MiddleCenter;
            thinkingLabel.Text = "EN ESPERA";
            thinkingLabel.Font = new Font("Segoe UI Semibold", 8F);
            thinkingLabel.ForeColor = EcTheme.MutedDim;
            thinkingLabel.BackColor = EcTheme.Surface;
            consoleHeader.Controls.Add(thinkingLabel);

            Panel consoleActions = new Panel();
            consoleActions.Dock = DockStyle.Right;
            consoleActions.Width = 198;
            consoleActions.BackColor = EcTheme.Surface;
            consoleHeader.Controls.Add(consoleActions);

            Button copyButton = EcControls.SecondaryButton("Copiar");
            copyButton.SetBounds(8, 6, 84, 30);
            copyButton.Click += delegate { CopyConsoleSelection(); };
            consoleActions.Controls.Add(copyButton);

            Button exportButton = EcControls.SecondaryButton("Exportar");
            exportButton.SetBounds(100, 6, 90, 30);
            exportButton.Click += delegate { ExportConsoleToFile(); };
            consoleActions.Controls.Add(exportButton);

            Panel terminalHost = new Panel();
            terminalHost.Dock = DockStyle.Fill;
            terminalHost.BackColor = EcTheme.Terminal;
            terminalHost.Padding = new Padding(18, 14, 14, 12);
            consoleLayout.Controls.Add(terminalHost, 0, 1);

            consoleBox = new RichTextBox();
            consoleBox.Dock = DockStyle.Fill;
            consoleBox.ReadOnly = true;
            consoleBox.BackColor = EcTheme.Terminal;
            consoleBox.ForeColor = EcTheme.Text;
            consoleBox.BorderStyle = BorderStyle.None;
            consoleBox.Font = new Font("Consolas", 10.5F);
            consoleBox.WordWrap = true;
            consoleBox.ScrollBars = RichTextBoxScrollBars.Vertical;
            consoleBox.DetectUrls = true;
            consoleBox.HideSelection = false;
            consoleBox.TabStop = true;
            consoleBox.ShortcutsEnabled = true;
            consoleBox.HandleCreated += delegate { EcTheme.ApplyNativeDarkMode(consoleBox); };
            consoleBox.VScroll += OnConsoleVScroll;
            consoleBox.ContextMenuStrip = CreateConsoleContextMenu();
            terminalHost.Controls.Add(consoleBox);

            statusBar = new ToolStrip();
            statusBar.Dock = DockStyle.Fill;
            statusBar.GripStyle = ToolStripGripStyle.Hidden;
            statusBar.BackColor = EcTheme.Surface;
            statusBar.ForeColor = EcTheme.Muted;
            statusBar.Padding = new Padding(16, 1, 16, 1);
            statusBar.Renderer = new EcToolStripRenderer(false);
            mainLayout.Controls.Add(statusBar, 0, 2);

            agentLabel = new ToolStripStatusLabel("AGENTE  -");
            agentLabel.ForeColor = EcTheme.Cyan;
            agentLabel.Font = new Font("Segoe UI Semibold", 8F);
            modelLabel = new ToolStripStatusLabel("MODELO  -");
            modelLabel.ForeColor = EcTheme.Text;
            workspaceLabel = new ToolStripStatusLabel("WORKSPACE  -");
            workspaceLabel.ForeColor = EcTheme.Muted;
            networkLabel = new ToolStripStatusLabel("RED  -");
            networkLabel.ForeColor = EcTheme.Muted;
            statusBar.Items.Add(agentLabel);
            statusBar.Items.Add(new ToolStripSeparator());
            statusBar.Items.Add(modelLabel);
            statusBar.Items.Add(new ToolStripSeparator());
            statusBar.Items.Add(workspaceLabel);
            statusBar.Items.Add(new ToolStripSeparator());
            statusBar.Items.Add(networkLabel);
            ToolStripStatusLabel filler = new ToolStripStatusLabel("");
            filler.Spring = true;
            statusBar.Items.Add(filler);
            ToolStripStatusLabel privateBadge = new ToolStripStatusLabel("PRIVADO");
            privateBadge.ForeColor = EcTheme.Success;
            privateBadge.Font = new Font("Segoe UI Semibold", 8F);
            statusBar.Items.Add(privateBadge);

            Panel composerArea = new Panel();
            composerArea.Dock = DockStyle.Fill;
            composerArea.BackColor = EcTheme.Background;
            composerArea.Padding = new Padding(24, 6, 24, 16);
            mainLayout.Controls.Add(composerArea, 0, 3);

            EcCardPanel composerCard = new EcCardPanel();
            composerCard.Dock = DockStyle.Fill;
            composerCard.BackColor = EcTheme.Surface;
            composerArea.Controls.Add(composerCard);

            TableLayoutPanel composerLayout = new TableLayoutPanel();
            composerLayout.Dock = DockStyle.Fill;
            composerLayout.ColumnCount = 2;
            composerLayout.RowCount = 4;
            composerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            composerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 116F));
            composerLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
            composerLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            composerLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 22F));
            composerLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28F));
            composerLayout.Padding = new Padding(8, 6, 8, 4);
            composerLayout.BackColor = EcTheme.Surface;
            composerCard.Controls.Add(composerLayout);

            // Fila de cambio rapido de modelo: local o API sin salir del composer.
            Panel modelRow = new Panel();
            modelRow.Dock = DockStyle.Fill;
            modelRow.BackColor = EcTheme.Surface;
            composerLayout.Controls.Add(modelRow, 0, 0);

            modelChip = EcControls.SecondaryButton("MODELO: ...");
            modelChip.AutoSize = false;
            modelChip.Bounds = new Rectangle(0, 0, 300, 26);
            modelChip.Font = new Font("Segoe UI Semibold", 8F);
            modelChip.TextAlign = ContentAlignment.MiddleLeft;
            modelChip.Padding = new Padding(10, 0, 10, 0);
            modelChip.Cursor = Cursors.Hand;
            modelChip.Click += delegate { ShowModelPicker(); };
            modelRow.Controls.Add(modelChip);

            Label modelHint = new Label();
            modelHint.AutoSize = true;
            modelHint.Location = new Point(310, 6);
            modelHint.Text = "pulsa para cambiar entre modelos locales y por API";
            modelHint.Font = new Font("Segoe UI", 8F);
            modelHint.ForeColor = EcTheme.MutedDim;
            modelHint.BackColor = EcTheme.Surface;
            modelRow.Controls.Add(modelHint);

            TableLayoutPanel inputHost = new TableLayoutPanel();
            inputHost.Dock = DockStyle.Fill;
            inputHost.ColumnCount = 1;
            inputHost.RowCount = 2;
            inputHost.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            inputHost.RowStyles.Add(new RowStyle(SizeType.Absolute, 20F));
            inputHost.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            inputHost.BackColor = EcTheme.SurfaceRaised;
            inputHost.Padding = new Padding(14, 7, 14, 4);
            composerLayout.Controls.Add(inputHost, 0, 1);

            Label inputCaption = new Label();
            inputCaption.Dock = DockStyle.Fill;
            inputCaption.Text = "MENSAJE O COMANDO";
            inputCaption.TextAlign = ContentAlignment.MiddleLeft;
            inputCaption.Font = new Font("Segoe UI Semibold", 7.5F);
            inputCaption.ForeColor = EcTheme.MutedDim;
            inputCaption.BackColor = EcTheme.SurfaceRaised;
            inputHost.Controls.Add(inputCaption, 0, 0);

            inputBox = new TextBox();
            inputBox.Dock = DockStyle.Fill;
            inputBox.Font = new Font("Segoe UI", 10.5F);
            inputBox.BackColor = EcTheme.SurfaceRaised;
            inputBox.ForeColor = EcTheme.Text;
            inputBox.BorderStyle = BorderStyle.None;
            inputBox.Margin = new Padding(0);
            inputBox.AccessibleName = "Entrada de comandos de EC CLI";
            inputBox.Multiline = true;
            inputBox.AcceptsReturn = true;
            inputBox.MaxLength = 16384;
            inputBox.ScrollBars = ScrollBars.None;
            inputBox.KeyDown += OnInputKeyDown;
            inputBox.Enter += delegate { composerCard.BorderColor = EcTheme.Cyan; };
            inputBox.Leave += delegate { composerCard.BorderColor = EcTheme.Border; };
            inputHost.Controls.Add(inputBox, 0, 1);

            sendButton = EcControls.PrimaryButton("ENVIAR");
            sendButton.Dock = DockStyle.Fill;
            sendButton.Margin = new Padding(10, 12, 2, 12);
            sendButton.Click += delegate { OnSendClick(); };
            composerLayout.Controls.Add(sendButton, 1, 1);

            Label inputHint = new Label();
            inputHint.Dock = DockStyle.Fill;
            inputHint.AutoEllipsis = true;
            inputHint.Margin = new Padding(6, 0, 0, 0);
            inputHint.Text = "Enter para enviar  |  Shift+Enter para nueva linea  |  @archivo para adjuntar";
            inputHint.TextAlign = ContentAlignment.MiddleLeft;
            inputHint.Font = new Font("Segoe UI", 8F);
            inputHint.ForeColor = EcTheme.MutedDim;
            inputHint.BackColor = EcTheme.Surface;
            composerLayout.Controls.Add(inputHint, 0, 2);

            FlowLayoutPanel quickActions = new FlowLayoutPanel();
            quickActions.Dock = DockStyle.Fill;
            quickActions.FlowDirection = FlowDirection.LeftToRight;
            quickActions.WrapContents = false;
            quickActions.Margin = new Padding(0);
            quickActions.Padding = new Padding(6, 4, 0, 0);
            quickActions.BackColor = EcTheme.Surface;

            Label quickLabel = new Label();
            quickLabel.AutoSize = false;
            quickLabel.Size = new Size(78, 20);
            quickLabel.Margin = new Padding(0, 4, 2, 0);
            quickLabel.Text = "SUGERENCIAS";
            quickLabel.TextAlign = ContentAlignment.MiddleLeft;
            quickLabel.Font = new Font("Segoe UI Semibold", 7F);
            quickLabel.ForeColor = EcTheme.MutedDim;
            quickLabel.BackColor = EcTheme.Surface;
            quickActions.Controls.Add(quickLabel);

            AddQuickAction(quickActions, "Analizar proyecto",
                "Analiza la estructura del proyecto actual, sus modulos y riesgos principales, y propone un plan de trabajo priorizado.");
            AddQuickAction(quickActions, "Revisar seguridad",
                "Revisa el estado actual del proyecto en busca de fugas de secretos, permisos excesivos y riesgos de ejecucion.");
            AddQuickAction(quickActions, "Explicar codigo",
                "Explica el flujo principal de ejecucion de este repositorio con referencias a los archivos clave.");
            composerLayout.Controls.Add(quickActions, 0, 3);
            composerLayout.SetColumnSpan(quickActions, 2);

            thinkingReason = "INICIANDO";
            SetBusy(true);
        }

        private void AddQuickAction(FlowLayoutPanel host, string caption, string prompt)
        {
            Button button = EcControls.SecondaryButton(caption);
            button.AutoSize = false;
            button.Size = new Size(Math.Max(104, (caption.Length * 7) + 26), 22);
            button.Margin = new Padding(4, 0, 4, 0);
            button.Font = new Font("Segoe UI", 8F);
            button.Cursor = Cursors.Hand;
            button.Click += delegate
            {
                inputBox.Text = prompt;
                inputBox.Focus();
                inputBox.SelectionStart = prompt.Length;
            };
            uiToolTip.SetToolTip(button, prompt);
            host.Controls.Add(button);
            quickActionButtons.Add(button);
        }

        private void AddSidebarSection(string text)
        {
            Label section = new Label();
            section.AutoSize = false;
            section.Size = new Size(184, 25);
            section.Margin = new Padding(10, 10, 4, 1);
            section.Text = text;
            section.TextAlign = ContentAlignment.BottomLeft;
            section.Font = new Font("Segoe UI Semibold", 7F);
            section.ForeColor = EcTheme.MutedDim;
            section.BackColor = EcTheme.Sidebar;
            navBar.Controls.Add(section);
        }

        private void AttachTitleBarInteraction(Control control)
        {
            control.MouseDown += OnTitleBarMouseDown;
            control.DoubleClick += delegate { ToggleMaximize(); };
        }

        private void ToggleMaximize()
        {
            WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
        }

        private void OnTitleBarMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) { return; }
            ReleaseCapture();
            SendMessage(Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg != WM_NCHITTEST || WindowState != FormWindowState.Normal) { return; }
            long packed = m.LParam.ToInt64();
            int screenX = (short)(packed & 0xFFFF);
            int screenY = (short)((packed >> 16) & 0xFFFF);
            Point point = PointToClient(new Point(screenX, screenY));
            const int grip = 8;
            bool left = point.X <= grip;
            bool right = point.X >= ClientSize.Width - grip;
            bool top = point.Y <= grip;
            bool bottom = point.Y >= ClientSize.Height - grip;
            if (top && left) { m.Result = (IntPtr)HTTOPLEFT; }
            else if (top && right) { m.Result = (IntPtr)HTTOPRIGHT; }
            else if (bottom && left) { m.Result = (IntPtr)HTBOTTOMLEFT; }
            else if (bottom && right) { m.Result = (IntPtr)HTBOTTOMRIGHT; }
            else if (left) { m.Result = (IntPtr)HTLEFT; }
            else if (right) { m.Result = (IntPtr)HTRIGHT; }
            else if (top) { m.Result = (IntPtr)HTTOP; }
            else if (bottom) { m.Result = (IntPtr)HTBOTTOM; }
        }

        private void AddToolbarButton(string text, EventHandler action, string hint, EcGlyphKind glyph, string tooltip)
        {
            AddNavButton(text, action, hint, glyph, tooltip);
        }

        private EcSidebarButton AddNavButton(string text, EventHandler action, string hint, EcGlyphKind glyph, string tooltip)
        {
            EcSidebarButton button = new EcSidebarButton(text);
            button.Selected = text == "Conversacion";
            button.Glyph = glyph;
            button.Hint = hint;
            if (action != null) { button.Click += action; }
            if (!String.IsNullOrEmpty(tooltip)) { uiToolTip.SetToolTip(button, tooltip); }
            navBar.Controls.Add(button);
            navButtons.Add(button);
            return button;
        }

        private EcSidebarButton AddMenuButton(string text, ContextMenuStrip menu, string hint, EcGlyphKind glyph, string tooltip)
        {
            return AddNavButton(text, null, hint, glyph, tooltip);
        }

        private ContextMenuStrip CreateContextMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.BackColor = EcTheme.SurfaceRaised;
            menu.ForeColor = EcTheme.Muted;
            menu.ShowImageMargin = false;
            menu.Font = new Font("Segoe UI", 9F);
            menu.Renderer = new EcToolStripRenderer(false);
            return menu;
        }

        private void AddMenuCommand(ContextMenuStrip menu, string text, string command)
        {
            ToolStripMenuItem item = new ToolStripMenuItem(text);
            item.BackColor = EcTheme.SurfaceRaised;
            item.ForeColor = EcTheme.Muted;
            item.Click += delegate { QueueCommand(command); };
            menu.Items.Add(item);
        }

        private void StartWorker()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string script = Path.Combine(Path.Combine(baseDir, "scripts"), "Start-EC.ps1");
            string powershell = FindPowerShell();
            if (!File.Exists(script) || powershell == null)
            {
                MessageBox.Show("No se encontro Start-EC.ps1 o powershell.exe.", "EC CLI",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                allowClose = true;
                Close();
                return;
            }

            try
            {
                pipeServer = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous);

                Thread acceptThread = new Thread(AcceptPipe);
                acceptThread.IsBackground = true;
                acceptThread.Start();

                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = powershell;
                psi.Arguments = BuildArguments(script);
                psi.WorkingDirectory = baseDir;
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.StandardOutputEncoding = new UTF8Encoding(false);
                psi.StandardErrorEncoding = new UTF8Encoding(false);
                psi.EnvironmentVariables["EC_GUI_NONCE"] = pipeNonce;

                worker = Process.Start(psi);
                worker.EnableRaisingEvents = true;
                worker.Exited += delegate { OnWorkerExited(); };
                StartOutputReader(worker.StandardOutput.BaseStream, false);
                StartOutputReader(worker.StandardError.BaseStream, true);
                AppendConsole("EC CLI - iniciando worker local...\r\n");
            }
            catch (Exception ex)
            {
                MessageBox.Show("No se pudo iniciar el worker:\r\n\r\n" + ex.Message, "EC CLI",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                allowClose = true;
                Close();
            }
        }

        private void AcceptPipe()
        {
            try
            {
                pipeServer.WaitForConnection();
                try
                {
                    string actualUser = pipeServer.GetImpersonationUserName();
                    string expectedUser = WindowsIdentity.GetCurrent().Name;
                    if (!String.IsNullOrEmpty(actualUser) &&
                        !actualUser.Equals(expectedUser, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new UnauthorizedAccessException("El cliente del pipe no pertenece al usuario actual.");
                    }
                }
                catch (UnauthorizedAccessException) { throw; }
                catch { }

                UTF8Encoding encoding = new UTF8Encoding(false);
                pipeReader = new StreamReader(pipeServer, encoding, false, 4096, true);
                pipeWriter = new StreamWriter(pipeServer, encoding, 4096, true);
                pipeWriter.AutoFlush = true;
                pipeWriter.NewLine = "\n";

                Thread readerThread = new Thread(ReadPipe);
                readerThread.IsBackground = true;
                readerThread.Start();
            }
            catch (Exception ex)
            {
                BeginSafe(delegate { AppendConsole("[ERROR] Pipe de la GUI: " + ex.Message + "\r\n"); });
            }
        }

        private void ReadPipe()
        {
            try
            {
                while (!allowClose)
                {
                    string line = pipeReader.ReadLine();
                    if (line == null) { break; }
                    if (line.Length > 1048576)
                    {
                        BeginSafe(delegate { AppendConsole("[ERROR] Evento GUI demasiado grande: se cerro la sesion.\r\n"); });
                        break;
                    }
                    if (line.Trim().Length == 0) { continue; }
                    BridgeEvent evt;
                    try { evt = serializer.Deserialize<BridgeEvent>(line); }
                    catch (Exception ex)
                    {
                        BeginSafe(delegate { AppendConsole("[ERROR] Evento GUI invalido: " + ex.Message + "\r\n"); });
                        continue;
                    }
                    if (evt.v != 1 || !String.Equals(evt.nonce, pipeNonce, StringComparison.Ordinal))
                    {
                        BeginSafe(delegate { AppendConsole("[ERROR] Protocolo GUI invalido: se cerro la sesion.\r\n"); });
                        break;
                    }
                    BridgeEvent current = evt;
                    BeginSafe(delegate { HandleBridgeEvent(current); });
                }
            }
            catch (Exception ex)
            {
                if (!allowClose)
                {
                    BeginSafe(delegate { AppendConsole("[ERROR] Lectura del pipe: " + ex.Message + "\r\n"); });
                }
            }
        }

        private void HandleBridgeEvent(BridgeEvent evt)
        {
            if (evt == null || String.IsNullOrEmpty(evt.type)) { return; }
            switch (evt.type)
            {
                case "hello":
                    if (worker == null || evt.pid <= 0 || evt.pid != worker.Id)
                    {
                        AppendConsole("[ERROR] El worker no supero la validacion de identidad.\r\n");
                        allowClose = true;
                        Close();
                        break;
                    }
                    handshakeReceived = true;
                    AppendConsole("Worker local conectado y validado.\r\n");
                    break;
                case "output":
                    AppendConsoleColored(evt.text, evt.color, evt.newline);
                    break;
                case "clear":
                    ClearConsole();
                    break;
                case "state":
                    activeAgent = String.IsNullOrEmpty(evt.agent) ? "-" : evt.agent;
                    agentLabel.Text = "AGENTE  " + Shorten(activeAgent, 14);
                    agentLabel.ToolTipText = "Agente activo: " + activeAgent;
                    modelLabel.Text = "MODELO  " + ShortenTail(evt.model, 34);
                    modelLabel.ToolTipText = evt.model;
                    if (!String.IsNullOrEmpty(lastModel) &&
                        !String.Equals(lastModel, evt.model, StringComparison.OrdinalIgnoreCase))
                    {
                        // El cambio de modelo queda marcado: se resalta la etiqueta del estado.
                        modelLabel.ForeColor = EcTheme.CyanBright;
                        modelLabel.ToolTipText = "Modelo cambiado: " + evt.model + " (antes: " + lastModel + ")";
                    }
                    else
                    {
                        modelLabel.ForeColor = EcTheme.Text;
                    }
                    lastModel = evt.model;
                    activeWorkspace = String.IsNullOrEmpty(evt.workspace) ? "-" : evt.workspace;
                    workspaceLabel.Text = "WORKSPACE  " + LeafName(activeWorkspace);
                    workspaceLabel.ToolTipText = activeWorkspace;
                    networkLabel.Text = "RED  " + Shorten(evt.web, 3) + "  |  NET " + Shorten(evt.network, 8);
                    networkLabel.ToolTipText = "Red web: " + evt.web + " | Internet: " + evt.network;
                    networkLabel.ForeColor = String.Equals(evt.web, "ON", StringComparison.OrdinalIgnoreCase)
                        ? EcTheme.Success : EcTheme.Muted;
                    if (evt.providerPid > 0) { providerPid = evt.providerPid; }
                    // El chip del composer muestra el modelo activo y si es local o API.
                    activeModel = evt.model;
                    if (!String.IsNullOrEmpty(evt.providerKind)) { providerKind = evt.providerKind; }
                    if (!String.IsNullOrEmpty(evt.model) && evt.model.IndexOf('/') >= 0 && String.IsNullOrEmpty(evt.providerKind))
                    {
                        providerKind = evt.model.StartsWith("local/", StringComparison.OrdinalIgnoreCase) ? "local" : "api";
                    }
                    UpdateModelChip();
                    break;
                case "idle":
                    FlushConsoleSegments();
                    busy = false;
                    SetBusy(false);
                    inputBox.Focus();
                    if (completionNotificationPending)
                    {
                        completionNotificationPending = false;
                        EcNotificationSound.PlayCompleted();
                    }
                    break;
                case "confirm":
                    FlushConsoleSegments();
                    EcNotificationSound.PlayAttention();
                    ConfirmOperation(evt);
                    break;
                case "select":
                    FlushConsoleSegments();
                    EcNotificationSound.PlayAttention();
                    SelectOption(evt);
                    break;
                case "prompt":
                    FlushConsoleSegments();
                    EcNotificationSound.PlayAttention();
                    PromptOperation(evt);
                    break;
                case "error":
                    fatalError = true;
                    completionNotificationPending = false;
                    EcNotificationSound.PlayError();
                    AppendConsole("[ERROR] " + evt.message + "\r\n");
                    errorDialogVisible = true;
                    try
                    {
                        MessageBox.Show(this, "[EC] El worker local detuvo la sesion:\r\n\r\n" + evt.message,
                            "EC CLI", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                    finally { errorDialogVisible = false; }
                    if (exitReceived)
                    {
                        allowClose = true;
                        Close();
                    }
                    break;
                case "exit":
                    exitReceived = true;
                    if (fatalError && errorDialogVisible) { break; }
                    allowClose = true;
                    Close();
                    break;
            }
        }

        private void ConfirmOperation(BridgeEvent evt)
        {
            DialogResult result;
            using (ConfirmationForm form = new ConfirmationForm(evt.message))
            {
                result = form.ShowDialog(this);
            }
            SendAnswer(evt.id, result == DialogResult.Yes ? "yes" : "no");
        }

        private void SelectOption(BridgeEvent evt)
        {
            string value = null;
            using (SelectionForm form = new SelectionForm(evt.title, evt.options))
            {
                if (form.ShowDialog(this) == DialogResult.OK) { value = form.SelectedValue; }
            }
            SendAnswer(evt.id, value ?? "");
        }

        private void PromptOperation(BridgeEvent evt)
        {
            string value = "";
            using (PromptForm form = new PromptForm(evt.message))
            {
                if (form.ShowDialog(this) == DialogResult.OK) { value = form.Value; }
            }
            SendAnswer(evt.id, value);
        }

        private static bool IsModelTurn(string command)
        {
            if (String.IsNullOrEmpty(command)) { return false; }
            string value = command.Trim();
            if (!value.StartsWith("/")) { return true; }
            string[] parts = value.Split(new char[] { ' ' }, 2);
            string name = parts[0].ToLowerInvariant();
            return name == "/harness" || name == "/scan" || name == "/router";
        }

        private void ToggleNotificationSound()
        {
            bool enabled = !EcNotificationSound.Enabled;
            EcNotificationSound.SetEnabled(enabled);
            if (enabled) { EcNotificationSound.PlayCompleted(); }
        }

        private void SendAnswer(string id, string value)
        {
            Dictionary<string, object> data = new Dictionary<string, object>();
            data["v"] = 1;
            data["nonce"] = pipeNonce;
            data["type"] = "answer";
            data["id"] = id;
            data["value"] = value;
            SendBridge(data);
        }

        internal void QueueCommand(string command)
        {
            if (busy || pipeWriter == null) { return; }
            busy = true;
            completionNotificationPending = IsModelTurn(command);
            thinkingReason = "PENSANDO";
            SetBusy(true);
            AppendConsole("EC\\" + activeAgent + "> " + command + "\r\n");
            Dictionary<string, object> data = new Dictionary<string, object>();
            data["v"] = 1;
            data["nonce"] = pipeNonce;
            data["type"] = "command";
            data["id"] = Guid.NewGuid().ToString("N");
            data["text"] = command;
            SendBridge(data);
        }

        private void SendInput()
        {
            string command = inputBox.Text.Trim();
            if (command.Length == 0) { return; }
            inputBox.Clear();
            QueueCommand(command);
        }

        private void CancelGeneration()
        {
            if (!busy || pipeWriter == null) { return; }
            try
            {
                Dictionary<string, object> data = new Dictionary<string, object>();
                data["v"] = 1;
                data["nonce"] = pipeNonce;
                data["type"] = "cancel";
                data["id"] = Guid.NewGuid().ToString("N");
                lock (pipeWriteLock)
                {
                    pipeWriter.WriteLine(serializer.Serialize(data));
                    pipeWriter.Flush();
                }
                AppendConsole("\r\n[INTERRUMPIDO POR USUARIO]\r\n");
            }
            catch (Exception ex)
            {
                AppendConsole("[ERROR] No se pudo cancelar: " + ex.Message + "\r\n");
            }
            completionNotificationPending = false;
        }

        private void OnSendClick()
        {
            if (busy) { CancelGeneration(); return; }
            SendInput();
        }

        private void OnInputKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter && !e.Shift)
            {
                e.SuppressKeyPress = true;
                SendInput();
            }
        }

        /// <summary>
        /// Atajos globales de la ventana: funcionan con cualquier control enfocado.
        /// Ctrl+1..4 navegan, Ctrl+P abre la paleta, Ctrl+K cambia de modelo, Ctrl+L limpia, Ctrl+M alterna el sonido y Ctrl+/ abre la ventana de ayuda.
        /// </summary>
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape && busy)
            {
                CancelGeneration();
                e.Handled = true;
                e.SuppressKeyPress = true;
                return;
            }

            bool control = (e.Modifiers & Keys.Control) == Keys.Control;
            if (!control || e.Shift || e.Alt) { return; }

            switch (e.KeyCode)
            {
                case Keys.D1: InvokeEcNavigationShortcut("Conversacion"); break;
                case Keys.D2: InvokeEcNavigationShortcut("Workspace"); break;
                case Keys.D3: InvokeEcNavigationShortcut("Modelos"); break;
                case Keys.D4: InvokeEcNavigationShortcut("Agente"); break;
                case Keys.L:
                    if (!busy) { QueueCommand("/clear"); }
                    break;
                case Keys.M:
                    ToggleNotificationSound();
                    break;
                case Keys.K:
                    ShowModelPicker();
                    break;
                case Keys.P:
                    ShowCommandPalette();
                    break;
                // Keys.Oem2 y Keys.OemQuestion comparten valor en el teclado espanol (/).
                case Keys.Oem2:
                    ShowHelpWindow();
                    break;
                default:
                    return;
            }
            e.Handled = true;
            e.SuppressKeyPress = true;
        }

        private void InvokeEcNavigationShortcut(string section)
        {
            if (busy) { return; }
            switch (section)
            {
                case "Conversacion":
                    inputBox.Focus();
                    break;
                case "Workspace":
                    QueueCommand("/workspace");
                    break;
                case "Modelos":
                    QueueCommand("/models");
                    break;
                case "Agente":
                    QueueCommand("/agent");
                    break;
            }
        }

        private void ShowCommandPalette()
        {
            try
            {
                using (CommandPaletteForm palette = new CommandPaletteForm(GetEcCommandCatalog()))
                {
                    if (palette.ShowDialog(this) == DialogResult.OK &&
                        !String.IsNullOrEmpty(palette.SelectedCommand))
                    {
                        QueueCommand(palette.SelectedCommand);
                    }
                }
            }
            catch (Exception ex)
            {
                Program.LogGuiException("Palette", ex);
                AppendConsole("[ERROR] No se pudo abrir la paleta de comandos: " + ex.Message + "\r\n");
            }
        }

        /// <summary>
        /// Ventana de ayuda modal: no escribe en la consola, muestra comandos y atajos
        /// con texto seleccionable y permite insertar un comando en el campo de entrada.
        /// </summary>
        /// <summary>
        /// Selector rapido de modelo desde el composer: lista locales y API y envia
        /// /model al worker con el id elegido (provider/model).
        /// </summary>
        private void ShowModelPicker()
        {
            try
            {
                List<EcModelEntry> models = ModelPickerForm.ReadAvailableModels();
                if (models.Count == 0)
                {
                    AppendConsole("[INFO] No hay modelos disponibles: revisa models/ y config/apiProviders.\r\n");
                    return;
                }
                using (ModelPickerForm picker = new ModelPickerForm(models))
                {
                    if (picker.ShowDialog(this) == DialogResult.OK &&
                        !String.IsNullOrEmpty(picker.SelectedModelId))
                    {
                        QueueCommand("/model " + picker.SelectedModelId);
                    }
                }
            }
            catch (Exception ex)
            {
                Program.LogGuiException("ModelPicker", ex);
                AppendConsole("[ERROR] No se pudo abrir el selector de modelos: " + ex.Message + "\r\n");
            }
        }

        /// <summary>Actualiza el chip de modelo del composer con el id activo y su tipo.</summary>
        private void UpdateModelChip()
        {
            if (modelChip == null) { return; }
            string kind = providerKind == "api" ? "API" : "local";
            string label = "MODELO: " + (String.IsNullOrEmpty(activeModel) ? "..." : activeModel) + "  [" + kind + "]";
            modelChip.Text = label;
            Color color = providerKind == "api" ? EcTheme.Success : EcTheme.Cyan;
            modelChip.ForeColor = color;
            uiToolTip.SetToolTip(modelChip, "Pulsa para cambiar de modelo (local o API)");
        }

        private void ShowHelpWindow()
        {
            try
            {
                using (HelpDialogForm help = new HelpDialogForm())
                {
                    if (help.ShowDialog(this) == DialogResult.OK &&
                        !String.IsNullOrEmpty(help.SelectedCommand))
                    {
                        inputBox.Text = help.SelectedCommand;
                        inputBox.Focus();
                        inputBox.SelectionStart = inputBox.Text.Length;
                    }
                }
            }
            catch (Exception ex)
            {
                Program.LogGuiException("Help", ex);
                AppendConsole("[ERROR] No se pudo abrir la ventana de ayuda: " + ex.Message + "\r\n");
            }
        }

        /// <summary>
        /// Ventana de configuracion modal: sonido, descarga de modelos y mas.
        /// </summary>
        private void ShowSettingsWindow()
        {
            try
            {
                using (SettingsDialogForm settings = new SettingsDialogForm(this))
                {
                    settings.ShowDialog(this);
                }
            }
            catch (Exception ex)
            {
                Program.LogGuiException("Settings", ex);
                AppendConsole("[ERROR] No se pudo abrir la ventana de configuracion: " + ex.Message + "\r\n");
            }
        }

        internal static List<EcCommandEntry> GetEcCommandCatalog()
        {
            List<EcCommandEntry> entries = new List<EcCommandEntry>();
            entries.Add(new EcCommandEntry("/help", "Muestra la ayuda completa de EC CLI", "General"));
            entries.Add(new EcCommandEntry("/commands", "Lista comandos integrados y personalizados", "General"));
            entries.Add(new EcCommandEntry("/skills", "Lista los skills disponibles del proyecto", "General"));
            entries.Add(new EcCommandEntry("/agents", "Lista agentes y sus modos", "Agentes"));
            entries.Add(new EcCommandEntry("/agent", "Cambia el agente activo", "Agentes"));
            entries.Add(new EcCommandEntry("/harness", "Envia una mision al agente activo", "Agentes"));
            entries.Add(new EcCommandEntry("/tools", "Lista herramientas del agente actual", "General"));
            entries.Add(new EcCommandEntry("/status", "Estado del modelo local y del workspace", "General"));
            entries.Add(new EcCommandEntry("/models", "Abre el selector de modelos", "Modelos"));
            entries.Add(new EcCommandEntry("/model", "Cambia de modelo", "Modelos"));
            entries.Add(new EcCommandEntry("/use", "Alias de /model", "Modelos"));
            entries.Add(new EcCommandEntry("/workspace", "Abre el selector de rutas de trabajo", "Workspace"));
            entries.Add(new EcCommandEntry("/path", "Alias rapido de /workspace", "Workspace"));
            entries.Add(new EcCommandEntry("/network", "Estado y control de la red web", "Red"));
            entries.Add(new EcCommandEntry("/knowledge", "Gestiona la base local de seguridad", "Conocimiento"));
            entries.Add(new EcCommandEntry("/scan", "Escaneo activo autorizado", "Seguridad"));
            entries.Add(new EcCommandEntry("/router", "Auditoria defensiva del router propio", "Seguridad"));
            entries.Add(new EcCommandEntry("/permissions", "Muestra politica y reglas finas", "Seguridad"));
            entries.Add(new EcCommandEntry("/audit", "Ultimos eventos de auditoria", "Seguridad"));
            entries.Add(new EcCommandEntry("/session", "Gestiona las sesiones", "General"));
            entries.Add(new EcCommandEntry("/clear", "Limpia la consola actual", "General"));
            entries.Add(new EcCommandEntry("/compact", "Compacta el contexto del historial", "Contexto"));
            entries.Add(new EcCommandEntry("/undo", "Revierte el ultimo turno con snapshot", "Contexto"));
            entries.Add(new EcCommandEntry("/redo", "Reaplica el turno deshecho", "Contexto"));
            entries.Add(new EcCommandEntry("/config", "Muestra la configuracion efectiva", "General"));
            entries.Add(new EcCommandEntry("/history", "Muestra el historial de comandos", "General"));
            entries.Add(new EcCommandEntry("/exit", "Cierra la sesion", "General"));
            return entries;
        }

        private void SendBridge(Dictionary<string, object> data)
        {
            try
            {
                lock (pipeWriteLock)
                {
                    if (pipeWriter == null) { return; }
                    pipeWriter.WriteLine(serializer.Serialize(data));
                    pipeWriter.Flush();
                }
            }
            catch (Exception ex)
            {
                AppendConsole("[ERROR] No se pudo enviar a EC CLI: " + ex.Message + "\r\n");
            }
        }

        private void SetBusy(bool value)
        {
            foreach (Control control in navButtons)
            {
                control.Enabled = !value;
            }
            foreach (Control control in quickActionButtons)
            {
                control.Enabled = !value;
            }
            inputBox.Enabled = !value;
            sendButton.Enabled = true;
            if (value)
            {
                sendButton.Text = "DETENER";
                sendButton.BackColor = EcTheme.Danger;
                sendButton.ForeColor = EcTheme.OnAccent;
                StartThinking(thinkingReason);
            }
            else
            {
                sendButton.Text = "ENVIAR";
                sendButton.BackColor = EcTheme.Cyan;
                sendButton.ForeColor = EcTheme.OnAccent;
                StopThinking();
            }
        }

        private void StartThinking(string reason)
        {
            thinkingReason = String.IsNullOrEmpty(reason) ? "PENSANDO" : reason;
            thinkingFrame = 0;
            if (thinkingLabel != null)
            {
                thinkingLabel.ForeColor = EcTheme.Cyan;
                AdvanceThinkingIndicator();
            }
            thinkingTimer.Start();
        }

        private void StopThinking()
        {
            thinkingTimer.Stop();
            if (thinkingLabel != null)
            {
                thinkingLabel.Text = "EN ESPERA";
                thinkingLabel.ForeColor = EcTheme.MutedDim;
            }
        }

        private void AdvanceThinkingIndicator()
        {
            if (thinkingLabel == null) { return; }
            thinkingFrame = (thinkingFrame + 1) % 6;
            string dots = new string('.', (thinkingFrame % 3) + 1);
            thinkingLabel.Text = thinkingReason + " " + dots;
            thinkingLabel.ForeColor = (thinkingFrame % 2 == 0) ? EcTheme.CyanBright : EcTheme.Cyan;
        }

        private void StartOutputReader(Stream stream, bool error)
        {
            Thread thread = new Thread(new ThreadStart(delegate
            {
                byte[] buffer = new byte[4096];
                Decoder decoder = new UTF8Encoding(false).GetDecoder();
                char[] chars = new char[4096];
                try
                {
                    while (true)
                    {
                        int count = stream.Read(buffer, 0, buffer.Length);
                        if (count <= 0) { break; }
                        int charCount = decoder.GetChars(buffer, 0, count, chars, 0);
                        if (charCount <= 0) { continue; }
                        string text = new string(chars, 0, charCount);
                        string prefix = error ? "[stderr] " : "";
                        BeginSafe(delegate { AppendConsole(prefix + text); });
                    }
                }
                catch { }
            }));
            thread.IsBackground = true;
            thread.Start();
        }

        private void AppendConsole(string text)
        {
            QueueConsoleSegment(text, "Gray", false);
        }

        private void AppendConsoleColored(string text, string colorName, bool newline)
        {
            QueueConsoleSegment(text, colorName, newline);
        }

        private void QueueConsoleSegment(string text, string colorName, bool newline)
        {
            if (InvokeRequired)
            {
                try
                {
                    BeginInvoke(new Action<string, string, bool>(QueueConsoleSegment), text, colorName, newline);
                }
                catch { }
                return;
            }

            if (String.IsNullOrEmpty(text) && !newline) { return; }
            string color = String.IsNullOrEmpty(colorName) ? "Gray" : colorName;
            if (pendingConsoleSegments.Count > 0)
            {
                ConsoleSegment previous = pendingConsoleSegments[pendingConsoleSegments.Count - 1];
                if (!previous.newline && !newline &&
                    String.Equals(previous.color, color, StringComparison.OrdinalIgnoreCase))
                {
                    previous.text = (previous.text ?? "") + (text ?? "");
                    if (!consoleFlushTimer.Enabled) { consoleFlushTimer.Start(); }
                    return;
                }
            }

            ConsoleSegment segment = new ConsoleSegment();
            segment.text = text ?? "";
            segment.color = color;
            segment.newline = newline;
            pendingConsoleSegments.Add(segment);
            if (!consoleFlushTimer.Enabled) { consoleFlushTimer.Start(); }
        }

        private void FlushConsoleSegments()
        {
            if (consoleFlushInProgress || pendingConsoleSegments.Count == 0)
            {
                consoleFlushTimer.Stop();
                return;
            }

            consoleFlushTimer.Stop();
            List<ConsoleSegment> batch = new List<ConsoleSegment>(pendingConsoleSegments);
            pendingConsoleSegments.Clear();

            bool followTail = IsConsoleAtBottom();

            // Posicion exacta en pixeles antes de agregar texto: al agregar solo al final,
            // el contenido visible no cambia, asi que restaurar el mismo Y deja la vista quieta.
            int savedScrollY = followTail ? 0 : GetConsoleScrollY();

            Color previousColor = consoleBox.SelectionColor;
            consoleFlushInProgress = true;
            try
            {
                // Un solo AppendText por lote: evita los multiples relayouts del RichTextBox
                // (cada AppendText re-scrubeaba el control y generaba el temblor vertical).
                StringBuilder sb = new StringBuilder();
                List<ConsoleColorRun> runs = new List<ConsoleColorRun>();
                for (int i = 0; i < batch.Count; i++)
                {
                    ConsoleSegment segment = batch[i];
                    string piece = segment.text ?? "";
                    if (segment.newline) { piece += "\r\n"; }
                    if (piece.Length == 0) { continue; }

                    Color color = MapConsoleColor(segment.color);
                    if (runs.Count > 0 && runs[runs.Count - 1].color == color)
                    {
                        runs[runs.Count - 1].length += piece.Length;
                    }
                    else
                    {
                        ConsoleColorRun run = new ConsoleColorRun();
                        run.color = color;
                        run.start = sb.Length;
                        run.length = piece.Length;
                        runs.Add(run);
                    }
                    sb.Append(piece);
                }

                if (sb.Length == 0) { return; }

                int appendStart = consoleBox.TextLength;
                consoleBox.AppendText(sb.ToString());

                // Colores sobre el rango ya insertado.
                for (int i = 0; i < runs.Count; i++)
                {
                    ConsoleColorRun run = runs[i];
                    consoleBox.Select(appendStart + run.start, run.length);
                    consoleBox.SelectionColor = run.color;
                }

                consoleBox.SelectionColor = previousColor;

                if (followTail)
                {
                    ScrollConsoleToBottom();
                    consoleUserScrolled = false;
                }
                else
                {
                    // Restaura el pixel exacto: la vista queda clavada mientras el modelo escribe.
                    SetConsoleScrollY(savedScrollY);
                }
            }
            catch (Exception ex)
            {
                Program.LogGuiException("Console", ex);
            }
            finally
            {
                consoleFlushInProgress = false;
            }
        }

        /// <summary>
        /// Lleva la consola al fondo visual exacto. ScrollToCaret() se queda ~11px corto
        /// (la ultima linea envuelta no termina de entrar), lo que hacia que el fondo real
        /// se detectara como "usuario scrolleado" y el follow nunca se reanudara.
        /// </summary>
        private void ScrollConsoleToBottom()
        {
            try
            {
                if (!consoleBox.IsHandleCreated) { return; }
                consoleBox.Select(consoleBox.TextLength, 0);
                SetConsoleScrollY(GetConsoleBottomScrollY());
            }
            catch { }
        }

        /// <summary>
        /// Fuerza al RichTextBox a terminar de medir el texto para que las consultas de
        /// posicion devuelvan el layout real. Sin esto, WordWrap deja el rango desactualizado
        /// y la deteccion de "estoy en el fondo" puede fallar.
        /// </summary>
        private void ForceConsoleLayout()
        {
            try
            {
                if (consoleBox.TextLength == 0) { return; }
                consoleBox.GetPositionFromCharIndex(consoleBox.TextLength - 1);
            }
            catch { }
        }

        private void ClearConsole()
        {
            consoleFlushTimer.Stop();
            pendingConsoleSegments.Clear();
            consoleUserScrolled = false;
            consoleBox.Clear();
            consoleBox.SelectionStart = 0;
            consoleBox.SelectionLength = 0;
        }

        private void OnConsoleVScroll(object sender, EventArgs e)
        {
            if (consoleFlushInProgress) { return; }
            consoleUserScrolled = !IsConsoleAtBottomNative();
        }

        private void CopyConsoleSelection()
        {
            try
            {
                if (consoleBox.SelectionLength > 0)
                {
                    Clipboard.SetText(consoleBox.SelectedText, TextDataFormat.UnicodeText);
                }
                else
                {
                    Clipboard.SetText(consoleBox.Text, TextDataFormat.UnicodeText);
                }
                thinkingLabel.Text = "COPIADO";
                thinkingLabel.ForeColor = EcTheme.Success;
                thinkingTimer.Stop();
                Task.Delay(1200).ContinueWith(_ => BeginSafe(delegate { if (!busy) { thinkingLabel.Text = "EN ESPERA"; thinkingLabel.ForeColor = EcTheme.MutedDim; } }));
            }
            catch (Exception ex)
            {
                AppendConsole("[ERROR] No se pudo copiar: " + ex.Message + "\r\n");
            }
        }

        private void ExportConsoleToFile()
        {
            try
            {
                using (SaveFileDialog dlg = new SaveFileDialog())
                {
                    dlg.Title = "Exportar consola a archivo";
                    dlg.Filter = "Archivos de texto (*.txt)|*.txt|Todos los archivos (*.*)|*.*";
                    dlg.DefaultExt = "txt";
                    dlg.FileName = "ec-chat-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt";
                    dlg.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                    if (dlg.ShowDialog(this) == DialogResult.OK)
                    {
                        string header = "EC CLI - Exportacion de chat\r\n";
                        header += "Fecha: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\r\n";
                        header += "Agente: " + activeAgent + "\r\n";
                        header += "Modelo: " + lastModel + "\r\n";
                        header += "Workspace: " + activeWorkspace + "\r\n";
                        header += new string('=', 72) + "\r\n\r\n";
                        File.WriteAllText(dlg.FileName, header + consoleBox.Text, new UTF8Encoding(false));
                        thinkingLabel.Text = "EXPORTADO";
                        thinkingLabel.ForeColor = EcTheme.Success;
                        thinkingTimer.Stop();
                        Task.Delay(1200).ContinueWith(_ => BeginSafe(delegate { if (!busy) { thinkingLabel.Text = "EN ESPERA"; thinkingLabel.ForeColor = EcTheme.MutedDim; } }));
                    }
                }
            }
            catch (Exception ex)
            {
                AppendConsole("[ERROR] No se pudo exportar: " + ex.Message + "\r\n");
            }
        }

        private ContextMenuStrip CreateConsoleContextMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.BackColor = EcTheme.SurfaceRaised;
            menu.ForeColor = EcTheme.Text;
            menu.Renderer = new EcToolStripRenderer(false);

            ToolStripMenuItem copyItem = new ToolStripMenuItem("Copiar seleccion");
            copyItem.ShortcutKeys = Keys.Control | Keys.C;
            copyItem.Click += delegate { CopyConsoleSelection(); };
            menu.Items.Add(copyItem);

            ToolStripMenuItem copyAllItem = new ToolStripMenuItem("Copiar todo");
            copyAllItem.ShortcutKeys = Keys.Control | Keys.Shift | Keys.C;
            copyAllItem.Click += delegate { consoleBox.SelectAll(); CopyConsoleSelection(); };
            menu.Items.Add(copyAllItem);

            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem exportItem = new ToolStripMenuItem("Exportar a archivo...");
            exportItem.ShortcutKeys = Keys.Control | Keys.S;
            exportItem.Click += delegate { ExportConsoleToFile(); };
            menu.Items.Add(exportItem);

            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem clearItem = new ToolStripMenuItem("Limpiar consola");
            clearItem.Click += delegate { QueueCommand("/clear"); };
            menu.Items.Add(clearItem);

            menu.Opening += delegate { copyItem.Enabled = consoleBox.TextLength > 0; copyAllItem.Enabled = consoleBox.TextLength > 0; exportItem.Enabled = consoleBox.TextLength > 0; };
            return menu;
        }

        private bool IsConsoleAtBottom()
        {
            return !consoleUserScrolled && IsConsoleAtBottomNative();
        }

        private bool IsConsoleAtBottomNative()
        {
            try
            {
                if (consoleBox.TextLength == 0) { return true; }
                ForceConsoleLayout();

                int tolerance = Math.Max(3, consoleBox.Font.Height);
                ScrollInfo info;
                if (TryGetConsoleScrollInfo(out info))
                {
                    // Sin desbordamiento, todo el texto cabe: siempre estamos en el fondo.
                    if (info.nMax <= (int)info.nPage) { return true; }
                    return info.nPos >= GetConsoleBottomScrollY(info) - tolerance;
                }

                // Fallback cuando RichEdit no responde GetScrollInfo: medir cuanto falta
                // para que la ultima linea entre completa y comparar con el scroll actual.
                return GetConsoleScrollY() >= GetConsoleBottomScrollY() - tolerance;
            }
            catch { return true; }
        }

        private bool TryGetConsoleScrollInfo(out ScrollInfo info)
        {
            info = new ScrollInfo();
            try
            {
                if (!consoleBox.IsHandleCreated) { return false; }
                info.cbSize = (uint)Marshal.SizeOf(typeof(ScrollInfo));
                info.fMask = SIF_RANGE | SIF_PAGE | SIF_POS;
                return GetScrollInfo(consoleBox.Handle, SB_VERT, ref info);
            }
            catch { return false; }
        }

        /// <summary>
        /// Posicion maxima en pixeles en la que la ultima linea sigue completamente visible.
        /// EM_GETSCROLLPOS/EM_SETSCROLLPOS usan nMax como limite, pero el fondo visual es
        /// nMax - nPage (~1466 frente a ~1830 en la consola de prueba).
        /// </summary>
        private int GetConsoleBottomScrollY()
        {
            ScrollInfo info;
            if (TryGetConsoleScrollInfo(out info)) { return GetConsoleBottomScrollY(info); }

            try
            {
                int len = consoleBox.TextLength;
                if (len == 0) { return 0; }
                Point end = consoleBox.GetPositionFromCharIndex(len);
                int missing = end.Y + Math.Max(1, consoleBox.Font.Height) - consoleBox.ClientSize.Height;
                return GetConsoleScrollY() + Math.Max(0, missing);
            }
            catch { return GetConsoleScrollY(); }
        }

        private static int GetConsoleBottomScrollY(ScrollInfo info)
        {
            int bottom = info.nMax - (int)info.nPage;
            return bottom < 0 ? 0 : bottom;
        }

        /// <summary>Posicion vertical real del scroll en pixeles (EM_GETSCROLLPOS).</summary>
        private int GetConsoleScrollY()
        {
            try
            {
                if (!consoleBox.IsHandleCreated) { return 0; }
                NativePoint point = new NativePoint();
                IntPtr result = SendMessage(consoleBox.Handle, EM_GETSCROLLPOS, IntPtr.Zero, ref point);
                return result == IntPtr.Zero ? 0 : point.Y;
            }
            catch { return 0; }
        }

        /// <summary>Restaura la posicion vertical en pixeles (EM_SETSCROLLPOS).</summary>
        private void SetConsoleScrollY(int y)
        {
            try
            {
                if (!consoleBox.IsHandleCreated || y < 0) { return; }
                NativePoint point = new NativePoint();
                point.Y = y;
                SendMessage(consoleBox.Handle, EM_SETSCROLLPOS, IntPtr.Zero, ref point);
            }
            catch { }
        }

        private static Color MapConsoleColor(string name)
        {
            switch ((name ?? String.Empty).ToLowerInvariant())
            {
                case "cyan": return EcTheme.Cyan;
                case "green": return EcTheme.Success;
                case "yellow": return EcTheme.Warning;
                case "red": return EcTheme.Danger;
                case "darkgray": return EcTheme.Muted;
                case "gray": return EcTheme.Text;
                default: return EcTheme.Text;
            }
        }

        private void BeginSafe(Action action)
        {
            try
            {
                if (IsDisposed || Disposing) { return; }
                BeginInvoke(action);
            }
            catch { }
        }

        private string BuildArguments(string script)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("-NoProfile -ExecutionPolicy Bypass -File ");
            sb.Append(Quote(script));
            sb.Append(" -GuiPipe ");
            sb.Append(Quote(pipeName));
            foreach (string arg in launchArgs)
            {
                sb.Append(' ');
                sb.Append(Quote(arg));
            }
            return sb.ToString();
        }

        private static string Quote(string value)
        {
            if (value == null) { return "\"\""; }
            if (value.Length > 0 && value.IndexOfAny(new[] { ' ', '\t', '"' }) < 0) { return value; }
            StringBuilder sb = new StringBuilder();
            sb.Append('"');
            int backslashes = 0;
            foreach (char c in value)
            {
                if (c == '\\') { backslashes++; continue; }
                if (c == '"')
                {
                    sb.Append('\\', backslashes * 2 + 1);
                    sb.Append('"');
                    backslashes = 0;
                    continue;
                }
                if (backslashes > 0) { sb.Append('\\', backslashes); backslashes = 0; }
                sb.Append(c);
            }
            if (backslashes > 0) { sb.Append('\\', backslashes * 2); }
            sb.Append('"');
            return sb.ToString();
        }

        private static Image LoadBrandImage()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string[] candidates = new string[]
            {
                Path.Combine(Path.Combine(baseDir, "assets"), "logo.jpg"),
                Path.Combine(Path.Combine(baseDir, "assets"), "logo.png")
            };
            foreach (string path in candidates)
            {
                try
                {
                    if (!File.Exists(path)) { continue; }
                    using (Image source = Image.FromFile(path))
                    {
                        return new Bitmap(source);
                    }
                }
                catch { }
            }
            return null;
        }

        private static string FindPowerShell()
        {
            string windir = Environment.GetEnvironmentVariable("SystemRoot") ?? @"C:\Windows";
            string candidate = Path.Combine(windir, @"System32\WindowsPowerShell\v1.0\powershell.exe");
            if (File.Exists(candidate)) { return candidate; }
            string path = Environment.GetEnvironmentVariable("PATH") ?? String.Empty;
            foreach (string dir in path.Split(Path.PathSeparator))
            {
                try
                {
                    string exe = Path.Combine(dir.Trim(), "powershell.exe");
                    if (File.Exists(exe)) { return exe; }
                }
                catch { }
            }
            return null;
        }

        private static string Shorten(string value, int max)
        {
            if (String.IsNullOrEmpty(value)) { return "-"; }
            if (value.Length <= max) { return value; }
            return value.Substring(0, Math.Max(1, max - 3)) + "...";
        }

        /// <summary>Recorta por la izquierda: en modelos largos importa mas el final del identificador.</summary>
        private static string ShortenTail(string value, int max)
        {
            if (String.IsNullOrEmpty(value)) { return "-"; }
            if (value.Length <= max) { return value; }
            return "..." + value.Substring(value.Length - Math.Max(1, max - 3));
        }

        /// <summary>Ultima carpeta de una ruta: la barra de estado muestra solo lo relevante.</summary>
        private static string LeafName(string path)
        {
            if (String.IsNullOrEmpty(path)) { return "-"; }
            string trimmed = path.TrimEnd('\\', '/');
            int index = trimmed.LastIndexOfAny(new char[] { '\\', '/' });
            if (index >= 0 && index < trimmed.Length - 1) { return trimmed.Substring(index + 1); }
            return trimmed;
        }

        private void OnWorkerExited()
        {
            BeginSafe(delegate
            {
                if (allowClose) { return; }
                if (fatalError || errorDialogVisible)
                {
                    exitReceived = true;
                    return;
                }
                allowClose = true;
                if (!handshakeReceived)
                {
                    string detail = "El worker local termino antes de completar el handshake.";
                    AppendConsole("[ERROR] " + detail + "\r\n");
                    Program.LogGuiException("Worker", new InvalidOperationException(detail));
                }
                Close();
            });
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (allowClose)
            {
                Cleanup();
                base.OnFormClosing(e);
                return;
            }
            e.Cancel = true;
            if (shutdownStarted) { return; }
            shutdownStarted = true;
            try
            {
                if (pipeWriter != null && worker != null && !worker.HasExited)
                {
                    Dictionary<string, object> data = new Dictionary<string, object>();
                    data["v"] = 1;
                    data["nonce"] = pipeNonce;
                    data["type"] = "command";
                    data["id"] = Guid.NewGuid().ToString("N");
                    data["text"] = "/exit";
                    SendBridge(data);
                    worker.WaitForExit(8000);
                }
                if (worker != null && !worker.HasExited)
                {
                    try { worker.Kill(); } catch { }
                }
                StopProviderFallback();
            }
            catch { }
            allowClose = true;
            Close();
        }

        private void StopProviderFallback()
        {
            if (providerPid <= 0) { return; }
            try
            {
                Process provider = Process.GetProcessById(providerPid);
                string path = provider.MainModule.FileName;
                if (path.EndsWith("llama-server.exe", StringComparison.OrdinalIgnoreCase))
                {
                    provider.Kill();
                    provider.WaitForExit(3000);
                }
                provider.Dispose();
            }
            catch { }
        }

        private void Cleanup()
        {
            try { consoleFlushTimer.Stop(); consoleFlushTimer.Dispose(); } catch { }
            try { thinkingTimer.Stop(); thinkingTimer.Dispose(); } catch { }
            try { uiToolTip.Dispose(); } catch { }
            try { if (pipeWriter != null) { pipeWriter.Dispose(); } } catch { }
            try { if (pipeReader != null) { pipeReader.Dispose(); } } catch { }
            try { if (pipeServer != null) { pipeServer.Dispose(); } } catch { }
            try { if (worker != null) { worker.Dispose(); } } catch { }
        }
    }

    /// <summary>Base de los dialogos: aplica barra de titulo nativa en modo oscuro.</summary>
    internal class EcDialogForm : Form
    {
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            EcTheme.ApplyNativeDarkTitleBar(this);
        }
    }

    internal sealed class ConfirmationForm : EcDialogForm
    {
        internal ConfirmationForm(string message)
        {
            Text = "EC CLI - Confirmar operacion";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(580, 310);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            BackColor = EcTheme.Background;
            ForeColor = EcTheme.Text;
            Font = new Font("Segoe UI", 9F);

            Label icon = new Label();
            icon.Text = "!";
            icon.Font = new Font("Segoe UI", 17F, FontStyle.Bold);
            icon.TextAlign = ContentAlignment.MiddleCenter;
            icon.BackColor = EcTheme.Warning;
            icon.ForeColor = EcTheme.Background;
            icon.SetBounds(20, 20, 42, 42);

            Label title = new Label();
            title.Text = "Confirmar operacion sensible";
            title.Font = new Font("Segoe UI Semibold", 12F);
            title.ForeColor = EcTheme.Text;
            title.AutoSize = true;
            title.Location = new Point(78, 20);

            Label subtitle = new Label();
            subtitle.Text = "ESTALINGRADO CORP  /  CONTROL DE ACCESO";
            subtitle.Font = new Font("Segoe UI Semibold", 7F);
            subtitle.ForeColor = EcTheme.Cyan;
            subtitle.AutoSize = true;
            subtitle.Location = new Point(79, 46);

            EcCardPanel messageCard = new EcCardPanel();
            messageCard.SetBounds(20, 82, 540, 150);
            messageCard.BackColor = EcTheme.Surface;

            Label messageLabel = new Label();
            messageLabel.Dock = DockStyle.Fill;
            messageLabel.Text = message ?? "Esta accion requiere tu confirmacion.";
            messageLabel.ForeColor = EcTheme.Muted;
            messageLabel.Font = new Font("Segoe UI", 9.5F);
            messageLabel.TextAlign = ContentAlignment.TopLeft;
            messageLabel.AutoEllipsis = true;
            messageLabel.Padding = new Padding(14);
            messageCard.Controls.Add(messageLabel);

            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.SetBounds(20, 248, 540, 42);
            buttons.FlowDirection = FlowDirection.RightToLeft;
            buttons.BackColor = EcTheme.Background;

            Button yes = EcControls.PrimaryButton("CONFIRMAR");
            yes.DialogResult = DialogResult.Yes;
            Button no = EcControls.SecondaryButton("CANCELAR");
            no.DialogResult = DialogResult.No;
            buttons.Controls.Add(yes);
            buttons.Controls.Add(no);

            Controls.Add(icon);
            Controls.Add(title);
            Controls.Add(subtitle);
            Controls.Add(messageCard);
            Controls.Add(buttons);

            AcceptButton = no;
            CancelButton = no;
        }
    }

    internal sealed class SelectionForm : EcDialogForm
    {
        private readonly List<SelectOption> allOptions;
        private readonly List<SelectOption> visibleOptions = new List<SelectOption>();
        private readonly TextBox filterBox;
        private readonly ListBox listBox;
        private readonly Label detailLabel;
        private readonly Button acceptButton;

        internal SelectionForm(string title, SelectOption[] options)
        {
            allOptions = options == null ? new List<SelectOption>() : new List<SelectOption>(options);
            Text = String.IsNullOrEmpty(title) ? "Seleccionar" : title;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(720, 480);
            MinimumSize = new Size(560, 360);
            BackColor = EcTheme.Background;
            ForeColor = EcTheme.Text;
            FormBorderStyle = FormBorderStyle.Sizable;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;

            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.ColumnCount = 1;
            root.RowCount = 4;
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 38F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 64F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 48F));
            root.Padding = new Padding(10);
            root.BackColor = EcTheme.Background;
            Controls.Add(root);

            filterBox = new TextBox();
            filterBox.Dock = DockStyle.Fill;
            filterBox.BackColor = EcTheme.Terminal;
            filterBox.ForeColor = EcTheme.Text;
            filterBox.BorderStyle = BorderStyle.FixedSingle;
            filterBox.Font = new Font("Segoe UI", 9F);
            filterBox.TextChanged += delegate { ApplyFilter(); };
            root.Controls.Add(filterBox, 0, 0);

            listBox = new ListBox();
            listBox.Dock = DockStyle.Fill;
            listBox.BackColor = EcTheme.Terminal;
            listBox.ForeColor = EcTheme.Text;
            listBox.BorderStyle = BorderStyle.FixedSingle;
            listBox.Font = new Font("Segoe UI", 9F);
            listBox.IntegralHeight = false;
            listBox.HorizontalScrollbar = true;
            listBox.HandleCreated += delegate { EcTheme.ApplyNativeDarkMode(listBox); };
            listBox.SelectedIndexChanged += delegate { UpdateDetail(); };
            listBox.DoubleClick += delegate { AcceptSelection(); };
            root.Controls.Add(listBox, 0, 1);

            detailLabel = new Label();
            detailLabel.Dock = DockStyle.Fill;
            detailLabel.AutoEllipsis = true;
            detailLabel.TextAlign = ContentAlignment.TopLeft;
            detailLabel.ForeColor = EcTheme.Muted;
            detailLabel.Font = new Font("Segoe UI", 9F);
            root.Controls.Add(detailLabel, 0, 2);

            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.Dock = DockStyle.Fill;
            buttons.FlowDirection = FlowDirection.RightToLeft;
            buttons.BackColor = EcTheme.Background;
            Button cancel = EcControls.SecondaryButton("Cancelar");
            cancel.DialogResult = DialogResult.Cancel;
            acceptButton = EcControls.PrimaryButton("Seleccionar");
            acceptButton.Enabled = false;
            acceptButton.Click += delegate { AcceptSelection(); };
            buttons.Controls.Add(acceptButton);
            buttons.Controls.Add(cancel);
            root.Controls.Add(buttons, 0, 3);

            AcceptButton = acceptButton;
            CancelButton = cancel;
            ApplyFilter();
        }

        internal string SelectedValue { get; private set; }

        private void ApplyFilter()
        {
            string filter = filterBox.Text.Trim().ToLowerInvariant();
            visibleOptions.Clear();
            listBox.Items.Clear();
            foreach (SelectOption option in allOptions)
            {
                string haystack = ((option.group ?? "") + " " + (option.label ?? "") + " " +
                    (option.description ?? "")).ToLowerInvariant();
                if (filter.Length > 0 && haystack.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) { continue; }
                visibleOptions.Add(option);
                string marker = String.IsNullOrEmpty(option.marker) ? " " : option.marker;
                string group = String.IsNullOrEmpty(option.group) ? "" : option.group + " / ";
                listBox.Items.Add(group + marker + " " + (option.label ?? "") + "  -  " + (option.description ?? ""));
            }
            if (listBox.Items.Count > 0) { listBox.SelectedIndex = 0; }
            UpdateDetail();
        }

        private void UpdateDetail()
        {
            acceptButton.Enabled = listBox.SelectedIndex >= 0 && listBox.SelectedIndex < visibleOptions.Count;
            if (acceptButton.Enabled)
            {
                SelectOption option = visibleOptions[listBox.SelectedIndex];
                detailLabel.Text = option.description ?? "";
            }
            else { detailLabel.Text = "Sin seleccion."; }
        }

        private void AcceptSelection()
        {
            if (listBox.SelectedIndex < 0 || listBox.SelectedIndex >= visibleOptions.Count) { return; }
            SelectedValue = visibleOptions[listBox.SelectedIndex].value;
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    internal sealed class PromptForm : EcDialogForm
    {
        private readonly TextBox valueBox;

        internal PromptForm(string message)
        {
            Text = "EC CLI - Ingresar valor";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(620, 170);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            BackColor = EcTheme.Background;
            ForeColor = EcTheme.Text;

            Label prompt = new Label();
            prompt.Text = message ?? "Ingresa un valor:";
            prompt.AutoEllipsis = true;
            prompt.SetBounds(14, 14, 580, 34);

            valueBox = new TextBox();
            valueBox.SetBounds(14, 54, 580, 26);
            valueBox.BackColor = EcTheme.Terminal;
            valueBox.ForeColor = EcTheme.Text;
            valueBox.BorderStyle = BorderStyle.FixedSingle;
            valueBox.Font = new Font("Consolas", 10F);

            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.SetBounds(14, 92, 580, 42);
            buttons.FlowDirection = FlowDirection.RightToLeft;
            buttons.BackColor = EcTheme.Background;
            Button cancel = EcControls.SecondaryButton("Cancelar");
            cancel.DialogResult = DialogResult.Cancel;
            Button ok = EcControls.PrimaryButton("Aceptar");
            ok.Click += delegate { DialogResult = DialogResult.OK; Close(); };
            buttons.Controls.Add(ok);
            buttons.Controls.Add(cancel);

            Controls.Add(prompt);
            Controls.Add(valueBox);
            Controls.Add(buttons);
            AcceptButton = ok;
            CancelButton = cancel;
        }

        internal string Value { get { return valueBox.Text; } }
    }

    /// <summary>
    /// Dialogo de configuracion: sonido, descarga de modelos y ajustes generales.
    /// </summary>
    internal sealed class SettingsDialogForm : EcDialogForm
    {
        private readonly CheckBox soundCheckBox;
        private readonly Label soundStatusLabel;
        private readonly ListBox modelListBox;
        private readonly Label modelDetailLabel;
        private readonly Button downloadButton;
        private readonly Label downloadStatusLabel;
        private readonly List<ModelInfo> availableModels = new List<ModelInfo>();
        private readonly MainForm parentForm;

        internal SettingsDialogForm(MainForm parent)
        {
            parentForm = parent;
            Text = "EC CLI - Configuracion";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(720, 540);
            MinimumSize = new Size(640, 480);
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
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 120F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 56F));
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
            title.Text = "Configuracion";
            title.Font = new Font("Segoe UI Semibold", 13F);
            title.ForeColor = EcTheme.Text;
            title.BackColor = EcTheme.SurfaceRaised;
            headerHost.Controls.Add(title);

            Label subtitle = new Label();
            subtitle.AutoSize = true;
            subtitle.Location = new Point(19, 36);
            subtitle.Text = "SONIDO, MODELOS Y AJUSTES GENERALES";
            subtitle.Font = new Font("Segoe UI Semibold", 7.5F);
            subtitle.ForeColor = EcTheme.Cyan;
            subtitle.BackColor = EcTheme.SurfaceRaised;
            headerHost.Controls.Add(subtitle);

            // Seccion de sonido
            Panel soundHost = new Panel();
            soundHost.Dock = DockStyle.Fill;
            soundHost.BackColor = EcTheme.Surface;
            soundHost.Padding = new Padding(18, 12, 18, 12);
            root.Controls.Add(soundHost, 0, 1);

            Label soundTitle = new Label();
            soundTitle.AutoSize = true;
            soundTitle.Location = new Point(0, 0);
            soundTitle.Text = "Avisos de sonido";
            soundTitle.Font = new Font("Segoe UI Semibold", 10F);
            soundTitle.ForeColor = EcTheme.Text;
            soundTitle.BackColor = EcTheme.Surface;
            soundHost.Controls.Add(soundTitle);

            soundCheckBox = new CheckBox();
            soundCheckBox.Bounds = new Rectangle(0, 30, 220, 28);
            soundCheckBox.Text = "Activar avisos sonoros";
            soundCheckBox.Font = new Font("Segoe UI", 9.5F);
            soundCheckBox.ForeColor = EcTheme.Text;
            soundCheckBox.BackColor = EcTheme.Surface;
            soundCheckBox.Checked = EcNotificationSound.Enabled;
            soundCheckBox.CheckedChanged += delegate { OnSoundToggled(); };
            soundHost.Controls.Add(soundCheckBox);

            soundStatusLabel = new Label();
            soundStatusLabel.AutoSize = true;
            soundStatusLabel.Location = new Point(0, 62);
            soundStatusLabel.Text = EcNotificationSound.Enabled
                ? "Sonido activado: se reproduce al terminar una respuesta, al requerir permiso y ante errores."
                : "Sonido silenciado: no se reproducen avisos.";
            soundStatusLabel.Font = new Font("Segoe UI", 8.5F);
            soundStatusLabel.ForeColor = EcNotificationSound.Enabled ? EcTheme.Success : EcTheme.MutedDim;
            soundStatusLabel.BackColor = EcTheme.Surface;
            soundStatusLabel.MaximumSize = new Size(650, 0);
            soundHost.Controls.Add(soundStatusLabel);

            Label soundHint = new Label();
            soundHint.AutoSize = true;
            soundHint.Location = new Point(0, 86);
            soundHint.Text = "Tambien puedes alternar con Ctrl+M desde cualquier parte de la aplicacion.";
            soundHint.Font = new Font("Segoe UI", 8F);
            soundHint.ForeColor = EcTheme.MutedDim;
            soundHint.BackColor = EcTheme.Surface;
            soundHost.Controls.Add(soundHint);

            // Seccion de modelos
            Panel modelHost = new Panel();
            modelHost.Dock = DockStyle.Fill;
            modelHost.BackColor = EcTheme.Surface;
            modelHost.Padding = new Padding(18, 12, 18, 12);
            root.Controls.Add(modelHost, 0, 2);

            TableLayoutPanel modelLayout = new TableLayoutPanel();
            modelLayout.Dock = DockStyle.Fill;
            modelLayout.ColumnCount = 2;
            modelLayout.RowCount = 2;
            modelLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45F));
            modelLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55F));
            modelLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28F));
            modelLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            modelLayout.BackColor = EcTheme.Surface;
            modelHost.Controls.Add(modelLayout);

            Label modelTitle = new Label();
            modelTitle.AutoSize = true;
            modelTitle.Dock = DockStyle.Fill;
            modelTitle.Text = "Modelos compatibles para descargar";
            modelTitle.Font = new Font("Segoe UI Semibold", 10F);
            modelTitle.ForeColor = EcTheme.Text;
            modelTitle.BackColor = EcTheme.Surface;
            modelLayout.Controls.Add(modelTitle, 0, 0);

            Panel modelActions = new Panel();
            modelActions.Dock = DockStyle.Fill;
            modelActions.BackColor = EcTheme.Surface;
            modelLayout.Controls.Add(modelActions, 1, 0);

            Button refreshButton = EcControls.SecondaryButton("Actualizar lista");
            refreshButton.Bounds = new Rectangle(0, 0, 130, 28);
            refreshButton.Click += delegate { LoadAvailableModels(); };
            modelActions.Controls.Add(refreshButton);

            modelListBox = new ListBox();
            modelListBox.Dock = DockStyle.Fill;
            modelListBox.BackColor = EcTheme.Terminal;
            modelListBox.ForeColor = EcTheme.Text;
            modelListBox.BorderStyle = BorderStyle.FixedSingle;
            modelListBox.Font = new Font("Consolas", 9F);
            modelListBox.IntegralHeight = false;
            modelListBox.DrawMode = DrawMode.OwnerDrawFixed;
            modelListBox.ItemHeight = 28;
            modelListBox.SelectedIndexChanged += delegate { UpdateModelDetail(); };
            modelListBox.HandleCreated += delegate { EcTheme.ApplyNativeDarkMode(modelListBox); };
            modelLayout.Controls.Add(modelListBox, 0, 1);
            modelLayout.SetColumnSpan(modelListBox, 1);

            modelDetailLabel = new Label();
            modelDetailLabel.Dock = DockStyle.Fill;
            modelDetailLabel.Padding = new Padding(12, 12, 12, 8);
            modelDetailLabel.ForeColor = EcTheme.Muted;
            modelDetailLabel.Font = new Font("Segoe UI", 9F);
            modelDetailLabel.BackColor = EcTheme.SurfaceRaised;
            modelDetailLabel.AutoEllipsis = true;
            modelLayout.Controls.Add(modelDetailLabel, 1, 1);

            downloadButton = EcControls.PrimaryButton("DESCARGAR MODELO SELECCIONADO");
            downloadButton.Dock = DockStyle.Bottom;
            downloadButton.Height = 38;
            downloadButton.Enabled = false;
            downloadButton.Click += delegate { DownloadSelectedModel(); };
            modelDetailLabel.Controls.Add(downloadButton);

            downloadStatusLabel = new Label();
            downloadStatusLabel.AutoSize = true;
            downloadStatusLabel.Location = new Point(12, 12);
            downloadStatusLabel.Text = "Selecciona un modelo y pulsa DESCARGAR. La descarga se realiza en segundo plano.";
            downloadStatusLabel.Font = new Font("Segoe UI", 8.5F);
            downloadStatusLabel.ForeColor = EcTheme.Muted;
            downloadStatusLabel.BackColor = EcTheme.Surface;
            downloadStatusLabel.MaximumSize = new Size(380, 0);
            modelDetailLabel.Controls.Add(downloadStatusLabel);

            // Pie con boton cerrar
            Panel footerHost = new Panel();
            footerHost.Dock = DockStyle.Fill;
            footerHost.BackColor = EcTheme.Surface;
            root.Controls.Add(footerHost, 0, 3);

            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.FlowDirection = FlowDirection.RightToLeft;
            buttons.Dock = DockStyle.Right;
            buttons.Padding = new Padding(0, 12, 18, 12);
            buttons.BackColor = EcTheme.Surface;
            buttons.WrapContents = false;

            Button closeButton = EcControls.SecondaryButton("CERRAR");
            closeButton.DialogResult = DialogResult.Cancel;
            buttons.Controls.Add(closeButton);
            footerHost.Controls.Add(buttons);

            LoadAvailableModels();
            Shown += delegate { soundCheckBox.Focus(); };
            CancelButton = closeButton;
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

        private void OnSoundToggled()
        {
            bool enabled = soundCheckBox.Checked;
            EcNotificationSound.SetEnabled(enabled);
            soundStatusLabel.Text = enabled
                ? "Sonido activado: se reproduce al terminar una respuesta, al requerir permiso y ante errores."
                : "Sonido silenciado: no se reproducen avisos.";
            soundStatusLabel.ForeColor = enabled ? EcTheme.Success : EcTheme.MutedDim;
            if (enabled) { EcNotificationSound.PlayCompleted(); }
        }

private void LoadAvailableModels()
        {
            modelListBox.Items.Clear();
            availableModels.Clear();
            modelDetailLabel.Text = "Cargando catalogo de modelos descargables...";
            downloadButton.Enabled = false;

            try
            {
                // VRAM real detectada en la maquina.
                int vramMB = GetAvailableVRAM();
                string vramInfo = vramMB > 0 ? string.Format(" ({0} MB de VRAM detectados)", vramMB) : " (VRAM no detectada: se asume CPU)";

                // Catalogo curado: repositorios y archivos REALES verificados.
                // A diferencia de models.json (que solo lista modelos ya instalados),
                // cada entrada aqui tiene un repo y un file descargables.
                string catalogPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config", "model-catalog.json");
                if (!File.Exists(catalogPath))
                {
                    modelDetailLabel.Text = "No se encontro config/model-catalog.json.";
                    return;
                }

                var serializer = new System.Web.Script.Serialization.JavaScriptSerializer();
                var catalog = serializer.DeserializeObject(File.ReadAllText(catalogPath)) as Dictionary<string, object>;
                if (catalog == null || !catalog.ContainsKey("models"))
                {
                    modelDetailLabel.Text = "El catalogo no tiene el formato esperado.";
                    return;
                }

                // El estimado usa el tamano real del archivo mas el margen del
                // contexto KV y los buffers de llama.cpp (aprox. 15 por ciento).
                foreach (Dictionary<string, object> entry in (object[])catalog["models"])
                {
                    string id = entry.ContainsKey("id") ? entry["id"].ToString() : "";
                    string name = entry.ContainsKey("name") ? entry["name"].ToString() : "";
                    string repo = entry.ContainsKey("repo") ? entry["repo"].ToString() : "";
                    string file = entry.ContainsKey("file") ? entry["file"].ToString() : "";
                    string parameters = entry.ContainsKey("parameters") ? entry["parameters"].ToString() : "";
                    string quantization = entry.ContainsKey("quantization") ? entry["quantization"].ToString() : "";
                    string license = entry.ContainsKey("license") ? entry["license"].ToString() : "";
                    string context = entry.ContainsKey("context") ? entry["context"].ToString() : "";
                    int sizeMB = entry.ContainsKey("sizeMB") ? Convert.ToInt32(entry["sizeMB"]) : 0;

                    // Sin repo o sin archivo la entrada no es descargable: se descarta.
                    if (string.IsNullOrEmpty(repo) || string.IsNullOrEmpty(file)) { continue; }

                    int estimatedVRAM = EstimateVRAM(sizeMB);
                    bool compatible = vramMB == 0 || estimatedVRAM <= vramMB;
                    string status = compatible ? "[OK] Compatible" : "[!] Requiere mas VRAM";

                    bool installed = File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "models", file));
                    if (installed) { status = "[YA] Instalado"; }

                    var info = new ModelInfo
                    {
                        Id = id,
                        Name = name,
                        Repo = repo,
                        File = file,
                        Context = context,
                        Parameters = parameters,
                        Quantization = quantization,
                        License = license,
                        SizeMB = sizeMB,
                        EstimatedVRAM = estimatedVRAM,
                        Compatible = compatible,
                        Installed = installed,
                        Status = status
                    };
                    availableModels.Add(info);
                    modelListBox.Items.Add(info);
                }

                modelDetailLabel.Text = string.Format("{0} modelos en el catalogo{1}.{2}", availableModels.Count, vramInfo,
                    Environment.NewLine + "Selecciona uno para ver el detalle y descargarlo.");
            }
            catch (Exception ex)
            {
                modelDetailLabel.Text = "Error cargando el catalogo: " + ex.Message;
                Program.LogGuiException("SettingsCatalog", ex);
            }
        }

        private int GetAvailableVRAM()
        {
            try
            {
                var searcher = new System.Management.ManagementObjectSearcher("SELECT AdapterRAM FROM Win32_VideoController");
                long totalBytes = 0;
                foreach (var obj in searcher.Get())
                {
                    if (obj["AdapterRAM"] != null)
                    {
                        long v = Convert.ToInt64(obj["AdapterRAM"]);
                        if (v > 0 && v < 1024L * 1024 * 1024 * 32) { totalBytes += v; }
                    }
                }
                return (int)(totalBytes / (1024 * 1024));
            }
            catch
            {
                return 0;
            }
        }

        /// <summary>
        /// VRAM estimada para un modelo: tamano real del archivo mas el margen del
        /// contexto KV y los buffers de computo de llama.cpp.
        /// </summary>
        private int EstimateVRAM(int sizeMB)
        {
            if (sizeMB <= 0) { return 0; }
            return (int)((long)sizeMB * 115 / 100);
        }private void UpdateModelDetail()
        {
            if (modelListBox.SelectedIndex < 0 || modelListBox.SelectedIndex >= availableModels.Count)
            {
                modelDetailLabel.Text = "Selecciona un modelo para ver sus detalles.";
                downloadButton.Enabled = false;
                downloadStatusLabel.Text = "";
                return;
            }

            var model = availableModels[modelListBox.SelectedIndex];
            var builder = new StringBuilder();
            builder.AppendLine("Nombre: " + model.Name);
            builder.AppendLine("Repositorio: " + model.Repo);
            builder.AppendLine("Archivo: " + model.File);
            builder.AppendLine("Parametros: " + model.Parameters + "   Cuantizacion: " + model.Quantization);
            builder.AppendLine("Contexto: " + model.Context + " tokens");
            builder.AppendLine("Licencia: " + model.License);
            builder.AppendLine("Tamano: " + model.SizeMB + " MB");
            builder.AppendLine("VRAM estimada: " + model.EstimatedVRAM + " MB");
            builder.AppendLine("Estado: " + model.Status);

            modelDetailLabel.Text = builder.ToString();
            downloadButton.Enabled = !model.Installed;
            downloadStatusLabel.Text = model.Installed
                ? "Este modelo ya esta descargado. Aparece en /models."
                : (model.Compatible
                    ? "Compatible con tu hardware. Pulsa DESCARGAR para iniciar."
                    : "Puede no caber en la VRAM disponible. Aun puedes intentarlo.");
        }

        /// <summary>
        /// Descarga el modelo elegido con scripts/Descargar-Modelo.ps1, que verifica
        /// tamano y SHA-256 contra Hugging Face. El repo y el archivo vienen del
        /// catalogo verificado: nunca se inventan rutas.
        /// </summary>
        private async void DownloadSelectedModel()
        {
            if (modelListBox.SelectedIndex < 0 || modelListBox.SelectedIndex >= availableModels.Count) { return; }

            var model = availableModels[modelListBox.SelectedIndex];
            if (string.IsNullOrEmpty(model.Repo) || string.IsNullOrEmpty(model.File)) { return; }

            downloadButton.Enabled = false;
            downloadButton.Text = "DESCARGANDO...";
            downloadStatusLabel.Text = "Iniciando descarga de " + model.Name + "...";
            downloadStatusLabel.ForeColor = EcTheme.Cyan;

            try
            {
                string scriptPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "scripts", "Descargar-Modelo.ps1");
                if (!File.Exists(scriptPath))
                {
                    downloadStatusLabel.Text = "Error: no se encontro scripts/Descargar-Modelo.ps1.";
                    downloadStatusLabel.ForeColor = EcTheme.Danger;
                    return;
                }

                string args = string.Format("-Repo \"{0}\" -File \"{1}\"", model.Repo, model.File);
                string psArgs = string.Format("-NoProfile -ExecutionPolicy Bypass -File \"{0}\" {1}", scriptPath, args);

                using (var process = new Process())
                {
                    process.StartInfo.FileName = "powershell.exe";
                    process.StartInfo.Arguments = psArgs;
                    process.StartInfo.WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory;
                    process.StartInfo.UseShellExecute = false;
                    process.StartInfo.RedirectStandardOutput = true;
                    process.StartInfo.RedirectStandardError = true;
                    process.StartInfo.StandardOutputEncoding = new UTF8Encoding(false);
                    process.StartInfo.StandardErrorEncoding = new UTF8Encoding(false);
                    process.StartInfo.CreateNoWindow = true;

                    process.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
                    {
                        if (!string.IsNullOrEmpty(e.Data))
                        {
                            BeginInvoke(new Action(delegate { downloadStatusLabel.Text = e.Data; }));
                        }
                    };
                    process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
                    {
                        if (!string.IsNullOrEmpty(e.Data))
                        {
                            BeginInvoke(new Action(delegate
                            {
                                downloadStatusLabel.ForeColor = EcTheme.Warning;
                                downloadStatusLabel.Text = e.Data;
                            }));
                        }
                    };

                    process.Start();
                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();
                    await Task.Run(delegate { process.WaitForExit(); });

                    if (process.ExitCode == 0)
                    {
                        downloadStatusLabel.Text = "Descarga completada: " + model.Name;
                        downloadStatusLabel.ForeColor = EcTheme.Success;
                        model.Installed = true;
                        model.Status = "[YA] Instalado";
                        modelListBox.Invalidate();
                        // El catalogo lee la carpeta models: al terminar ya aparece.
                        parentForm.QueueCommand("/models list");
                    }
                    else
                    {
                        downloadStatusLabel.Text = "La descarga fallo (codigo " + process.ExitCode + ").";
                        downloadStatusLabel.ForeColor = EcTheme.Danger;
                    }
                }
            }
            catch (Exception ex)
            {
                downloadStatusLabel.Text = "Error: " + ex.Message;
                downloadStatusLabel.ForeColor = EcTheme.Danger;
                Program.LogGuiException("SettingsDownload", ex);
            }
            finally
            {
                downloadButton.Enabled = !model.Installed;
                downloadButton.Text = "DESCARGAR MODELO SELECCIONADO";
            }
        }        private class ModelInfo
        {
            internal string Id;
            internal string Name;
            internal string Repo;
            internal string File;
            internal string Context;
            internal string Parameters;
            internal string Quantization;
            internal string License;
            internal int SizeMB;
            internal int EstimatedVRAM;
            internal bool Compatible;
            internal bool Installed;
            internal string Status;

            public override string ToString()
            {
                return string.Format("{0}  {1}  {2} {3}", Name, Status, Quantization, Parameters);
            }
        }
    }
}
