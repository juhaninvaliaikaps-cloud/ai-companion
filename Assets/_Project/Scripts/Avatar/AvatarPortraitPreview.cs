using System;
using AICompanion.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace AICompanion.Avatar
{
    /// <summary>Controls for the opt-in desktop portrait experiment.</summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(12100)]
    public sealed class AvatarPortraitPreview : MonoBehaviour
    {
        public const string LaunchArgument = "-happi-portrait-preview";
        const string LocalPrefabArgument = "-happi-portrait-local-prefab";
        const float ReportSeconds = 10f;

        public static bool Active { get; } = HasArgument(LaunchArgument);
        internal static bool UseLocalPrefab { get; } = HasArgument(LocalPrefabArgument);

        AvatarWardrobe _wardrobe;
        LipSyncDriver _lips;
        Material _partMaterial;
        Transform _sampleMouth;
        Vector3 _sampleMouthRest;
        int _hairIndex;
        int _clothesIndex;
        float _reportStart;
        int _frameCount;
        float _slowestFrame;

        internal void Bind(GameObject avatar, LipSyncDriver lips, bool sample)
        {
            _lips = lips;
            _hairIndex = 0;
            _clothesIndex = 0;
            _sampleMouth = null;
            _wardrobe = avatar != null ? avatar.GetComponentInChildren<AvatarWardrobe>(true) : null;
            if (sample && _wardrobe == null && avatar != null)
                _wardrobe = AddSampleWardrobe(avatar);
            if (_wardrobe != null)
            {
                _wardrobe.SetHair(0);
                _wardrobe.SetClothes(0);
            }

            _reportStart = Time.unscaledTime;
            _frameCount = 0;
            _slowestFrame = 0f;
            Debug.Log("Portrait preview: H changes hair, J changes clothes, K tests the jaw; drag the visible portrait to move it.");
        }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.H) && !DebugInputGuard.IsBlocked(KeyCode.H)
                && _wardrobe != null && _wardrobe.HairCount > 1)
            {
                var next = (_hairIndex + 1) % _wardrobe.HairCount;
                if (_wardrobe.SetHair(next))
                {
                    _hairIndex = next;
                    Debug.Log($"Portrait preview: hair option {next + 1}.");
                }
            }

            if (Input.GetKeyDown(KeyCode.J) && !DebugInputGuard.IsBlocked(KeyCode.J)
                && _wardrobe != null && _wardrobe.ClothesCount > 1)
            {
                var next = (_clothesIndex + 1) % _wardrobe.ClothesCount;
                if (_wardrobe.SetClothes(next))
                {
                    _clothesIndex = next;
                    Debug.Log($"Portrait preview: clothes option {next + 1}.");
                }
            }

            if (Input.GetKeyDown(KeyCode.K) && !DebugInputGuard.IsBlocked(KeyCode.K)
                && _lips != null)
            {
                _lips.TestSpeech();
                Debug.Log($"Portrait preview: jaw test on {_lips.TargetKind}.");
            }

            _frameCount++;
            _slowestFrame = Mathf.Max(_slowestFrame, Time.unscaledDeltaTime);
            var elapsed = Time.unscaledTime - _reportStart;
            if (elapsed < ReportSeconds)
                return;

            Debug.Log($"Portrait preview: {_frameCount / elapsed:F1} fps, longest frame {_slowestFrame * 1000f:F1} ms, cap {Application.targetFrameRate}, {Screen.width} x {Screen.height}.");
            _reportStart = Time.unscaledTime;
            _frameCount = 0;
            _slowestFrame = 0f;
        }

        void LateUpdate()
        {
            if (_sampleMouth == null || _lips == null)
                return;

            var scale = _sampleMouthRest;
            scale.y *= 1f + 7f * _lips.Weights.A;
            _sampleMouth.localScale = scale;
        }

        AvatarWardrobe AddSampleWardrobe(GameObject avatar)
        {
            var animator = avatar.GetComponentInChildren<Animator>();
            if (animator == null || !animator.isHuman)
                return null;

            var head = animator.GetBoneTransform(HumanBodyBones.Head);
            var chest = animator.GetBoneTransform(HumanBodyBones.Chest)
                ?? animator.GetBoneTransform(HumanBodyBones.Spine);
            var hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (head == null || chest == null || hips == null || shader == null)
                return null;

            _partMaterial ??= new Material(shader);
            float unit = Mathf.Max(.01f, Vector3.Distance(head.position, hips.position));
            AddSampleFace(head, unit);
            var hairA = Part("Short copper hair", head, unit, new Vector3(0f, .37f, .05f),
                new Vector3(.48f, .33f, .48f), new Color(.36f, .13f, .07f));
            var hairB = Part("Long dark hair", head, unit, new Vector3(0f, .27f, .14f),
                new Vector3(.58f, .58f, .45f), new Color(.08f, .055f, .10f));
            // The CC0 rig's chest bone is closer to its hips than its visible chest block.
            // Fit the demonstration parts to that block, then parent them to the chest bone.
            var vestPosition = (head.position - chest.position) / unit + new Vector3(0f, -.32f, -.68f);
            var clothesA = Part("Gold top", chest, unit, vestPosition,
                new Vector3(.58f, .32f, .20f), new Color(.83f, .49f, .09f));
            var clothesB = Part("Mint top", chest, unit, vestPosition + Vector3.down * .035f,
                new Vector3(.46f, .43f, .20f), new Color(.10f, .58f, .43f));
            var wardrobe = avatar.AddComponent<AvatarWardrobe>();
            wardrobe.SetPreviewParts(new[] { hairA, hairB }, new[] { clothesA, clothesB });
            return wardrobe;
        }

        // The CC0 rig has test blendshapes but no painted facial features.
        void AddSampleFace(Transform head, float unit)
        {
            var ink = new Color(.055f, .035f, .045f);
            for (int side = -1; side <= 1; side += 2)
            {
                var eye = new Vector3(side * .081f, .26f, -.215f);
                Part("Sample eye", head, unit, eye, new Vector3(.092f, .058f, .062f), Color.white);
                Part("Sample pupil", head, unit, eye + new Vector3(0f, 0f, -.028f),
                    new Vector3(.031f, .042f, .028f), ink);
            }

            _sampleMouth = Part("Sample mouth", head, unit, new Vector3(0f, .145f, -.223f),
                new Vector3(.105f, .018f, .045f), ink).transform;
            _sampleMouthRest = _sampleMouth.localScale;
        }

        GameObject Part(string name, Transform bone, float unit, Vector3 offset, Vector3 size, Color color)
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            part.name = name;
            part.transform.position = bone.position + unit * offset;
            part.transform.localScale = unit * size;
            part.transform.SetParent(bone, true);
            Destroy(part.GetComponent<Collider>());
            var renderer = part.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = _partMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            var properties = new MaterialPropertyBlock();
            properties.SetColor("_BaseColor", color);
            renderer.SetPropertyBlock(properties);
            return part;
        }

        void OnDestroy()
        {
            if (_partMaterial != null)
                Destroy(_partMaterial);
        }

        static bool HasArgument(string value) =>
            Array.Exists(Environment.GetCommandLineArgs(), arg => string.Equals(arg, value, StringComparison.OrdinalIgnoreCase));
    }
}
