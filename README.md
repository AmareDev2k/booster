# Amare-Booster

Amare-Booster is a Windows desktop app for BlueStacks and MSI App Player. It gives the emulator's Windows process higher CPU scheduling priority during play and restores the original priority when the session ends.

![Amare-Booster in standby, with the Start boost button, emulator selection and temp cleanup](assets/preview.png)

## Build the EXE in Visual Studio

These steps use Visual Studio Community 2022 on Windows. Keep the whole project folder together so Visual Studio can find the source code, icon and administrator manifest.

1. **Install the C# desktop tools.** Open **Visual Studio Installer**. Choose **Install**, or **Modify** beside an existing installation. Select the **.NET desktop development** workload. Under **Individual components**, make sure **.NET Framework 4.8 targeting pack** and **.NET Framework 4.8 SDK** are selected. Apply the changes. [Visual Studio Community](https://visualstudio.microsoft.com/vs/community/) · [.NET Framework developer setup](https://learn.microsoft.com/en-us/dotnet/framework/install/guide-for-developers)
2. **Open the solution.** Start Visual Studio, choose **Open a project or solution**, and select `Amare-Booster.sln` from the top level of this repository. The solution already contains the C# project.
3. **Choose Release.** In the top toolbar, change **Debug** to **Release** and leave the platform on **Any CPU**. If the toolbar is hidden, use **Build → Configuration Manager** to make those selections.
4. **Compile.** Close any running copy of the booster. Choose **Build → Build Solution** or press **Ctrl+Shift+B**. Open **View → Output** and select **Build** to see the result and the output path. [Microsoft's Visual Studio build guide](https://learn.microsoft.com/en-us/visualstudio/ide/walkthrough-building-an-application?view=vs-2022)
5. **Run your build.** Open the project's `dist` folder in File Explorer and double-click **Amare-Booster.exe**. Approve the Windows administrator prompt. You can build with standard user permissions.

| Configuration | EXE location relative to the solution |
| --- | --- |
| Release | `dist\Amare-Booster.exe` |
| Debug | `bin\Debug\Amare-Booster.exe` |

**If Visual Studio reports missing reference assemblies or MSB3644**, install the **.NET Framework 4.8 Developer Pack**, reopen the solution and rebuild. The project targets version 4.8 specifically. [Microsoft .NET Framework 4.8 downloads](https://dotnet.microsoft.com/en-us/download/dotnet-framework/net48)

**If the build reports that the EXE is in use**, close Amare-Booster with its window's **X**, then build again.

### Build without Visual Studio

On a PC with the .NET Framework C# compiler, double-click `build.cmd` or run the command below in PowerShell from the project folder. It writes the same Release EXE path.

```powershell
.\build.cmd
```

## Use the booster

1. On Windows 10 or 11 with .NET Framework 4.8 or later, open `dist\Amare-Booster.exe`. Select **Start boost** before or after opening the emulator.
2. **Waiting for player** means the booster is checking for an emulator. **Boost active** means at least one connected player has elevated CPU priority or high-performance execution speed. The two status panels show which settings apply. You can minimize the window while playing.
3. If your installation stays on **Waiting for player**, select **Stop boost → Choose player…**. Pick the emulator's Windows executable from its installation folder and start the boost again. For example, MSI App Player 5 commonly uses `C:\Program Files\BlueStacks_msi5\HD-Player.exe`. [MSI App Player guide](https://ph.msi.com/faq/faq-8598)
4. Select **Stop boost** or close the window to restore the settings Amare changed. If the booster was force-closed through Task Manager, fully exit and restart the emulator to reset its process settings.

The **Animations** checkbox starts with your Windows animation preference. Check it for an immediate preview or clear it for a still interface. This choice applies to the current window. The dial turns briefly when you open the app or the boost status changes, and it stops when you minimize the window.

## What the performance settings do

| Status panel | What it controls |
| --- | --- |
| CPU scheduling | Requests **Above normal** priority for the player when its existing priority is lower. This can help when other apps compete for CPU time. [Windows scheduling priorities](https://learn.microsoft.com/en-us/windows/win32/procthread/scheduling-priorities) |
| Execution speed | Requests high-performance execution when Windows exposes the player's existing power policy. **Unavailable on this PC** means the booster could not read that policy. CPU scheduling still works independently. [Windows process power settings](https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-setprocessinformation) |

The booster changes scheduling settings on the Windows emulator process. Frame rate depends on your hardware, emulator settings and the game's frame-rate cap. To measure the effect on your PC, use **FPS setup** in the app, enable **Display FPS during gameplay** in the emulator if available, and compare the same scene with the session stopped and started. [BlueStacks FPS settings](https://support.bluestacks.com/hc/en-us/articles/360058986331-Customize-FPS-on-BlueStacks-5)

## Hardware virtualization

The **Virtualization (VT-x / AMD-V)** indicator reads the PC's status once when the window opens. You can check it before starting a boost. It reports what Windows can see about hardware virtualization. The emulator's own settings determine how it uses that hardware. [Windows processor features](https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-isprocessorfeaturepresent) · [Windows hypervisor status](https://learn.microsoft.com/en-us/windows/win32/cimwin32prov/win32-computersystem#properties)

| Display | Meaning |
| --- | --- |
| Enabled | Windows reports that firmware virtualization is enabled and available. |
| Hypervisor present | Windows detects a hypervisor. The firmware flag is not directly visible. |
| Not exposed | Windows reports neither the firmware feature nor a hypervisor. This can happen when virtualization is disabled or unavailable. |
| Unknown | Windows could not provide enough information to determine the status. |

## Clean temporary files

Choose **Scan temp files** to preview the count and size of eligible `.tmp` files older than seven days directly inside the administrator account's `%LOCALAPPDATA%\Temp` folder. Choose **Yes** to permanently delete the previewed files. Locked, changed, read-only and linked files are skipped. Stopping a boost restores scheduling settings only, so deleted files stay deleted.

