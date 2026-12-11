using UnityEngine;
using UnityEngine.Audio;

namespace AICompanion.Audio
{
    public enum AudioBus
    {
        Master,
        Ambience,
        Nature,
        HappiVoice,
        UI,
    }

    /// <summary>
    /// JUH-301: one place that applies the project mixer groups. The mixer is loaded once
    /// from Resources; a missing mixer or group leaves the AudioSource untouched.
    /// </summary>
    public static class AudioRouting
    {
        public const string MixerResource = "Audio/MainMixer";

        static AudioMixer _mixer;
        static AudioMixerGroup _master;
        static AudioMixerGroup _ambience;
        static AudioMixerGroup _nature;
        static AudioMixerGroup _happiVoice;
        static AudioMixerGroup _ui;

        public static AudioMixerGroup Group(AudioBus bus)
        {
            Ensure();
            switch (bus)
            {
                case AudioBus.Ambience: return _ambience;
                case AudioBus.Nature: return _nature;
                case AudioBus.HappiVoice: return _happiVoice;
                case AudioBus.UI: return _ui;
                default: return _master;
            }
        }

        public static void Route(AudioSource source, AudioBus bus)
        {
            if (source == null)
                return;
            var group = Group(bus);
            if (group != null)
                source.outputAudioMixerGroup = group;
        }

        static void Ensure()
        {
            if (_mixer != null)
                return;
            _mixer = Resources.Load<AudioMixer>(MixerResource);
            if (_mixer == null)
                return;
            _master = Find("Master");
            _ambience = Find("Ambience");
            _nature = Find("Nature");
            _happiVoice = Find("HappiVoice");
            _ui = Find("UI");
        }

        static AudioMixerGroup Find(string name)
        {
            var groups = _mixer.FindMatchingGroups(name);
            return groups != null && groups.Length > 0 ? groups[0] : null;
        }
    }
}
