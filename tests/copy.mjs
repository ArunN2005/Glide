// Copies a picture from a clean browser into a fresh Paint. Usage: node tests/copy.mjs cartoon|logo|photo [copy|redraw|"words for the whole app"]
// Never touches a Paint that was already open.
import {spawn,spawnSync,execSync} from 'node:child_process';import fs from 'node:fs';import http from 'node:http';import os from 'node:os';import path from 'node:path';
const [,,pic='cartoon',how='copy']=process.argv,exe=path.resolve('bin/Release/net8.0-windows/Glide.exe'),wait=ms=>new Promise(r=>setTimeout(r,ms)),paints=()=>spawnSync('powershell',['-NoProfile','-Command','(Get-Process mspaint -EA 0).Id']).stdout.toString().split(/\s+/).filter(Boolean);
if(paints().length){console.log('SKIP: Paint is already open');process.exit(2)}
const photo=process.env.PHOTO||'C:/Windows/Web/Wallpaper/ThemeA/img20.jpg';let ready=0;
const srv=http.createServer((q,a)=>{if(q.url==='/log'){ready=1;return a.end()}if(q.url==='/photo.jpg')return a.end(fs.readFileSync(photo));a.setHeader('content-type','text/html');a.end(fs.readFileSync('tests/copy.html'))}).listen(8792,'127.0.0.1');
const prof=fs.mkdtempSync(path.join(os.tmpdir(),'glide-test-')),br=spawn('C:/Program Files/Google/Chrome/Application/chrome.exe',[`--user-data-dir=${prof}`,'--no-first-run','--disable-sync','--disable-search-engine-choice-screen','--no-default-browser-check','--window-size=760,700','--window-position=0,0','--new-window','http://127.0.0.1:8792/?'+pic],{stdio:'ignore'});
for(let k=0;k<160&&!ready;k++)await wait(50);const app=how!=='copy'&&how!=='redraw';spawn('cmd',['/c','start','mspaint'],{stdio:'ignore'});for(let k=0;k<40&&!paints().length;k++)await wait(100);await wait(1500);
const t0=Date.now(),args=['--scope','Glide test picture|Paint$','--window',app?'Glide test picture':'Paint$',...(app?['--run',how]:['--do',how])];
await new Promise(r=>{const p=spawn(exe,args);const t=setTimeout(()=>p.kill(),95000);p.stdout.on('data',d=>process.stdout.write(d));p.stderr.on('data',d=>process.stdout.write(d));p.on('close',()=>{clearTimeout(t);r()})});
console.log(((Date.now()-t0)/1000).toFixed(1)+' s in all');spawnSync('powershell',['-NoProfile','-ExecutionPolicy','Bypass','-File','tests/shot.ps1','Paint$',`shots/copy-${pic}.png`,'900'],{stdio:'inherit'});
spawnSync('taskkill',['/pid',String(br.pid),'/T','/F']);for(const id of paints())spawnSync('taskkill',['/pid',id,'/F']);await wait(300);try{fs.rmSync(prof,{recursive:true,force:true})}catch{}srv.close();process.exit(0);
