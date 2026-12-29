using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Jint;
using Jint.Runtime;

namespace Glide;

/// <summary>
/// Runs a small program the model wrote for one game or repetitive job, on this PC and at full speed, so reactions take milliseconds instead of a model round trip.
/// The sandbox knows nothing but the functions below: no files, no network, no other window. Clicks are limited to the area it was given and avoid anything that sends, buys or deletes.
/// </summary>
sealed class Player(Eyes eyes, Native.RECT area, IntPtr window, Func<string, byte[], CancellationToken, Task<string>> ask, Action<string> status)
{
    public const string Guide = """
        You write short JavaScript programs that play a game or do a fast repetitive job on the user's screen. The program runs locally in a sandbox, thousands of steps a second; you are asked again only after it ends. Positions are 0-1000 across and 0-1000 down the game area (decimals allowed).
        Functions. All are synchronous: no async, no await, no DOM, no imports.
        SEE  color(x,y) -> "red" "green" "blue" "white" "black" "gray" "yellow" "orange" "purple" "cyan" "pink" "brown" "magenta": the everyday name of the colour there right now, very fast. Prefer it to exact hex values, shades are never what you expect.
             hex(x,y) -> "#rrggbb"
             blobs(colour,{min:60,box:[x1,y1,x2,y2],tol:30}) -> [{x,y,w,h,n,color,name}] connected areas of that colour, biggest first. colour is a name ("green") or "#rrggbb". x,y = centre, w,h in 0-1000 units, n = pixels
             objects({min:60,box,tol:40}) -> the same for everything that stands out from the background
             mark(); changed({min:60,box}) -> blobs that differ from the picture at the last mark()
             texts() -> [{t,x,y,w,h,role}] all readable text and controls with positions, about 40 ms. find("part of a text") -> the first of those containing it, ignoring case, or null. page() -> all text as one string
             read({box}) -> [{t,x,y,w,h}] lines of text read from the pixels themselves, about 50 ms, always up to date. Use it for anything that changes while playing (numbers, words, levels, scores), because texts() and page() can lag a second behind and miss text in canvases. number({box}) -> the longest whole number shown there as a string, or null; keep the box free of other text
             ask("question about the picture") -> short text from a vision model, about 1 s. Only for what nothing else can read
        READY-MADE MOVES, tested and fast. When one fits, use it instead of writing your own loop; the program is then only a few lines:
             react({x,y,go:"green",rounds:5}) reaction tests: starts each round with a click, waits for the go colour at x,y, clicks at once. Returns rounds done
             targets({box,count:30,ms:60000}) things to hit that appear or move: clicks each one inside box as soon as it shows and learns to ignore what never goes away. box must cover the whole play area but no header or adverts. Returns hits. If the game starts by clicking the first target, that is handled too
             repeatAfter({box,start:()=>clickText("Start"),rounds:8}) whole memory game where places light up and must be clicked back, one after another or all at once: does start(), then watches and repeats round after round. box covers the board. Returns rounds done. Do nothing slow between start and watching
             flashes({box,quiet:1000,first:6000}) one round of that: watches box and returns [{x,y,w,h}] of every place that lit up, in order, once nothing has lit up for quiet ms. Start the round first, call it at once. Then click them back in that order with sleep(60) between
             grid({box}) -> [{x,y,w,h,color,name}] equal-sized tiles in reading order, for boards and puzzles
             rememberNumber({box,rounds:10,next:"next"}) number memory: reads the number while it is shown, several times over, waits until it is hidden, clicks the field, types it, presses Enter, then the next button. box covers the place of the number. The first number must be about to appear or on screen. Returns rounds done
             seenOrNew({box,seen:"seen",fresh:"new",rounds:60}) verbal memory: one word at a time, press one button if it was shown before and the other if not. box covers the word but not the buttons and not the score. Returns words answered
             whack({box,ms:30000,avoid:"red"}) moles and other things that pop up out of holes, on any background: call it while nothing is up yet or right after the start. Hits everything new inside box at once. only:"brown" or avoid:"red" (colour names) when some must not be hit. Returns hits
             typed(text,60) types a long text at 60 characters a second, for typing tests. 60 is safe, 120 is very fast. Get the text with passage(), which returns the whole longest paragraph on screen even when it spans several lines: click into it, then typed(passage(),90)
        ACT  click(x,y) rightClick(x,y) move(x,y) down(x,y) up(x,y) drag(x1,y1,x2,y2,ms) path([[x,y],...],ms)
             clickText("Start") clicks the control or text containing that, returns true if found
             key("space") key("left") hold("right",ms) keyDown("w") keyUp("w") type("text") (real key presses, \n is Enter)
        TIME waitFor(()=>condition, ms) -> the truthy result or false, checks about 1000 times a second. sleep(ms). now() -> ms
        END  log(value) keeps a note for you. done("result with the score") only when the goal is really met. fail("why") otherwise
        How to write it well:
        - Never name a variable or function like one of the functions above (no const blobs, color, find, path).
        - First handle the state shown now. A screen that says "click to start" or has a start button needs one click, and only then does the first round begin with a different look. Then loop. The same general loop must handle every round and level: read the state each time round, never assume it.
        - Waiting for a signal: remember the colour before it, then waitFor(()=>color(x,y)==="green",15000) at a point well inside the area, act at once. Do not act on the waiting colour. After acting wait until the state changed: waitFor(()=>color(x,y)!=="green",3000).
        - A number or word is shown, then hidden, then asked for: read it while shown (keep the longest reading seen), waitFor it to be gone, sleep(150), type it, key("enter"), then waitFor("next" or the next item) and press the button if there is one. Do not type while it is still shown.
        - "Seen before or new" games: keep a Set of what was shown, compare each new item, click the matching button, then wait until the item changes.
        - Memory games: watch and record while it is shown (mark/changed/blobs/texts in a loop with waitFor), then wait until input is possible, then repeat it. Sort what you read by position (y, then x).
        - Words, numbers and scores that change: read({box}) or number({box}), in a box around them, not from colours. To type an answer click the field first if there is one.
        - Know the end: stop when text such as "game over", "score", "try again", "save" or the final result appears, or the goal's level or number of rounds is reached. Put a limit of 80 seconds on the main loop.
        - log() what you see when something is unexpected, for example log(texts().slice(0,30).map(o=>o.t)).
        - Never write code that sends messages, buys, deletes, signs in, opens adverts or leaves the page.
        Reply with ONE JavaScript code block and nothing else.
        """;
    static readonly Regex risky = new(@"\b(buy|pay|purchase|checkout|place order|donate|send|post|publish|delete|remove|erase|transfer|subscribe|sign ?out|log ?out|install|uninstall|allow|grant|deactivate)\b", RegexOptions.IgnoreCase);
    const string Prelude = """
        const _P=JSON.parse,_b=b=>!b||Array.isArray(b)?b:'x1' in b?[b.x1,b.y1,b.x2,b.y2]:'w' in b?[b.x,b.y,b.x+b.w,b.y+b.h]:'left' in b?[b.left,b.top,b.right,b.bottom]:undefined,_o=o=>JSON.stringify(Array.isArray(o)?{box:o}:{...(o||{}),...(o&&o.box?{box:_b(o.box)}:{})});
        const blobs=(c,o)=>_P(_blobs(String(c),_o(o))),objects=o=>_P(_objects(_o(o))),changed=o=>_P(_changed(_o(o))),texts=()=>_P(_texts());
        const waitFor=(f,ms=5000)=>{const t=now();for(;;){const r=f();if(r)return r;if(now()-t>ms)return false;_tick()}};
        const read=o=>_P(_read(_o(o))),number=o=>{const m=read(o).map(l=>l.t.replace(/[oO]/g,'0').replace(/[lI|]/g,'1').replace(/[\s,.]/g,'')).filter(s=>/^\d+$/.test(s)).sort((a,b)=>b.length-a.length);if(m[0])return m[0];const s=_short(_o(o)).replace(/[oO]/g,'0').replace(/[lI|]/g,'1');return /^\d+$/.test(s)?s:null};
        const _in=(l,s)=>l.filter(o=>o.t.toLowerCase().includes(String(s).toLowerCase())).sort((a,b)=>a.t.length-b.t.length)[0]||null;const find=s=>_in(read(),s)||_in(texts(),s);
        const clickText=s=>{const o=find(s);if(!o)return false;click(o.x,o.y);return true};
        const _near=(a,b,d=18)=>Math.abs(a.x-b.x)<d&&Math.abs(a.y-b.y)<d;
        const react=({x=500,y=400,go='green',rounds=5,ms=80000}={})=>{let n=0,bad=0,t=now();while(n<rounds&&now()-t<ms&&bad<4){if(color(x,y)===go){click(x,y);n++;waitFor(()=>color(x,y)!==go,1500);sleep(500);continue}
          const rest=color(x,y);click(x,y);waitFor(()=>color(x,y)!==rest,900);const hit=waitFor(()=>color(x,y)===go,12000);if(hit){click(x,y);n++;waitFor(()=>color(x,y)!==go,1500);log('round '+n+' done');if(n<rounds)sleep(700)}else{bad++;log('no '+go+' seen, now '+color(x,y))}}return n};
        const targets=({box=[0,0,1000,1000],count=30,ms=60000,min=120}={})=>{let hits=0,t=now(),idle=now();const still=[],sizes=[];const see=()=>objects({box,min}).filter(b=>{const q=b.w*_W/(b.h*_H);return q>.4&&q<2.5&&b.w<300&&b.h<450&&b.x<985}).filter(b=>!still.some(s=>_near(s,b,12)&&Math.abs(s.n-b.n)<s.n*.35));
          while(hits<count&&now()-t<ms){const c=see();if(!c.length){if(now()-idle>2500)break;_tick();continue}const b=c[0];const mid=sizes.length>2?[...sizes].sort((p,q)=>p-q)[sizes.length>>1]:0;if(b.n<mid*.5&&now()-idle<600){_tick();continue}click(b.x,b.y);const gone=waitFor(()=>!objects({box,min}).some(o=>o.w<300&&Math.abs(o.x-b.x)<Math.max(8,o.w*.45)&&Math.abs(o.y-b.y)<Math.max(12,o.h*.45)),400);if(gone){sleep(30);hits++;sizes.push(b.n);idle=now()}else still.push(b)}return hits};
        const flashes=({box=[0,0,1000,1000],quiet=1000,first=6000,min=250,ms=70000,lit=null}={})=>{
          const seen=()=>(lit?blobs(lit.name,{box,min:Math.max(min,lit.n*.22)}):changed({box,min,tol:32})).filter(b=>b.w<500&&b.h<700);
          if(lit)waitFor(()=>!seen().length,1800);else{let s0=now(),calm=now();mark();while(now()-calm<90&&now()-s0<700){if(changed({box,min:150}).length){mark();calm=now()}else _tick()}}
          const q=[];let on=[],t=now(),last=now();
          while(now()-t<ms){const c=seen();let fresh=false;for(const b of c)if(!on.some(o=>_near(o,b,Math.max(12,b.w/3)))){fresh=true;q.push({x:b.x,y:b.y,w:b.w,h:b.h,n:b.n,color:b.name})}
            for(const b of c){const m=q.findLast(o=>_near(o,b,Math.max(12,b.w/3)));if(m&&b.n>m.n){m.n=b.n;m.x=b.x;m.y=b.y;m.color=b.name}}
            if(fresh||c.length<on.length)last=now();on=c;if(q.length?now()-last>quiet:now()-t>first)break;_tick()}
          if(q.length)waitFor(()=>!seen().some(b=>q.some(o=>_near(o,b,Math.max(12,b.w/3)))),2500);
          const big=Math.max(0,...q.map(b=>b.n));return q.filter(b=>b.n>big*.45)};
        const repeatAfter=({box,start,rounds=10,quiet=900,gap=70}={})=>{let n=0,lit=null;if(start)start();while(n<rounds){const q=flashes({box,quiet,first:5000,lit});if(!q.length)break;if(!lit)lit={name:q[0].color,n:q[0].n};for(const p of q){click(p.x,p.y);sleep(gap)}n++;log('round '+n+': '+q.length+' places, lit '+q[0].color);sleep(150)}return n};
        const grid=({box=[0,0,1000,1000],min=300}={})=>{const o=objects({box,min,tol:14});if(!o.length)return[];const m=o.map(b=>b.n).sort((a,b)=>a-b)[o.length>>1];const g=o.filter(b=>b.n>m*.5&&b.n<m*2);const h=g[0]?g[0].h:1;return g.sort((a,b)=>Math.abs(a.y-b.y)>h*.5?a.y-b.y:a.x-b.x)};
        const _within=(o,b)=>o.x>=b[0]&&o.x<=b[2]&&o.y>=b[1]&&o.y<=b[3],_all=[0,0,1000,1000];
        const _see=box=>{const b=_b(box)||_all,r=read({box:b});return r.length?r:texts().filter(o=>_within(o,b)&&!/button|edit|link|document/.test(o.role))};
        const _digits=box=>{const m=_see(box).map(l=>l.t.replace(/[oO]/g,'0').replace(/[lI|]/g,'1').replace(/[\s,.]/g,'')).filter(s=>/^\d+$/.test(s)).sort((a,b)=>b.length-a.length);return m[0]||number({box:_b(box)||_all})};
        const _field=()=>texts().find(o=>o.role==='edit'&&o.y>0&&o.w>20);
        const rememberNumber=({box=[0,0,1000,800],rounds=10,next='next',ms=85000}={})=>{let n=0,t=now(),old='';while(n<rounds&&now()-t<ms){
          const votes={};let some=false,gone=0,w=now();while(now()-t<ms){const s=_digits(box);if(s&&s!==old){votes[s]=(votes[s]||0)+1;some=true;gone=0}else{if(!s)old='';if(some&&++gone>=2)break;if(!some&&now()-w>9000)return n}_tick()}
          const best=Object.entries(votes).sort((a,b)=>b[1]-a[1]||b[0].length-a[0].length)[0];if(!best)return n;const f=waitFor(()=>_field(),2500);if(f)click(f.x,f.y);sleep(60);type(best[0]);sleep(60);key('enter');n++;log('number '+best[0]);old=best[0];
          const go=waitFor(()=>find(next),2500);if(go)click(go.x,go.y)}return n};
        const _far=(a,b)=>{if(Math.abs(a.length-b.length)>2)return 9;let p=[...Array(b.length+1).keys()];for(let i=1;i<=a.length;i++){const q=[i];for(let j=1;j<=b.length;j++)q[j]=Math.min(p[j]+1,q[j-1]+1,p[j-1]+(a[i-1]===b[j-1]?0:1));p=q}return p[b.length]};
        const _word=s=>String(s).toLowerCase().replace(/[^\p{L}]/gu,'');
        const seenOrNew=({box=[0,0,1000,600],seen='seen',fresh='new',rounds=60,ms=85000}={})=>{const known=new Set(),b=_b(box)||_all,skip=[_word(seen),_word(fresh)];
          const at=s=>{const w=_word(s),l=texts().filter(o=>_word(o.t)===w);return l.find(o=>o.role==='button')||l[0]||find(s)};const S=at(seen),N=at(fresh);if(!S||!N){log('buttons not found');return 0}
          const look=()=>{const l=_see(b).map(o=>({w:_word(o.t),h:o.h,t:o.t})).filter(o=>o.w.length>1&&!skip.includes(o.w)&&!/\d/.test(o.t)&&!/\s/.test(o.t.trim())).sort((p,q)=>q.h-p.h);return l[0]?l[0].w:''};
          // The page's own text is spelt right where it can be read; the pixels are always up to date. So the pixels say when, the page says what.
          const exact=w=>{let best=w,d=3;for(const o of texts())if(_within(o,b)){const x=_word(o.t),k=x&&!skip.includes(x)?_far(x,w):9;if(k<d){d=k;best=x}}return best};
          let n=0,last='',t=now();while(n<rounds&&now()-t<ms){let w='';const ok=waitFor(()=>{const a=look();if(a&&a===w)return true;w=a;return false},4000);if(!ok)break;w=exact(w);const old=known.has(w);known.add(w);const p=old?S:N;click(p.x,p.y);n++;last=w;
            waitFor(()=>{const a=look();return a&&_far(a,w)>1},450);if(find('game over')||find('try again'))break}log(n+' words, '+known.size+' different');return n};
        const whack=({box=[0,0,1000,1000],ms=30000,min=150,only=null,avoid=null,count=999}={})=>{const b=_b(box)||_all;let hits=0,t=now(),quiet=now();const done=[];mark();
          while(hits<count&&now()-t<ms){const c=changed({box:b,min}).filter(o=>{const q=o.w*_W/(o.h*_H);return q>.25&&q<4&&o.w<420&&o.h<620&&!done.some(d=>now()-d.t<350&&_near(d,o,Math.max(16,o.w/2)))});
            const good=c.filter(o=>(!only||o.name===only||color(o.x,o.y)===only)&&(!avoid||(o.name!==avoid&&color(o.x,o.y)!==avoid&&blobs(avoid,{box:[o.x-o.w/2,o.y-o.h/2,o.x+o.w/2,o.y+o.h/2],min:Math.max(40,o.n*.18)}).length===0)));
            if(good.length){const o=good[0];click(o.x,o.y);hits++;done.push({x:o.x,y:o.y,t:now()});quiet=now();if(done.length>12)done.shift();continue}
            // What has been standing there for a while belongs to the board, for example a score or a hole left open.
            if(c.length===0)quiet=now();else if(now()-quiet>2500){mark();quiet=now()}_tick()}log(hits+' hits');return hits};
        const typed=(s,cps=60)=>{const n=Math.max(2,Math.round(cps/25));s=String(s);const t=now();for(let i=0;i<s.length;i+=n){type(s.slice(i,i+n));const ahead=(i+n)*1000/cps-(now()-t);if(ahead>1)sleep(ahead)}};
        const path=(p,ms=300)=>_path(JSON.stringify(p),ms),log=v=>_log(typeof v==='string'?v:JSON.stringify(v)),console={log:(...a)=>a.forEach(log)};
        """;
    sealed class Over(string why, bool ok) : Exception(why) { public readonly bool Ok = ok; }

    readonly StringBuilder notes = new(); List<Native.RECT> avoid = []; readonly Stopwatch clock = Stopwatch.StartNew(); Frame view = null!; long seen, fieldAt = -9999; int clicks; bool pressed; readonly HashSet<ushort> held = [];
    public string Log => notes.ToString().TrimEnd(); public int Clicks => clicks;

    double PX(double x) => area.L + Math.Clamp(x, 0, 1000) * (area.W - 1) / 1000; double PY(double y) => area.T + Math.Clamp(y, 0, 1000) * (area.H - 1) / 1000;
    double UX(double x) => Math.Round(x * 1000.0 / view.W, 2); double UY(double y) => Math.Round(y * 1000.0 / view.H, 2);
    void Look() { if (clock.ElapsedMilliseconds - seen < 6 && seen > 0) return; view.Grab(); seen = Math.Max(1, clock.ElapsedMilliseconds); }

    void Mine(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (Native.UserIdle < 250) throw new Over("the user took the mouse or keyboard", false);
        var f = Native.GetForegroundWindow(); if (f != window && Native.Pid(f) != Native.Pid(window) && Native.Pid(f) != Native.Me) throw new Over("another window came to the front", false);
    }
    void Safe(double px, double py) { foreach (var r in avoid) if (px >= r.L && px <= r.R && py >= r.T && py <= r.B) throw new Over("the program tried to press a button that sends, buys or deletes, so it was stopped", false); }

    string Pack(List<Frame.Blob> b) => JsonSerializer.Serialize(b.Select(v => new { x = UX(v.X), y = UY(v.Y), w = UX(v.W), h = UY(v.H), n = v.N, color = Frame.Hex(v.Color), name = Frame.Name(v.Color) }));
    (int L, int T, int R, int B, int Tol, int Min) Opt(string json, int tol)
    {
        using var d = JsonDocument.Parse(json); var o = d.RootElement; int l = 0, t = 0, r = view.W, b = view.H, min = 60;
        if (o.TryGetProperty("tol", out var v) && v.TryGetDouble(out var n)) tol = (int)n; if (o.TryGetProperty("min", out v) && v.TryGetDouble(out n)) min = (int)n;
        if (o.TryGetProperty("box", out v) && v.ValueKind == JsonValueKind.Array && v.GetArrayLength() == 4) { var a = v.EnumerateArray().Select(e => e.GetDouble()).ToArray(); l = (int)(a[0] * view.W / 1000); t = (int)(a[1] * view.H / 1000); r = (int)(a[2] * view.W / 1000); b = (int)(a[3] * view.H / 1000); }
        return (l, t, r, b, tol, min);
    }
    string Texts()
    {
        var s = eyes.Look(window); if (s.Secret) throw new Over(Sensitive.Why, false); Mark(s);
        return JsonSerializer.Serialize(eyes.Labels(window).Where(n => n.R.L < area.R && n.R.R > area.L && n.R.T < area.B && n.R.B > area.T).Take(400).Select(n => new { t = Private.Clean(n.Name), x = Math.Round((n.Center.X - area.L) * 1000.0 / area.W, 1), y = Math.Round((n.Center.Y - area.T) * 1000.0 / area.H, 1), w = Math.Round(n.R.W * 1000.0 / area.W, 1), h = Math.Round(n.R.H * 1000.0 / area.H, 1), role = n.Role }));
    }
    void Mark(Snap s) => avoid = s.Nodes.Where(n => n.Interactive && !n.Off && risky.IsMatch(n.Name) && n.R.W * (long)n.R.H < (long)area.W * area.H / 6).Select(n => n.R).ToList();
    ushort[] Keys(string k) => Native.ParseCombo(k switch { "ArrowLeft" => "left", "ArrowRight" => "right", "ArrowUp" => "up", "ArrowDown" => "down", " " => "space", _ => k }) is { } v && !v.Contains((ushort)0x5B) && !(v.Contains((ushort)0x12) && v.Length > 1) && !(v.Contains((ushort)0x11) && v.Any(c => c is 'W' or 'T' or 'N' or 'L' or 'Q')) ? v : throw new Over($"key \"{k}\" is not allowed here", false);

    public (bool Ok, bool Broken, string Text) Run(string code, int seconds, CancellationToken ct)
    {
        view = new Frame(area); Mark(eyes.Look(window)); Native.timeBeginPeriod(1);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct); limit.CancelAfter(seconds * 1000); var stop = limit.Token;
        void Nap(double ms) { var until = clock.Elapsed.TotalMilliseconds + Math.Clamp(ms, 0, 20000); while (true) { double left = until - clock.Elapsed.TotalMilliseconds; if (left <= 0) return; Mine(stop); if (left > 2) Thread.Sleep((int)Math.Min(left - 1, 25)); else Thread.SpinWait(60); } }
        try
        {
            using var js = new Engine(o => o.CancellationToken(stop).LimitRecursion(200));
            js.SetValue("click", new Action<double, double>((x, y) => { Mine(stop); Safe(PX(x), PY(y)); Native.Snap(PX(x), PY(y)); clicks++; }));
            js.SetValue("rightClick", new Action<double, double>((x, y) => { Mine(stop); Safe(PX(x), PY(y)); Native.Snap(PX(x), PY(y), true); clicks++; }));
            js.SetValue("move", new Action<double, double>((x, y) => { Mine(stop); Native.Glide(PX(x), PY(y)); }));
            js.SetValue("down", new Action<double, double>((x, y) => { Mine(stop); Safe(PX(x), PY(y)); Native.Glide(PX(x), PY(y)); Native.Button(true); pressed = true; }));
            js.SetValue("up", new Action<double, double>((x, y) => { Native.Glide(PX(x), PY(y)); Native.Button(false); pressed = false; }));
            void Trail((double X, double Y)[] p, double ms) { Mine(stop); if (p.Length == 0) return; Safe(PX(p[0].X), PY(p[0].Y)); Native.Glide(PX(p[0].X), PY(p[0].Y)); Nap(8); Native.Button(true); pressed = true; int n = Math.Max(p.Length, (int)(ms / 6)); for (int i = 1; i <= n; i++) { double at = i * (p.Length - 1.0) / n; int j = Math.Min((int)at, p.Length - 2); if (j >= 0) { double f = at - j; Native.Glide(PX(p[j].X + (p[j + 1].X - p[j].X) * f), PY(p[j].Y + (p[j + 1].Y - p[j].Y) * f)); } Nap(ms / n); } Nap(8); Native.Button(false); pressed = false; }
            js.SetValue("drag", new Action<double, double, double, double, double>((a, b, c, d, ms) => Trail([(a, b), (c, d)], double.IsNaN(ms) || ms <= 0 ? 200 : ms)));
            js.SetValue("_path", new Action<string, double>((p, ms) => Trail(JsonSerializer.Deserialize<double[][]>(p)!.Where(v => v.Length > 1).Select(v => (v[0], v[1])).ToArray(), ms)));
            js.SetValue("key", new Action<string>(k => { Mine(stop); Native.Combo(Keys(k)); }));
            js.SetValue("keyDown", new Action<string>(k => { Mine(stop); foreach (var v in Keys(k)) { Native.Hold(v, true); held.Add(v); } }));
            js.SetValue("keyUp", new Action<string>(k => { foreach (var v in Keys(k)) { Native.Hold(v, false); held.Remove(v); } }));
            js.SetValue("hold", new Action<string, double>((k, ms) => { Mine(stop); var v = Keys(k); foreach (var c in v) { Native.Hold(c, true); held.Add(c); } Nap(ms); foreach (var c in v) { Native.Hold(c, false); held.Remove(c); } }));
            js.SetValue("type", new Action<string>(t => { Mine(stop); if (clock.ElapsedMilliseconds - fieldAt > 2500) { fieldAt = clock.ElapsedMilliseconds; if (eyes.Focused() is { } f && Guard.SecretField(f)) throw new Over("that is a private field", false); } if (!Native.Text(t, false, false, stop).Result) throw new Over("typing was blocked", false); }));
            js.SetValue("hex", new Func<double, double, string>((x, y) => { stop.ThrowIfCancellationRequested(); return Frame.Hex(view.Fresh((int)(x * view.W / 1000), (int)(y * view.H / 1000))); }));
            js.SetValue("is", new Func<double, double, string, double, bool>((x, y, c, tol) => Frame.Far(view.Fresh((int)(x * view.W / 1000), (int)(y * view.H / 1000)), Frame.Parse(c)) <= (double.IsNaN(tol) || tol <= 0 ? 30 : tol)));
            js.SetValue("color", new Func<double, double, string>((x, y) => { stop.ThrowIfCancellationRequested(); return Frame.Name(view.Fresh((int)(x * view.W / 1000), (int)(y * view.H / 1000))); }));
            js.SetValue("_blobs", new Func<string, string, string>((c, o) => { Look(); var p = Opt(o, 30); if (Frame.AllNames.Contains(c.ToLowerInvariant())) return Pack(view.Called(c.ToLowerInvariant(), p.L, p.T, p.R, p.B, p.Min)); return Pack(view.Like(Frame.Parse(c), p.Tol, p.L, p.T, p.R, p.B, p.Min)); }));
            js.SetValue("_objects", new Func<string, string>(o => { Look(); var p = Opt(o, 40); return Pack(view.Unlike(view.Ground(p.L, p.T, p.R, p.B), p.Tol, p.L, p.T, p.R, p.B, p.Min)); }));
            js.SetValue("mark", new Action(() => { seen = 0; Look(); view.Remember(); }));
            js.SetValue("_changed", new Func<string, string>(o => { Look(); var p = Opt(o, 30); return Pack(view.Changed(p.Tol, p.L, p.T, p.R, p.B, p.Min)); }));
            js.SetValue("_texts", new Func<string>(() => { stop.ThrowIfCancellationRequested(); return Texts(); }));
            js.SetValue("page", new Func<string>(() => Private.Clean(eyes.Text(window, 6000))));
            js.SetValue("_read", new Func<string, string>(o => { stop.ThrowIfCancellationRequested(); seen = 0; Look(); var p = Opt(o, 0); return JsonSerializer.Serialize(Ocr.Read(view, p.L, p.T, p.R, p.B).Select(n => new { t = Private.Clean(n.Text), x = UX(n.X), y = UY(n.Y), w = UX(n.W), h = UY(n.H) })); }));
            js.SetValue("_short", new Func<string, string>(o => { seen = 0; Look(); var p = Opt(o, 0); return Ocr.Short(view, p.L, p.T, p.R, p.B); }));
            js.SetValue("passage", new Func<string>(() => Private.Clean(eyes.Passage(window))));
            js.SetValue("ask", new Func<string, string>(q => { Mine(stop); if (eyes.Look(window).Secret) throw new Over(Sensitive.Why, false); seen = 0; Look(); view.Hide(eyes.Private(window)); seen = 0; return ask(q, view.Jpeg(900), stop).GetAwaiter().GetResult(); }));
            js.SetValue("now", new Func<double>(() => clock.Elapsed.TotalMilliseconds)); js.SetValue("sleep", new Action<double>(Nap)); js.SetValue("_tick", new Action(() => { stop.ThrowIfCancellationRequested(); if (Native.UserIdle < 250) Mine(stop); Thread.Sleep(0); Thread.SpinWait(200); }));
            js.SetValue("_log", new Action<string>(t => { if (notes.Length < 3000) notes.AppendLine(Eyes.Clip(t ?? "null", 220)); }));
            js.SetValue("done", new Action<string>(t => throw new Over(t ?? "Done.", true))); js.SetValue("fail", new Action<string>(t => throw new Over(t ?? "failed", false)));
            js.SetValue("_W", (double)area.W); js.SetValue("_H", (double)area.H); js.Execute(Prelude); js.Execute("(function(){\n" + code + "\n})()"); return (true, false, "the program ran to its end");
        }
        catch (Exception e) when (Find<Over>(e) is { } o) { return (o.Ok, false, o.Message); }
        catch (Exception e) when (ct.IsCancellationRequested) { throw new OperationCanceledException(e.Message, ct); }
        catch (Exception e) when (e is ExecutionCanceledException or OperationCanceledException || stop.IsCancellationRequested) { return (false, false, $"the program was still running after {seconds} seconds and was stopped"); }
        catch (Exception e) when (e is JavaScriptException or JintException or Acornima.ParseErrorException or RecursionDepthOverflowException or JsonException or ArgumentException or AggregateException) { return (false, true, "error: " + Eyes.Clip(e.Message, 300) + (e is JavaScriptException j ? $" (line {j.Location.Start.Line})" : "")); }
        finally { if (pressed) Native.Button(false); foreach (var k in held.ToArray()) Native.Hold(k, false); held.Clear(); pressed = false; Native.timeEndPeriod(1); view.Dispose(); }
    }
    static T? Find<T>(Exception? e) where T : Exception { for (; e != null; e = e.InnerException) if (e is T t) return t; return null; }
    /// <summary>What the eye would notice first, worked out locally, so the program can be written even by a model that cannot see.</summary>
    public static string Scene(Native.RECT area)
    {
        using var f = new Frame(area); f.Grab(); var bg = f.Ground(0, 0, f.W, f.H); var l = f.Unlike(bg, 40, 0, 0, f.W, f.H, f.W * f.H / 4000).Take(24);
        return $"background {Frame.Name(bg)} {Frame.Hex(bg)}, area {f.W}x{f.H} pixels\n" + string.Join('\n', l.Select(b => $"{Frame.Name(b.Color)} {Frame.Hex(b.Color)} shape centred at {b.X * 1000 / f.W:0},{b.Y * 1000 / f.H:0} size {b.W * 1000 / f.W}x{b.H * 1000 / f.H}"));
    }
    public static string Code(string reply) { var m = Regex.Match(reply, @"```(?:javascript|js)?\s*\n([\s\S]*?)```"); return (m.Success ? m.Groups[1].Value : Regex.Replace(reply, @"^```\w*|```$", "")).Trim(); }
}
