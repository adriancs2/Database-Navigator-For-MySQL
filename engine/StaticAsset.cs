using System.IO;
using cshttp;

namespace DatabaseNavigatorForMySQL.engine
{
    /// <summary>Emits versioned CSS / JS tags so edited files bypass the browser cache.</summary>
    public static class StaticAsset
    {
        public static string Script(string path) => $"<script src='{path}?v={Version(path)}'></script>";
        public static string Css(string path) => $"<link rel='stylesheet' href='{path}?v={Version(path)}' />";

        private static string Version(string path)
        {
            string phys = WebApp.MapPath(path);
            return !string.IsNullOrEmpty(phys) && File.Exists(phys)
                ? File.GetLastWriteTimeUtc(phys).ToString("yyyyMMddHHmmss")
                : "0";
        }
    }
}
