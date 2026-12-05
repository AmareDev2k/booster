using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

namespace Amare
{
    /// <summary>
    /// Outcome of a single on-demand Direct3D 11 feature level query.
    /// </summary>
    internal struct GraphicsFeatureQueryResult
    {
        internal bool Success;
        internal uint FeatureLevel;
        internal string Display;

        internal static GraphicsFeatureQueryResult Succeeded(uint featureLevel)
        {
            return new GraphicsFeatureQueryResult
            {
                Success = true,
                FeatureLevel = featureLevel,
                Display = GraphicsInfo.FormatFeatureLevel(featureLevel)
            };
        }

        internal static GraphicsFeatureQueryResult Failed(int hresult)
        {
            return new GraphicsFeatureQueryResult
            {
                Success = false,
                FeatureLevel = 0,
                Display = "Unavailable"
            };
        }
    }

    internal delegate GraphicsFeatureQueryResult D3dFeatureLevelProbe(IntPtr adapterPtr);

    /// <summary>
    /// Snapshot describing a single DXGI graphics adapter and any verified Windows preference context.
    /// </summary>
    [Obfuscation(Feature = "renaming", Exclude = true, ApplyToMembers = true)]
    internal sealed class GraphicsAdapterInfo
    {
        public string Name { get; set; }
        public uint VendorId { get; set; }
        public uint DeviceId { get; set; }
        public uint SubSysId { get; set; }
        public uint Revision { get; set; }
        public uint LuidLow { get; set; }
        public int LuidHigh { get; set; }
        public string LuidKey { get; set; }
        public ulong DedicatedVideoMemoryBytes { get; set; }
        public ulong DedicatedSystemMemoryBytes { get; set; }
        public ulong SharedSystemMemoryBytes { get; set; }
        public string DedicatedVideoMemoryDisplay { get; set; }
        public string SharedSystemMemoryDisplay { get; set; }
        public bool IsSoftware { get; set; }
        public string AdapterKindLabel { get; set; }
        public bool FeatureLevelQueried { get; set; }
        public bool FeatureLevelFromCache { get; set; }
        public string FeatureLevelDisplay { get; set; }
        public string AssignmentNote { get; set; }
        public bool HasPreferenceEvidence { get; set; }

        public string VendorDeviceLabel
        {
            get { return string.Format(CultureInfo.InvariantCulture, "VEN_{0:X4} · DEV_{1:X4} · LUID {2}", VendorId, DeviceId, LuidKey); }
        }
    }

    /// <summary>
    /// Immutable snapshot of all enumerated DXGI graphics adapters and assignment evidence.
    /// </summary>
    internal sealed class GraphicsReport
    {
        public IList<GraphicsAdapterInfo> Adapters { get; set; }
        public int HardwareAdapterCount { get; set; }
        public string CompactSummary { get; set; }
        public string AssignmentSummary { get; set; }
        public string DiagnosticError { get; set; }
    }

    /// <summary>
    /// Enumerates DXGI display adapters and runs on-demand cached Direct3D 11 feature level checks.
    /// Native COM interfaces are created in-process and released immediately in finally blocks.
    /// </summary>
    internal static class GraphicsInfo
    {
        private const int S_OK = 0;
        private const int DXGI_ERROR_NOT_FOUND = unchecked((int)0x887A0002);
        private const int E_INVALIDARG = unchecked((int)0x80070057);
        private const uint DXGI_ADAPTER_FLAG_SOFTWARE = 2;
        private const int D3D_DRIVER_TYPE_UNKNOWN = 0;
        private const uint D3D11_SDK_VERSION = 7;

        private const int VTable_IDXGIFactory1_EnumAdapters1 = 12;
        private const int VTable_IDXGIFactory6_EnumAdapterByGpuPreference = 29;
        private const int VTable_IDXGIAdapter1_GetDesc1 = 10;

        private const uint GPU_PREF_MIN_POWER = 1;
        private const uint GPU_PREF_HIGH_PERF = 2;

        private static readonly Guid IID_IDXGIFactory1 = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
        private static readonly Guid IID_IDXGIFactory6 = new Guid("c1b6694f-ff09-44a9-b03c-77900a0a1d17");
        private static readonly Guid IID_IDXGIAdapter1 = new Guid("29038f61-3839-4626-91fd-086879011a05");

        private static readonly uint[] AllFeatureLevels = new uint[]
        {
            0xc100, // 12_1
            0xc000, // 12_0
            0xb100, // 11_1
            0xb000, // 11_0
            0xa100, // 10_1
            0xa000, // 10_0
            0x9300, // 9_3
            0x9200, // 9_2
            0x9100  // 9_1
        };

        private static readonly uint[] LegacyFeatureLevels = new uint[]
        {
            0xb000, // 11_0
            0xa100, // 10_1
            0xa000, // 10_0
            0x9300, // 9_3
            0x9200, // 9_2
            0x9100  // 9_1
        };

        private static readonly object CacheSync = new object();
        private static readonly Dictionary<string, string> FeatureLevelCache =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private static int openNativeHandleCount;
        private static int lastD3d11CreateCount;

        internal static int OpenNativeHandleCount
        {
            get { return Thread.VolatileRead(ref openNativeHandleCount); }
        }

        internal static int LastD3d11CreateCount
        {
            get { return Thread.VolatileRead(ref lastD3d11CreateCount); }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct LUID
        {
            public uint LowPart;
            public int HighPart;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DXGI_ADAPTER_DESC1
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string Description;
            public uint VendorId;
            public uint DeviceId;
            public uint SubSysId;
            public uint Revision;
            public UIntPtr DedicatedVideoMemory;
            public UIntPtr DedicatedSystemMemory;
            public UIntPtr SharedSystemMemory;
            public LUID AdapterLuid;
            public uint Flags;
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int EnumAdapters1Delegate(IntPtr factoryPtr, uint adapterIndex, out IntPtr adapterPtr);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int EnumAdapterByGpuPreferenceDelegate(
            IntPtr factory6Ptr,
            uint adapterIndex,
            uint gpuPreference,
            ref Guid riid,
            out IntPtr adapterPtr);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int GetDesc1Delegate(IntPtr adapterPtr, out DXGI_ADAPTER_DESC1 desc);

        [DllImport("dxgi.dll", ExactSpelling = true, CallingConvention = CallingConvention.StdCall)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr ppFactory);

        [DllImport("d3d11.dll", ExactSpelling = true, CallingConvention = CallingConvention.StdCall)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int D3D11CreateDevice(
            IntPtr pAdapter,
            int driverType,
            IntPtr software,
            uint flags,
            [In] uint[] pFeatureLevels,
            uint featureLevels,
            uint sdkVersion,
            out IntPtr ppDevice,
            out uint pFeatureLevel,
            out IntPtr ppImmediateContext);

        /// <summary>
        /// Clears cached D3D11 feature-level results so subsequent on-demand opens query hardware again.
        /// </summary>
        internal static void ClearFeatureLevelCache()
        {
            lock (CacheSync)
            {
                FeatureLevelCache.Clear();
            }
        }

        /// <summary>
        /// Enumerates DXGI graphics adapters and optionally queries uncached hardware D3D11 feature levels.
        /// </summary>
        internal static GraphicsReport LoadAdapters(bool queryFeatureLevels, string[] targetPlayerPaths)
        {
            return LoadAdaptersWithCustomD3dQuery(queryFeatureLevels, targetPlayerPaths, ProbeD3d11FeatureLevelNative);
        }

        internal static GraphicsReport LoadAdaptersWithCustomD3dQuery(
            bool queryFeatureLevels,
            string[] targetPlayerPaths,
            D3dFeatureLevelProbe probe)
        {
            if (probe == null) probe = ProbeD3d11FeatureLevelNative;
            if (queryFeatureLevels)
            {
                Interlocked.Exchange(ref lastD3d11CreateCount, 0);
            }

            var adapters = new List<GraphicsAdapterInfo>();
            var report = new GraphicsReport
            {
                Adapters = adapters
            };

            IntPtr factory1 = IntPtr.Zero;
            IntPtr factory6 = IntPtr.Zero;
            Guid factoryGuid = IID_IDXGIFactory1;

            try
            {
                int hr = CreateDXGIFactory1(ref factoryGuid, out factory1);
                if (hr != S_OK || factory1 == IntPtr.Zero)
                {
                    if (factory1 != IntPtr.Zero)
                    {
                        Interlocked.Increment(ref openNativeHandleCount);
                        ReleaseComPtr(ref factory1);
                    }
                    report.DiagnosticError = string.Format(
                        CultureInfo.InvariantCulture,
                        "DXGI enumeration unavailable (CreateDXGIFactory1 failed: 0x{0:X8}).",
                        hr);
                    report.CompactSummary = "DXGI unavailable";
                    report.AssignmentSummary = "Adapter enumeration failed.";
                    return report;
                }

                Interlocked.Increment(ref openNativeHandleCount);

                Guid iidFactory6 = IID_IDXGIFactory6;
                int qiHr = Marshal.QueryInterface(factory1, ref iidFactory6, out factory6);
                if (qiHr == S_OK && factory6 != IntPtr.Zero)
                {
                    Interlocked.Increment(ref openNativeHandleCount);
                }
                else
                {
                    factory6 = IntPtr.Zero;
                }

                var enumAdapters = GetVTableDelegate<EnumAdapters1Delegate>(factory1, VTable_IDXGIFactory1_EnumAdapters1);
                var preferenceMatches = ResolvePlayerGpuPreferences(factory6, targetPlayerPaths);

                uint index = 0;
                while (true)
                {
                    IntPtr adapterPtr = IntPtr.Zero;
                    int enumHr = enumAdapters(factory1, index, out adapterPtr);
                    if (enumHr == DXGI_ERROR_NOT_FOUND || enumHr != S_OK || adapterPtr == IntPtr.Zero)
                    {
                        if (adapterPtr != IntPtr.Zero)
                        {
                            Interlocked.Increment(ref openNativeHandleCount);
                            ReleaseComPtr(ref adapterPtr);
                        }
                        break;
                    }

                    Interlocked.Increment(ref openNativeHandleCount);
                    try
                    {
                        DXGI_ADAPTER_DESC1 desc;
                        if (TryGetDesc1(adapterPtr, out desc))
                        {
                            GraphicsAdapterInfo item = BuildAdapterInfo(desc, adapterPtr, queryFeatureLevels, probe, preferenceMatches);
                            adapters.Add(item);
                            if (!item.IsSoftware) report.HardwareAdapterCount++;
                        }
                    }
                    finally
                    {
                        ReleaseComPtr(ref adapterPtr);
                    }

                    index++;
                }

                report.CompactSummary = BuildCompactSummary(adapters);
                report.AssignmentSummary = BuildAssignmentSummary(adapters, targetPlayerPaths, preferenceMatches);
                return report;
            }
            catch (DllNotFoundException ex)
            {
                report.DiagnosticError = "DirectX system DLL unavailable: " + ex.Message;
                report.CompactSummary = "DXGI unavailable";
                report.AssignmentSummary = "Windows graphics enumeration could not load dxgi.dll.";
                return report;
            }
            catch (EntryPointNotFoundException ex)
            {
                report.DiagnosticError = "DirectX entry point unavailable: " + ex.Message;
                report.CompactSummary = "DXGI unavailable";
                report.AssignmentSummary = "Windows graphics enumeration entry point missing.";
                return report;
            }
            finally
            {
                ReleaseComPtr(ref factory6);
                ReleaseComPtr(ref factory1);
            }
        }

        private static GraphicsAdapterInfo BuildAdapterInfo(
            DXGI_ADAPTER_DESC1 desc,
            IntPtr adapterPtr,
            bool queryFeatureLevels,
            D3dFeatureLevelProbe probe,
            PreferenceResolution preferenceMatches)
        {
            bool isSoftware = (desc.Flags & DXGI_ADAPTER_FLAG_SOFTWARE) != 0;
            string name = string.IsNullOrEmpty(desc.Description) ? "Unnamed adapter" : desc.Description.Trim();
            string luidKey = BuildLuidKey(desc.AdapterLuid);
            string cacheKey = BuildCacheKey(desc, luidKey);

            ulong dedVram = (ulong)desc.DedicatedVideoMemory;
            ulong dedSys = (ulong)desc.DedicatedSystemMemory;
            ulong sharedSys = (ulong)desc.SharedSystemMemory;

            var item = new GraphicsAdapterInfo
            {
                Name = name,
                VendorId = desc.VendorId,
                DeviceId = desc.DeviceId,
                SubSysId = desc.SubSysId,
                Revision = desc.Revision,
                LuidLow = desc.AdapterLuid.LowPart,
                LuidHigh = desc.AdapterLuid.HighPart,
                LuidKey = luidKey,
                DedicatedVideoMemoryBytes = dedVram,
                DedicatedSystemMemoryBytes = dedSys,
                SharedSystemMemoryBytes = sharedSys,
                DedicatedVideoMemoryDisplay = FormatMemory(dedVram),
                SharedSystemMemoryDisplay = FormatMemory(sharedSys),
                IsSoftware = isSoftware,
                AdapterKindLabel = isSoftware ? "Software" : "Hardware",
                FeatureLevelDisplay = isSoftware ? "Software adapter" : "Not queried",
                AssignmentNote = "Unverified (no active player GPU evidence)"
            };

            if (!isSoftware)
            {
                PopulateFeatureLevel(item, cacheKey, adapterPtr, queryFeatureLevels, probe);
            }

            string matchedRuleNote;
            if (preferenceMatches.NotesByLuid.TryGetValue(luidKey, out matchedRuleNote))
            {
                item.AssignmentNote = matchedRuleNote;
                item.HasPreferenceEvidence = true;
            }

            return item;
        }

        private static void PopulateFeatureLevel(
            GraphicsAdapterInfo item,
            string cacheKey,
            IntPtr adapterPtr,
            bool queryFeatureLevels,
            D3dFeatureLevelProbe probe)
        {
            string cached;
            lock (CacheSync)
            {
                if (FeatureLevelCache.TryGetValue(cacheKey, out cached))
                {
                    item.FeatureLevelDisplay = cached;
                    item.FeatureLevelQueried = true;
                    item.FeatureLevelFromCache = true;
                    return;
                }
            }

            if (!queryFeatureLevels)
            {
                item.FeatureLevelDisplay = "Not queried (on demand)";
                item.FeatureLevelQueried = false;
                item.FeatureLevelFromCache = false;
                return;
            }

            Interlocked.Increment(ref lastD3d11CreateCount);
            GraphicsFeatureQueryResult probed = probe(adapterPtr);
            item.FeatureLevelQueried = true;
            item.FeatureLevelFromCache = false;
            item.FeatureLevelDisplay = probed.Success && !string.IsNullOrEmpty(probed.Display)
                ? probed.Display
                : "Unavailable";

            if (probed.Success && !string.IsNullOrEmpty(probed.Display))
            {
                lock (CacheSync)
                {
                    FeatureLevelCache[cacheKey] = probed.Display;
                }
            }
        }

        private static GraphicsFeatureQueryResult ProbeD3d11FeatureLevelNative(IntPtr adapterPtr)
        {
            IntPtr devicePtr = IntPtr.Zero;
            IntPtr contextPtr = IntPtr.Zero;
            uint level = 0;

            try
            {
                int hr = D3D11CreateDevice(
                    adapterPtr,
                    D3D_DRIVER_TYPE_UNKNOWN,
                    IntPtr.Zero,
                    0,
                    AllFeatureLevels,
                    (uint)AllFeatureLevels.Length,
                    D3D11_SDK_VERSION,
                    out devicePtr,
                    out level,
                    out contextPtr);

                RegisterNonZeroComPtr(devicePtr);
                RegisterNonZeroComPtr(contextPtr);

                if (hr == E_INVALIDARG)
                {
                    ReleaseComPtr(ref contextPtr);
                    ReleaseComPtr(ref devicePtr);
                    level = 0;

                    hr = D3D11CreateDevice(
                        adapterPtr,
                        D3D_DRIVER_TYPE_UNKNOWN,
                        IntPtr.Zero,
                        0,
                        LegacyFeatureLevels,
                        (uint)LegacyFeatureLevels.Length,
                        D3D11_SDK_VERSION,
                        out devicePtr,
                        out level,
                        out contextPtr);

                    RegisterNonZeroComPtr(devicePtr);
                    RegisterNonZeroComPtr(contextPtr);
                }

                if (hr != S_OK || level == 0)
                {
                    return GraphicsFeatureQueryResult.Failed(hr);
                }

                return GraphicsFeatureQueryResult.Succeeded(level);
            }
            catch
            {
                return GraphicsFeatureQueryResult.Failed(-1);
            }
            finally
            {
                ReleaseComPtr(ref contextPtr);
                ReleaseComPtr(ref devicePtr);
            }
        }

        private static void RegisterNonZeroComPtr(IntPtr ptr)
        {
            if (ptr != IntPtr.Zero)
            {
                Interlocked.Increment(ref openNativeHandleCount);
            }
        }

        private static void ReleaseComPtr(ref IntPtr ptr)
        {
            if (ptr != IntPtr.Zero)
            {
                Marshal.Release(ptr);
                ptr = IntPtr.Zero;
                Interlocked.Decrement(ref openNativeHandleCount);
            }
        }

        private static TDelegate GetVTableDelegate<TDelegate>(IntPtr comPtr, int slotIndex) where TDelegate : class
        {
            IntPtr vtable = Marshal.ReadIntPtr(comPtr);
            IntPtr fnPtr = Marshal.ReadIntPtr(vtable, slotIndex * IntPtr.Size);
            return Marshal.GetDelegateForFunctionPointer(fnPtr, typeof(TDelegate)) as TDelegate;
        }

        private static bool TryGetDesc1(IntPtr adapterPtr, out DXGI_ADAPTER_DESC1 desc)
        {
            var getDesc = GetVTableDelegate<GetDesc1Delegate>(adapterPtr, VTable_IDXGIAdapter1_GetDesc1);
            return getDesc(adapterPtr, out desc) == S_OK;
        }

        private sealed class PreferenceResolution
        {
            internal readonly Dictionary<string, string> NotesByLuid =
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            internal readonly List<string> SummaryLines = new List<string>();
        }

        private static PreferenceResolution ResolvePlayerGpuPreferences(IntPtr factory6, string[] targetPlayerPaths)
        {
            var resolution = new PreferenceResolution();
            if (targetPlayerPaths == null || targetPlayerPaths.Length == 0) return resolution;

            var prefMap = ReadUserGpuPreferencesRegistry();
            foreach (string rawPath in targetPlayerPaths)
            {
                if (string.IsNullOrEmpty(rawPath)) continue;
                string fileName = Path.GetFileName(rawPath);
                uint prefValue;
                if (!prefMap.TryGetValue(rawPath, out prefValue)) continue;

                if (prefValue == 0)
                {
                    resolution.SummaryLines.Add(fileName + ": Windows lets the OS choose automatically (no pinned GPU rule).");
                    continue;
                }
                if (prefValue == 3)
                {
                    resolution.SummaryLines.Add(fileName + ": Windows Specific GPU preference configured (GpuPreference=3; per-adapter runtime telemetry unavailable).");
                    continue;
                }
                if (prefValue != GPU_PREF_MIN_POWER && prefValue != GPU_PREF_HIGH_PERF)
                {
                    resolution.SummaryLines.Add(string.Format(
                        CultureInfo.InvariantCulture,
                        "{0}: Windows GPU preference code ({1}) is configured in UserGpuPreferences.",
                        fileName,
                        prefValue));
                    continue;
                }

                string prefLabel = prefValue == GPU_PREF_HIGH_PERF ? "High performance" : "Power saving";
                LUID matchedLuid;
                if (TryResolveLuidByGpuPreference(factory6, prefValue, out matchedLuid))
                {
                    string luidKey = BuildLuidKey(matchedLuid);
                    string note = string.Format(
                        CultureInfo.InvariantCulture,
                        "Windows DirectX rule: {0} for {1} (runtime active GPU not telemetry-verified)",
                        prefLabel,
                        fileName);
                    string existingNote;
                    if (resolution.NotesByLuid.TryGetValue(luidKey, out existingNote))
                    {
                        if (existingNote.IndexOf(note, StringComparison.OrdinalIgnoreCase) < 0)
                        {
                            resolution.NotesByLuid[luidKey] = existingNote + " | " + note;
                        }
                    }
                    else
                    {
                        resolution.NotesByLuid[luidKey] = note;
                    }
                    resolution.SummaryLines.Add(note);
                }
                else
                {
                    resolution.SummaryLines.Add(string.Format(
                        CultureInfo.InvariantCulture,
                        "{0}: Windows DirectX preference '{1}' found, but DXGI 1.6 adapter ranking is unavailable.",
                        fileName,
                        prefLabel));
                }
            }

            return resolution;
        }

        private static Dictionary<string, uint> ReadUserGpuPreferencesRegistry()
        {
            var map = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\DirectX\UserGpuPreferences", false))
                {
                    if (key == null) return map;
                    foreach (string valueName in key.GetValueNames())
                    {
                        if (string.IsNullOrEmpty(valueName)) continue;
                        string raw = key.GetValue(valueName) as string;
                        uint pref;
                        if (!string.IsNullOrEmpty(raw) && TryParseGpuPreference(raw, out pref))
                        {
                            map[valueName] = pref;
                        }
                    }
                }
            }
            catch
            {
                // Registry unreadable or restricted: report unverified instead of failing adapter listing.
            }
            return map;
        }

        private static bool TryParseGpuPreference(string raw, out uint preference)
        {
            preference = 0;
            const string token = "GpuPreference=";
            int idx = raw.IndexOf(token, StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return false;
            int start = idx + token.Length;
            int end = raw.IndexOf(';', start);
            string digits = (end >= 0 ? raw.Substring(start, end - start) : raw.Substring(start)).Trim();
            return uint.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out preference);
        }

        private static bool TryResolveLuidByGpuPreference(IntPtr factory6, uint gpuPreference, out LUID luid)
        {
            luid = new LUID();
            if (factory6 == IntPtr.Zero) return false;

            IntPtr adapterPtr = IntPtr.Zero;
            try
            {
                var enumByPref = GetVTableDelegate<EnumAdapterByGpuPreferenceDelegate>(
                    factory6, VTable_IDXGIFactory6_EnumAdapterByGpuPreference);
                Guid iidAdapter = IID_IDXGIAdapter1;
                int hr = enumByPref(factory6, 0, gpuPreference, ref iidAdapter, out adapterPtr);
                if (hr != S_OK || adapterPtr == IntPtr.Zero)
                {
                    RegisterNonZeroComPtr(adapterPtr);
                    ReleaseComPtr(ref adapterPtr);
                    return false;
                }

                Interlocked.Increment(ref openNativeHandleCount);
                DXGI_ADAPTER_DESC1 desc;
                if (!TryGetDesc1(adapterPtr, out desc)) return false;
                luid = desc.AdapterLuid;
                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                ReleaseComPtr(ref adapterPtr);
            }
        }

        private static string BuildCompactSummary(IList<GraphicsAdapterInfo> adapters)
        {
            if (adapters == null || adapters.Count == 0) return "No DXGI adapters found";

            var seen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            var names = new List<string>();
            foreach (GraphicsAdapterInfo a in adapters)
            {
                if (!a.IsSoftware && !seen.ContainsKey(a.Name))
                {
                    seen.Add(a.Name, true);
                    names.Add(a.Name);
                }
            }
            if (names.Count == 0) return "Software display only";
            if (names.Count == 1) return names[0];
            if (names.Count == 2) return names.Count.ToString(CultureInfo.InvariantCulture) + " GPUs · " + names[0] + " + " + names[1];
            return names.Count.ToString(CultureInfo.InvariantCulture) + " GPUs · " + names[0] + " + " + (names.Count - 1) + " more";
        }

        private static string BuildAssignmentSummary(
            IList<GraphicsAdapterInfo> adapters,
            string[] targetPlayerPaths,
            PreferenceResolution resolution)
        {
            if (resolution.SummaryLines.Count > 0)
            {
                return string.Join(" ", resolution.SummaryLines.ToArray());
            }

            if (targetPlayerPaths != null && targetPlayerPaths.Length > 0)
            {
                return "No Windows DirectX GPU preference rule was found for the current target executable; active runtime GPU is not verified.";
            }

            if (adapters != null && adapters.Count > 0)
            {
                return "Active emulator GPU not identified: start a boost session or select an emulator EXE to check Windows GPU preference rules.";
            }

            return "No active emulator GPU assignment evidence.";
        }

        private static string BuildLuidKey(LUID luid)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0:X8}:{1:X8}", luid.HighPart, luid.LowPart);
        }

        private static string BuildCacheKey(DXGI_ADAPTER_DESC1 desc, string luidKey)
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "{0:X4}:{1:X4}:{2}:{3}",
                desc.VendorId,
                desc.DeviceId,
                luidKey,
                desc.Description ?? string.Empty);
        }

        internal static string FormatFeatureLevel(uint level)
        {
            uint major = (level >> 12) & 0xF;
            uint minor = (level >> 8) & 0xF;
            return string.Format(CultureInfo.InvariantCulture, "Direct3D {0}.{1} (0x{2:x4})", major, minor, level);
        }

        internal static string FormatMemory(ulong bytes)
        {
            if (bytes == 0) return "0 MB";
            double gib = bytes / (1024.0 * 1024.0 * 1024.0);
            if (gib >= 1.0)
            {
                return string.Format(CultureInfo.InvariantCulture, "{0:0.##} GB", gib);
            }
            double mib = bytes / (1024.0 * 1024.0);
            if (mib >= 1.0)
            {
                return string.Format(CultureInfo.InvariantCulture, "{0:0.#} MB", mib);
            }
            return string.Format(CultureInfo.InvariantCulture, "{0} bytes", bytes);
        }
    }
}
