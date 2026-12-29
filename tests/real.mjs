// Thirty everyday requests on real public sites and Windows apps, scored by what really happened. Signed out, nothing bought, sent or posted.
// Usage: node tests/real.mjs 1-6    Results are added to shots/real.jsonl
import {spawn,spawnSync} from 'node:child_process';import fs from 'node:fs';import os from 'node:os';import path from 'node:path';
const exe=process.env.GLIDE_EXE||path.resolve('bin/Release/net8.0-windows/Glide.exe'),wait=ms=>new Promise(r=>setTimeout(r,ms)),W='https://en.wikipedia.org/wiki/';
const url=re=>async p=>re.test(decodeURIComponent(await p('location.href')||'')),said=re=>async(p,o)=>re.test(o),both=(a,b)=>async(p,o)=>await a(p,o)&&await b(p,o);
const T=[
 ['wiki search','https://en.wikipedia.org/wiki/Main_Page','search for Ada Lovelace and open her article',url(/wiki\/Ada_Lovelace/)],
 ['wiki language',W+'Coffee','switch this article to French',url(/fr\.wikipedia\.org/)],
 ['wiki history',W+'Tea','open the page that shows who edited this article and when',url(/action=history/)],
 ['wiki lookup',W+'Main_Page','what is the area of Iceland in square kilometres? look it up here',said(/= DONE.*\b(10[23][, ]?\d{3})\b/)],
 ['wiki chain',W+'Main_Page','open the article about Mount Everest, then go to the article of the first person listed as having climbed it',url(/Edmund_Hillary|Tenzing_Norgay/)],
 ['hn comments','https://news.ycombinator.com/','open the comments of the third story',async p=>{const id=await p('location.href');return /item\?id=\d+/.test(id)&&id.includes(ctx.third)},"[...document.querySelectorAll('.athing')][2].id"],
 ['hn read','https://news.ycombinator.com/','what is the top story right now and how many points does it have?',async(p,o)=>{const [t,n]=ctx.third.split('|');return o.toLowerCase().includes(t.slice(0,18).toLowerCase())&&o.slice(o.lastIndexOf('= ')).replace(/,/g,'').includes(n)},"document.querySelector('.titleline a').innerText+'|'+(document.querySelector('.score')||{innerText:'0'}).innerText.split(' ')[0]"],
 ['hn next','https://news.ycombinator.com/','go to page 3 of the stories',url(/p=3/)],
 ['youtube search','https://www.youtube.com/','search for how to tie a tie',url(/results\?search_query=how.to.tie/)],
 ['youtube play','https://www.youtube.com/','play the video Big Buck Bunny and then pause it',async p=>/watch/.test(await p('location.href'))&&await p("document.querySelector('video').paused&&document.querySelector('video').currentTime>0")&&/bunny/i.test(await p('document.title')),'',"(()=>{const v=document.querySelector('video'),b=document.querySelector('.ytp-play-button');return JSON.stringify({paused:v.paused,at:v.currentTime,ad:!!document.querySelector('.ad-showing'),title:document.title,button:b&&(b.getAttribute('aria-label')||b.title)})})()"],
 ['github commits','https://github.com/torvalds/linux','show me the list of commits',url(/\/commits/)],
 ['github release','https://github.com/nodejs/node','open the latest release and tell me its version',both(url(/releases/),said(/= DONE.*\d+\.\d+\.\d+/))],
 ['github file','https://github.com/ArunN2005/Glide','open the file that contains the privacy filter code',url(/Private\.cs/)],
 ['shop category','https://books.toscrape.com/','show me the travel books',url(/travel_2/)],
 ['shop price','https://books.toscrape.com/','how much is the book called Sharp Objects?',said(/= DONE.*47\.82/)],
 ['shop cheapest','https://books.toscrape.com/catalogue/category/books/travel_2/index.html','which of these books is the cheapest and what does it cost?',said(/= DONE.*(23\.21)/)],
 ['dropdown','https://the-internet.herokuapp.com/dropdown','choose option 2',async p=>await p("document.querySelector('#dropdown').value")==='2'],
 ['checkboxes','https://the-internet.herokuapp.com/checkboxes','tick the first box and untick the second one',async p=>await p("[...document.querySelectorAll('input[type=checkbox]')].map(x=>+x.checked).join()")==='1,0'],
 ['slider','https://the-internet.herokuapp.com/horizontal_slider','set the slider to 3.5',async p=>await p("document.querySelector('#range').innerText")==='3.5'],
 ['todo list','https://demo.playwright.dev/todomvc/','add buy milk, call mum and pay rent, then tick off call mum',async p=>await p("[...document.querySelectorAll('.todo-list li')].map(x=>x.innerText.trim().toLowerCase()+(x.className.includes('completed')?'+':'')).join()")==='buy milk,call mum+,pay rent'],
 ['map search','https://www.openstreetmap.org/','find the Taj Mahal on the map',async p=>/27\.1[67]\d*\/78\.0[34]|relation\/|way\/|query=Taj/i.test(await p('location.href'))&&/taj mahal/i.test(await p('document.body.innerText'))],
 ['docs search','https://developer.mozilla.org/en-US/','find the page about the flatMap method of arrays',url(/Array\/flatMap/)],
 ['python docs','https://docs.python.org/3/','open the documentation of the json module',url(/library\/json/)],
 ['clock','https://www.timeanddate.com/worldclock/','what time is it in Tokyo right now?',async(p,o)=>{const d=new Date(Date.now()+9*36e5),h=d.getUTCHours(),m=d.getUTCMinutes();const k=o.slice(o.lastIndexOf('= '));return [0,1,2,3].some(b=>{const x=(h*60+m-b+1440)%1440,H=x/60|0,M=String(x%60).padStart(2,'0');return k.includes(`${H}:${M}`)||k.includes(`${H%12||12}:${M}`)})}],
 ['two sites',W+'Main_Page','find out which city is the capital of Mongolia, then show that city on openstreetmap.org',async p=>/openstreetmap/.test(await p('location.href'))&&/ulaanbaatar|ulan bator/i.test(await p('document.body.innerText+location.href'))],
 ['web search','https://duckduckgo.com/','search for best time to visit Ladakh and open the first result that is not an ad',async p=>!/duckduckgo\.com|chrome/.test(await p('location.href'))],
 ['draw canvas','https://excalidraw.com/','draw a simple house here','look'],
 ['calculator','','open Calculator and work out 347 times 89',said(/= DONE.*30[, ]?883/)],
 ['calc percent','','open Calculator and find 18 percent of 2450',said(/= DONE.*\b441\b/)],
 ['paint','','open Paint and draw a sunflower','look'],
];
const [a,b]=(process.argv[2]||'1-30').split('-').map(Number),pick=(process.argv[2]||'').includes(',')?process.argv[2].split(',').map(Number):null,ctx={third:''};
const run=p=>spawnSync('powershell',['-NoProfile','-Command',p]).stdout.toString().trim();const before=run('(Get-Process mspaint,CalculatorApp -EA 0).Id');
const prof=fs.mkdtempSync(path.join(os.tmpdir(),'glide-test-'));let br;
const list=async()=>{for(let k=0;k<300;k++){try{return (await (await fetch('http://127.0.0.1:9333/json')).json()).filter(x=>x.type==='page')}catch{await wait(80)}}throw Error('Chrome did not start')};
const ev=async(id,e)=>{const t=(await list()).find(x=>x.id===id);if(!t)return'';const ws=new WebSocket(t.webSocketDebuggerUrl);await new Promise(r=>{ws.onopen=r;ws.onerror=r});const v=await new Promise(r=>{ws.onmessage=m=>r(JSON.parse(m.data).result?.result?.value);ws.send(JSON.stringify({id:1,method:'Runtime.evaluate',params:{expression:e,returnByValue:true}}));setTimeout(()=>r(undefined),2500)});ws.close();return v};
if(!br){br=spawn('C:/Program Files/Google/Chrome/Application/chrome.exe',[`--user-data-dir=${prof}`,'--remote-debugging-port=9333','--no-first-run','--disable-sync','--mute-audio','--no-default-browser-check','--disable-search-engine-choice-screen','--disable-features=CalculateNativeWinOcclusion','--start-maximized','--new-window','about:blank'],{stdio:'ignore'});await list();await wait(600)}
for(const i of pick||Array.from({length:(b||a)-a+1},(_,k)=>a+k)){
  const [name,start,goal,check,note,why]=T[i-1];let id='';ctx.third='';
  if(start){const pages=await list();const r=await fetch('http://127.0.0.1:9333/json/new?'+encodeURIComponent(start),{method:'PUT'});id=(await r.json()).id;for(const x of pages)await fetch('http://127.0.0.1:9333/json/close/'+x.id);for(let k=0;k<60&&await ev(id,'document.readyState')!=='complete';k++)await wait(150);await wait(1200);if(note)ctx.third=String(await ev(id,note))}
  const title=start?String(await ev(id,'document.title')).replace(/^[\d: apm]+/i,'').slice(0,25).replace(/[^\w ]/g,'.'):'';
  const t0=Date.now();let o='';await new Promise(r=>{const p=spawn(exe,[...(process.env.ENGINE?['--engine',process.env.ENGINE]:[]),'--scope','^chrome$|^mspaint$|^calculatorapp$|^applicationframehost$|Paint$|^Calculator$',...(start?['--window',title]:[]),'--run',goal]);const t=setTimeout(()=>{o+='\n(TIME LIMIT)';p.kill()},75000);p.stdout.on('data',d=>o+=d);p.on('close',()=>{clearTimeout(t);r()})});
  await wait(700);let pass=null,at='';const now=start?(await list()):[];let vis=id;for(const x of now)if(await ev(x.id,'document.visibilityState')==='visible'){vis=x.id;break}
  if(check!=='look')try{pass=!!await check(e=>ev(vis,e),o)}catch(e){pass=false;o+='\n(check: '+e.message+')'}else spawnSync('powershell',['-NoProfile','-ExecutionPolicy','Bypass','-File','tests/shot.ps1',start?title.slice(0,8):'Paint$',path.resolve('shots',`real-${i}.png`),'900']);
  if(why)console.log('   ',await ev(vis,why));
  if(start)at=String(await ev(vis,'location.href')).slice(0,110);const m=/([\d.]+) s, (\d+) model turns, ([\d.]+) s thinking, (\d+)/.exec(o)||[];
  const rec={i,name,pass,secs:+m[1]||Math.round((Date.now()-t0)/100)/10,turns:+m[2]||0,slow:+m[4]||0,asks:+(/\[requests (\d+)/.exec(o)||[])[1]||0,kinds:(/\[requests \d+: ([^\]]*)/.exec(o)||[])[1]||'',limit:/quota|\b429\b/i.test(o),end:(/= (DONE|ASKS|STOPPED).*/.exec(o)||['no answer'])[0].slice(0,170),at};fs.appendFileSync(process.env.OUT||'shots/real.jsonl',JSON.stringify(rec)+'\n');fs.writeFileSync(`shots/${process.env.TAG||'real'}-${i}.txt`,o);
  console.log(pass===null?'LOOK':pass?'PASS':'FAIL',i,name,rec.secs+' s',rec.turns+' turns',rec.asks+' requests',rec.limit?'(LIMIT HIT)':'',rec.slow?rec.slow+' fallbacks':'','|',rec.end,'|',at);
}
spawnSync('taskkill',['/pid',String(br.pid),'/T','/F']);const old=before.split(/\s+/);for(const id of run('(Get-Process mspaint,CalculatorApp -EA 0).Id').split(/\s+/))if(id&&!old.includes(id))spawnSync('taskkill',['/pid',id,'/F']);
await wait(400);try{fs.rmSync(prof,{recursive:true,force:true})}catch{}process.exit(0);
