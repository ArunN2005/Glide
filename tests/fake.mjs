// A small stand-in for the AI services, so the app can be tested without a key. It replays a script: normal, slow, broken, doubled, late and refused answers.
// Used by net.mjs, voice.mjs and faults.mjs. Glide only talks to it when GLIDE_TEST_SERVER names an address on this very PC, and never sends a real key there.
import http from 'node:http';import crypto from 'node:crypto';
const wait=ms=>new Promise(r=>setTimeout(r,ms));
/* script: {live:[...], http:[...], check:[...], say:[...], file:[...], sketch:[...]}. Each entry answers one request; the last one repeats.
   live / http entry: 'action lines' or {lines, after:ms, then:[raw messages], raw:[...], drop:true, dead:true, status, body, headers, cut:true, twice:true}
   check: number | null | {after}   say: what the microphone "heard", or {text, after, drop, interim} */
export async function fake(script={},port=0){
  const log=[],socks=new Set(),n={};let open=0,setups=0,first=Date.now();
  const next=k=>{const l=script[k]??[],i=n[k]=(n[k]??-1)+1;if(typeof l==='function')return l(i);return l.length?l[Math.min(i,l.length-1)]:undefined};
  const note=(kind,x)=>{log.push({t:Date.now()-first,kind,...x})};
  const srv=http.createServer(async(q,a)=>{
    const parts=[];for await(const c of q)parts.push(c);const raw=Buffer.concat(parts),url=q.url;let body={};try{body=JSON.parse(raw.toString())}catch{}
    const key=q.headers['x-goog-api-key']||(q.headers.authorization||'').replace('Bearer ','');
    if(key!=='test'){note('REAL KEY',{});a.statusCode=401;return a.end()}
    const send=async(e,ok)=>{e=typeof e==='object'&&e?e:{lines:e};if(e.after)await wait(e.after);if(e.drop){a.destroy();return}if(e.dead)return;a.setHeader('content-type','application/json');for(const[k,v]of Object.entries(e.headers||{}))a.setHeader(k,v);if(e.status){a.statusCode=e.status;return a.end(typeof e.body==='string'?e.body:JSON.stringify(e.body??{error:{code:e.status}}))}if(e.half){a.setHeader('content-length','4000');a.write('{"candidates":[{"content":');await wait(200);return a.destroy()}a.end(e.text??JSON.stringify(ok(e)))};
    if(url.endsWith('/decisions')){const e=next(body.input?.includes('The microphone heard')?'meant':body.input?.startsWith('REQUEST')?'check':body.input?.startsWith('WAITING')?'happened':'risky');note('decision',{which:body.input?.slice(0,60),input:body.input});if(e?.after)await wait(e.after);if(e===undefined||e===null){a.statusCode=503;return a.end()}if(e?.text)return a.end(e.text);return a.end(JSON.stringify({answers:{risky:{type:'noul',noul:e.p??e,confidence:.9}}}))}
    if(url.includes(':streamGenerateContent')){const e=next('sketch')??{pieces:[]};note('sketch',{url});if(e.status){a.statusCode=e.status;return a.end('{}')}a.setHeader('content-type','text/event-stream');a.flushHeaders();for(const p of e.pieces){if(typeof p==='number'){await wait(p);continue}a.write('data: '+(p.raw??JSON.stringify({candidates:[{content:{parts:[{text:p}]}}]}))+'\n\n')}if(e.hang)return;a.write('data: '+JSON.stringify({candidates:[{content:{parts:[]},finishReason:'STOP'}]})+'\n\n');return a.end()}
    if(url.includes(':generateContent')){const plan=(body.generationConfig?.maxOutputTokens??0)>5000,m=/models\/([^:]+)/.exec(url)[1];note(plan?'plan':'http',{model:m,bytes:raw.length,text:body.contents?.at(-1)?.parts?.[0]?.text,turns:body.contents?.length});return send(next(plan?'plan':'http')??'done All done.',e=>({candidates:[{content:{parts:[{text:e.lines}]},finishReason:e.cut?'MAX_TOKENS':'STOP'}]}))}
    if(url.includes('/interactions')){note('file',{model:body.model,store:body.store,bytes:raw.length});return send(next('file')??'',e=>({status:'completed',steps:[{type:'model_output',content:[{type:'text',text:e.lines}]}]}))}
    if(url.includes('/audio/transcriptions')){note('whisper',{model:/whisper-[\w-]+/.exec(raw.toString('latin1'))?.[0],bytes:raw.length});return send(next('whisper')??'',e=>({text:e.lines,segments:[{text:e.lines,avg_logprob:-.2,no_speech_prob:.01,compression_ratio:1.2}]}))}
    if(url.includes('/chat/completions')){note('groq',{model:body.model,bytes:raw.length,text:JSON.stringify(body.messages?.at(-1)?.content)});return send(next('groq')??'done All done.',e=>({choices:[{message:{content:e.lines},finish_reason:e.cut?'length':'stop'}]}))}
    if(url.includes('/models'))return a.end('{"data":[]}');
    a.statusCode=404;a.end();
  });
  // ---- WebSocket, just enough of RFC 6455 for this ----
  srv.on('upgrade',(q,s)=>{
    socks.add(s);open++;s.on('close',()=>{open--;socks.delete(s)});s.on('error',()=>{});
    if(q.headers['x-goog-api-key']!=='test'){note('REAL KEY',{});return s.destroy()}
    if(script.refuse){s.write('HTTP/1.1 503 Service Unavailable\r\n\r\n');return s.destroy()}
    s.write('HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: '+crypto.createHash('sha1').update(q.headers['sec-websocket-key']+'258EAFA5-E914-47DA-95CA-C5AB0DC85B11').digest('base64')+'\r\n\r\n');
    const frame=(op,b)=>{const h=b.length<126?Buffer.from([128|op,b.length]):b.length<65536?Buffer.from([128|op,126,b.length>>8,b.length&255]):Buffer.concat([Buffer.from([128|op,127,0,0,0,0]),Buffer.from([b.length>>>24,b.length>>16&255,b.length>>8&255,b.length&255])]);if(!s.destroyed)s.write(Buffer.concat([h,b]))};
    const out=m=>frame(1,Buffer.from(typeof m==='string'?m:JSON.stringify(m)));let buf=Buffer.alloc(0),msg=[],ears=false,calls=0,sound=0,dead=false;const id=++setups;
    const act=async e=>{e=typeof e==='object'&&e?e:{lines:e};if(e.after)await wait(e.after);if(e.drop)return s.destroy();if(e.close!==undefined){frame(8,Buffer.concat([Buffer.from([1011>>8,1011&255]),Buffer.from(e.close)]));return}if(e.dead){dead=true;return}
      for(const r of e.raw??[])out(r);if(e.part){const b=Buffer.from(JSON.stringify({toolCall:{functionCalls:[{id:'c'+id+'-'+(++calls),name:'act',args:{lines:e.lines}}]}}));const c=b.length>>1;const f=(op,fin,x)=>s.write(Buffer.concat([Buffer.from([(fin?128:0)|op,x.length]),x]));f(1,false,b.subarray(0,Math.min(c,120)));await wait(120);let i=Math.min(c,120);while(i<b.length){const x=b.subarray(i,i+120);i+=120;f(0,i>=b.length,x)}return}
      if(e.lines!==undefined){const call=()=>({id:'c'+id+'-'+(++calls),name:'act',args:{lines:e.lines}});out({toolCall:{functionCalls:e.twice?[call(),call()]:[call()]}});if(e.again)out({toolCall:{functionCalls:[call()]}})}for(const r of e.then??[]){if(typeof r==='number')await wait(r);else out(r)}};
    const got=async m=>{
      if(dead)return;if(m.setup){ears=/transcribe/.test(m.setup.model);note('setup',{model:m.setup.model,vocabulary:m.setup.inputAudioTranscription?.customVocabulary?.length,languages:m.setup.inputAudioTranscription?.languageCodes});if(script.setupError)return out(script.setupError);return out({setupComplete:{}})}
      if(ears){const r=m.realtimeInput||{};if(r.activityStart)sound=0;if(r.audio)sound+=r.audio.data.length*.75;if(r.activityStart&&script.earsDrop)return s.destroy();
        if(r.activityEnd){let e=next('say')??'';e=typeof e==='object'?e:{text:e};note('heard',{bytes:sound,words:e.text});if(e.drop)return s.destroy();if(e.interim)out({serverContent:{interimInputTranscription:{text:e.interim}}});if(e.after)await wait(e.after);if(e.dead)return;if(e.text)out({serverContent:{inputTranscription:{text:e.text}}});if(e.late){await wait(700);out({serverContent:{inputTranscription:{text:e.late}}});return}out({serverContent:{generationComplete:true}});out({serverContent:{turnComplete:true}})}
        else if(r.audio&&script.interim){const e=script.say?.[Math.min((n.say??-1)+1,script.say.length-1)];const t=e?.interim??e?.text??e;if(t&&sound>9000)out({serverContent:{interimInputTranscription:{text:t}}})}return}
      const res=m.toolResponse?.functionResponses,silent=res?.[0]?.scheduling==='SILENT',text=res?.[0]?.response?.result??m.clientContent?.turns?.[0]?.parts?.[0]?.text;if(m.realtimeInput)return;
      note('live',{socket:id,ids:res?.map(r=>r.id),silent,bytes:JSON.stringify(m).length,text});if(silent)return;await act(next('live')??'done All done.')};
    s.on('data',d=>{buf=Buffer.concat([buf,d]);for(;;){if(buf.length<2)return;const op=buf[0]&15,fin=buf[0]&128;let l=buf[1]&127,o=2;if(l===126){if(buf.length<4)return;l=buf.readUInt16BE(2);o=4}else if(l===127){if(buf.length<10)return;l=Number(buf.readBigUInt64BE(2));o=10}if(buf.length<o+4+l)return;const k=buf.subarray(o,o+4),b=Buffer.from(buf.subarray(o+4,o+4+l));for(let i=0;i<b.length;i++)b[i]^=k[i&3];buf=buf.subarray(o+4+l);if(op===8)return s.destroy();if(op===9){frame(10,b);continue}if(op===10)continue;msg.push(b);if(fin){const t=Buffer.concat(msg).toString();msg=[];let m;try{m=JSON.parse(t)}catch{continue}got(m)}}});
  });
  await new Promise(r=>srv.listen(port,'127.0.0.1',r));
  return {url:'http://127.0.0.1:'+srv.address().port,log,script,of:k=>log.filter(x=>x.kind===k),close:()=>{for(const s of socks)s.destroy();srv.closeAllConnections?.();srv.close()}};
}
