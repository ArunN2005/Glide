# Plan: more accurate, quicker, sturdier, better at listening

Written on 29 December 2026, before the code was changed. Plain language first, file names for whoever checks it.

## What I looked at

| Project | Licence | How I read it |
|---|---|---|
| [kenveroworks/benson](https://github.com/kenveroworks/benson) (`164366f`) | MIT | Source, mainly the Windows part, which is also C# |
| [lexmount/glide](https://github.com/lexmount/glide) (`1c9e4fe`, no relation) | Apache 2.0 | Source |
| [TianyuCodings/NanoSkydive](https://github.com/TianyuCodings/NanoSkydive) (`2b945f0`) | MIT | Source |
| [walidboulanouar/freefall](https://github.com/walidboulanouar/freefall) | MIT, by its README | **README only.** Opening the repository was refused in my work session |
| [saadkamal/opensky](https://github.com/saadkamal/opensky) | not checked | **Release notes only**, as quoted in the list below. Refused in the same way |
| [awesome-skydive-agents](https://github.com/RealtimeAgents/awesome-skydive-agents) | – | The list and its news, to see what newer projects work on |
| OpenAI: [Meet Skydive](https://openai.com/index/meet-skydive/) | – | The public article |

No code was copied from any of them, and none of it was run. Only ideas are used, so no attribution is owed; the source of each idea is named below.

## What the others do better than Glide

- **Skydive** sends a live video of the screen and the voice as sound straight into one model, and sees the screen *while* it acts. OpenAI reports about 2 minutes per task where the older way took 11. It often starts on the first step before you finish the sentence. That model is not sold to developers, so Glide cannot copy this part.
- **Benson** judges on the PC whether speech was meant for it, and leans towards "unclear" rather than guessing (`Audio/VoiceTurnPolicy.cs`, `OpenMicAddressee`). It does not take a pause in mid-thought ("reply to Sam and say…") for the end (`EndsOnMidThoughtPause`). It checks "finished" against the screen afterwards (`Brain/DoneGate.cs`, `EndCheck.cs`).
- **lexmount/glide** asks a small model whether a sentence was meant for it (`realtime.py`, `_judge`), drops answers that are older than something already done (`reflex.py`), counts repeated steps without effect (`_in_a_rut`), and waits longer only where a page has answered late before (`_late`). Its README reports measured results: right behaviour in 94% of 84 interruption tests, 84.7% of 498 in a second set, where Skydive has 95.4%. It says itself that it had seen those tests before.
- **NanoSkydive** runs each line the moment the model has written it, and gives every request a deadline (`nano.py`, `Run.call`, `Model.stream`).
- **Freefall** (README) reads the controls again after every step to see whether it worked.
- **OpenSky** (release notes) checks that a scroll moved and that typing changed the field, and stops on "stop" in more than 60 languages.

## What I will adopt, and why

1. **Speech gets its own line.** Today speech goes into the same connection as the task, so the task has to be stopped first (`src/Voice.cs`). Google has a free live transcription service that works with the same key. Speech goes there; the task keeps its own connection and keeps running. Side talk therefore never reaches the model that acts.
2. **Local rules decide who was meant**, one small question to a checking model if unsure, and "keep working" if still unsure. (Benson, lexmount/glide.)
3. **A step without effect counts as a failed step**, whatever its kind. That is the root of "scrolled to the top ten times". (lexmount/glide, OpenSky.)
4. **Every step and every wait has a limit.** Today a Windows call to a hung program can block for ever. I think that is why arranging windows sometimes never finished, but nobody has proven it. (NanoSkydive's deadlines.)
5. **An answer that comes after a cancel is thrown away with its connection.** Reading the code I found that today it could be taken as the answer to the *next* request. (Checked later against the old version with a fake AI: it was.)
6. **A local check of claims** ("paused", "sent", a number) against what the screen says, before and besides the model's check. (Benson.)
7. **"First X, then Y"**: when X is simple, do it without AI and give the model only Y. Fewer requests, and the weaker model has less to get wrong.

## What I leave out, and why

- **Streaming the screen as video**: needs a paid or private model, and burns the free allowance.
- **Acting on half a sentence** (lexmount/glide opens an app while you speak): with a second person in the room this acts on the wrong words.
- **Keeping side talk for two minutes** in case it was meant after all (Benson, `Brain/HeardAside.cs`): the owner wants side talk forgotten.
- **Stopping as soon as speech begins** (lexmount/glide, `_speech_started`): that is the fault to be fixed.
- **Approving by voice** (Benson): a second person or a video could say "yes". Speech may refuse a step, never allow one.
- **Local AI models**: hundreds of megabytes to several gigabytes. The owner wants low storage.

## Order of work

1. Voice that does not interrupt, with a decision function and at least 60 test sentences.
2. Speech to text: comparison in `docs/VOICE.md`, then the best practical choice.
3. Wrong actions: cause, general fix and a test for each known fault, and its relatives.
4. Network: broken, slow, late, doubled and refused answers. A small fake AI server replays them without a key.
5. Speed: page settling, turns, prompt size.
6. Edge cases: screens, closing windows, many tabs, other languages.

## How it is tested

- **On Windows in GitHub Actions**: build, self-tests, and the browser test without AI if the machine's desktop allows it.
- **With the fake AI**: the real app against scripted answers, also on Windows in Actions.
- **Not testable here**: real microphones, real rooms, real AI models and the owner's PC. The pull request says so for each item.

## What became of it

- **Done and tested on Windows with a fake AI**: items 1 to 4, and the settling part of item 5.
- **Measured**: on a page with a running clock and a moving advert, opening it took 6.4 s before and 0.8 s after. Calm pages take as long as before.
- **Done, but tried only in a small way**: the shorter prompt (its length is tested, not whether the real models work as well with it), other languages, many tabs, high display scaling.
- **Not done**: several real monitors, real microphones, real AI models. Nobody has measured yet whether whole real tasks are quicker.
- **Still unproven**: why arranging windows twice never finished. One call that could wait for ever is gone and every step now has a limit, so it should end either way, but the original case could not be repeated.
