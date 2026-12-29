// Same check, but bringing each window to the front first, one after another.
import {spawn,spawnSync} from 'node:child_process';import fs from 'node:fs';import os from 'node:os';import path from 'node:path';import {start} from './server.mjs';
const exe=path.resolve('bin/Release/net8.0-windows/Glide.exe'),srv=await start(8793);
for(const [i,wait] of [2200,2200,1200,2200,3000,2200].entries()){const prof=fs.mkdtempSync(path.join(os.tmpdir(),'glide-test-'));
 const br=spawn('C:/Program Files/Google/Chrome/Application/chrome.exe',[`--user-data-dir=${prof}`,'--no-first-run','--disable-sync','--no-default-browser-check','--window-size=1100,900','--window-position=60,20','--new-window',`http://127.0.0.1:8793/films.html#t${i}`],{stdio:'ignore'});
 await new Promise(r=>setTimeout(r,wait));
 await new Promise(r=>{const p=spawn(exe,['--scope','Glide test','--peek','films#t'+i,'--activate']);p.stdout.on('data',d=>process.stdout.write(`wait ${wait}: `+d));p.on('close',r)});
 spawnSync('taskkill',['/pid',String(br.pid),'/T','/F']);await new Promise(r=>setTimeout(r,300));try{fs.rmSync(prof,{recursive:true,force:true})}catch{}}
srv.close();
