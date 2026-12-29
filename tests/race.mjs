// Latency race: warm HTTP streaming vs a persistent Live socket. Synthetic screens only.
const KEY=process.env.GEMINI_API_KEY;
const SYS=`You operate a Windows PC. SCREEN lists controls as: id role "name" state. Answer with action lines, one per line:
open <app> | go <url> | click <id> | type <id> <text> | enter | key <combo> | scroll <id> down | wait <what> | done <answer>
Batch every step you can predict from this screen, then stop.`;
const film=(q)=>`GOAL: find the film ${q} and open it\nwindow msedge "Northwind Films"\n`+Array.from({length:59},(_,i)=>`${i+1} link "Category ${i+1}"`).join('\n')+'\n60 button "Search"\n61 combobox "" collapsed\n62 edit "Email newsletter"\n63 button "Subscribe"\n64 button "Sign in"\n';
const Q=['Solaris','Stalker','Ran','Alien','Heat','Tenet','Dune','Akira'];
const med=a=>{a=[...a].sort((x,y)=>x-y);return Math.round(a[a.length>>1])};
async function http(model){
  const T=[],bad=[];
  for(const q of Q){const t=performance.now();let out='',first;
    const r=await fetch(`https://generativelanguage.googleapis.com/v1beta/models/${model}:streamGenerateContent?alt=sse`,{method:'POST',signal:AbortSignal.timeout(20000),headers:{'x-goog-api-key':KEY,'content-type':'application/json'},body:JSON.stringify({systemInstruction:{parts:[{text:SYS}]},contents:[{role:'user',parts:[{text:film(q)}]}],generationConfig:{temperature:0,maxOutputTokens:200,thinkingConfig:{thinkingLevel:'minimal'}}})}).catch(e=>({ok:false,status:e.name}));
    if(!r.ok){bad.push(r.status);continue}
    for await(const c of r.body){const s=Buffer.from(c).toString();if(!first&&/"text"/.test(s))first=performance.now()-t;out+=s}
    T.push([first,performance.now()-t,[...out.matchAll(/"text": "([^"]*)"/g)].map(m=>m[1]).join('')]);
    await new Promise(r=>setTimeout(r,2500))}
  console.log('http',model,'n',T.length,'first',T.length&&med(T.map(x=>x[0])),'full',T.length&&med(T.map(x=>x[1])),'max',Math.round(Math.max(...T.map(x=>x[1]))),bad.join(),T[1]?.[2]);
}
async function live(model,level){
  const ws=new WebSocket(`wss://generativelanguage.googleapis.com/ws/google.ai.generativelanguage.v1beta.GenerativeService.BidiGenerateContent?key=${KEY}`);ws.binaryType='arraybuffer';
  let on;const next=(ms=15000)=>new Promise((ok,no)=>{on=ok;setTimeout(()=>no(Error('timeout')),ms)});
  const q=[];ws.onmessage=e=>{const m=JSON.parse(typeof e.data==='string'?e.data:Buffer.from(e.data).toString());q.push(m);on?.()};
  ws.onclose=e=>{q.push({closed:e.code+' '+e.reason.slice(0,160)});on?.()};
  const get=async()=>{while(!q.length)await next();return q.shift()};
  await new Promise((r,j)=>{ws.onopen=r;ws.onerror=()=>j(Error('ws'))});
  const c0=performance.now();
  ws.send(JSON.stringify({setup:{model:'models/'+model,generationConfig:{responseModalities:['AUDIO'],temperature:0,...(level?{thinkingConfig:{thinkingLevel:level}}:{})},systemInstruction:{parts:[{text:SYS+'\nALWAYS answer by calling act with the lines. Never speak.'}]},tools:[{functionDeclarations:[{name:'act',behavior:'BLOCKING',description:'Run action lines',parameters:{type:'OBJECT',properties:{lines:{type:'STRING'}},required:['lines']}}]}]}}));
  let m=await get();if(!m.setupComplete){console.log('live',model,JSON.stringify(m).slice(0,250));return}
  const T=[];let sample;
  for(const s of Q){const t=performance.now();
    ws.send(JSON.stringify({clientContent:{turns:[{role:'user',parts:[{text:film(s)}]}],turnComplete:true}}));
    let call;while(!call){m=await get();if(m.closed){console.log('live',model,m.closed);return}call=m.toolCall?.functionCalls?.[0];if(m.serverContent?.turnComplete&&!call)break}
    if(call){T.push(performance.now()-t);sample=call.args.lines;ws.send(JSON.stringify({toolResponse:{functionResponses:[{id:call.id,name:'act',response:{ok:true}}]}}));
      const end=Date.now()+4000;while(Date.now()<end){m=await Promise.race([get(),new Promise(r=>setTimeout(()=>r({t:1}),1500))]);if(m.serverContent?.turnComplete||m.t)break}}
  }
  console.log('live',model,level||'','calls',T.length+'/'+Q.length,'p50',T.length&&med(T),'min',Math.round(Math.min(...T)),'max',Math.round(Math.max(...T)),JSON.stringify(sample));ws.close();
}
for(const j of process.argv.slice(2)){const [k,m,l]=j.split(':');try{await (k==='http'?http(m):live(m,l))}catch(e){console.log(j,String(e))}}
