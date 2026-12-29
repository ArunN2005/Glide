// Do frames and arrows leave with their page? Drives a clean Chrome and reads what would be drawn. Usage: node tests/marks.mjs [filter]
import {spawn,spawnSync} from 'node:child_process';import fs from 'node:fs';import os from 'node:os';import path from 'node:path';import {start,log} from './server.mjs';
const exe=path.resolve('bin/Release/net8.0-windows/Glide.exe'),only=process.argv[2],B='http://127.0.0.1:8791/',wait=ms=>new Promise(r=>setTimeout(r,ms));
const js=e=>c=>c('Runtime.evaluate',{expression:e}),el='wait Export report;;point {Export report} Click here',gone=o=>/removed/.test(o),kept=o=>!gone(o)&&!/hidden|moved/.test(o);
const T=[
 ['stays put',el,()=>{},kept,3],
 ['title keeps changing',el,js("let n=0;setInterval(()=>document.title=(++n%2?'New message! ':'('+n+') ')+'Glide test marks',200)"),kept,3],
 ['page scrolls',el,js('scrollTo(0,150)'),o=>/moved/.test(o)&&!gone(o),3],
 ['scrolled out and back',el,js('scrollTo(0,1500);setTimeout(()=>scrollTo(0,0),1200)'),o=>/hidden[\s\S]*moved/.test(o)&&!gone(o),3],
 ['control rebuilt in place',el,js('w.innerHTML=w.innerHTML'),o=>!gone(o),3],
 ['goes to another page',el,c=>c('Page.navigate',{url:B+'catalog.html'}),gone,5],
 ['page swaps its content',el,js("w.innerHTML='<h1>Something else</h1>'"),gone,5],
 ['address changes only',el,js("history.pushState(0,'','/other')"),gone,5],
 ['new tab',el,c=>c('Target.createTarget',{url:B+'films.html'}),gone,5],
 ['another window',el,c=>c('Target.createTarget',{url:B+'films.html',newWindow:true}),gone,5],
 ['minimised',el,async c=>{const {windowId}=await c('Browser.getWindowForTarget');await c('Browser.setWindowBounds',{windowId,bounds:{windowState:'minimized'}})},gone,5],
 ['window closed',el,c=>c('Page.close'),gone,5],
 ['person clicks it',el,()=>{},gone,4,'click'],
 ['picture spot, scrolled','wait Export report;;look;;box 300 300 500 400 Here',()=>{},gone,4,'wheel'],
 ['picture spot, another page','wait Export report;;look;;box 300 300 500 400 Here',c=>c('Page.navigate',{url:B+'catalog.html'}),gone,5],
];
const srv=await start(),prof=fs.mkdtempSync(path.join(os.tmpdir(),'glide-test-')),t0=Date.now();let ok=0,all=0;
// One browser for every case: opening Chrome is the slow part. Each case gets its own window.
const br=spawn('C:/Program Files/Google/Chrome/Application/chrome.exe',[`--user-data-dir=${prof}`,'--remote-debugging-port=9333','--no-first-run','--disable-sync','--disable-search-engine-choice-screen','--no-default-browser-check','--window-size=1000,800','--window-position=80,30','--new-window','about:blank'],{stdio:'ignore'});
const list=async()=>{for(let k=0;k<100;k++){try{return (await (await fetch('http://127.0.0.1:9333/json')).json()).filter(x=>x.type==='page')}catch{await wait(80)}}throw Error('Chrome did not start')};
const link=async page=>{const ws=new WebSocket(page.webSocketDebuggerUrl);await new Promise(r=>ws.onopen=r);let id=0;const wants={};ws.onmessage=m=>{const d=JSON.parse(m.data);wants[d.id]?.(d.result)};const c=(method,params={})=>new Promise(r=>{wants[++id]=r;ws.send(JSON.stringify({id,method,params}));setTimeout(r,1500)});c.close=()=>ws.close();return c};
await list();await wait(500);const base=await link((await list())[0]);
for(const [name,act,change,good,secs,person] of T.filter(t=>!only||only.split(',').some(f=>t[0].includes(f)))){
  log.length=0;const {targetId}=await base('Target.createTarget',{url:B+'marks.html',newWindow:true});for(let k=0;k<100&&!log.length;k++)await wait(30);
  const c=await link((await list()).find(x=>x.id===targetId));
  let at=0,o='';await new Promise(r=>{const p=spawn(exe,['--window','Glide test marks','--do',act,'--marks',String(secs),...(person?['--person',person]:[])]);const t=setTimeout(()=>p.kill(),15000);p.stdout.on('data',d=>{o+=d;const m=/\[mark (\d+)\] shown/.exec(o);if(m&&!at){at=1;setTimeout(()=>{o+='(change)\n';change(c)},700)}});p.on('close',()=>{clearTimeout(t);r()})});
  const s=+(/\[mark (\d+)\] shown/.exec(o)||[])[1],e=+(/\[mark (\d+)\] removed/.exec(o)||[])[1],pass=!!at&&good(o);all++;ok+=pass;console.log(pass?'PASS':'FAIL',name,e?`gone ${e-s-700} ms after the change`:'');if(!pass)console.log(o.slice(-900));
  try{c.close()}catch{}for(const x of await list())if(x.url.startsWith(B))await fetch('http://127.0.0.1:9333/json/close/'+x.id);await wait(150);
}
spawnSync('taskkill',['/pid',String(br.pid),'/T','/F']);await wait(400);try{fs.rmSync(prof,{recursive:true,force:true})}catch{}
srv.close();console.log(`${ok}/${all} passed in ${Math.round((Date.now()-t0)/1000)} s`);process.exit(0);
