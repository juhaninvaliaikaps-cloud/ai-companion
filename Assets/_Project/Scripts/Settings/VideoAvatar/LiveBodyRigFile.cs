using System;
using System.IO;

namespace AICompanion.Settings
{
    /// <summary>Tracks the live rig file on disk independently of the renderer's lifetime.</summary>
    public sealed class LiveBodyRigFile
    {
        public const string FileName = "live-rig.p2lrt";

        FileInfo _file;
        long _length;
        DateTime _written;
        DateTime _created;

        public string FilePath { get; private set; }
        public bool Exists { get; private set; }

        /// <summary>Finds the body rig, including files installed by the earlier portrait preview.</summary>
        public static string SelectPath(string videoFolder, string legacyPortraitFolder, Func<string, bool> fileExists)
        {
            var videoPath = string.IsNullOrEmpty(videoFolder) ? null : Path.Combine(videoFolder, FileName);
            if (string.IsNullOrEmpty(legacyPortraitFolder) || (videoPath != null && fileExists(videoPath)))
                return videoPath;

            var legacyPath = Path.Combine(legacyPortraitFolder, FileName);
            return fileExists(legacyPath) ? legacyPath : videoPath;
        }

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
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }

            changed |= exists != Exists;
            Exists = exists;
            return changed;
        }
    }
}
