import http from 'node:http';import fs from 'node:fs';import path from 'node:path';import {fileURLToPath} from 'node:url';
const dir=path.dirname(fileURLToPath(import.meta.url));
export const log=[];
export const start=(port=8791)=>new Promise(r=>{const s=http.createServer((q,a)=>{
  if(q.url==='/log'){let b='';q.on('data',c=>b+=c).on('end',()=>{log.push(JSON.parse(b));a.end()});return}
  const f=path.join(dir,path.basename(new URL(q.url,'http://x').pathname)||'catalog.html');
  if(!/\.html$/.test(f)||!fs.existsSync(f)){a.statusCode=404;return a.end()}
  a.setHeader('content-type','text/html; charset=utf-8');a.end(fs.readFileSync(f))}).listen(port,'127.0.0.1',()=>r(s))});
