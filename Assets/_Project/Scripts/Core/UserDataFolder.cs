using System;
using System.IO;
using UnityEngine;

namespace AICompanion.Core
{
    /// <summary>
    /// The one place that says where Happi keeps per-user data (JUH-273).
    /// Normally that is the shell's Roaming AppData (settings, chat history, mood, memory,
    /// secrets under <c>ProjectLeia</c>) and Unity's <c>persistentDataPath</c>.
    /// Started with <c>--data-folder=&lt;path&gt;</c>, both point inside that folder instead and
    /// <see cref="UserPrefs"/> keeps its values in a file there, so a QA or test-hook run never
    /// reads or writes the real profile. Setting the <c>APPDATA</c> environment variable does not
    /// do this: Mono asks the Windows shell for the folder and ignores the variable.
    /// Every caller goes through <see cref="ApplicationData"/> and <see cref="PersistentDataPath"/>;
    /// <c>UserDataFolderTests</c> fails on a new direct lookup elsewhere.
    /// </summary>
    public static class UserDataFolder
    {
        public const string Flag = "--data-folder";

        /// <summary>Under the override, what Unity's <c>persistentDataPath</c> becomes.</summary>
        public const string PersistentSubfolder = "persistent";

        /// <summary>Used when the flag is given without a usable path, so a typo never falls back to the real profile.</summary>
        public const string MissingValueFolderName = "Happi-data-folder-missing";

        static bool _resolved;
        static string _override;
        static string _applicationData;
        static string _persistent;

        /// <summary>
        /// The folder named by <c>--data-folder=&lt;path&gt;</c> or <c>--data-folder &lt;path&gt;</c>, made
        /// absolute; null when the flag is absent. A flag with no usable path gives
        /// <paramref name="fallbackRoot"/>\<see cref="MissingValueFolderName"/>: it stays isolated.
        /// </summary>
        public static string Parse(string[] args, string fallbackRoot)
        {
            if (args == null)
                return null;

            for (var i = 0; i < args.Length; i++)
            {
                var arg = args[i];
                if (string.IsNullOrEmpty(arg))
                    continue;

                string value;
                if (arg == Flag)
                    value = i + 1 < args.Length && !IsFlag(args[i + 1]) ? args[i + 1] : null;
                else if (arg.StartsWith(Flag + "=", StringComparison.Ordinal))
                    value = arg.Substring(Flag.Length + 1);
                else
                    continue;

                var full = Absolute(value);
                if (full != null)
                    return full;
                return Path.Combine(string.IsNullOrEmpty(fallbackRoot) ? Path.GetTempPath() : fallbackRoot, MissingValueFolderName);
            }

            return null;
        }

        /// <summary>Roaming AppData as callers see it: the override when set, else the shell's folder.</summary>
        public static string ApplicationDataFor(string overrideFolder, string shellApplicationData)
        {
            return string.IsNullOrEmpty(overrideFolder) ? shellApplicationData : overrideFolder;
        }

        /// <summary><c>persistentDataPath</c> as callers see it: a subfolder of the override when set, else Unity's.</summary>
        public static string PersistentDataPathFor(string overrideFolder, string unityPersistentDataPath)
        {
            return string.IsNullOrEmpty(overrideFolder)
                ? unityPersistentDataPath
                : Path.Combine(overrideFolder, PersistentSubfolder);
        }

        /// <summary>The <c>--data-folder</c> path for this run, or null for the real profile.</summary>
        public static string Override
        {
            get
            {
                Resolve();
                return _override;
            }
        }

        public static bool IsOverridden => Override != null;

        /// <summary>Use instead of <c>Environment.GetFolderPath(SpecialFolder.ApplicationData)</c>.</summary>
        public static string ApplicationData
        {
            get
            {
                Resolve();
                if (_applicationData == null)
                    _applicationData = ApplicationDataFor(_override, Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)) ?? string.Empty;
                return _applicationData;
            }
        }

        /// <summary>Use instead of <c>Application.persistentDataPath</c>. Call on the main thread.</summary>
        public static string PersistentDataPath
        {
            get
            {
                Resolve();
                if (_persistent == null)
                    _persistent = PersistentDataPathFor(_override, _override == null ? Application.persistentDataPath : null) ?? string.Empty;
                return _persistent;
            }
        }

        /// <summary>Tests only: pretend the app was started with <c>--data-folder=<paramref name="folder"/></c> (null resets).</summary>
        public static void SetOverrideForTests(string folder)
        {
            _resolved = folder != null;
            _override = string.IsNullOrEmpty(folder) ? null : folder;
            _applicationData = null;
            _persistent = null;
            UserPrefs.ResetForTests();
        }

        static void Resolve()
        {
            if (_resolved)
                return;
            _resolved = true;

            string[] args;
            try
            {
                args = Environment.GetCommandLineArgs();
            }
            catch (Exception)
            {
                args = null;
            }

            _override = Parse(args, Path.GetTempPath());
            if (_override == null)
                return;

            try
            {
                Directory.CreateDirectory(_override);
            }
            catch (Exception e)
            {
                Debug.LogWarning("Data folder: could not create " + _override + " (" + e.GetType().Name + ").");
            }

            Debug.Log("Data folder: " + Flag + " is set. Per-user data and preferences use " + _override + ", not the real profile.");
        }

        static bool IsFlag(string arg)
        {
            return !string.IsNullOrEmpty(arg) && arg.StartsWith("-", StringComparison.Ordinal);
        }

        static string Absolute(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return null;
            var trimmed = value.Trim().Trim('"');
            if (trimmed.Length == 0)
                return null;
            try
            {
                var full = Path.GetFullPath(trimmed);
                var root = Path.GetPathRoot(full) ?? string.Empty;
                return full.Length > root.Length ? full.TrimEnd('/', '\\') : full;
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
