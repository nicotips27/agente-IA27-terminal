// EcApiConfigHarness.cs - Prueba real de la logica C# del catalogo de modelos API.
// Se compila y se ejecuta desde tests/Run-Tests.ps1 sobre una copia del config:
// asi el parcheo del modelo por defecto y el borrado masivo quedan verificados
// de verdad y no solo por lectura del fuente.
// Compatible con .NET Framework 4.x. Codigo ASCII puro, sin BOM, finales LF.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace Estalingrado.EcCli
{
    internal static class Program
    {
        internal static void LogGuiException(string source, Exception exception)
        {
            Console.WriteLine("LOG " + source + ": " + exception.Message);
        }
    }

    internal static class EcApiConfigHarness
    {
        private static int failures = 0;

        private static void Check(bool condition, string name)
        {
            if (condition) { Console.WriteLine("  PASS  " + name); }
            else { failures++; Console.WriteLine("  FAIL  " + name); }
        }

        public static int Main(string[] args)
        {
            if (args.Length < 1)
            {
                Console.WriteLine("  FAIL  El harness necesita la ruta del config original");
                return 1;
            }

            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string configDir = Path.Combine(baseDir, "config");
            Directory.CreateDirectory(configDir);
            string configPath = Path.Combine(configDir, "ec.config.json");

            string original = File.ReadAllText(args[0]);
            File.WriteAllText(configPath, original, new UTF8Encoding(false));

            // 1. Lectura del modelo por defecto.
            string mode = "";
            string api = "";
            string apiModel = "";
            Check(EcApiConfig.ReadDefaultProvider(out mode, out api, out apiModel), "La GUI lee el modelo por defecto del config");
            Check(mode == "api", "El modo por defecto se lee como api (leido: " + mode + ")");
            Check(api == "openrouter", "El proveedor por defecto se lee como openrouter (leido: " + api + ")");
            Check(apiModel == "minimax/minimax-m3.1-flash", "El modelo por defecto se lee completo (leido: " + apiModel + ")");

            // 2. Parcheo del modelo por defecto.
            string error = "";
            Check(EcApiConfig.UpdateDefaultProvider("local", "openrouter", "", out error), "La GUI puede corregir el modelo por defecto: " + error);
            string patched = File.ReadAllText(configPath);
            Check(patched.Contains("\"mode\": \"local\""), "El modo por defecto queda en local");
            Check(patched.Contains("\"apiModel\": \"\""), "El modelo por defecto queda vacio");
            Check(patched.Contains("\"api\": \"openrouter\""), "El proveedor por defecto se conserva");

            // 3. El resto del archivo no se toco.
            Dictionary<string, object> before = new JavaScriptSerializer().DeserializeObject(original) as Dictionary<string, object>;
            Dictionary<string, object> after = new JavaScriptSerializer().DeserializeObject(patched) as Dictionary<string, object>;
            Check(before != null && after != null, "El config corregido sigue siendo JSON valido");
            Check(before["apiProviders"].ToString() == after["apiProviders"].ToString(), "La seccion apiProviders quedo intacta");
            Check(before["knowledge"].ToString() == after["knowledge"].ToString(), "La seccion knowledge quedo intacta");
            Check(before["ui"].ToString() == after["ui"].ToString(), "La seccion ui quedo intacta");
            Check(before["generation"].ToString() == after["generation"].ToString(), "La seccion generation quedo intacta");
            Check(after.ContainsKey("provider"), "La seccion provider sigue presente en el archivo");

            // 4. Copia de seguridad e idempotencia.
            Check(File.Exists(configPath + ".bak"), "La correccion deja una copia .bak");
            Check(EcApiConfig.UpdateDefaultProvider("local", "openrouter", "", out error), "La correccion se puede repetir");
            Check(File.ReadAllText(configPath) == patched, "La correccion repetida no cambia el archivo");

            // 5. Borrado masivo de los modelos de un proveedor.
            List<EcApiProviderInfo> providers = EcApiConfig.ReadProviders();
            Check(providers.Count >= 2, "El config trae varios proveedores");
            EcApiProviderInfo nvidia = null;
            foreach (EcApiProviderInfo provider in providers)
            {
                if (provider.Id == "nvidia") { nvidia = provider; }
            }
            Check(nvidia != null, "Se encuentra el proveedor nvidia");
            if (nvidia != null)
            {
                int beforeCount = nvidia.Models.Count;
                Check(beforeCount > 0, "NVIDIA arranca con modelos (" + beforeCount + ")");
                nvidia.Models.Clear();
                Check(EcApiConfig.SaveProviders(providers, out error), "Se guardan los proveedores sin los modelos de NVIDIA: " + error);
                List<EcApiProviderInfo> reread = EcApiConfig.ReadProviders();
                int afterCount = 0;
                int openrouterModels = 0;
                foreach (EcApiProviderInfo provider in reread)
                {
                    if (provider.Id == "nvidia") { afterCount = provider.Models.Count; }
                    if (provider.Id == "openrouter") { openrouterModels = provider.Models.Count; }
                }
                Check(afterCount == 0, "NVIDIA queda con 0 modelos (leido: " + afterCount + ")");
                Check(openrouterModels > 0, "OpenRouter conserva sus modelos (" + openrouterModels + ")");
                Check(File.ReadAllText(configPath).Contains("\"apiProviders\""), "El archivo sigue teniendo apiProviders");
            }

            // 6. Borrado del proveedor completo.
            providers = EcApiConfig.ReadProviders();
            EcApiProviderInfo nvidiaAgain = null;
            foreach (EcApiProviderInfo provider in providers)
            {
                if (provider.Id == "nvidia") { nvidiaAgain = provider; }
            }
            if (nvidiaAgain != null)
            {
                providers.Remove(nvidiaAgain);
                Check(EcApiConfig.SaveProviders(providers, out error), "Se guarda el config sin el proveedor nvidia: " + error);
                List<EcApiProviderInfo> reread = EcApiConfig.ReadProviders();
                bool stillThere = false;
                foreach (EcApiProviderInfo provider in reread)
                {
                    if (provider.Id == "nvidia") { stillThere = true; }
                }
                Check(!stillThere, "El proveedor nvidia desaparece del config");
                Check(reread.Count >= 1, "Quedan los demas proveedores");
            }

            Console.WriteLine(failures == 0 ? "HARNESS OK" : "HARNESS FAIL: " + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
