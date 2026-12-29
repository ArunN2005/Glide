// Does the app itself come up? Starts it without a key, looks for its bar, and closes it again. Usage: node tests/start.mjs
import {spawn,execFileSync} from 'node:child_process';import path from 'node:path';
const p=spawn(process.env.GLIDE_EXE||path.resolve('bin/Release/net8.0-windows/Glide.exe'),[],{stdio:'pipe',env:{...process.env,GEMINI_API_KEY:'',GROQ_API_KEY:''}});let o='',gone=false;p.stderr.on('data',d=>o+=d);p.on('close',c=>gone=c);
await new Promise(r=>setTimeout(r,7000));
const title=gone!==false?'':execFileSync('powershell',['-NoProfile','-Command',`(Get-Process -Id ${p.pid}).MainWindowTitle + '|' + (Get-Process -Id ${p.pid}).Responding`],{encoding:'utf8'}).trim();
const ok=gone===false&&/\|True$/.test(title);console.log(ok?'PASS':'FAIL','the app starts and answers',title,gone===false?'':'exit code '+gone,o.slice(0,2000));p.kill();process.exit(ok?0:1);
