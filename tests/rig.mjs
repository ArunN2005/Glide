// Shared by the tests that need the real app and a real browser but no AI: a clean Chrome on a test page, a fake AI, and Glide between them.
import {spawn,spawnSync} from 'node:child_process';import fs from 'node:fs';import os from 'node:os';import path from 'node:path';import {start,log} from './server.mjs';import {fake} from './fake.mjs';
export const wait=ms=>new Promise(r=>setTimeout(r,ms)),exe=process.env.GLIDE_EXE||path.resolve('bin/Release/net8.0-windows/Glide.exe');
const chrome='C:/Program Files/Google/Chrome/Application/chrome.exe';
/** A recording with one burst of sound for each sentence. The fake AI supplies the words, so any sound will do. gaps: silence in ms before each. */
let nth=0;export function wav(gaps,ms=900){const p=[];const add=(n,f)=>{const b=Buffer.alloc(n*32);if(f)for(let i=0;i<n*16;i++)b.writeInt16LE(Math.round(Math.sin(i*.12)*9000*(.35+.65*Math.abs(Math.sin(i/2400)))),i*2);p.push(b)};for(const g of gaps){add(g,false);add(ms,true)}add(900,false);const d=Buffer.concat(p),f=path.join(os.tmpdir(),`glide-say-${process.pid}-${++nth}.wav`);fs.writeFileSync(f,Buffer.concat([Buffer.alloc(44),d]));return f}
let srv;
/** c: {page, script, args, secs, size}. Returns what Glide printed, what the page reported and what the fake AI saw. */
export async function run(c){
  srv??=await start();log.length=0;const f=await fake(c.script),prof=fs.mkdtempSync(path.join(os.tmpdir(),'glide-test-'));
  const br=spawn(chrome,[`--user-data-dir=${prof}`,'--no-first-run','--disable-sync','--disable-search-engine-choice-screen','--disable-features=CalculateNativeWinOcclusion','--disable-backgrounding-occluded-windows','--no-default-browser-check',`--window-size=${c.size||'1000,740'}`,'--window-position=0,0','--new-window',...(c.chrome||[]),...[c.page].flat().map(p=>p.startsWith('http')?p:'http://127.0.0.1:8791/'+p)],{stdio:'ignore'});
  for(let k=0;k<300&&!log.length;k++)await wait(50);await wait(600);await c.before?.();const seen=log.length;const t0=Date.now();
  const p=spawn(c.exe||exe,['--scope',c.scope||'Glide test','--window',c.window||'Glide test',...c.args],{env:{...process.env,GLIDE_TEST_SERVER:f.url,GEMINI_API_KEY:'',GROQ_API_KEY:'',...c.env}});let o='';p.stdout.on('data',d=>o+=d);p.stderr.on('data',d=>o+=d);let hung=false;const t=setTimeout(()=>{hung=true;p.kill()},(c.secs||30)*1000);if(c.during)c.during({out:()=>o,fake:f,log});await new Promise(r=>p.on('close',r));clearTimeout(t);c.after?.();await wait(250);
  const r={o,ms:Date.now()-t0,hung,l:Object.fromEntries(log),log:[...log],f,painted:seen>0};f.close();spawnSync('taskkill',['/pid',String(br.pid),'/T','/F']);await wait(300);try{fs.rmSync(prof,{recursive:true,force:true})}catch{}return r;
}
/** T: [name, case, check]. A check returns true or a complaint. */
export async function all(T,only){
  const [lane,lanes]=(process.env.SHARD||'1/1').split('/').map(Number);let bad=0,n=0;const t0=Date.now();for(const [name,c,ok] of T.filter((t,i)=>(!only||only.split(',').some(x=>t[0].includes(x)))&&i%lanes===lane-1)){n++;let r=await run(c);if(!r.painted){console.log('(Chrome never painted, once more)');r=await run(c)}let g;try{g=r.hung?'did not end in time':ok(r)}catch(e){g=String(e)}if(r.f.of('REAL KEY').length)g='a real key was sent';
    console.log(g===true?'PASS':'FAIL',name,((/\n\s+([\d.]+) s, /.exec(r.o)||[])[1]||'?')+' s',(/requests \d+[^\]]*/.exec(r.o)||[''])[0],'|',(/= (DONE|ASKS|STOPPED).*/.exec(r.o)||['no end'])[0].slice(0,110));if(g!==true){bad++;console.log('   '+g+'\n'+r.o.split('\n').map(x=>'   '+x.slice(0,260)).join('\n').slice(0,5000)+'\n   page: '+JSON.stringify(r.log).slice(0,700)+'\n   AI: '+JSON.stringify(r.f.log.map(x=>[x.t,x.kind,(x.text||x.words||x.which||x.model||'').slice(0,90)])).slice(0,1500)+'\n   first: '+(r.f.of('live')[0]?.text||'').slice(0,2500).replace(/\n/g,' ¶ '))}}
  srv?.close();console.log(`${n-bad}/${n} passed in ${Math.round((Date.now()-t0)/1000)} s`);process.exit(bad?1:0);
}
