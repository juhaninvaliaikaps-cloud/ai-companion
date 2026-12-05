using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using AICompanion.Core;
using AICompanion.Memory;
using AICompanion.Settings;
using NUnit.Framework;
using UnityEngine;

namespace AICompanion.Tests.EditMode
{
    /// <summary>JUH-273: --data-folder keeps QA and test-hook runs off the real profile.</summary>
    public class UserDataFolderTests
    {
        string _root;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "happi-datafolder-test-" + Guid.NewGuid().ToString("N"));
        }

        [TearDown]
        public void TearDown()
        {
            UserDataFolder.SetOverrideForTests(null);
            try
            {
                if (Directory.Exists(_root))
                    Directory.Delete(_root, true);
            }
            catch (IOException)
            {
            }
        }

        [Test]
        public void Parse_NoFlag_IsNull()
        {
            Assert.IsNull(UserDataFolder.Parse(null, _root));
            Assert.IsNull(UserDataFolder.Parse(new[] { "Happi.exe", "--ribbon-ui", "--room-shots=E:\\shots" }, _root));
        }

        [Test]
        public void Parse_EqualsForm_ReturnsFullPathWithoutTrailingSlash()
        {
            var wanted = Path.Combine(_root, "qa", "x");
            Assert.AreEqual(wanted, UserDataFolder.Parse(new[] { "Happi.exe", "--data-folder=" + wanted + Path.DirectorySeparatorChar }, _root));
        }

        [Test]
        public void Parse_SpaceFormAndQuotes_ReturnFullPath()
        {
            var wanted = Path.Combine(_root, "qa x");
            Assert.AreEqual(wanted, UserDataFolder.Parse(new[] { "Happi.exe", "--data-folder", wanted }, _root));
            Assert.AreEqual(wanted, UserDataFolder.Parse(new[] { "--data-folder=\"" + wanted + "\"" }, _root));
        }

        [Test]
        public void Parse_FlagWithoutPath_StaysIsolated()
        {
            var fallback = Path.Combine(_root, UserDataFolder.MissingValueFolderName);
            Assert.AreEqual(fallback, UserDataFolder.Parse(new[] { "--data-folder=" }, _root));
            Assert.AreEqual(fallback, UserDataFolder.Parse(new[] { "--data-folder" }, _root));
            Assert.AreEqual(fallback, UserDataFolder.Parse(new[] { "--data-folder", "--ribbon-ui" }, _root));
        }

        [Test]
        public void Parse_DriveRoot_KeepsTheSeparator()
        {
            var root = Path.GetPathRoot(_root);
            Assert.AreEqual(root, UserDataFolder.Parse(new[] { "--data-folder=" + root }, _root));
        }

        [Test]
        public void For_WithoutOverride_PassesTheRealFoldersThrough()
        {
            Assert.AreEqual("C:\\Roaming", UserDataFolder.ApplicationDataFor(null, "C:\\Roaming"));
            Assert.AreEqual("C:\\LocalLow\\Happi", UserDataFolder.PersistentDataPathFor(null, "C:\\LocalLow\\Happi"));
        }

        [Test]
        public void For_WithOverride_PointsBothInsideTheQaFolder()
        {
            Assert.AreEqual(_root, UserDataFolder.ApplicationDataFor(_root, "C:\\Roaming"));
            Assert.AreEqual(Path.Combine(_root, UserDataFolder.PersistentSubfolder), UserDataFolder.PersistentDataPathFor(_root, "C:\\LocalLow\\Happi"));
        }

        [Test]
        public void Override_MovesSettingsMemoryAndPersistentPathsUnderTheQaFolder()
        {
            UserDataFolder.SetOverrideForTests(_root);

            Assert.IsTrue(UserDataFolder.IsOverridden);
            Assert.AreEqual(_root, UserDataFolder.ApplicationData);
            Assert.AreEqual(Path.Combine(_root, UserDataFolder.PersistentSubfolder), UserDataFolder.PersistentDataPath);

            var settings = SettingsLocations.Folder(UserDataFolder.ApplicationData, UserDataFolder.PersistentDataPath);
            Assert.AreEqual(Path.Combine(_root, SettingsLocations.FolderName), settings);
            StringAssert.StartsWith(_root, SettingsLocations.HistoryFile(settings, "hermione"));
            StringAssert.StartsWith(_root, MemoryPaths.Folder());
            StringAssert.StartsWith(_root, MemoryPaths.MemoryFile("hermione"));
        }

        [Test]
        public void NoOverride_ApplicationDataIsTheShellFolder()
        {
            UserDataFolder.SetOverrideForTests(null);
            if (UserDataFolder.IsOverridden)
                Assert.Ignore("The editor itself was started with --data-folder.");
            Assert.AreEqual(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), UserDataFolder.ApplicationData);
        }

        [Test]
        public void UserPrefs_WithOverride_WritesTheFileAndNotPlayerPrefs()
        {
            var key = "juh273.test." + Guid.NewGuid().ToString("N");
            UserDataFolder.SetOverrideForTests(_root);

            UserPrefs.SetInt(key, 7);
            UserPrefs.SetFloat(key + ".f", 1.25f);
            UserPrefs.SetString(key + ".s", "a\tb\nc");
            UserPrefs.Save();

            Assert.IsFalse(PlayerPrefs.HasKey(key));
            Assert.IsTrue(UserPrefs.HasKey(key));
            Assert.AreEqual(7, UserPrefs.GetInt(key, 0));
            var file = Path.Combine(_root, UserPrefs.FileName);
            Assert.IsTrue(File.Exists(file));

            // A fresh start reads the values back from the file.
            UserDataFolder.SetOverrideForTests(_root);
            Assert.AreEqual(7, UserPrefs.GetInt(key, 0));
            Assert.AreEqual(1.25f, UserPrefs.GetFloat(key + ".f", 0f));
            Assert.AreEqual("a\tb\nc", UserPrefs.GetString(key + ".s", string.Empty));

            UserPrefs.DeleteKey(key);
            Assert.IsFalse(UserPrefs.HasKey(key));
        }

        [Test]
        public void PrefsFileStore_RoundTripsEscapesAndTypes()
        {
            var store = new PrefsFileStore(null);
            store.SetInt("n", -3);
            store.SetFloat("f", 0.1f);
            store.SetString("s\\k", "back\\slash\ttab\r\nline");
            Assert.IsTrue(store.Dirty);

            var copy = new PrefsFileStore(null);
            copy.Load(store.Serialize());

            Assert.AreEqual(-3, copy.GetInt("n", 0));
            Assert.AreEqual(0.1f, copy.GetFloat("f", 0f));
            Assert.AreEqual("back\\slash\ttab\r\nline", copy.GetString("s\\k", null));
            Assert.AreEqual(5, copy.GetInt("f", 5), "A float is not read as an int, like PlayerPrefs.");
            Assert.AreEqual("d", copy.GetString("missing", "d"));
            Assert.IsFalse(copy.Dirty);
        }

        [Test]
        public void PrefsFileStore_IgnoresBrokenLines()
        {
            var store = new PrefsFileStore(null);
            store.Load("garbage\nx\tk\tv\ni\tgood\t4\n\ni\tbad\n");
            Assert.AreEqual(4, store.GetInt("good", 0));
            Assert.IsFalse(store.HasKey("k"));
            Assert.IsFalse(store.HasKey("bad"));
        }

        [Test]
        public void PrefsFileStore_SameValueDoesNotDirty()
        {
            var store = new PrefsFileStore(null);
            store.Load("i\tk\t1\n");
            store.SetInt("k", 1);
            Assert.IsFalse(store.Dirty);
            store.SetInt("k", 2);
            Assert.IsTrue(store.Dirty);
        }

        static readonly KeyValuePair<Regex, string>[] Forbidden =
        {
            new KeyValuePair<Regex, string>(new Regex(@"GetFolderPath\s*\(\s*(System\.)?Environment\.SpecialFolder\.(Local)?ApplicationData"), "UserDataFolder.cs"),
            new KeyValuePair<Regex, string>(new Regex(@"\bApplication\.persistentDataPath\b"), "UserDataFolder.cs"),
            new KeyValuePair<Regex, string>(new Regex(@"(?<![\w.])PlayerPrefs\."), "UserPrefs.cs"),
        };

        /// <summary>
        /// Every per-user path goes through UserDataFolder and every pref through UserPrefs, so
        /// --data-folder covers them all. Use those instead of adding a direct lookup.
        /// </summary>
        [Test]
        public void SourceScan_NoDirectProfileLookupsOutsideTheResolver()
        {
            var scripts = Path.Combine(Application.dataPath, "_Project", "Scripts");
            var offenders = new List<string>();
            foreach (var file in Directory.GetFiles(scripts, "*.cs", SearchOption.AllDirectories))
            {
                var name = Path.GetFileName(file);
                var lines = File.ReadAllLines(file);
                for (var i = 0; i < lines.Length; i++)
                {
                    var line = lines[i].TrimStart();
                    if (line.StartsWith("//", StringComparison.Ordinal) || line.StartsWith("*", StringComparison.Ordinal))
                        continue;
                    foreach (var rule in Forbidden)
                    {
                        if (rule.Key.IsMatch(line) && name != rule.Value)
                            offenders.Add(file.Substring(scripts.Length + 1) + ":" + (i + 1) + ": " + line.Trim());
                    }
                }
            }

            Assert.IsEmpty(offenders,
                "Use UserDataFolder.ApplicationData / UserDataFolder.PersistentDataPath / UserPrefs so --data-folder covers it:\n" +
                string.Join("\n", offenders));
        }
    }
}
