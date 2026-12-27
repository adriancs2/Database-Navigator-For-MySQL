using System;
using System.IO;
using System.Windows.Forms;

namespace DatabaseNavigatorForMySQL.engine
{
    /// <summary>The only way request handlers (worker threads) may touch WinForms.</summary>
    public static class NativeUi
    {
        public static Form Owner { get; set; }

        public static T Run<T>(Func<T> action)
        {
            var owner = Owner;
            if (owner == null || owner.IsDisposed || !owner.IsHandleCreated) return default(T);
            try { return (T)owner.Invoke(action); }
            catch (ObjectDisposedException) { return default(T); }
            catch (InvalidOperationException) { return default(T); }
        }

        public static void Run(Action action) => Run(() => { action(); return 0; });

        public static string OpenFile(string title, string filter) => Run(() =>
        {
            using (var d = new OpenFileDialog { Title = title, Filter = filter })
                return d.ShowDialog(Owner) == DialogResult.OK ? d.FileName : null;
        });

        public static string SaveFile(string title, string filter, string defaultFileName) => Run(() =>
        {
            using (var d = new SaveFileDialog { Title = title, Filter = filter, FileName = defaultFileName ?? "" })
                return d.ShowDialog(Owner) == DialogResult.OK ? d.FileName : null;
        });

        public static string BrowseFolder(string description, string initialPath = null) => Run(() =>
        {
            using (var d = new FolderBrowserDialog { Description = description, UseDescriptionForTitle = true })
            {
                if (!string.IsNullOrWhiteSpace(initialPath) && Directory.Exists(initialPath))
                    d.InitialDirectory = initialPath;
                return d.ShowDialog(Owner) == DialogResult.OK ? d.SelectedPath : null;
            }
        });
    }
}
