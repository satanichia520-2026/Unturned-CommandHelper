using System;
using System.IO;

namespace CommandHelper.Core
{
    /// <summary>
    /// Local-substitutable JSON file watcher supporting first-run default creation,
    /// (LastWriteTimeUtc, Length) change polling, and self-tracked writes (zero double-read after backfill).
    /// Tested directly against real temporary directories without a hypothetical IFileSystem port.
    /// </summary>
    public sealed class WatchedJsonFile
    {
        private readonly string filePath;
        private readonly string defaultContent;

        private bool hasReadOnce;
        private bool trackedFileExisted;
        private DateTime lastWriteUtc = DateTime.MinValue;
        private long lastFileLength = -1;

        public string FilePath => filePath;

        public WatchedJsonFile(string filePath, string defaultContent)
        {
            this.filePath = filePath;
            this.defaultContent = defaultContent ?? "{}";
        }

        /// <summary>
        /// Creates the file with defaultContent if it does not yet exist.
        /// Returns true if a new default file was created.
        /// </summary>
        public bool EnsureDefaultFileExists(out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(filePath))
            {
                return false;
            }

            try
            {
                if (File.Exists(filePath))
                {
                    return false;
                }

                EnsureParentDirectory();
                File.WriteAllText(filePath, defaultContent);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        /// <summary>
        /// Reads the file if it has never been read or if existence/LastWriteTimeUtc/Length changed.
        /// When a previously existing file is deleted, returns true with content = string.Empty.
        /// </summary>
        public bool TryReadIfChanged(out string content, out string error)
        {
            content = null;
            error = null;
            if (string.IsNullOrEmpty(filePath))
            {
                return false;
            }

            try
            {
                bool exists = File.Exists(filePath);
                if (!exists)
                {
                    if (!hasReadOnce || trackedFileExisted)
                    {
                        hasReadOnce = true;
                        trackedFileExisted = false;
                        lastWriteUtc = DateTime.MinValue;
                        lastFileLength = -1;
                        content = string.Empty;
                        return true;
                    }

                    return false;
                }

                FileInfo info = new FileInfo(filePath);
                if (hasReadOnce
                    && trackedFileExisted
                    && info.LastWriteTimeUtc == lastWriteUtc
                    && info.Length == lastFileLength)
                {
                    return false;
                }

                content = File.ReadAllText(filePath);
                hasReadOnce = true;
                trackedFileExisted = true;
                lastWriteUtc = info.LastWriteTimeUtc;
                lastFileLength = info.Length;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        /// <summary>
        /// Writes updated content to disk and immediately refreshes tracked metadata
        /// so the next TryReadIfChanged call does not redundantly re-read our own write.
        /// </summary>
        public bool WriteAndTrack(string content, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(filePath))
            {
                return false;
            }

            try
            {
                EnsureParentDirectory();
                File.WriteAllText(filePath, content ?? string.Empty);

                FileInfo info = new FileInfo(filePath);
                hasReadOnce = true;
                trackedFileExisted = true;
                lastWriteUtc = info.LastWriteTimeUtc;
                lastFileLength = info.Length;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private void EnsureParentDirectory()
        {
            string dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
        }
    }
}
