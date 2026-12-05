using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace AICompanion.Core
{
    /// <summary>
    /// PlayerPrefs for Happi (JUH-273). Normally this passes straight to <see cref="PlayerPrefs"/>
    /// (the registry, under the company and product name). With <c>--data-folder</c> set, values
    /// live in <see cref="FileName"/> inside that folder instead, so a QA run never reads or writes
    /// the real registry hive. Like PlayerPrefs, sets stay in memory until <see cref="Save"/> or quit.
    /// </summary>
    public static class UserPrefs
    {
        public const string FileName = "prefs.txt";

        static PrefsFileStore _file;
        static bool _hooked;

        public static int GetInt(string key, int defaultValue = 0)
        {
            var store = File();
            return store == null ? PlayerPrefs.GetInt(key, defaultValue) : store.GetInt(key, defaultValue);
        }

        public static void SetInt(string key, int value)
        {
            var store = File();
            if (store == null)
                PlayerPrefs.SetInt(key, value);
            else
                store.SetInt(key, value);
        }

        public static float GetFloat(string key, float defaultValue = 0f)
        {
            var store = File();
            return store == null ? PlayerPrefs.GetFloat(key, defaultValue) : store.GetFloat(key, defaultValue);
        }

        public static void SetFloat(string key, float value)
        {
            var store = File();
            if (store == null)
                PlayerPrefs.SetFloat(key, value);
            else
                store.SetFloat(key, value);
        }

        public static string GetString(string key, string defaultValue = "")
        {
            var store = File();
            return store == null ? PlayerPrefs.GetString(key, defaultValue) : store.GetString(key, defaultValue);
        }

        public static void SetString(string key, string value)
        {
            var store = File();
            if (store == null)
                PlayerPrefs.SetString(key, value);
            else
                store.SetString(key, value);
        }

        public static bool HasKey(string key)
        {
            var store = File();
            return store == null ? PlayerPrefs.HasKey(key) : store.HasKey(key);
        }

        public static void DeleteKey(string key)
        {
            var store = File();
            if (store == null)
                PlayerPrefs.DeleteKey(key);
            else
                store.DeleteKey(key);
        }

        public static void Save()
        {
            var store = File();
            if (store == null)
                PlayerPrefs.Save();
            else
                store.Flush();
        }

        internal static void ResetForTests()
        {
            _file = null;
        }

        static PrefsFileStore File()
        {
            var folder = UserDataFolder.Override;
            if (folder == null)
                return null;
            if (_file == null)
            {
                _file = PrefsFileStore.Open(Path.Combine(folder, FileName));
                if (!_hooked && Application.isPlaying)
                {
                    _hooked = true;
                    Application.quitting += () => _file?.Flush();
                }
            }

            return _file;
        }
    }

    /// <summary>
    /// Typed key/value prefs in a small text file: one line per key, <c>type\tkey\tvalue</c>, with
    /// backslash, tab and newline escaped. Plain C# so it is testable without the registry.
    /// </summary>
    public sealed class PrefsFileStore
    {
        const char IntType = 'i';
        const char FloatType = 'f';
        const char StringType = 's';

        readonly Dictionary<string, KeyValuePair<char, string>> _values = new Dictionary<string, KeyValuePair<char, string>>(StringComparer.Ordinal);
        readonly string _path;

        public PrefsFileStore(string path)
        {
            _path = path;
        }

        public bool Dirty { get; private set; }

        public static PrefsFileStore Open(string path)
        {
            var store = new PrefsFileStore(path);
            try
            {
                if (!string.IsNullOrEmpty(path) && System.IO.File.Exists(path))
                    store.Load(System.IO.File.ReadAllText(path, Encoding.UTF8));
            }
            catch (Exception e)
            {
                Debug.LogWarning("Prefs file: could not read " + path + " (" + e.GetType().Name + "). Starting empty.");
            }

            return store;
        }

        public int GetInt(string key, int defaultValue)
        {
            return TryGet(key, IntType, out var raw) && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : defaultValue;
        }

        public float GetFloat(string key, float defaultValue)
        {
            return TryGet(key, FloatType, out var raw) && float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : defaultValue;
        }

        public string GetString(string key, string defaultValue)
        {
            return TryGet(key, StringType, out var raw) ? raw : defaultValue;
        }

        public void SetInt(string key, int value)
        {
            Set(key, IntType, value.ToString(CultureInfo.InvariantCulture));
        }

        public void SetFloat(string key, float value)
        {
            Set(key, FloatType, value.ToString("R", CultureInfo.InvariantCulture));
        }

        public void SetString(string key, string value)
        {
            Set(key, StringType, value ?? string.Empty);
        }

        public bool HasKey(string key)
        {
            return key != null && _values.ContainsKey(key);
        }

        public void DeleteKey(string key)
        {
            if (key != null && _values.Remove(key))
                Dirty = true;
        }

        /// <summary>Writes the file when something changed since the last write.</summary>
        public void Flush()
        {
            if (!Dirty || string.IsNullOrEmpty(_path))
                return;
            try
            {
                var dir = Path.GetDirectoryName(_path);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);
                var temp = _path + ".tmp";
                System.IO.File.WriteAllText(temp, Serialize(), new UTF8Encoding(false));
                if (System.IO.File.Exists(_path))
                    System.IO.File.Delete(_path);
                System.IO.File.Move(temp, _path);
                Dirty = false;
            }
            catch (Exception e)
            {
                Debug.LogWarning("Prefs file: could not write " + _path + " (" + e.GetType().Name + ").");
            }
        }

        public string Serialize()
        {
            var keys = new List<string>(_values.Keys);
            keys.Sort(StringComparer.Ordinal);
            var sb = new StringBuilder();
            for (var i = 0; i < keys.Count; i++)
            {
                var entry = _values[keys[i]];
                sb.Append(entry.Key).Append('\t').Append(Escape(keys[i])).Append('\t').Append(Escape(entry.Value)).Append('\n');
            }

            return sb.ToString();
        }

        public void Load(string text)
        {
            _values.Clear();
            Dirty = false;
            if (string.IsNullOrEmpty(text))
                return;

            var lines = text.Split('\n');
            for (var i = 0; i < lines.Length; i++)
            {
                var line = lines[i].TrimEnd('\r');
                if (line.Length < 3 || line[1] != '\t')
                    continue;
                var type = line[0];
                if (type != IntType && type != FloatType && type != StringType)
                    continue;
                var tab = line.IndexOf('\t', 2);
                if (tab < 0)
                    continue;
                _values[Unescape(line.Substring(2, tab - 2))] = new KeyValuePair<char, string>(type, Unescape(line.Substring(tab + 1)));
            }
        }

        bool TryGet(string key, char type, out string raw)
        {
            raw = null;
            if (key == null || !_values.TryGetValue(key, out var entry) || entry.Key != type)
                return false;
            raw = entry.Value;
            return true;
        }

        void Set(string key, char type, string value)
        {
            if (key == null)
                return;
            if (_values.TryGetValue(key, out var old) && old.Key == type && old.Value == value)
                return;
            _values[key] = new KeyValuePair<char, string>(type, value);
            Dirty = true;
        }

        static string Escape(string s)
        {
            if (string.IsNullOrEmpty(s))
                return string.Empty;
            return s.Replace("\\", "\\\\").Replace("\t", "\\t").Replace("\n", "\\n").Replace("\r", "\\r");
        }

        static string Unescape(string s)
        {
            if (string.IsNullOrEmpty(s) || s.IndexOf('\\') < 0)
                return s ?? string.Empty;
            var sb = new StringBuilder(s.Length);
            for (var i = 0; i < s.Length; i++)
            {
                var c = s[i];
                if (c != '\\' || i + 1 >= s.Length)
                {
                    sb.Append(c);
                    continue;
                }

                var n = s[++i];
                sb.Append(n == 't' ? '\t' : n == 'n' ? '\n' : n == 'r' ? '\r' : n);
            }

            return sb.ToString();
        }
    }
}
