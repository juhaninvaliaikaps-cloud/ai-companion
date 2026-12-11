using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace AICompanion.Editor
{
    public static class BuildHappiWardrobePreview
    {
        const string ScenePath = "Assets/_Project/Spikes/FullBodyHappi/HappiWardrobe.unity";

        public static void BuildWindows()
        {
            var args = Environment.GetCommandLineArgs();
            var index = Array.IndexOf(args, "-wardrobeOutput");
            if (index < 0 || index + 1 >= args.Length)
                throw new ArgumentException("Pass -wardrobeOutput followed by a Windows .exe path.");
            var output = Path.GetFullPath(args[index + 1]);
            var originalProduct = PlayerSettings.productName;
            try
            {
                PlayerSettings.productName = "Happi Wardrobe Preview";
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { ScenePath },
                    locationPathName = output,
                    target = BuildTarget.StandaloneWindows64
                });
                if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                    throw new InvalidOperationException("Wardrobe preview build " + report.summary.result);
            }
            finally
            {
                PlayerSettings.productName = originalProduct;
            }
        }
    }
}
