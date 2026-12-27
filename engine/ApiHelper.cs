using cshttp;
using Newtonsoft.Json;

namespace DatabaseNavigatorForMySQL.engine
{
    /// <summary>Shared request readers and HTML / JSON response writers for all handlers.</summary>
    public static class ApiHelper
    {
        private static readonly JsonSerializerSettings ScriptSafe = new JsonSerializerSettings
        {
            StringEscapeHandling = StringEscapeHandling.EscapeHtml
        };

        public static string Param(string key, string fallback = "")
            => Request.Form[key] ?? Request.QueryString[key] ?? fallback;

        public static int ParamInt(string key, int fallback = 0)
            => int.TryParse(Param(key), out int n) ? n : fallback;

        public static bool ParamBool(string key, bool fallback = false)
        {
            switch (Param(key).Trim().ToLowerInvariant())
            {
                case "1": case "true": case "yes": case "on": return true;
                case "0": case "false": case "no": case "off": return false;
                default: return fallback;
            }
        }

        /// <summary>Serializes a value for an inline script block ("&lt;/script&gt;" in data cannot close the tag).</summary>
        public static string ToJs(object value) => JsonConvert.SerializeObject(value, ScriptSafe);

        public static void WriteHtml(string html, int statusCode = 200)
        {
            Response.StatusCode = statusCode;
            Response.ContentType = "text/html; charset=utf-8";
            Response.SetHeader("Cache-Control", "no-store");
            Response.Write(html ?? "");
        }

        public static void WriteJson(object obj, int statusCode = 200)
        {
            Response.StatusCode = statusCode;
            Response.ContentType = "application/json; charset=utf-8";
            Response.SetHeader("Cache-Control", "no-store");
            Response.Write(JsonConvert.SerializeObject(obj));
        }

        public static void WriteSuccess(string message = "Success")
            => WriteJson(new { success = true, message });

        public static void WriteSuccess(string message, object data)
            => WriteJson(new { success = true, message, data });

        public static void WriteError(string message, int statusCode = 400)
            => WriteJson(new { success = false, message }, statusCode);

        public static void Redirect(string location)
        {
            Response.SetHeader("Cache-Control", "no-store");
            Response.Redirect(location, false);
        }
    }
}
