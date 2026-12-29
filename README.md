# Apparatus

**English** · [Português](README.pt-BR.md)

A Windows 11 utility that brings together, in a single program living in the tray:

- **Launcher** (Raycast style): `Alt+Space` (configurable) opens a box that searches apps, files, Windows settings, clipboard history, snippets, actions and extensions, and does math and unit conversions.
- **Snippets** (TextExpander style): `;email` turns into your e-mail address in any program, with variables (`{date}`, `{clipboard}`, `{cursor}`) and fill-in fields.
- **Actions and macros** (AutoHotkey style): global or per-program hotkeys (the numeric keypad included) that open things, send keys, manage windows, control volume and brightness, and change a monitor's resolution and scale. To open a program, type its name and pick it from the installed applications, or give a path; you can also choose the monitor and position its window opens in. Macros can be **recorded** from the keyboard.
- **Its own Start menu** (StartAllBack style): pinned items in sections, all apps, search, shortcuts and power, opened with the Windows key or the Start button. The taskbar stays the Windows one.
- **Screen capture** (Lightshot style): `Print Screen` freezes the screen, you drag the area (or click a highlighted window to take it whole) and annotate it (pen, line, arrow, rectangle, highlighter, text; drag a drawing by its frame to move it) with one toolbar (which can be dragged out of the way), blur passwords and other private data (with a "protect password" mode that leaves nothing to recover), pick any colour on the screen and get its HEX, RGB, HSL, HSV and CMYK codes, then copy, save or print, or copy the text in the picture (text recognition done on your PC by the engine that comes with Windows, in the language you choose). Optional; turning it on switches off the Windows option that opens the Snipping Tool on `Print Screen`, and turning it off or uninstalling puts it back. See [docs/CAPTURA.md](docs/CAPTURA.md).
- **Notch**: rest the pointer at the middle of an edge of the screen (top by default; bottom or a side, where the taskbar is not) for half a second and a dark panel slides out with cards you choose, in pages; it can also stay on screen while the desktop shows where it goes, or bring up only a small handle first, so it does not open by accident. Cards: timer, now-playing media with controls, clipboard history, clock, date, counter, disk space, a quick note, a task list, the PC's load (CPU, memory, graphics card and network), the weather, a timer to shut the PC down, and shortcuts to the search, the screen capture, the settings, one of your own actions or any installed application. The pencil turns the panel into its own editor: drag, resize, remove and add cards. It never takes the focus from the program you are using and stays away while a game, a full-screen video or a presentation is on the screen. Optional, off by default. See [docs/NOTCH.md](docs/NOTCH.md).
- **Windows 11 taskbar tweaks** through your own user's registry, each one with an exact undo.

Nothing is injected into Explorer or other programs: Apparatus only uses public Windows APIs, so a Windows update does not break it silently. If the Start menu replacement stops working after an update, the **Windows menu comes back by itself** (see below).

> The documentation in `docs/` is written in Portuguese. The program's interface is also in Portuguese (Brazil).

## Install

```powershell
dotnet tool install -g vpk --version 1.2.161
.\build\release.ps1
```

The version comes from `<Version>` in [`Directory.Build.props`](Directory.Build.props), the only place where it is written.

**Install by double-clicking `Setup.exe` in File Explorer.** Do not run it from a terminal or from tools inside the Claude app: whatever runs there ends up in a private copy that Windows cannot see (see `docs/PENDENCIAS.md`). The installer is produced at `artifacts\releases\ApparatusApp-win-Setup.exe` (about 80 MB). It installs to `%LOCALAPPDATA%\ApparatusApp` and does not need administrator rights. Your settings and data live in `%APPDATA%\Apparatus` and `%LOCALAPPDATA%\Apparatus`, **outside** the install folder: uninstalling or updating does not delete them.

The first time Apparatus is used on a computer, a **Primeira configuração** (first setup) window opens: desktop shortcut (the installer only creates the Start menu one), automatic updates, and the clipboard, screen capture, notch and Apparatus Start menu modules. Everything starts off; ticking a module turns it on and opens its page. Updating or reinstalling over it does not show the window again (`Apparatus.exe --setup` reopens it, with the app closed).

Without code signing, SmartScreen warns on the first run ("More info → Run anyway"). To sign, pass `-SignParams` to the script.

Apparatus updates itself from the releases published on this project's GitHub: in Settings → Atualizações e dados, click **Verificar agora** or turn on **Atualizações automáticas** (off by default; daily, weekly or monthly). It asks `api.github.com` which release is the newest and compares it with the installed version on your PC, so GitHub only sees the ordinary request (your IP address), not your version. Apparatus tells you when a new version is available, you decide when to install it, and a bar shows the download progress. To install a build of your own, run its `Setup.exe`. **If you publish a fork**, change the address in `src/Apparatus.Core/Settings/UpdateSources.cs`; otherwise the fork's users are offered the official program as an "update".

To run from source: `dotnet run --project src/Apparatus.App`.

## Using the Apparatus Start menu

1. Right-click the tray icon and check **"Windows key opens the Apparatus menu"** (or go to Settings → Apparatus Start menu).
2. Tap the Windows key, or click the Start button. `Win+E`, `Win+D` and the other combinations keep working as always. `Ctrl+Esc` opens the original menu whenever you want.
3. To pin something: search for it and press `Ctrl+P` (also in the launcher), or use the right button.

### The Windows menu comes back by itself if something goes wrong

Apparatus watches itself and hands the menu back to Windows, with nothing for you to do, when:

- **the program hangs or closes**: without it, the keyboard hook is gone and the Windows key goes back to Windows immediately; if only the interface hangs, hotkeys stop being intercepted within 2 seconds;
- **the Apparatus menu does not appear** within 1.5 s after the tap: Apparatus opens the Windows one (`Ctrl+Esc`);
- **Windows was updated and its own menu opens together with the Apparatus one** (seen for real: Apparatus recognizes the Windows 11 26300 menu, which is a "Search" window of `SearchHost`) (the technique that hides the Windows key stopped working): on the first occurrence after an update, or the second in a row on an already verified Windows, the replacement is **turned off** and the reason appears in Settings, with a "Try again" button;
- **an exclusive full-screen game or a presentation** is in the foreground: Windows decides.

### Windows running as administrator

Windows prevents an ordinary program from seeing the keys typed in elevated windows. While one of them is in the foreground, snippet expansion, macro recording and the Apparatus Windows key do not reach it (the Windows key falls back to the Windows menu, as above). See `docs/FASE7.md` for the options.

## Security and privacy

- Clipboard history is optional, text only, and **encrypted** (AES-GCM, key protected by Windows DPAPI); it is never written in clear text.
- Extensions are programs that run with your permissions and never run unless you enable them. The settings can add the ones that ship with the app (test CPF and CNPJ numbers, Brazilian postal code lookup through viacep.com.br and which program is using a port, among them), create a new one, delete them, and share or import them as `.zip` files; whatever is imported arrives switched off. Typing a keyword followed by `help` shows that extension's help right in the launcher. An extension can also run with the window open, showing progress and the outcome, and ask for details (passwords included) in a form.
- Imported actions can run programs: import only what you trust.
- Macro recording ignores Windows password fields, but does **not** detect the ones in browsers.
- The **AI assistant** is optional and ships turned off. When on, what you type after `Tab` in the launcher is sent to the provider you chose (or to local Ollama, which never leaves the PC); the names of your actions are only sent if you allow it. The API key is encrypted with DPAPI in `assistant.keys`, outside the settings, the backup and the sync folder. The assistant only *suggests*: nothing runs until you click the card. See `docs/ASSISTENTE-IA.md`.
- **Temperatures on the notch** are optional (off by default) and are the only part that asks for administrator rights: switching them on installs a small Windows service that only reads the sensors and answers. Nothing leaves the PC. The processor temperature also needs the [PawnIO](https://pawnio.eu) driver, which you install yourself. See `docs/NOTCH.md` (in Portuguese).
- The **notch's weather card** sends nothing until you pick a city: the name you search for goes to [Open-Meteo](https://open-meteo.com) (free for non-commercial use, data under CC BY 4.0), and after that only the city's approximate coordinates, while the card is on screen. See `docs/NOTCH.md` (in Portuguese).
- The `.apparatus` backup and the sync folder do not include clipboard history. Sync merges snippets and actions between computers (each one can be for every computer, chosen ones or this one only; settings stay per computer and are copied when you ask), through a folder your cloud program already carries or straight through your Google Drive (only the app's own hidden folder there; you supply the Google credential): something changed on both sides becomes a question, and actions received from another computer that open, run or type something stay off until you approve them. The sync folder can be **encrypted with a password of yours** (optional, off by default); a backup you export by hand is not encrypted. See `docs/SINCRONIZACAO.md` (in Portuguese).

## More

`docs/PLANO.md` describes the plan and the decisions; `docs/FASE0-RESULTADOS.md` through `docs/FASE7.md` cover what each phase delivered, how it was verified and what was left out. `docs/EXTENSOES.md` explains how to write an extension and `docs/CAPTURA.md` documents the screen capture module and `docs/NOTCH.md` the notch. `docs/PENDENCIAS.md` lists what is still missing (including use in administrator windows) and `docs/ASSINATURA.md` explains code signing. All of these are in Portuguese.

## Tests

```powershell
dotnet test tests/Apparatus.Core.Tests          # unit tests
dotnet run --project tests/Apparatus.E2E.Start  # safe integration (test registry, Start button, hook)
```

There are also checks that really press keys and click (snippets, Windows key, Start button, emergency plan, macro recording); each one states in its own code header what it does and that you must not touch the keyboard and mouse while it runs.

## Contributing and license

See [`CONTRIBUTING.md`](CONTRIBUTING.md) ([Português](CONTRIBUTING.pt-BR.md)). The project is released under the [BSD Zero Clause License](LICENSE) (0BSD): you may use, copy, modify and distribute it for any purpose, without having to give credit ([Português](LICENSE.pt-BR.md)).
