using System;
using System.IO;
using AICompanion.LivePortrait;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace AICompanion.Editor
{
    /// <summary>Builds only the isolated portrait scene, leaving the regular build scene list intact.</summary>
    public static class BuildLivePortraitPreview
    {
        const string Root = "Assets/_Project/Spikes/LivePortrait/";
        const string ScenePath = Root + "HappiPortrait.unity";

        public static void BuildWindows()
        {
            var args = Environment.GetCommandLineArgs();
            var index = Array.IndexOf(args, "-livePortraitOutput");
            if (index < 0 || index + 1 >= args.Length)
                throw new ArgumentException("Pass -livePortraitOutput followed by a Windows .exe path.");
            var output = Path.GetFullPath(args[index + 1]);
            if (!File.Exists(ScenePath))
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var preview = new GameObject("Happi portrait preview").AddComponent<PortraitPreview>();
                preview.rigAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(Root + "happi_portrait.bytes");
                preview.voiceSample = AssetDatabase.LoadAssetAtPath<AudioClip>(Root + "happi_preview_line.wav");
                if (preview.rigAsset == null || preview.voiceSample == null)
                    throw new InvalidOperationException("The portrait rig or voice sample did not import.");
                if (!EditorSceneManager.SaveScene(scene, ScenePath))
                    throw new InvalidOperationException("Could not save the portrait scene.");
            }

            var originalProduct = PlayerSettings.productName;
            try
            {
                // Unity stores window settings by product name, outside the QA profile folder.
                PlayerSettings.productName = "Happi Portrait Preview";
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { ScenePath },
                    locationPathName = output,
                    target = BuildTarget.StandaloneWindows64
                });
                if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                    throw new InvalidOperationException("Portrait preview build " + report.summary.result);
            }
            finally
            {
                PlayerSettings.productName = originalProduct;
            }
        }
    }
}
