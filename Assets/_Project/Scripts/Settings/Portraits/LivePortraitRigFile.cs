using System;
using System.IO;

namespace AICompanion.Settings
{
    /// <summary>Tracks the revision on disk independently of the renderer's lifetime.</summary>
    public sealed class LivePortraitRigFile
    {
        FileInfo _file;
        long _length;
        DateTime _written;
        DateTime _created;

        public string FilePath { get; private set; }
        public bool Exists { get; private set; }

        /// <summary>True when the host must discard the previous rig or failed load.</summary>
        public bool Refresh(string path)
        {
            var changed = !string.Equals(FilePath, path, StringComparison.OrdinalIgnoreCase);
            if (changed)
            {
                FilePath = path;
                _file = string.IsNullOrEmpty(path) ? null : new FileInfo(path);
            }

            var exists = false;
            try
            {
                if (_file != null)
                {
                    _file.Refresh();
                    if (_file.Exists)
                    {
                        var length = _file.Length;
                        var written = _file.LastWriteTimeUtc;
                        var created = _file.CreationTimeUtc;
                        changed |= length != _length || written != _written || created != _created;
                        _length = length;
                        _written = written;
                        _created = created;
                        exists = true;
                    }
                }
            }
            catch (IOException) { } // An export can briefly remove or lock the file.
            catch (UnauthorizedAccessException) { }

            changed |= exists != Exists;
            Exists = exists;
            return changed;
        }
    }
}
