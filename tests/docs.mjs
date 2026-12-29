// Documents: exact typing, the person's own text protected, private text never leaves. Uses its own window and made-up text, no model.
import {spawn,execFileSync} from 'node:child_process';import path from 'node:path';
const exe=path.resolve('bin/Release/net8.0-windows/Glide.exe');
const poem='Rain taps the "glass" & sings, 100% soft;\\nPuddles — naïve café mirrors: (sky) [blue] ~ ok? aaaa zzzz';
const ed=path.resolve('obj/editor.exe');execFileSync('C:/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe',['/nologo','/target:winexe','/out:'+ed,'tests\\editor.cs']);
const run=async(text,steps)=>{const e=spawn(ed,[text]);await new Promise(r=>e.stdout.once('data',r));
 try{return execFileSync(exe,['--scope','Glide test','--window','Glide test editor','--do',steps],{encoding:'utf8',timeout:15000})}catch(x){return 'ERR '+x.stdout+x.message}finally{e.kill()}};
console.log(execFileSync(exe,['--selftest'],{encoding:'utf8'}).trim());
const flat=s=>s.replace(/\s+/g,' ');const want=flat(poem.replace(/\\n/g,'\n'));
const cases=[
 ['exact text, 2 lines','',`type {document} ${poem};;read`,o=>flat(o).includes('text: '+want)],
 ['long text exact','',`type {document} ${poem.replace(/\\n/g,' ').repeat(6)};;read`,o=>flat(o).includes('text: '+flat(poem.replace(/\\n/g,' ').repeat(6)))],
 ['warns before adding to your text','My own note about eggs and milk for the weekend','type {document} hello;;read',o=>/Careful/.test(o)&&!/hello My|weekendhello|text: hello/.test(flat(o))&&/text: My own note/.test(o)],
 ['new document after ctrl+n','My own note about eggs and milk for the weekend','type {document} hello;;key ctrl+n;;type {document} hello there;;read',o=>/hello there -> ok/.test(o)],
 ['will not wipe your text','My own note about eggs and milk for the weekend','key ctrl+a;;key backspace;;read',o=>/did not approve/.test(o)&&/text: My own note/.test(o)],
 ['will not overwrite selected text','My own note about eggs and milk for the weekend','key ctrl+a;;type {document} x;;type {document} x;;read',o=>/did not approve/.test(o)&&/text: My own note/.test(o)],
 ['refuses a picture with a password','Bank login password: Fak3$ecret for the test account only','look',o=>/looks like a password/.test(o)],
];
let bad=0;for(const [n,t,s,ok] of cases){const o=await run(t,s);bad+=!ok(o);console.log(ok(o)?'PASS':'FAIL',n,ok(o)?(o.match(/\[(\d+) ms\]/)?.[1]+' ms'):'\n'+o.slice(0,900))}
process.exit(bad?1:0);
