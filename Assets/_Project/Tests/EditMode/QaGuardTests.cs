using System;
using System.IO;
using System.Text.RegularExpressions;
using AICompanion.Core;
using NUnit.Framework;
using UnityEngine;

namespace AICompanion.Tests.EditMode
{
    /// <summary>
    /// JUH-250 follow-up to #282: QA tools drive the app from the command line and write transcripts,
    /// screenshots, memories or gifts, so they run only on a <c>--data-folder</c>, through one helper.
    /// </summary>
    public sealed class QaGuardTests
    {
        static string ScriptsRoot => Path.Combine(Application.dataPath, "_Project", "Scripts");

        static string Source(params string[] parts)
        {
            return File.ReadAllText(Path.Combine(ScriptsRoot, Path.Combine(parts)));
        }

        [TearDown]
        public void TearDown()
        {
            UserDataFolder.SetOverrideForTests(null);
        }

        [Test]
        public void Allowed_OnlyOnADataFolder()
        {
            UserDataFolder.SetOverrideForTests(string.Empty);
            Assert.IsFalse(QaGuard.Allowed, "the real profile");
            UnityEngine.TestTools.LogAssert.Expect(LogType.Error, new Regex("^Some tool: refused, because it needs --data-folder"));
            Assert.IsFalse(QaGuard.Require("Some tool"));

            UserDataFolder.SetOverrideForTests(Path.Combine(Path.GetTempPath(), "qa-guard-test"));
            Assert.IsTrue(QaGuard.Allowed);
            Assert.IsTrue(QaGuard.Require("Some tool"));
        }

        /// <summary>
        /// A QA tool is a script that declares a command-line flag (<c>const string …Flag = "-…"</c>)
        /// and quits the app when it is done. Every one of them must ask <see cref="QaGuard.Require"/>.
        /// </summary>
        [Test]
        public void SourceScan_EveryQaToolThatQuitsTheAppUsesTheGuard()
        {
            var flag = new Regex("const string [A-Za-z]*Flag = \"-");
            var tools = 0;
            foreach (var file in Directory.GetFiles(ScriptsRoot, "*.cs", SearchOption.AllDirectories))
            {
                var source = File.ReadAllText(file);
                if (!flag.IsMatch(source) || source.IndexOf("Application.Quit(", StringComparison.Ordinal) < 0)
                    continue;
                tools++;
                StringAssert.Contains("QaGuard.Require(", source,
                    Path.GetFileName(file) + " is a QA tool (a flag and Application.Quit) but never calls QaGuard.Require");
            }

            Assert.GreaterOrEqual(tools, 3, "PisaraChatTool, PisaraReadingTool and HerRoomView at least");
        }

        [Test]
        public void PisaraChatTool_RefusesBeforeItReadsItsFileOrSendsAnything()
        {
            var source = Source("Settings", "PisaraChatTool.cs");
            var start = source.Substring(source.IndexOf("IEnumerator Start()", StringComparison.Ordinal));
            var guard = start.IndexOf("QaGuard.Require(", StringComparison.Ordinal);
            Assert.GreaterOrEqual(guard, 0);
            Assert.Less(guard, start.IndexOf("GetCommandLineArgs", StringComparison.Ordinal));
            Assert.Less(guard, start.IndexOf("SubmitUserText", StringComparison.Ordinal));
        }

        [Test]
        public void PisaraReadingTool_RefusesBeforeItRuns()
        {
            var source = Source("Settings", "PisaraReadingTool.cs");
            var start = source.Substring(source.IndexOf("async void Start()", StringComparison.Ordinal));
            var guard = start.IndexOf("QaGuard.Require(", StringComparison.Ordinal);
            Assert.GreaterOrEqual(guard, 0);
            Assert.Less(guard, start.IndexOf("await Run(", StringComparison.Ordinal));
        }

        [Test]
        public void HerRoomScenes_RefuseBeforeAnySceneStarts()
        {
            var source = Source("UI", "NewUI", "HerRoomView.cs");
            var attach = source.Substring(source.IndexOf("public void Attach()", StringComparison.Ordinal));
            var guard = attach.IndexOf("QaGuard.Require(", StringComparison.Ordinal);
            Assert.GreaterOrEqual(guard, 0);
            Assert.Less(guard, attach.IndexOf("StartCoroutine(scene == ", StringComparison.Ordinal));
            StringAssert.Contains("scene.Length > 0 && !QaGuard.Require(", attach, "the lighting shots without a scene are only screenshots");
        }
    }
}
