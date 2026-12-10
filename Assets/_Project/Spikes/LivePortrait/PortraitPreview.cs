using System;
using System.Collections;
using System.IO;
using AICompanion.Avatar;
using AICompanion.Core;
using AICompanion.P2lGpu;
using UnityEngine;
using UnityEngine.Rendering;

namespace AICompanion.LivePortrait
{
    /// <summary>Standalone portrait scene. Only a local audio sample drives the rig.</summary>
    public sealed class PortraitPreview : MonoBehaviour
    {
        const string ProofFlag = "--portrait-proof";
        public TextAsset rigAsset;
        public AudioClip voiceSample;

        readonly float[] _wave = new float[256];
        readonly PortraitMotion _motion = new PortraitMotion();
        AudioSource _source;
        P2lGpuAvatar _avatar;
        Camera _camera;
        int _turn, _blink, _mouth;
        bool _proof;
        float _peakMouth;
        string _fault;

        void Awake()
        {
            if (!QaGuard.Require("Happi portrait preview"))
            {
                Application.Quit(QaGuard.RefusedExitCode);
                enabled = false;
                return;
            }

            Screen.SetResolution(640, 760, FullScreenMode.Windowed);
            Application.targetFrameRate = 60;
            var cameraObject = new GameObject("Portrait camera", typeof(Camera), typeof(AudioListener));
            _camera = cameraObject.GetComponent<Camera>();
            _camera.orthographic = true;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = new Color(0.055f, 0.046f, 0.063f, 1f);
            cameraObject.transform.position = new Vector3(0f, 0f, -10f);

            _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.clip = voiceSample;

            var rig = rigAsset;
            if (rig == null)
            {
                _fault = "Portrait rig missing.";
                return;
            }

            var drawable = new GameObject("Happi portrait");
            drawable.SetActive(false);
            _avatar = drawable.AddComponent<P2lGpuAvatar>();
            _avatar.rigAsset = rig;
            _avatar.pixelWidth = 640;
            _avatar.srgbArtwork = true;
            // Top-origin render targets invert the display quad after the offscreen pass.
            _avatar.flipDisplay = SystemInfo.graphicsUVStartsAtTop;
            drawable.SetActive(true);
            _turn = _avatar.ParameterIndex("HeadTurn");
            _blink = _avatar.ParameterIndex("Blink");
            _mouth = _avatar.ParameterIndex("MouthOpen");
            if (!_avatar.IsReady || _turn < 0 || _blink < 0 || _mouth < 0)
                _fault = "The portrait renderer could not start.";

            foreach (var arg in Environment.GetCommandLineArgs())
            {
                if (!string.Equals(arg, ProofFlag, StringComparison.Ordinal))
                    continue;
                // The caller supplies the isolated QA folder. Proofs stay inside it.
                var directory = Path.Combine(UserDataFolder.PersistentDataPath, "PortraitProof");
                StartCoroutine(RecordProof(directory));
                break;
            }
        }

        void Update()
        {
            if (_fault != null)
                return;
            _camera.orthographicSize = Mathf.Max(2.16f, 1.77f / _camera.aspect);
            if (!_proof)
            {
                if (Input.GetKeyDown(KeyCode.Space))
                    Play();
                if (Input.GetKeyDown(KeyCode.B))
                    _motion.BlinkNow();
                if (Input.GetKeyDown(KeyCode.Escape))
                    Application.Quit();
            }
            if (_proof)
            {
                AdvanceMotion(null);
                return;
            }

            float? turn = Input.GetKey(KeyCode.LeftArrow) ? -1f
                : Input.GetKey(KeyCode.RightArrow) ? 1f : (float?)null;
            AdvanceMotion(turn);
            _avatar.SetParameter(_turn, _motion.HeadTurn);
            _avatar.SetParameter(_blink, _motion.Blink);
            _avatar.SetParameter(_mouth, _motion.MouthOpen);
        }

        void AdvanceMotion(float? turn)
        {
            var rms = 0f;
            if (_source.isPlaying)
            {
                _source.GetOutputData(_wave, 0);
                rms = LipSyncMath.Rms(_wave);
            }
            _motion.Advance(Time.unscaledDeltaTime, rms, turn);
            _peakMouth = Mathf.Max(_peakMouth, _motion.MouthOpen);
            if (_proof && _source.isPlaying)
                Apply(0f, 0f, _motion.MouthOpen);
        }

        void Apply(float turn, float blink, float mouth)
        {
            _avatar.SetParameter(_turn, turn);
            _avatar.SetParameter(_blink, blink);
            _avatar.SetParameter(_mouth, mouth);
        }

        void Play()
        {
            if (_source.clip == null)
                return;
            _source.Stop();
            _source.Play();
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
            if (GUI.Button(new Rect(12, Screen.height - 46, 122, 34), "Play voice sample"))
                Play();
            GUI.Label(new Rect(146, Screen.height - 43, Screen.width - 148, 32),
                "Space: replay   B: blink   ← →: turn   Esc: close");
        }

        IEnumerator RecordProof(string directory)
        {
            _proof = true;
            if (_fault != null || _source.clip == null)
            {
                Debug.LogError(_fault ?? "Portrait sample audio missing.");
                Application.Quit(2);
                yield break;
            }
            Directory.CreateDirectory(directory);
            // A hidden or resizing window can return a black swapchain capture. Read the camera's own target.
            Application.runInBackground = true;
            using (var target = new ProofTarget(_camera))
                yield return RecordPoses(directory, target.Texture);
        }

        IEnumerator RecordPoses(string directory, RenderTexture target)
        {
            yield return new WaitForSecondsRealtime(0.45f);
            Apply(0, 0, 0);
            yield return Capture(target, directory, "rest");
            Apply(0, 1, 0);
            yield return Capture(target, directory, "blink");
            Apply(-1, 0, 0);
            yield return Capture(target, directory, "left");
            Apply(1, 0, 0);
            yield return Capture(target, directory, "right");
            Apply(0, 0, 1);
            yield return Capture(target, directory, "open");
            Apply(0, 0, 0);
            Play();
            var deadline = Time.unscaledTime + 8f;
            while (_source.isPlaying && _peakMouth < 0.5f && Time.unscaledTime < deadline)
                yield return null;
            if (_peakMouth < 0.5f)
            {
                Debug.LogError("Portrait proof: the speech sample did not drive the mouth.");
                Application.Quit(3);
                yield break;
            }
            yield return Capture(target, directory, "speaking");
            Debug.Log("Portrait proof: all poses captured; peak mouth " + _peakMouth.ToString("0.00"));
            Application.Quit();
        }

        IEnumerator Capture(RenderTexture target, string directory, string name)
        {
            var frame = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            try
            {
                // Submit explicitly: a hidden D3D11 window can skip the normal camera pass during startup.
                var request = new RenderPipeline.StandardRequest { destination = target };
                var deadline = Time.realtimeSinceStartup + 4f;
                while (Time.realtimeSinceStartup < deadline)
                {
                    yield return new WaitForEndOfFrame();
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
                    if (frame.GetPixel(target.width / 2, target.height / 2).maxColorComponent >= 0.05f)
                    {
                        File.WriteAllBytes(Path.Combine(directory, name + ".png"), frame.EncodeToPNG());
                        yield return null;
                        yield break;
                    }
                    yield return null;
                }
                Debug.LogError("Portrait proof: the camera produced blank frames for " + name);
                Application.Quit(5);
            }
            finally
            {
                Destroy(frame);
            }
        }

        sealed class ProofTarget : IDisposable
        {
            readonly Camera _camera;
            public readonly RenderTexture Texture;

            public ProofTarget(Camera camera)
            {
                _camera = camera;
                Texture = new RenderTexture(640, 760, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                Texture.Create();
                _camera.targetTexture = Texture;
            }

            public void Dispose()
            {
                _camera.targetTexture = null;
                Texture.Release();
                Destroy(Texture);
            }
        }
    }
}
