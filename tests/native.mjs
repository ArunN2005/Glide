// A native Windows app with the real model. Calculator only: Notepad reopens the owner's own files, so tests must never start it. See docs.mjs.
import {spawn} from 'node:child_process';import path from 'node:path';
const a=200+Math.floor(Math.random()*700),b=11+Math.floor(Math.random()*80),want=(a*b).toLocaleString('en-US'); // a new sum each time, so an old answer on screen cannot pass
const p=spawn(path.resolve('bin/Release/net8.0-windows/Glide.exe'),['--scope','^Calculator$','--run','Open Calculator and work out '+a+' times '+b]);let o='';p.stdout.on('data',d=>o+=d);const t=setTimeout(()=>p.kill(),25000);
p.on('close',()=>{clearTimeout(t);console.log(new RegExp('= DONE.*'+want.replace(',',',?')).test(o)&&/(type|key|click) .*-> +ok/.test(o)?'PASS':'FAIL','calculator\n'+o.slice(0,1500))});
