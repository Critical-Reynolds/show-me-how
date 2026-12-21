# Show Me How

**An on-screen tutor for Windows that shows you how to do things, one step at a time.**

Ask how to do something, for example *"In Blender, help me make a pirate chest"*. A virtual cursor appears on
your screen, glides to the right button, circles or highlights it, writes the instruction by hand, and waits
for you to do it. When you have, it looks at your screen again and shows you the next step. It never clicks
or types for you: you stay in control and learn by doing.

[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)
![Platform: Windows](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D6)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)

<p align="center">
  <img src="docs/demo.gif" alt="The Show Me How cursor circling a menu, highlighting a menu item, boxing the scale fields and writing instructions by hand, while a step panel tracks the lesson" width="800">
</p>

<p align="center"><sub>A recorded lesson in a stand-in 3D app. The cursor, drawings, handwriting and step panel are all Show Me How.</sub></p>

## Why

Learning new software usually means pausing a video, hunting for a button somebody else could see, and
losing your place. Show Me How points at the real thing, on your real screen, in the app you are using.
Being shown *where* to look also makes dense, cluttered interfaces far easier for people with low vision.

## Features

- **Points at the real thing.** Claude reads a screenshot of your screen and finds the exact button, menu
  item or field for the next step.
- **Draws like a teacher with a pen.** Hand-drawn circles, boxes, underlines, highlighter strokes and arrows,
  plus instructions written in script. Any colour, three sizes, at any angle.
- **Moves like a person.** The cursor follows natural curved paths with a small overshoot, so your eye can
  follow it.
- **Waits for you.** It notices when you have clicked the target, typed a shortcut, or when the window has
  finished changing, and only then checks your progress.
- **Remembers the lesson.** It keeps the goal, the plan, and which steps are done and still to do, saved after
  every step. Pause and resume later, even after a restart.
- **Knows which app you're in.** When you double-tap <kbd>Shift</kbd> it reads the window in front (its title,
  program and publisher), so it can tell Blender from Excel, or which game you're playing. Claude names the app
  once, and Show Me How links that name to the program so it recognises it next time.
- **Learns from past lessons.** Useful facts it finds while teaching an app ("Export is under File > Export",
  "the bank is south-west of the fountain") are saved for that app, along with a summary of each lesson. The
  next lesson in the same app starts from what worked before instead of from scratch.
- **Looks things up.** When Claude isn't sure how to do something (a niche program, a new version whose menus
  moved, a game quest) it searches the web and reads the documentation first, then remembers what it found.
- **Never in your way.** The overlay is transparent and click-through: you use your apps normally underneath
  it. A step panel in the corner moves out of the way of whatever it's pointing at.
- **Talk or type.** Double-tap <kbd>Shift</kbd> to open the prompt box. Speak (speech recognition runs
  locally with Whisper) or type.
- **Your choice of model.** Switch between Claude Haiku, Sonnet and Opus from the prompt box or the tray icon.

<table>
  <tr>
    <td width="33%"><img src="docs/click-add.png" alt="A hand-drawn blue circle around the Add menu with 'Click Add' written beside it"></td>
    <td width="33%"><img src="docs/set-size.png" alt="A red hand-drawn box around the Scale fields with 'Set the size here' written at an angle"></td>
    <td width="33%"><img src="docs/annotate.png" alt="An orange arrow pointing at the shaped box with 'Nice chest shape!' written in green"></td>
  </tr>
  <tr>
    <td align="center"><sub>Points at the exact control</sub></td>
    <td align="center"><sub>Boxes, highlights and notes at any angle</sub></td>
    <td align="center"><sub>Arrows, colours and encouragement</sub></td>
  </tr>
</table>

## Requirements

- Windows 10 or 11
- [.NET 10 SDK](https://dotnet.microsoft.com/download) to build
- [Claude Code](https://code.claude.com/docs), installed and signed in. Show Me How runs
  `claude -p` for each step. It looks for `claude` on your `PATH` or in `%USERPROFILE%\.local\bin`.

## Getting started

```powershell
git clone https://github.com/Critical-Reynolds/show-me-how.git
cd show-me-how
dotnet run
```

Show Me How starts in the notification area (look for the arrow icon by the clock).

1. Double-tap <kbd>Shift</kbd>.
2. Say or type what you want to learn, such as *"How do I add a table of contents in Word?"*, and press
   <kbd>Enter</kbd>.
3. Follow the cursor. It moves on when you have done each step.

The first time you click the microphone, it offers to download Whisper's English speech model (about 60 MB).
After that, speech recognition runs entirely on your PC.

### Install it (to draw over the Start menu too)

Run from source, the overlay draws over every normal window but not over the Start menu, search or the
taskbar's pop-ups. Windows reserves that layer for accessibility tools that are **signed** and installed in a
**protected folder**. The install script does both:

```powershell
powershell -ExecutionPolicy Bypass -File install\Install-ShowMeHow.ps1
```

It creates a code-signing certificate for your PC (once; the private key can't be exported and the certificate
can only sign code), builds and signs the app, then asks Windows for permission once to trust that certificate
and copy the app to `C:\Program Files\ShowMeHow`. It adds **Show Me How** to the Start menu and starts it. Run
it again to update after changing the code. To remove everything, including the certificate:

```powershell
powershell -ExecutionPolicy Bypass -File install\Uninstall-ShowMeHow.ps1
```

## During a lesson

Double-tap <kbd>Shift</kbd> and say or type any of these:

| Say | What happens |
| --- | --- |
| `next` / `back` | Skip ahead or go back a step |
| `repeat` | Show the current step again |
| `pause` / `resume` | Stop watching; carry on later from the same step |
| `retry` | Try again after an error |
| `end lesson` | Finish and archive the lesson |
| `new lesson <goal>` | Start something else |
| `hide steps` / `show steps` | Toggle the step panel |
| `forget this app` | Delete everything it has learned about the app you're in |
| *"Draw a rectangle around the banker"* | Mark anything on screen, in the shape and colour you ask for |
| *any question* | Ask about what you are doing; it answers and adjusts the plan if needed |

## Privacy

- Each step sends **one screenshot of your main monitor** to Claude, through your own Claude Code sign-in.
  Nothing is sent while no lesson is running.
- Along with it goes the **title and program name of the window in front** (for example
  `"Untitled - Blender 4.2"`, `blender.exe`), which is usually visible in the screenshot anyway.
- When Claude looks something up, the search runs through Claude Code's web search. Turn it off with
  **Look things up on the web** in the tray menu.
- Speech recognition is local. Audio never leaves your PC.
- Lessons, what it has learned, and settings are stored locally (tray menu → **Open what I've learned…**, or
  say `forget this app`):

| What | Where |
| --- | --- |
| Current lesson | `%APPDATA%\ShowMeHow\lessons\current.json` |
| Finished lessons | `%APPDATA%\ShowMeHow\lessons\archive\` |
| What it learned, one file per app | `%APPDATA%\ShowMeHow\memory\` |
| Settings | `%APPDATA%\ShowMeHow\settings.json` |
| Voice model | `%APPDATA%\ShowMeHow\models\` |
| Log and latest screenshot | `%TEMP%\ShowMeHow\` |

## Limitations

- Works on the **main monitor** only.
- Drawing over the Start menu and system pop-ups needs the installed, signed build (see *Install it*).
- Each step takes a few seconds while Claude looks at the screen, so it suits menus, settings and workflows
  better than fast-paced action. A step where it searches the web takes longer (about 30 seconds).
- What it learns is only as good as what Claude saw or read. If a saved fact is wrong, say `forget this app`
  or edit the app's file in the memory folder.
- Apps in exclusive fullscreen (some games) hide the overlay. Use borderless windowed mode.
- Very small, dense icons can occasionally be missed by a few pixels.
- The overlay hides for a split second while each screenshot is taken, so Claude never sees its own
  drawings.

## How it works

```
 you ask ──► screenshot ──► Claude (plan + next action as JSON) ──► cursor moves, draws, writes
    ▲                                                                        │
    └──────── you do the step ◄── watches clicks, keys and screen changes ◄──┘
```

| Part | Files |
| --- | --- |
| Overlay, cursor, pen and handwriting, step panel | `OverlayWindow.xaml(.cs)`, `OverlayInk.cs`, `OverlayHud.cs` |
| Human-like motion, hand-drawn shapes, pen styles | `HumanMotion.cs`, `Sketch.cs`, `InkStyle.cs` |
| Lesson loop, prompt and answer format, lesson memory | `Tutor.cs`, `TutorBrain.cs`, `Lesson.cs` |
| Which app is in front; what was learned about each app | `AppDetector.cs`, `MemoryStore.cs` |
| Claude Code integration (including web lookup) | `ClaudeRunner.cs` |
| Screen capture and change detection | `ScreenCapture.cs`, `ScreenWatcher.cs` |
| Hotkey, prompt box, voice, tray menu | `InputHooks.cs`, `PillWindow.xaml(.cs)`, `VoiceInput.cs`, `TrayIcon.cs` |

### Developer test modes

```powershell
dotnet run -- demo                          # every shape, colour and angle, without calling Claude
dotnet run -- locate "the Add menu"         # ask Claude where something is and mark it
dotnet run -- ask "make a pirate chest in Blender" --model sonnet
dotnet run -- dot 960 540                   # a dot at a physical screen point
dotnet run -- watchtest 10                  # log when the screen changes and settles
dotnet run -- whatapp 5                     # log which app is in front, once a second
dotnet run -- turntest "turn on word wrap"  # plan a lesson for the window in front without drawing; logs lookups and what it learned
dotnet run -- showcase <folder>             # record the README demo frames (rendered by the overlay itself)
```

## Contributing

Issues and pull requests are welcome. Please describe the app and the step where the tutor went wrong.
The log in `%TEMP%\ShowMeHow\log.txt` helps a lot.

## License

[MIT](LICENSE)
