// People talking while a task runs: real app, real browser, fake AI and made-up sentences. Usage: node tests/voice.mjs [filter]
import {all,wav} from './rig.mjs';
const play='play Dark season 1 episode 3',steps=['click "Dark (2017)"',{lines:'click "Episode 3"\ndone Dark season 1 episode 3 is playing.',after:5200}],yes=[.95],risky=[.05];
const voice=(say,gaps,script,extra={})=>({page:'films.html',script:{say,risky,check:yes,live:steps,http:[{dead:true}],...script},args:['--voice',wav(gaps)],secs:45,...extra});
const forgotten=(r,...words)=>{const all=r.o+JSON.stringify(r.f.log.filter(x=>x.kind!=='heard'));const w=words.find(w=>all.includes(w));return w?`"${w}" was passed on or written down`:true};
const T=[
 ['side talk: the task goes on',voice([play,'I think it is going to rain','open the door'],[300,1500,800]),r=>r.l.play!=='Dark S1 E3'?'not playing':(r.o.match(/forgotten/g)||[]).length!==2?'should ignore both':forgotten(r,'going to rain','open the door')],
 ['stop, alone',voice([play,'stop'],[300,1800]),r=>r.l.play?'it went on':/= STOPPED Stopped/.test(r.o)||'did not stop'],
 ["stop is seen before the sentence ends",voice([play,'stop'],[300,1800],{interim:true}),r=>r.l.play?'it went on':/= STOPPED Stopped/.test(r.o)||'did not stop'],
 ["I'll stop by later",voice([play,"I'll stop by later"],[300,1500]),r=>r.l.play==='Dark S1 E3'&&forgotten(r,'stop by later')],
 ['a change half way',voice([play,'no, play From season 2 episode 2 instead'],[300,1500],{live:[{lines:'click "Dark (2017)"',after:4600},'click "From (2022)"\nclick "Season 2"\nclick "Episode 2"\ndone From season 2 episode 2 is playing.']}),r=>r.l.play!=='From S2 E2'?'playing '+r.l.play:r.l.show==='Dark'?'the old request was still carried out':r.f.of('live').some(x=>/USER: no, play From season 2/.test(x.text))||'the change was not passed on'],
 ['unsure: asked once, no: goes on',voice([play,'close the window'],[300,1500],{meant:[.1]}),r=>r.l.play!=='Dark S1 E3'?'not playing':r.f.log.filter(x=>x.which?.includes('busy with')).length!==1?'should ask once':!/not for Glide/.test(r.o)?'should forget it':r.f.of('live').some(x=>/close the window/.test(x.text))?'passed on':true],
 ['unsure and nobody answers: goes on',voice([play,'the traffic is terrible today'],[300,1500],{meant:[null]}),r=>r.l.play==='Dark S1 E3'&&!r.f.of('live').some(x=>/traffic/.test(x.text))],
 ['a password said in the room',voice([play,'the wifi password is Tiger4821'],[300,1500]),r=>r.l.play==='Dark S1 E3'&&!r.f.log.some(x=>x.which?.includes('busy with'))&&forgotten(r,'Tiger4821')],
 ['half a sentence, then stop',voice([play,'the thing about the','stop'],[300,1500,800]),r=>r.l.play?'it went on':/= STOPPED Stopped/.test(r.o)||'did not stop'],
 ["somebody's half sentence is not joined to a request",voice(['she went to the','click Dark (2017)'],[300,800]),r=>r.l.show==='Dark'&&r.f.of('live').length===0&&forgotten(r,'she went')],
 ['a correction is not glued to a name that sounds unfinished',voice(['open the show From','no, click Silo (2023)'],[300,800]),r=>r.l.show==='Silo'&&r.f.of('live').length===0],
 ['a pause in mid-sentence',voice(['open the page about','Dark'],[300,700],{live:['click "Dark (2017)"\ndone The page about Dark is open.']}),r=>r.l.show!=='Dark'?'not open':r.f.of('live')[0].text.includes('open the page about Dark')||'not joined'],
 ['side talk while idle: nothing happens',voice(['how are you','bring me some water'],[300,900]),r=>r.f.of('live').length===0&&!r.l.show&&/nothing was asked/.test(r.o)&&forgotten(r,'how are you','some water')],
 ['unclear while idle: nothing is started',voice(['the traffic is terrible today'],[300],{meant:[.3]}),r=>r.f.of('live').length===0&&/nothing was asked/.test(r.o)],
 ['simple requests need no AI',voice(['Click Dark (2017).','scroll down please'],[300,1500],{meant:[.9]}),r=>r.l.show!=='Dark'?'not open':r.f.of('live').length===0||'asked the AI'],
 ['speech line fails: the slower way',voice([play],[300],{earsDrop:true,file:[play]}),r=>r.l.play==='Dark S1 E3'],
];
await all(T,process.argv[2]);
