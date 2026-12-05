using System;
using System.Management;
using System.Runtime.InteropServices;

namespace Amare
{
    internal static class HardwareVirtualization
    {
        private const uint FirmwareVirtualizationEnabled = 21;

        [DllImport("kernel32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern bool IsProcessorFeaturePresent(uint feature);

        internal static string ReadStatus()
        {
            if (IsProcessorFeaturePresent(FirmwareVirtualizationEnabled)) return "Enabled";

            // An active hypervisor can mask the firmware flag from this Windows instance.
            try { return ReadHypervisor(); }
            catch (ManagementException) { return "Unknown"; }
            catch (COMException) { return "Unknown"; }
            catch (UnauthorizedAccessException) { return "Unknown"; }
            catch (TimeoutException) { return "Unknown"; }
        }

        private static string ReadHypervisor()
        {
            using (var query = new ManagementObjectSearcher("SELECT HypervisorPresent FROM Win32_ComputerSystem"))
            {
                query.Options.Timeout = TimeSpan.FromSeconds(3);
                using (var systems = query.Get())
                {
                    foreach (ManagementBaseObject system in systems)
                    {
                        using (system)
                        {
                            object present = system["HypervisorPresent"];
                            if (present is bool) return (bool)present ? "Hypervisor present" : "Not exposed";
                        }
                    }
                }
            }
            return "Unknown";
        }
    }
}
