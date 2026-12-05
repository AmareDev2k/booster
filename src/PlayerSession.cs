using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Amare
{
    // Only scheduling, image-path queries and exit detection. No VM access rights.
    internal static class Scheduling
    {
        internal const uint QueryLimited = 0x1000, SetInformation = 0x0200, Synchronize = 0x100000;
        internal const uint AboveNormal = 0x8000, Idle = 0x40, BelowNormal = 0x4000, Normal = 0x20;
        internal const int PowerThrottling = 4;
        internal const uint ExecutionSpeed = 1;

        [StructLayout(LayoutKind.Sequential)]
        internal struct PowerState { internal uint Version, Control, State; }

        [DllImport("kernel32.dll", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern SafeFileHandle OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern uint GetPriorityClass(SafeFileHandle process);
        [DllImport("kernel32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern bool SetPriorityClass(SafeFileHandle process, uint priority);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern bool QueryFullProcessImageName(SafeFileHandle process, uint flags, StringBuilder path, ref int size);
        [DllImport("kernel32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern uint WaitForSingleObject(SafeFileHandle process, uint milliseconds);
        [DllImport("kernel32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern bool GetProcessInformation(SafeFileHandle process, int kind, ref PowerState value, int size);
        [DllImport("kernel32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern bool SetProcessInformation(SafeFileHandle process, int kind, ref PowerState value, int size);

        internal static bool ReadPower(SafeFileHandle handle, out PowerState power)
        {
            power = new PowerState { Version = 1 };
            return GetProcessInformation(handle, PowerThrottling, ref power, Marshal.SizeOf(typeof(PowerState)));
        }

        internal static bool WritePower(SafeFileHandle handle, PowerState power)
        {
            return SetProcessInformation(handle, PowerThrottling, ref power, Marshal.SizeOf(typeof(PowerState)));
        }
    }

    internal sealed class PlayerLease : IDisposable
    {
        private readonly SafeFileHandle handle;
        private readonly string imagePath;
        private uint originalPriority;
        private Scheduling.PowerState originalPower;
        private bool changedPriority, changedPower;

        internal PlayerLease(SafeFileHandle handle, string imagePath)
        {
            this.handle = handle;
            this.imagePath = imagePath;
        }
        internal string ImagePath { get { return imagePath; } }
        internal bool Exited { get { return Scheduling.WaitForSingleObject(handle, 0) == 0; } }

        internal void Apply()
        {
            originalPriority = Scheduling.GetPriorityClass(handle);
            if (originalPriority == Scheduling.Normal || originalPriority == Scheduling.BelowNormal || originalPriority == Scheduling.Idle)
                changedPriority = Scheduling.SetPriorityClass(handle, Scheduling.AboveNormal);

            if (!Scheduling.ReadPower(handle, out originalPower) || IsHighQos(originalPower)) return;
            var desired = originalPower;
            desired.Control |= Scheduling.ExecutionSpeed;
            desired.State &= ~Scheduling.ExecutionSpeed;
            changedPower = Scheduling.WritePower(handle, desired);
        }

        private static bool IsHighQos(Scheduling.PowerState value)
        {
            return (value.Control & Scheduling.ExecutionSpeed) != 0 && (value.State & Scheduling.ExecutionSpeed) == 0;
        }

        internal bool HasPriority
        {
            get
            {
                uint value = Scheduling.GetPriorityClass(handle);
                return value == Scheduling.AboveNormal || value == (uint)ProcessPriorityClass.High || value == (uint)ProcessPriorityClass.RealTime;
            }
        }

        internal bool TryReadHighQos(out bool enabled)
        {
            Scheduling.PowerState current;
            bool available = Scheduling.ReadPower(handle, out current);
            enabled = available && IsHighQos(current);
            return available;
        }

        internal bool Restore()
        {
            if (Exited) return true;
            if (changedPower)
            {
                Scheduling.PowerState current;
                if (Scheduling.ReadPower(handle, out current))
                {
                    if (!IsHighQos(current)) changedPower = false;
                    else
                    {
                        uint bit = Scheduling.ExecutionSpeed;
                        current.Control = (current.Control & ~bit) | (originalPower.Control & bit);
                        current.State = (current.State & ~bit) | (originalPower.State & bit);
                        changedPower = !Scheduling.WritePower(handle, current);
                    }
                }
            }
            if (changedPriority)
            {
                uint current = Scheduling.GetPriorityClass(handle);
                if (current != 0)
                    changedPriority = current == Scheduling.AboveNormal && !Scheduling.SetPriorityClass(handle, originalPriority);
            }
            return (!changedPriority && !changedPower) || Exited;
        }

        public void Dispose() { handle.Dispose(); }
    }

    internal sealed class PlayerSession
    {
        private readonly Dictionary<int, PlayerLease> players = new Dictionary<int, PlayerLease>();
        private readonly int sessionId;
        internal string SelectedPath;
        internal int Blocked, Prioritized, HighQos, ReadablePower;
        internal int Count { get { return players.Count; } }

        internal string[] GetConnectedPaths()
        {
            var seen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            var list = new List<string>();
            foreach (var item in players.Values)
            {
                if (!string.IsNullOrEmpty(item.ImagePath) && !seen.ContainsKey(item.ImagePath))
                {
                    seen.Add(item.ImagePath, true);
                    list.Add(item.ImagePath);
                }
            }
            return list.ToArray();
        }

        internal PlayerSession()
        {
            using (var self = Process.GetCurrentProcess()) sessionId = self.SessionId;
        }

        internal void Poll()
        {
            foreach (var item in new List<KeyValuePair<int, PlayerLease>>(players))
                if (item.Value.Exited) Remove(item.Key);

            Blocked = 0;
            string[] names = SelectedPath == null ? new[] { "HD-Player", "HD-Frontend" }
                : new[] { Path.GetFileNameWithoutExtension(SelectedPath) };
            foreach (string name in names)
                foreach (var process in Process.GetProcessesByName(name))
                    using (process)
                    {
                        try
                        {
                            if (process.SessionId == sessionId && !players.ContainsKey(process.Id))
                                Attach(process.Id, name);
                        }
                        catch (InvalidOperationException) { } // The player closed during discovery.
                        catch (System.ComponentModel.Win32Exception) { Blocked++; }
                    }
            Prioritized = HighQos = ReadablePower = 0;
            foreach (var player in players.Values)
            {
                if (player.HasPriority) Prioritized++;
                bool high;
                if (player.TryReadHighQos(out high)) ReadablePower++;
                if (high) HighQos++;
            }
        }

        private void Attach(int pid, string name)
        {
            var handle = Scheduling.OpenProcess(Scheduling.QueryLimited | Scheduling.SetInformation | Scheduling.Synchronize, false, pid);
            bool retained = false;
            try
            {
                if (handle.IsInvalid) { Blocked++; return; }
                var path = new StringBuilder(32768);
                int length = path.Capacity;
                if (!Scheduling.QueryFullProcessImageName(handle, 0, path, ref length)) { Blocked++; return; }
                string actual = path.ToString();
                if (!String.Equals(Path.GetFileNameWithoutExtension(actual), name, StringComparison.OrdinalIgnoreCase)) return;
                if (SelectedPath != null && !String.Equals(actual, SelectedPath, StringComparison.OrdinalIgnoreCase)) return;
                var lease = new PlayerLease(handle, actual);
                players.Add(pid, lease);
                retained = true;
                lease.Apply();
            }
            finally { if (!retained) handle.Dispose(); }
        }

        internal bool Stop()
        {
            foreach (var item in new List<KeyValuePair<int, PlayerLease>>(players))
                if (item.Value.Restore()) Remove(item.Key);
            Blocked = Prioritized = HighQos = ReadablePower = 0;
            return Count == 0;
        }

        private void Remove(int pid)
        {
            players[pid].Dispose();
            players.Remove(pid);
        }
    }
}
