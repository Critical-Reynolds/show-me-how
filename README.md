# Show Me How

A Windows overlay tutor. Ask how to do something ("in Blender, help me make a pirate chest") and a virtual
cursor walks you through it on your screen, one step at a time: it glides to the right button, circles or
highlights it, writes what to do by hand, then waits for you to do it before checking your screen again.

## Run it

```powershell
dotnet run --project ShowMeHow.csproj
```

or run `bin\Debug\net10.0-windows\ShowMeHow.exe`. It sits in the notification area.

- **Double-tap Shift** to open the prompt box. Speak (once voice is set up) or type, then press Enter.
- Click the **model chip** in the box (or the tray menu) to switch between Claude Haiku, Sonnet and Opus.
- Click the **mic** to set up voice. It downloads Whisper's English base model (about 60 MB) once, to
  `%APPDATA%\ShowMeHow\models`, and transcribes on your PC.

During a lesson you can say or type: `next`, `back`, `repeat`, `pause`, `resume`, `retry`, `end lesson`,
`new lesson <goal>`, `hide steps` / `show steps`, or ask any question about what you're doing.

## Needs

- Claude Code installed and signed in (`claude` on PATH or in `%USERPROFILE%\.local\bin`). Each turn runs
  `claude -p` with a screenshot of your main monitor.
- .NET 10 SDK to build.

## Where things are kept

- Lessons: `%APPDATA%\ShowMeHow\lessons\current.json` (saved after every turn; finished ones go to `archive\`).
- Settings: `%APPDATA%\ShowMeHow\settings.json`.
- Log and the latest screenshot: `%TEMP%\ShowMeHow\`.

## Test modes

```powershell
ShowMeHow.exe demo                       # cursor, shapes, highlighter and handwriting, no Claude
ShowMeHow.exe dot 960 540                # a dot at a physical screen point
ShowMeHow.exe locate "the Add menu"      # ask Claude where something is and mark it
ShowMeHow.exe ask "make a pirate chest in Blender" --model sonnet
```

## How it fits together

| File | What it does |
| --- | --- |
| `OverlayWindow*.cs`, `OverlayInk.cs`, `OverlayHud.cs` | Click-through overlay, virtual cursor, pen and handwriting, step panel |
| `HumanMotion.cs`, `Sketch.cs`, `InkStyle.cs` | Human-like movement, hand-drawn shapes, pen colour/size/angle |
| `Tutor.cs`, `TutorBrain.cs`, `Lesson.cs` | The lesson loop, the prompt and answer format, lesson memory |
| `ClaudeRunner.cs` | Runs `claude -p` with a JSON schema |
| `InputHooks.cs`, `PillWindow.xaml*`, `VoiceInput.cs`, `TrayIcon.cs` | Double-tap Shift, the prompt box, Whisper voice, tray menu |
