# How Glide listens

## What happens when you speak

1. **On your PC**, Glide splits the sound into sentences. Silence is never sent. A steady fan or a click is not taken for speech.
2. **The sentence is written down** by the speech service of the engine you chose. This runs beside the task, so a running task is not disturbed.
3. **On your PC**, rules decide who was meant (`src/Meant.cs`). If the words alone don't tell, one small question goes to a checking model, once. If it is still unclear, a running task goes on, and an idle Glide does nothing and shows "Was that for me?".
4. Then:
   - **"Stop"** on its own stops at once. So do "cancel", "never mind", "ruko", "bas" and the like. "I'll stop by later" does not.
   - **A change** ("no, the second one") goes to the running task.
   - **A new request** starts a task.
   - **Everything else is forgotten.** It is not kept, not logged and not sent to the model that works your PC.

A voice can refuse a step that waits for your approval. It can **never allow** one: with a second person or a video in the room, only a click can.

If you pause in mid-sentence ("open the article about …"), Glide waits a moment and joins the two parts.

## Which service, and why

Checked on 29 December 2026. "Error" is the share of wrong words, lower is better. **Numbers from different rows cannot be compared**: each was measured on other recordings.

| Option | Streams while you speak | Error rates I could find | Free use | Who keeps the sound | Needs |
|---|---|---|---|---|---|
| **Gemini Transcribe Live 1** ← used with Gemini | Yes | 4.0% on a public streaming comparison, for the version before this one ([Artificial Analysis, as quoted by a search summary; I did not open the table](https://artificialanalysis.ai/speech-to-text)) | 50,000 tokens a minute, no request limit set ([limits](https://ai.google.dev/gemini-api/docs/rate-limits)). At 25 tokens a second of sound that is far more than one person can say | On the free tier Google may use it to improve its products ([pricing](https://ai.google.dev/gemini-api/docs/pricing)) | The Gemini key you have |
| **Gemini Transcribe 1** ← used if the live line fails | No, whole sentences | none found | 30 a minute, 300 a day ([limits](https://ai.google.dev/gemini-api/docs/rate-limits)) | As above. Glide asks for it not to be stored | The Gemini key you have |
| **Whisper large v3 on Groq** ← used with Groq | No, whole sentences | 10.3% by Groq's own figure ([docs](https://console.groq.com/docs/speech-to-text)). 12.8% on 26 real recordings, best of five there, with extra tools around it ([Scribie](https://scribie.com/blog/speech-to-text-accuracy-benchmark-assemblyai-deepgram-whisperx)) | Groq's page shows 10 a minute and **100 a day** ([limits](https://console.groq.com/docs/rate-limits?tab=free)); other sites say 20 and 2,000. Your own limit is on your Groq page | Not kept by default; up to 30 days if they investigate a fault or abuse ([data](https://console.groq.com/docs/your-data)) | The Groq key you have |
| Whisper large v3 turbo on Groq ← used when the one above is refused | No | 12% by Groq's own figure | As above, counted separately | As above | The Groq key you have |
| Deepgram Nova-3 | Yes | 15.6% on the Scribie recordings | One-time credit | not checked | A new account |
| AssemblyAI | Yes | 15.1% on the Scribie recordings | One-time credit | not checked | A new account |
| ElevenLabs Scribe | Yes | none I could check myself | A few hours a month, by one site | not checked | A new account |
| Sarvam Saaras (Indian languages) | not checked | 17.2% on the Scribie recordings, mostly American English | not found | not checked | A new account |

### Indian English

I found **no test that compares all of these on Indian English**, so nobody can honestly name a winner. Two studies help a little:

- Doctors' interviews in India ([arXiv 2512.10967](https://arxiv.org/html/2512.10967v1)): for Indian English, Gemini 2.5 Pro got 14% of the words wrong, Sarvam 34%, Whisper large v3 47%, and **Google's older speech service 75%, the worst of all**. Long, noisy recordings, and none of the Google models tested is the one used here.
- [Svarah](https://arxiv.org/abs/2305.15760), 9.6 hours of English from 117 people across India: it finds "clear scope for improvement" in every system it tested in 2023.

That is a hint in favour of the Gemini family, and no more than a hint. Glide also helps it along: on a PC set to India it announces Indian English and Hindi, so a switch in mid-sentence is allowed, and it passes on a fixed list of names such as "Glide", "Hotstar" and "WhatsApp". That list never contains anything from your PC.

### The choice

- **With Gemini: the live line.** Free with the key you have, writes while you speak, takes noise and short replies by its own description, and keeps speech apart from the task.
- **With Groq: Whisper large v3**, the more accurate of the two, then turbo. The sound goes only to Groq. If you have set a Gemini key as well, the words of a sentence that is unclear go to Google's checking model. Every sentence near the microphone costs one of the day's requests, also the ones not meant for Glide. If you leave the microphone on in company, Gemini is the better engine.
- **No new provider.** None showed a clear gain for Indian English, and each needs another account.

**Telling speakers apart** (diarization) is not used. The live service cannot do it, and the best systems on the Scribie recordings still put about a quarter of the speech down to the wrong person. Glide goes by *what* is said instead.

## Not tested

Everything above ran against a stand-in for the services, with made-up sentences. **No real microphone, no real room and no real speech service was used.** How well it hears you, and how quickly, is for you to try.

Known weak spots:

- Someone who gives a clear computer command to another person ("open YouTube") will be obeyed. The approval card still protects the serious steps.
- A video playing loudly can say things that sound like commands.
- Glide's rules know English and some Hindi. Other languages go to the checking model more often.
