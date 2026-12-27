using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace DatabaseNavigatorForMySQL.engine
{
    /// <summary>Small helpers for things newer .NET versions have built in and .NET Framework 4.8 lacks.</summary>
    public static class FrameworkCompat
    {
        public static string ToHex(byte[] bytes) => BitConverter.ToString(bytes).Replace("-", "");

        /// <summary>Moves a file and replaces the target in one step, so the target is never missing.</summary>
        public static void MoveReplace(string source, string target)
        {
            const int ReplaceExisting = 1, CopyAllowed = 2;
            if (!MoveFileEx(source, target, ReplaceExisting | CopyAllowed))
                throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool MoveFileEx(string source, string target, int flags);

        /// <summary>
        /// Shortest text that reads back as the same number. The plain ToString() here keeps only
        /// 15 (double) or 7 (float) digits, so an edited cell could lose precision.
        /// </summary>
        public static string ToRoundTrip(double value)
        {
            var inv = CultureInfo.InvariantCulture;
            string text = value.ToString("G15", inv);
            if (double.TryParse(text, NumberStyles.Float, inv, out double d) && d == value) return text;
            text = value.ToString("G16", inv);
            if (double.TryParse(text, NumberStyles.Float, inv, out d) && d == value) return text;
            return value.ToString("G17", inv);
        }

        public static string ToRoundTrip(float value)
        {
            var inv = CultureInfo.InvariantCulture;
            string text = value.ToString("G7", inv);
            if (float.TryParse(text, NumberStyles.Float, inv, out float f) && f == value) return text;
            text = value.ToString("G8", inv);
            if (float.TryParse(text, NumberStyles.Float, inv, out f) && f == value) return text;
            return value.ToString("G9", inv);
        }

        /// <summary>Builds one command line from separate arguments, quoted by the rules Windows programs use to split it.</summary>
        public static string JoinArguments(List<string> arguments)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < arguments.Count; i++)
            {
                if (i > 0) sb.Append(' ');
                string arg = arguments[i];
                if (arg.Length > 0 && arg.IndexOfAny(new[] { ' ', '\t', '\n', '\v', '"' }) < 0) { sb.Append(arg); continue; }

                sb.Append('"');
                int backslashes = 0;
                foreach (char c in arg)
                {
                    if (c == '\\') { backslashes++; continue; }
                    // Backslashes are doubled only in front of a quote.
                    sb.Append('\\', c == '"' ? backslashes * 2 + 1 : backslashes).Append(c);
                    backslashes = 0;
                }
                sb.Append('\\', backslashes * 2).Append('"');
            }
            return sb.ToString();
        }
    }
}