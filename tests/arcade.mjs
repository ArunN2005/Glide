// The ready-made game moves against small copies of the games Glide used to lose. No AI: the program is given. Usage: node tests/arcade.mjs [filter]
import fs from 'node:fs';import os from 'node:os';import path from 'node:path';import {all} from './rig.mjs';
const prog=(name,js)=>{const f=path.join(os.tmpdir(),`glide-prog-${name}.js`);fs.writeFileSync(f,js);return f};
const game=(mode,js)=>({page:'arcade.html?'+mode,args:['--run','win the game on this page'],secs:120,env:{GLIDE_PROGRAM:prog(mode,js)},script:{live:['play win the game','done The game is over.'],plan:['YES game over'],check:[.95],risky:[.05]}});
const T=[
 ['number memory',game('number','clickText("Start");done("rounds "+rememberNumber({box:[0,100,1000,620],rounds:7}))'),r=>{const n=r.log.filter(x=>x[0]==='number');return n.length===7&&n.every(x=>x[1][1])||JSON.stringify(n)}],
 ['verbal memory',game('verbal','done("words "+seenOrNew({box:[0,130,1000,480],rounds:40}))'),r=>r.l.verbal>=29||'score '+r.l.verbal+' of 30'],
 ['moles',game('moles','clickText("Start");sleep(500);done("hits "+whack({box:[150,80,850,760],ms:21000,avoid:"red"}))'),r=>r.l.moles?.[0]>=15&&r.l.moles[1]===0||JSON.stringify(r.l.moles)+' of 18'],
];
await all(T,process.argv[2]);
