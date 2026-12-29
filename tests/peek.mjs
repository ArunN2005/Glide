// Is a freshly opened page readable, whenever we first look at it? Several windows at once, no focus or input needed.
import {spawn,spawnSync} from 'node:child_process';import fs from 'node:fs';import os from 'node:os';import path from 'node:path';import {start} from './server.mjs';
const exe=path.resolve('bin/Release/net8.0-windows/Glide.exe'),srv=await start(8793);
await Promise.all([0,300,900,1500,2200,3500].map(async(wait,i)=>{const prof=fs.mkdtempSync(path.join(os.tmpdir(),'glide-test-'));
 const br=spawn('C:/Program Files/Google/Chrome/Application/chrome.exe',[`--user-data-dir=${prof}`,'--no-first-run','--disable-sync','--no-default-browser-check','--window-size=700,600',`--window-position=${40+i*60},${20+i*40}`,'--new-window',`http://127.0.0.1:8793/films.html#t${i}`],{stdio:'ignore'});
 await new Promise(r=>setTimeout(r,wait));
 await new Promise(r=>{const p=spawn(exe,['--scope','Glide test','--peek','films#t'+i]);p.stdout.on('data',d=>process.stdout.write(`wait ${wait}: `+d));p.on('close',r)});
 spawnSync('taskkill',['/pid',String(br.pid),'/T','/F']);await new Promise(r=>setTimeout(r,500));try{fs.rmSync(prof,{recursive:true,force:true})}catch{}}));
srv.close();
