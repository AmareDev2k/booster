using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Amare
{
    [Obfuscation(Feature = "renaming", Exclude = true, ApplyToMembers = true)]
    public static class DesktopAppearance
    {
        private const uint SpiGetClientAreaAnimation = 0x1042;
        private const int DwmwaUseImmersiveDarkMode = 20;
        private const int DwmwaUseImmersiveDarkModeLegacy = 19;
        private const int DwmwaWindowCornerPreference = 33;
        private const int DwmwcpRound = 2;

        public static readonly DependencyProperty MotionEnabledProperty =
            DependencyProperty.RegisterAttached(
                "MotionEnabled",
                typeof(bool),
                typeof(DesktopAppearance),
                new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.Inherits));

        public static bool GetMotionEnabled(DependencyObject obj)
        {
            return (bool)obj.GetValue(MotionEnabledProperty);
        }

        public static void SetMotionEnabled(DependencyObject obj, bool value)
        {
            obj.SetValue(MotionEnabledProperty, value);
        }

        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern bool ReadPreference(uint action, uint parameter, out int value, uint flags);

        [DllImport("dwmapi.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        internal static bool WindowsAnimationsEnabled()
        {
            int enabled;
            return ReadPreference(SpiGetClientAreaAnimation, 0, out enabled, 0) && enabled != 0;
        }

        internal static void ConfigureWindowFrame(Window window)
        {
            if (window == null) return;
            IntPtr handle = new WindowInteropHelper(window).Handle;
            if (handle != IntPtr.Zero)
            {
                ApplyDwmAttributes(handle);
                return;
            }
            window.SourceInitialized += delegate
            {
                IntPtr hwnd = new WindowInteropHelper(window).Handle;
                if (hwnd != IntPtr.Zero) ApplyDwmAttributes(hwnd);
            };
        }

        private static void ApplyDwmAttributes(IntPtr handle)
        {
            try
            {
                int dark = 1;
                if (DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int)) != 0)
                    DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkModeLegacy, ref dark, sizeof(int));

                int round = DwmwcpRound;
                DwmSetWindowAttribute(handle, DwmwaWindowCornerPreference, ref round, sizeof(int));
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
        }
    }
}
