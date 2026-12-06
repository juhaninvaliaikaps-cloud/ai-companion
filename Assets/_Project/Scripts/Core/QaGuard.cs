using UnityEngine;

namespace AICompanion.Core
{
    /// <summary>
    /// JUH-250 follow-up to #282: the one check every QA tool runs before it touches anything.
    /// A QA tool (a command-line flag that drives the app and then quits) switches persona, sends
    /// chat, writes memories or gifts, and saves plain-text transcripts or screenshots, so it runs
    /// only on a QA data folder (<c>--data-folder=&lt;folder&gt;</c>), never on the real profile.
    /// <c>QaGuardTests</c> fails on a QA tool that doesn't call <see cref="Require"/>.
    /// </summary>
    public static class QaGuard
    {
        /// <summary>The exit code of a refused run.</summary>
        public const int RefusedExitCode = 4;

        /// <summary>True when this run uses <c>--data-folder</c>.</summary>
        public static bool Allowed => UserDataFolder.IsOverridden;

        /// <summary>
        /// True when <paramref name="tool"/> may run. Otherwise logs one refusal line (the tool's
        /// name only) and returns false; the caller quits with <see cref="RefusedExitCode"/>.
        /// </summary>
        public static bool Require(string tool)
        {
            if (Allowed)
                return true;
            Debug.LogError(tool + ": refused, because it needs " + UserDataFolder.Flag
                + "=<folder> and never runs on the real profile.");
            return false;
        }
    }
}
