// Plays games of the public Skydive Game Bench (github.com/waple0820/skydive-game-bench) in practice mode, seed 1, at real speed.
// The page keeps the score; Glide only gets the screen. Usage: BENCH=folder node tests/games.mjs 1,5,9    Results are added to shots/games.jsonl
import {spawn,spawnSync} from 'node:child_process';import fs from 'node:fs';import http from 'node:http';import os from 'node:os';import path from 'node:path';
const exe=path.resolve('bin/Release/net8.0-windows/Glide.exe'),wait=ms=>new Promise(r=>setTimeout(r,ms)),tail='  ranks();\n})();';
let html=fs.readFileSync(path.join(process.env.BENCH,'index.html'),'utf8').replace(/\r\n/g,'\n');if(html.split(tail).length!==2)throw Error('page changed');html=html.replace(tail,'  ranks();\nwindow.__t={run:()=>run,LV};\n})();'); // reads the result only
const srv=http.createServer((q,a)=>{a.setHeader('content-type','text/html; charset=utf-8');a.end(html)}).listen(8793,'127.0.0.1');
const prof=fs.mkdtempSync(path.join(os.tmpdir(),'glide-test-')),br=spawn('C:/Program Files/Google/Chrome/Application/chrome.exe',[`--user-data-dir=${prof}`,'--remote-debugging-port=9334','--no-first-run','--disable-sync','--mute-audio','--no-default-browser-check','--disable-search-engine-choice-screen','--disable-features=CalculateNativeWinOcclusion','--start-maximized','--new-window','http://127.0.0.1:8793/?mute'],{stdio:'ignore'});
let ws,id=0;const wants={};for(let k=0;k<100&&!ws;k++)try{const p=(await (await fetch('http://127.0.0.1:9334/json')).json()).find(x=>x.url.includes('8793'));if(!p)throw 0;ws=new WebSocket(p.webSocketDebuggerUrl);await new Promise(r=>ws.onopen=r)}catch{ws=null;await wait(100)}
ws.onmessage=m=>{const d=JSON.parse(m.data);wants[d.id]?.(d.result?.result?.value)};const ev=e=>new Promise(r=>{wants[++id]=r;ws.send(JSON.stringify({id,method:'Runtime.evaluate',params:{expression:e,returnByValue:true}}));setTimeout(()=>r(undefined),3000)});
await wait(1500);
for(const n of process.argv[2].split(',').map(Number)){
  const i=n-1,name=await ev(`__t.LV[${i}].name`),look=`(()=>{const r=__t.run();if(!r)return {gone:1};const q=r.res[r.i]||r.res[0];return {over:!!r.over,wait:r.wait>0,state:q.state,far:q.far,steps:q.steps,miss:q.miss,sec:q.sec}})()`;
  await ev(`document.querySelectorAll('.lib button')[${i}].click()`);const t0=Date.now();let o='',calls=0,last={},p=null;
  while(Date.now()-t0<205000){
    const s=await ev(look);if(s){if(s.gone)break;last=s;if(s.over)break}
    if(!p){if(calls>=4){await wait(300);continue}calls++;p=spawn(exe,['--scope','^chrome$','--window','Game Bench','--run',calls===1?'Play the game on this page and pass it before the time runs out. The rules are at the top of the page. It is running now and does not wait. Never click Give up, Reset or Exit.':'The game is still running. Keep playing it until you pass. Never click Give up, Reset or Exit.']);const me=p;p.stdout.on('data',d=>o+=d);p.on('close',()=>{if(p===me)p=null})}
    await wait(250);
  }
  if(p)p.kill();await wait(500);const pass=last.state==='pass',pts=pass?2:Math.round((last.far||0)*100)/100;
  const rec={n,name,state:last.state,points:pts,secs:Math.round((Date.now()-t0)/1000),steps:last.steps,miss:last.miss,calls};fs.appendFileSync('shots/games.jsonl',JSON.stringify(rec)+'\n');fs.writeFileSync(`shots/game-${n}.txt`,o);console.log(pass?'PASS':'FAIL',JSON.stringify(rec));
  if(!pass)spawnSync('powershell',['-NoProfile','-ExecutionPolicy','Bypass','-File','tests/shot.ps1','Game Bench',path.resolve('shots',`game-${n}.png`),'800']);
  for(let k=0;k<3&&(await ev('!!__t.run()'));k++){await ev("document.querySelector('#quit').click()");await wait(500)}await wait(500);
}
spawnSync('taskkill',['/pid',String(br.pid),'/T','/F']);await wait(400);try{fs.rmSync(prof,{recursive:true,force:true})}catch{}srv.close();process.exit(0);
