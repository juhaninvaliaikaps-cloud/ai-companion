using System.Collections.Generic;
using System.Text;
using AICompanion.Core;

namespace AICompanion.Voice
{
    /// <summary>
    /// One spoken reply. A new begin, a cancel, or a mute drops whatever was queued.
    /// </summary>
    public sealed class SpeechTurn
    {
        readonly SentenceBuffer _buffer = new SentenceBuffer();
        readonly Queue<string> _queue = new Queue<string>();
        readonly List<string> _scratch = new List<string>();
        // JUH-287: the whole reply, for the all-italic fallback when no sentence was spoken.
        readonly StringBuilder _reply = new StringBuilder();
        int _generation;
        int _queuedThisTurn;
        bool _accepting;

        public int Generation => _generation;

        public bool Accepting => _accepting;

        public int PendingCount => _queue.Count;

        public void Begin(bool speak)
        {
            _buffer.Clear();
            _queue.Clear();
            _reply.Length = 0;
            _queuedThisTurn = 0;
            _generation++;
            _accepting = speak;
        }

        public void Append(string text)
        {
            if (!_accepting || string.IsNullOrEmpty(text))
                return;

            _reply.Append(text);
            _scratch.Clear();
            _buffer.Append(text, _scratch);
            EnqueueCleaned();
        }

        public void Complete()
        {
            if (!_accepting)
                return;

            _scratch.Clear();
            _buffer.Flush(_scratch);
            EnqueueCleaned();
            if (_queuedThisTurn == 0)
                EnqueueItalicFallback();
            _reply.Length = 0;
            _accepting = false;
        }

        /// <summary>
        /// JUH-287: a reply written entirely inside *asterisks* queued nothing. Speak the sentences
        /// in it that read as her talking (<see cref="ItalicReply"/>); narration stays silent.
        /// </summary>
        void EnqueueItalicFallback()
        {
            var spoken = ItalicReply.SpokenText(_reply.ToString());
            if (spoken.Length == 0)
                return;
            var fallback = new SentenceBuffer();
            _scratch.Clear();
            fallback.Append(spoken, _scratch);
            fallback.Flush(_scratch);
            EnqueueCleaned();
        }

        public void Cancel()
        {
            _buffer.Clear();
            _queue.Clear();
            _accepting = false;
            _generation++;
        }

        /// <summary>
        /// Drops sentences that have not been sent yet. Audio already playing stays.
        /// </summary>
        public void Abandon()
        {
            _buffer.Clear();
            _queue.Clear();
            _accepting = false;
        }

        public bool TryTake(out int generation, out string sentence)
        {
            generation = _generation;
            if (_queue.Count == 0)
            {
                sentence = null;
                return false;
            }

            sentence = _queue.Dequeue();
            return true;
        }

        public bool IsCurrent(int generation)
        {
            return generation == _generation;
        }

        void EnqueueCleaned()
        {
            for (var i = 0; i < _scratch.Count; i++)
            {
                var clean = SpeechText.Clean(_scratch[i]);
                if (SpeechText.HasSpokenCharacter(clean))
                {
                    _queue.Enqueue(clean);
                    _queuedThisTurn++;
                }
            }
        }
    }
}
