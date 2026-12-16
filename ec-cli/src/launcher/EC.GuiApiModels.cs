// EC.GuiApiModels.cs - Catalogo de proveedores y modelos API desde config/ec.config.json.
// Permite leer, agregar, quitar y guardar modelos API, y consultar la lista real de
// modelos que ofrece cada proveedor (endpoint /models compatible con OpenAI).
// Compatible con .NET Framework 4.x. Codigo ASCII puro, sin BOM, finales LF.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace Estalingrado.EcCli
{
    /// <summary>Un modelo remoto declarado en config/ec.config.json.</summary>
    internal sealed class EcApiModelInfo
    {
        internal string Id = "";
        internal string Name = "";
        internal int Context = 0;
        internal bool Tools = true;
        internal string License = "";

        public override string ToString()
        {
            return String.IsNullOrEmpty(Name) ? Id : Name + "  (" + Id + ")";
        }
    }

    /// <summary>Un proveedor API declarado en config/ec.config.json.</summary>
    internal sealed class EcApiProviderInfo
    {
        internal string Id = "";
        internal string Name = "";
        internal string BaseUrl = "";
        internal string ApiKeyEnv = "";
        internal readonly List<EcApiModelInfo> Models = new List<EcApiModelInfo>();

        /// <summary>True si la clave del proveedor esta definida en el entorno.</summary>
        internal bool ApiKeyReady
        {
            get
            {
                return EcApiKeys.Has(ApiKeyEnv);
            }
        }

        public override string ToString()
        {
            return String.IsNullOrEmpty(Name) ? Id : Name + " (" + Id + ")";
        }
    }

    /// <summary>Resultado de consultar el catalogo de modelos de un proveedor.</summary>
    internal sealed class EcApiModelList
    {
        /// <summary>Entradas en formato "id|name|ctx:XXX" o solo "id"</summary>
        internal readonly List<string> Entries = new List<string>();
        
        /// <summary>Compatibilidad: lista solo de IDs</summary>
        internal List<string> Ids
        {
            get
            {
                List<string> ids = new List<string>();
                foreach (string entry in Entries)
                {
                    string id = entry.Split('|')[0];
                    ids.Add(id);
                }
                return ids;
            }
        }
        internal string Error = "";
    }

    /// <summary>
    /// Lectura y guardado de claves API. La clave se escribe en el entorno del
    /// usuario de Windows para que el worker la vea sin reiniciar la aplicacion.
    /// Nunca se guarda en el repositorio ni en config/ec.config.json.
    /// </summary>
    internal static class EcApiKeys
    {
        internal static string Normalize(string value)
        {
            if (String.IsNullOrWhiteSpace(value)) { return ""; }
            string key = value.Trim();
            if (key.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) { key = key.Substring(7).Trim(); }
            if (key.Length >= 2 && key[0] == '"' && key[key.Length - 1] == '"') { key = key.Substring(1, key.Length - 2).Trim(); }
            if (key.Length >= 2 && key[0] == '\'' && key[key.Length - 1] == '\'') { key = key.Substring(1, key.Length - 2).Trim(); }
            return key;
        }

        /// <summary>Busca la clave en el perfil del usuario, luego en la sesion y por ultimo en el equipo.</summary>
        internal static string Get(string envName)
        {
            if (String.IsNullOrWhiteSpace(envName)) { return ""; }
            string value = "";
            try { value = Environment.GetEnvironmentVariable(envName, EnvironmentVariableTarget.User); } catch { }
            if (!String.IsNullOrWhiteSpace(value)) { return value.Trim(); }
            try { value = Environment.GetEnvironmentVariable(envName); } catch { }
            if (!String.IsNullOrWhiteSpace(value)) { return value.Trim(); }
            try { value = Environment.GetEnvironmentVariable(envName, EnvironmentVariableTarget.Machine); } catch { }
            return String.IsNullOrWhiteSpace(value) ? "" : value.Trim();
        }

        internal static bool Has(string envName)
        {
            return Get(envName).Length > 0;
        }

        /// <summary>Guarda la clave en la sesion y en el perfil del usuario.</summary>
        internal static bool Save(string envName, string key, out string error)
        {
            error = "";
            string normalized = Normalize(key);
            if (String.IsNullOrWhiteSpace(envName)) { error = "Falta el nombre de la variable de entorno de la clave."; return false; }
            if (normalized.Length == 0) { error = "La clave esta vacia."; return false; }
            try
            {
                Environment.SetEnvironmentVariable(envName, normalized);
                Environment.SetEnvironmentVariable(envName, normalized, EnvironmentVariableTarget.User);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        /// <summary>Borra la clave de la sesion y del perfil del usuario.</summary>
        internal static bool Forget(string envName, out string error)
        {
            error = "";
            if (String.IsNullOrWhiteSpace(envName)) { error = "Falta el nombre de la variable de entorno de la clave."; return false; }
            try
            {
                Environment.SetEnvironmentVariable(envName, null);
                Environment.SetEnvironmentVariable(envName, null, EnvironmentVariableTarget.User);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        internal static string SourceLabel(string envName)
        {
            try
            {
                if (!String.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(envName, EnvironmentVariableTarget.User))) { return "usuario de Windows"; }
                if (!String.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(envName))) { return "esta sesion"; }
                if (!String.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(envName, EnvironmentVariableTarget.Machine))) { return "equipo"; }
            }
            catch { }
            return "sin definir";
        }

        /// <summary>Pagina oficial donde se genera o copia la clave del proveedor.</summary>
        internal static string KeyPage(string providerId, string baseUrl)
        {
            string id = (providerId ?? "").ToLowerInvariant();
            string url = (baseUrl ?? "").ToLowerInvariant();
            if (id.Contains("nvidia") || url.Contains("nvidia")) { return "https://build.nvidia.com/settings/api-keys"; }
            if (id.Contains("openrouter") || url.Contains("openrouter")) { return "https://openrouter.ai/keys"; }
            if (id.Contains("groq") || url.Contains("groq")) { return "https://console.groq.com/keys"; }
            if (id.Contains("openai") || url.Contains("api.openai.com")) { return "https://platform.openai.com/api-keys"; }
            if (id.Contains("deepseek") || url.Contains("deepseek")) { return "https://platform.deepseek.com/api_keys"; }
            if (id.Contains("mistral") || url.Contains("mistral")) { return "https://console.mistral.ai/api-keys"; }
            if (id.Contains("together") || url.Contains("together")) { return "https://api.together.xyz/settings/api-keys"; }
            return baseUrl ?? "";
        }
    }

    /// <summary>
    /// Lectura y escritura de config/ec.config.json (solo la seccion apiProviders)
    /// y consulta de los modelos que realmente ofrece cada proveedor.
    /// </summary>
    internal static class EcApiConfig
    {
        internal static string ConfigPath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config", "ec.config.json"); }
        }

        /// <summary>Lee los proveedores y sus modelos desde config/ec.config.json.</summary>
        internal static List<EcApiProviderInfo> ReadProviders()
        {
            List<EcApiProviderInfo> providers = new List<EcApiProviderInfo>();
            try
            {
                if (!File.Exists(ConfigPath)) { return providers; }
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                Dictionary<string, object> config = serializer.DeserializeObject(File.ReadAllText(ConfigPath)) as Dictionary<string, object>;
                if (config == null || !config.ContainsKey("apiProviders")) { return providers; }
                object[] entries = config["apiProviders"] as object[];
                if (entries == null) { return providers; }

                foreach (object raw in entries)
                {
                    Dictionary<string, object> entry = raw as Dictionary<string, object>;
                    if (entry == null) { continue; }
                    string providerId = entry.ContainsKey("id") ? entry["id"].ToString() : "";
                    if (String.IsNullOrWhiteSpace(providerId)) { continue; }

                    EcApiProviderInfo provider = new EcApiProviderInfo();
                    provider.Id = providerId;
                    provider.Name = entry.ContainsKey("name") ? entry["name"].ToString() : providerId;
                    provider.BaseUrl = entry.ContainsKey("baseUrl") ? entry["baseUrl"].ToString() : "";
                    provider.ApiKeyEnv = entry.ContainsKey("apiKeyEnv") ? entry["apiKeyEnv"].ToString() : "";

                    object[] models = entry.ContainsKey("models") ? entry["models"] as object[] : null;
                    if (models != null)
                    {
                        foreach (object rawModel in models)
                        {
                            Dictionary<string, object> model = rawModel as Dictionary<string, object>;
                            if (model == null || !model.ContainsKey("id")) { continue; }
                            string modelId = model["id"].ToString();
                            if (String.IsNullOrWhiteSpace(modelId)) { continue; }
                            EcApiModelInfo info = new EcApiModelInfo();
                            info.Id = modelId;
                            info.Name = model.ContainsKey("name") ? model["name"].ToString() : modelId;
                            int context = 0;
                            if (model.ContainsKey("context")) { int.TryParse(model["context"].ToString(), out context); }
                            info.Context = context > 0 ? context : 8192;
                            if (model.ContainsKey("tools")) { info.Tools = Convert.ToBoolean(model["tools"]); }
                            info.License = model.ContainsKey("license") ? model["license"].ToString() : "revisar terminos del proveedor";
                            provider.Models.Add(info);
                        }
                    }
                    providers.Add(provider);
                }
            }
            catch (Exception ex)
            {
                Program.LogGuiException("ApiConfigRead", ex);
            }
            return providers;
        }

        /// <summary>
        /// Guarda los proveedores en config/ec.config.json. Solo se reescribe la seccion
        /// apiProviders: el resto del archivo queda intacto. Antes de escribir deja una
        /// copia .bak y verifica que el JSON siga siendo valido.
        /// </summary>
        internal static bool SaveProviders(List<EcApiProviderInfo> providers, out string error)
        {
            error = "";
            try
            {
                if (providers == null) { error = "No hay proveedores para guardar."; return false; }
                if (!File.Exists(ConfigPath)) { error = "No se encontro config/ec.config.json."; return false; }

                string original = File.ReadAllText(ConfigPath);
                string updated = ReplaceApiProvidersArray(original, BuildProvidersJson(providers));
                if (updated == null)
                {
                    error = "No se encontro la seccion apiProviders en config/ec.config.json.";
                    return false;
                }

                // Validacion: el JSON resultante debe seguir siendo parseable.
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                Dictionary<string, object> check = serializer.DeserializeObject(updated) as Dictionary<string, object>;
                if (check == null || !check.ContainsKey("apiProviders")) { error = "El archivo guardado no es un JSON valido."; return false; }

                string backupPath = ConfigPath + ".bak";
                File.WriteAllText(backupPath, original, new UTF8Encoding(false));
                File.WriteAllText(ConfigPath, updated, new UTF8Encoding(false));

                // Segunda validacion sobre el archivo ya escrito.
                List<EcApiProviderInfo> reread = ReadProviders();
                if (reread.Count != providers.Count) { error = "La verificacion post-escritura no coincide."; return false; }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                Program.LogGuiException("ApiConfigSave", ex);
                return false;
            }
        }

        /// <summary>
        /// Lee los campos del modelo por defecto (seccion provider) del config.
        /// Sirve para saber si el id guardado todavia existe.
        /// </summary>
        internal static bool ReadDefaultProvider(out string mode, out string api, out string apiModel)
        {
            mode = "";
            api = "";
            apiModel = "";
            try
            {
                if (!File.Exists(ConfigPath)) { return false; }
                Dictionary<string, object> config = new JavaScriptSerializer().DeserializeObject(File.ReadAllText(ConfigPath)) as Dictionary<string, object>;
                if (config == null) { return false; }
                Dictionary<string, object> provider = config.ContainsKey("provider") ? config["provider"] as Dictionary<string, object> : null;
                if (provider == null) { return false; }
                if (provider.ContainsKey("mode")) { mode = provider["mode"].ToString(); }
                if (provider.ContainsKey("api")) { api = provider["api"].ToString(); }
                if (provider.ContainsKey("apiModel")) { apiModel = provider["apiModel"].ToString(); }
                return true;
            }
            catch (Exception ex)
            {
                Program.LogGuiException("ApiConfigReadProvider", ex);
                return false;
            }
        }

        /// <summary>
        /// Reescribe mode/api/apiModel de la seccion provider sin tocar el resto del
        /// archivo. Se usa cuando el modelo por defecto deja de existir: el worker
        /// arrancaria con una referencia rota y cada turno fallaria.
        /// </summary>
        internal static bool UpdateDefaultProvider(string mode, string api, string apiModel, out string error)
        {
            error = "";
            try
            {
                if (!File.Exists(ConfigPath)) { error = "No se encontro config/ec.config.json."; return false; }
                string original = File.ReadAllText(ConfigPath);
                string updated = original;

                string[] fields = new string[] { "mode", "api", "apiModel" };
                string[] values = new string[] { mode, api, apiModel };
                for (int index = 0; index < fields.Length; index++)
                {
                    string patched = ReplaceStringFieldInObject(updated, "provider", fields[index], values[index]);
                    if (patched == null)
                    {
                        error = "No se encontro el campo " + fields[index] + " en la seccion provider.";
                        return false;
                    }
                    updated = patched;
                }

                JavaScriptSerializer serializer = new JavaScriptSerializer();
                Dictionary<string, object> check = serializer.DeserializeObject(updated) as Dictionary<string, object>;
                if (check == null || !check.ContainsKey("provider")) { error = "El archivo guardado no es un JSON valido."; return false; }

                string backupPath = ConfigPath + ".bak";
                File.WriteAllText(backupPath, original, new UTF8Encoding(false));
                File.WriteAllText(ConfigPath, updated, new UTF8Encoding(false));
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                Program.LogGuiException("ApiConfigUpdateProvider", ex);
                return false;
            }
        }

        /// <summary>Localiza el inicio del objeto JSON con la clave indicada.</summary>
        private static int FindObjectStart(string json, string key)
        {
            string keyToken = "\"" + key + "\"";
            int keyIndex = json.IndexOf(keyToken, StringComparison.Ordinal);
            if (keyIndex < 0) { return -1; }
            int colon = json.IndexOf(':', keyIndex + keyToken.Length);
            if (colon < 0) { return -1; }
            for (int i = colon + 1; i < json.Length; i++)
            {
                char c = json[i];
                if (c == ' ' || c == '\t' || c == '\r' || c == '\n') { continue; }
                return c == '{' ? i : -1;
            }
            return -1;
        }

        /// <summary>Devuelve la posicion de la llave que cierra el objeto abierto.</summary>
        private static int FindMatchingBrace(string json, int openIndex)
        {
            int depth = 0;
            bool inString = false;
            bool escaped = false;
            for (int i = openIndex; i < json.Length; i++)
            {
                char c = json[i];
                if (inString)
                {
                    if (escaped) { escaped = false; continue; }
                    if (c == '\\') { escaped = true; continue; }
                    if (c == '"') { inString = false; }
                    continue;
                }
                if (c == '"') { inString = true; continue; }
                if (c == '{') { depth++; continue; }
                if (c == '}')
                {
                    depth--;
                    if (depth == 0) { return i; }
                }
            }
            return -1;
        }

        /// <summary>
        /// Reemplaza el valor de un campo de texto dentro de un objeto del JSON,
        /// conservando intacto el resto del archivo.
        /// </summary>
        private static string ReplaceStringFieldInObject(string json, string objectKey, string field, string value)
        {
            int objectStart = FindObjectStart(json, objectKey);
            if (objectStart < 0) { return null; }
            int objectEnd = FindMatchingBrace(json, objectStart);
            if (objectEnd < 0) { return null; }

            string fieldToken = "\"" + field + "\"";
            int searchFrom = objectStart;
            while (searchFrom <= objectEnd)
            {
                int keyIndex = json.IndexOf(fieldToken, searchFrom, StringComparison.Ordinal);
                if (keyIndex < 0 || keyIndex > objectEnd) { return null; }

                int colon = json.IndexOf(':', keyIndex + fieldToken.Length);
                if (colon < 0 || colon > objectEnd) { return null; }

                bool onlySpaces = true;
                for (int i = keyIndex + fieldToken.Length; i < colon; i++)
                {
                    char c = json[i];
                    if (c != ' ' && c != '\t' && c != '\r' && c != '\n') { onlySpaces = false; break; }
                }
                if (onlySpaces)
                {
                    int valueStart = colon + 1;
                    while (valueStart < json.Length)
                    {
                        char c = json[valueStart];
                        if (c != ' ' && c != '\t' && c != '\r' && c != '\n') { break; }
                        valueStart++;
                    }
                    if (valueStart >= json.Length || json[valueStart] != '"') { return null; }

                    int valueEnd = valueStart + 1;
                    while (valueEnd < json.Length)
                    {
                        if (json[valueEnd] == '\\') { valueEnd += 2; continue; }
                        if (json[valueEnd] == '"') { break; }
                        valueEnd++;
                    }
                    if (valueEnd >= json.Length) { return null; }
                    return json.Substring(0, valueStart) + Quote(value) + json.Substring(valueEnd + 1);
                }
                searchFrom = keyIndex + fieldToken.Length;
            }
            return null;
        }

        /// <summary>
        /// Consulta la lista real de modelos del proveedor (GET {baseUrl}/models).
        /// La clave se busca en la sesion y en el perfil del usuario.
        /// </summary>
        internal static EcApiModelList FetchProviderModels(EcApiProviderInfo provider)
        {
            EcApiModelList result = new EcApiModelList();
            if (provider == null) { result.Error = "No hay proveedor seleccionado."; return result; }
            if (String.IsNullOrWhiteSpace(provider.BaseUrl)) { result.Error = "El proveedor no declara baseUrl."; return result; }

            string apiKey = EcApiKeys.Get(provider.ApiKeyEnv);
            if (String.IsNullOrWhiteSpace(apiKey))
            {
                result.Error = "Falta la clave " + provider.ApiKeyEnv + ". Escribe la clave y vuelve a intentar.";
                return result;
            }

            string url = provider.BaseUrl.TrimEnd('/') + "/models";
            try
            {
                // TLS 1.2 explicito: .NET 4.x puede negotiation por defecto con TLS 1.0.
                try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; } catch { }

                HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
                request.Method = "GET";
                request.Timeout = 30000;
                request.ReadWriteTimeout = 30000;
                request.Accept = "application/json";
                request.UserAgent = "EC-CLI/0.2";
                request.Headers.Add("Authorization", "Bearer " + apiKey);

                if (String.Equals(provider.Id, "openrouter", StringComparison.OrdinalIgnoreCase))
                {
                    request.Headers.Add("HTTP-Referer", "https://github.com/nicotips27/agente-IA27-terminal");
                    request.Headers.Add("X-Title", "EC CLI");
                }

                string body = "";
                try
                {
                    using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
                    using (Stream stream = response.GetResponseStream())
                    using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                    {
                        body = reader.ReadToEnd();
                    }
                }
                catch (WebException webError)
                {
                    result.Error = DescribeWebError(webError);
                    return result;
                }

                JavaScriptSerializer serializer = new JavaScriptSerializer();
                serializer.MaxJsonLength = 16 * 1024 * 1024;
                object parsed = serializer.DeserializeObject(body);
                Dictionary<string, object> root = parsed as Dictionary<string, object>;
                object[] items = null;
                if (root != null)
                {
                    // Formatos conocidos: OpenAI/NVIDIA (data) y algunos proveedores (models).
                    if (root.ContainsKey("data")) { items = root["data"] as object[]; }
                    else if (root.ContainsKey("models")) { items = root["models"] as object[]; }
                }
                else
                {
                    items = parsed as object[];
                }
                if (items == null) { result.Error = "El proveedor no devolvio una lista de modelos reconocible."; return result; }

                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (object raw in items)
                {
                    Dictionary<string, object> item = raw as Dictionary<string, object>;
                    if (item == null) { continue; }
                    string id = "";
                    string name = "";
                    int context = 0;

                    if (item.ContainsKey("id")) { id = item["id"].ToString(); }
                    else if (item.ContainsKey("model")) { id = item["model"].ToString(); }
                    else if (item.ContainsKey("name")) { id = item["name"].ToString(); }

                    if (item.ContainsKey("name")) { name = item["name"].ToString(); }
                    else if (item.ContainsKey("display_name")) { name = item["display_name"].ToString(); }
                    else if (item.ContainsKey("model_name")) { name = item["model_name"].ToString(); }

                    if (item.ContainsKey("context_length")) { int.TryParse(item["context_length"].ToString(), out context); }
                    else if (item.ContainsKey("max_context_length")) { int.TryParse(item["max_context_length"].ToString(), out context); }
                    else if (item.ContainsKey("context")) { int.TryParse(item["context"].ToString(), out context); }

                    id = (id ?? "").Trim();
                    name = (name ?? "").Replace('|', '/').Trim();
                    if (String.IsNullOrWhiteSpace(id)) { continue; }
                    if (!seen.Add(id)) { continue; }

                    // Se guarda como "id|name|ctx:XXX" para mostrar mejor en la interfaz.
                    string display = id;
                    if (!String.IsNullOrEmpty(name) && name != id) { display += "|" + name; }
                    if (context > 0) { display += "|ctx:" + context.ToString(CultureInfo.InvariantCulture); }
                    result.Entries.Add(display);
                }
            }
            catch (Exception ex)
            {
                result.Error = ex.Message;
                return result;
            }

            result.Entries.Sort(StringComparer.OrdinalIgnoreCase);
            return result;
        }

        /// <summary>Convierte un error HTTP en un mensaje util para el usuario.</summary>
        private static string DescribeWebError(WebException error)
        {
            string detail = error == null ? "" : error.Message;
            if (error != null && error.Response != null)
            {
                try
                {
                    using (Stream stream = error.Response.GetResponseStream())
                    using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                    {
                        string body = reader.ReadToEnd();
                        if (!String.IsNullOrWhiteSpace(body))
                        {
                            Dictionary<string, object> parsed = new JavaScriptSerializer().DeserializeObject(body) as Dictionary<string, object>;
                            if (parsed != null && parsed.ContainsKey("error"))
                            {
                                object raw = parsed["error"];
                                Dictionary<string, object> errorObject = raw as Dictionary<string, object>;
                                if (errorObject != null && errorObject.ContainsKey("message")) { detail = errorObject["message"].ToString(); }
                                else { detail = raw.ToString(); }
                            }
                            else if (body.Length < 400) { detail = body.Trim(); }
                        }
                    }
                }
                catch { }
            }
            return FriendlyError(detail);
        }

        /// <summary>Mensaje de error entendible para usuarios comunes.</summary>
        internal static string FriendlyError(string error)
        {
            if (String.IsNullOrWhiteSpace(error)) { return "El proveedor no respondio."; }
            string lower = error.ToLowerInvariant();
            if (lower.Contains("401") || lower.Contains("unauthorized") || lower.Contains("invalid api key"))
            {
                return "La clave fue rechazada (401). Verifica que la copiaste completa y que sigue activa. Detalle: " + error;
            }
            if (lower.Contains("403") || lower.Contains("forbidden"))
            {
                return "El proveedor rechazo el acceso (403). La clave puede no tener permiso para listar modelos. Detalle: " + error;
            }
            if (lower.Contains("404") || lower.Contains("not found"))
            {
                return "La URL base no expone /models (404). Revisa que termine en /v1, por ejemplo https://integrate.api.nvidia.com/v1. Detalle: " + error;
            }
            if (lower.Contains("name or service") || lower.Contains("no such host") || lower.Contains("nodename"))
            {
                return "No se pudo encontrar el servidor del proveedor. Revisa la URL base y tu conexion. Detalle: " + error;
            }
            if (lower.Contains("timed out") || lower.Contains("timeout"))
            {
                return "El proveedor tardo demasiado en responder. Intenta de nuevo en unos segundos. Detalle: " + error;
            }
            return error;
        }

        /// <summary>Contexto legible (262144 -> "262K ctx"). Mismo formato que el worker.</summary>
        internal static string FormatContext(int context)
        {
            if (context <= 0) { return "ctx?"; }
            if (context >= 1000)
            {
                return ((context / 1000.0).ToString("0", CultureInfo.InvariantCulture) + "K ctx");
            }
            return context.ToString(CultureInfo.InvariantCulture) + " ctx";
        }

        /// <summary>Construye el texto JSON de la seccion apiProviders.</summary>
        private static string BuildProvidersJson(List<EcApiProviderInfo> providers)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("[\n");
            for (int i = 0; i < providers.Count; i++)
            {
                EcApiProviderInfo provider = providers[i];
                sb.Append("    {\n");
                sb.Append("      \"id\": ").Append(Quote(provider.Id)).Append(",\n");
                sb.Append("      \"name\": ").Append(Quote(provider.Name)).Append(",\n");
                sb.Append("      \"baseUrl\": ").Append(Quote(provider.BaseUrl)).Append(",\n");
                sb.Append("      \"apiKeyEnv\": ").Append(Quote(provider.ApiKeyEnv)).Append(",\n");
                sb.Append("      \"models\": [\n");
                for (int j = 0; j < provider.Models.Count; j++)
                {
                    EcApiModelInfo model = provider.Models[j];
                    sb.Append("        {\n");
                    sb.Append("          \"id\": ").Append(Quote(model.Id)).Append(",\n");
                    sb.Append("          \"name\": ").Append(Quote(model.Name)).Append(",\n");
                    sb.Append("          \"context\": ").Append((model.Context > 0 ? model.Context : 8192).ToString(CultureInfo.InvariantCulture)).Append(",\n");
                    sb.Append("          \"tools\": ").Append(model.Tools ? "true" : "false").Append(",\n");
                    sb.Append("          \"license\": ").Append(Quote(model.License)).Append("\n");
                    sb.Append("        }");
                    if (j < provider.Models.Count - 1) { sb.Append(","); }
                    sb.Append("\n");
                }
                sb.Append("      ]\n");
                sb.Append("    }");
                if (i < providers.Count - 1) { sb.Append(","); }
                sb.Append("\n");
            }
            sb.Append("  ]");
            return sb.ToString();
        }

        /// <summary>Escapa una cadena para JSON.</summary>
        private static string Quote(string value)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append('"');
            string text = value ?? "";
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < ' ') { sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture)); }
                        else { sb.Append(c); }
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }

        /// <summary>
        /// Reemplaza solo el arreglo apiProviders dentro del JSON original, dejando
        /// intacto el resto del archivo (incluido el orden de las secciones).
        /// </summary>
        private static string ReplaceApiProvidersArray(string json, string arrayText)
        {
            if (String.IsNullOrEmpty(json)) { return null; }
            string key = "\"apiProviders\"";
            int keyIndex = json.IndexOf(key, StringComparison.Ordinal);
            if (keyIndex < 0) { return null; }

            int colon = json.IndexOf(':', keyIndex + key.Length);
            if (colon < 0) { return null; }

            int start = -1;
            for (int i = colon + 1; i < json.Length; i++)
            {
                char c = json[i];
                if (c == ' ' || c == '\t' || c == '\r' || c == '\n') { continue; }
                if (c == '[') { start = i; }
                break;
            }
            if (start < 0) { return null; }

            int depth = 0;
            bool inString = false;
            bool escaped = false;
            for (int i = start; i < json.Length; i++)
            {
                char c = json[i];
                if (inString)
                {
                    if (escaped) { escaped = false; continue; }
                    if (c == '\\') { escaped = true; continue; }
                    if (c == '"') { inString = false; }
                    continue;
                }
                if (c == '"') { inString = true; continue; }
                if (c == '[') { depth++; continue; }
                if (c == ']')
                {
                    depth--;
                    if (depth == 0)
                    {
                        return json.Substring(0, start) + arrayText + json.Substring(i + 1);
                    }
                }
            }
            return null;
        }
    }
}
