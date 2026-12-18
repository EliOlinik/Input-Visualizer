# Input Visualizer: notes for agents

## Introduction

**What it is:** a small Windows desktop utility that shows the live input of one game controller: each axis on a running graph, buttons and hat switches. It is the read-only companion to HOTAS Controller (`../HOTAS_Controller`), with the same stack and layering. Read `README.md` for the user-facing description.

**Scope:**
- In scope: listing HID game controllers (usage page 0x01, usages 0x04/0x05/0x08), decoding their input reports, graphs, hot-plug.
- Out of scope: changing devices in any way, remapping, calibration, force feedback, recording to file, network access, non-Windows platforms.
- No administrator rights and no data files. Logs only, under `%LocalAppData%\InputVisualizer\logs\`.

| Area | Choice |
|---|---|
| Language and runtime | C# on .NET 8 (SDK pinned to 8.0.425 in `global.json`) |
| UI | WPF (`net8.0-windows`), MVVM with CommunityToolkit.Mvvm 8.4.2 |
| Input | Windows Raw Input + HID parsing (`hid.dll` HidP_*), hand-written P/Invoke in `Win32/NativeMethods.cs` |
| Logging | Serilog 4.4.0 with Serilog.Sinks.File 7.0.0 |
| Tests | xUnit (`tests/InputVisualizer.Tests`), Core only |
| Packaging | `publish.cmd` / `publish.ps1`, single file, self-contained, win-x64 |

## Layout

```
src/InputVisualizer.Core    net8.0          models, HID value maths, layout building, AxisHistory, ControllerState, IInputService
src/InputVisualizer.Win32   net8.0-windows  RawInputService / RawInputSession / RawInputDevices, NativeMethods
src/InputVisualizer.App     net8.0-windows  WPF. AxisGraph control, view models, Fakes (--fake)
tests/InputVisualizer.Tests xUnit on Core
tools/icon/Build-AppIcon.ps1 draws the app icon with WPF (Windows PowerShell 5.1, -STA) into src/InputVisualizer.App/Assets
```

- Dependencies point inward: App -> Win32 and Core; Win32 -> Core; Core -> nothing.
- Decision logic goes in Core as pure code with tests (`HidValue`, `HatDirection`, `LayoutBuilder`, `AxisHistory`).
- `--fake` runs the UI on `FakeInputService`; keep it in step with features so the UI can be tried and screenshotted without hardware.

## How input flows

- **Input has its own thread.** `RawInputService.Start()` starts a high-priority thread ("Raw input") that creates a hidden message-only window (`HWND_MESSAGE`) and registers the three usages to it with `RIDEV_INPUTSINK | RIDEV_DEVNOTIFY`. The thread does nothing else, so UI work (rendering, window drags, GC pauses) cannot delay reports, squash their timestamps or overflow the Raw Input queue. The UI window knows nothing about Raw Input.
- `WindowProc` runs on that thread. It takes `MonotonicClock.NowMs` **first** on WM_INPUT (the arrival time), always lets DefWindowProc see WM_INPUT, and catches every exception: one escaping into native code would kill the process. Keep the WndProc delegate in a field, because native code only holds a pointer to it.
- `DevicesChanged` is posted back to the `SynchronizationContext` captured in `Start` (the UI thread). Shutdown: `Dispose` posts `WM_STOP` (WM_APP+1), and the thread removes the registration, destroys the window, leaves the loop and unregisters the class. It is a background thread, so a hang cannot keep the process alive.
- `Open(controller)` re-finds the device by interface path (the Raw Input handle changes on replug), reads preparsed data, builds the layout with `LayoutBuilder`, and makes the one active `RawInputSession`. Input for other devices is dropped after reading the header.
- A report's first byte is its report id (0 when the device has none). Only usages declared with that id are read from it; the others keep their values. Buttons are read per (report id, page, link collection) group: clear the group, then set what `HidP_GetUsages` returns.
- `HidP_GetUsageValue` does not sign-extend. `HidValue.ToLogical` does, for fields with a negative logical minimum. `HidValue.FixRange` repairs broken ranges (max read back as -1, both limits 0).
- **Locking:** the session decodes each WM_INPUT under `ControllerState.SyncRoot`, so the UI never sees half a report. `MainViewModel.Tick` (on `CompositionTarget.Rendering`) copies the values with `ControllerState.CopyTo(snapshot)` (a reused `ControllerSnapshot`) and reads only the snapshot. The live arrays are `internal` so the App cannot read them unlocked. `AxisHistory` has its own lock, because `AxisGraph` calls `CopyWindow` during render. Lock order is always state, then history.
- `RawInputSession.Dispose` (UI thread) takes the state lock before freeing the preparsed data, so it waits for a report being decoded. `ProcessRawHid` checks `_disposed` inside the lock. The service swaps `_session` with `Volatile`/`Interlocked`.
- Do not raise PropertyChanged per report; devices send up to 1000 a second. The UI updates once per frame.
- Fake mode also writes from a background thread ("Fake input", about 1 ms steps), so it exercises the same locking. `ConcurrencyTests` run a writer and a reader together to catch torn reads.
- `AxisHistory` folds samples into 10 ms buckets keeping min/max/last, and stores only buckets that got a sample. `AxisGraph` draws held values as steps and each bucket as a vertical min..max stroke.

## App icon

- A white sine wave (1.5 periods, even amplitude) on a blue gradient tile, ending in a light-blue "now" dot on the centre line, like the graphs' right edge. The faint centre line is only drawn at 32 px and up, and the stroke is thicker at 24 px and below.
- Change the shapes in `tools/icon/Build-AppIcon.ps1` and rerun it. Never edit the `.ico` by hand. Pass a path as the first argument to also write a preview sheet with all sizes.
- Rejected designs: a wave whose amplitude grows towards a peak read as a check mark or a "W".

## Themes (light and dark)

- `App.xaml` merges two dictionaries: index 0 is the palette (`Themes/Light.xaml` or `Themes/Dark.xaml`), index 1 is `Themes/Controls.xaml`. `ThemeService.Apply` replaces index 0, and `DwmSetWindowAttribute(DWMWA_USE_IMMERSIVE_DARK_MODE)` sets the title bar. `MainWindow` calls `ApplyTitleBar` in `OnSourceInitialized`, because the handle does not exist earlier.
- **Every colour is a `DynamicResource` key** present in both palettes. `StaticResource` would not switch live. Never put a hex colour or `Gray`/`White` in `MainWindow.xaml`: add a key to **both** palette files.
- .NET 8 WPF has no dark theme: the stock ComboBox, ScrollBar and ProgressBar templates ignore `Background`. So `Controls.xaml` replaces the templates of Button, ToggleButton, ComboBox/ComboBoxItem, ProgressBar, ScrollBar, StatusBar and ToolTip. A new kind of standard control needs a template there too, or it stays light in dark mode.
- **Keyed styles in `Controls.xaml` end in `Style` and must never share a name with a palette brush.** A style named `ScrollThumb` (same as the thumb brush) won the `DynamicResource ScrollThumb` lookup, because it is nearer, so every scrollbar threw "'System.Windows.Style' is not a valid value for property 'Background'". It only showed once a controller had enough axes to need a scrollbar (the X-56 throttle). When testing theme changes, also shrink the window so the scrollbars appear.
- A local style on a templated control must use `BasedOn` with the keyed style (for example `BasedOn="{StaticResource FlatToggleButton}"`, as the Pause button does), otherwise it drops the theme template.
- The axis graphs stay dark in both modes, like an oscilloscope (colours are in `AxisGraph`).
- The choice is stored by `Core/Settings/SettingsStore` in `%LocalAppData%\InputVisualizer\settings.json`. `ThemeChoice.System` (the default, or no file) follows the Windows `AppsUseLightTheme` registry value at startup. A damaged or oversized file loads as defaults; saving never throws.
- Testing a theme change writes the user's real settings file. Check whether it existed before, and restore it (or delete it) afterwards.

## Error handling

- `App.OnDispatcherUnhandledException` goes through `Core/Diagnostics/ErrorThrottle`: each distinct error (type and message) is logged in full and shown **once** per run, and repeats only add a one-line summary every 10 s. Never show a modal dialog directly from that handler. A dialog runs a nested message loop that lays the window out again, so a layout error re-enters the handler inside itself. With the scrollbar bug that nested 39 dialogs deep and crashed with a stack overflow (`0xC00000FD`, seen in the Application event log, not our log).
- The dialog is queued with `Dispatcher.BeginInvoke` at **Normal** priority, never Background: Background is below layout, so it never ran while layout failed on every pass. A `_errorDialogOpen` flag prevents a second dialog while one is open.
- When the log ends without "Exiting", check the Windows Application event log (Application Error, id 1000) for the crash code.
- To test this path: temporarily rename `ScrollThumbStyle` back to `ScrollThumb` in `Controls.xaml` (working copy only), run `--fake` and shrink the window so a scrollbar appears, then `git checkout` the file.

## Build, test, run

- `dotnet build InputVisualizer.sln` and `dotnet test InputVisualizer.sln`: keep 0 warnings, 0 errors, all tests green. Check with `dotnet build --no-incremental` before claiming 0 warnings: an incremental build skips up-to-date projects and hides their warnings (xUnit1031 in `ConcurrencyTests` slipped through that way once).
- Projects with native code use `<PlatformTarget>x64</PlatformTarget>`.
- The app needs **no elevation**, so an agent can launch it. `--fake` is safe to screenshot. Real mode is read-only, but stop only processes you started (by pid).
- Do not build into a folder the user is running from (locked files); ask them to close the app.

## Hardware notes

- Logitech G923 (046D:C266) on the user's machine: X is 16-bit (wheel), Y/Z/Rz are 8-bit pedals, one 8-way hat, 25 numbered buttons, plus 8 vendor-page (0xFF00) "buttons". Vendor pages are filtered out in `LayoutBuilder`.
- The user confirmed live input works on real hardware (2026-12-18, first version). The user also confirmed it after input moved to the dedicated thread and message-only window (2026-12-18, X-56 Rhino stick and throttle). An agent cannot move the controls, so ask the user to re-check after changes to decoding.

## Code standards and workflow

Same as HOTAS Controller: nullable on, records for models, comments explain why, `[ObservableProperty]`/`[RelayCommand]`, one test file per Core class, README updated with every user-visible feature. PowerShell 5.1 is the shell (no `&&`). **When rewriting files from PowerShell, use `[IO.File]::ReadAllText/WriteAllText`**: `Get-Content -Raw` reads BOM-less UTF-8 as ANSI and mangles characters such as `·` (it happened once).

## Git and GitHub workflow

- Public repo `EliOlinik/Input-Visualizer` (MIT), default branch `main`.
- `main` is protected by the ruleset `main_guard` (copied from the HOTAS repo): changes go through a **pull request** (no approval required, the user merges), and deletion and force-push are blocked. Do not push to `main` directly.
- **Ask before anything outward-facing or hard to reverse:** merging a PR, deleting remote branches, force-pushing, changing visibility or the ruleset. Committing and pushing a feature branch and opening its PR is fine when asked.
- **Branch names:** `dev/feature/<name>`, `dev/bugfix/<name>`, `chore/<name>`. Create the branch before making changes. One topic per PR.
- **Stage explicitly** (`git add README.md src tests ...`), never `git add -A`, and check `git status` first: screenshots and other stray files must stay out.
- Commit messages: short imperative subject, bullet body, then the `Co-Authored-By` trailer for the current model. A multi-line `git commit -F -` here-string fails in PowerShell 5.1; use several `-m` arguments with backtick continuations.
- PR descriptions: summary, design notes, and a testing section saying exactly what was and was not verified on hardware (an agent can screenshot `--fake` and run real mode, but cannot move the controls). End with `🤖 Generated with [Claude Code](https://claude.com/claude-code)`. Write the body to a file in the session scratchpad and pass `--body-file <file>` (then delete it): PowerShell 5.1 splits arguments at double quotes even when the text is in a variable (`--body $body` failed on PR #1). To edit an existing PR body, never round-trip `gh pr view --json body` through a PowerShell variable: the output becomes an array of lines that `WriteAllText` joins with spaces (it flattened PR #2 once). Rewrite the whole body from a here-string instead.
- `gh` may be missing from PATH in an old session: refresh `$env:Path` from the Machine and User values.
- After the user merges: `git checkout main`, `git pull --ff-only`, then offer to delete the merged local branch.
- LF-to-CRLF warnings on commit are expected on this machine.
