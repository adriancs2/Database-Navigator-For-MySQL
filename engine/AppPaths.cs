using System;
using System.IO;

namespace DatabaseNavigatorForMySQL.engine
{
    public static class AppPaths
    {
        private static string _dataDirOverride;

        public static string WebRoot => Path.Combine(AppContext.BaseDirectory, "wwwroot");

        /// <summary>Writable per-user data. Never write beside the .exe.</summary>
        public static string DataDir => Directory.CreateDirectory(_dataDirOverride ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DatabaseNavigatorForMySQL")).FullName;

        /// <summary>Redirects DataDir so tests never touch the user's saved connections. Call before first use.</summary>
        public static void UseDataDir(string path) => _dataDirOverride = path;
    }
}
