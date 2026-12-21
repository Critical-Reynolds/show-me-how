# Show Me How

**An on-screen tutor for Windows that shows you how to do things, one step at a time.**

Ask how to do something, for example *"In Blender, help me make a pirate chest"*. A virtual cursor appears on
your screen, glides to the right button, circles or highlights it, writes the instruction by hand, and waits
for you to do it. When you have, it looks at your screen again and shows you the next step. It never clicks
or types for you: you stay in control and learn by doing.

[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)
![Platform: Windows](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D6)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)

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
- **Never in your way.** The overlay is transparent and click-through: you use your apps normally underneath
  it. A step panel in the corner moves out of the way of whatever it's pointing at.
- **Talk or type.** Double-tap <kbd>Shift</kbd> to open the prompt box. Speak (speech recognition runs
  locally with Whisper) or type.
- **Your choice of model.** Switch between Claude Haiku, Sonnet and Opus from the prompt box or the tray icon.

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
| *"Draw a rectangle around the banker"* | Mark anything on screen, in the shape and colour you ask for |
| *any question* | Ask about what you are doing; it answers and adjusts the plan if needed |

## Privacy

- Each step sends **one screenshot of your main monitor** to Claude, through your own Claude Code sign-in.
  Nothing is sent while no lesson is running.
- Speech recognition is local. Audio never leaves your PC.
- Lessons and settings are stored locally:

| What | Where |
| --- | --- |
| Current lesson | `%APPDATA%\ShowMeHow\lessons\current.json` |
| Finished lessons | `%APPDATA%\ShowMeHow\lessons\archive\` |
| Settings | `%APPDATA%\ShowMeHow\settings.json` |
| Voice model | `%APPDATA%\ShowMeHow\models\` |
| Log and latest screenshot | `%TEMP%\ShowMeHow\` |

## Limitations

- Works on the **main monitor** only.
- Each step takes a few seconds while Claude looks at the screen, so it suits menus, settings and workflows
  better than fast-paced action.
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
| Claude Code integration | `ClaudeRunner.cs` |
| Screen capture and change detection | `ScreenCapture.cs`, `ScreenWatcher.cs` |
| Hotkey, prompt box, voice, tray menu | `InputHooks.cs`, `PillWindow.xaml(.cs)`, `VoiceInput.cs`, `TrayIcon.cs` |

### Developer test modes

```powershell
dotnet run -- demo                          # every shape, colour and angle, without calling Claude
dotnet run -- locate "the Add menu"         # ask Claude where something is and mark it
dotnet run -- ask "make a pirate chest in Blender" --model sonnet
dotnet run -- dot 960 540                   # a dot at a physical screen point
dotnet run -- watchtest 10                  # log when the screen changes and settles
```

## Contributing

Issues and pull requests are welcome. Please describe the app and the step where the tutor went wrong.
The log in `%TEMP%\ShowMeHow\log.txt` helps a lot.

## License

[MIT](LICENSE)
