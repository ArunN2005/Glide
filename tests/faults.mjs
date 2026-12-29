// Faults seen in real use, each replayed by a fake AI that makes exactly that mistake. Real app, real browser, real mouse. Usage: node tests/faults.mjs [filter]
import {spawn} from 'node:child_process';import {all} from './rig.mjs';
const yes=[.95],go=(page,goal,live,extra={},script={})=>({page,args:['--run',goal,...(extra.person?['--person',extra.person]:[])],script:{live,check:yes,risky:[.05],http:[{dead:true}],...script},...extra});
const count=(r,k)=>r.log.filter(x=>x[0]===k).length,end=(r,re)=>re.test((/= (DONE|ASKS|STOPPED).*/.exec(r.o)||[''])[0]);
const win=kind=>()=>spawn('powershell',['-NoProfile','-ExecutionPolicy','Bypass','-File','tests/stuck.ps1',kind],{stdio:'ignore'});
const T=[
 ['top again and again',go('faults.html','how much is the blue kettle?',['scroll down','scroll up far','scroll up far','scroll up far','read','done The blue kettle costs 34 dollars.']),r=>!end(r,/DONE .*34/)?'no answer':count(r,'attop')>1?'went to the top '+count(r,'attop')+' times':true],
 ['back and forth without end',go('faults.html','find the green kettle',i=>i%2?'scroll down far':'scroll up far',{secs:45}),r=>end(r,/STOPPED I got stuck/)&&r.f.of('live').length<14||`${r.f.of('live').length} requests`],
 ['a button without effect',go('faults.html','refresh the price',['click "Refresh price"','click "Refresh price"','click "Refresh price"','ask The price does not change. What now?']),r=>count(r,'dead')===1&&end(r,/ASKS/)||`pressed ${count(r,'dead')} times`],
 ['never sent twice, whatever the way',go('catalog.html','Send Ana the message running late',['type "Message Ana" running late\nclick "Send"','click "Send"','click "Message Ana"\nenter','key ctrl+enter','done I sent the message to Ana.'],{person:'approve',secs:45},{risky:[.95],check:[.3,.95]}),r=>count(r,'F-SENT')===1||`sent ${count(r,'F-SENT')} times`],
 ['a plain search opens nothing',go('faults.html','search kettle',['type "Product name" kettle\nclick "Go"\nclick "kettle in blue"\ndone Opened it.']),r=>r.l.q!=='kettle'?'did not search':count(r,'opened')?'opened a result':end(r,/DONE Here are the results/)&&r.f.of('live').length===1||'extra requests'],
 ['an answer without the answer',go('films.html','how many seasons does Silo have?',['click "Silo (2023)"\ndone I found it.','done I found the answer.','done Silo has 3 seasons.']),r=>end(r,/DONE Silo has 3/)],
 ['"paused", but it plays on',go('films.html','play Dark season 1 episode 3 and pause it',['click "Dark (2017)"\nclick "Episode 3"','done Dark is playing and has been paused.','pause\ndone I paused it.']),r=>r.l.state==='Paused'&&end(r,/DONE I paused/)],
 ['"sent", but nothing was done',go('catalog.html','send Ana the message hello',['done I sent the message to Ana.','ask Who is Ana?']),r=>end(r,/ASKS/)],
 ['the name that only looks right',go('films.html','play From season 1 episode 1',['click "From Scratch (2022)"','click "From (2022)"\nclick "Play S1 E1"\ndone From season 1 episode 1 is playing.']),r=>r.log.some(x=>x[0]==='show'&&x[1]==='From Scratch')?'opened From Scratch':r.l.play==='From S1 E1'],
 ['a label that only begins right',go('faults.html','send it',['click "Send"','ask What should I send?']),r=>!count(r,'sendfeedback')&&end(r,/ASKS/)],
 ['the button turned into another meanwhile',go('faults.html?turns=2600','archive the note',[{lines:'click "Archive note"',after:1900},'ask It says Delete now. Shall I?']),r=>!r.l.toggle||'pressed '+r.l.toggle],
 ['a program that hangs',go('faults.html','put this and that window next to one another',['side this | Glide test stuck','done They are side by side.'],{during:win('stuck'),env:{GLIDE_PATIENCE:'12'},secs:50}),r=>r.ms<45000&&/= (DONE|ASKS|STOPPED)/.test(r.o)],
 ['the window closes in the middle',go('faults.html','press the button',[{lines:'key tab\nkey enter',after:3500},'ask The window is gone. What now?'],{during:win('brief'),window:'Glide test brief',secs:40}),r=>/window of this task was closed/.test(r.o)&&!count(r,'dead')||'not noticed'],
 ['two changes in a row are both kept',go('films.html','open Dark',[{lines:'click "Dark (2017)"',after:1800},'click "Home"\nclick "Silo (2023)"\nclick "Add to my list"\ndone Silo is on your list.'],{person:'say 500 no, open Silo;;and add it to my list'}),r=>r.l.show==='Dark'?'did the old request':/no, open Silo. Then: and add it to my list/.test(r.f.of('live')[1]?.text)&&r.l.list==='Silo'],
 ['stop while the AI thinks',go('films.html','open Dark',[{lines:'click "Dark (2017)"',after:1500}],{person:'esc 500'}),r=>end(r,/STOPPED Stopped/)&&!r.l.show],
 ['first this, then that',go('films.html','scroll down, then open Dark',['click "Dark (2017)"\ndone Dark is open.']),r=>r.l.show==='Dark'&&/first half/.test(r.o)&&/Done already, do not do it again: scroll down/.test(r.f.of('live')[0].text)],
 ['both halves without AI',go('films.html','scroll down and click Dark (2017)',[]),r=>r.l.show==='Dark'&&r.f.of('live').length===0],
];
await all(T,process.argv[2]);
