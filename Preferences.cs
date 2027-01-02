using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;

namespace Nabiz
{
    internal static class Preferences
    {
        internal static string DirectoryName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nabiz");
        public static string FileName(string name) { return Path.Combine(DirectoryName, name + ".txt"); }

        public static bool Save(string name, string[] values)
        {
            string path = FileName(name);
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(DirectoryName);
                File.WriteAllLines(temp, values, new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    internal static class L
    {
        public static readonly string[] Codes = { "en", "tr", "de", "es", "fr" };
        public static readonly string[] Names = { "English", "Türkçe", "Deutsch", "Español", "Français" };
        private static readonly string[] Locales = { "en-US", "tr-TR", "de-DE", "es-ES", "fr-FR" };
        private static readonly Dictionary<string,string[]> Strings = new Dictionary<string,string[]>(StringComparer.Ordinal);
        public static int Index { get; private set; }
        public static CultureInfo Culture { get { return CultureInfo.GetCultureInfo(Locales[Index]); } }
        public static int Count { get { return Strings.Count; } }

        static L()
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Languages.txt"))
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    var row = line.Split('|');
                    if (row.Length != Codes.Length || row.Any(string.IsNullOrWhiteSpace)) throw new InvalidDataException(line);
                    string key = row[0];
                    for (int i = 0; i < row.Length; i++) row[i] = row[i].Replace("\\n", "\n");
                    Strings.Add(key, row);
                }
            }
            Load();
        }

        public static void Load()
        {
            Index = 0;
            try
            {
                int match = Array.IndexOf(Codes, File.ReadAllText(Preferences.FileName("language")).Trim());
                if (match >= 0) Index = match;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public static bool Select(int index)
        {
            if (index < 0 || index >= Codes.Length || !Preferences.Save("language", new[] { Codes[index] })) return false;
            Index = index;
            return true;
        }

        public static string T(string key) { return Strings[key][Index]; }
        public static string F(string key, params object[] args) { return string.Format(Culture, T(key), args); }
    }

    internal sealed class ProtectedFolders
    {
        private volatile string[] paths = new string[0];
        public string[] Paths { get { return (string[])paths.Clone(); } }
        public bool Available { get; private set; }
        public ProtectedFolders()
        {
            try
            {
                paths = File.ReadAllLines(Preferences.FileName("protected")).Where(x => x.Length != 0)
                    .Select(Normalize).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                Available = true;
            }
            catch (FileNotFoundException) { Available = true; }
            catch (DirectoryNotFoundException) { Available = true; }
            catch (Exception) { Available = false; }
        }

        private static string Normalize(string path)
        {
            if (path.Length < 3 || path[1] != ':' || path[2] != '\\') throw new ArgumentException();
            return Path.GetFullPath(path).TrimEnd('\\') + "\\";
        }

        public bool Covers(string path)
        {
            if (!Available) return true;
            if(DriverVault.Protects(path))return true;
            foreach (var prefix in paths)
                if (path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(path.TrimEnd('\\'), prefix.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public bool Update(string path, bool add)
        {
            if (!Available) return false;
            string key = Normalize(path);
            var updated = paths.Where(p => !string.Equals(p, key, StringComparison.OrdinalIgnoreCase)).ToList();
            if (add) updated.Add(key);
            if (!Preferences.Save("protected", updated.ToArray())) return false;
            paths = updated.ToArray();
            return true;
        }
    }
}
