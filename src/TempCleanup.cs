using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Amare
{
    internal enum TempRootKind
    {
        UserTemp,
        WindowsTemp
    }

    internal enum TempRootStatus
    {
        Ready,
        Scanning,
        Cancelled,
        Empty,
        EligibleFound,
        NoEligibleFiles,
        PartialAccess,
        AccessDenied,
        InvalidRoot
    }

    internal sealed class TempRootInfo
    {
        internal TempRootKind Kind;
        internal string DisplayName;
        internal string Path;
        internal string CanonicalPath;
        internal bool IsValid;
        internal bool IsAccessDenied;
        internal bool IsRedirected;
        internal bool IsDifferentAccountContext;
        internal string ValidationError;
    }

    internal sealed class TempRootsResolution
    {
        internal TempRootInfo UserTemp;
        internal TempRootInfo WindowsTemp;
    }

    internal sealed class TempScanProgress
    {
        internal TempRootKind Kind;
        internal int FilesFound;
        internal int EligibleCount;
        internal long EligibleBytes;
        internal int SkippedOrInaccessible;
    }

    [Obfuscation(Feature = "renaming", Exclude = true, ApplyToMembers = true)]
    internal sealed class TempFile : INotifyPropertyChanged
    {
        private bool isSelected;

        internal TempRootKind RootKind;
        internal string RootCanonicalPath;
        internal string Path;
        internal string RelativePath;
        internal long Size, LastWrite;
        internal uint Volume, IndexHigh, IndexLow;

        public event PropertyChangedEventHandler PropertyChanged;

        public bool IsSelected
        {
            get { return isSelected; }
            set
            {
                if (isSelected == value) return;
                isSelected = value;
                var handler = PropertyChanged;
                if (handler != null) handler(this, new PropertyChangedEventArgs("IsSelected"));
            }
        }

        public string LocationLabel
        {
            get { return RootKind == TempRootKind.WindowsTemp ? "Windows" : "User"; }
        }

        public string DisplayPath
        {
            get { return string.IsNullOrEmpty(RelativePath) ? Path : RelativePath; }
        }

        public string FullPath
        {
            get { return Path; }
        }

        public string DisplaySize
        {
            get { return TempCleanup.FormatSize(Size); }
        }
    }

    internal sealed class TempRootScanResult
    {
        internal TempRootInfo Root;
        internal TempRootStatus Status;
        internal int FilesFound;
        internal int EligibleCount;
        internal long EligibleBytes;
        internal int SkippedOrInaccessible;
        internal int ExcludedByExtension;
        internal int ExcludedByAge;
        internal int ExcludedByAttributesOrLinks;
        internal int AccessDeniedCount;
        internal int ReparseSkippedCount;
        internal string DetailMessage;
        internal List<TempFile> EligibleFiles = new List<TempFile>();
    }

    internal sealed class CleanupResult
    {
        internal int Removed, Skipped;
        internal long Bytes;
        internal readonly HashSet<TempFile> RemovedItems = new HashSet<TempFile>();
    }

    [Obfuscation(Feature = "renaming", Exclude = true, ApplyToMembers = false)]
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
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security,
            uint disposition, uint flags, IntPtr template);
        [DllImport("kernel32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileData data);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern uint GetFinalPathNameByHandle(SafeFileHandle file, StringBuilder path, uint length, uint flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern uint GetLongPathName(string shortPath, StringBuilder longPath, uint buffer);
        [DllImport("kernel32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern bool SetFileInformationByHandle(SafeFileHandle file, int kind, ref byte data, uint size);

        private const uint ReadAttributes = 0x80;
        private const uint DeleteAccess = 0x10000;
        private const uint ShareAll = 7;
        private const uint OpenExisting = 3;
        private const uint OpenReparsePoint = 0x00200000;
        private const uint BackupSemantics = 0x02000000;
        private const int ErrorAccessDenied = 5;

        private const FileAttributes ExcludedFileAttributes = FileAttributes.Directory | FileAttributes.ReparsePoint |
            FileAttributes.ReadOnly | FileAttributes.System | FileAttributes.Hidden;

        internal static TempRootsResolution ResolveRoots()
        {
            return ResolveRoots(
                Environment.GetEnvironmentVariable,
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.Windows));
        }

        internal static TempRootsResolution ResolveRoots(
            Func<string, EnvironmentVariableTarget, string> getEnv,
            string localAppData,
            string windowsFolder)
        {
            string winDir = NormalizeEnvPath(windowsFolder);
            if (string.IsNullOrEmpty(winDir))
                winDir = NormalizeEnvPath(Environment.ExpandEnvironmentVariables("%SystemRoot%"));

            string defaultWinTemp = string.IsNullOrEmpty(winDir) ? string.Empty : Path.Combine(winDir, "Temp");
            string localApp = NormalizeEnvPath(localAppData);
            string defaultUserTemp = string.IsNullOrEmpty(localApp) ? string.Empty : Path.Combine(localApp, "Temp");

            string procTemp = FirstNonEmpty(
                NormalizeEnvPath(getEnv("TEMP", EnvironmentVariableTarget.Process)),
                NormalizeEnvPath(getEnv("TMP", EnvironmentVariableTarget.Process)));
            string userEnvTemp = FirstNonEmpty(
                NormalizeEnvPath(getEnv("TEMP", EnvironmentVariableTarget.User)),
                NormalizeEnvPath(getEnv("TMP", EnvironmentVariableTarget.User)));
            string machineEnvTemp = FirstNonEmpty(
                NormalizeEnvPath(getEnv("TEMP", EnvironmentVariableTarget.Machine)),
                NormalizeEnvPath(getEnv("TMP", EnvironmentVariableTarget.Machine)));

            string resolvedWin = !string.IsNullOrEmpty(machineEnvTemp) ? machineEnvTemp : defaultWinTemp;
            bool winRedirected = !string.IsNullOrEmpty(resolvedWin) && !string.IsNullOrEmpty(defaultWinTemp) &&
                !SamePath(resolvedWin, defaultWinTemp);

            string resolvedUser = null;
            if (!string.IsNullOrEmpty(procTemp) && !SamePath(procTemp, resolvedWin))
                resolvedUser = procTemp;
            else if (!string.IsNullOrEmpty(userEnvTemp) && !SamePath(userEnvTemp, resolvedWin))
                resolvedUser = userEnvTemp;
            else
                resolvedUser = defaultUserTemp;

            bool userRedirected = !string.IsNullOrEmpty(resolvedUser) && !string.IsNullOrEmpty(defaultUserTemp) &&
                !SamePath(resolvedUser, defaultUserTemp);
            bool differentAccount = (!string.IsNullOrEmpty(procTemp) && !string.IsNullOrEmpty(userEnvTemp) &&
                !SamePath(procTemp, resolvedUser)) ||
                (!string.IsNullOrEmpty(resolvedUser) && !string.IsNullOrEmpty(localApp) &&
                 IsDifferentUserProfilePath(resolvedUser, localApp));

            return new TempRootsResolution
            {
                UserTemp = ValidateRoot(resolvedUser, TempRootKind.UserTemp, "User Temp", userRedirected, differentAccount),
                WindowsTemp = ValidateRoot(resolvedWin, TempRootKind.WindowsTemp, "Windows Temp", winRedirected, false)
            };
        }

        internal static TempRootInfo ValidateRoot(string rawPath)
        {
            return ValidateRoot(rawPath, TempRootKind.UserTemp, "Temp", false, false);
        }

        internal static TempRootInfo ValidateRoot(
            string rawPath,
            TempRootKind kind,
            string displayName,
            bool isRedirected,
            bool isDifferentAccountContext)
        {
            var info = new TempRootInfo
            {
                Kind = kind,
                DisplayName = displayName,
                Path = rawPath ?? string.Empty,
                IsRedirected = isRedirected,
                IsDifferentAccountContext = isDifferentAccountContext
            };

            if (string.IsNullOrWhiteSpace(rawPath))
            {
                info.ValidationError = "Cleanup path is empty.";
                return info;
            }

            string normalized;
            try
            {
                string expanded = Environment.ExpandEnvironmentVariables(rawPath.Trim());
                if (!Path.IsPathRooted(expanded) || expanded.StartsWith(@"\\", StringComparison.Ordinal))
                {
                    info.ValidationError = "Cleanup root must be a local drive directory.";
                    return info;
                }
                normalized = TrimTrailingSeparator(Path.GetFullPath(expanded));
            }
            catch (Exception)
            {
                info.ValidationError = "Cleanup path is invalid.";
                return info;
            }

            info.Path = normalized;

            string driveRoot = Path.GetPathRoot(normalized);
            if (SamePath(normalized, driveRoot))
            {
                info.ValidationError = "Refusing filesystem drive root.";
                return info;
            }

            if (IsProtectedSystemOrProfileRoot(normalized))
            {
                info.ValidationError = "Refusing protected Windows or profile root.";
                return info;
            }

            using (var handle = CreateFile(normalized, ReadAttributes, ShareAll, IntPtr.Zero, OpenExisting, OpenReparsePoint | BackupSemantics, IntPtr.Zero))
            {
                if (handle.IsInvalid)
                {
                    int err = Marshal.GetLastWin32Error();
                    if (err == ErrorAccessDenied)
                    {
                        info.IsAccessDenied = true;
                        info.ValidationError = "Access denied by Windows.";
                    }
                    else
                    {
                        info.ValidationError = "Folder does not exist or could not be opened.";
                    }
                    return info;
                }

                FileData data;
                if (!GetFileInformationByHandle(handle, out data))
                {
                    info.ValidationError = "Could not inspect cleanup folder.";
                    return info;
                }

                var attrs = (FileAttributes)data.Attributes;
                if ((attrs & FileAttributes.Directory) == 0)
                {
                    info.ValidationError = "Cleanup root is not a directory.";
                    return info;
                }
                if ((attrs & FileAttributes.ReparsePoint) != 0)
                {
                    info.ValidationError = "Cleanup root cannot be a junction or symbolic link.";
                    return info;
                }

                string longExpected = ResolveLongPath(normalized);
                string canonical = ReadCanonicalPath(handle);
                if (string.IsNullOrEmpty(canonical) ||
                    !string.Equals(canonical, @"\\?\" + longExpected, StringComparison.OrdinalIgnoreCase))
                {
                    info.ValidationError = "Cleanup root is redirected through a link or alias.";
                    return info;
                }

                info.CanonicalPath = canonical;
                info.IsValid = true;
                return info;
            }
        }

        internal static TempRootScanResult ScanRoot(
            TempRootInfo root,
            CancellationToken token,
            Action<TempScanProgress> onProgress)
        {
            var result = new TempRootScanResult
            {
                Root = root,
                Status = TempRootStatus.Ready
            };

            if (root == null)
            {
                result.Status = TempRootStatus.InvalidRoot;
                result.DetailMessage = "Cleanup path is unavailable.";
                return result;
            }

            var verified = ValidateRoot(root.Path, root.Kind, root.DisplayName, root.IsRedirected, root.IsDifferentAccountContext);
            result.Root = verified;

            if (verified.IsAccessDenied)
            {
                result.Status = TempRootStatus.AccessDenied;
                result.AccessDeniedCount = 1;
                result.SkippedOrInaccessible = 1;
                result.DetailMessage = "Access denied by Windows.";
                return result;
            }

            if (!verified.IsValid)
            {
                result.Status = TempRootStatus.InvalidRoot;
                result.DetailMessage = verified.ValidationError ?? "Invalid cleanup root.";
                return result;
            }

            long cutoff = DateTime.UtcNow.AddDays(-7).ToFileTimeUtc();
            string rootPrefix = verified.Path.EndsWith("\\", StringComparison.Ordinal) ? verified.Path : verified.Path + "\\";
            string canonicalPrefix = verified.CanonicalPath + "\\";

            var stack = new Stack<string>();
            stack.Push(verified.Path);
            bool rootEnumeration = true;
            int lastReportedFiles = 0;

            while (stack.Count > 0)
            {
                token.ThrowIfCancellationRequested();
                string dir = stack.Pop();

                IEnumerable<FileSystemInfo> entries;
                try
                {
                    var dirInfo = new DirectoryInfo(dir);
                    bool subDenied;
                    if (!rootEnumeration && !VerifyDirectoryInsideRoot(dir, canonicalPrefix, out subDenied))
                    {
                        if (subDenied) result.AccessDeniedCount++;
                        else result.ReparseSkippedCount++;
                        result.SkippedOrInaccessible++;
                        continue;
                    }
                    entries = dirInfo.EnumerateFileSystemInfos("*", SearchOption.TopDirectoryOnly);
                }
                catch (UnauthorizedAccessException)
                {
                    result.AccessDeniedCount++;
                    result.SkippedOrInaccessible++;
                    if (rootEnumeration)
                    {
                        result.Status = TempRootStatus.AccessDenied;
                        result.DetailMessage = "Access denied by Windows.";
                        return result;
                    }
                    continue;
                }
                catch (SecurityException)
                {
                    result.AccessDeniedCount++;
                    result.SkippedOrInaccessible++;
                    if (rootEnumeration)
                    {
                        result.Status = TempRootStatus.AccessDenied;
                        result.DetailMessage = "Access denied by Windows.";
                        return result;
                    }
                    continue;
                }
                catch (IOException)
                {
                    result.SkippedOrInaccessible++;
                    continue;
                }

                bool wasRoot = rootEnumeration;
                rootEnumeration = false;

                try
                {
                    foreach (FileSystemInfo entry in entries)
                    {
                        token.ThrowIfCancellationRequested();
                        FileAttributes entryAttrs;
                        try
                        {
                            entryAttrs = entry.Attributes;
                        }
                        catch (UnauthorizedAccessException)
                        {
                            result.AccessDeniedCount++;
                            result.SkippedOrInaccessible++;
                            continue;
                        }
                        catch (IOException)
                        {
                            result.SkippedOrInaccessible++;
                            continue;
                        }

                        if ((entryAttrs & FileAttributes.Directory) != 0)
                        {
                            if ((entryAttrs & FileAttributes.ReparsePoint) != 0)
                            {
                                result.ReparseSkippedCount++;
                                result.SkippedOrInaccessible++;
                            }
                            else
                            {
                                stack.Push(entry.FullName);
                            }
                            continue;
                        }

                        result.FilesFound++;
                        InspectCandidateFile(entry.FullName, rootPrefix, verified.CanonicalPath, canonicalPrefix, verified.Kind, cutoff, result);

                        if (onProgress != null && result.FilesFound - lastReportedFiles >= 64)
                        {
                            lastReportedFiles = result.FilesFound;
                            ReportProgress(onProgress, result);
                        }
                    }
                }
                catch (UnauthorizedAccessException)
                {
                    result.AccessDeniedCount++;
                    result.SkippedOrInaccessible++;
                    if (wasRoot && result.FilesFound == 0)
                    {
                        result.Status = TempRootStatus.AccessDenied;
                        result.DetailMessage = "Access denied by Windows.";
                        return result;
                    }
                }
                catch (IOException)
                {
                    result.SkippedOrInaccessible++;
                }
            }

            if (onProgress != null) ReportProgress(onProgress, result);
            ClassifyResult(result);
            return result;
        }

        private static void ReportProgress(Action<TempScanProgress> onProgress, TempRootScanResult result)
        {
            onProgress(new TempScanProgress
            {
                Kind = result.Root.Kind,
                FilesFound = result.FilesFound,
                EligibleCount = result.EligibleCount,
                EligibleBytes = result.EligibleBytes,
                SkippedOrInaccessible = result.SkippedOrInaccessible
            });
        }

        private static void InspectCandidateFile(
            string path,
            string rootPrefix,
            string rootCanonical,
            string canonicalPrefix,
            TempRootKind kind,
            long cutoff,
            TempRootScanResult result)
        {
            using (var file = CreateFile(path, ReadAttributes, ShareAll, IntPtr.Zero, OpenExisting, OpenReparsePoint, IntPtr.Zero))
            {
                if (file.IsInvalid)
                {
                    int err = Marshal.GetLastWin32Error();
                    if (err == ErrorAccessDenied) result.AccessDeniedCount++;
                    result.SkippedOrInaccessible++;
                    return;
                }

                FileData data;
                if (!GetFileInformationByHandle(file, out data))
                {
                    result.SkippedOrInaccessible++;
                    return;
                }

                var attrs = (FileAttributes)data.Attributes;
                if ((attrs & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                {
                    result.ReparseSkippedCount++;
                    result.SkippedOrInaccessible++;
                    return;
                }

                string canonical = ReadCanonicalPath(file);
                string expected = @"\\?\" + ResolveLongPath(path);
                if (string.IsNullOrEmpty(canonical) ||
                    !string.Equals(canonical, expected, StringComparison.OrdinalIgnoreCase) ||
                    !canonical.StartsWith(canonicalPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    result.ReparseSkippedCount++;
                    result.SkippedOrInaccessible++;
                    return;
                }

                if (!string.Equals(Path.GetExtension(path), ".tmp", StringComparison.OrdinalIgnoreCase))
                {
                    result.ExcludedByExtension++;
                    return;
                }

                long write = ((long)data.Write.dwHighDateTime << 32) | (uint)data.Write.dwLowDateTime;
                if (write > cutoff)
                {
                    result.ExcludedByAge++;
                    return;
                }

                if ((attrs & ExcludedFileAttributes) != 0 || data.Links != 1)
                {
                    result.ExcludedByAttributesOrLinks++;
                    return;
                }

                long size = ((long)data.SizeHigh << 32) | data.SizeLow;
                string relative = path.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase)
                    ? path.Substring(rootPrefix.Length)
                    : Path.GetFileName(path);

                result.EligibleCount++;
                result.EligibleBytes += size;
                result.EligibleFiles.Add(new TempFile
                {
                    RootKind = kind,
                    RootCanonicalPath = rootCanonical,
                    Path = path,
                    RelativePath = relative,
                    LastWrite = write,
                    Volume = data.Volume,
                    IndexHigh = data.IndexHigh,
                    IndexLow = data.IndexLow,
                    Size = size,
                    IsSelected = false
                });
            }
        }

        private static bool VerifyDirectoryInsideRoot(string dirPath, string canonicalPrefix, out bool accessDenied)
        {
            accessDenied = false;
            using (var handle = CreateFile(dirPath, ReadAttributes, ShareAll, IntPtr.Zero, OpenExisting, OpenReparsePoint | BackupSemantics, IntPtr.Zero))
            {
                if (handle.IsInvalid)
                {
                    accessDenied = Marshal.GetLastWin32Error() == ErrorAccessDenied;
                    return false;
                }
                FileData data;
                if (!GetFileInformationByHandle(handle, out data)) return false;
                var attrs = (FileAttributes)data.Attributes;
                if ((attrs & FileAttributes.Directory) == 0 || (attrs & FileAttributes.ReparsePoint) != 0)
                    return false;

                string canonical = ReadCanonicalPath(handle);
                string expected = @"\\?\" + ResolveLongPath(TrimTrailingSeparator(dirPath));
                return !string.IsNullOrEmpty(canonical) &&
                       string.Equals(canonical, expected, StringComparison.OrdinalIgnoreCase) &&
                       canonical.StartsWith(canonicalPrefix, StringComparison.OrdinalIgnoreCase);
            }
        }

        private static void ClassifyResult(TempRootScanResult result)
        {
            if (result.EligibleCount > 0)
            {
                result.Status = TempRootStatus.EligibleFound;
                string filterSummary = BuildFilterSummary(result);
                result.DetailMessage = string.IsNullOrEmpty(filterSummary)
                    ? "Ready for selection."
                    : filterSummary;
                return;
            }

            if (result.FilesFound == 0)
            {
                if (result.AccessDeniedCount > 0 && result.ReparseSkippedCount == 0 && result.SkippedOrInaccessible == result.AccessDeniedCount)
                {
                    result.Status = TempRootStatus.PartialAccess;
                    result.DetailMessage = "Folder empty to current access; Windows denied access to " +
                        result.AccessDeniedCount + " subfolder(s).";
                }
                else if (result.SkippedOrInaccessible > 0)
                {
                    result.Status = TempRootStatus.PartialAccess;
                    result.DetailMessage = "0 ordinary files found; " + result.SkippedOrInaccessible + " link/inaccessible item(s) skipped.";
                }
                else
                {
                    result.Status = TempRootStatus.Empty;
                    result.DetailMessage = "Empty folder — 0 files found.";
                }
                return;
            }

            result.Status = TempRootStatus.NoEligibleFiles;
            string reasons = BuildFilterSummary(result);
            result.DetailMessage = string.IsNullOrEmpty(reasons)
                ? "No files matched the 7-day .tmp policy."
                : reasons;
        }

        private static string BuildFilterSummary(TempRootScanResult result)
        {
            var parts = new List<string>();
            if (result.ExcludedByExtension > 0)
                parts.Add(result.ExcludedByExtension + " non-.tmp");
            if (result.ExcludedByAge > 0)
                parts.Add(result.ExcludedByAge + " newer than 7 days");
            if (result.ExcludedByAttributesOrLinks > 0)
                parts.Add(result.ExcludedByAttributesOrLinks + " protected/linked");
            if (result.AccessDeniedCount > 0)
                parts.Add(result.AccessDeniedCount + " access denied");
            if (result.ReparseSkippedCount > 0)
                parts.Add(result.ReparseSkippedCount + " junction/link skipped");
            if (parts.Count == 0) return string.Empty;
            return "Excluded: " + string.Join(", ", parts.ToArray());
        }

        internal static CleanupResult Clean(IEnumerable<TempFile> items, CancellationToken token)
        {
            var result = new CleanupResult();
            if (items == null) return result;

            var validatedRoots = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            long cutoff = DateTime.UtcNow.AddDays(-7).ToFileTimeUtc();

            foreach (var item in items)
            {
                token.ThrowIfCancellationRequested();
                if (item == null || !item.IsSelected) continue;

                if (string.IsNullOrEmpty(item.RootCanonicalPath))
                {
                    result.Skipped++;
                    continue;
                }

                string rootPath = item.RootCanonicalPath.StartsWith(@"\\?\", StringComparison.Ordinal)
                    ? item.RootCanonicalPath.Substring(4)
                    : item.RootCanonicalPath;
                bool rootOk;
                if (!validatedRoots.TryGetValue(rootPath, out rootOk))
                {
                    var checkedRoot = ValidateRoot(rootPath, item.RootKind, "Temp", false, false);
                    rootOk = checkedRoot.IsValid && string.Equals(checkedRoot.CanonicalPath, item.RootCanonicalPath, StringComparison.OrdinalIgnoreCase);
                    validatedRoots[rootPath] = rootOk;
                }

                if (!rootOk)
                {
                    result.Skipped++;
                    continue;
                }

                using (var file = CreateFile(item.Path, ReadAttributes | DeleteAccess, 0, IntPtr.Zero, OpenExisting, OpenReparsePoint, IntPtr.Zero))
                {
                    if (file.IsInvalid)
                    {
                        result.Skipped++;
                        continue;
                    }

                    FileData data;
                    if (!GetFileInformationByHandle(file, out data))
                    {
                        result.Skipped++;
                        continue;
                    }

                    var attrs = (FileAttributes)data.Attributes;
                    if ((attrs & ExcludedFileAttributes) != 0 || data.Links != 1)
                    {
                        result.Skipped++;
                        continue;
                    }

                    if (!string.Equals(Path.GetExtension(item.Path), ".tmp", StringComparison.OrdinalIgnoreCase))
                    {
                        result.Skipped++;
                        continue;
                    }

                    long write = ((long)data.Write.dwHighDateTime << 32) | (uint)data.Write.dwLowDateTime;
                    long size = ((long)data.SizeHigh << 32) | data.SizeLow;
                    if (write > cutoff ||
                        data.Volume != item.Volume ||
                        data.IndexHigh != item.IndexHigh ||
                        data.IndexLow != item.IndexLow ||
                        write != item.LastWrite ||
                        size != item.Size)
                    {
                        result.Skipped++;
                        continue;
                    }

                    string canonical = ReadCanonicalPath(file);
                    string expected = @"\\?\" + ResolveLongPath(item.Path);
                    if (string.IsNullOrEmpty(canonical) ||
                        !string.Equals(canonical, expected, StringComparison.OrdinalIgnoreCase) ||
                        !canonical.StartsWith(item.RootCanonicalPath + "\\", StringComparison.OrdinalIgnoreCase))
                    {
                        result.Skipped++;
                        continue;
                    }

                    byte delete = 1;
                    if (!SetFileInformationByHandle(file, 4, ref delete, 1))
                    {
                        result.Skipped++;
                        continue;
                    }

                    result.Removed++;
                    result.Bytes += size;
                    result.RemovedItems.Add(item);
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

        private static string ReadCanonicalPath(SafeFileHandle handle)
        {
            var actual = new StringBuilder(32768);
            uint length = GetFinalPathNameByHandle(handle, actual, (uint)actual.Capacity, 0);
            if (length == 0 || length >= actual.Capacity) return null;
            return actual.ToString();
        }

        private static string ResolveLongPath(string path)
        {
            var longBuf = new StringBuilder(32768);
            uint len = GetLongPathName(path, longBuf, (uint)longBuf.Capacity);
            if (len > 0 && len < longBuf.Capacity)
                return TrimTrailingSeparator(longBuf.ToString());
            return TrimTrailingSeparator(path);
        }

        private static string NormalizeEnvPath(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            try
            {
                string expanded = Environment.ExpandEnvironmentVariables(raw.Trim());
                if (!Path.IsPathRooted(expanded)) return string.Empty;
                return TrimTrailingSeparator(Path.GetFullPath(expanded));
            }
            catch (Exception)
            {
                return string.Empty;
            }
        }

        private static string FirstNonEmpty(string first, string second)
        {
            return !string.IsNullOrEmpty(first) ? first : second;
        }

        private static string TrimTrailingSeparator(string path)
        {
            if (string.IsNullOrEmpty(path)) return string.Empty;
            string root = Path.GetPathRoot(path);
            if (string.Equals(path, root, StringComparison.OrdinalIgnoreCase)) return path;
            return path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        private static bool SamePath(string left, string right)
        {
            if (string.IsNullOrEmpty(left) || string.IsNullOrEmpty(right)) return false;
            return string.Equals(TrimTrailingSeparator(left), TrimTrailingSeparator(right), StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsDifferentUserProfilePath(string candidate, string currentLocalAppData)
        {
            string currentRoot = TryGetUserProfileFromLocalAppData(currentLocalAppData);
            if (string.IsNullOrEmpty(currentRoot)) return false;

            string usersDir = Path.GetDirectoryName(currentRoot);
            if (string.IsNullOrEmpty(usersDir)) return false;

            string usersPrefix = TrimTrailingSeparator(usersDir) + "\\";
            if (!candidate.StartsWith(usersPrefix, StringComparison.OrdinalIgnoreCase)) return false;

            string currentPrefix = TrimTrailingSeparator(currentRoot) + "\\";
            return !candidate.StartsWith(currentPrefix, StringComparison.OrdinalIgnoreCase) &&
                   !SamePath(candidate, currentRoot);
        }

        private static string TryGetUserProfileFromLocalAppData(string localAppData)
        {
            try
            {
                string appData = Path.GetDirectoryName(TrimTrailingSeparator(localAppData));
                if (string.IsNullOrEmpty(appData)) return string.Empty;
                return Path.GetDirectoryName(appData) ?? string.Empty;
            }
            catch (Exception)
            {
                return string.Empty;
            }
        }

        private static bool IsProtectedSystemOrProfileRoot(string normalizedPath)
        {
            Environment.SpecialFolder[] protectedFolders = {
                Environment.SpecialFolder.Windows,
                Environment.SpecialFolder.System,
                Environment.SpecialFolder.SystemX86,
                Environment.SpecialFolder.ProgramFiles,
                Environment.SpecialFolder.ProgramFilesX86,
                Environment.SpecialFolder.CommonProgramFiles,
                Environment.SpecialFolder.CommonProgramFilesX86,
                Environment.SpecialFolder.CommonApplicationData,
                Environment.SpecialFolder.UserProfile,
                Environment.SpecialFolder.ApplicationData,
                Environment.SpecialFolder.LocalApplicationData,
                Environment.SpecialFolder.MyDocuments,
                Environment.SpecialFolder.DesktopDirectory
            };

            foreach (var folder in protectedFolders)
            {
                string folderPath = NormalizeEnvPath(Environment.GetFolderPath(folder));
                if (!string.IsNullOrEmpty(folderPath) && SamePath(normalizedPath, folderPath))
                    return true;
            }

            string sysRoot = NormalizeEnvPath(Environment.ExpandEnvironmentVariables("%SystemRoot%"));
            if (!string.IsNullOrEmpty(sysRoot) && SamePath(normalizedPath, sysRoot))
                return true;

            string system32 = string.IsNullOrEmpty(sysRoot) ? string.Empty : Path.Combine(sysRoot, "System32");
            if (!string.IsNullOrEmpty(system32) && SamePath(normalizedPath, system32))
                return true;

            string userProfile = NormalizeEnvPath(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            string usersRoot = string.IsNullOrEmpty(userProfile) ? string.Empty : NormalizeEnvPath(Path.GetDirectoryName(userProfile));
            if (!string.IsNullOrEmpty(usersRoot) && SamePath(normalizedPath, usersRoot))
                return true;

            return false;
        }
    }
}
