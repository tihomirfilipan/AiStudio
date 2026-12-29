using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using AgOpenGPS.Core.Models;

namespace AgOpenGPS.IO
{
    public static class FileIoUtils
    {
        // ---- Formatting helper ----
        public static string FormatDouble(double value, int decimals)
        {
            return Math.Round(value, decimals).ToString(CultureInfo.InvariantCulture);
        }

        // ---- Safe saving ----

        // A file this small holds a header only (nothing of the field): it never replaces a good backup
        private const int EmptyFileBytes = 60;

        private static readonly object saveLock = new object();

        /// <summary>
        /// Writes a whole file so that a power cut or an error never leaves half a file: first a temporary file next to it (path.tmp),
        /// on the disk before it takes the place of the old file, and the old one stays as path.bak (one backup).
        /// Nothing is replaced when the content is the same, so the backup really is the version before.
        /// When writing fails the old file stays untouched and the exception goes on to the caller.
        /// </summary>
        public static void SaveSafely(string path, Action<StreamWriter> write)
        {
            // the closing of a field saves on another thread
            lock (saveLock)
            {
                string temp = path + ".tmp";
                try
                {
                    using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                    using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                    {
                        write(writer);
                        writer.Flush();
                        stream.Flush(true);
                    }

                    if (!File.Exists(path)) File.Move(temp, path);
                    else if (!SameContent(temp, path)) Replace(temp, path);
                }
                finally
                {
                    // the new file is kept only when it is the only one left
                    if (File.Exists(path) && File.Exists(temp)) TryDelete(temp);
                }
            }
        }

        private static void Replace(string temp, string path)
        {
            string backup = new FileInfo(path).Length > EmptyFileBytes ? path + ".bak" : null;
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    File.Replace(temp, path, backup, true);
                    return;
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is PlatformNotSupportedException)
                {
                    // just being read by something else: once more
                    if (attempt < 3 && File.Exists(path))
                    {
                        Thread.Sleep(50);
                        continue;
                    }
                }

                // some disks (network, synchronised folders) cannot replace: backup and copy
                if (File.Exists(path) && backup != null) File.Copy(path, backup, true);
                File.Copy(temp, path, true);
                return;
            }
        }

        private static bool SameContent(string a, string b)
        {
            if (new FileInfo(a).Length != new FileInfo(b).Length) return false;
            byte[] x = File.ReadAllBytes(a), y = File.ReadAllBytes(b);
            for (int i = 0; i < x.Length; i++)
            {
                if (x[i] != y[i]) return false;
            }
            return true;
        }

        private static void TryDelete(string path)
        {
            try { File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        // ---- Parsing helpers ----

        public static int ParseIntSafe(string line)
        {
            int v;
            if (!string.IsNullOrWhiteSpace(line) &&
                int.TryParse(line.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v))
            {
                return v;
            }
            return 0;
        }

        public static List<vec3> ReadVec3Block(StreamReader r, int count)
        {
            var list = new List<vec3>(count > 0 ? count : 0);
            for (int i = 0; i < count && !r.EndOfStream; i++)
            {
                var words = (r.ReadLine() ?? string.Empty).Split(',');
                if (words.Length < 3) continue;

                double e, n, h;
                if (double.TryParse(words[0], NumberStyles.Float, CultureInfo.InvariantCulture, out e) &&
                    double.TryParse(words[1], NumberStyles.Float, CultureInfo.InvariantCulture, out n) &&
                    double.TryParse(words[2], NumberStyles.Float, CultureInfo.InvariantCulture, out h))
                {
                    list.Add(new vec3(e, n, h));
                }
            }
            return list;
        }
    }
}
