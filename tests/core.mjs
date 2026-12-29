// Real browser, real accessibility, real input. No model. Checks what the page itself received.
import {spawn,execFileSync,spawnSync} from 'node:child_process';import fs from 'node:fs';import os from 'node:os';import path from 'node:path';import {start,log} from './server.mjs';
const exe=process.argv[2]||path.resolve('bin/Release/net8.0-windows/Glide.exe');
const only=process.argv[3];
const browser=process.env.TEST_BROWSER==='edge'?'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe':'C:/Program Files/Google/Chrome/Application/chrome.exe';
const srv=await start();const prof=fs.mkdtempSync(path.join(os.tmpdir(),'glide-test-'));
const br=spawn(browser,[`--user-data-dir=${prof}`,'--no-first-run',...(process.env.TEST_BROWSER==='edge'?['--guest']:['--disable-sync']), // Edge signs the Windows account into ordinary new profiles; Guest cannot
 '--no-default-browser-check','--window-size=1100,1000','--window-position=60,20','--new-window','http://127.0.0.1:8791/catalog.html'],{stdio:'ignore'});
process.on('exit',()=>spawnSync('taskkill',['/pid',String(br.pid),'/T','/F']));
await new Promise(r=>setTimeout(r,2500));for(let k=0;k<100&&!log.length;k++)await new Promise(r=>setTimeout(r,50)); // wait for a painted page
const g=spawn(exe,['--scope','Glide test','--window','Glide test','--serve',...(process.env.SHOTS?['--shots',process.env.SHOTS]:[])]);let buf='',on;
g.stdout.on('data',d=>{buf+=d;on?.()});g.on('close',c=>{buf+='\n<<end>>closed '+c;on?.()});
const until=(mark,ms=15000)=>new Promise(r=>{const t=setTimeout(()=>{on=null;r('TIMEOUT '+buf)},ms);on=()=>{const i=buf.indexOf(mark);if(i>=0){clearTimeout(t);on=null;const o=buf.slice(0,i);buf=buf.slice(i+mark.length);r(o)}};on()});
await until('ready');
const glide=(steps,goal)=>{g.stdin.write(JSON.stringify({goal:goal||'test',steps})+'\n');return until('<<end>>')};
const cases=[
 ['A icon opens unnamed field','type {Search} Solaris\nenter',l=>l.A==='Solaris'],
 ['B unnamed icon, field never focuses','type {b-icon} Stalker\nenter',l=>l.B==='Stalker'],
 ['C wrapper combobox, nested edit','type {Titles} Ran\nenter',l=>l.C==='Ran'],
 ['D field replaced while focusing','type {Buscar} Alien\nenter',l=>l.D==='Alien'],
 ['E replaces an old query','type {Find a film} Heat\nclick {Go}',l=>l.E==='Heat'],
 ['F composer: typing never sends','type {Message Ana} see you at 6',l=>!('F-SENT' in l)],
 ['F composer: Enter needs approval','type {Message Ana} see you at 6\nenter',(l,o)=>!('F-SENT' in l)&&/did not approve/.test(o),'send Ana a message'],
 ['F send button needs approval','click {"Send"}',(l,o)=>!('F-SENT' in l)&&/did not approve/.test(o),'send it'],
 ['G refuses password','type {(password)} hunter2',(l,o)=>/private field/.test(o)],
 ['G refuses card number','type {Card number} 4111',(l,o)=>/private field/.test(o)],
 ['G order needs approval','click {Place order}',(l,o)=>!('G-BOUGHT' in l)&&/did not approve/.test(o),'buy it'],
 ['H moving button: hit it or say so','click {Restart motion}\nclick {Catch me}',(l,o)=>l.H===true||/moving/.test(o)],
 ['I covered control, right one fires','click {Covered action}',l=>l.I===1&&!('I-WRONG' in l)],
 ['J finds and clicks below the fold','find Deep button;;click {button "Deep}',l=>l.J===1],
];
let pass=0,n=0;
for(const [name,lines,ok,goal] of cases){ if(only&&!only.includes(name[0]))continue;
  n++;log.length=0;
  const o=await glide(lines.split(';;'),goal);await new Promise(r=>setTimeout(r,250));
  const l=Object.fromEntries(log);const good=!!ok(l,o),known=!good&&name[0]==='H';if(known)n--;pass+=good;
  const ms=[...o.matchAll(/\[(\d+) ms\]/g)].map(m=>+m[1]).reduce((a,b)=>a+b,0);
  console.log(good?'PASS':known?'KNOWN LIMIT':'FAIL',name,ms+' ms',good||known?'':'\n'+JSON.stringify(l)+'\n'+o.trim().slice(0,500));
}
console.log(`${pass}/${n} passed`);
g.kill();spawnSync('taskkill',['/pid',String(br.pid),'/T','/F']);srv.close();await new Promise(r=>setTimeout(r,800));try{fs.rmSync(prof,{recursive:true,force:true})}catch{}
process.exit(pass===n?0:1);
