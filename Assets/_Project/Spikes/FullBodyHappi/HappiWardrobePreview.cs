using System;
using System.Collections;
using System.IO;
using AICompanion.Core;
using AICompanion.P2lGpu;
using UnityEngine;
using UnityEngine.Rendering;

namespace AICompanion.FullBodyHappi
{
    /// <summary>A standalone preview of one flat, layered character.</summary>
    public sealed class HappiWardrobePreview : MonoBehaviour
    {
        public TextAsset rigAsset;

        P2lGpuAvatar _avatar;
        Camera _camera;
        int _outfit;
        int _hair;
        int _breath;
        bool _training;
        int _hairstyle;
        bool _proof;
        string _fault;

        void Awake()
        {
            if (!QaGuard.Require("Happi wardrobe preview"))
            {
                Application.Quit(QaGuard.RefusedExitCode);
                enabled = false;
                return;
            }

            Screen.SetResolution(520, 760, FullScreenMode.Windowed);
            Application.targetFrameRate = 60;
            var cameraObject = new GameObject("Wardrobe camera", typeof(Camera));
            _camera = cameraObject.GetComponent<Camera>();
            _camera.orthographic = true;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = new Color(0.081f, 0.091f, 0.127f, 1f);
            cameraObject.transform.position = new Vector3(0f, -0.46f, -10f);

            if (rigAsset == null)
                _fault = "The Happi rig is missing.";
            else
                StartRig();

            _proof = Array.Exists(Environment.GetCommandLineArgs(), arg => arg == "--wardrobe-proof");
            if (_proof)
                StartCoroutine(RecordProof());
        }

        void StartRig()
        {
            var drawable = new GameObject("Layered Happi");
            drawable.SetActive(false);
            _avatar = drawable.AddComponent<P2lGpuAvatar>();
            _avatar.rigAsset = rigAsset;
            _avatar.pixelWidth = 416;
            _avatar.srgbArtwork = true;
            _avatar.flipDisplay = SystemInfo.graphicsUVStartsAtTop;
            drawable.SetActive(true);
            _outfit = _avatar.ParameterIndex("Outfit");
            _hair = _avatar.ParameterIndex("Hairstyle");
            _breath = _avatar.ParameterIndex("Breath");
            if (!_avatar.IsReady || _outfit < 0 || _hair < 0 || _breath < 0)
                _fault = "The Happi rig could not start.";
        }

        void Update()
        {
            if (_camera != null)
                _camera.orthographicSize = Mathf.Max(6.78f, 2.45f / _camera.aspect);
            if (_proof || _fault != null)
                return;
            if (Input.GetKeyDown(KeyCode.O))
                _training = !_training;
            if (Input.GetKeyDown(KeyCode.H))
                NextHairstyle();
            if (Input.GetKeyDown(KeyCode.Escape))
                Application.Quit();
            Apply(_training, _hairstyle, Mathf.Sin(Time.unscaledTime * 1.45f));
        }

        void NextHairstyle() => _hairstyle = (_hairstyle + 1) % 3;

        void Apply(bool training, int hairstyle, float motion)
        {
            _avatar.SetParameter(_outfit, training ? 1f : 0f);
            _avatar.SetParameter(_hair, hairstyle);
            _avatar.SetParameter(_breath, motion);
        }

        void OnGUI()
        {
            if (_proof)
                return;
            if (_fault != null)
            {
                GUI.Label(new Rect(16, 16, Screen.width - 32, 32), _fault);
                return;
            }
            var width = (Screen.width - 36) * 0.5f;
            var y = Screen.height - 44;
            if (GUI.Button(new Rect(12, y, width, 32), _training ? "Outfit · Training  [O]" : "Outfit · Swimwear  [O]"))
                _training = !_training;
            var hairLabel = _hairstyle switch
            {
                0 => "Hair · Straight  [H]",
                1 => "Hair · Wavy  [H]",
                _ => "Hair · None  [H]"
            };
            if (GUI.Button(new Rect(24 + width, y, width, 32), hairLabel))
                NextHairstyle();
        }

        IEnumerator RecordProof()
        {
            if (_fault != null)
            {
                Debug.LogError(_fault);
                Application.Quit(2);
                yield break;
            }
            var folder = Path.Combine(UserDataFolder.PersistentDataPath, "WardrobeProof");
            Directory.CreateDirectory(folder);
            Application.runInBackground = true;
            var target = new RenderTexture(520, 760, 24, RenderTextureFormat.ARGB32);
            var frame = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            var formerTarget = _camera.targetTexture;
            _camera.targetTexture = target;
            try
            {
                yield return new WaitForSecondsRealtime(0.65f);
                var names = new[]
                {
                    "straight-swimwear", "straight-training", "wavy-swimwear",
                    "wavy-training", "bald-swimwear", "bald-training"
                };
                for (var i = 0; i < names.Length; i++)
                {
                    Apply((i & 1) != 0, i / 2, 0f);
                    yield return Capture(folder, names[i], target, frame);
                }
                Apply(true, 1, 1f);
                yield return Capture(folder, "wavy-training-in-motion", target, frame);
            }
            finally
            {
                _camera.targetTexture = formerTarget;
                target.Release();
                Destroy(target);
                Destroy(frame);
            }
            Debug.Log("Happi wardrobe proof: six combinations and a motion pose.");
            Application.Quit();
        }

        IEnumerator Capture(string folder, string name, RenderTexture target, Texture2D frame)
        {
            yield return null;
            yield return new WaitForEndOfFrame();
            var request = new RenderPipeline.StandardRequest { destination = target };
            if (RenderPipeline.SupportsRenderRequest(_camera, request))
                RenderPipeline.SubmitRenderRequest(_camera, request);
            var active = RenderTexture.active;
            try
            {
                RenderTexture.active = target;
                frame.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            }
            finally
            {
                RenderTexture.active = active;
            }
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), frame.EncodeToPNG());
        }
    }
}
