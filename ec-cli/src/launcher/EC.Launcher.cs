// EC.Launcher.cs - Lanzador nativo de EC CLI (Estalingrado Corp).
// Compila con csc.exe (incluido en Windows) -> ec.exe
// Abre la consola, fija UTF-8 (para acentos), busca scripts\Start-EC.ps1
// y ejecuta Windows PowerShell heredando la consola (Read-Host interactivo).

using System;
using System.Diagnostics;
using System.IO;
using System.Text;

[assembly: System.Reflection.AssemblyTitle("EC CLI")]
[assembly: System.Reflection.AssemblyDescription("Consola local de codigo y seguridad - Estalingrado Corp")]
[assembly: System.Reflection.AssemblyCompany("Estalingrado Corp")]
[assembly: System.Reflection.AssemblyProduct("EC CLI")]
[assembly: System.Reflection.AssemblyInformationalVersion("0.2.0")]
[assembly: System.Reflection.AssemblyVersion("0.2.0.0")]

namespace Estalingrado.EcCli
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            TrySetUtf8Console();
            TrySetTitle("EC CLI - Estalingrado Corp");

            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string script = Path.Combine(Path.Combine(baseDir, "scripts"), "Start-EC.ps1");

            if (!File.Exists(script))
            {
                Console.Error.WriteLine("[ERROR] No se encontro el lanzador: " + script);
                Console.Error.WriteLine("Ejecuta este archivo desde la carpeta ec-cli.");
                Pause();
                return 2;
            }

            string powershell = FindPowerShell();
            if (powershell == null)
            {
                Console.Error.WriteLine("[ERROR] No se encontro powershell.exe en el sistema.");
                Pause();
                return 3;
            }

            var psi = new ProcessStartInfo();
            psi.FileName = powershell;
            psi.Arguments = BuildArguments(script, args);
            psi.WorkingDirectory = baseDir;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = false;

            int exitCode;
            try
            {
                using (Process child = Process.Start(psi))
                {
                    child.WaitForExit();
                    exitCode = child.ExitCode;
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("[ERROR] No se pudo iniciar PowerShell: " + ex.Message);
                Pause();
                return 4;
            }

            // Si algo fallo al arrancar, dejamos la ventana abierta para leer el error.
            if (exitCode != 0)
            {
                Console.WriteLine();
                Console.WriteLine("[EC] El proceso termino con codigo " + exitCode + ".");
                Pause();
            }
            return exitCode;
        }

        private static string BuildArguments(string script, string[] args)
        {
            var sb = new StringBuilder();
            sb.Append("-NoProfile -ExecutionPolicy Bypass -File ");
            sb.Append(Quote(script));
            if (args != null)
            {
                foreach (string arg in args)
                {
                    sb.Append(' ');
                    sb.Append(Quote(arg));
                }
            }
            return sb.ToString();
        }

        private static string Quote(string value)
        {
            if (value == null) { return "\"\""; }
            if (value.Length > 0 && value.IndexOfAny(new[] { ' ', '\t', '"' }) < 0) { return value; }
            // Escapado compatible con la linea de comandos de Windows/PowerShell.
            var sb = new StringBuilder();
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

        private static string FindPowerShell()
        {
            string windir = Environment.GetEnvironmentVariable("SystemRoot") ?? @"C:\Windows";
            string candidate = Path.Combine(windir, @"System32\WindowsPowerShell\v1.0\powershell.exe");
            if (File.Exists(candidate)) { return candidate; }

            string path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            foreach (string dir in path.Split(Path.PathSeparator))
            {
                if (dir.Trim().Length == 0) { continue; }
                try
                {
                    string exe = Path.Combine(dir.Trim(), "powershell.exe");
                    if (File.Exists(exe)) { return exe; }
                }
                catch { }
            }
            return null;
        }

        private static void TrySetUtf8Console()
        {
            try
            {
                Console.OutputEncoding = new UTF8Encoding(false);
            }
            catch { }
        }

        private static void TrySetTitle(string title)
        {
            try { Console.Title = title; }
            catch { }
        }

        private static void Pause()
        {
            if (Console.IsInputRedirected || Console.IsOutputRedirected) { return; }
            try
            {
                Console.WriteLine();
                Console.Write("Presiona una tecla para cerrar...");
                Console.ReadKey(true);
                Console.WriteLine();
            }
            catch { }
        }
    }
}
