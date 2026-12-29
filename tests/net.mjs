// The AI line under bad conditions: slow, broken, doubled, late, refused. No key, no window, no mouse. Usage: node tests/net.mjs [filter]
import {spawn} from 'node:child_process';import path from 'node:path';import {fake} from './fake.mjs';
const exe=process.env.GLIDE_EXE||path.resolve('bin/Release/net8.0-windows/Glide.exe'),pre=(process.env.GLIDE_PRE||'').split(' ').filter(Boolean),only=process.argv[2];
const E429=(s,day)=>({status:429,body:{error:{code:429,status:'RESOURCE_EXHAUSTED',details:[{'@type':'QuotaFailure',violations:[{quotaId:day?'GenerateRequestsPerDayPerProject':'GenerateRequestsPerMinutePerProject'}]},{'@type':'RetryInfo',retryDelay:s+'s'}]}}});
// name, script of the fake AI, steps, check(answers, fake) -> true or a complaint. Every answer is {text, ms}.
const T=[
 ['plain',{live:['click 5']},[{next:'a'}],(r,f)=>r[0].text==='click 5 via live'&&r[0].ms<1500&&f.of('http').length===0],
 ['two calls in one message',{live:[{lines:'click 5',twice:true},'click 6']},[{next:'a'},{next:'b'}],(r,f)=>r[0].text.startsWith('click 5')&&r[1].text.startsWith('click 6')&&f.of('live')[1].ids.length===2],
 ['the same call again a moment later',{live:[{lines:'click 5',again:true},'click 6']},[{next:'a'},{wait:150},{next:'b'}],(r,f)=>r[2].text.startsWith('click 6')&&f.of('live')[1].ids.length===2],
 ['message in pieces',{live:[{lines:'type 3 '+'long '.repeat(80),part:true}]},[{next:'a'}],r=>r[0].text.startsWith('type 3 long long')&&r[0].text.endsWith('via live')],
 ['garbage between',{live:[{raw:['{not json','[]','"x"','{"toolCall":7}','{"toolCall":{"functionCalls":[{"id":3,"args":"x"}]}}','{"serverContent":{"turnComplete":"maybe"}}'],lines:'click 7'}]},[{next:'a'}],r=>r[0].text==='click 7 via live'],
 ['slow first word: the spare answers',{live:[{lines:'click 1',after:6000},'click 2'],http:['click 9']},[{next:'a'},{wait:300},{next:'b'}],(r,f)=>r[0].text.startsWith('click 9')&&r[0].ms<4000&&r[2].text==='click 2 via live'],
 ['late answer after a cancel is never used',{live:[{lines:'click 111',after:900},{lines:'click 2',after:700}]},[{next:'first',cancel:300},{next:'second'}],(r,f)=>r[0].text==='CANCELLED'&&r[0].ms<500&&r[1].text==='click 2 via live'&&new Set(f.of('live').map(x=>x.socket)).size===2],
 ['cancel while the spare is asked',{live:[{dead:true}],http:[{lines:'click 1',after:5000}]},[{next:'a',cancel:3000}],r=>r[0].text==='CANCELLED'&&r[0].ms<3300],
 ['cancel while waiting for the allowance',{refuse:true,http:[E429(20)]},[{next:'a',cancel:2500}],r=>r[0].text==='CANCELLED'&&r[0].ms<2900],
 ['line drops in mid-answer',{live:[{drop:true}],http:['click 4']},[{next:'a'}],r=>r[0].text.startsWith('click 4')&&r[0].ms<2500],
 ['line closes with a quota message',{live:[{close:'You exceeded your current quota'}],http:['click 4']},[{next:'a'}],r=>r[0].text.startsWith('click 4')&&r[0].ms<2500],
 ['half-open: accepted, then silence',{live:[{dead:true}],http:['click 4','click 5']},[{next:'a'},{next:'b',whole:'b whole'}],r=>r[0].text.startsWith('click 4')&&r[0].ms<4500],
 ['a new line gets the whole screen',{live:['click 1',{drop:true},'click 3'],http:['click 2']},[{next:'changes 1',whole:'all 1'},{next:'changes 2',whole:'all 2'},{wait:400},{next:'changes 3',whole:'all 3'},{next:'changes 4',whole:'all 4'}],(r,f)=>{const l=f.of('live').map(x=>x.text.split('\n')[0]);return l.join()==='all 1,changes 2,all 3,changes 4'&&f.of('http')[0].text==='all 2'||l.join()}],
 ['speaks instead of acting, then acts',{live:[{then:[{serverContent:{outputTranscription:{text:'I will click the button now.'}}},{serverContent:{turnComplete:true}}]},'click 8']},[{next:'a'}],r=>r[0].text==='click 8 via live'],
 ['service leaves politely',{live:[{lines:'click 1',then:[{goAway:{timeLeft:'5s'}}]},'click 2']},[{next:'a'},{wait:300},{next:'b'}],(r,f)=>r[2].text==='click 2 via live'&&f.of('live')[1].socket!==f.of('live')[0].socket],
 ['no live line at all',{refuse:true,http:['click 3']},[{next:'a'}],r=>r[0].text.startsWith('click 3')&&r[0].ms<3500],
 ['setup refused',{setupError:{error:{code:429,message:'quota'}},http:['click 3']},[{next:'a'}],r=>r[0].text.startsWith('click 3')&&r[0].ms<3500],
 ['answer cut off: half a line is not done',{refuse:true,http:[{lines:'click 3\ntype 5 dear Sir or Ma',cut:true}]},[{next:'a'}],r=>r[0].text.startsWith('click 3 via')],
 ['broken JSON, then the other model',{refuse:true,http:[{text:'{"candidates":[{'},'click 3']},[{next:'a'}],r=>r[0].text.startsWith('click 3 via gemini-3.5')],
 ['connection breaks inside the answer',{refuse:true,http:[{half:true},'click 3']},[{next:'a'}],r=>r[0].text.startsWith('click 3')],
 ['a short limit is waited out',{refuse:true,http:[E429(3),E429(3),'click 3']},[{next:'a'}],(r,f)=>r[0].text.startsWith('click 3')&&r[0].ms>2800&&r[0].ms<7500&&/waiting Free AI limit/.test(f.out)],
 ['a long limit is said at once',{refuse:true,http:[E429(300)]},[{next:'a'},{next:'b'}],(r,f)=>/SAYS .*5 minutes/.test(r[0].text)&&r[0].ms<2500&&f.of('http').length===2],
 ["the day's allowance is gone",{refuse:true,http:[E429(40,true)]},[{next:'a'}],r=>/SAYS Today's free Gemini allowance/.test(r[0].text)&&r[0].ms<2500],
 ['wrong key',{refuse:true,http:[{status:400,body:{error:{message:'API key not valid.'}}}]},[{next:'a'}],(r,f)=>/did not accept the key/.test(r[0].text)&&f.of('http').length===1],
 ['server errors',{refuse:true,http:[{status:503}]},[{next:'a'}],r=>/SAYS Gemini is overloaded/.test(r[0].text)&&r[0].ms<2500],
 ['nothing answers at all',{refuse:true,http:[{drop:true}]},[{next:'a'}],r=>/SAYS No connection/.test(r[0].text)&&r[0].ms<14000],
 ['drawing plan: slow first model',{sketch:[{pieces:[9000,'late']},{pieces:['A','B']}]},[{sketch:'cat'}],r=>r[0].text.startsWith('AB first')&&r[0].ms<4800],
 ['drawing plan stalls half way',{sketch:[{pieces:['A','B'],hang:true}]},[{sketch:'cat'}],r=>r[0].text.startsWith('AB')&&r[0].ms<8000],
 ['drawing plan: broken pieces',{sketch:[{pieces:[{raw:'{oops'},'A',{raw:'{"candidates":5}'},'B']}]},[{sketch:'cat'}],r=>r[0].text.startsWith('AB')],
 ['drawing plan: both refused, then planned whole',{sketch:[{status:500}],http:[],plan:['<circle/>']},[{sketch:'cat'}],r=>r[0].text.includes('<circle/>')],
 ['checker sends nonsense',{check:[{text:'{"answers":{"risky":{"noul":"yes"}}}'}]},[{proven:'x'}],r=>r[0].text===''],
 ['checker is slow',{check:[{p:.9,after:5000}]},[{proven:'x'}],r=>r[0].text===''&&r[0].ms<2600],
 ['who was meant: asked exactly once',{meant:[{p:.8,after:1200}]},[{meant:'close the window'}],(r,f)=>r[0].text==='0.80'&&f.of('decision').length===1],
 ['speech: live line',{say:['open YouTube']},[{hear:1500,warm:true}],(r,f)=>r[0].text==='live: open YouTube'&&f.of('file').length===0&&f.of('setup').some(x=>x.vocabulary>20)&&Math.abs(f.of('heard')[0].bytes-48000)<99],
 ['speech: only noise',{say:['']},[{hear:600,warm:true}],(r,f)=>r[0].text==='live: '&&f.of('file').length===0],
 ['speech: line dies, the sentence is not lost',{say:[{text:'open YouTube',drop:true}],file:['open YouTube please']},[{hear:1500,warm:true}],(r,f)=>r[0].text==='again: open YouTube please'&&f.of('file')[0].store===false],
 ['speech: line silent, the sentence is not lost',{say:[{dead:true}],file:['open YouTube please']},[{hear:1500,warm:true}],r=>r[0].text==='again: open YouTube please'&&r[0].ms<4500],
 ['speech: two sentences do not mix',{say:[{text:'first',after:3300},'second'],file:['first again']},[{hear:1500,warm:true},{hear:1000,warm:true}],r=>r[0].text==='again: first again'&&r[1].text==='live: second'],
 ['speech: late words do not land in the next sentence',{say:[{text:'open YouTube',late:' and buy it'},'scroll down']},[{hear:1500,warm:true},{hear:1000,warm:true}],r=>r[0].text==='live: open YouTube'&&r[1].text==='live: scroll down'],
 ['speech: allowance gone',{refuse:true,file:[E429(60)]},[{hear:1500}],r=>/SAYS The free allowance for speech/.test(r[0].text)],
 ['Groq: next model when one is refused',{groq:[{status:429,headers:{'retry-after':'50'},body:{}},'click 3','click 4']},[{engine:'groq'},{next:'a'},{next:'b'}],(r,f)=>r[1].text.startsWith('click 3')&&f.of('groq').map(x=>x.model.split('/')[1]).join()==='qwen3.8-27b,gpt-oss-120b,gpt-oss-120b'],
 ['Groq: waits, says so, goes on',{groq:[...Array(3).fill({status:429,headers:{'retry-after':'2'},body:{}}),'click 3']},[{engine:'groq'},{next:'a'}],(r,f)=>r[1].text.startsWith('click 3')&&/waiting Free AI limit/.test(f.out)],
 ['Groq: broken JSON',{groq:[{text:'<html>'},'click 3']},[{engine:'groq'},{next:'a'}],r=>r[1].text.startsWith('click 3')],
 ['Groq: speech falls back to the quicker Whisper',{whisper:[{status:429,headers:{'retry-after':'900'},body:{}},'open YouTube']},[{engine:'groq'},{hear:1500}],(r,f)=>r[1].text==='again: open YouTube'&&f.of('whisper').map(x=>x.model).join()==='whisper-large-v3,whisper-large-v3-turbo'&&f.of('file').length===0],
];
const one=async([name,script,steps,ok])=>{
  const f=await fake(script);const p=spawn(exe===''?pre[0]:pre[0]||exe,[...(pre[0]?[...pre.slice(1),exe]:[]),'--trial'],{env:{...process.env,GLIDE_TEST_SERVER:f.url,GEMINI_API_KEY:'',GROQ_API_KEY:''}});
  let o='';p.stdout.on('data',d=>o+=d);p.stderr.on('data',d=>o+=d);const t=setTimeout(()=>{o+='\n(HANGS)';p.kill('SIGKILL')},40000);p.stdin.write(steps.map(s=>JSON.stringify(s)).join('\n')+'\n');p.stdin.end();await new Promise(r=>p.on('close',r));clearTimeout(t);
  f.out=o;const r=[...o.matchAll(/^= (.*) \[(\d+) ms\]\r?$/gm)].map(m=>({text:m[1],ms:+m[2]}));let good;try{good=r.length===steps.length&&ok(r,f)}catch(e){good=String(e)}if(f.of('REAL KEY').length)good='a real key was sent';f.close();
  return{name,good,o,f}};
let bad=0;const todo=T.filter(t=>!only||t[0].includes(only)),t0=Date.now(),lanes=+(process.env.LANES||6);const res=[];
await Promise.all(Array.from({length:lanes},async()=>{while(todo.length){const r=await one(todo.shift());res.push(r);console.log(r.good===true?'PASS':'FAIL',r.name);if(r.good!==true){bad++;console.log('   '+(r.good||'')+'\n'+r.o.split('\n').map(x=>'   '+x.slice(0,300)).join('\n')+'\n   '+JSON.stringify(r.f.log).slice(0,900))}}}));
console.log(`${res.length-bad}/${res.length} passed in ${Math.round((Date.now()-t0)/1000)} s`);process.exit(bad?1:0);
