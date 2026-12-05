# Amare-Booster Dark Liquid Glass Redesign & Protected Release Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Redesign Amare-Booster into a native WPF/XAML dark Liquid Glass Windows desktop application preserving all emulator boosting, virtualization, and temp-cleanup behavior while adding an opt-in VMProtect 3.8+ protected Release pipeline and updated English documentation.

**Architecture:** Replace the WinForms UI (`MainForm`, `SessionDial`, `Program`) with a WPF 4.8 application (`App.xaml`, `MainWindow.xaml`, `DialogWindow.xaml`, `Themes/LiquidGlass.xaml`, `DesktopAppearance.cs`) compiled via `MSBuild.exe` through `Amare-Booster.csproj` and `build.cmd`. Preserve `PlayerSession.cs`, `HardwareVirtualization.cs`, and `TempCleanup.cs` untouched in Windows-side logic, annotating `TempCleanup.FormatSize(long)` with `ObfuscationAttribute` for selective VMProtect 3.8+ virtualization during opt-in protected Release builds.

**Tech Stack:** C# 5 (.NET Framework 4.8, `AnyCPU`), WPF / XAML (`PresentationFramework`, `PresentationCore`, `WindowsBase`, `System.Xaml`), MSBuild `4.8.9221.0` / Visual Studio 2022, Win32 P/Invoke (`kernel32`, `user32`, `dwmapi`), WMI (`System.Management`), VMProtect 3.8+ (`VMProtect_Con.exe`).

**Spec:** [2026-12-05-amare-booster-redesign-design.md](file:///E:/hack/Amare-booster/docs/superpowers/specs/2026-12-05-amare-booster-redesign-design.md)

## Global Constraints

- Target `.NET Framework v4.8`, `<OutputType>WinExe</OutputType>`, `<PlatformTarget>AnyCPU</PlatformTarget>`, `<Prefer32Bit>false</Prefer32Bit>`, preserving `src\app.manifest` (`requireAdministrator`, DPI-aware) and `assets\amare.ico`.
- All C# source files must compile cleanly under **C# 5** (`csc.exe 4.8.9363.0`) as well as Visual Studio 2022 (no C# 6+ syntax like `$""`, `nameof`, `?.`, or expression-bodied members).
- Ordinary Debug (`bin\Debug\Amare-Booster.exe`) and Release (`dist\Amare-Booster.exe`) builds must succeed without any third-party protector installed and without copying stray framework DLLs/`norm*.nlp` files into `dist\`.
- Opt-in protected Release build (`dist\protected\Amare-Booster.exe`) must virtualize only `TempCleanup.FormatSize(long)` outside UI rendering and emulator polling paths, keep licenses outside the repo, fail explicitly when `VMProtect_Con.exe` or a license is unavailable, and never label an unprotected EXE as protected.
- Preserve all Windows-reported states faithfully without invented FPS or speed claims, keep all game names out of UI, assembly metadata, README, and screenshots, and operate strictly on the Windows host side.
- Halt decorative animations when minimized or when `Animations` is unchecked; avoid continuous blur shaders or particle loops.

## Review Focus

- Building WPF `.csproj` via `Framework64\v4.0.30319\MSBuild.exe` on machines without VS Reference Assemblies can copy `mscorlib.dll` and `norm*.nlp` to `dist\` unless `ReferenceCopyLocalPaths` from `$(SystemRoot)` are pruned before `_CopyFilesMarkedCopyLocal`.
- `WindowChrome` with `CaptionHeight` must still allow interactive clicks on header buttons (`Animations` toggle, `FPS setup`, Minimize, Close) via `shell:WindowChrome.IsHitTestVisibleInChrome="True"`.
- Minimizing or unchecking `Animations` mid-storyboard must stop and snap running `DoubleAnimation` storyboards cleanly rather than leaving buttons compressed or status dots mid-opacity.
- Closing the window while `Boost active` or `Restore pending` must attempt `session.Stop()`, and if any process cannot be restored during `UserClosing`, show the smoked-glass `Restore incomplete` prompt (`Yes`/`No`, default `No`) and cancel close if the user chooses `No`.
- Running `build.cmd --protected` when `VMProtect_Con.exe` is absent must exit non-zero with an exact missing-tool message while leaving any existing `dist\Amare-Booster.exe` intact and never creating `dist\protected\Amare-Booster.exe`.

---

### Task 1: Project Configuration, Build Pipeline & Selective Protection Metadata

**Files:**
- Modify: `Amare-Booster.csproj`
- Modify: `Amare-Booster.sln` (verify configuration mapping remains `Debug|Any CPU` and `Release|Any CPU`)
- Modify: `build.cmd`
- Create: `src\AssemblyInfo.cs`
- Modify: `src\TempCleanup.cs:105-116`

**Interfaces:**
- Consumes: `src\app.manifest`, `assets\amare.ico`, `src\PlayerSession.cs`, `src\HardwareVirtualization.cs`, `src\TempCleanup.cs`
- Produces: MSBuild targets `Build` (`Debug` -> `bin\Debug\Amare-Booster.exe`, `Release` -> `dist\Amare-Booster.exe`) and `ProtectRelease` (`ProtectRelease=true` -> `dist\protected\Amare-Booster.exe` via `VMProtect_Con.exe`), `build.cmd [--debug | --protected]`, and `[Obfuscation(Feature = "virtualization", Exclude = false)]` on `TempCleanup.FormatSize(long)`.

- [ ] **Step 1: Add `[Obfuscation(Feature = "virtualization", Exclude = false)]` to `TempCleanup.FormatSize(long)` in `src\TempCleanup.cs`**

Add `using System.Reflection;` (or qualify `System.Reflection.Obfuscation`) on `TempCleanup.FormatSize(long bytes)` so VMProtect selectively virtualizes only this pure managed helper outside UI rendering and emulator polling.

- [ ] **Step 2: Create `src\AssemblyInfo.cs`**

Preserve assembly attributes (`AssemblyTitle("Amare-Booster")`, `AssemblyProduct("Amare-Booster")`, `AssemblyDescription("Windows emulator session controls for BlueStacks and MSI App Player")`, `AssemblyVersion("1.0.0.0")`) and add `[assembly: ThemeInfo(ResourceDictionaryLocation.None, ResourceDictionaryLocation.SourceAssembly)]` for WPF theme lookup.

- [ ] **Step 3: Update `Amare-Booster.csproj` for WPF 4.8 + clean `dist\` + opt-in `ProtectRelease` target**

Update `Amare-Booster.csproj` with:
  - WPF `ProjectTypeGuids`: `{60dc8134-eba5-43b8-bcc9-bb4bc16c2548};{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}`, `<CodePage>65001</CodePage>`, `<WarningLevel>4</WarningLevel>`, `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>` (matching previous `/warn:4 /warnaserror+` rigor, suppressing only MSBuild missing-ref-pack warnings if needed, or keeping C# compiler warnings strict).
  - References: `System`, `System.Core`, `System.Drawing`, `System.Management`, `System.Xaml`, `WindowsBase`, `PresentationCore`, `PresentationFramework` (all `<Private>False</Private>`).
  - Items: `<ApplicationDefinition Include="src\App.xaml">`, `<Page Include="src\MainWindow.xaml">`, `<Page Include="src\DialogWindow.xaml">`, `<Page Include="src\Themes\LiquidGlass.xaml">`, `<Resource Include="assets\amare.ico" />`, plus `<Compile>` entries for all `.cs` files.
  - `PruneSystemCopyLocal` target `BeforeTargets="_CopyFilesMarkedCopyLocal"` removing `ReferenceCopyLocalPaths` rooted under `$(SystemRoot)` so `dist\` stays a clean standalone EXE even when Reference Assemblies are absent.
  - `ProtectRelease` target `AfterTargets="Build"` conditioned on `'$(Configuration)' == 'Release' and '$(ProtectRelease)' == 'true'`: deletes any stale `dist\protected\Amare-Booster.exe` first, resolves `VMProtectConPath` (`$(VMPROTECT_CON)` env var, `ProgramFiles\VMProtect Ultimate\VMProtect_Con.exe`, `ProgramFiles\VMProtect Professional\VMProtect_Con.exe`), checks existence (erroring explicitly with exact missing-tool message and licensing note if missing), runs `VMProtect_Con.exe` outputting to `dist\protected\Amare-Booster.exe` (passing `-pf "$(VMProtectProjectPath)"` if provided, plus `-we`), deletes any partial output on non-zero exit, and verifies `dist\protected\Amare-Booster.exe` exists before reporting success.

- [ ] **Step 4: Rewrite `build.cmd` to invoke MSBuild cleanly**

Support:
  - Default (`build.cmd`): Release build -> `dist\Amare-Booster.exe`
  - `--debug`: Debug build -> `bin\Debug\Amare-Booster.exe`
  - `--protected`: Release build with `/p:ProtectRelease=true` -> `dist\protected\Amare-Booster.exe` (preserving `--batch` non-pause behavior if passed in either position)
  - MSBuild lookup order: `vswhere.exe -latest -requires Microsoft.Component.MSBuild -find MSBuild\**\Bin\MSBuild.exe`, fallback to `%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe`.
  - Pass `/p:AllowedReferenceRelatedFileExtensions=none /p:DebugSymbols=false` in Release (matching `csproj`) and clear console feedback distinguishing ordinary Release from Protected Release.

---

### Task 2: Dark Liquid Glass Theme, DWM Appearance & Modal Dialog

**Files:**
- Create: `src\DesktopAppearance.cs`
- Create: `src\Themes\LiquidGlass.xaml`
- Create: `src\DialogWindow.xaml`
- Create: `src\DialogWindow.xaml.cs`

**Interfaces:**
- Consumes: `assets\amare.ico`, `PresentationFramework`, `PresentationCore`, `WindowsBase`, `dwmapi.dll`, `user32.dll`.
- Produces:
  - `Amare.DesktopAppearance` (`WindowsAnimationsEnabled()`, `ConfigureWindowFrame(Window)`)
  - `Amare.DialogWindow` (`ShowMessage(Window owner, string title, string message, bool confirmYesNo, bool warningAccent)`) returning `bool` (`true` for Yes/OK, `false` for No/Cancel/Esc).
  - XAML styles/brushes in `src\Themes\LiquidGlass.xaml`: `CanvasBrush`, `GlassSurfaceBrush`, `GlassEdgeBrush`, `AccentBrush`, `PrimaryCtaStyle`, `ActiveCtaStyle`, `GlassButtonStyle`, `WindowControlButtonStyle`, `GlassToggleSwitchStyle`, `LiquidFocusVisual`.

- [ ] **Step 1: Create `src\DesktopAppearance.cs`**

Implement `WindowsAnimationsEnabled()` (`SystemParametersInfoW` `0x1042`) and `ConfigureWindowFrame(Window window)` using `WindowInteropHelper(window).EnsureHandle()` / `SourceInitialized` to call `DwmSetWindowAttribute` (`20`/`19` dark mode, `33` = `2` Windows 11 rounded corners), guarding `DllImport` exceptions cleanly.

- [ ] **Step 2: Create `src\Themes\LiquidGlass.xaml`**

Define the complete dark Liquid Glass design tokens and control templates (all static gradients/brushes, zero `BlurEffect` shaders):
  - Colors/Brushes: near-black canvas `#080A0F` with subtle top ambient radial wash `#162235` -> `#080A0F`; smoked-glass panel fill `#CC10141C`; inset strip fill `#A80D1119`; 1px directional edge highlight `LinearGradientBrush` (`#3BFFFFFF` top-left -> `#14FFFFFF` middle -> `#0AFFFFFF` bottom-right); top inner specular rim `#1AFFFFFF`; primary text `#F4F7FB`; secondary/muted text `#9AA6B8`; restrained accent `#7DD3FC` / `#38BDF8`; warning `#FBBF24`.
  - Focus visual (`LiquidFocusVisual`): crisp 2px rounded border in `#7DD3FC` offset outside focusable controls.
  - `PrimaryCtaStyle` & `ActiveCtaStyle`: custom `ControlTemplate` containing `ScaleTransform` (`RenderTransformOrigin="0.5,0.5"`) + clipped inner sheen layer (`TranslateTransform` across angled `LinearGradientBrush` from transparent -> `#55FFFFFF` -> transparent). On hover (when `Tag` or attached/bound `MotionEnabled` is true): one-shot traveling sheen sweep (`320ms` cubic ease-out). On `IsPressed`: scale to `0.975` (`70ms`), release to `1.0` (`160ms` cubic ease-out). Notice in XAML/code-behind we bind or trigger sheen/press smoothly while honoring `MotionEnabled` (`MainWindow.MotionEnabled` / `DesktopAppearance.IsMotionActive(element)`).
  - `GlassButtonStyle`: smoked-glass secondary capsule/pill button with subtle directional edge brighten on hover and smooth press compression (`0.98`), disabled state (`Opacity="0.45"`).
  - `GlassToggleSwitchStyle`: pill toggle switch for `Animations` with crisp thumb slide and accent tint when checked.
  - `WindowControlButtonStyle`: minimalist header Minimize (`—`) and Close (`✕`) buttons (`WindowChrome.IsHitTestVisibleInChrome="True"`).

- [ ] **Step 3: Create `src\DialogWindow.xaml` and `src\DialogWindow.xaml.cs`**

Decorate class with `[Obfuscation(Feature = "renaming", Exclude = true, ApplyToMembers = true)]`.
Implement a clean, dark smoked-glass modal dialog (`WindowStartupLocation="CenterOwner"` or `CenterScreen` when ownerless, `ResizeMode="NoResize"`, `SizeToContent="WidthAndHeight"`, max width `480`, `ShowInTaskbar="False"`, `WindowChrome`) supporting:
  - Informational mode (`OK` button, `IsDefault="True"`, `IsCancel="True"`) for `FPS setup`, `Player not recognized`, `Could not read player details`, `Temp cleanup` error, and single-instance notice.
  - Confirmation mode (`Yes` / `No` buttons, `No` as default focus/IsDefault to match `MessageBoxDefaultButton.Button2`, `Esc` -> `false`) for `Clean temporary files` and `Restore incomplete`.
  - Exact keyboard focus, high contrast text, and zero game names.

---

### Task 3: WPF App Entry & Dark Liquid Glass Main Window

**Files:**
- Create: `src\App.xaml`
- Create: `src\App.xaml.cs`
- Create: `src\MainWindow.xaml`
- Create: `src\MainWindow.xaml.cs`
- Delete: `src\MainForm.cs`, `src\SessionDial.cs`, `src\Program.cs`

**Interfaces:**
- Consumes: `PlayerSession`, `HardwareVirtualization`, `TempCleanup`, `DesktopAppearance`, `DialogWindow`, `Themes\LiquidGlass.xaml`.
- Produces: Complete WPF UI replacing WinForms, matching all existing state transitions, tooltips, dialogs, keyboard focus, reduced-motion & minimize handling, and restore-on-stop/close guarantees.

- [ ] **Step 1: Create `src\App.xaml` and `src\App.xaml.cs`**

Decorate `App` with `[Obfuscation(Feature = "renaming", Exclude = true, ApplyToMembers = true)]`.
Override `OnStartup` in `App.xaml.cs` (and manage single-instance `Mutex(true, @"Local\AmareBooster.Session.v1", out first)` stored across app lifetime and disposed in `OnExit`):
  - If `!first`, show `DialogWindow.ShowMessage(null, "Amare-Booster", "Amare-Booster is already open in this Windows session.", false, false)` and call `Shutdown(0)`.
  - Otherwise instantiate and show `MainWindow`.

- [ ] **Step 2: Create `src\MainWindow.xaml`**

Build the dark Liquid Glass layout (~`720 x 520` DIPs, `ResizeMode="CanMinimize"`, `WindowStartupLocation="CenterScreen"`, `Title="Amare-Booster"`, `Icon="pack://application:,,,/assets/amare.ico"`):
  - **Custom Glass Header (`48px`):** App icon + `Amare-Booster` title (`IsHitTestVisible="False"` on non-interactive title text), `Animations` pill switch (`x:Name="AnimationsCheck"`), `FPS setup` glass button (`x:Name="FpsHelpButton"`), Minimize (`x:Name="MinimizeButton"`) and Close (`x:Name="CloseButton"`), all with `shell:WindowChrome.IsHitTestVisibleInChrome="True"`.
  - **Focal Session Stage:** Smoked-glass hero container (`x:Name="SessionStageBorder"`) with 1px directional highlight rim (`x:Name="SessionRimHighlight"`), centered **Session State Pill** (`x:Name="StatusDot"` + `x:Name="StatusBadgeText"`), large focal headline (`x:Name="HeadlineText"`, `28px` semibold), concise subline (`x:Name="DetailText"`), and the prominent shared **Start / Stop CTA** (`x:Name="BoostButton"`, centered with generous vertical breathing room, initial focus target).
  - **Environment & Target Strip:** Two-column smoked-glass capsule row:
    - Left: `EMULATOR` label + `x:Name="TargetText"` + `Choose player…` / `Use auto-detect` ghost glass button (`x:Name="ChoosePlayerButton"`).
    - Right: `VIRTUALIZATION (VT-X / AMD-V)` label + `x:Name="VirtualizationText"` (`Checking…` initially, with tooltip).
  - **Windows Telemetry Strip:** Two balanced smoked-glass panels:
    - Left: `CPU SCHEDULING` + `x:Name="PriorityText"`.
    - Right: `EXECUTION SPEED` + `x:Name="PowerText"`.
  - **Temp Cleanup Footer Strip:** Compact glass bar with `Temp cleanup` title, `x:Name="CleanupInfoText"` summary, and `Scan temp files` button (`x:Name="CleanButton"`).

- [ ] **Step 3: Create `src\MainWindow.xaml.cs`**

Decorate `MainWindow` with `[Obfuscation(Feature = "renaming", Exclude = true, ApplyToMembers = true)]`.
Implement C# 5 compatible logic preserving 100% of `MainForm.cs` behavior plus refined Liquid Glass interactions:
  - Initialize `AnimationsCheck.IsChecked = DesktopAppearance.WindowsAnimationsEnabled()`.
  - Configure `DispatcherTimer` (`Interval = TimeSpan.FromSeconds(3)`), `PlayerSession`, and async `HardwareVirtualization.ReadStatus()` on `Loaded`.
  - Focus `BoostButton` on `ContentRendered`.
  - Handle `StateChanged`: when `WindowState == WindowState.Minimized`, immediately stop all decorative animations (searching dot pulse, transition flare, button hover sheen). When restored and `MotionEnabled` is true and state is `Searching`, resume quiet searching pulse.
  - Handle `AnimationsCheck` `Checked`/`Unchecked`: stop or enable decorative motion immediately without blocking functional state updates.
  - Implement smooth `Waiting for player` -> `Boost active` visual transition: swap focal pill/border brushes (muted smoke -> subtle cyan search -> elevated glacier-cyan active rim) and run a one-shot `220ms` crossfade + subtle `4px -> 0` entrance on the focal headline/badge when `MotionEnabled && WindowState != WindowState.Minimized`.
  - Implement `Button_MouseEnter` sheen trigger + `PreviewMouseLeftButtonDown`/`Up`/`MouseLeave` press scale compression cleanly respecting `MotionEnabled` & minimized state.
  - Implement `SelectPlayer()` (`Microsoft.Win32.OpenFileDialog`, exact `bluestacks` / `msiappplayer` check via `FileVersionInfo`), `Toggle()`, `Poll()`, `UpdateView()`, `RunCleanup()` (async scan -> `DialogWindow` Yes/No confirmation -> async `TempCleanup.Clean`), and `OnClosing` (`session.Stop()`, `DialogWindow` prompt on incomplete restore if `running` restore fails during interactive close).

- [ ] **Step 4: Remove legacy WinForms source files**

Delete `src\MainForm.cs`, `src\SessionDial.cs`, and `src\Program.cs`.

- [ ] **Step 5: Build & smoke-test compilation**

Run:
`.\build.cmd --batch`
`.\build.cmd --debug --batch`
`.\build.cmd --protected --batch`
Expected:
- Ordinary Release exits `0` and emits ONLY `dist\Amare-Booster.exe` (no `mscorlib.dll` or `*.nlp` in `dist\`).
- Debug exits `0` and emits `bin\Debug\Amare-Booster.exe`.
- `--protected` exits non-zero clearly reporting that `VMProtect_Con.exe` (VMProtect Professional/Ultimate 3.8+) was not found and leaves `dist\Amare-Booster.exe` untouched (and creates no `dist\protected\Amare-Booster.exe`).

---

### Task 4: Full Runtime Verification & Screenshot Capture

**Files:**
- Capture/Replace: `assets\preview.png`

- [ ] **Step 1: Inspect built EXE metadata, icon, manifest, and selective attribute**

Run PowerShell / .NET reflection inspection on `dist\Amare-Booster.exe` to verify `requireAdministrator` embedded manifest, `assets\amare.ico` resource, `AssemblyDescription` (zero game names), `AnyCPU` PE header, and `[Obfuscation(Feature = "virtualization", Exclude = false)]` on `TempCleanup.FormatSize`.

- [ ] **Step 2: Run interactive verification on elevated `dist\Amare-Booster.exe` + real MSI App Player 5 (`HD-Player.exe`)**

Test all required runtime scenarios (elevated launch, single-instance check, `Ready to boost` + `Virtualization (VT-x / AMD-V)` status, **Start boost** -> `Waiting for player`, launching `C:\Program Files\BlueStacks_msi5\HD-Player.exe` -> `Boost active` + real Windows `CPU scheduling` / `Execution speed`, **Stop boost** -> priority & power restored, **close-and-restore** while active, `Choose player…` valid & invalid EXE checks, `Animations` toggle & minimize suspension, `FPS setup` modal, and `Scan temp files` preview + confirmation with real temporary `.tmp` test files older than 7 days cleaned up safely afterward).
Capture clean PNG screenshot of the redesigned app (`assets\preview.png`) containing zero game names and visually inspect it with `read_file`.

---

### Task 5: Update English README & Final Clean Verification

**Files:**
- Modify: `README.md`

- [ ] **Step 1: Rewrite `README.md` in clear English**

Include:
  - Concise overview and updated screenshot (`assets/preview.png`).
  - Visual Studio 2022 build instructions (`Amare-Booster.sln`, `.NET desktop development` + `.NET Framework 4.8 targeting pack & SDK`, `Debug` vs `Release`, `dist\Amare-Booster.exe` vs `bin\Debug\Amare-Booster.exe`).
  - Command-line ordinary build instructions (`.\build.cmd` and `.\build.cmd --debug`).
  - Separate **Protected Release build** section documenting: supported protector (**VMProtect Professional or Ultimate 3.8+** via `VMProtect_Con.exe`), selective virtualization scope (`TempCleanup.FormatSize` outside UI rendering and emulator polling), license handling (kept strictly outside the repository), how to configure `VMPROTECT_CON` / `VMProtectConPath` (and optional `VMPROTECT_VMP` / `VMProtectProjectPath`), command to run (`.\build.cmd --protected` or `MSBuild Amare-Booster.sln /p:Configuration=Release;ProtectRelease=true`), exact output path (`dist\protected\Amare-Booster.exe`), and behavior when VMProtect or a valid license is absent.
  - Updated usage instructions (dark Liquid Glass UI, `Start boost` / `Stop boost`, `Choose player…`, `Animations`, `FPS setup`, CPU scheduling, Execution speed, VT-x / AMD-V, Temp cleanup).
  - Verify zero game names appear anywhere in `README.md`.

- [ ] **Step 2: Run final post-edit builds & workspace cleanliness check**

Run `.\build.cmd --batch`, `.\build.cmd --debug --batch`, `.\build.cmd --protected --batch`, and `git status` after the final edit, verify every deliverable and output path, and remove any temporary test artifacts.
