// How long single steps take on a page that never stands still, and on a calm one. Compares builds: node tests/speed.mjs a/Glide.exe b/Glide.exe
import {spawnSync} from 'node:child_process';import {run} from './rig.mjs';
const steps=['click {button "Show details};;click {button "Show details};;type {"Note} hello there;;scroll down;;scroll up;;go 127.0.0.1:8791/films.html;;go 127.0.0.1:8791/ticker.html;;click {button "Show details}'];
const med=a=>a.sort((x,y)=>x-y)[a.length>>1];
for(const exe of process.argv.slice(2)){const all=[];for(let i=0;i<3;i++){const r=await run({page:'ticker.html',script:{},args:['--do',steps[0]],secs:60,exe,env:{GLIDE_OFFLINE:'1'}});all.push([...r.o.matchAll(/\[(\d+) ms\]/g)].map(m=>+m[1]));if(i===0)console.log(r.o.split('\n').map(x=>x.slice(0,110)).join('\n'))}
  const m=all[0].map((_,k)=>med(all.map(a=>a[k])));console.log(exe,'median ms per step:',m.join(' '),'| total',m.reduce((a,b)=>a+b,0))}
process.exit(0);
