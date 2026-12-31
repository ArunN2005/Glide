<p align="center"><img src="docs/banner.png" alt="Glide. Say what you want done. Your PC does it, while you watch." width="100%"></p>

<p align="center">
  <img src="https://img.shields.io/badge/version-1.0.0-f2692b?style=flat-square&labelColor=1b1d20" alt="Version 1.0.0">
  <a href="https://github.com/ArunN2005/Glide/actions/workflows/build.yml"><img src="https://img.shields.io/github/actions/workflow/status/ArunN2005/Glide/build.yml?style=flat-square&labelColor=1b1d20" alt="Build status"></a>
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-f2692b?style=flat-square&labelColor=1b1d20" alt="Windows 10 and 11">
  <img src="https://img.shields.io/badge/.NET%208-C%23-f2692b?style=flat-square&labelColor=1b1d20" alt=".NET 8, C#">
</p>

Glide is a small Windows app that uses your PC for you. Press **Ctrl+Shift+Space**, type or say what you want, and it moves the mouse, clicks and types in the apps and browser you already have open.

<p align="center">
  <a href="#get-started"><b>Get started</b></a> · <a href="#how-it-works">How it works</a> · <a href="docs/DETAILS.md">All the details</a>
</p>

## It copies pictures by hand

Open a picture, open Paint, and say *"draw exactly this picture"*. Glide mixes the picture's real colours, paints big areas first and details last, then looks at the canvas and repairs what it missed. Every stroke is a real mouse stroke.

| The original | Glide's copy, in Paint |
|:---:|:---:|
| <img src="docs/fox-original.svg" width="400" alt="Original cartoon fox"> | <img src="docs/fox-copy.png" width="400" alt="The fox as painted by Glide"><br>99% alike, 23 seconds |
| <img src="docs/logo-original.svg" width="400" alt="Original logo"> | <img src="docs/logo-copy.png" width="400" alt="The logo as painted by Glide"><br>99% alike, 12 seconds |

No picture? Describe one: *"open Paint and draw a house with a garden and a dog"*.

<p align="center"><img src="docs/drawings.png" width="820" alt="A house with a garden and a dog, and a boat at sunset, both drawn by Glide in Paint"></p>

## It plays

Asking an AI about every click is far too slow for a game. Glide has the AI write one small program instead, then runs it on your PC in a sandbox that only sees the game.

| Reaction time | Typing |
|:---:|:---:|
| <img src="docs/reaction.png" width="400" alt="Human Benchmark reaction time: 14 ms"> | <img src="docs/typing.png" width="400" alt="Human Benchmark typing test: 1090 words per minute"> |

Both on the real [Human Benchmark](https://humanbenchmark.com) site, from a single request.

## It shows you how

Ask *"where do I search here?"* and Glide points instead of clicking. Marks follow the page as you scroll and disappear when you leave it.

<p align="center"><img src="docs/point.png" width="700" alt="An orange arrow pointing at a search button with the label: Click here to open the search panel"></p>

## Things to say

| Say | What happens |
|---|---|
| "play episode 3 of Dark and pause it" | Finds it, plays it, pauses it |
| "draw exactly this picture in Paint" | Copies the picture you have open |
| "play this" | Works out the game on screen and plays it |
| "teach me how to do this" | Points at each step and waits for you |
| "go back to that page from earlier" | Remembers about three hours, in memory only |
| "open 4 tabs", "open 2 tabs side by side" | Does it at once, without asking the AI |
| "put YouTube and the calculator side by side" | Arranges two to four pages or apps |
| "tell me when the order is ready" | Watches that window in the background while you carry on |
| "tell me when the download finishes", "remind me in 10 minutes to stretch" | Waits without using the AI |

Change your mind halfway? Just say so while it works. Someone else in the room? Glide keeps working while people talk, and only acts on what is meant for it. [How it listens](docs/VOICE.md)

## Get started

You need 64-bit Windows 10 (2004 or newer) or 11, [Git](https://git-scm.com/downloads/win), and the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) or newer.

**1. Get the code and build it**

```powershell
git clone https://github.com/ArunN2005/Glide
cd Glide
dotnet publish -c Release -o app
```

**2. Get your own free key**

Create one at [Google AI Studio](https://aistudio.google.com/apikey) and copy it. Glide comes without a key, so it can't do much until you add yours.

**3. Start Glide and add the key**

```powershell
.\app\Glide.exe
```

Paste the key into the box that opens and click **Save**. If the box isn't there, click the gear. Glide checks the key and keeps it in Windows Credential Manager, not in a file.

**4. Ask for something**

Press **Ctrl+Shift+Space** and try *"open Paint and draw a cat"*.

<details>
<summary>Optional: add a Groq key too</summary>

Create one at [console.groq.com](https://console.groq.com/keys). In Glide, click **Gemini** beside the microphone to switch to **Groq**, then paste and save it the same way. With both keys, Groq also writes the game programs while you use Gemini.

</details>

> [!WARNING]
> Your key is yours alone. Don't put it in the code, a commit or a zip you share.

## You stay in charge

- **Esc twice** stops it from anywhere, and so does saying "stop". Moving your mouse pauses it.
- **It asks first** before it sends, posts, buys or deletes. Only a click allows it, never a voice.
- **It keeps out** of banking, payment, government and password pages, terminals and password managers.
- **Keys** are kept in Windows Credential Manager.

> [!IMPORTANT]
> While a task runs, Glide sends your request, the text of the window it is working in, and sometimes a picture of it, to Google Gemini or Groq. Passwords and card numbers are filtered out by pattern, and private pages are recognised by address and title. Both can miss something, so close private windows first. [What leaves your PC](docs/DETAILS.md#what-leaves-this-pc)

## How it works

```mermaid
flowchart LR
  You["You type or talk"] --> Quick{"Simple?"}
  Quick -- yes --> Hands
  Quick -- no --> Brain["AI plans the whole route"]
  Eyes["Reads the window's<br>real buttons and text"] --> Brain
  Brain --> Guard{"Risky?"}
  Guard -- "asks you" --> Hands["Real mouse and keyboard"]
  Guard -- no --> Hands
  Hands --> Eyes
```

- **It reads, it doesn't guess.** Glide uses the same labels screen readers use, and takes a picture only when a window has too few.
- **It plans several steps at once**, so there are fewer waits for the AI.
- **Easy requests skip the AI.** "Scroll down", "open YouTube and Gmail", "close the coffee tab" or "what is 18% of 2450" run straight away and use none of your free allowance.
- **It checks its own work** against the screen before saying it is done.

<details>
<summary><b>Find your way around the code</b></summary>

| File | What it does |
|---|---|
| `src/Agent.cs` | The loop: see, think, act, look again |
| `src/Eyes.cs`, `Ocr.cs`, `Frame.cs` | Reads windows, text in pictures, and pixels |
| `src/Hands.cs`, `Native.cs` | Mouse, keyboard and windows |
| `src/Brain.cs`, `Groq.cs`, `Net.cs` | Talks to Gemini and Groq, with a limit on every wait |
| `src/Voice.cs`, `Ears.cs`, `Meant.cs` | Listens, writes it down, decides who was meant |
| `src/Proof.cs` | Checks claims and names against the screen, without AI |
| `src/Guard.cs`, `Private.cs`, `Sensitive.cs` | Approval, filtering and off-limits pages |
| `src/Tracer.cs`, `Copy.cs`, `Art.cs` | Copying and drawing |
| `src/Player.cs`, `Skills.cs` | Games and bigger skills |
| `src/Bar.xaml`, `Ink.cs`, `Tether.cs`, `Overlay.cs` | The bar, arrows, labels and pointer |

</details>

## Tests

`sh check.sh` builds, and `sh check.sh core` builds and tests. The tests drive a real browser with your real mouse, so let go of it while they run. They need Node 22 and Chrome. GitHub runs the ones that need no key for every pull request, so you need not run them yourself.

## Not there yet

- Number and verbal memory games beat it so far. It now has ready-made moves for them, tried on small copies of the games only.
- Photos come out as a painted, simplified version and take about a minute or more.
- Free AI allowances are small. When one runs out, Glide gets slower or has to wait.
- Instant commands understand English only.

Inspired by OpenAI's Skydive. Glide is an independent project and isn't connected to OpenAI, Google, Groq or Human Benchmark.
