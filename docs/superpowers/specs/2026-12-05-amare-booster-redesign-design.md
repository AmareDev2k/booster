# Amare-Booster Dark Liquid Glass Redesign & Protected Release Spec

**Date:** 2026-12-05
**Repository:** `https://github.com/AmareDev2k/booster` (`master`)
**Target Runtime:** Windows 10 & Windows 11, `.NET Framework 4.8` (`AnyCPU`, `WinExe`)

---

## 1. Purpose & Non-Negotiable Constraints

Redesign Amare-Booster from its WinForms banner/turbine/card UI into a native Windows WPF/XAML desktop utility with a dark Liquid Glass aesthetic, while preserving 100% of its Windows-side emulator session behavior and adding an opt-in, reproducible VMProtect 3.8+ protected Release build pipeline.

### Constraints
- **Platform:** Native C# Windows desktop app targeting `.NET Framework 4.8`, `AnyCPU`, `<Prefer32Bit>false</Prefer32Bit>`, preserving `src\app.manifest` (`requireAdministrator`, DPI-aware) and `assets\amare.ico`.
- **Language / Toolchain Compatibility:** All C# code remains valid **C# 5** so `Amare-Booster.sln` compiles cleanly in both Visual Studio 2022 (`.NET Framework 4.8` targeting pack) and the OS-bundled `%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe` (`4.8.9221.0`).
- **Behavioral Integrity:** Preserve BlueStacks and MSI App Player auto-detection (`HD-Player`, `HD-Frontend`) and manual EXE selection, Windows CPU scheduling (`Above normal` priority), execution-speed QoS reporting, VT-x / AMD-V status, FPS setup guidance, 7-day `.tmp` preview/confirmation cleanup, single-instance session mutex (`Local\AmareBooster.Session.v1`), and restoration on **Stop boost** and window close.
- **Honesty & Naming:** Display only real Windows-reported states. Never fabricate FPS counters, percentages, or speed gains. Keep all game names out of XAML, C#, assembly metadata, `README.md`, and screenshots. Operate solely on the Windows host side.
- **Performance Discipline:** Zero continuous blur shaders, particle systems, or idle animation loops competing with the emulator while playing. Decorative animations halt immediately when minimized or when `Animations` is unchecked.

---

## 2. Project & Build Architecture

### 2.1 File Layout
- `Amare-Booster.sln` — Visual Studio solution targeting `Debug|Any CPU` and `Release|Any CPU`.
- `Amare-Booster.csproj` — Updated to a standard WPF project (`ProjectTypeGuids` including `{60dc8134-eba5-43b8-bcc9-bb4bc16c2548}`, references to `PresentationCore`, `PresentationFramework`, `WindowsBase`, `System.Xaml`, plus existing `System`, `System.Core`, `System.Management`, `System.Drawing` for associated icon conversion if needed), with `src\App.xaml` (`ApplicationDefinition`), `src\MainWindow.xaml`, `src\DialogWindow.xaml`, and `src\Themes\LiquidGlass.xaml` (`Page`), plus an opt-in MSBuild `ProtectRelease` target.
- `build.cmd` — Updated for WPF/XAML compilation via `MSBuild.exe` (using `Amare-Booster.csproj` as the single source of truth):
  1. Locates Visual Studio MSBuild via `vswhere.exe` if present; otherwise uses `%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe`.
  2. Builds ordinary Release (`dist\Amare-Booster.exe`) cleanly without copying GAC framework DLLs or `.nlp` sidecars into `dist\` (`/p:AllowedReferenceRelatedFileExtensions=none` and ensuring framework references stay non-copy-local).
  3. Supports `--debug` for `bin\Debug\Amare-Booster.exe` and `--protected` (`/p:ProtectRelease=true`) for the opt-in VMProtect Release build (`dist\protected\Amare-Booster.exe`).
- `src\`
  - `src\App.xaml` / `src\App.xaml.cs` — Single-instance mutex (`Local\AmareBooster.Session.v1`), WPF startup, and unhandled exception guard.
  - `src\MainWindow.xaml` / `src\MainWindow.xaml.cs` — Dark Liquid Glass window chrome, session focal stage, target/virtualization strip, live scheduling strip, temp cleanup footer, polling timer (`DispatcherTimer`, 3000 ms), and window lifecycle / restore-on-close handling.
  - `src\DialogWindow.xaml` / `src\DialogWindow.xaml.cs` — Smoked-glass modal dialog replacing plain `MessageBox` popups for FPS setup help, temp cleanup confirmation, player validation errors, already-running notice, and restore-incomplete close prompt (full keyboard `Enter` / `Esc` / Tab navigation).
  - `src\Themes\LiquidGlass.xaml` — Brushes, 1px directional glass-edge highlight gradients, typography styles, custom button templates (hover sheen sweep + press compression), toggle switch for `Animations`, and high-visibility keyboard focus visuals.
  - `src\DesktopAppearance.cs` — Extracted from old `SessionDial.cs`: `SPI_GETCLIENTAREAANIMATION` (`0x1042`) check and `dwmapi.dll` DWM helpers (`DWMWA_USE_IMMERSIVE_DARK_MODE` `20`/`19`, `DWMWA_WINDOW_CORNER_PREFERENCE` `33` = `2` on Windows 11).
  - `src\AssemblyInfo.cs` — Preserves assembly metadata (`Title`, `Product`, `Description`: `"Windows emulator session controls for BlueStacks and MSI App Player"`, `Version`).
  - `src\PlayerSession.cs` — Existing scheduling/attach/restore logic preserved intact.
  - `src\HardwareVirtualization.cs` — Existing VT-x / AMD-V & hypervisor check preserved intact.
  - `src\TempCleanup.cs` — Existing 7-day `.tmp` scan & handle-verified deletion preserved intact, with `[System.Reflection.Obfuscation(Feature = "virtualization", Exclude = false)]` on `FormatSize(long bytes)`.
  - Deleted legacy WinForms files: `src\MainForm.cs`, `src\SessionDial.cs`, `src\Program.cs` (startup moved cleanly into `src\App.xaml.cs`).

---

## 3. UI & Motion Design (Dark Liquid Glass)

### 3.1 Palette, Typography & Surface Grammar
- **Canvas:** Near-black `#080A0F` with a single static subtle top-radial depth gradient (`#121B28` fading into `#080A0F`) inside a dark rounded glass window frame (`WindowChrome`, `GlassFrameThickness="0"`, `CaptionHeight="48"`, native minimize/close buttons + crisp drag region).
- **Smoked-Glass Surfaces:** Semi-transparent dark glass layers (`#CC10141C` primary stage, `#B30D1118` secondary strips) framed by **1px thin directional edge-highlight strokes** (`LinearGradientBrush` from `#38FFFFFF` top-left to `#0EFFFFFF` bottom-right) and a subtle top-inner glass rim sheen (`#16FFFFFF`). No `BlurEffect` shaders anywhere in the visual tree.
- **Restrained Single Accent:** Glacier cyan (`#7DD3FC` primary highlight, `#38BDF8` active edge/pill glow, `#07131D` crisp dark ink on filled primary CTA). Warm amber (`#FBBF24`) is used exclusively for `Attention` / `Player access limited` / `Restore needs attention` warning states.
- **Typography:** Crisp `Segoe UI` (with ClearType/Display text formatting `TextOptions.TextFormattingMode="Display"` and `TextOptions.TextRenderingMode="ClearType"` for razor-sharp rendering on Windows 10 and 11). Generous Tailwind-inspired spacing (`24px` outer padding, `16px` section gaps, `11px` uppercase tracked labels `CharacterSpacing`, `28px` semibold focal session headline, `14px` semibold telemetry readouts).

### 3.2 Layout Hierarchy (No Banner, No Turbine, No Rectangular Grid)
1. **Integrated Top Glass Bar (`48px`):**
   - Left: App icon (`assets\amare.ico`) + `Amare-Booster` title.
   - Right: `Animations` pill switch (bound to Windows animation preference on startup, toggles live motion immediately), `FPS setup` subtle glass pill button, and custom window Minimize (`—`) & Close (`✕`) buttons with accessible labels and tooltips.
2. **Focal Session Stage (Centerpiece):**
   - Replaces the old left-aligned `SessionBanner` + right-hand `SessionDial` turbine.
   - Displays a compact live **Session State Pill** (status dot + uppercase state badge), large focal state headline (`Ready to boost` / `Waiting for player` / `Boost active` / `Player access limited` / `Restore needs attention` / `Boost unavailable` / `Player scan unavailable`), concise explanatory subline, and the **shared CTA slot**.
   - **Shared Start / Stop CTA:** Single prominent capsule/rounded-glass button anchored centrally beneath the focal state:
     - Displays `Start boost` (Standby), `Stop boost` (Searching / Active), or `Retry restore` (RestorePending).
     - Visually shifts clearly between standby accent fill (`#7DD3FC` -> `#A5E4FE` hover) and active smoked-glass stop pill (`#2638BDF8` tint + `#807DD3FC` border) while remaining in the exact same position.
     - **Hover:** One-shot angled white-alpha sheen (`TranslateTransform` across a tilted `LinearGradientBrush`, `320ms` cubic ease-out, `ClipToBounds="True"`) sweeps briefly across the button once on `MouseEnter`.
     - **Press:** Smooth scale compression (`ScaleTransform` to `0.975` over `70ms`, releasing smoothly to `1.0` over `160ms` with `CubicEase`).
3. **Environment & Live Telemetry Strips (Compact Glass Capsules):**
   - **Emulator & Hardware Virtualization Row:** Left side shows `Emulator` (`BlueStacks / MSI App Player` or selected `.exe` filename with full-path tooltip) + inline `Choose player…` / `Use auto-detect` ghost glass button (disabled while running or restore pending). Right side shows `Virtualization (VT-x / AMD-V)` (`Checking…` -> real Windows status with tooltip).
   - **Scheduling & Power Row:** Two balanced smoked-glass readouts for `CPU scheduling` and `Execution speed` displaying exact Windows states (`Standby`, `Waiting for player`, `Above normal or higher`, `High performance`, `Unavailable on this PC`, `Player default`, `N of M players`, `Restore pending`).
4. **Temp Cleanup Utility Bar (Bottom):**
   - Inline smoked-glass strip with `Temp cleanup` label, status summary (`Preview .tmp files older than 7 days in your user Temp folder.` -> scan/deletion counts & sizes), and `Scan temp files` button.

### 3.3 State Transition, Keyboard Focus & Motion Rules
- **`Waiting for player` -> `Boost active` transition:** When at least one connected player enters elevated priority or high-performance QoS, the focal stage transitions smoothly (when `Animations` is checked and window is not minimized) via a crisp `220ms` opacity/vertical-nudge (`4px -> 0`) on the state badge and headline, accompanied by a brief one-shot accent rim flare along the focal glass edge (`260ms` fade-in, no infinite loop).
- **Searching indicator:** While in `Waiting for player`, a quiet restrained subtle breathing opacity on the small status dot (`1.0 -> 0.45 -> 1.0`, `1600ms`) runs *only* when `Animations` is enabled and `WindowState != Minimized`; stops cleanly on transition to `Boost active`, Standby, `Animations` unchecked, or Minimize.
- **Keyboard Focus:** Visible `2px` offset rounded focus ring in `#7DD3FC` on all buttons, toggle switch, and window controls; initial focus lands on the Start/Stop CTA button.

---

## 4. Opt-in Protected Release Build (VMProtect 3.8+)

- **Supported Tool & Version:** **VMProtect Professional or Ultimate 3.8+** (`VMProtect_Con.exe`), explicitly supporting managed `.NET Framework 4.8` `AnyCPU` WPF executables.
- **Selective Virtualization Target:** Apply `[System.Reflection.Obfuscation(Feature = "virtualization", Exclude = false)]` solely to `TempCleanup.FormatSize(long bytes)` in `src\TempCleanup.cs`—a small existing helper outside both UI rendering and the `PlayerSession.Poll()` emulator polling path. Annotate WPF UI classes (`App`, `MainWindow`, `DialogWindow`) with `[Obfuscation(Feature = "renaming", Exclude = true, ApplyToMembers = true)]` so BAML resolution remains intact if a user runs VMProtect with default/project renaming options.
- **Zero Repo Secrets / Zero License Coupling:** No license keys, `.lic`, or user-specific paths are committed to the repository.
- **Path & Execution Configuration:**
  - Configured via `VMPROTECT_CON` environment variable, MSBuild property `-p:VMProtectConPath=...`, or automatic probe of `%ProgramFiles%\VMProtect Ultimate\VMProtect_Con.exe` and `%ProgramFiles%\VMProtect Professional\VMProtect_Con.exe`.
  - Optional `.vmp` project file path supported via `VMPROTECT_VMP` / `-p:VMProtectProjectPath=...`; otherwise invokes `"%VMPROTECT_CON%" "<stagingExe>" "<protectedExe>" -we`.
- **Outputs & Honest Status:**
  - Ordinary Debug -> `bin\Debug\Amare-Booster.exe`
  - Ordinary Release -> `dist\Amare-Booster.exe`
  - Protected Release (opt-in only: `build.cmd --protected` or `MSBuild /p:Configuration=Release /p:ProtectRelease=true`) -> `dist\protected\Amare-Booster.exe`
  - If `VMProtect_Con.exe` is missing or fails (e.g., missing installation or invalid/missing license), the protected step fails explicitly with a clear diagnostic naming what is missing, leaves ordinary `dist\Amare-Booster.exe` intact and usable, and never writes or labels an unprotected file as protected.

---

## 5. Verification & Documentation

- **Build Verification:** Test `build.cmd`, `build.cmd --debug`, `build.cmd --protected` (verifying clear failure & intact ordinary EXE when VMProtect is absent), and `MSBuild.exe Amare-Booster.sln`.
- **Runtime Verification (Ordinary Release `dist\Amare-Booster.exe`):**
  - Launch elevated (`requireAdministrator` manifest), confirm single-instance mutex, `amare.ico`, dark Liquid Glass layout, keyboard focus, and VT-x/AMD-V readout.
  - Test **Start boost** -> `Waiting for player` state.
  - Launch local MSI App Player 5 (`C:\Program Files\BlueStacks_msi5\HD-Player.exe`) and verify automatic attach -> `Boost active` transition, real Windows CPU scheduling & execution speed reporting, **Stop boost** restoration, manual `Choose player…` selection & rejection of non-emulator EXEs, and **close-and-restore** behavior.
  - Test `Animations` toggle off/on (reduced motion) and window minimization (all decorative animation halts).
  - Test `Scan temp files` preview & confirmation dialog against temporary `.tmp` files (>7 days old in `%LOCALAPPDATA%\Temp`, verifying safe cleanup and restore of test state).
- **Documentation (`README.md`):**
  - English-only README updated with Visual Studio 2022 build steps, CLI `build.cmd` instructions, separate opt-in **VMProtect 3.8+** protected Release build documentation (tool, version, `VMPROTECT_CON`, license placement outside repo, output path `dist\protected\Amare-Booster.exe`), updated usage/UI notes, and a fresh screenshot captured from the redesigned app at `assets\preview.png` containing zero game names.
