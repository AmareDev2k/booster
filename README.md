# Amare-Booster

Amare-Booster is a native Windows desktop utility (WPF / .NET Framework 4.8) for BlueStacks and MSI App Player. It elevates the emulator's Windows process CPU scheduling priority and execution speed when available during a session and restores the original process settings when you stop the boost or close the window.

![Amare-Booster Liquid Glass interface showing ready session state, emulator controls, and User Temp / Windows Temp scan results](assets/preview.png)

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

- **Selective virtualization scope:** Only `TempCleanup.FormatSize` (`src\TempCleanup.cs`, outside UI rendering and the emulator polling loop) is marked with `[Obfuscation(Feature = "virtualization", Exclude = false)]`. WPF UI types (`App`, `MainWindow`, `DialogWindow`, `DesktopAppearance`) carry `[Obfuscation(Feature = "renaming", Exclude = true, ApplyToMembers = true)]` so XAML/BAML resolution stays intact.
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
3. When a player process connects, the status transitions to **Boost active** and the **CPU scheduling** and **Execution speed** panels show the actual settings reported by Windows. You can minimize the window while playing; decorative animations pause automatically when minimized.
4. If the session stays on **Waiting for player**, select **Stop boost**, choose **Choose player…**, pick your emulator's Windows executable (for example `C:\Program Files\BlueStacks_msi5\HD-Player.exe` for MSI App Player 5), and select **Start boost** again. [MSI App Player guide](https://ph.msi.com/faq/faq-8598)
5. Select **Stop boost** or close the window to restore the Windows settings Amare-Booster changed. If the booster is force-closed from Task Manager, exit and restart the emulator to reset its process settings.

The **Animations** toggle initializes from your Windows animation preference and takes effect immediately. All controls support keyboard Tab navigation and focus indicators.

## Performance Settings Reported by Windows

| Panel | Behavior |
| --- | --- |
| **CPU scheduling** | Sets **Above normal** priority (`AboveNormal`) on connected emulator processes when their existing priority is lower, and restores the original priority on Stop or Close. [Windows scheduling priorities](https://learn.microsoft.com/en-us/windows/win32/procthread/scheduling-priorities) |
| **Execution speed** | Requests high-performance execution (`PROCESS_POWER_THROTTLING_EXECUTION_SPEED`) when Windows exposes the process power policy. **Unavailable on this PC** is shown when Windows does not expose that policy; CPU scheduling still works independently. [Windows process power settings](https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-setprocessinformation) |

Amare-Booster adjusts Windows host scheduling only and never invents FPS numbers or speed percentages. Actual frame rates depend on your hardware and emulator configuration. Select **FPS setup** in the top bar for steps to toggle the emulator's built-in FPS overlay and compare scenes with the boost stopped and started. [BlueStacks FPS settings](https://support.bluestacks.com/hc/en-us/articles/360058986331-Customize-FPS-on-BlueStacks-5)

## Hardware Virtualization (VT-x / AMD-V)

The **Virtualization (VT-x / AMD-V)** readout queries Windows once at startup and continues to work even when a Windows hypervisor (such as Hyper-V or Windows Sandbox) is active. [Windows processor features](https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-isprocessorfeaturepresent) · [Windows hypervisor status](https://learn.microsoft.com/en-us/windows/win32/cimwin32prov/win32-computersystem#properties)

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
