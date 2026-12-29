// Tabs and side by side, in a clean Chrome, checked against the browser's own list of tabs and window positions. Usage: node tests/tabs.mjs [filter]
import {spawn,spawnSync} from 'node:child_process';import fs from 'node:fs';import os from 'node:os';import path from 'node:path';
const exe=path.resolve('bin/Release/net8.0-windows/Glide.exe'),only=process.argv[2],wait=ms=>new Promise(r=>setTimeout(r,ms)),P=9335,W='https://en.wikipedia.org/wiki/';
const has=(t,...re)=>re.every(r=>t.some(x=>r.test(x.url))),beside=(t,n)=>{const w=[...new Map(t.map(x=>[x.win,x.b])).values()].sort((a,b)=>a.left-b.left);return w.length===n&&w.every((b,i)=>Math.abs(b.width-w[0].width)<40&&Math.abs(b.top-w[0].top)<20&&(i===0||b.left-w[i-1].left>b.width*.85))};
const T=[ // name, pages open at the start, request, check
 ['4 tabs',['Tea'],'open 4 tabs',t=>t.length===5&&new Set(t.map(x=>x.win)).size===1],
 ['2 side',['Tea'],'open 2 tabs side to side',t=>t.length===3&&beside(t,2)],
 ['3 sites',['Tea'],'open youtube, wikipedia and github in separate tabs',t=>t.length>=3&&t.length<=4&&has(t,/youtube/,/wikipedia/,/github\.com/)],
 ['2 sites side',['Tea'],'put youtube and wikipedia side by side',t=>beside(t,2)&&has(t,/youtube/)&&t.some(x=>/wikipedia/.test(x.url)&&x.win!==t.find(y=>/youtube/.test(y.url)).win)],
 ['open tabs side',['Tea','Coffee','Milk'],'show the tea tab and the coffee tab next to each other',t=>t.length===3&&beside(t,2)&&t.find(x=>/Tea/.test(x.url)).win!==t.find(x=>/Coffee/.test(x.url)).win],
 ['this and app',['Tea'],'put this page and the calculator side by side',(t,o)=>t.length===1&&t[0].b.width<1100&&/ok, side by side/.test(o)],
 ['switch',['Tea','Coffee','Milk'],'go to the coffee tab',async(t)=>/Coffee/.test(await seen(t))],
 ['close one',['Tea','Coffee','Milk'],'close the coffee tab',t=>t.length===2&&!has(t,/Coffee/)],
 ['close others',['Tea','Coffee','Milk'],'close all the other tabs',t=>t.length===1&&has(t,/Tea/)],
 ['then act',['Tea'],'put this page and youtube side by side, then open the article about Coffee on Wikipedia',t=>beside(t,2)&&has(t,/youtube/,/Coffee/)],
 ['same site twice',['Tea'],'open 3 tabs of wikipedia',t=>t.length===4&&t.filter(x=>/wikipedia\.org\/?($|wiki\/Main)/.test(x.url)).length===3],
];
const prof=fs.mkdtempSync(path.join(os.tmpdir(),'glide-test-')),br=spawn('C:/Program Files/Google/Chrome/Application/chrome.exe',[`--user-data-dir=${prof}`,`--remote-debugging-port=${P}`,'--no-first-run','--disable-sync','--mute-audio','--no-default-browser-check','--disable-search-engine-choice-screen','--disable-features=CalculateNativeWinOcclusion','--start-maximized','about:blank'],{stdio:'ignore'});
let ws,id=0;const wants={};for(let k=0;k<100&&!ws;k++)try{const v=await (await fetch(`http://127.0.0.1:${P}/json/version`)).json();ws=new WebSocket(v.webSocketDebuggerUrl);await new Promise(r=>ws.onopen=r)}catch{ws=null;await wait(100)}
ws.onmessage=m=>{const d=JSON.parse(m.data);wants[d.id]?.(d.result??{})};const c=(method,params={})=>new Promise(r=>{wants[++id]=r;ws.send(JSON.stringify({id,method,params}));setTimeout(()=>r({}),2500)});
const tabs=async()=>{const l=(await c('Target.getTargets')).targetInfos.filter(x=>x.type==='page'&&!/^(devtools|chrome-extension)/.test(x.url)),o=[];for(const x of l){const w=await c('Browser.getWindowForTarget',{targetId:x.targetId});if(w.windowId)o.push({id:x.targetId,url:x.url,title:x.title,win:w.windowId,b:w.bounds})}return o};
const seen=async t=>{for(const x of t){const s=await (async()=>{const p=(await (await fetch(`http://127.0.0.1:${P}/json`)).json()).find(y=>y.id===x.id),k=new WebSocket(p.webSocketDebuggerUrl);await new Promise(r=>k.onopen=r);const v=await new Promise(r=>{k.onmessage=m=>r(JSON.parse(m.data).result?.result?.value);k.send(JSON.stringify({id:1,method:'Runtime.evaluate',params:{expression:'document.visibilityState'}}));setTimeout(r,1500)});k.close();return v})();if(s==='visible')return x.url}return''};
const calc=()=>spawnSync('powershell',['-NoProfile','-Command','(Get-Process CalculatorApp -EA 0).Id']).stdout.toString().trim(),had=calc();let ok=0,all=0;const t0=Date.now();
for(const [name,start,say,check] of T.filter(t=>!only||only.split(',').some(f=>t[0]===f))){
  const old=await tabs();const {targetId}=await c('Target.createTarget',{url:W+start[0],newWindow:true});for(const p of start.slice(1))await c('Target.createTarget',{url:W+p});for(const x of old)await c('Target.closeTarget',{targetId:x.id});
  const win=(await c('Browser.getWindowForTarget',{targetId})).windowId;await c('Browser.setWindowBounds',{windowId:win,bounds:{windowState:'maximized'}});await c('Target.activateTarget',{targetId});for(let k=0;k<60&&!/Wikipedia/.test((await tabs()).find(x=>x.id===targetId)?.title||'');k++)await wait(100);await wait(900);
  let o='';const s0=Date.now();await new Promise(r=>{const p=spawn(exe,['--scope','^chrome$|^calculatorapp$|^applicationframehost$|^Calculator$','--window','Tea - Wikipedia|Milk - Wikipedia|Coffee - Wikipedia','--run',say]);const k=setTimeout(()=>p.kill(),40000);p.stdout.on('data',d=>o+=d);p.on('close',()=>{clearTimeout(k);r()})});await wait(500);
  const t=await tabs(),pass=/= DONE/.test(o)&&!!await check(t,o);all++;ok+=pass;console.log(pass?'PASS':'FAIL',name,((/\n\s+([\d.]+) s, /.exec(o)||[])[1]||'?')+' s',/\[instant\]/.test(o)?'(instant)':'',(/\d+ ms\)/.exec((/->  ok[^\n]*/.exec(o)||[''])[0])||[''])[0],'|',(/= (DONE|ASKS|STOPPED).*/.exec(o)||['no answer'])[0].slice(0,110));
  if(!pass)console.log(o.split('\n').slice(1,40).map(x=>'   '+x.slice(0,230)).join('\n')+'\n   '+JSON.stringify(t.map(x=>[x.url.slice(0,45),x.win,x.b.left,x.b.width])));
}
spawnSync('taskkill',['/pid',String(br.pid),'/T','/F']);if(!had){const n=calc();if(n)spawnSync('taskkill',['/pid',n,'/F'])}await wait(400);try{fs.rmSync(prof,{recursive:true,force:true})}catch{}console.log(`${ok}/${all} passed in ${Math.round((Date.now()-t0)/1000)} s`);process.exit(0);
