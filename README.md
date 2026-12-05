# Click Macro Studio

A C# Windows Forms app for mouse and keyboard macros. It uses .NET 10 and has no third-party packages.

## Build on Windows

Open `ClickMacroStudio.csproj` in Visual Studio with .NET 10 support and the **.NET desktop development** workload. Press **F5** to build and run.

You can also run these commands in the project folder with the .NET 10 SDK.

```powershell
dotnet run --project .\ClickMacroStudio.csproj
dotnet publish .\ClickMacroStudio.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

The publish command puts the portable app in `bin\Release\net10.0-windows\win-x64\publish\`. Use `win-arm64` for a Windows ARM64 build.

## Configure and run

1. Select a profile, or use **New** or **Duplicate**. Set its name, optional shortcut, repeat range, and pointer restoration.
2. Edit the step table. Use **Add step**, **Duplicate step**, **Remove step**, and the reorder buttons to build a sequence. Click a cell or press **F2** to edit it.
3. Click **Save profiles & apply shortcuts** to keep edits and register shortcuts. Use **Start profile**, **Start all**, or a registered shortcut. The shortcut toggles its profile even when the app is minimized.
4. Watch **Running profiles** for each active profile’s current step, time until its next action, and completed sequences. Use **Stop all** to cancel every sequence. A running profile uses the settings it had when it started. Stop and restart it to apply edits to that run.

Use **Capture shortcut** to fill the selected profile's shortcut, or select a **KeyPress** step and use **Capture step key**. Hold any modifiers, press the final key, then release it to confirm. Use the dialog's **Cancel** button to leave the field as it was. Stop any running profiles before capturing. Windows-reserved shortcuts can be intercepted by the operating system. Save the profile to apply changes to its global shortcut.

Profiles are kept in `%LOCALAPPDATA%\ClickMacroStudio\profiles.json`. Changes are saved automatically when you close the app. Use **Save profiles & apply shortcuts** to save and apply new shortcuts without closing. A shortcut conflict is reported separately and does not prevent the profiles from being saved.

**Export profiles** saves all profiles, steps, and shortcuts to a JSON file you choose. Save that file outside the project folder before updating. **Import profiles** loads the JSON file, replaces the current list after confirmation, and saves it for the next launch. The app keeps a copy of the previously saved profiles in the profile folder if a saved file exists. Stop active profiles before importing. The backup from the standalone backup script also works with **Import profiles**.


### Profile settings

| Setting | Behavior |
| --- | --- |
| Shortcut | A key such as `Add` (Num +), `F9`, or a chord such as `Ctrl+Shift+F9`. Leave blank to disable. |
| Repeat min / max | Number of full sequences. Match the values for a fixed count, use a positive range for a random count, or use `0 / 0` to loop until stopped. |
| Never | Leave the pointer wherever the last mouse step put it. |
| AfterStep | Restore the pointer after each step that moves it, including a Move step. |
| AtEnd | Restore the position captured before this profile first moved the pointer, even if the run is stopped early. |

### Step settings

| Setting | Behavior |
| --- | --- |
| Action | Left, right or middle click, left or right double-click, Move, KeyPress, or Wait. |
| Target | Cursor, fixed Point, random Rectangle, or random Desktop position. |
| X / Y | Desktop coordinates for Point, or the rectangle's top-left corner. Negative coordinates work on monitors left of or above the primary display. |
| Width / Height | Rectangle dimensions in pixels. Only on-screen pixels are eligible. |
| Min delay / Max delay | Delay before this step, including the first step. Enter durations such as `250ms`, `2.5s`, `1m 30s`, `1h`, or `1d`. Bare numbers still mean milliseconds. Both values may be zero for playback with no intentional delay. The maximum is 24d 20h 31m 23.647s. |
| Key or chord | For KeyPress only. Enter a single key such as `Space` or `Enter`, or keys pressed together such as `Ctrl+A`. |
| Return pointer | `UseProfile` follows the profile setting. `PreviousPosition` returns the pointer immediately after this step moves it. `KeepPosition` leaves the pointer at the step's destination so a later Cursor step can use that location. |

The Return pointer column applies to click and move steps that reposition the pointer. A profile set to **AtEnd** still restores its starting pointer position when the run ends.

Select a click or move step. Use **Pick point** and click anywhere on a monitor to fill X and Y and set the target to Point. Use **Pick area** and drag across the desktop to fill X, Y, Width, and Height and set the target to Rectangle. Press Esc or right-click to cancel. Stop running profiles before opening a picker.

The initial profile uses the screenshot's `36 × 36` rectangle at `X -1332, Y 282`, waits `65–80` seconds between clicks, restores the pointer after each click, and uses **Num +**. If that rectangle is off-screen on your setup, pick new coordinates.

Profiles schedule their steps independently. Windows shares one pointer and one focused window, so simultaneous profiles interleave individual actions. A KeyPress goes to whichever window has focus when its step runs. Windows may reject input to a target running with higher privileges.

For a quick check, change a new profile to **Cursor**, set both delays to `1000`, set both repeat counts to `2`, and point at a blank Paint canvas after pressing Start. Add a Wait or KeyPress step, then start a second profile with a different shortcut to check concurrent playback.
