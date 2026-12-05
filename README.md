# Amare-Booster

Amare-Booster is a native Windows desktop utility (WPF / .NET Framework 4.8) for BlueStacks and MSI App Player. It elevates the emulator's Windows process CPU scheduling priority and execution speed when available during a session and restores the original process settings when you stop the boost or close the window.

![Amare-Booster Liquid Glass interface showing the navigation rail, circular session state ring, Virtualization & Scheduling, Emulator, and Graphics cards, and User Temp / Windows Temp scan results](assets/preview.png)

## Build the Ordinary EXE in Visual Studio

These steps use Visual Studio 2022 on Windows. Keep the full repository directory together so MSBuild resolves the XAML files, icon (`assets\amare.ico`), and administrator manifest (`src\app.manifest`).

1. **Install the .NET desktop workload.** Open **Visual Studio Installer**, select **Modify** (or **Install**), enable **.NET desktop development**, and under **Individual components** verify **.NET Framework 4.8 targeting pack** and **.NET Framework 4.8 SDK** are selected. [Visual Studio Community](https://visualstudio.microsoft.com/vs/community/) · [.NET Framework developer guide](https://learn.microsoft.com/en-us/dotnet/framework/install/guide-for-developers)
2. **Open the solution.** Start Visual Studio, choose **Open a project or solution**, and open `Amare-Booster.sln` at the repository root.
3. **Select configuration.** Set the solution configuration to **Release** (or **Debug**) and leave the platform on **Any CPU**.
4. **Build.** Close any running instance of Amare-Booster, then choose **Build → Build Solution** (`Ctrl+Shift+B`).
5. **Run.** Launch `dist\Amare-Booster.exe` and approve the Windows administrator prompt (`requireAdministrator` is required so Amare-Booster can update scheduling settings on elevated emulator processes).

| Build mode | Output path relative to solution root | Protector required |
| --- | --- | --- |
| Release (ordinary) | `dist\Amare-Booster.exe` | No |
| Debug | `bin\Debug\Amare-Booster.exe` | No |
| Release (protected, opt-in) | `dist\protected\Amare-Booster.exe` | Yes (VMProtect 3.8+) |

**If Visual Studio reports missing reference assemblies (`MSB3644`)**, install the **.NET Framework 4.8 Developer Pack**, reopen `Amare-Booster.sln`, and rebuild. [Microsoft .NET Framework 4.8 downloads](https://dotnet.microsoft.com/en-us/download/dotnet-framework/net48)

**If a build reports that the EXE is in use**, close Amare-Booster before building again.

### Build Ordinary Releases from the Command Line

Run `build.cmd` from PowerShell or Command Prompt. It locates Visual Studio's `MSBuild.exe` via `vswhere.exe` when installed, or falls back to the built-in .NET Framework 4.8 `MSBuild.exe`:

```powershell
.\build.cmd
```

Pass `--debug` to build `bin\Debug\Amare-Booster.exe`, or `--batch` to skip the pause prompt on error:

```powershell
.\build.cmd --debug --batch
```

## Opt-in Protected Release Build (VMProtect 3.8+)

An opt-in protected Release target applies managed IL code virtualization selectively using **VMProtect Professional or Ultimate 3.8+** (`VMProtect_Con.exe`), keeping Amare-Booster compatible with its managed `.NET Framework 4.8` `AnyCPU` WPF target (preserving a valid CLR runtime directory rather than emitting a native-only non-CLR binary).

- **Selective virtualization scope:** Only `TempCleanup.FormatSize` (`src\TempCleanup.cs`, outside UI rendering and the emulator polling loop) is marked with `[Obfuscation(Feature = "virtualization", Exclude = false)]`. WPF UI types and XAML-bound data models (`App`, `MainWindow`, `DialogWindow`, `DesktopAppearance`, `TempFile`, `GraphicsAdapterInfo`, plus the `TempCleanup` class name) carry `[Obfuscation(Feature = "renaming", Exclude = true, ...)]` so XAML/BAML and verification lookups stay intact.
- **Keep licenses outside the repository:** Do not place VMProtect license files, serial keys, or user-specific `.vmp` files inside the repository. Install and license VMProtect locally on the build machine.
- **Required edition & version:** **VMProtect Professional or Ultimate 3.8+** (the Lite edition omits `VMProtect_Con.exe`, and Demo/evaluation builds are rejected).
- **Staged verification & publication:** The MSBuild `ProtectRelease` target runs `VMProtect_Con.exe` in a clean staging directory (`obj\Release\vmp-staging\`), verifies from `VMProtect_Con.exe`'s exit code, console log (rejecting Demo/trial banners), and transformed output (`TempCleanup.FormatSize` IL change or log confirmation) that protection actually succeeded, and publishes `dist\protected\Amare-Booster.exe` only after verification passes.

### Configure the Protector Path

`Amare-Booster.csproj` automatically probes standard `Program Files\VMProtect Ultimate\VMProtect_Con.exe` and `Program Files\VMProtect Professional\VMProtect_Con.exe` directories. If VMProtect is installed elsewhere, set `VMPROTECT_CON` in your environment (or pass `-p:VMProtectConPath=...` to MSBuild):

```powershell
$env:VMPROTECT_CON = "C:\Tools\VMProtect\VMProtect_Con.exe"
```

Optionally, to supply an external `.vmp` project file kept outside the repository, set `VMPROTECT_VMP` (or `-p:VMProtectProjectPath=...`).

### Run the Protected Build

Using `build.cmd`:

```powershell
.\build.cmd --protected
```

Or directly via MSBuild:

```powershell
MSBuild.exe Amare-Booster.sln /t:Build /p:Configuration=Release;Platform="Any CPU";ProtectRelease=true
```

When VMProtect succeeds and staging verification passes, the protected executable is written to:

```text
dist\protected\Amare-Booster.exe
```

If `VMProtect_Con.exe` or a valid license is unavailable on your PC, the protected step exits with an explicit error identifying what is missing, writes nothing to `dist\protected\Amare-Booster.exe`, and leaves the ordinary Release executable at `dist\Amare-Booster.exe` usable and unchanged. Note: `--debug` and `--protected` cannot be combined.

## Using Amare-Booster

1. Open `dist\Amare-Booster.exe` on Windows 10 or 11 (.NET Framework 4.8 or later) and approve the administrator prompt.
2. Select **Start boost** before or after opening BlueStacks or MSI App Player. While no player is attached, the focal status displays **Waiting for player**.
3. When a player process connects, the status transitions to **Boost active** and the **CPU priority** and **Execution speed** lines in **Virtualization & Scheduling** show the actual settings reported by Windows. You can minimize the window while playing; decorative animations pause automatically when minimized.
4. If the session stays on **Waiting for player**, select **Stop boost**, choose **Choose player…**, pick your emulator's Windows executable (for example `C:\Program Files\BlueStacks_msi5\HD-Player.exe` for MSI App Player 5), and select **Start boost** again. [MSI App Player guide](https://ph.msi.com/faq/faq-8598)
5. Select **Stop boost** or close the window to restore the Windows settings Amare-Booster changed. If the booster is force-closed from Task Manager, exit and restart the emulator to reset its process settings.

The **Animations** toggle initializes from your Windows animation preference and takes effect immediately. All controls support keyboard Tab navigation and focus indicators.

## Performance Settings Reported by Windows

| Telemetry row | Behavior |
| --- | --- |
| **CPU priority** | Sets **Above normal** priority (`AboveNormal`) on connected emulator processes when their existing priority is lower, and restores the original priority on Stop or Close. [Windows scheduling priorities](https://learn.microsoft.com/en-us/windows/win32/procthread/scheduling-priorities) |
| **Execution speed** | Requests high-performance execution (`PROCESS_POWER_THROTTLING_EXECUTION_SPEED`) when Windows exposes the process power policy. **Unavailable on this PC** is shown when Windows does not expose that policy; CPU priority still works independently. [Windows process power settings](https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-setprocessinformation) |

Amare-Booster adjusts Windows host scheduling only and never invents FPS numbers or speed percentages. Actual frame rates depend on your hardware and emulator configuration. Select **FPS setup** in the top bar for steps to toggle the emulator's built-in FPS overlay and compare scenes with the boost stopped and started. [BlueStacks FPS settings](https://support.bluestacks.com/hc/en-us/articles/360058986331-Customize-FPS-on-BlueStacks-5)

## Hardware Virtualization (VT-x / AMD-V)

The **VT-x / AMD-V** readout inside **Virtualization & Scheduling** queries Windows once at startup and continues to work even when a Windows hypervisor (such as Hyper-V or Windows Sandbox) is active. [Windows processor features](https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-isprocessorfeaturepresent) · [Windows hypervisor status](https://learn.microsoft.com/en-us/windows/win32/cimwin32prov/win32-computersystem#properties)

| Status | Meaning |
| --- | --- |
| **Enabled** | Windows reports firmware hardware virtualization is enabled and directly visible. |
| **Hypervisor present** | A Windows hypervisor is active; firmware virtualization is present underneath the hypervisor. |
| **Not exposed** | Windows reports neither the firmware flag nor an active hypervisor. |
| **Unknown** | Windows WMI could not provide enough information to determine hypervisor status. |

## Clean Temporary Files & Scan Rules

Amare-Booster resolves the actual **User Temp** and **Windows Temp** paths on your PC—accounting for redirected `TEMP`/`TMP` environment variables and UAC elevation under a different Windows account—and validates each root before allowing scans or deletion (blocking drive roots, protected Windows/user-profile roots, and roots that are themselves junctions or symbolic links).

- **Scan separately or together:** Use **Scan temp files** to scan both **User Temp** and **Windows Temp** together (click **Cancel** at any time while scanning), or click **Scan** beside either row to scan that folder alone.
- **Nested traversal without link traversal:** Scans ordinary files inside nested directories while skipping junctions and symbolic links rather than following them outside the root.
- **Clear status & filter breakdown:** Each row displays its resolved path, files found, eligible files, eligible bytes, skipped/inaccessible items, and distinguishes **empty folders**, **access-denied folders**, and **folders with only ineligible files** (showing why files were excluded, such as non-`.tmp` extensions, `.tmp` files modified within 7 days, or read-only/system/hidden/hardlinked files).
- **Default policy & explicit selection:** Only `.tmp` files older than **7 days** (with `Links == 1` and without read-only/system/hidden/reparse attributes) are eligible. Found files are **never auto-selected**; **Clean** stays disabled until you select one or more previewed files and confirm the prompt.
- **Revalidation before deletion:** Before removing any selected file, Amare-Booster revalidates the cleanup root, opens the file exclusively, verifies handle identity (`Volume`, `IndexHigh`, `IndexLow`), modification time, size, age, link count, and canonical path containment inside the root, skipping locked, changed, or replaced files and reporting exact removed/bytes/skipped counts.

## Graphics Details & Direct3D Capability

Select **Graphics** in the left rail or **Graphics details** on the session card to inspect display adapters exposed by Windows (`dxgi.dll`, loaded from `System32`):

- **Separate memory reporting:** Displays each adapter's **Dedicated video memory** and **Shared memory limit** independently so integrated GPUs and multi-GPU laptops remain distinct.
- **On-demand Direct3D 11 feature-level query (`d3d11.dll`):** When **Graphics details** is opened, Amare-Booster creates a temporary `D3D11CreateDevice` instance per uncached hardware adapter inside the booster process, records its highest supported Direct3D feature level, and immediately releases `ID3D11Device`, `ID3D11DeviceContext`, `IDXGIAdapter1`, and `IDXGIFactory1` handles (`Unavailable` is shown if a driver rejects creation; software adapters are labeled without hardware probing).
- **Zero gameplay polling & resource cleanup:** Successful feature-level results are cached in-session so gameplay polling never touches DXGI or Direct3D. Selecting **Close** (or returning to **Session**) clears the panel adapter collection and transient report state with zero open native COM handles.
- **Honest GPU assignment evidence:** When an emulator process is attached or manually selected, Amare-Booster checks `HKCU\Software\Microsoft\DirectX\UserGpuPreferences` and matches its preference against `IDXGIFactory6::EnumAdapterByGpuPreference`. Because DXGI does not report per-process runtime GPU allocation telemetry, any match is labeled strictly as a **Windows DirectX preference rule**, and adapters show `Unverified (no active player GPU evidence)` whenever no player rule exists.

## Reference PE 13-DLL Review

Native Windows dependencies are loaded strictly via `System32` documented paths (`[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]`), adding native interop only for visible user features and keeping Recycle Bin operations outside the Temp cleanup workflow:

| Reference DLL | Observed sample function & purpose | Role in Amare-Booster |
| --- | --- | --- |
| `dxgi.dll` | `CreateDXGIFactory1` — enumerates display adapters and memory budgets | Used directly (`System32`) in **Graphics details** (`IDXGIFactory1`, `IDXGIAdapter1`, `IDXGIFactory6`) |
| `d3d11.dll` | `D3D11CreateDeviceAndSwapChain` — Direct3D 11 device creation & feature-level check | Used directly (`System32`, `D3D11CreateDevice`) for on-demand cached feature levels |
| `dwmapi.dll` | `DwmSetWindowAttribute` — Desktop Window Manager non-client frame attributes | Reused in [src\DesktopAppearance.cs](src/DesktopAppearance.cs) for dark Liquid Glass frame styling |
| `KERNEL32.dll` | `GetCommandLineA` — Win32 process, file-handle, and command-line runtime APIs | Reused across [src\PlayerSession.cs](src/PlayerSession.cs) and [src\TempCleanup.cs](src/TempCleanup.cs) |
| `USER32.dll` | `ClientToScreen` — window/UI coordinate & message metrics | Reused in [src\DesktopAppearance.cs](src/DesktopAppearance.cs) (`SystemParametersInfo` motion query & frame sizing) |
| `ADVAPI32.dll` | `RegQueryValueExW` — Windows Registry queries for configuration | Used via .NET `Microsoft.Win32.Registry` to inspect `UserGpuPreferences` |
| `ole32.dll` | `CoTaskMemFree` — COM runtime allocation & apartment support | Handled by .NET CLR COM interop (`Marshal.Release`, STA WPF threading, `KnownFolder`) |
| `SHELL32.dll` | `SHEmptyRecycleBinW` — Windows Shell Recycle Bin emptying | **Not used** (`SHEmptyRecycleBinW` is intentionally kept out of Temp cleanup) |
| `D3DCOMPILER_47.dll` | `D3DCompile` — HLSL shader bytecode compiler | Not imported (Amare-Booster renders standard WPF UI with no custom shaders) |
| `WINHTTP.dll` | `WinHttpCloseHandle` — WinHTTP client session teardown | Not imported (Amare-Booster stays offline / local-Windows only) |
| `ntdll.dll` | `VerSetConditionMask` — low-level OS version mask helpers | Not called directly; Windows feature/version checks use standard Win32/WMI APIs |
| `GDI32.dll` | `GetDeviceCaps` — legacy GDI raster capability metrics | Not called directly; WPF handles DPI rendering natively |
| `IMM32.dll` | `ImmSetCandidateWindow` — Input Method Editor candidate positioning | Not called directly; handled by standard WPF text controls |

## Test-PC Build & Verification Summary

- **Ordinary Release EXE (`AnyCPU`, PE32 CLR `.NET 4.8`, `Prefer32Bit=false`):** `dist\Amare-Booster.exe` (`142,336` bytes, SHA-256 `A16BCE6A382A6E2358B91A9B22C53FCA55E34D9961ABAE8F949E0B325CD50303`, `requireAdministrator` manifest, `NotSigned`)
- **Debug EXE (`AnyCPU`, PE32 CLR `.NET 4.8`, `Prefer32Bit=false`):** `bin\Debug\Amare-Booster.exe` (`168,960` bytes, SHA-256 `43972B637E93F62B4CCED9259BF804CD0BD9744A0A0B613C7E0E5986B17EB194`, `requireAdministrator` manifest, `NotSigned`)
- **Opt-in Protected Release EXE (`dist\protected\Amare-Booster.exe`):** Not built on this test machine (`build.cmd --protected --batch` exited cleanly with code `1` because licensed `VMProtect_Con.exe` is not installed, leaving the ordinary Release EXE intact).
- **Observed Graphics enumeration on test PC:**
  - `NVIDIA GeForce 940MX` (`Hardware`, `VEN_10DE · DEV_134D`, `LUID 00000000:00013E91`) — Dedicated VRAM: `3.95 GB`, Shared limit: `3.94 GB`, Feature level: `Direct3D 11.0 (0xb000)`
  - `Intel(R) HD Graphics 620` (`Hardware`, `VEN_8086 · DEV_5916`, `LUID 00000000:000107F0`) — Dedicated VRAM: `128 MB`, Shared limit: `3.94 GB`, Feature level: `Direct3D 12.1 (0xc100)`
  - `Intel(R) HD Graphics 620` (`Hardware`, `VEN_8086 · DEV_5916`, `LUID 00000000:000204E7`) — Dedicated VRAM: `128 MB`, Shared limit: `3.94 GB`, Feature level: `Direct3D 12.1 (0xc100)`
  - `Microsoft Basic Render Driver` (`Software`, `VEN_1414 · DEV_008C`, `LUID 00000000:00013E5A`) — Dedicated VRAM: `0 MB`, Shared limit: `3.94 GB`, Feature level: `Software adapter`
  - Closing **Graphics details** cleared the UI list and transient report reference with `0` open native COM handles; reopening used cached feature levels (`0` new `D3D11CreateDevice` calls).
- **Observed read-only Temp scan on test PC:** User Temp (`C:\Users\Hp\AppData\Local\Temp`): `5976 found · 0 eligible (0 B) — Excluded: 5861 non-.tmp, 115 newer than 7 days`; Windows Temp (`C:\Windows\TEMP`): `927 found · 0 eligible (0 B) · 1 skipped — Excluded: 927 non-.tmp, 1 access denied`.
- **Microsoft Defender status:** No Defender detections on Amare-Booster builds (`Get-MpThreatDetection` checked read-only; Defender settings left unchanged).
