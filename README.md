# Input Visualizer

<img src="src/InputVisualizer.App/Assets/app-icon.png" width="96" alt="App icon: a white waveform on a blue tile">

A small Windows desktop utility that shows, live, what a game controller is sending: every axis on a running graph, every button, and every hat switch. It works with joysticks, HOTAS sticks and throttles, gamepads, wheels and pedals (any HID game controller, over USB or Bluetooth).

It is the companion to HOTAS Controller: that app switches controllers on and off, and this one shows what a controller is doing. Use it to check a worn axis for noise or dead zones, find which number a button has, or see how a game is receiving your inputs.

## Features

- **Controller picker.** Lists every connected joystick, gamepad and multi-axis controller by name, with its VID:PID. Plugging and unplugging is picked up automatically.
- **Running graph per axis.** The newest value is at the right edge and history scrolls left. You can show 5, 10, 30 or 60 seconds. Each row also shows the raw value the device reports, the position as a percentage, and a bar.
  - The graph draws values as steps, because devices send discrete samples. Very fast movements are not lost: when several samples land on one pixel, the graph draws their full min-to-max travel. A sensor that jitters shows up as a thick, fuzzy line.
  - **Pause** freezes the graphs so you can look at them; input is still recorded in the background. **Clear** erases the history.
- **Buttons** light up while pressed, numbered as Windows numbers them. Hover over one to see its full name.
- **Hats** (POV switches) show as a compass with the direction named.
- **Works in the background.** Input is read even while a game or another window has the focus, so you can watch it next to the game.
- **Read-only and safe.** The app uses the Windows Raw Input API: it never opens the device for exclusive use, never changes it, and needs no administrator rights.
- If the watched controller is unplugged, its last values stay on screen with a "disconnected" banner. When you plug it back in, the app picks it up again.
- The status bar shows how many reports per second the controller is sending.
- **Light and dark mode.** The app starts in the same mode as Windows (Settings > Personalization > Colors > app mode). The sun/moon button at the right of the toolbar switches modes, title bar included, and the app remembers your choice from then on.

## Requirements

- Windows 10 or 11, x64.
- To build: the .NET 8 SDK (pinned to 8.0.425 in `global.json`).

## Build and run

```
dotnet build InputVisualizer.sln
dotnet test InputVisualizer.sln
dotnet run --project src/InputVisualizer.App
```

`dotnet run --project src/InputVisualizer.App -- --fake` runs on synthetic controllers (a gamepad and a HOTAS stick with moving axes), so the UI can be tried without hardware.

`publish.cmd` builds a self-contained single-file exe into `dist\`. The exe is large (around 65 MB) because it carries the .NET runtime.

The app icon is drawn in code by `tools\icon\Build-AppIcon.ps1`, which writes `app.ico` (16 to 256 px) and `app-icon.png` (512 px) to `src\InputVisualizer.App\Assets`. To change the icon, edit that script and run it with `powershell -NoProfile -STA -ExecutionPolicy Bypass -File tools\icon\Build-AppIcon.ps1`.

## How it reads input

The app registers for Raw Input from HID top-level collections with usage page 0x01 and usage 0x04 (joystick), 0x05 (gamepad) or 0x08 (multi-axis), and asks to keep receiving input in the background (`RIDEV_INPUTSINK`). For the selected controller it reads the HID descriptor (preparsed data) once to find the axes, hats and buttons, then decodes every report with `HidP_GetUsageValue` and `HidP_GetUsages`.

- **Input is received on a dedicated thread**, not the window's UI thread. Drawing, dragging or resizing the window therefore cannot delay reports or cause any to be dropped. Each report is timestamped when it arrives, so the graph's time axis reflects when the controller actually sent it, give or take a millisecond.
- The graph stores 10 ms slices and keeps each slice's minimum, maximum and last value, so short peaks always show. The numbers next to each graph, and the buttons and hats, update once per screen frame.

- Axis names come from the HID usage tables (X, Y, Z, Rx, Ry, Rz, Slider, Dial, Throttle, Rudder...). When two axes share a name, the second becomes "Slider 2".
- The value shown is in the device's logical units, and the percentage is its position between the logical minimum and maximum. Some descriptors declare a broken range (an unsigned 16-bit maximum that reads back as -1, or both limits 0). The app then uses the full range of the field instead.
- Vendor-defined usages (page 0xFF00 and above) are not shown, because they are device internals with no standard meaning.

## Known limitations

- Only HID game controllers are listed. Xbox controllers appear through the Windows HID driver, where the two triggers usually share a single axis (`Z`), as in DirectInput.
- Value arrays and controls declared only on vendor-defined pages are not shown.
- A controller that HOTAS Controller has disabled is not visible to Windows, so it is not listed here either.
- Your light/dark choice is kept in `%LocalAppData%\InputVisualizer\settings.json`. Delete the file to follow Windows again; a damaged file is ignored.
- Logs are written to `%LocalAppData%\InputVisualizer\logs\`, one file per day, and the last 14 are kept. When a controller is selected, the log records how its descriptor was understood (each axis with its range, each hat and each button).

## License

MIT
