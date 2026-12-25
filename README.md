<p align="center"><img src="docs/img/vilar.png" width="220" alt="Ribbit, a frog in a floating glass orb"></p>

<h1 align="center">Ribbit: an open-source Skydive alternative for Claude</h1>

<p align="center">A little frog in a glass orb that floats on your desktop, listens, looks at your screen and uses your computer for you.<br>
For <b>macOS</b> and <b>Windows</b>. Powered by the Claude API with your own key.</p>

<p align="center"><a href="https://github.com/LoveChef/ribbit/releases/latest"><b>Download</b></a> · <a href="#install">Install</a> · <a href="#safety">Safety</a> · <a href="#faq">FAQ</a></p>

https://github.com/user-attachments/assets/c4b17a04-5e2c-40eb-9e21-64d98608716a

<p align="center"><img src="docs/img/empty.png" width="300" alt="Ribbit's chat panel"> <img src="docs/img/chat.png" width="300" alt="Ribbit finishing a task"></p>

## What it does

If you like the idea of **Skydive** (computer use in the ChatGPT Mac app) but want it **with Claude**, this is that idea as a small, readable, open-source app.

- **A floating orb, always there.** Drag it anywhere. Its eyes follow your pointer, and it shows whether it is listening, thinking, working or asleep.
- **Talk or type.** Say what you want; a short pause sends it.
- **Real computer use.** It takes screenshots, clicks, types and scrolls with Claude's computer toolset.
- **You stay in control.** It asks before touching mouse or keyboard, and stops when you do.
- **Your key, your bill.** No Ribbit account, no Ribbit server, no telemetry.
- **Claude Opus 5.6 or Sonnet 5.6**, with three effort levels.
- English and Swedish interface.

| Listening | Thinking | Done | Asleep |
|:-:|:-:|:-:|:-:|
| <img src="docs/img/lyssnar.png" width="150" alt="Listening"> | <img src="docs/img/tanker.png" width="150" alt="Thinking"> | <img src="docs/img/klar.png" width="150" alt="Done"> | <img src="docs/img/sover.png" width="150" alt="Asleep"> |

## Ribbit vs Skydive

| | Ribbit | OpenAI Skydive |
|---|---|---|
| AI | Claude | OpenAI, inside ChatGPT |
| Systems | macOS, Windows | macOS, Windows |
| Pay | Anthropic API usage | Certain ChatGPT plans |
| Source | Open, MIT | Closed |

[Full comparison](https://lovechef.github.io/ribbit/skydive-alternative/) · [På svenska](https://lovechef.github.io/ribbit/sv/)

## Install

You need an [Anthropic API key](https://platform.claude.com). API use is billed separately from a claude.ai subscription.

### Windows 10 / 11

1. Download `Ribbit-windows-x64.zip` from [Releases](https://github.com/LoveChef/ribbit/releases/latest) and unzip it.
2. Run `Ribbit.exe`. The build is not code-signed, so SmartScreen may warn you: **More info → Run anyway**.
3. Paste your API key.

Uses the Microsoft Edge WebView2 Runtime, which Windows 11 and updated Windows 10 already have.

### macOS 14 or later

Building it yourself takes about a minute and needs only the Command Line Tools (`xcode-select --install`):

```bash
git clone https://github.com/LoveChef/ribbit.git && ribbit/macos/build.sh && open ribbit/macos/Ribbit.app
```

Or download `Ribbit-macos.zip` from Releases. It is not notarized by Apple, so the first launch says Apple could not verify that "Ribbit" is free of malware:

1. Click **Done** (not Move to Trash).
2. Open **System Settings → Privacy & Security** and scroll down.
3. Click **Open Anyway** next to Ribbit, then confirm.

Then paste your API key and enable **Screen Recording** and **Accessibility** from the setup panel. A rebuilt app may need those two switched off and on again.

## Shortcuts

| | macOS | Windows |
|---|---|---|
| Open | ⌥ Space, or click the frog | Ctrl+Alt+Space, or click the frog |
| Talk | ⌥⇧ Space | Ctrl+Alt+Shift+Space (uses Windows voice typing) |
| Stop | Esc Esc, ⌃⌥ . | Esc Esc, Ctrl+Alt+. |

Grabbing the mouse while Ribbit is working also stops it.

## Safety

Ribbit can control your computer, so treat it like someone sitting at your keyboard.

- Looking at the screen needs no confirmation; the first click or keystroke of every task does.
- It is instructed to ask before sending, posting, deleting, buying or changing settings, and never to type passwords. **These are instructions to a model, not a guarantee.** Watch what it does.
- Text on a web page or in a document can try to trick an AI (prompt injection). Don't point Ribbit at content you don't trust while it has access to things you care about.
- Screenshots of your main display and your messages are sent to Anthropic's API, under [Anthropic's privacy terms](https://www.anthropic.com/legal/privacy). Close what you don't want seen.
- The API key is stored in the macOS Keychain, or encrypted with Windows DPAPI.

## FAQ

**Is there a Skydive for Claude?** Skydive is OpenAI's feature. Ribbit is an independent, open-source alternative that works with Claude.

**Is there a Skydive alternative for Windows?** Yes, Ribbit runs on Windows 10 and 11 as well as macOS.

**Do I need ChatGPT Pro?** No. You need an Anthropic API key and pay for what you use.

**Is this an official Claude app?** No. Ribbit is not made by, affiliated with or endorsed by Anthropic or OpenAI. Claude is a trademark of Anthropic; Skydive and ChatGPT belong to OpenAI.

## Limits

This is an early release (0.1). It controls the primary display only, cannot work while the computer is locked, and on Windows cannot control programs running as administrator. It waits for you to finish your request before it starts. Voice on Windows depends on the voice typing languages Windows supports.

## Development

```
shared/orb.html   the frog, one canvas used by both apps
macos/            Swift / AppKit / SwiftUI
windows/          C# / WPF
tests/            agent loop tests against a local mock API
```

`tests/mac.sh` runs the Mac agent loop test. CI builds both apps and runs a Windows self-test with real input.

MIT licensed.
