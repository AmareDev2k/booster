using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Amare
{
    internal sealed class TempFile
    {
        internal string Path;
        internal long Size, LastWrite;
        internal uint Volume, IndexHigh, IndexLow;
    }

    internal sealed class CleanupResult
    {
        internal int Removed, Skipped;
        internal long Bytes;
    }

    internal static class TempCleanup
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct FileData
        {
            internal uint Attributes;
            internal System.Runtime.InteropServices.ComTypes.FILETIME Creation, Access, Write;
            internal uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security,
            uint disposition, uint flags, IntPtr template);
        [DllImport("kernel32.dll")]
        private static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileData data);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern uint GetFinalPathNameByHandle(SafeFileHandle file, StringBuilder path, uint length, uint flags);
        [DllImport("kernel32.dll")]
        private static extern bool SetFileInformationByHandle(SafeFileHandle file, int kind, ref byte data, uint size);

        internal static string UserFolder
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp"); }
        }

        private const uint ReadAttributes = 0x80, DeleteAccess = 0x10000, OpenExisting = 3, OpenReparsePoint = 0x00200000;
        private const FileAttributes Excluded = FileAttributes.Directory | FileAttributes.ReparsePoint |
            FileAttributes.ReadOnly | FileAttributes.System | FileAttributes.Hidden;

        private static TempFile Inspect(SafeFileHandle file, string path, long cutoff)
        {
            FileData data;
            if (file.IsInvalid || !GetFileInformationByHandle(file, out data) ||
                ((FileAttributes)data.Attributes & Excluded) != 0 || data.Links != 1) return null;
            long write = ((long)data.Write.dwHighDateTime << 32) | (uint)data.Write.dwLowDateTime;
            if (write > cutoff) return null;

            // Check the opened object, including all parent junctions. Delete using the same handle.
            var actual = new StringBuilder(32768);
            uint length = GetFinalPathNameByHandle(file, actual, (uint)actual.Capacity, 0);
            if (length == 0 || length >= actual.Capacity ||
                !String.Equals(actual.ToString(), @"\\?\" + path, StringComparison.OrdinalIgnoreCase)) return null;
            return new TempFile { Path = path, LastWrite = write, Volume = data.Volume,
                IndexHigh = data.IndexHigh, IndexLow = data.IndexLow, Size = ((long)data.SizeHigh << 32) | data.SizeLow };
        }

        internal static List<TempFile> Scan(string directory)
        {
            var found = new List<TempFile>();
            string root = Path.GetFullPath(directory);
            if (!Directory.Exists(root)) return found;
            long cutoff = DateTime.UtcNow.AddDays(-7).ToFileTimeUtc();
            foreach (string path in Directory.EnumerateFiles(root, "*.tmp", SearchOption.TopDirectoryOnly))
            {
                if (!String.Equals(Path.GetExtension(path), ".tmp", StringComparison.OrdinalIgnoreCase)) continue;
                using (var file = CreateFile(path, ReadAttributes, 7, IntPtr.Zero, OpenExisting, OpenReparsePoint, IntPtr.Zero))
                {
                    var item = Inspect(file, path, cutoff);
                    if (item != null) found.Add(item);
                }
            }
            return found;
        }

        internal static CleanupResult Clean(List<TempFile> preview)
        {
            var result = new CleanupResult();
            long cutoff = DateTime.UtcNow.AddDays(-7).ToFileTimeUtc();
            foreach (var item in preview)
            {
                using (var file = CreateFile(item.Path, ReadAttributes | DeleteAccess, 0, IntPtr.Zero, OpenExisting, OpenReparsePoint, IntPtr.Zero))
                {
                    var current = Inspect(file, item.Path, cutoff);
                    byte delete = 1;
                    if (current == null || current.Volume != item.Volume || current.IndexHigh != item.IndexHigh ||
                        current.IndexLow != item.IndexLow || current.LastWrite != item.LastWrite || current.Size != item.Size ||
                        !SetFileInformationByHandle(file, 4, ref delete, 1))
                    { result.Skipped++; continue; }
                    result.Removed++;
                    result.Bytes += current.Size;
                }
            }
            return result;
        }

        [Obfuscation(Feature = "virtualization", Exclude = false)]
        internal static string FormatSize(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1048576) return (bytes / 1024.0).ToString("0.#") + " KB";
            if (bytes < 1073741824) return (bytes / 1048576.0).ToString("0.#") + " MB";
            return (bytes / 1073741824.0).ToString("0.#") + " GB";
        }
    }
}
