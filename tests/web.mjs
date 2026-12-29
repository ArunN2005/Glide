// Opens a real page in a clean, signed-out test browser and gives Glide a request. Usage: node tests/web.mjs <url> <title regex> "request" [seconds] [picture name]
import {spawn,spawnSync} from 'node:child_process';import fs from 'node:fs';import os from 'node:os';import path from 'node:path';
const [,,url,title,goal,secs='60',shot='']=process.argv,exe=path.resolve('bin/Release/net8.0-windows/Glide.exe'),prof=fs.mkdtempSync(path.join(os.tmpdir(),'glide-test-'));
const br=spawn('C:/Program Files/Google/Chrome/Application/chrome.exe',[`--user-data-dir=${prof}`,'--no-first-run','--disable-sync','--no-default-browser-check','--disable-search-engine-choice-screen','--disable-features=CalculateNativeWinOcclusion','--start-maximized','--new-window',url],{stdio:'ignore'});
await new Promise(r=>setTimeout(r,4500));
const p=spawn(exe,[...(process.env.ENGINE?['--engine',process.env.ENGINE]:[]),'--scope',title,'--window',title,...(process.env.DO?['--do']:['--run']),goal]);let o='';p.stdout.on('data',d=>{o+=d});
const t=setTimeout(()=>{o+='\n(TIME LIMIT)';p.kill()},secs*1000);await new Promise(r=>p.on('close',r));clearTimeout(t);console.log(o);
if(shot)spawnSync('powershell',['-NoProfile','-ExecutionPolicy','Bypass','-File','tests/shot.ps1',title,path.resolve('shots',shot+'.png'),'1000']);
spawnSync('taskkill',['/pid',String(br.pid),'/T','/F']);await new Promise(r=>setTimeout(r,500));try{fs.rmSync(prof,{recursive:true,force:true})}catch{}
