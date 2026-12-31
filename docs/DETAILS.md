# Glide in detail

Everything the front page leaves out. To start Glide, run `Glide.exe`, then press **Ctrl+Shift+Space**.


| You want to | Do this |
|---|---|
| Give a task | Type it and press Enter, or click the microphone and speak |
| Change it midway | Type or say the change while it works: "no, the second one" |
| Talk to someone else meanwhile | Just do. Glide goes on with its task and forgets what was not meant for it |
| Switch between Gemini and Groq | Click the name beside the microphone before you start. It begins a new conversation |
| Pause it | Move your mouse. It carries on when you let go |
| Draw | "open Paint and draw a cat", or "draw the word shown" in a drawing game |
| Play | Open the game, then "play this" or "reach level 6" |
| Go back | "go back to that page we were on earlier" (remembers about three hours, until Glide closes) |
| Be told when something happens | "tell me when the download finishes" |
| Change the reply box colours | "make your text boxes blue" |
| Stop it | Esc twice, from anywhere, or say "stop" on its own while the microphone is on |
| Be shown instead | Ask "show me where…" |

Simple requests such as "open Calculator", "go to wikipedia.org", "scroll down", "pause" or "click Home" run at once, without AI. This works typed or spoken, in English. "First this, then that" works too: a simple first half is done at once, and the AI gets only the rest.

It asks before it sends, posts, buys, deletes, or changes text already in your documents. It never fills in passwords or card details, and never touches terminals or password managers.

## How games work

Asking the model for every click is too slow for a game. Instead the model looks once, writes a small program, and Glide runs it on this PC in a sandbox that can only see and touch the game area. A program that worked is kept in `%LOCALAPPDATA%\Glide\skills` and starts at once next time. Delete that folder to forget them.

If you have a Groq key, Groq's larger model writes these programs even when Gemini is selected, because it writes better code. It gets the game's description and readable text, not the picture.

## What Glide will not open

Banking, payment, government (including Aadhaar and tax) and password pages, and files named after them. Glide does not read, remember or click them, and asks you to do that part. This goes by web address and window title, so it can miss an unusual one.

## What leaves this PC

Only while a task runs, Glide sends Google's Gemini your request and the labels and text of the window it is working in. When a window has few readable labels it may send a picture of that window.

**While the microphone is on**, every sentence spoken near it goes to a speech service to be written down: Google's with Gemini, Groq's with Groq. That includes talk that is not meant for Glide, because the words have to be known before anyone can tell. What was not meant for Glide is then dropped: it is not kept, not logged and not sent to the model that works your PC. If the words alone do not tell, that one sentence goes once to a checking model. Turn the microphone off when you talk about private things. More in [How Glide listens](VOICE.md).

On Groq, your request and window text go to Groq instead. The safety and "did it work" checks still go to Google, with a short extract of the screen, if a Gemini key is set.

Text that looks like a password, PIN, key or card number is replaced with `[hidden]` first, and no picture is taken of a window that shows one. That filter works on patterns, so **it can miss things**. Keep private documents closed while Glide works. On Google's free tier, Google may use what is sent to improve its products.

The key is read from Windows Credential Manager (set it with the gear) or the `GEMINI_API_KEY` environment variable. It is never written to a file here.

## Where the time goes

`app\Glide.exe --timings` shows how long finished tasks took and how that time was spent. The record is `%LOCALAPPDATA%\Glide\timings.csv`. It holds only times, the engine and the result, never your request or anything on screen, and stays on this PC. Delete the file to clear it.

## Limits

- The free allowance is small. When it runs short, Glide switches to a slower model and tasks take roughly two to three times as long.
- A step that needs your approval is done once per task. "Send Ana this and Bob that" stops after the first message and says so.
- When a free limit is reached and the wait is short, Glide waits up to 25 seconds, shows it, and goes on. If it is longer, it says how long.
- No step waits for ever. If another program does not answer, Glide gives the step up after a limit (20 seconds for most) and says so.
- A button that jumps around several times a second can be missed.
- Apps that draw their own screens (games, some design tools) expose few labels, so Glide works from pictures there and is slower.

## Working on it

`sh check.sh` builds. `sh check.sh docs`, `core`, `native` and `live` build and test; `live` and `native` use your Gemini allowance. Tests move the real mouse. Never point a test at Notepad: it reopens your own files.

Tests without a key: `core`, `docs`, `start`, `faults`, `voice`, `arcade` and `net`. The last four use a stand-in for the AI (`tests/fake.mjs`) that replays slow, broken, late and refused answers. `net` needs no mouse and takes ten seconds. All of them run on GitHub for every pull request, so they need not run on your PC. The stand-in is used only when `GLIDE_TEST_SERVER` names an address on this very PC, only in test runs and never in the app itself; no real key is sent to it.

To rebuild `app\`: `dotnet publish -c Release -o app`

Frames and arrows belong to the page they were drawn on: they follow scrolling and go away when you leave the page, click the thing, or after 30 seconds. Check: `node tests/marks.mjs` and `tests/marks-app.ps1`.

Copying a picture: open it beside or behind Paint and say "copy this picture". Glide traces it with its true colours, then checks the canvas and repairs misses. "Simple version" uses fewer colours and is quicker. Check: `node tests/copy.mjs cartoon|logo|photo [redraw]`.
