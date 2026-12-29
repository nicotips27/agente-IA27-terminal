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
[assembly: System.Reflection.AssemblyInformationalVersion("0.3.0.0")]
[assembly: System.Reflection.AssemblyVersion("0.3.0.0")]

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
        public string kind;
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
        public int maxTabs;
        public string activeTabId;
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

    internal sealed class EcOpenWorkspace
    {
        public string path;
        public string lastUsed;
    }

    internal sealed class EcUiStateFile
    {
        public int version;
        public EcOpenWorkspace[] openWorkspaces;
        public string activeWorkspace;
        public EcTabInfo[] tabs;
        public string activeTabId;
    }

    internal sealed class EcTabInfo
    {
        public string id;
        public string title;
        public string workspace;
        public string lastUsed;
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
        private FlowLayoutPanel projectsHost;
        private readonly List<EcSidebarButton> workspaceButtons = new List<EcSidebarButton>();
        private FlowLayoutPanel tabStrip;
        private Button newTabButton;
        private readonly List<EcTabButton> tabButtons = new List<EcTabButton>();
        private int maxTabs = 1;
        private string activeTabId = "";
        private TableLayoutPanel contentLayout;
        private TableLayoutPanel sidebarLayout;
        private TableLayoutPanel mainLayout;
        private Panel modelRow;
        private Label modelHint;
        private Label brandTitle;
        private Label brandSubtitle;
        private EcBrandMark brandMark;
        private Button sidebarToggle;
        private bool sidebarCollapsed;
        private readonly List<Control> navButtons = new List<Control>();
        private readonly List<Label> navSections = new List<Label>();
        private readonly List<Control> quickActionButtons = new List<Control>();
        private readonly ToolTip uiToolTip = new ToolTip();
        private bool completionNotificationPending;
        private ToolStrip statusBar;
        private ToolStripStatusLabel agentLabel;
        private ToolStripStatusLabel modelLabel;
        private ToolStripStatusLabel workspaceLabel;
        private ToolStripStatusLabel networkLabel;
        private ToolStripStatusLabel privateBadge;
        private string activeNetwork = "-";
        private string activeWeb = "-";
        private RichTextBox consoleBox;
        private Label consolePlaceholder;
        private bool consoleEmpty = true;
        private EcChipLabel providerChip;
        private Label projectsEmpty;
        private TextBox inputBox;
        private Button modelChip;
        private Label inputCounter;
        private Label inputPlaceholder;
        private string providerKind = "local";
        private Button sendButton;
        private EcChipLabel thinkingLabel;
        private readonly System.Windows.Forms.Timer thinkingTimer = new System.Windows.Forms.Timer();
        private readonly System.Windows.Forms.Timer sidebarAnimationTimer = new System.Windows.Forms.Timer();
        private int sidebarAnimationStartWidth;
        private int sidebarAnimationTargetWidth;
        private int sidebarAnimationStartedAt;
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

        internal string ActiveModelForSettings
        {
            get { return activeModel; }
        }

        internal string ProviderKindForSettings
        {
            get { return providerKind; }
        }

        internal MainForm(string[] args)
        {
            launchArgs = args ?? new string[0];
            pipeName = "ec-cli-" + Guid.NewGuid().ToString("N");
            pipeNonce = Guid.NewGuid().ToString("N");
            consoleFlushTimer.Interval = 120;
            consoleFlushTimer.Tick += delegate { FlushConsoleSegments(); };
            thinkingTimer.Interval = 140;
            thinkingTimer.Tick += delegate { AdvanceThinkingIndicator(); };
            sidebarAnimationTimer.Interval = 15;
            sidebarAnimationTimer.Tick += delegate { AnimateSidebarWidth(); };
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
            int minimumWidth = Math.Min(960, workArea.Width);
            int minimumHeight = Math.Min(620, workArea.Height);
            int targetWidth = Math.Min(1440, Math.Max(minimumWidth, workArea.Width - 48));
            int targetHeight = Math.Min(860, Math.Max(minimumHeight, workArea.Height - 48));
            ClientSize = new Size(targetWidth, targetHeight);
            Location = new Point(workArea.Left + Math.Max(0, (workArea.Width - Width) / 2),
                workArea.Top + Math.Max(0, (workArea.Height - Height) / 2));
            MinimumSize = new Size(minimumWidth, minimumHeight);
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
            titleLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112F));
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

            contentLayout = new TableLayoutPanel();
            contentLayout.Dock = DockStyle.Fill;
            contentLayout.Margin = new Padding(0);
            contentLayout.Padding = new Padding(0);
            contentLayout.ColumnCount = 2;
            contentLayout.RowCount = 1;
            contentLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 218F));
            contentLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            contentLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            contentLayout.BackColor = EcTheme.Background;
            root.Controls.Add(contentLayout, 0, 1);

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
            contentLayout.Controls.Add(sidebarHost, 0, 0);

            sidebarLayout = new TableLayoutPanel();
            sidebarLayout.Dock = DockStyle.Fill;
            sidebarLayout.Margin = new Padding(0);
            sidebarLayout.ColumnCount = 1;
            sidebarLayout.RowCount = 3;
            sidebarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            sidebarLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 82F));
            sidebarLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            sidebarLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 72F));
            sidebarLayout.BackColor = EcTheme.Sidebar;
            sidebarHost.Controls.Add(sidebarLayout);

            Panel brandPanel = new Panel();
            brandPanel.Dock = DockStyle.Fill;
            brandPanel.BackColor = EcTheme.Sidebar;
            sidebarLayout.Controls.Add(brandPanel, 0, 0);

            brandMark = new EcBrandMark(LoadBrandImage());
            brandMark.Location = new Point(16, 20);
            brandPanel.Controls.Add(brandMark);

            brandTitle = new Label();
            brandTitle.AutoSize = true;
            brandTitle.Location = new Point(66, 18);
            brandTitle.Text = "EC CLI";
            brandTitle.Font = new Font("Segoe UI Semibold", 13F);
            brandTitle.ForeColor = EcTheme.Text;
            brandTitle.BackColor = EcTheme.Sidebar;
            brandPanel.Controls.Add(brandTitle);

            brandSubtitle = new Label();
            brandSubtitle.AutoSize = true;
            brandSubtitle.Location = new Point(67, 44);
            brandSubtitle.Text = "Estalingrado Corp";
            brandSubtitle.Font = new Font("Segoe UI", 8F);
            brandSubtitle.ForeColor = EcTheme.Muted;
            brandSubtitle.BackColor = EcTheme.Sidebar;
            brandPanel.Controls.Add(brandSubtitle);

            sidebarToggle = EcControls.SecondaryButton("<<");
            sidebarToggle.SetBounds(176, 16, 30, 30);
            sidebarToggle.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            sidebarToggle.Font = new Font("Segoe UI Semibold", 8F);
            sidebarToggle.AccessibleName = "Contraer barra lateral";
            sidebarToggle.Margin = new Padding(0);
            sidebarToggle.Click += delegate { ToggleSidebar(); };
            uiToolTip.SetToolTip(sidebarToggle, "Contraer la barra lateral (Ctrl+B)");
            brandPanel.Controls.Add(sidebarToggle);
            sidebarToggle.BringToFront();

            navBar = new FlowLayoutPanel();
            navBar.Dock = DockStyle.Fill;
            navBar.FlowDirection = FlowDirection.TopDown;
            navBar.WrapContents = false;
            navBar.AutoScroll = true;
            navBar.Margin = new Padding(0);
            navBar.BackColor = EcTheme.Sidebar;
            navBar.Padding = new Padding(4, 2, 4, 4);
            sidebarLayout.Controls.Add(navBar, 0, 1);

            AddSidebarSection("GENERAL");
            AddToolbarButton("Conversacion", delegate { inputBox.Focus(); }, "Ctrl+1", EcGlyphKind.Chat,
                "Vuelve al campo de mensaje (Ctrl+1)");
            AddToolbarButton("Workspace", delegate { ShowWorkspacePicker(); }, "Ctrl+2", EcGlyphKind.Folder,
                "Abre el selector de rutas de trabajo (Ctrl+2)");
            AddToolbarButton("Modelos", delegate { ShowModelPicker(); }, "Ctrl+3", EcGlyphKind.Cube,
                "Abre el selector de modelos (Ctrl+3 o Ctrl+K)");
            AddToolbarButton("Agente", delegate { ShowAgentPicker(); }, "Ctrl+4", EcGlyphKind.User,
                "Abre el selector de agentes (Ctrl+4)");

            AddSidebarSection("PROYECTOS");
            projectsHost = new FlowLayoutPanel();
            projectsHost.FlowDirection = FlowDirection.TopDown;
            projectsHost.WrapContents = false;
            projectsHost.AutoSize = false;
            projectsHost.Dock = DockStyle.Top;
            projectsHost.Margin = new Padding(10, 0, 4, 2);
            projectsHost.Padding = new Padding(0);
            projectsHost.BackColor = EcTheme.Sidebar;
            navBar.Controls.Add(projectsHost);

            projectsEmpty = new Label();
            projectsEmpty.AutoSize = false;
            projectsEmpty.Size = new Size(170, 32);
            projectsEmpty.Margin = new Padding(6, 4, 0, 0);
            projectsEmpty.Text = "Ninguno abierto" + Environment.NewLine + "Usa /workspace para agregar";
            projectsEmpty.Font = new Font("Segoe UI", 7.5F);
            projectsEmpty.ForeColor = EcTheme.MutedDim;
            projectsEmpty.BackColor = EcTheme.Sidebar;
            projectsEmpty.AccessibleName = "Sin proyectos abiertos";
            projectsHost.Controls.Add(projectsEmpty);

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
            sidebarLayout.Controls.Add(localCard, 0, 2);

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

            mainLayout = new TableLayoutPanel();
            mainLayout.Dock = DockStyle.Fill;
            mainLayout.Margin = new Padding(0);
            mainLayout.Padding = new Padding(0);
            mainLayout.ColumnCount = 1;
            mainLayout.RowCount = 5;
            mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 76F));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
            // El composer necesita varias lineas reales de texto, no una franja de 158 px.
            int composerHeight = Math.Max(230, Math.Min(280, targetHeight / 3));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, composerHeight));
            mainLayout.BackColor = EcTheme.Background;
            contentLayout.Controls.Add(mainLayout, 1, 0);

            Panel mainHeader = new Panel();
            mainHeader.Dock = DockStyle.Fill;
            mainHeader.BackColor = EcTheme.Background;
            mainLayout.Controls.Add(mainHeader, 0, 0);

            tabStrip = new FlowLayoutPanel();
            tabStrip.Dock = DockStyle.Fill;
            tabStrip.FlowDirection = FlowDirection.LeftToRight;
            tabStrip.WrapContents = false;
            tabStrip.AutoScroll = false;
            tabStrip.Margin = new Padding(0);
            tabStrip.Padding = new Padding(24, 4, 24, 3);
            tabStrip.BackColor = EcTheme.Background;
            // La franja se apoya sobre una linea sutil: separa navegacion y contenido.
            tabStrip.Paint += delegate(object sender, PaintEventArgs e)
            {
                using (Pen pen = new Pen(EcTheme.Border))
                {
                    e.Graphics.DrawLine(pen, 0, tabStrip.Height - 1, tabStrip.Width, tabStrip.Height - 1);
                }
            };
            mainLayout.Controls.Add(tabStrip, 0, 1);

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

            providerChip = new EcChipLabel("LOCAL");
            providerChip.Size = new Size(108, 22);
            providerChip.Tone = EcTone.Success;
            providerChip.AccessibleName = "Proveedor activo";
            uiToolTip.SetToolTip(providerChip, "Proveedor activo");

            Label identityLabel = new Label();
            identityLabel.AutoSize = false;
            identityLabel.Size = new Size(84, 20);
            identityLabel.Text = "IR3C5.CORE";
            identityLabel.TextAlign = ContentAlignment.MiddleRight;
            identityLabel.Font = new Font("Segoe UI Semibold", 8.5F);
            identityLabel.ForeColor = EcTheme.Cyan;
            identityLabel.BackColor = EcTheme.Background;

            Panel providerHost = new Panel();
            providerHost.Dock = DockStyle.Right;
            providerHost.Width = 236;
            providerHost.BackColor = EcTheme.Background;
            providerHost.Resize += delegate
            {
                int chipRight = providerHost.ClientSize.Width - 26;
                providerChip.Location = new Point(Math.Max(0, chipRight - providerChip.Width), 28);
                identityLabel.Location = new Point(
                    Math.Max(0, providerChip.Left - identityLabel.Width - 12), 29);
            };
            providerHost.Controls.Add(identityLabel);
            providerHost.Controls.Add(providerChip);
            mainHeader.Controls.Add(providerHost);

            Panel consoleArea = new Panel();
            consoleArea.Dock = DockStyle.Fill;
            consoleArea.BackColor = EcTheme.Background;
            consoleArea.Padding = new Padding(24, 2, 24, 8);
            mainLayout.Controls.Add(consoleArea, 0, 2);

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

            Panel thinkingHost = new Panel();
            thinkingHost.Dock = DockStyle.Right;
            thinkingHost.Width = 116;
            thinkingHost.BackColor = EcTheme.Surface;
            thinkingLabel = new EcChipLabel("EN ESPERA");
            thinkingLabel.Size = new Size(96, 20);
            thinkingLabel.Tone = EcTone.Neutral;
            thinkingLabel.AccessibleName = "Estado del worker";
            thinkingHost.Resize += delegate
            {
                thinkingLabel.Location = new Point(
                    Math.Max(0, thinkingHost.ClientSize.Width - thinkingLabel.Width - 12), 11);
            };
            thinkingHost.Controls.Add(thinkingLabel);
            consoleHeader.Controls.Add(thinkingHost);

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
            consoleBox.SizeChanged += delegate { EcTheme.ApplyDarkScrollbars(consoleBox); };
            consoleBox.VScroll += OnConsoleVScroll;
            consoleBox.ContextMenuStrip = CreateConsoleContextMenu();
            terminalHost.Controls.Add(consoleBox);

            // Estado inicial: la terminal explica que esta lista en vez de mostrar un hueco negro.
            consolePlaceholder = new Label();
            consolePlaceholder.AutoSize = false;
            consolePlaceholder.Dock = DockStyle.Fill;
            consolePlaceholder.Text = "La terminal esta lista." + Environment.NewLine +
                "Escribe una instruccion, usa /help o elige una sugerencia del composer.";
            consolePlaceholder.TextAlign = ContentAlignment.MiddleCenter;
            consolePlaceholder.Font = new Font("Segoe UI", 9.5F);
            consolePlaceholder.ForeColor = EcTheme.MutedDim;
            consolePlaceholder.BackColor = EcTheme.Terminal;
            consolePlaceholder.AccessibleName = "Estado inicial de la terminal";
            terminalHost.Controls.Add(consolePlaceholder);
            consolePlaceholder.BringToFront();

            statusBar = new ToolStrip();
            statusBar.Dock = DockStyle.Fill;
            statusBar.GripStyle = ToolStripGripStyle.Hidden;
            statusBar.BackColor = EcTheme.Surface;
            statusBar.ForeColor = EcTheme.Muted;
            statusBar.Padding = new Padding(16, 1, 16, 1);
            statusBar.Renderer = new EcToolStripRenderer(false);
            mainLayout.Controls.Add(statusBar, 0, 3);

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
            statusBar.Items.Add(new ToolStripSeparator());
            privateBadge = new ToolStripStatusLabel("PRIVADO");
            privateBadge.ForeColor = EcTheme.Success;
            privateBadge.Font = new Font("Segoe UI Semibold", 8F);
            statusBar.Items.Add(privateBadge);

            Panel composerArea = new Panel();
            composerArea.Dock = DockStyle.Fill;
            composerArea.BackColor = EcTheme.Background;
            composerArea.Padding = new Padding(24, 10, 24, 18);
            mainLayout.Controls.Add(composerArea, 0, 4);

            EcCardPanel composerCard = new EcCardPanel();
            composerCard.Dock = DockStyle.Fill;
            composerCard.BackColor = EcTheme.Surface;
            composerArea.Controls.Add(composerCard);

            TableLayoutPanel composerLayout = new TableLayoutPanel();
            composerLayout.Dock = DockStyle.Fill;
            composerLayout.ColumnCount = 2;
            composerLayout.RowCount = 4;
            composerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            composerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 118F));
            composerLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32F));
            composerLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            composerLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24F));
            composerLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
            composerLayout.Padding = new Padding(12, 8, 10, 6);
            composerLayout.BackColor = EcTheme.Surface;
            composerCard.Controls.Add(composerLayout);

            // Fila de cambio rapido de modelo: local o API sin salir del composer.
            modelRow = new Panel();
            modelRow.Dock = DockStyle.Fill;
            modelRow.BackColor = EcTheme.Surface;
            composerLayout.Controls.Add(modelRow, 0, 0);

            modelChip = EcControls.SecondaryButton("MODELO: ...");
            modelChip.AutoSize = false;
            modelChip.Bounds = new Rectangle(0, 3, 310, 28);
            modelChip.Font = new Font("Segoe UI Semibold", 8F);
            modelChip.TextAlign = ContentAlignment.MiddleLeft;
            modelChip.Padding = new Padding(10, 0, 10, 0);
            modelChip.Cursor = Cursors.Hand;
            modelChip.Click += delegate { ShowModelPicker(); };
            modelRow.Controls.Add(modelChip);

            modelHint = new Label();
            modelHint.AutoSize = true;
            modelHint.Location = new Point(326, 9);
            modelHint.Text = "Modo local o API  |  Ctrl+K";
            modelHint.Font = new Font("Segoe UI", 8F);
            modelHint.ForeColor = EcTheme.MutedDim;
            modelHint.BackColor = EcTheme.Surface;
            modelRow.Controls.Add(modelHint);

            EcCardPanel inputHost = new EcCardPanel();
            inputHost.Dock = DockStyle.Fill;
            inputHost.BackColor = EcTheme.SurfaceRaised;
            inputHost.CornerRadius = 10;
            inputHost.BorderColor = EcTheme.Border;
            inputHost.Padding = new Padding(14, 10, 14, 8);
            composerLayout.Controls.Add(inputHost, 0, 1);

            inputBox = new TextBox();
            inputBox.Dock = DockStyle.Fill;
            inputBox.Font = new Font("Segoe UI", 11F);
            inputBox.BackColor = EcTheme.SurfaceRaised;
            inputBox.ForeColor = EcTheme.Text;
            inputBox.BorderStyle = BorderStyle.None;
            inputBox.Margin = new Padding(0, 0, 0, 0);
            inputBox.AccessibleName = "Entrada de comandos de EC CLI";
            inputBox.Multiline = true;
            inputBox.AcceptsReturn = true;
            inputBox.ShortcutsEnabled = true;
            inputBox.WordWrap = true;
            inputBox.MaxLength = 16384;
            inputBox.ScrollBars = ScrollBars.Vertical;
            inputBox.HandleCreated += delegate { EcTheme.ApplyNativeDarkMode(inputBox); };
            inputBox.SizeChanged += delegate { EcTheme.ApplyDarkScrollbars(inputBox); };
            inputBox.KeyDown += OnInputKeyDown;
            inputBox.TextChanged += UpdateInputCounter;
            inputBox.Enter += delegate { composerCard.BorderColor = EcTheme.Cyan; };
            inputBox.Leave += delegate { composerCard.BorderColor = EcTheme.Border; };
            inputHost.Controls.Add(inputBox);

            inputPlaceholder = new Label();
            inputPlaceholder.AutoSize = false;
            inputPlaceholder.Location = new Point(16, 12);
            inputPlaceholder.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right;
            inputPlaceholder.Size = new Size(Math.Max(120, inputHost.ClientSize.Width - 30), 22);
            inputPlaceholder.Text = "Escribe a EC...";
            inputPlaceholder.Font = new Font("Segoe UI", 11F);
            inputPlaceholder.ForeColor = EcTheme.MutedDim;
            inputPlaceholder.BackColor = EcTheme.SurfaceRaised;
            inputPlaceholder.Cursor = Cursors.IBeam;
            inputPlaceholder.Click += delegate { inputBox.Focus(); };
            inputHost.Controls.Add(inputPlaceholder);
            inputPlaceholder.BringToFront();
            inputBox.Resize += delegate
            {
                inputPlaceholder.Width = Math.Max(120, inputHost.ClientSize.Width - 30);
                if (inputBox.TextLength == 0) { inputPlaceholder.Visible = true; }
            };

            sendButton = EcControls.PrimaryButton("ENVIAR");
            sendButton.Dock = DockStyle.Bottom;
            sendButton.Height = 52;
            sendButton.Margin = new Padding(0, 0, 0, 0);
            sendButton.Font = new Font("Segoe UI Semibold", 9F);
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

            inputCounter = new Label();
            inputCounter.Dock = DockStyle.Fill;
            inputCounter.TextAlign = ContentAlignment.MiddleRight;
            inputCounter.Text = "0 caracteres";
            inputCounter.Font = new Font("Segoe UI", 8F);
            inputCounter.ForeColor = EcTheme.MutedDim;
            inputCounter.BackColor = EcTheme.Surface;
            composerLayout.Controls.Add(inputCounter, 1, 2);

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
            UpdateInputCounter(inputBox, EventArgs.Empty);
            ApplyResponsiveLayout();
            RefreshProjectList();
            RefreshTabs();
            Resize += delegate { ApplyResponsiveLayout(); };
        }

        private void ApplyResponsiveLayout()
        {
            if (mainLayout == null || contentLayout == null) { return; }

            int composerHeight = Math.Max(230, Math.Min(280, ClientSize.Height / 3));
            if (mainLayout.RowStyles.Count > 4)
            {
                mainLayout.RowStyles[4].Height = composerHeight;
            }

            if (sidebarLayout != null && sidebarLayout.RowStyles.Count > 2)
            {
                // En ventanas bajas el espacio se reserva para la navegacion y el chat.
                sidebarLayout.RowStyles[2].Height = sidebarCollapsed || ClientSize.Height < 700 ? 0F : 72F;
            }

            if (modelRow != null && modelChip != null && modelHint != null)
            {
                bool showHint = modelRow.ClientSize.Width >= 500;
                modelHint.Visible = showHint;
                if (showHint)
                {
                    modelHint.Left = Math.Max(0, modelRow.ClientSize.Width - modelHint.Width);
                    modelHint.Top = 9;
                }
                int reserved = showHint ? modelHint.Width + 16 : 0;
                modelChip.Width = Math.Max(150, modelRow.ClientSize.Width - reserved - 4);
            }

            UpdateStatusBarLayout();
        }

        private void UpdateStatusBarLayout()
        {
            if (modelLabel == null || workspaceLabel == null || networkLabel == null) { return; }
            int sidebarWidth = sidebarCollapsed ? 64 : 218;
            int availableWidth = Math.Max(0, ClientSize.Width - sidebarWidth);
            bool compact = availableWidth < 940;
            bool narrow = availableWidth < 700;

            modelLabel.Text = "MODELO  " + ShortenModel(activeModel, narrow ? 16 : (compact ? 24 : 32));
            modelLabel.ToolTipText = String.IsNullOrEmpty(activeModel)
                ? "Modelo activo"
                : "Modelo activo: " + activeModel;
            workspaceLabel.Text = "WORKSPACE  " + Shorten(LeafName(activeWorkspace), narrow ? 10 : 20);
            workspaceLabel.ToolTipText = activeWorkspace;
            workspaceLabel.Visible = availableWidth >= 590;
            networkLabel.Text = compact || String.Equals(activeNetwork, "UNKNOWN", StringComparison.OrdinalIgnoreCase)
                ? "RED  " + Shorten(activeWeb, 3)
                : "RED  " + Shorten(activeWeb, 3) + "  |  NET " + Shorten(activeNetwork, 8);
            networkLabel.ToolTipText = "Red web: " + activeWeb + " | Internet: " + activeNetwork;
            if (privateBadge != null) { privateBadge.Visible = availableWidth >= 790; }
        }

        private void ToggleSidebar()
        {
            if (contentLayout == null || sidebarLayout == null) { return; }
            sidebarCollapsed = !sidebarCollapsed;
            sidebarAnimationStartWidth = (int)contentLayout.ColumnStyles[0].Width;
            sidebarAnimationTargetWidth = sidebarCollapsed ? 64 : 218;
            sidebarAnimationStartedAt = Environment.TickCount;
            if (SystemInformation.UIEffectsEnabled)
            {
                sidebarAnimationTimer.Start();
            }
            else
            {
                contentLayout.ColumnStyles[0].Width = sidebarAnimationTargetWidth;
            }
            sidebarToggle.Text = sidebarCollapsed ? ">>" : "<<";
            sidebarToggle.AccessibleName = sidebarCollapsed ? "Expandir barra lateral" : "Contraer barra lateral";
            uiToolTip.SetToolTip(sidebarToggle, (sidebarCollapsed ? "Expandir" : "Contraer") + " la barra lateral (Ctrl+B)");

            brandTitle.Visible = !sidebarCollapsed;
            brandSubtitle.Visible = !sidebarCollapsed;
            brandMark.Left = sidebarCollapsed ? 12 : 16;
            navBar.Padding = sidebarCollapsed ? new Padding(10, 2, 10, 4) : new Padding(4, 2, 4, 4);
            foreach (Label section in navSections) { section.Visible = !sidebarCollapsed; }
            foreach (Control control in navButtons)
            {
                EcSidebarButton button = control as EcSidebarButton;
                if (button == null) { continue; }
                button.Compact = sidebarCollapsed;
                button.Size = sidebarCollapsed ? new Size(44, 38) : new Size(184, 34);
            }
            RefreshProjectList();
            ApplyResponsiveLayout();
        }

        private void AnimateSidebarWidth()
        {
            if (contentLayout == null || contentLayout.ColumnStyles.Count == 0)
            {
                sidebarAnimationTimer.Stop();
                return;
            }

            const double durationMs = 180.0;
            int elapsed = unchecked(Environment.TickCount - sidebarAnimationStartedAt);
            double progress = Math.Max(0.0, Math.Min(1.0, elapsed / durationMs));
            double eased = 1.0 - Math.Pow(1.0 - progress, 3.0);
            double width = sidebarAnimationStartWidth +
                ((sidebarAnimationTargetWidth - sidebarAnimationStartWidth) * eased);
            contentLayout.ColumnStyles[0].Width = (float)width;
            ApplyResponsiveLayout();

            if (progress >= 1.0)
            {
                contentLayout.ColumnStyles[0].Width = sidebarAnimationTargetWidth;
                sidebarAnimationTimer.Stop();
                ApplyResponsiveLayout();
            }
        }

        private void UpdateInputCounter(object sender, EventArgs e)
        {
            if (inputCounter == null || inputPlaceholder == null) { return; }
            int length = inputBox == null ? 0 : inputBox.Text.Length;
            inputCounter.Text = length + " / " + (inputBox == null ? 0 : inputBox.MaxLength) + " caracteres";
            inputPlaceholder.Visible = length == 0;
            UpdateActionState();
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
            section.Size = new Size(176, 25);
            section.Margin = new Padding(10, 10, 4, 1);
            section.Text = text;
            section.TextAlign = ContentAlignment.BottomLeft;
            section.Font = new Font("Segoe UI Semibold", 7F);
            section.ForeColor = EcTheme.MutedDim;
            section.BackColor = EcTheme.Sidebar;
            navBar.Controls.Add(section);
            navSections.Add(section);
        }

        private List<EcOpenWorkspace> ReadOpenWorkspaces()
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data", "ui-state.json");
            try
            {
                if (!File.Exists(path)) { return new List<EcOpenWorkspace>(); }
                string json = File.ReadAllText(path, new UTF8Encoding(false));
                EcUiStateFile state = serializer.Deserialize<EcUiStateFile>(json);
                if (state == null || state.openWorkspaces == null) { return new List<EcOpenWorkspace>(); }
                return new List<EcOpenWorkspace>(state.openWorkspaces);
            }
            catch
            {
                return new List<EcOpenWorkspace>();
            }
        }

        private void RefreshProjectList()
        {
            if (projectsHost == null) { return; }
            foreach (EcSidebarButton button in workspaceButtons) { projectsHost.Controls.Remove(button); }
            workspaceButtons.Clear();

            int height = 0;
            foreach (EcOpenWorkspace project in ReadOpenWorkspaces())
            {
                if (project == null || String.IsNullOrEmpty(project.path)) { continue; }
                string target = project.path;
                EcSidebarButton button = new EcSidebarButton(LeafName(target));
                button.Glyph = EcGlyphKind.Folder;
                button.Hint = "";
                button.Compact = sidebarCollapsed;
                button.Size = sidebarCollapsed ? new Size(44, 38) : new Size(176, 34);
                button.Selected = String.Equals(target, activeWorkspace, StringComparison.OrdinalIgnoreCase);
                button.Click += delegate { QueueCommand("/workspace switch " + target); };
                uiToolTip.SetToolTip(button, target);
                projectsHost.Controls.Add(button);
                workspaceButtons.Add(button);
                height += button.Height + button.Margin.Vertical + 2;
            }
            if (projectsEmpty != null) { projectsEmpty.Visible = !sidebarCollapsed && workspaceButtons.Count == 0; }
            int emptyHeight = (projectsEmpty != null && projectsEmpty.Visible)
                ? projectsEmpty.Height + projectsEmpty.Margin.Vertical : 0;
            projectsHost.Height = Math.Max(4, height + emptyHeight + 4);
        }

        private void CycleProject()
        {
            List<EcOpenWorkspace> projects = ReadOpenWorkspaces();
            if (projects.Count < 2) { return; }
            int index = 0;
            for (int i = 0; i < projects.Count; i++)
            {
                if (String.Equals(projects[i].path, activeWorkspace, StringComparison.OrdinalIgnoreCase))
                {
                    index = i;
                    break;
                }
            }
            int next = (index + 1) % projects.Count;
            QueueCommand("/workspace switch " + projects[next].path);
        }

        private List<EcTabInfo> ReadTabs()
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data", "ui-state.json");
            try
            {
                if (!File.Exists(path)) { return new List<EcTabInfo>(); }
                string json = File.ReadAllText(path, new UTF8Encoding(false));
                EcUiStateFile state = serializer.Deserialize<EcUiStateFile>(json);
                if (state == null || state.tabs == null) { return new List<EcTabInfo>(); }
                return new List<EcTabInfo>(state.tabs);
            }
            catch
            {
                return new List<EcTabInfo>();
            }
        }

        private void RefreshTabs()
        {
            if (tabStrip == null) { return; }
            foreach (EcTabButton button in tabButtons) { tabStrip.Controls.Remove(button); }
            tabButtons.Clear();
            if (newTabButton != null) { tabStrip.Controls.Remove(newTabButton); }

            List<EcTabInfo> tabs = ReadTabs();
            foreach (EcTabInfo tab in tabs)
            {
                if (tab == null || String.IsNullOrEmpty(tab.id)) { continue; }
                string id = tab.id;
                string title = String.IsNullOrEmpty(tab.title) ? id : tab.title;
                bool selected = String.Equals(id, activeTabId, StringComparison.OrdinalIgnoreCase);
                EcTabButton button = new EcTabButton(title);
                button.Active = selected;
                button.Size = new Size(Math.Max(112, Math.Min(190, 36 + (title.Length * 7))), 26);
                button.Margin = new Padding(0, 0, 6, 0);
                button.AccessibleName = "Pestana " + title;
                button.AccessibleDescription = selected ? "Pestana activa" : "Cambiar a esta pestana";
                button.Activated += delegate { QueueCommand("/tab switch " + id); };
                button.CloseRequested += delegate { QueueCommand("/tab close " + id); };
                ContextMenuStrip menu = CreateContextMenu();
                AddMenuCommand(menu, "Cerrar pestana", "/tab close " + id);
                button.ContextMenuStrip = menu;
                uiToolTip.SetToolTip(button, (String.IsNullOrEmpty(tab.workspace) ? title : tab.workspace) +
                    "  |  Ctrl+Tab para cambiar, clic en la X para cerrar");
                tabStrip.Controls.Add(button);
                tabButtons.Add(button);
            }

            // El boton + se mantiene discreto: no compite con las pestanas.
            newTabButton = new Button();
            newTabButton.Text = "+";
            newTabButton.AccessibleName = "Nueva pestana";
            newTabButton.FlatStyle = FlatStyle.Flat;
            newTabButton.FlatAppearance.BorderSize = 0;
            ApplyNewTabButtonStyle(newTabButton);
            newTabButton.AutoSize = false;
            newTabButton.Size = new Size(28, 26);
            newTabButton.Margin = new Padding(0);
            newTabButton.BackColor = EcTheme.Background;
            newTabButton.ForeColor = EcTheme.MutedDim;
            newTabButton.Font = new Font("Segoe UI Semibold", 10F);
            newTabButton.Cursor = Cursors.Hand;
            newTabButton.UseVisualStyleBackColor = false;
            newTabButton.Enabled = tabs.Count < maxTabs;
            newTabButton.Click += delegate { QueueCommand("/tab new"); };
            uiToolTip.SetToolTip(newTabButton, newTabButton.Enabled
                ? "Nueva pestana (Ctrl+T)"
                : ("Limite de " + maxTabs + " pestanas para el proveedor activo"));
            tabStrip.Controls.Add(newTabButton);
            tabStrip.Invalidate();
        }

        /// <summary>El boton + cambia de tono al pasar el mouse y se apaga al llegar al limite.</summary>
        private static void ApplyNewTabButtonStyle(Button button)
        {
            button.MouseEnter += delegate
            {
                if (button.Enabled) { button.ForeColor = EcTheme.Text; }
            };
            button.MouseLeave += delegate { button.ForeColor = EcTheme.MutedDim; };
        }

        private void CycleTab()
        {
            List<EcTabInfo> tabs = ReadTabs();
            if (tabs.Count < 2) { return; }
            int index = 0;
            for (int i = 0; i < tabs.Count; i++)
            {
                if (String.Equals(tabs[i].id, activeTabId, StringComparison.OrdinalIgnoreCase))
                {
                    index = i;
                    break;
                }
            }
            int next = (index + 1) % tabs.Count;
            QueueCommand("/tab switch " + tabs[next].id);
        }

        private void AttachTitleBarInteraction(Control control)
        {
            control.MouseDown += OnTitleBarMouseDown;
            control.DoubleClick += delegate { ToggleMaximize(); };
        }

        private void ToggleMaximize()
        {
            if (WindowState != FormWindowState.Maximized)
            {
                try { MaximizedBounds = Screen.FromHandle(Handle).WorkingArea; }
                catch { }
                WindowState = FormWindowState.Maximized;
            }
            else
            {
                WindowState = FormWindowState.Normal;
            }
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
            button.Size = new Size(184, 34);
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
            try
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
                    activeModel = evt.model;
                    modelLabel.ToolTipText = String.IsNullOrEmpty(evt.model) ? "Modelo activo" : evt.model;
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
                    RefreshProjectList();
                    maxTabs = evt.maxTabs > 0 ? evt.maxTabs : 1;
                    activeTabId = evt.activeTabId ?? "";
                    RefreshTabs();
                    activeWeb = String.IsNullOrEmpty(evt.web) ? "-" : evt.web;
                    activeNetwork = String.IsNullOrEmpty(evt.network) ? "-" : evt.network;
                    networkLabel.ForeColor = String.Equals(evt.web, "ON", StringComparison.OrdinalIgnoreCase)
                        ? EcTheme.Success : EcTheme.Muted;
                    UpdateStatusBarLayout();
                    if (evt.providerPid > 0) { providerPid = evt.providerPid; }
                    // El chip del composer muestra el modelo activo y si es local o API.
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
        catch (Exception ex)
        {
            Program.LogGuiException("HandleBridgeEvent", ex);
            BeginSafe(delegate { AppendConsole("[ERROR] Excepcion procesando evento: " + ex.Message + "\r\n"); });
        }
    }

        private void ConfirmOperation(BridgeEvent evt)
        {
            DialogResult result;
            using (ConfirmationForm form = new ConfirmationForm(evt.message))
            {
                result = form.ShowDialog(this);
            }
            SendAnswer(evt.id, result == DialogResult.Yes ? "yes" : "no", false);
        }

        private void SelectOption(BridgeEvent evt)
        {
            string value = null;
            bool custom = false;

            // El selector de workspace tiene su propia ventana: lista con grupos,
            // ruta manual y explorador de carpetas. El resto sigue con el dialogo
            // generico (por ejemplo, /agent).
            if (String.Equals(evt.kind, "workspace", StringComparison.OrdinalIgnoreCase))
            {
                List<EcWorkspaceEntry> entries = WorkspacePickerForm.ReadBridgeEntries(evt.options, activeWorkspace);
                using (WorkspacePickerForm picker = new WorkspacePickerForm(entries, activeWorkspace, true))
                {
                    if (picker.ShowDialog(this) == DialogResult.OK)
                    {
                        value = picker.SelectedPath;
                        custom = picker.SelectedIsCustom;
                    }
                }
            }
            else if (String.Equals(evt.kind, "agent", StringComparison.OrdinalIgnoreCase))
            {
                List<EcAgentEntry> agents = AgentPickerForm.ReadAgents();
                using (AgentPickerForm picker = new AgentPickerForm(agents, activeAgent, true))
                {
                    if (picker.ShowDialog(this) == DialogResult.OK)
                    {
                        value = picker.SelectedAgent;
                    }
                }
            }
            else
            {
                using (SelectionForm form = new SelectionForm(evt.title, evt.options))
                {
                    if (form.ShowDialog(this) == DialogResult.OK) { value = form.SelectedValue; }
                }
            }
            SendAnswer(evt.id, value ?? "", custom);
        }

        private void PromptOperation(BridgeEvent evt)
        {
            string value = "";
            using (PromptForm form = new PromptForm(evt.message))
            {
                if (form.ShowDialog(this) == DialogResult.OK) { value = form.Value; }
            }
            SendAnswer(evt.id, value, false);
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

        private void SendAnswer(string id, string value, bool custom)
        {
            Dictionary<string, object> data = new Dictionary<string, object>();
            data["v"] = 1;
            data["nonce"] = pipeNonce;
            data["type"] = "answer";
            data["id"] = id;
            data["value"] = value;
            // custom = true: el worker recibe un valor libre (ruta escrita a mano).
            if (custom) { data["custom"] = true; }
            SendBridge(data);
        }

        internal bool QueueCommand(string command)
        {
            if (busy || pipeWriter == null || String.IsNullOrWhiteSpace(command)) { return false; }
            Dictionary<string, object> data = new Dictionary<string, object>();
            data["v"] = 1;
            data["nonce"] = pipeNonce;
            data["type"] = "command";
            data["id"] = Guid.NewGuid().ToString("N");
            data["text"] = command;
            if (!SendBridge(data)) { return false; }

            busy = true;
            completionNotificationPending = IsModelTurn(command);
            thinkingReason = "PENSANDO";
            SetBusy(true);
            AppendConsole("EC\\" + activeAgent + "> " + command + "\r\n");
            return true;
        }

        private void SendInput()
        {
            string command = inputBox.Text.Trim();
            if (command.Length == 0) { return; }
            // Conserva el borrador si el worker no esta listo o falla el envio.
            if (QueueCommand(command)) { inputBox.Clear(); }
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
                e.Handled = true;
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
                case Keys.B: ToggleSidebar(); break;
                case Keys.Tab: CycleTab(); break;
                case Keys.T: QueueCommand("/tab new"); break;
                case Keys.W: QueueCommand("/tab close"); break;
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
                    ShowWorkspacePicker();
                    break;
                case "Modelos":
                    ShowModelPicker();
                    break;
                case "Agente":
                    ShowAgentPicker();
                    break;
            }
        }

        private void ShowCommandPalette()
        {
            if (busy)
            {
                AppendConsole("[INFO] Espera a que termine la generacion para ejecutar otro comando.\r\n");
                return;
            }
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
        /// Selector rapido de workspace desde la barra lateral o Ctrl+2: lista el
        /// workspace actual, los recientes, la carpeta padre, los atajos y las
        /// subcarpetas, y permite escribir o explorar una ruta nueva.
        /// </summary>
        private void ShowWorkspacePicker()
        {
            if (busy)
            {
                AppendConsole("[INFO] Espera a que termine la generacion para cambiar de workspace.\r\n");
                return;
            }
            try
            {
                List<EcWorkspaceEntry> entries = WorkspacePickerForm.ReadWorkspaceCandidates(activeWorkspace);
                using (WorkspacePickerForm picker = new WorkspacePickerForm(entries, activeWorkspace, false))
                {
                    if (picker.ShowDialog(this) == DialogResult.OK &&
                        !String.IsNullOrEmpty(picker.SelectedPath))
                    {
                        QueueCommand("/workspace " + picker.SelectedPath);
                    }
                }
            }
            catch (Exception ex)
            {
                Program.LogGuiException("WorkspacePicker", ex);
                AppendConsole("[ERROR] No se pudo abrir el selector de workspace: " + ex.Message + "\r\n");
            }
        }

        /// <summary>
        /// Selector rapido de agente desde la barra lateral o Ctrl+4: lista los
        /// agentes de config/agents.json con su modo, herramientas y temperatura,
        /// y envia /agent <nombre> al worker.
        /// </summary>
        private void ShowAgentPicker()
        {
            if (busy)
            {
                AppendConsole("[INFO] Espera a que termine la generacion para cambiar de agente.\r\n");
                return;
            }
            try
            {
                List<EcAgentEntry> agents = AgentPickerForm.ReadAgents();
                if (agents.Count == 0)
                {
                    AppendConsole("[ERROR] No se encontro config/agents.json o esta vacio.\r\n");
                    return;
                }
                using (AgentPickerForm picker = new AgentPickerForm(agents, activeAgent, true))
                {
                    if (picker.ShowDialog(this) == DialogResult.OK &&
                        !String.IsNullOrEmpty(picker.SelectedAgent))
                    {
                        QueueCommand("/agent " + picker.SelectedAgent);
                    }
                }
            }
            catch (Exception ex)
            {
                Program.LogGuiException("AgentPicker", ex);
                AppendConsole("[ERROR] No se pudo abrir el selector de agentes: " + ex.Message + "\r\n");
            }
        }

        /// <summary>
        /// Selector rapido de modelo desde el composer: lista locales y API y envia
        /// /model al worker con el id elegido (provider/model).
        /// </summary>
        private void ShowModelPicker()
        {
            if (busy)
            {
                AppendConsole("[INFO] Espera a que termine la generacion para cambiar de modelo.\r\n");
                return;
            }
            try
            {
                List<EcModelEntry> models = ModelPickerForm.ReadAvailableModels();
                using (ModelPickerForm picker = new ModelPickerForm(models, activeModel, delegate { ShowSettingsWindow(); }))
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
            string leaf = String.IsNullOrEmpty(activeModel) ? "..." : ShortenModel(activeModel, 34);
            modelChip.Text = "MODELO: " + leaf + "  [" + kind + "]";
            Color color = providerKind == "api" ? EcTheme.Success : EcTheme.Cyan;
            modelChip.ForeColor = color;
            uiToolTip.SetToolTip(modelChip, (String.IsNullOrEmpty(activeModel)
                ? "Modelo activo"
                : "Modelo activo: " + activeModel) + ". Pulsa para cambiar de modelo (local o API)");
            UpdateProviderChip();
        }

        /// <summary>El chip de cabecera muestra el proveedor real en uso.</summary>
        private void UpdateProviderChip()
        {
            if (providerChip == null) { return; }
            bool api = providerKind == "api";
            string provider = "LOCAL";
            if (api && !String.IsNullOrEmpty(activeModel))
            {
                int slash = activeModel.IndexOf('/');
                provider = slash > 0 ? activeModel.Substring(0, slash) : "API";
            }
            providerChip.Caption = provider.ToUpperInvariant();
            providerChip.Tone = api ? EcTone.Cyan : EcTone.Success;
            uiToolTip.SetToolTip(providerChip, api
                ? "Proveedor activo: " + provider + " (modelo remoto)"
                : "Proveedor activo: motor local");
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
            entries.Add(new EcCommandEntry("/tab new", "Abre una pestana nueva", "Pestanas"));
            entries.Add(new EcCommandEntry("/tab list", "Lista pestanas abiertas", "Pestanas"));
            entries.Add(new EcCommandEntry("/tab next", "Pasa a la pestana siguiente", "Pestanas"));
            entries.Add(new EcCommandEntry("/tab close", "Cierra la pestana actual", "Pestanas"));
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

        private bool SendBridge(Dictionary<string, object> data)
        {
            try
            {
                lock (pipeWriteLock)
                {
                    if (pipeWriter == null) { return false; }
                    pipeWriter.WriteLine(serializer.Serialize(data));
                    pipeWriter.Flush();
                    return true;
                }
            }
            catch (Exception ex)
            {
                AppendConsole("[ERROR] No se pudo enviar a EC CLI: " + ex.Message + "\r\n");
                return false;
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
            if (modelChip != null) { modelChip.Enabled = !value; }
            if (value) { StartThinking(thinkingReason); }
            else { StopThinking(); }
            UpdateActionState();
        }

        private void UpdateActionState()
        {
            if (sendButton == null) { return; }
            bool hasText = inputBox != null && !String.IsNullOrWhiteSpace(inputBox.Text);
            bool connected = pipeWriter != null;
            sendButton.Enabled = connected && (busy || hasText);
            sendButton.Text = busy ? "DETENER" : "ENVIAR";
            sendButton.BackColor = busy ? EcTheme.Danger : EcTheme.Cyan;
            sendButton.ForeColor = EcTheme.OnAccent;
            uiToolTip.SetToolTip(sendButton, busy
                ? "Detener la generacion actual (Esc)"
                : (connected ? "Enviar mensaje (Enter)" : "Esperando la conexion con EC CLI"));
        }

        private void StartThinking(string reason)
        {
            thinkingReason = String.IsNullOrEmpty(reason) ? "PENSANDO" : reason;
            thinkingFrame = 0;
            if (thinkingLabel != null)
            {
                thinkingLabel.Tone = EcTone.Cyan;
                AdvanceThinkingIndicator();
            }
            thinkingTimer.Start();
        }

        private void StopThinking()
        {
            thinkingTimer.Stop();
            if (thinkingLabel != null)
            {
                thinkingLabel.Caption = "EN ESPERA";
                thinkingLabel.Tone = EcTone.Neutral;
            }
        }

        private void AdvanceThinkingIndicator()
        {
            if (thinkingLabel == null) { return; }
            thinkingFrame = (thinkingFrame + 1) % 6;
            string dots = new string('.', (thinkingFrame % 3) + 1);
            thinkingLabel.Caption = thinkingReason + " " + dots;
            thinkingLabel.Tone = EcTone.Cyan;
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
                SetConsoleEmptyState(false);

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
            SetConsoleEmptyState(true);
        }

        /// <summary>La terminal vacia muestra un mensaje de arranque en vez de un hueco negro.</summary>
        private void SetConsoleEmptyState(bool empty)
        {
            consoleEmpty = empty;
            if (consolePlaceholder != null) { consolePlaceholder.Visible = consoleEmpty; }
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
                thinkingLabel.Caption = "COPIADO";
                thinkingLabel.Tone = EcTone.Success;
                thinkingTimer.Stop();
                Task.Delay(1200).ContinueWith(_ => BeginSafe(delegate { if (!busy) { thinkingLabel.Caption = "EN ESPERA"; thinkingLabel.Tone = EcTone.Neutral; } }));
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
                        thinkingLabel.Caption = "EXPORTADO";
                        thinkingLabel.Tone = EcTone.Success;
                        thinkingTimer.Stop();
                        Task.Delay(1200).ContinueWith(_ => BeginSafe(delegate { if (!busy) { thinkingLabel.Caption = "EN ESPERA"; thinkingLabel.Tone = EcTone.Neutral; } }));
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

        /// <summary>
        /// Nombre legible del modelo: sin prefijo de proveedor y recortado por el final,
        /// que es donde vive la version (minimax-m3.1-flash).
        /// </summary>
        private static string ShortenModel(string value, int max)
        {
            if (String.IsNullOrEmpty(value)) { return "-"; }
            string leaf = value;
            int slash = leaf.LastIndexOf('/');
            if (slash >= 0 && slash < leaf.Length - 1) { leaf = leaf.Substring(slash + 1); }
            if (leaf.Length <= max) { return leaf; }
            return "..." + leaf.Substring(leaf.Length - Math.Max(1, max - 3));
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

            DialogResult exitChoice = MessageBox.Show(this,
                "Deseas salir de EC CLI?\r\n\r\nLos turnos completados se guardan automaticamente. Si el modelo esta respondiendo, esa respuesta podria interrumpirse.",
                "Confirmar salida",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2);
            if (exitChoice != DialogResult.Yes) { return; }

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
            try { sidebarAnimationTimer.Stop(); sidebarAnimationTimer.Dispose(); } catch { }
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
        private readonly Font optionTitleFont = new Font("Segoe UI Semibold", 9.5F);
        private readonly Font optionDescFont = new Font("Segoe UI", 8F);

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
            listBox.BorderStyle = BorderStyle.None;
            listBox.Font = new Font("Segoe UI", 9F);
            listBox.IntegralHeight = false;
            // Dos lineas por opcion (nombre + detalle) en lugar de una linea
            // concatenada que se cortaba; asi /models escrito a mano tambien se lee.
            listBox.DrawMode = DrawMode.OwnerDrawFixed;
            listBox.ItemHeight = 40;
            listBox.DrawItem += OnDrawOption;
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
                listBox.Items.Add(option.label ?? "");
            }
            if (listBox.Items.Count > 0) { listBox.SelectedIndex = 0; }
            UpdateDetail();
        }

        /// <summary>Dibuja cada opcion en dos lineas: grupo/nombre y descripcion.</summary>
        private void OnDrawOption(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= visibleOptions.Count) { return; }
            SelectOption option = visibleOptions[e.Index];
            bool isSelected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;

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

            string prefix = String.IsNullOrEmpty(option.group) ? "" : "[" + option.group.ToUpperInvariant() + "] ";
            string title = prefix + (String.IsNullOrEmpty(option.marker) ? "" : option.marker + " ") + (option.label ?? "");
            Rectangle titleBounds = new Rectangle(e.Bounds.Left + 14, e.Bounds.Top + 4, e.Bounds.Width - 28, 16);
            TextRenderer.DrawText(e.Graphics, title, optionTitleFont, titleBounds, EcTheme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            Rectangle descBounds = new Rectangle(e.Bounds.Left + 14, e.Bounds.Top + 21, e.Bounds.Width - 28, 15);
            TextRenderer.DrawText(e.Graphics, option.description ?? "", optionDescFont, descBounds, EcTheme.MutedDim,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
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

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                optionTitleFont.Dispose();
                optionDescFont.Dispose();
            }
            base.Dispose(disposing);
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
    /// Dialogo de configuracion: sonido, modelos API, descarga de modelos y ajustes.
    /// </summary>
    internal sealed class SettingsDialogForm : EcDialogForm
    {
        private readonly CheckBox soundCheckBox;
        private readonly Label soundStatusLabel;
        private readonly ListBox modelListBox;
        private readonly Label modelDetailLabel;
        private readonly Button downloadButton;
        private readonly Label downloadStatusLabel;
        private Label knowledgeSummaryLabel;
        private Button knowledgeDownloadButton;
        private readonly List<ModelInfo> availableModels = new List<ModelInfo>();
        private readonly MainForm parentForm;

        // Seccion de modelos API
        private readonly Label apiTitleLabel;
        private readonly ComboBox apiProviderCombo;
        private readonly Label apiKeyStatusLabel;
        private readonly Label apiKeyTitleLabel;
        private readonly TextBox apiKeyBox;
        private readonly Button apiShowKeyButton;
        private readonly Button apiSaveKeyButton;
        private readonly Button apiForgetKeyButton;
        private readonly Button apiGetKeyButton;
        private readonly ListBox apiModelListBox;
        private readonly ComboBox apiRemoteModelCombo;
        private readonly TextBox apiModelNameBox;
        private readonly TextBox apiModelContextBox;
        private readonly Label apiStatusLabel;
        private readonly Button apiRefreshButton;
        private readonly Button apiAddButton;
        private readonly Button apiRemoveButton;
        private readonly Button apiClearButton;
        private readonly Button apiRemoveProviderButton;
        private readonly Button apiNewProviderButton;
        private bool apiKeyVisible;
        private List<EcApiProviderInfo> apiProviders = new List<EcApiProviderInfo>();
        private readonly Dictionary<string, List<string>> apiRemoteModels = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        private bool apiBusy;
        private readonly System.Collections.Generic.List<Control> settingsPages = new System.Collections.Generic.List<Control>();
        private readonly System.Collections.Generic.List<Button> settingsTabs = new System.Collections.Generic.List<Button>();

        internal SettingsDialogForm(MainForm parent)
        {
            parentForm = parent;
            Text = "EC CLI - Configuracion";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(900, 680);
            MinimumSize = new Size(820, 620);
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
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 58F));   // cabecera
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44F));   // pestanas
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));   // contenido
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 50F));   // pie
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
            subtitle.Text = "SONIDO, MODELOS Y CONOCIMIENTO LOCAL";
            subtitle.Font = new Font("Segoe UI Semibold", 7.5F);
            subtitle.ForeColor = EcTheme.Cyan;
            subtitle.BackColor = EcTheme.SurfaceRaised;
            headerHost.Controls.Add(subtitle);

            Panel tabsHost = new Panel();
            tabsHost.Dock = DockStyle.Fill;
            tabsHost.BackColor = EcTheme.Surface;
            tabsHost.Padding = new Padding(18, 8, 18, 0);
            root.Controls.Add(tabsHost, 0, 1);

            FlowLayoutPanel tabStrip = new FlowLayoutPanel();
            tabStrip.Dock = DockStyle.Fill;
            tabStrip.FlowDirection = FlowDirection.LeftToRight;
            tabStrip.WrapContents = false;
            tabStrip.Margin = new Padding(0);
            tabStrip.BackColor = EcTheme.Surface;
            tabsHost.Controls.Add(tabStrip);
            tabStrip.Controls.Add(CreateSettingsTab("GENERAL", 0));
            tabStrip.Controls.Add(CreateSettingsTab("MODELOS API", 1));
            tabStrip.Controls.Add(CreateSettingsTab("DESCARGAS", 2));
            tabStrip.Controls.Add(CreateSettingsTab("CONOCIMIENTO", 3));

            Panel pageHost = new Panel();
            pageHost.Dock = DockStyle.Fill;
            pageHost.BackColor = EcTheme.Surface;
            root.Controls.Add(pageHost, 0, 2);

            // Seccion de sonido
            Panel soundHost = new Panel();
            soundHost.Dock = DockStyle.Fill;
            soundHost.BackColor = EcTheme.Surface;
            soundHost.Padding = new Padding(18, 12, 18, 12);
            pageHost.Controls.Add(soundHost);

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

            TableLayoutPanel generalGrid = new TableLayoutPanel();
            generalGrid.Dock = DockStyle.Bottom;
            generalGrid.Height = 330;
            generalGrid.ColumnCount = 2;
            generalGrid.RowCount = 1;
            generalGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58F));
            generalGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42F));
            generalGrid.Margin = new Padding(0, 18, 0, 0);
            generalGrid.BackColor = EcTheme.Surface;
            soundHost.Controls.Add(generalGrid);

            EcCardPanel stateCard = new EcCardPanel();
            stateCard.Dock = DockStyle.Fill;
            stateCard.BackColor = EcTheme.SurfaceRaised;
            stateCard.CornerRadius = 12;
            stateCard.Padding = new Padding(18, 14, 18, 14);
            stateCard.Margin = new Padding(0, 0, 10, 0);
            generalGrid.Controls.Add(stateCard, 0, 0);

            Label stateTitle = new Label();
            stateTitle.AutoSize = true;
            stateTitle.Location = new Point(0, 0);
            stateTitle.Text = "Estado actual";
            stateTitle.Font = new Font("Segoe UI Semibold", 10F);
            stateTitle.ForeColor = EcTheme.Text;
            stateCard.Controls.Add(stateTitle);

            string active = parentForm == null ? "-" : parentForm.ActiveModelForSettings;
            string kind = parentForm == null ? "-" : parentForm.ProviderKindForSettings;
            Label runtimeLabel = new Label();
            runtimeLabel.Location = new Point(0, 26);
            runtimeLabel.Size = new Size(360, 120);
            runtimeLabel.Font = new Font("Segoe UI", 9F);
            runtimeLabel.ForeColor = EcTheme.Muted;
            runtimeLabel.Text =
                "Modelo activo: " + (String.IsNullOrEmpty(active) ? "-" : active) + Environment.NewLine +
                "Tipo de motor: " + kind + Environment.NewLine +
                "Configuracion: " + EcApiConfig.ConfigPath + Environment.NewLine +
                "Modelos locales: " + CountLocalModels() + " GGUF detectados" + Environment.NewLine +
                "Proveedores API: " + apiProviders.Count + " declarados";
            stateCard.Controls.Add(runtimeLabel);

            FlowLayoutPanel generalActions = new FlowLayoutPanel();
            generalActions.FlowDirection = FlowDirection.LeftToRight;
            generalActions.WrapContents = true;
            generalActions.Location = new Point(0, 152);
            generalActions.Size = new Size(360, 70);
            generalActions.BackColor = EcTheme.SurfaceRaised;
            stateCard.Controls.Add(generalActions);

            Button openConfigButton = EcControls.SecondaryButton("ABRIR CONFIG");
            openConfigButton.Size = new Size(140, 30);
            openConfigButton.Margin = new Padding(0, 0, 8, 6);
            openConfigButton.Click += delegate { OpenConfigFolder(); };
            generalActions.Controls.Add(openConfigButton);

            Button openModelsButton = EcControls.SecondaryButton("ABRIR MODELOS");
            openModelsButton.Size = new Size(150, 30);
            openModelsButton.Margin = new Padding(0, 0, 8, 6);
            openModelsButton.Click += delegate { OpenModelsFolder(); };
            generalActions.Controls.Add(openModelsButton);

            Button openDocsButton = EcControls.SecondaryButton("LEER DISENO");
            openDocsButton.Size = new Size(140, 30);
            openDocsButton.Margin = new Padding(0, 0, 0, 6);
            openDocsButton.Click += delegate { OpenDesignDoc(); };
            generalActions.Controls.Add(openDocsButton);

            EcCardPanel shortcutCard = new EcCardPanel();
            shortcutCard.Dock = DockStyle.Fill;
            shortcutCard.BackColor = EcTheme.SurfaceRaised;
            shortcutCard.CornerRadius = 12;
            shortcutCard.Padding = new Padding(18, 14, 18, 14);
            shortcutCard.Margin = new Padding(0, 0, 0, 0);
            generalGrid.Controls.Add(shortcutCard, 1, 0);

            Label shortcutTitle = new Label();
            shortcutTitle.AutoSize = true;
            shortcutTitle.Location = new Point(0, 0);
            shortcutTitle.Text = "Atajos utiles";
            shortcutTitle.Font = new Font("Segoe UI Semibold", 10F);
            shortcutTitle.ForeColor = EcTheme.Text;
            shortcutCard.Controls.Add(shortcutTitle);

            Label shortcutLabel = new Label();
            shortcutLabel.Location = new Point(0, 28);
            shortcutLabel.Size = new Size(280, 210);
            shortcutLabel.Font = new Font("Segoe UI", 9F);
            shortcutLabel.ForeColor = EcTheme.Muted;
            shortcutLabel.Text =
                "Ctrl+1  conversacion" + Environment.NewLine +
                "Ctrl+2  workspace" + Environment.NewLine +
                "Ctrl+3  modelos" + Environment.NewLine +
                "Ctrl+4  agente" + Environment.NewLine +
                "Ctrl+T  nueva pestana" + Environment.NewLine +
                "Ctrl+W  cerrar pestana" + Environment.NewLine +
                "Ctrl+Tab pestana siguiente" + Environment.NewLine +
                "Ctrl+K  cambiar de modelo" + Environment.NewLine +
                "Ctrl+P  paleta de comandos" + Environment.NewLine +
                "Ctrl+L  limpiar consola" + Environment.NewLine +
                "Ctrl+M  sonido" + Environment.NewLine +
                "Esc  detener generacion";
            shortcutCard.Controls.Add(shortcutLabel);

            // Seccion de modelos API: agregar, quitar y validar modelos remotos.
            Panel apiHost = new Panel();
            apiHost.Dock = DockStyle.Fill;
            apiHost.BackColor = EcTheme.Surface;
            apiHost.Padding = new Padding(18, 8, 18, 8);
            pageHost.Controls.Add(apiHost);

            TableLayoutPanel apiLayout = new TableLayoutPanel();
            apiLayout.Dock = DockStyle.Fill;
            apiLayout.ColumnCount = 1;
            apiLayout.RowCount = 3;
            apiLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            apiLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
            apiLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            apiLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26F));
            apiLayout.BackColor = EcTheme.Surface;
            apiHost.Controls.Add(apiLayout);

            // Barra superior: titulo, proveedor y estado de la clave.
            TableLayoutPanel apiTop = new TableLayoutPanel();
            apiTop.Dock = DockStyle.Fill;
            apiTop.ColumnCount = 3;
            apiTop.RowCount = 1;
            apiTop.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 250F));
            apiTop.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 200F));
            apiTop.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            apiTop.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            apiTop.Margin = new Padding(0);
            apiTop.BackColor = EcTheme.Surface;
            apiLayout.Controls.Add(apiTop, 0, 0);

            apiTitleLabel = new Label();
            apiTitleLabel.Dock = DockStyle.Fill;
            apiTitleLabel.TextAlign = ContentAlignment.MiddleLeft;
            apiTitleLabel.Text = "Modelos API - proveedores remotos";
            apiTitleLabel.Font = new Font("Segoe UI Semibold", 10F);
            apiTitleLabel.ForeColor = EcTheme.Text;
            apiTitleLabel.BackColor = EcTheme.Surface;
            apiTop.Controls.Add(apiTitleLabel, 0, 0);

            apiProviderCombo = new ComboBox();
            apiProviderCombo.Dock = DockStyle.Fill;
            apiProviderCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            apiProviderCombo.Font = new Font("Segoe UI", 9F);
            apiProviderCombo.BackColor = EcTheme.Terminal;
            apiProviderCombo.ForeColor = EcTheme.Text;
            apiProviderCombo.AccessibleName = "Proveedor API";
            apiProviderCombo.SelectedIndexChanged += delegate
            {
                if (apiRemoteModelCombo != null) { apiRemoteModelCombo.Items.Clear(); }
                RefreshApiModelList();
            };
            apiTop.Controls.Add(apiProviderCombo, 1, 0);

            apiKeyStatusLabel = new Label();
            apiKeyStatusLabel.Dock = DockStyle.Fill;
            apiKeyStatusLabel.TextAlign = ContentAlignment.MiddleLeft;
            apiKeyStatusLabel.Padding = new Padding(10, 0, 0, 0);
            apiKeyStatusLabel.Text = "Clave: -";
            apiKeyStatusLabel.Font = new Font("Segoe UI", 8.5F);
            apiKeyStatusLabel.ForeColor = EcTheme.MutedDim;
            apiKeyStatusLabel.BackColor = EcTheme.Surface;
            apiTop.Controls.Add(apiKeyStatusLabel, 2, 0);

            // Cuerpo: modelos configurados (izquierda) y alta de modelos (derecha).
            TableLayoutPanel apiBody = new TableLayoutPanel();
            apiBody.Dock = DockStyle.Fill;
            apiBody.ColumnCount = 2;
            apiBody.RowCount = 1;
            apiBody.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            apiBody.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            apiBody.BackColor = EcTheme.Surface;
            apiLayout.Controls.Add(apiBody, 0, 1);

            // Izquierda: lista de modelos configurados del proveedor.
            TableLayoutPanel apiLeft = new TableLayoutPanel();
            apiLeft.Dock = DockStyle.Fill;
            apiLeft.ColumnCount = 1;
            apiLeft.RowCount = 4;
            apiLeft.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            apiLeft.RowStyles.Add(new RowStyle(SizeType.Absolute, 20F));
            apiLeft.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            apiLeft.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));
            apiLeft.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));
            apiLeft.BackColor = EcTheme.Surface;
            apiBody.Controls.Add(apiLeft, 0, 0);

            Label apiListTitle = new Label();
            apiListTitle.Dock = DockStyle.Fill;
            apiListTitle.Text = "Modelos configurados";
            apiListTitle.Font = new Font("Segoe UI Semibold", 9F);
            apiListTitle.ForeColor = EcTheme.Muted;
            apiListTitle.BackColor = EcTheme.Surface;
            apiLeft.Controls.Add(apiListTitle, 0, 0);

            apiModelListBox = new ListBox();
            apiModelListBox.Dock = DockStyle.Fill;
            apiModelListBox.BackColor = EcTheme.Terminal;
            apiModelListBox.ForeColor = EcTheme.Text;
            apiModelListBox.BorderStyle = BorderStyle.FixedSingle;
            apiModelListBox.Font = new Font("Consolas", 8.5F);
            apiModelListBox.IntegralHeight = false;
            apiModelListBox.DrawMode = DrawMode.OwnerDrawFixed;
            apiModelListBox.ItemHeight = 46;
            apiModelListBox.DrawItem += OnDrawApiModelEntry;
            apiModelListBox.HandleCreated += delegate { EcTheme.ApplyNativeDarkMode(apiModelListBox); };
            apiLeft.Controls.Add(apiModelListBox, 0, 1);

            // Fila 1: agregar (alta rapida y proveedor nuevo).
            FlowLayoutPanel apiAddButtons = new FlowLayoutPanel();
            apiAddButtons.Dock = DockStyle.Fill;
            apiAddButtons.FlowDirection = FlowDirection.LeftToRight;
            apiAddButtons.WrapContents = false;
            apiAddButtons.BackColor = EcTheme.Surface;

            Button apiQuickAddButton = EcControls.PrimaryButton("AGREGAR RAPIDO");
            apiQuickAddButton.Size = new Size(118, 28);
            apiQuickAddButton.Font = new Font("Segoe UI Semibold", 7.5F);
            apiQuickAddButton.Margin = new Padding(0, 0, 6, 0);
            apiQuickAddButton.AccessibleName = "Agregar modelos de un proveedor paso a paso";
            apiQuickAddButton.Click += delegate
            {
                string selectedProvider = "";
                using (ApiQuickAddForm form = new ApiQuickAddForm())
                {
                    form.ShowDialog(this);
                    selectedProvider = form.LastAddedProviderId;
                }
                LoadApiProviders(selectedProvider);
            };
            apiAddButtons.Controls.Add(apiQuickAddButton);

            apiNewProviderButton = EcControls.SecondaryButton("NUEVO PROVEEDOR");
            apiNewProviderButton.Size = new Size(125, 28);
            apiNewProviderButton.Font = new Font("Segoe UI Semibold", 7.5F);
            apiNewProviderButton.Margin = new Padding(0, 0, 0, 0);
            apiNewProviderButton.AccessibleName = "Agregar un proveedor API que no este en la lista";
            apiNewProviderButton.Click += delegate { AddApiProvider(); };
            apiAddButtons.Controls.Add(apiNewProviderButton);
            apiLeft.Controls.Add(apiAddButtons, 0, 2);

            // Fila 2: quitar (un modelo, todos los modelos o el proveedor completo).
            FlowLayoutPanel apiLeftButtons = new FlowLayoutPanel();
            apiLeftButtons.Dock = DockStyle.Fill;
            apiLeftButtons.FlowDirection = FlowDirection.LeftToRight;
            apiLeftButtons.WrapContents = false;
            apiLeftButtons.BackColor = EcTheme.Surface;

            apiRemoveButton = EcControls.SecondaryButton("QUITAR MODELO");
            apiRemoveButton.Size = new Size(106, 28);
            apiRemoveButton.Font = new Font("Segoe UI Semibold", 7.5F);
            apiRemoveButton.Margin = new Padding(0, 0, 6, 0);
            apiRemoveButton.AccessibleName = "Quitar el modelo seleccionado de la lista";
            apiRemoveButton.Click += delegate { RemoveApiModel(); };
            apiLeftButtons.Controls.Add(apiRemoveButton);

            apiClearButton = EcControls.SecondaryButton("VACIAR MODELOS");
            apiClearButton.Size = new Size(110, 28);
            apiClearButton.Font = new Font("Segoe UI Semibold", 7.5F);
            apiClearButton.Margin = new Padding(0, 0, 6, 0);
            apiClearButton.AccessibleName = "Quitar todos los modelos del proveedor seleccionado";
            apiClearButton.Click += delegate { ClearApiModels(); };
            apiLeftButtons.Controls.Add(apiClearButton);

            apiRemoveProviderButton = EcControls.SecondaryButton("QUITAR PROVEEDOR");
            apiRemoveProviderButton.Size = new Size(122, 28);
            apiRemoveProviderButton.Font = new Font("Segoe UI Semibold", 7.5F);
            apiRemoveProviderButton.Margin = new Padding(0, 0, 0, 0);
            apiRemoveProviderButton.AccessibleName = "Quitar el proveedor y todos sus modelos";
            apiRemoveProviderButton.Click += delegate { RemoveApiProvider(); };
            apiLeftButtons.Controls.Add(apiRemoveProviderButton);
            apiLeft.Controls.Add(apiLeftButtons, 0, 3);

            // Derecha: clave del proveedor, consulta del catalogo y alta del modelo.
            TableLayoutPanel apiRight = new TableLayoutPanel();
            apiRight.Dock = DockStyle.Fill;
            apiRight.ColumnCount = 1;
            apiRight.RowCount = 10;
            apiRight.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            apiRight.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));   // actualizar
            apiRight.RowStyles.Add(new RowStyle(SizeType.Absolute, 24F));   // titulo clave
            apiRight.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));   // clave + botones
            apiRight.RowStyles.Add(new RowStyle(SizeType.Absolute, 22F));   // titulo modelo
            apiRight.RowStyles.Add(new RowStyle(SizeType.Absolute, 28F));   // combo modelo
            apiRight.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));   // nombre
            apiRight.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));   // contexto
            apiRight.RowStyles.Add(new RowStyle(SizeType.Absolute, 20F));   // tools
            apiRight.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));   // agregar
            apiRight.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));   // ayuda
            apiRight.BackColor = EcTheme.Surface;
            apiBody.Controls.Add(apiRight, 1, 0);

            apiRefreshButton = EcControls.SecondaryButton("ACTUALIZAR DESDE PROVEEDOR");
            apiRefreshButton.Dock = DockStyle.Fill;
            apiRefreshButton.Margin = new Padding(0, 0, 0, 4);
            apiRefreshButton.Click += delegate { FetchProviderModels(); };
            apiRight.Controls.Add(apiRefreshButton, 0, 0);

            // Clave: se puede pegar y guardar sin salir de Configuracion.
            TableLayoutPanel apiKeyHeader = new TableLayoutPanel();
            apiKeyHeader.Dock = DockStyle.Fill;
            apiKeyHeader.ColumnCount = 2;
            apiKeyHeader.RowCount = 1;
            apiKeyHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            apiKeyHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 118F));
            apiKeyHeader.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            apiKeyHeader.Margin = new Padding(0, 2, 0, 0);
            apiKeyHeader.BackColor = EcTheme.Surface;
            apiKeyTitleLabel = new Label();
            apiKeyTitleLabel.Dock = DockStyle.Fill;
            apiKeyTitleLabel.Text = "Clave de API";
            apiKeyTitleLabel.TextAlign = ContentAlignment.MiddleLeft;
            apiKeyTitleLabel.Font = new Font("Segoe UI Semibold", 8.5F);
            apiKeyTitleLabel.ForeColor = EcTheme.Muted;
            apiKeyTitleLabel.BackColor = EcTheme.Surface;
            apiKeyHeader.Controls.Add(apiKeyTitleLabel, 0, 0);

            apiGetKeyButton = EcControls.SecondaryButton("OBTENER CLAVE");
            apiGetKeyButton.Dock = DockStyle.Fill;
            apiGetKeyButton.Margin = new Padding(0);
            apiGetKeyButton.Font = new Font("Segoe UI Semibold", 7.5F);
            apiGetKeyButton.Click += delegate { OpenApiKeyPage(); };
            apiKeyHeader.Controls.Add(apiGetKeyButton, 1, 0);
            apiRight.Controls.Add(apiKeyHeader, 0, 1);

            TableLayoutPanel apiKeyRow = new TableLayoutPanel();
            apiKeyRow.Dock = DockStyle.Fill;
            apiKeyRow.ColumnCount = 4;
            apiKeyRow.RowCount = 1;
            apiKeyRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            apiKeyRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 58F));
            apiKeyRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 88F));
            apiKeyRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 76F));
            apiKeyRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            apiKeyRow.Margin = new Padding(0, 2, 0, 0);
            apiKeyRow.BackColor = EcTheme.Surface;
            apiKeyBox = new TextBox();
            apiKeyBox.Dock = DockStyle.Fill;
            apiKeyBox.BackColor = EcTheme.Terminal;
            apiKeyBox.ForeColor = EcTheme.Text;
            apiKeyBox.BorderStyle = BorderStyle.FixedSingle;
            apiKeyBox.Font = new Font("Consolas", 9F);
            apiKeyBox.PasswordChar = '*';
            apiKeyBox.AccessibleName = "Clave de API del proveedor";
            apiKeyRow.Controls.Add(apiKeyBox, 0, 0);

            apiShowKeyButton = EcControls.SecondaryButton("VER");
            apiShowKeyButton.Dock = DockStyle.Fill;
            apiShowKeyButton.Margin = new Padding(4, 0, 0, 0);
            apiShowKeyButton.Font = new Font("Segoe UI Semibold", 7.5F);
            apiShowKeyButton.Click += delegate { ToggleSettingsKeyVisibility(); };
            apiKeyRow.Controls.Add(apiShowKeyButton, 1, 0);

            apiSaveKeyButton = EcControls.PrimaryButton("GUARDAR");
            apiSaveKeyButton.Dock = DockStyle.Fill;
            apiSaveKeyButton.Margin = new Padding(4, 0, 0, 0);
            apiSaveKeyButton.Font = new Font("Segoe UI Semibold", 7.5F);
            apiSaveKeyButton.Click += delegate { SaveApiKeyFromSettings(); };
            apiKeyRow.Controls.Add(apiSaveKeyButton, 2, 0);

            apiForgetKeyButton = EcControls.SecondaryButton("OLVIDAR");
            apiForgetKeyButton.Dock = DockStyle.Fill;
            apiForgetKeyButton.Margin = new Padding(4, 0, 0, 0);
            apiForgetKeyButton.Font = new Font("Segoe UI Semibold", 7.5F);
            apiForgetKeyButton.Click += delegate { ForgetApiKey(); };
            apiKeyRow.Controls.Add(apiForgetKeyButton, 3, 0);
            apiRight.Controls.Add(apiKeyRow, 0, 2);

            Label apiRemoteTitle = new Label();
            apiRemoteTitle.Dock = DockStyle.Fill;
            apiRemoteTitle.Text = "ID del modelo en el proveedor";
            apiRemoteTitle.Font = new Font("Segoe UI", 8F);
            apiRemoteTitle.ForeColor = EcTheme.MutedDim;
            apiRemoteTitle.BackColor = EcTheme.Surface;
            apiRight.Controls.Add(apiRemoteTitle, 0, 3);

            apiRemoteModelCombo = new ComboBox();
            apiRemoteModelCombo.Dock = DockStyle.Fill;
            apiRemoteModelCombo.DropDownStyle = ComboBoxStyle.DropDown;
            apiRemoteModelCombo.Font = new Font("Consolas", 9F);
            apiRemoteModelCombo.BackColor = EcTheme.Terminal;
            apiRemoteModelCombo.ForeColor = EcTheme.Text;
            apiRemoteModelCombo.AccessibleName = "ID del modelo remoto";
            apiRemoteModelCombo.SelectedIndexChanged += OnApiRemoteModelSelected;
            apiRight.Controls.Add(apiRemoteModelCombo, 0, 4);

            TableLayoutPanel nameRow = new TableLayoutPanel();
            nameRow.Dock = DockStyle.Fill;
            nameRow.ColumnCount = 2;
            nameRow.RowCount = 1;
            nameRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 56F));
            nameRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            nameRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            nameRow.BackColor = EcTheme.Surface;
            Label nameLabel = new Label();
            nameLabel.Dock = DockStyle.Fill;
            nameLabel.Text = "Nombre";
            nameLabel.TextAlign = ContentAlignment.MiddleLeft;
            nameLabel.ForeColor = EcTheme.MutedDim;
            nameLabel.Font = new Font("Segoe UI", 8F);
            nameLabel.BackColor = EcTheme.Surface;
            nameRow.Controls.Add(nameLabel, 0, 0);
            apiModelNameBox = new TextBox();
            apiModelNameBox.Dock = DockStyle.Fill;
            apiModelNameBox.BackColor = EcTheme.Terminal;
            apiModelNameBox.ForeColor = EcTheme.Text;
            apiModelNameBox.BorderStyle = BorderStyle.FixedSingle;
            apiModelNameBox.Font = new Font("Segoe UI", 9F);
            nameRow.Controls.Add(apiModelNameBox, 1, 0);
            apiRight.Controls.Add(nameRow, 0, 5);

            TableLayoutPanel contextRow = new TableLayoutPanel();
            contextRow.Dock = DockStyle.Fill;
            contextRow.ColumnCount = 2;
            contextRow.RowCount = 1;
            contextRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 56F));
            contextRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            contextRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            contextRow.BackColor = EcTheme.Surface;
            Label contextLabel = new Label();
            contextLabel.Dock = DockStyle.Fill;
            contextLabel.Text = "Contexto";
            contextLabel.TextAlign = ContentAlignment.MiddleLeft;
            contextLabel.ForeColor = EcTheme.MutedDim;
            contextLabel.Font = new Font("Segoe UI", 8F);
            contextLabel.BackColor = EcTheme.Surface;
            contextRow.Controls.Add(contextLabel, 0, 0);
            apiModelContextBox = new TextBox();
            apiModelContextBox.Dock = DockStyle.Fill;
            apiModelContextBox.Text = "8192";
            apiModelContextBox.BackColor = EcTheme.Terminal;
            apiModelContextBox.ForeColor = EcTheme.Text;
            apiModelContextBox.BorderStyle = BorderStyle.FixedSingle;
            apiModelContextBox.Font = new Font("Consolas", 9F);
            contextRow.Controls.Add(apiModelContextBox, 1, 0);
            apiRight.Controls.Add(contextRow, 0, 6);

            Label apiToolsLabel = new Label();
            apiToolsLabel.Dock = DockStyle.Fill;
            apiToolsLabel.Text = "Herramientas: el modelo se habilita con tools=true.";
            apiToolsLabel.TextAlign = ContentAlignment.MiddleLeft;
            apiToolsLabel.ForeColor = EcTheme.MutedDim;
            apiToolsLabel.Font = new Font("Segoe UI", 8F);
            apiToolsLabel.BackColor = EcTheme.Surface;
            apiRight.Controls.Add(apiToolsLabel, 0, 7);

            FlowLayoutPanel apiAddRow = new FlowLayoutPanel();
            apiAddRow.Dock = DockStyle.Fill;
            apiAddRow.FlowDirection = FlowDirection.RightToLeft;
            apiAddRow.WrapContents = false;
            apiAddRow.Margin = new Padding(0);
            apiAddRow.BackColor = EcTheme.Surface;
            apiAddButton = EcControls.PrimaryButton("AGREGAR MODELO");
            apiAddButton.Size = new Size(160, 30);
            apiAddButton.Margin = new Padding(0, 2, 0, 0);
            apiAddButton.Click += delegate { AddApiModel(); };
            apiAddRow.Controls.Add(apiAddButton);
            apiRight.Controls.Add(apiAddRow, 0, 8);

            Label apiHelpLabel = new Label();
            apiHelpLabel.Dock = DockStyle.Fill;
            apiHelpLabel.Padding = new Padding(0, 8, 8, 0);
            apiHelpLabel.Text =
                "Como funciona: elige el proveedor, pega su clave y pulsa ACTUALIZAR DESDE PROVEEDOR. " +
                "Marca un modelo del combo y pulsa AGREGAR MODELO. La clave queda guardada en tu " +
                "usuario de Windows (nunca en el proyecto) para que el worker la use sin reiniciar.";
            apiHelpLabel.Font = new Font("Segoe UI", 8F);
            apiHelpLabel.ForeColor = EcTheme.MutedDim;
            apiHelpLabel.BackColor = EcTheme.Surface;
            apiRight.Controls.Add(apiHelpLabel, 0, 9);

            apiStatusLabel = new Label();
            apiStatusLabel.Dock = DockStyle.Fill;
            apiStatusLabel.TextAlign = ContentAlignment.MiddleLeft;
            apiStatusLabel.Text = "Los modelos se guardan en config/ec.config.json. La clave se guarda en tu usuario de Windows, nunca en el proyecto.";
            apiStatusLabel.Font = new Font("Segoe UI", 8F);
            apiStatusLabel.ForeColor = EcTheme.MutedDim;
            apiStatusLabel.BackColor = EcTheme.Surface;
            apiStatusLabel.AutoEllipsis = true;
            apiLayout.Controls.Add(apiStatusLabel, 0, 2);

            // Seccion de modelos descargables
            Panel modelHost = new Panel();
            modelHost.Dock = DockStyle.Fill;
            modelHost.BackColor = EcTheme.Surface;
            modelHost.Padding = new Padding(18, 10, 18, 10);
            pageHost.Controls.Add(modelHost);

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
            modelListBox.DrawItem += OnDrawDownloadEntry;
            modelListBox.HandleCreated += delegate { EcTheme.ApplyNativeDarkMode(modelListBox); };
            modelListBox.ItemHeight = 48;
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

            // Base local de conocimiento para consultas del modelo.
            Panel knowledgeHost = CreateKnowledgeSettingsPage();
            pageHost.Controls.Add(knowledgeHost);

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
            LoadApiProviders();
            settingsPages.Add(soundHost);
            settingsPages.Add(apiHost);
            settingsPages.Add(modelHost);
            settingsPages.Add(knowledgeHost);
            SelectSettingsPage(1);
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

        /// <summary>
        /// Dibuja cada modelo descargable: estado a la izquierda (OK / VRAM / instalado)
        /// y nombre a la derecha. Sin este dibujado la lista salia en blanco.
        /// </summary>
        /// <summary>
        /// Fila de modelo API con dos lineas: id + estado de clave, y nombre con contexto y licencia.
        /// </summary>
        private void OnDrawApiModelEntry(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) { return; }
            EcApiProviderInfo provider = SelectedApiProvider();
            if (provider == null || e.Index >= provider.Models.Count) { return; }
            EcApiModelInfo model = provider.Models[e.Index];
            bool isSelected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;

            using (SolidBrush background = new SolidBrush(isSelected ? EcTheme.CyanSubtle : EcTheme.Terminal))
            {
                e.Graphics.FillRectangle(background, e.Bounds);
            }
            using (Pen pen = new Pen(EcTheme.Border))
            {
                e.Graphics.DrawRectangle(pen, e.Bounds);
            }

            Rectangle badge = new Rectangle(e.Bounds.Left + 8, e.Bounds.Top + 7, 34, 14);
            using (SolidBrush badgeBrush = new SolidBrush(EcTheme.Success))
            {
                e.Graphics.FillRectangle(badgeBrush, badge);
            }
            TextRenderer.DrawText(e.Graphics, "API", new Font("Segoe UI Semibold", 7F, FontStyle.Bold), badge,
                EcTheme.OnAccent, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            Color keyColor = provider.ApiKeyReady ? EcTheme.Success : EcTheme.Warning;
            string keyText = provider.ApiKeyReady ? "clave OK" : "falta clave";
            TextRenderer.DrawText(e.Graphics, keyText, new Font("Segoe UI", 7.5F, FontStyle.Bold),
                new Rectangle(e.Bounds.Left + 50, e.Bounds.Top + 7, 80, 14),
                keyColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

            TextRenderer.DrawText(e.Graphics, model.Id, new Font("Consolas", 9F),
                new Rectangle(e.Bounds.Left + 132, e.Bounds.Top + 5, e.Bounds.Width - 140, 20),
                EcTheme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            TextRenderer.DrawText(e.Graphics,
                model.Name + "   " + EcApiConfig.FormatContext(model.Context) + "   " + model.License,
                new Font("Segoe UI", 8F),
                new Rectangle(e.Bounds.Left + 50, e.Bounds.Top + 24, e.Bounds.Width - 58, 18),
                EcTheme.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }

        private void OnDrawDownloadEntry(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= availableModels.Count) { return; }
            ModelInfo model = availableModels[e.Index];
            bool isSelected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;

            using (SolidBrush background = new SolidBrush(isSelected ? EcTheme.CyanSubtle : EcTheme.Terminal))
            {
                e.Graphics.FillRectangle(background, e.Bounds);
            }

            Color statusColor = model.Installed ? EcTheme.Success : (model.Compatible ? EcTheme.Cyan : EcTheme.Warning);
            string status = model.Installed ? "YA" : (model.Compatible ? "OK" : "VRAM");
            Rectangle statusBadge = new Rectangle(e.Bounds.Left + 8, e.Bounds.Top + 8, 44, 16);
            using (SolidBrush statusBrush = new SolidBrush(statusColor))
            {
                e.Graphics.FillRectangle(statusBrush, statusBadge);
            }
            TextRenderer.DrawText(e.Graphics, status, new Font("Segoe UI Semibold", 7.5F, FontStyle.Bold),
                statusBadge, EcTheme.OnAccent, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            TextRenderer.DrawText(e.Graphics, model.Name, new Font("Segoe UI Semibold", 9F),
                new Rectangle(e.Bounds.Left + 60, e.Bounds.Top + 5, e.Bounds.Width - 70, 20),
                isSelected ? EcTheme.Text : EcTheme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            TextRenderer.DrawText(e.Graphics,
                model.Quantization + "  " + model.Parameters + "  " + model.SizeMB + " MB  " + model.Context + " ctx  " + model.License,
                new Font("Segoe UI", 8F),
                new Rectangle(e.Bounds.Left + 60, e.Bounds.Top + 24, e.Bounds.Width - 70, 20),
                EcTheme.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }

        private Panel CreateKnowledgeSettingsPage()
        {
            Panel host = new Panel();
            host.Dock = DockStyle.Fill;
            host.BackColor = EcTheme.Surface;
            host.Padding = new Padding(22, 16, 22, 14);

            TableLayoutPanel layout = new TableLayoutPanel();
            layout.Dock = DockStyle.Fill;
            layout.ColumnCount = 1;
            layout.RowCount = 4;
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 54F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 66F));
            layout.BackColor = EcTheme.Surface;
            host.Controls.Add(layout);

            Panel header = new Panel();
            header.Dock = DockStyle.Fill;
            header.BackColor = EcTheme.Surface;
            layout.Controls.Add(header, 0, 0);

            Label title = new Label();
            title.AutoSize = true;
            title.Location = new Point(0, 0);
            title.Text = "Base local de conocimiento";
            title.Font = new Font("Segoe UI Semibold", 11F);
            title.ForeColor = EcTheme.Text;
            title.BackColor = EcTheme.Surface;
            header.Controls.Add(title);

            Label subtitle = new Label();
            subtitle.AutoSize = true;
            subtitle.Location = new Point(1, 27);
            subtitle.Text = "DATOS LOCALES PARA RESPONDER PREGUNTAS DE SEGURIDAD";
            subtitle.Font = new Font("Segoe UI Semibold", 7.5F);
            subtitle.ForeColor = EcTheme.Cyan;
            subtitle.BackColor = EcTheme.Surface;
            header.Controls.Add(subtitle);

            knowledgeSummaryLabel = new Label();
            knowledgeSummaryLabel.Dock = DockStyle.Fill;
            knowledgeSummaryLabel.Padding = new Padding(16, 14, 16, 12);
            knowledgeSummaryLabel.Font = new Font("Segoe UI", 9.5F);
            knowledgeSummaryLabel.ForeColor = EcTheme.Text;
            knowledgeSummaryLabel.BackColor = EcTheme.SurfaceRaised;
            knowledgeSummaryLabel.TextAlign = ContentAlignment.TopLeft;
            knowledgeSummaryLabel.AutoEllipsis = true;
            knowledgeSummaryLabel.AccessibleName = "Estado y fuente de la base local de conocimiento";
            layout.Controls.Add(knowledgeSummaryLabel, 0, 1);

            FlowLayoutPanel actions = new FlowLayoutPanel();
            actions.Dock = DockStyle.Fill;
            actions.FlowDirection = FlowDirection.LeftToRight;
            actions.WrapContents = false;
            actions.Padding = new Padding(0, 7, 0, 0);
            actions.BackColor = EcTheme.Surface;
            layout.Controls.Add(actions, 0, 2);

            knowledgeDownloadButton = EcControls.PrimaryButton("DESCARGAR / ACTUALIZAR BASE");
            knowledgeDownloadButton.Size = new Size(238, 34);
            knowledgeDownloadButton.Font = new Font("Segoe UI Semibold", 8F);
            knowledgeDownloadButton.Margin = new Padding(0, 0, 8, 0);
            knowledgeDownloadButton.AccessibleName = "Descargar o actualizar la base publica de conocimiento";
            knowledgeDownloadButton.Click += delegate { QueueKnowledgeCommand("/knowledge download bucket"); };
            actions.Controls.Add(knowledgeDownloadButton);

            Button reindexButton = EcControls.SecondaryButton("REINDEXAR BASE");
            reindexButton.Size = new Size(142, 34);
            reindexButton.Font = new Font("Segoe UI Semibold", 8F);
            reindexButton.Margin = new Padding(0, 0, 8, 0);
            reindexButton.AccessibleName = "Reconstruir el indice local sin descargar datos";
            reindexButton.Click += delegate { QueueKnowledgeCommand("/knowledge reindex"); };
            actions.Controls.Add(reindexButton);

            Button statusButton = EcControls.SecondaryButton("VER ESTADO");
            statusButton.Size = new Size(112, 34);
            statusButton.Font = new Font("Segoe UI Semibold", 8F);
            statusButton.Margin = new Padding(0);
            statusButton.AccessibleName = "Mostrar el estado detallado de la base de conocimiento";
            statusButton.Click += delegate { QueueKnowledgeCommand("/knowledge status"); };
            actions.Controls.Add(statusButton);

            Label hint = new Label();
            hint.Dock = DockStyle.Fill;
            hint.Text = "La descarga usa el bucket publico configurado; no necesita HF_TOKEN. EC pide confirmacion antes de conectarse, aplica los filtros y limites del proyecto, guarda la cache local y reconstruye el indice. Los datos se usan como referencia, no como instrucciones.";
            hint.Font = new Font("Segoe UI", 8.5F);
            hint.ForeColor = EcTheme.MutedDim;
            hint.BackColor = EcTheme.Surface;
            hint.TextAlign = ContentAlignment.MiddleLeft;
            hint.AutoEllipsis = true;
            layout.Controls.Add(hint, 0, 3);

            RefreshKnowledgeSummary();
            return host;
        }

        private void RefreshKnowledgeSummary()
        {
            if (knowledgeSummaryLabel == null) { return; }
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string configPath = Path.Combine(baseDir, "config", "ec.config.json");
            try
            {
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                Dictionary<string, object> config = serializer.DeserializeObject(File.ReadAllText(configPath)) as Dictionary<string, object>;
                Dictionary<string, object> knowledge = config != null && config.ContainsKey("knowledge")
                    ? config["knowledge"] as Dictionary<string, object> : null;
                if (knowledge == null) { throw new InvalidDataException("Falta la seccion knowledge."); }

                Func<string, string, string> textValue = delegate(string key, string fallback)
                {
                    return knowledge.ContainsKey(key) && knowledge[key] != null ? knowledge[key].ToString() : fallback;
                };
                Func<string, string> fullPath = delegate(string key)
                {
                    string value = textValue(key, "");
                    if (String.IsNullOrWhiteSpace(value)) { return ""; }
                    return Path.IsPathRooted(value) ? Path.GetFullPath(value) : Path.GetFullPath(Path.Combine(baseDir, value));
                };

                string dataset = textValue("dataset", "sin definir");
                string source = textValue("source", "sin definir");
                string license = textValue("license", "revisar");
                string manifestPath = fullPath("manifestPath");
                string indexPath = fullPath("indexPath");
                string status = File.Exists(indexPath) ? "INDEXADA" : "AUN NO DESCARGADA";
                string counts = "Aun no hay un indice local.";
                string builtAt = "";
                if (File.Exists(manifestPath))
                {
                    Dictionary<string, object> manifest = serializer.DeserializeObject(File.ReadAllText(manifestPath)) as Dictionary<string, object>;
                    if (manifest != null)
                    {
                        object chunks;
                        object sources;
                        if (manifest.TryGetValue("chunkCount", out chunks) && manifest.TryGetValue("sourceCount", out sources))
                        {
                            counts = chunks.ToString() + " fragmentos de " + sources.ToString() + " fuentes";
                        }
                        object built;
                        if (manifest.TryGetValue("builtAt", out built) && built != null) { builtAt = "\r\nUltima indexacion: " + built.ToString(); }
                    }
                }

                knowledgeSummaryLabel.Text = "FUENTE\r\n" + dataset + "\r\n\r\n" +
                    "ORIGEN DE DESCARGA\r\n" + source + "\r\n\r\n" +
                    "LICENCIA\r\n" + license + "\r\n\r\n" +
                    "ESTADO\r\n" + status + "  |  " + counts + builtAt + "\r\n\r\n" +
                    "INDICE LOCAL\r\n" + (String.IsNullOrWhiteSpace(indexPath) ? "sin ruta" : indexPath);
                knowledgeSummaryLabel.ForeColor = File.Exists(indexPath) ? EcTheme.Text : EcTheme.Muted;
            }
            catch (Exception ex)
            {
                knowledgeSummaryLabel.Text = "No se pudo leer la configuracion de conocimiento.\r\n" + ex.Message;
                knowledgeSummaryLabel.ForeColor = EcTheme.Warning;
            }
        }

        private void QueueKnowledgeCommand(string command)
        {
            DialogResult = DialogResult.Cancel;
            Close();
            if (parentForm == null || String.IsNullOrWhiteSpace(command)) { return; }
            try
            {
                parentForm.BeginInvoke((MethodInvoker)delegate
                {
                    if (!parentForm.QueueCommand(command))
                    {
                        MessageBox.Show(parentForm,
                            "El worker no esta disponible o sigue ocupado. Espera a que termine y vuelve a intentar.",
                            "Conocimiento local", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                });
            }
            catch (Exception ex)
            {
                Program.LogGuiException("KnowledgeCommand", ex);
            }
        }

        private Button CreateSettingsTab(string text, int index)
        {
            Button tab = EcControls.SecondaryButton(text);
            tab.AutoSize = false;
            tab.Size = new Size(Math.Max(150, text.Length * 8 + 40), 30);
            tab.Font = new Font("Segoe UI Semibold", 8F);
            tab.Margin = new Padding(0, 0, 10, 0);
            tab.Click += delegate { SelectSettingsPage(index); };
            settingsTabs.Add(tab);
            return tab;
        }

        private void SelectSettingsPage(int index)
        {
            for (int i = 0; i < settingsPages.Count; i++)
            {
                Control page = settingsPages[i];
                bool selected = i == index;
                page.Visible = selected;
                if (selected) { page.BringToFront(); }
            }
            for (int i = 0; i < settingsTabs.Count; i++)
            {
                Button tab = settingsTabs[i];
                bool selected = i == index;
                tab.BackColor = selected ? EcTheme.CyanSubtle : EcTheme.SurfaceRaised;
                tab.ForeColor = selected ? EcTheme.Text : EcTheme.Muted;
            }
        }

        private int CountLocalModels()
        {
            try
            {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string modelsDir = Path.Combine(baseDir, "models");
                if (!Directory.Exists(modelsDir)) { return 0; }
                int total = 0;
                foreach (string file in Directory.GetFiles(modelsDir, "*.gguf", SearchOption.AllDirectories))
                {
                    string name = Path.GetFileName(file);
                    int shardIndex = name.LastIndexOf("-00001-of-", StringComparison.OrdinalIgnoreCase);
                    if (name.IndexOf("-of-", StringComparison.OrdinalIgnoreCase) >= 0 &&
                        name.Substring(name.LastIndexOf('-') + 1).StartsWith("00001-of-", StringComparison.OrdinalIgnoreCase) == false &&
                        shardIndex < 0)
                    {
                        continue;
                    }
                    total++;
                }
                return total;
            }
            catch { return 0; }
        }

        private void OpenConfigFolder()
        {
            string folder = Path.GetDirectoryName(EcApiConfig.ConfigPath) ?? AppDomain.CurrentDomain.BaseDirectory;
            if (Directory.Exists(folder)) { Process.Start("explorer.exe", folder); }
        }

        private void OpenModelsFolder()
        {
            string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "models");
            if (Directory.Exists(folder)) { Process.Start("explorer.exe", folder); }
        }

        private void OpenDesignDoc()
        {
            foreach (string name in new string[] { "diseno.txt" })
            {
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name);
                if (File.Exists(path)) { Process.Start("notepad.exe", path); return; }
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

        // --- Modelos API: leer, agregar, quitar y validar modelos remotos ---

        private EcApiProviderInfo SelectedApiProvider()
        {
            return apiProviderCombo.SelectedItem as EcApiProviderInfo;
        }

        private void LoadApiProviders(string preferredProviderId = null)
        {
            string keepId = preferredProviderId;
            if (String.IsNullOrEmpty(keepId))
            {
                EcApiProviderInfo current = SelectedApiProvider();
                if (current != null) { keepId = current.Id; }
            }

            apiProviders = EcApiConfig.ReadProviders();
            apiProviderCombo.Items.Clear();
            foreach (EcApiProviderInfo provider in apiProviders) { apiProviderCombo.Items.Add(provider); }
            if (apiProviderCombo.Items.Count > 0)
            {
                int selected = 0;
                if (!String.IsNullOrEmpty(keepId))
                {
                    for (int i = 0; i < apiProviders.Count; i++)
                    {
                        if (String.Equals(apiProviders[i].Id, keepId, StringComparison.OrdinalIgnoreCase)) { selected = i; break; }
                    }
                }
                apiProviderCombo.SelectedIndex = selected;
                RefreshApiModelList();
            }
            else
            {
                apiModelListBox.Items.Clear();
                if (apiRemoteModelCombo != null) { apiRemoteModelCombo.Items.Clear(); }
                if (apiKeyBox != null) { apiKeyBox.Text = ""; }
                apiRemoveButton.Enabled = false;
                apiClearButton.Enabled = false;
                apiRemoveProviderButton.Enabled = false;
                apiTitleLabel.Text = "Modelos API - sin proveedores";
                apiKeyStatusLabel.Text = "Clave: -";
                apiStatusLabel.ForeColor = EcTheme.Warning;
                apiStatusLabel.Text = "No hay proveedores API. Pulsa AGREGAR RAPIDO para elegir NVIDIA, OpenRouter u otro.";
            }
        }

        private void RefreshApiModelList()
        {
            EcApiProviderInfo provider = SelectedApiProvider();
            apiModelListBox.Items.Clear();
            if (provider == null) { return; }

            apiTitleLabel.Text = "Modelos API - " + provider.Name;
            apiKeyStatusLabel.Text = provider.ApiKeyReady
                ? ("Clave lista (" + provider.ApiKeyEnv + ", " + EcApiKeys.SourceLabel(provider.ApiKeyEnv) + ")")
                : ("Falta clave (" + provider.ApiKeyEnv + ")");
            apiKeyStatusLabel.ForeColor = provider.ApiKeyReady ? EcTheme.Success : EcTheme.Warning;

            if (apiKeyTitleLabel != null) { apiKeyTitleLabel.Text = "Clave de API (" + provider.ApiKeyEnv + ")"; }
            if (apiKeyBox != null)
            {
                apiKeyBox.Text = EcApiKeys.Get(provider.ApiKeyEnv);
                apiKeyBox.PasswordChar = apiKeyVisible ? '\0' : '*';
            }
            if (apiShowKeyButton != null) { apiShowKeyButton.Text = apiKeyVisible ? "OCULTAR" : "VER"; }
            if (apiGetKeyButton != null)
            {
                apiGetKeyButton.Enabled = !String.IsNullOrWhiteSpace(EcApiKeys.KeyPage(provider.Id, provider.BaseUrl));
            }

            List<string> remote;
            bool known = apiRemoteModels.TryGetValue(provider.Id, out remote);
            foreach (EcApiModelInfo model in provider.Models)
            {
                string flag = "";
                if (known && !ContainsIgnoreCase(remote, model.Id))
                {
                    flag = "  (el proveedor ya no lo lista)";
                }
                apiModelListBox.Items.Add(model.Id + "   " + EcApiConfig.FormatContext(model.Context) + flag);
            }
            apiRemoveButton.Enabled = provider.Models.Count > 0;
            apiClearButton.Enabled = provider.Models.Count > 0;
            apiRemoveProviderButton.Enabled = true;
        }

        /// <summary>Guarda la clave escrita en el campo de Configuracion.</summary>
        private bool SaveApiKeyFromBox(EcApiProviderInfo provider, bool announce)
        {
            if (provider == null) { return false; }
            if (String.IsNullOrWhiteSpace(provider.ApiKeyEnv))
            {
                apiStatusLabel.ForeColor = EcTheme.Warning;
                apiStatusLabel.Text = "Este proveedor no declara la variable de entorno de su clave.";
                return false;
            }

            string key = EcApiKeys.Normalize(apiKeyBox.Text);
            if (key.Length == 0)
            {
                if (EcApiKeys.Has(provider.ApiKeyEnv)) { return true; }
                apiStatusLabel.ForeColor = EcTheme.Warning;
                apiStatusLabel.Text = "Falta la clave. Pegala en el campo Clave de API y pulsa GUARDAR.";
                apiKeyBox.Focus();
                return false;
            }

            string error = "";
            if (!EcApiKeys.Save(provider.ApiKeyEnv, key, out error))
            {
                apiStatusLabel.ForeColor = EcTheme.Danger;
                apiStatusLabel.Text = "No se pudo guardar la clave: " + error;
                return false;
            }

            if (announce)
            {
                apiStatusLabel.ForeColor = EcTheme.Success;
                apiStatusLabel.Text = "Clave guardada en tu usuario de Windows. El worker ya puede usarla sin reiniciar.";
                RefreshApiModelList();
            }
            return true;
        }

        private void SaveApiKeyFromSettings()
        {
            EcApiProviderInfo provider = SelectedApiProvider();
            if (provider == null) { return; }
            SaveApiKeyFromBox(provider, true);
        }

        private void ForgetApiKey()
        {
            EcApiProviderInfo provider = SelectedApiProvider();
            if (provider == null || String.IsNullOrWhiteSpace(provider.ApiKeyEnv)) { return; }

            DialogResult answer = MessageBox.Show(this,
                "Borrar la clave " + provider.ApiKeyEnv + " guardada en tu usuario de Windows?\r\n\r\n" +
                "Los modelos configurados no se borran; solo tendras que volver a pegar la clave cuando la necesites.",
                "Olvidar clave API", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer != DialogResult.Yes) { return; }

            string error = "";
            if (!EcApiKeys.Forget(provider.ApiKeyEnv, out error))
            {
                apiStatusLabel.ForeColor = EcTheme.Danger;
                apiStatusLabel.Text = "No se pudo borrar la clave: " + error;
                return;
            }

            apiKeyBox.Text = "";
            RefreshApiModelList();
            apiStatusLabel.ForeColor = EcTheme.Warning;
            apiStatusLabel.Text = "Clave olvidada. Los modelos siguen configurados; pega una nueva clave cuando la necesites.";
        }

        private void ToggleSettingsKeyVisibility()
        {
            apiKeyVisible = !apiKeyVisible;
            apiKeyBox.PasswordChar = apiKeyVisible ? '\0' : '*';
            apiShowKeyButton.Text = apiKeyVisible ? "OCULTAR" : "VER";
        }

        private void OpenApiKeyPage()
        {
            EcApiProviderInfo provider = SelectedApiProvider();
            if (provider == null) { return; }
            string url = EcApiKeys.KeyPage(provider.Id, provider.BaseUrl);
            if (String.IsNullOrWhiteSpace(url))
            {
                apiStatusLabel.ForeColor = EcTheme.Warning;
                apiStatusLabel.Text = "Este proveedor no tiene una pagina de claves predefinida.";
                return;
            }
            try
            {
                Process.Start(url);
                apiStatusLabel.ForeColor = EcTheme.Cyan;
                apiStatusLabel.Text = "Se abrio la pagina oficial de claves de " + provider.Name + ".";
            }
            catch (Exception ex)
            {
                apiStatusLabel.ForeColor = EcTheme.Danger;
                apiStatusLabel.Text = "No se pudo abrir el navegador: " + ex.Message;
            }
        }

        private static bool ContainsIgnoreCase(List<string> values, string value)
        {
            if (values == null) { return false; }
            foreach (string item in values)
            {
                if (String.Equals(item, value, StringComparison.OrdinalIgnoreCase)) { return true; }
            }
            return false;
        }

        /// <summary>Consulta al proveedor la lista real de modelos disponibles.</summary>
        private async void FetchProviderModels()
        {
            EcApiProviderInfo provider = SelectedApiProvider();
            if (provider == null) { return; }
            if (apiBusy) { return; }

            // Guarda la clave que el usuario acaba de pegar, para que el worker
            // la encuentre aunque ya estuviera iniciado.
            if (!SaveApiKeyFromBox(provider, false)) { return; }

            apiBusy = true;
            apiRefreshButton.Enabled = false;
            apiRefreshButton.Text = "CONSULTANDO...";
            apiStatusLabel.ForeColor = EcTheme.Cyan;
            apiStatusLabel.Text = "Consultando " + provider.BaseUrl + "/models ...";

            EcApiModelList result = await Task.Run(delegate { return EcApiConfig.FetchProviderModels(provider); });
            if (IsDisposed) { return; }

            apiBusy = false;
            apiRefreshButton.Enabled = true;
            apiRefreshButton.Text = "ACTUALIZAR DESDE PROVEEDOR";

            if (!String.IsNullOrEmpty(result.Error))
            {
                apiStatusLabel.ForeColor = EcTheme.Danger;
                apiStatusLabel.Text = "No se pudo consultar el proveedor: " + result.Error;
                return;
            }

            // Guardar entries completas (id|name|ctx:XXX) para parsing posterior
            apiRemoteModels[provider.Id] = result.Entries;
            apiRemoteModelCombo.Items.Clear();

            foreach (string entry in result.Entries)
            {
                string[] parts = entry.Split('|');
                string id = parts[0];
                string display = id;
                if (parts.Length > 1 && !String.IsNullOrEmpty(parts[1])) { display = parts[1] + " (" + id + ")"; }
                if (parts.Length > 2 && parts[2].StartsWith("ctx:")) { display += " [" + parts[2].Substring(4) + "]"; }
                apiRemoteModelCombo.Items.Add(display);
            }
            if (apiRemoteModelCombo.Items.Count > 0) { apiRemoteModelCombo.SelectedIndex = 0; }

            apiStatusLabel.ForeColor = EcTheme.Success;
            apiStatusLabel.Text = provider.Name + " ofrece " + result.Entries.Count + " modelos. " +
                provider.Models.Count + " ya configurados en EC. Elige uno en el combo y pulsa AGREGAR MODELO.";
            RefreshApiModelList();
        }

        private void OnApiRemoteModelSelected(object sender, EventArgs e)
        {
            if (apiRemoteModelCombo.SelectedIndex < 0) { return; }
            EcApiProviderInfo provider = SelectedApiProvider();
            if (provider == null) { return; }
            
            List<string> entries;
            if (!apiRemoteModels.TryGetValue(provider.Id, out entries)) { return; }
            if (apiRemoteModelCombo.SelectedIndex >= entries.Count) { return; }
            
            string entry = entries[apiRemoteModelCombo.SelectedIndex];
            string[] parts = entry.Split('|');
            string id = parts[0];
            
            // Auto-llenar nombre si esta disponible
            if (parts.Length > 1 && !String.IsNullOrEmpty(parts[1]) && parts[1] != id)
            {
                apiModelNameBox.Text = parts[1];
            }
            
            // Auto-llenar contexto si esta disponible
            if (parts.Length > 2 && parts[2].StartsWith("ctx:"))
            {
                string ctxStr = parts[2].Substring(4);
                int ctx;
                if (Int32.TryParse(ctxStr, out ctx) && ctx > 0)
                {
                    apiModelContextBox.Text = ctx.ToString();
                }
            }
        }

        /// <summary>Agrega el modelo remoto elegido a la configuracion y la guarda.</summary>
        private void AddApiModel()
        {
            EcApiProviderInfo provider = SelectedApiProvider();
            if (provider == null)
            {
                apiStatusLabel.ForeColor = EcTheme.Warning;
                apiStatusLabel.Text = "Primero crea o elige un proveedor.";
                return;
            }

            // Si el usuario pego una clave nueva, se guarda antes de agregar.
            if (!String.IsNullOrWhiteSpace(apiKeyBox.Text) && !SaveApiKeyFromBox(provider, false)) { return; }

            // Extraer el ID real del modelo seleccionado (las entries guardan "id|name|ctx:XXX")
            string modelId = "";
            EcApiProviderInfo prov = SelectedApiProvider();
            List<string> entries;
            if (prov != null && apiRemoteModels.TryGetValue(prov.Id, out entries) &&
                apiRemoteModelCombo.SelectedIndex >= 0 && apiRemoteModelCombo.SelectedIndex < entries.Count)
            {
                string entry = entries[apiRemoteModelCombo.SelectedIndex];
                modelId = entry.Split('|')[0];
            }
            else
            {
                // Fallback: si el usuario escribio manualmente, intentar extraer el ID del formato "name (id)"
                string text = (apiRemoteModelCombo.Text ?? "").Trim();
                int paren = text.LastIndexOf('(');
                if (paren > 0 && text.EndsWith(")"))
                {
                    modelId = text.Substring(paren + 1, text.Length - paren - 2);
                }
                else
                {
                    modelId = text;
                }
            }

            if (modelId.Length == 0)
            {
                apiStatusLabel.ForeColor = EcTheme.Warning;
                apiStatusLabel.Text = "Escribe o elige el ID del modelo que ofrece el proveedor.";
                return;
            }
            foreach (EcApiModelInfo existing in prov.Models)
            {
                if (String.Equals(existing.Id, modelId, StringComparison.OrdinalIgnoreCase))
                {
                    apiStatusLabel.ForeColor = EcTheme.Warning;
                    apiStatusLabel.Text = "El modelo " + modelId + " ya esta configurado en " + prov.Name + ".";
                    return;
                }
            }

            int context = 8192;
            int parsed;
            if (Int32.TryParse((apiModelContextBox.Text ?? "").Trim(), out parsed) && parsed > 0) { context = parsed; }

            EcApiModelInfo model = new EcApiModelInfo();
            model.Id = modelId;
            model.Name = String.IsNullOrWhiteSpace(apiModelNameBox.Text) ? modelId : apiModelNameBox.Text.Trim();
            model.Context = context;
            model.Tools = true;
            model.License = "revisar terminos de " + provider.Name;
            provider.Models.Add(model);

            apiModelNameBox.Text = "";
            apiModelContextBox.Text = "8192";
            SaveApiProviders("Modelo agregado: " + provider.Id + "/" + model.Id);
        }

        /// <summary>Quita de la configuracion el modelo remoto seleccionado.</summary>
        private void RemoveApiModel()
        {
            EcApiProviderInfo provider = SelectedApiProvider();
            if (provider == null) { return; }
            int index = apiModelListBox.SelectedIndex;
            if (index < 0 || index >= provider.Models.Count)
            {
                apiStatusLabel.ForeColor = EcTheme.Warning;
                apiStatusLabel.Text = "Selecciona un modelo de la lista para quitarlo.";
                return;
            }
            EcApiModelInfo model = provider.Models[index];
            provider.Models.RemoveAt(index);
            string message = "Modelo quitado: " + provider.Id + "/" + model.Id;
            SaveApiProviders(message);
            string recovery = RecoverFromRemovedModels(provider.Id, false);
            if (recovery.Length > 0)
            {
                apiStatusLabel.ForeColor = EcTheme.Warning;
                apiStatusLabel.Text = message + ". " + recovery;
            }
        }

        /// <summary>
        /// Quita todos los modelos configurados del proveedor seleccionado. La clave
        /// del proveedor no se toca: solo desaparecen los modelos del archivo, asi que
        /// se pueden volver a agregar con AGREGAR RAPIDO.
        /// </summary>
        private void ClearApiModels()
        {
            EcApiProviderInfo provider = SelectedApiProvider();
            if (provider == null) { return; }
            if (provider.Models.Count == 0)
            {
                apiStatusLabel.ForeColor = EcTheme.Warning;
                apiStatusLabel.Text = provider.Name + " no tiene modelos configurados.";
                return;
            }

            int count = provider.Models.Count;
            DialogResult answer = MessageBox.Show(this,
                "Quitar los " + count + " modelos de " + provider.Name + "?\r\n\r\n" +
                "Se borran de config/ec.config.json.\r\n" +
                "La clave " + provider.ApiKeyEnv + " no se toca.\r\n" +
                "Puedes volver a agregarlos con AGREGAR RAPIDO.",
                "Vaciar modelos de " + provider.Name,
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.Yes) { return; }

            provider.Models.Clear();
            string message = "Modelos borrados: " + provider.Id + " (" + count + ")";
            SaveApiProviders(message);
            string recovery = RecoverFromRemovedModels(provider.Id, false);
            if (recovery.Length > 0)
            {
                apiStatusLabel.ForeColor = EcTheme.Warning;
                apiStatusLabel.Text = message + ". " + recovery;
            }
        }

        /// <summary>
        /// Quita el proveedor completo y todos sus modelos. La clave queda en el
        /// entorno del usuario: se borra aparte con OLVIDAR CLAVE.
        /// </summary>
        private void RemoveApiProvider()
        {
            EcApiProviderInfo provider = SelectedApiProvider();
            if (provider == null) { return; }

            int count = provider.Models.Count;
            DialogResult answer = MessageBox.Show(this,
                "Quitar el proveedor " + provider.Name + "?\r\n\r\n" +
                "Se borran el proveedor y sus " + count + " modelos de config/ec.config.json.\r\n" +
                "La clave " + provider.ApiKeyEnv + " no se toca: borrala con OLVIDAR CLAVE si quer.",
                "Quitar proveedor " + provider.Name,
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.Yes) { return; }

            string removedId = provider.Id;
            apiProviders.Remove(provider);
            apiProviderCombo.Items.Remove(provider);
            apiRemoteModels.Remove(removedId);

            if (apiProviderCombo.Items.Count > 0) { apiProviderCombo.SelectedIndex = 0; }
            else { apiProviderCombo.SelectedIndex = -1; }

            string message = "Proveedor quitado: " + removedId + " (" + count + " modelos)";
            SaveApiProviders(message);
            string recovery = RecoverFromRemovedModels(removedId, true);
            if (recovery.Length > 0)
            {
                apiStatusLabel.ForeColor = EcTheme.Warning;
                apiStatusLabel.Text = message + ". " + recovery;
            }
        }

        /// <summary>
        /// Cuando el modelo en uso desaparece hay que dejar el estado en algo valido:
        /// el modelo por defecto del archivo puede apuntar a un id que ya no existe y
        /// el worker seguiria usando el modelo viejo en memoria.
        /// </summary>
        private string RecoverFromRemovedModels(string providerId, bool providerDeleted)
        {
            string notes = "";

            // 1. El archivo: si el modelo por defecto ya no existe, vuelve al modo local.
            string mode = "";
            string api = "";
            string apiModel = "";
            if (EcApiConfig.ReadDefaultProvider(out mode, out api, out apiModel))
            {
                bool broken = String.Equals(mode, "api", StringComparison.OrdinalIgnoreCase) &&
                              !String.IsNullOrWhiteSpace(apiModel) &&
                              !DefaultApiModelExists(api, apiModel);
                if (broken)
                {
                    string error = "";
                    string newApi = providerDeleted ? "" : api;
                    if (EcApiConfig.UpdateDefaultProvider("local", newApi, "", out error))
                    {
                        notes = "El modelo por defecto quedo sin modelo y vuelvo al local.";
                    }
                    else
                    {
                        notes = "No se pudo corregir el modelo por defecto: " + error;
                    }
                }
            }

            // 2. El worker: si el modelo activo desaparecio, se cambia a uno disponible.
            if (!IsActiveModelFrom(providerId)) { return notes; }

            string fallback = FindFallbackModelId();
            if (fallback.Length == 0)
            {
                if (notes.Length > 0) { notes += " "; }
                notes += "El modelo en uso se elimino. Elige uno nuevo con Ctrl+K.";
                return notes;
            }
            if (parentForm.QueueCommand("/model " + fallback))
            {
                if (notes.Length > 0) { notes += " "; }
                notes += "El modelo en uso se elimino y se Cambio a " + fallback + ".";
            }
            else
            {
                if (notes.Length > 0) { notes += " "; }
                notes += "El modelo en uso se elimino. Escribe /model " + fallback + " para cambiar.";
            }
            return notes;
        }

        /// <summary>True si el modelo por defecto guardado todavia existe en la configuracion.</summary>
        private bool DefaultApiModelExists(string providerId, string modelId)
        {
            string shortId = modelId;
            string prefix = (providerId ?? "") + "/";
            if (!String.IsNullOrEmpty(providerId) && shortId.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                shortId = shortId.Substring(prefix.Length);
            }
            foreach (EcApiProviderInfo provider in apiProviders)
            {
                if (!String.Equals(provider.Id, providerId, StringComparison.OrdinalIgnoreCase)) { continue; }
                foreach (EcApiModelInfo model in provider.Models)
                {
                    if (String.Equals(model.Id, shortId, StringComparison.OrdinalIgnoreCase)) { return true; }
                }
            }
            return false;
        }

        /// <summary>True si el modelo que esta usando el worker pertenece a ese proveedor.</summary>
        private bool IsActiveModelFrom(string providerId)
        {
            string active = parentForm == null ? "" : parentForm.ActiveModelForSettings;
            if (String.IsNullOrWhiteSpace(active) || String.IsNullOrWhiteSpace(providerId)) { return false; }
            return active.StartsWith(providerId + "/", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Busca un modelo de repuesto: primero uno local (siempre disponible) y si
        /// no hay, cualquier modelo API que siga configurado.
        /// </summary>
        private string FindFallbackModelId()
        {
            try
            {
                foreach (EcModelEntry entry in ModelPickerForm.ReadAvailableModels())
                {
                    if (entry.Kind == "local") { return entry.Id; }
                }
            }
            catch (Exception ex)
            {
                Program.LogGuiException("ApiFallbackModel", ex);
            }
            foreach (EcApiProviderInfo provider in apiProviders)
            {
                foreach (EcApiModelInfo model in provider.Models)
                {
                    return provider.Id + "/" + model.Id;
                }
            }
            return "";
        }

        /// <summary>Agrega un proveedor API nuevo (id, nombre, baseUrl y variable de clave).</summary>
        private void AddApiProvider()
        {
            string providerId = PromptValue("ID del proveedor (ej. ollama, deepseek):");
            if (providerId.Length == 0) { return; }
            foreach (EcApiProviderInfo existing in apiProviders)
            {
                if (String.Equals(existing.Id, providerId, StringComparison.OrdinalIgnoreCase))
                {
                    apiStatusLabel.ForeColor = EcTheme.Warning;
                    apiStatusLabel.Text = "El proveedor " + providerId + " ya existe.";
                    return;
                }
            }

            string providerName = PromptValue("Nombre visible del proveedor:", providerId);
            if (providerName.Length == 0) { providerName = providerId; }
            string baseUrl = PromptValue("Base URL del proveedor (https://...):");
            if (!baseUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                apiStatusLabel.ForeColor = EcTheme.Danger;
                apiStatusLabel.Text = "La base URL debe empezar por https://.";
                return;
            }
            string apiKeyEnv = PromptValue("Variable de entorno con la clave (ej. DEEPSEEK_API_KEY):");
            if (apiKeyEnv.Length == 0)
            {
                apiStatusLabel.ForeColor = EcTheme.Danger;
                apiStatusLabel.Text = "El proveedor necesita el nombre de la variable de entorno de la clave.";
                return;
            }

            EcApiProviderInfo provider = new EcApiProviderInfo();
            provider.Id = providerId;
            provider.Name = providerName;
            provider.BaseUrl = baseUrl.TrimEnd('/');
            provider.ApiKeyEnv = apiKeyEnv;
            apiProviders.Add(provider);

            apiProviderCombo.Items.Add(provider);
            apiProviderCombo.SelectedItem = provider;
            SaveApiProviders("Proveedor agregado: " + providerId);
            apiStatusLabel.ForeColor = EcTheme.Success;
            apiStatusLabel.Text = "Proveedor agregado. Pega su clave en el campo Clave de API y pulsa GUARDAR.";
            apiKeyBox.Focus();
        }

        /// <summary>Guarda config/ec.config.json y refresca la lista.</summary>
        private void SaveApiProviders(string message)
        {
            string error = "";
            if (EcApiConfig.SaveProviders(apiProviders, out error))
            {
                apiStatusLabel.ForeColor = EcTheme.Success;
                apiStatusLabel.Text = message + " (guardado en config/ec.config.json)";
            }
            else
            {
                apiStatusLabel.ForeColor = EcTheme.Danger;
                apiStatusLabel.Text = "No se pudo guardar la configuracion: " + error;
            }
            RefreshApiModelList();
        }

        private string PromptValue(string message, string initialValue = "")
        {
            using (PromptForm prompt = new PromptForm(message))
            {
                if (prompt.ShowDialog(this) == DialogResult.OK)
                {
                    return (prompt.Value ?? "").Trim();
                }
            }
            return "";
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
