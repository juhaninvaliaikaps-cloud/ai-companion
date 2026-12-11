using System.IO;
using Unity.Collections;
using UnityEngine;

namespace AICompanion.NewUI
{
    // This component is created only by the isolated yard route capture.
    sealed class YardRouteMix : MonoBehaviour
    {
        BinaryWriter _writer;
        NativeArray<float> _buffer;
        int _channels;
        int _samples;

        public bool Begin(string path)
        {
            var audio = AudioSettings.GetConfiguration();
            _channels = audio.speakerMode == AudioSpeakerMode.Mono ? 1 : 2;
            if (audio.speakerMode != AudioSpeakerMode.Mono && audio.speakerMode != AudioSpeakerMode.Stereo)
                return false;
            if (!AudioRenderer.Start())
                return false;

            _buffer = new NativeArray<float>(audio.sampleRate * _channels, Allocator.Persistent);
            _writer = new BinaryWriter(File.Create(path));
            _writer.Write(0x46464952); // RIFF
            _writer.Write(0);
            _writer.Write(0x45564157); // WAVE
            _writer.Write(0x20746D66); // fmt
            _writer.Write(16);
            _writer.Write((short)1);
            _writer.Write((short)_channels);
            _writer.Write(audio.sampleRate);
            _writer.Write(audio.sampleRate * _channels * sizeof(short));
            _writer.Write((short)(_channels * sizeof(short)));
            _writer.Write((short)16);
            _writer.Write(0x61746164); // data
            _writer.Write(0);
            return true;
        }

        void LateUpdate()
        {
            if (_writer == null)
                return;
            var count = AudioRenderer.GetSampleCountForCaptureFrame() * _channels;
            if (count > _buffer.Length)
                return;
            var frame = _buffer.GetSubArray(0, count);
            if (!AudioRenderer.Render(frame))
                return;
            for (var i = 0; i < frame.Length; i++)
                _writer.Write((short)Mathf.RoundToInt(Mathf.Clamp(frame[i], -1f, 1f) * short.MaxValue));
            _samples += count;
        }

        public int Finish()
        {
            if (_writer == null)
                return _samples;

            AudioRenderer.Stop();
            _buffer.Dispose();
            var size = _samples * sizeof(short);
            _writer.Seek(4, SeekOrigin.Begin);
            _writer.Write(36 + size);
            _writer.Seek(40, SeekOrigin.Begin);
            _writer.Write(size);
            _writer.Dispose();
            _writer = null;
            return _samples;
        }

        void OnDestroy() => Finish();
    }
}
