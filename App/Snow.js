// The field, settled snow and loose particles repaint independently.
// Geometry stays in CSS pixels relative to the panel at any DPI.
class PanelSnow {
  calm = matchMedia('(prefers-reduced-motion: reduce)');
  bits = [];
  tone = { flake:'#fff', drop:'rgba(0,0,0,.5)', fold:'rgba(120,130,145,.5)',
    body:[[0,'#fff'],[.6,'#f6f7f8'],[1,'#d9dde2']] };
  constructor(){
    const box=$('sheet');
    this.snow={box,kind:'snow',piles:[],wake:0};
    this.field={box,sister:this.snow,flakes:[]};
    this.out={box:$('spray')};
    for(const [event,handle] of [['pointermove','brush'],['pointerdown','poke']]){
      box.addEventListener(event,e=>{
        if(!this.enabled||this.moving||this.calm.matches)return;
        this[handle](this.snow,e);
        this.start();
      },{passive:true});
    }
    box.addEventListener('pointerleave',()=>this.snow.at=null);
    $('scroller').addEventListener('scroll',()=>this.update(),{passive:true});
    this.calm.addEventListener('change',()=>this.update(true));
    document.addEventListener('visibilitychange',()=>this.update());
    document.fonts.addEventListener('loadingdone',()=>this.update(true));
  }
  canvas(v,id,w,h){
    const c=$(id),k=Math.min(2,Math.max(1.5,devicePixelRatio));
    if(v.w===w&&v.h===h&&v.scale===k)return;
    v.w=w;v.h=h;v.scale=k;
    c.style.width=w+'px';c.style.height=h+'px';
    c.width=Math.ceil(w*k);c.height=Math.ceil(h*k);
    v.g=c.getContext('2d');v.g.scale(k,k);
  }
  update(force=false){
    cancelAnimationFrame(this.raf);this.raf=0;
    const root=document.documentElement;
    this.enabled=blackout()&&!root.classList.contains('popupHidden')&&!document.hidden;
    if(!this.enabled){this.bits=[];this.key=null;return}
    const v=this.snow,w=v.box.offsetWidth,h=$('scroller').offsetHeight;
    if(!w||!h)return;
    this.falling=root.classList.contains('snowfall');
    this.canvas(this.field,'flakes',w,h);
    // Old snow fades with the page it lay on; a resize would wipe it.
    if(!this.moving)this.canvas(v,'piles',w,h);
    this.canvas(this.out,'spray',w,Math.min(h+90,innerHeight));
    const f=this.field,count=Math.round(h/4);
    if(f.flakes.length>count)f.flakes.length=count;
    while(f.flakes.length<count)f.flakes.push({x:this.rnd()*w,y:this.rnd()*h,z:.35+this.rnd()**2*1.5,p:this.rnd()*6.3});
    if(!this.falling)f.g.clearRect(0,0,w,h);
    else this.drawField(0,0);
    if(this.calm.matches){this.bits=[];this.out.g.clearRect(0,0,w,this.out.h)}
    if(!this.moving){
      const targets=$('app').querySelectorAll('.actions .primary,.mini .actions .pill,[data-ledge]');
      const key=[screen,w,h,devicePixelRatio,...Array.from(targets,el=>{
        const r=this.spot(el,v.box);
        return [el.dataset.ledge?el.textContent:'',r.x,r.y,r.w,r.h];
      })].join('|');
      if(force||this.key!==key){
        this.key=key;
        v.at=null;
        const settle=this.settle&&!this.calm.matches;
        this.settle=false;
        this.lay(v,!settle);
        if(settle){v.wake=5;v.piles.forEach(p=>{p.touched=true;p.rate=5})}
        this.snowFrame(v,0,0);
      }
    }
    this.start();
  }
  letters(){
    const v=this.snow;
    if(!this.enabled||this.moving)return;
    v.piles=v.piles.filter(p=>p.d===2);
    $('app').querySelectorAll('[data-ledge]').forEach(el=>this.ink(v,el,+el.dataset.ledge,true));
    this.snowFrame(v,0,0);
  }
  drawField(t,dt){
    const v=this.field;
    v.g.clearRect(0,0,v.w,v.h);
    this.snowFrame(v,t,dt);
  }
  start(){
    if(this.raf||!this.enabled||this.calm.matches||!(this.falling||this.bits.length||this.snow.wake>0))return;
    this.raf=requestAnimationFrame(now=>{
      this.raf=0;
      if(now-(this.last||0)>=30){
        const dt=Math.min(60,now-(this.last||now))/1000;this.last=now;
        if(this.falling)this.drawField(now/1000,dt);
        if(!this.moving&&this.snow.wake>0)this.snowFrame(this.snow,0,dt);
        this.fly(dt);
      }
      this.start();
    });
  }
  transition(active){
    const began=active&&!this.moving;
    this.moving=active;
    if(began){
      this.bits=[];this.snow.piles=[];this.snow.wake=0;
      this.out.g?.clearRect(0,0,this.out.w,this.out.h);
      this.fade=$('piles').animate({opacity:[1,0]},{duration:170,fill:'forwards'});
    }else if(!active&&this.fade){
      this.snow.g?.clearRect(0,0,this.snow.w,this.snow.h);
      this.fade.cancel();this.fade=null;
      this.settle=true; // and lands afresh on the new one
    }
    this.update(!active);
  }
  burst(){
    if(!this.enabled||this.calm.matches)return;
    this.land($('sheet'));this.start();
  }
  seed = 41;
  rnd() { this.seed = this.seed * 16807 % 2147483647; return this.seed / 2147483647; }
  spot(el, box) {
    const a = el.getBoundingClientRect(), b = box.getBoundingClientRect(), k = box.offsetWidth / (b.width || 1);
    return { x: (a.left - b.left) * k, y: (a.top - b.top) * k, w: a.width * k, h: a.height * k };
  }
  land(pop) {
    if (!this.out) return;
    const s = this.spot(pop, this.out.box), n = 38;
    for (let i = 0; i < n; i++) {
      const u = this.rnd(), side = (u - .5) * 2;
      this.bits.push({ x: s.x + 14 + u * (s.w - 28), y: s.y + 3, a: side * 90 + (this.rnd() - .5) * 60, b: -40 - this.rnd() * this.rnd() * 176, r: .7 + this.rnd() * 1.9, l: .44 + this.rnd() * .3, p: this.rnd() * 6 });
    }
  }
  bit(g, q) { g.globalAlpha = Math.min(1, q.l * 1.6); g.beginPath(); g.arc(q.x, q.y, q.r, 0, 6.3); g.fill(); }
  fly(dt) {
    if (!this.out.g || (!this.bits.length && !this.out.dirty)) return;
    const g = this.out.g; g.clearRect(0, 0, this.out.w, this.out.h);
    this.bits = this.bits.filter((q) => (q.l -= dt * (1.1)) > 0); this.out.dirty = this.bits.length > 0;
    g.fillStyle = '#fff';
    this.spots = new Map();
    this.bits.forEach((q) => { q.b += (q.v ? 420 : 310) * dt; q.x += q.a * dt; q.y += q.b * dt; if (q.v && this.caught(q, dt)) { q.l = 0; return; } this.bit(g, q); });
    g.globalAlpha = 1;
  }
  lay(v, full) {
    v.piles = []; v.wake = 0;
    $('app').querySelectorAll('.actions .primary,.mini .actions .pill').forEach((el) => {
      const s = this.spot(el, v.box), r = Math.min(parseFloat(getComputedStyle(el).borderTopLeftRadius) || 0, s.h / 2), y = [];
      for (let x = 0; x <= s.w; x += 2) { const e = Math.max(0, r - Math.min(x, s.w - x)); y.push(s.y + r - Math.sqrt(Math.max(0, r * r - e * e))); }
      this.heap(v, s.x, 2, y, el.dataset.act==='farm'?15:7, full, 26, 1);
    });
    v.box.querySelectorAll('[data-ledge]').forEach((el) => this.ink(v, el, +el.dataset.ledge, full));
  }
  heap(v, x, d, y, max, full, taper, drape) {
    if(y.length<2)return;
    const n = y.length, a = this.rnd() * 9, b = this.rnd() * 9, mid = (.3 + this.rnd() * .4) * n;
    const cap = y.map((_, i) => {
      const e = Math.min(1, i * d / taper, (n - 1 - i) * d / taper), slope = Math.abs((y[Math.min(n - 1, i + 1)] - y[Math.max(0, i - 1)]) / (2 * d));
      const swell = drape ? .42 + .58 * Math.exp(-Math.pow((i - mid) / (n * .26), 2)) : 1, u = i * d, o = 2 * i / (n - 1) - 1;
      return Math.max(0, max * (drape ? Math.sin(e * Math.PI / 2) : Math.sqrt(1 - o * o)) * Math.max(0, 1 - slope * .7) * swell * (1 + .1 * Math.sin(u / 23 + a) + .06 * Math.sin(u / 9 + b)));
    });
    const lip = y.map((_, i) => drape ? 1.2 + 4.2 * Math.pow(Math.max(0, Math.sin(i * d / 19 + a) * .6 + Math.sin(i * d / 43 + b) * .6), 2) * Math.min(1, i * d / 40, (n - 1 - i) * d / 40) : 1.4);
    v.piles.push({ x, d, y, cap, lip, h: cap.map((q) => q * (full ? 1 : 0)), rate: full ? .16 : 1.5, rest: 0, loose: 0, top: Math.max(...cap) });
  }
  // Snow on lettering: find the topmost ink of every column, then heap each flat-enough stretch
  ink(v, el, max, full) {
    const s = this.spot(el, v.box), w = Math.ceil(s.w) + 8, h = Math.ceil(s.h * 1.3), c = document.createElement('canvas'), k = 2;
    c.width = w * k; c.height = h * k;
    const g = c.getContext('2d', { willReadFrequently: true }), cs = getComputedStyle(el), text = el.firstChild, base = el.getBoundingClientRect(), z = s.w / (base.width || 1);
    if (!text || !text.data) return;
    g.scale(k, k); g.font = cs.fontWeight + ' ' + cs.fontSize + ' ' + cs.fontFamily; if ('fontStretch' in g) g.fontStretch = el.dataset.stretch || 'normal';
    const up = g.measureText('x').fontBoundingBoxAscent, off = h * .12;
    [...text.data].forEach((ch, i) => { const r = document.createRange(); r.setStart(text, i); r.setEnd(text, i + 1); const q = r.getBoundingClientRect(); g.fillText(ch, (q.left - base.left) * z, (q.top - base.top) * z + up + off); });
    const px = g.getImageData(0, 0, w * k, h * k).data, top = [];
    for (let x = 0; x < w * k; x++) { let y = 0; while (y < h * k && px[(y * w * k + x) * 4 + 3] < 120) y++; top.push(y === h * k ? null : y / k - off); }
    let from = 0;
    const flush = (to) => { if (to - from >= 9) this.heap(v, s.x + from / k, 1, top.slice(from, to).filter((_, i) => i % 2 === 0).map((y) => s.y + y + .4), Math.min(max, max * (.12 + (to - from) / k / 32)), full, 5, 0); };
    for (let x = 1; x <= top.length; x++) if (x === top.length || top[x] === null || top[x - 1] === null || Math.abs(top[x] - top[x - 1]) > 1.1) { if (top[x - 1] !== null) flush(x); from = x; }
  }
  // Touch: the pointer ploughs through the snow. Some piles up ahead of it, the rest falls and lands on whatever is below
  hand(v, e) { const r = v.box.getBoundingClientRect(), k = v.w / r.width; return { x: (e.clientX - r.left) * k, y: (e.clientY - r.top) * k, t: performance.now() }; }
  brush(v, e) {
    if (this.calm.matches) return;
    const b = this.hand(v, e), a = v.at && b.t - v.at.t < 400 ? v.at : b, n = Math.min(60, Math.ceil(Math.hypot(b.x - a.x, b.y - a.y) / 5)) || 1;
    v.at = b; v.push = [(b.x - a.x), (b.y - a.y)]; v.pushed = b.t;
    for (let i = 1; i <= n; i++) this.plough(v, a.x + (b.x - a.x) * i / n, a.y + (b.y - a.y) * i / n, Math.sign(b.x - a.x));
  }
  plough(v, x, y, way) {
    v.piles.forEach((p) => {
      const n = p.h.length, at = Math.round((x - p.x) / p.d), i = Math.max(0, Math.min(n - 1, at)), rad = p.d < 2 ? 9 : 15;
      if (Math.abs(at - i) * p.d > rad || p.h[i] < .4 || y < p.y[i] - p.h[i] - 13 || y > p.y[i] + (p.d < 2 ? 15 : 22)) return;
      this.scoop(v, p, x, rad, .5, way);
    });
  }
  scoop(v, p, x, rad, f, way) {
    const n = p.h.length, o = this.out && this.spot(v.box, this.out.box); let got = 0;
    v.wake = 30; p.rest = 5; p.touched = true; p.loose = .7; p.rate = .1;
    for (let i = Math.max(0, Math.floor((x - rad - p.x) / p.d)); i < n && p.x + i * p.d < x + rad; i++) {
      const u = (p.x + i * p.d - x) / rad; if (Math.abs(u) >= 1) continue;
      const cut = p.h[i] * f * (1 - u * u); p.h[i] -= cut; got += cut * p.d;
    }
    if (got < .5) return;
    // The bow wave ahead of the pointer
    let left = got; const max = p.top * (p.d < 2 ? 1.25 : 1.9) + 1;
    if (way) for (let j = 0; j < 9; j++) { const i = Math.round((x + way * (rad * .8 + j * 2) - p.x) / p.d); if (i < 1 || i > n - 2) break; const add = Math.max(0, Math.min(got * .075 / p.d, max - p.h[i])); p.h[i] += add; left -= add * p.d; }
    // What does not fit tumbles off
    if (!o) return;
    const c = Math.min(7, Math.ceil(left / 9) + (this.rnd() < .5 ? 1 : 0));
    for (let k = 0; k < c && this.bits.length < 700; k++) { const px = x + (this.rnd() - .5) * rad * 1.3, i = Math.max(0, Math.min(n - 1, Math.round((px - p.x) / p.d)));
      this.bits.push({ x: o.x + px, y: o.y + p.y[i] - 2 - this.rnd() * 7, a: way * (30 + this.rnd() * 80) + (this.rnd() - .5) * 60, b: -30 - this.rnd() * 100, r: 1 + this.rnd() * this.rnd() * 3.4, l: 3, p: 0, v, m: left / c, from: p }); }
  }
  // A click knocks a whole clump loose
  poke(v, e) {
    if (this.calm.matches) return; const b = this.hand(v, e);
    v.piles.forEach((p) => { const i = Math.round((b.x - p.x) / p.d); if (i < 0 || i >= p.h.length || b.y < p.y[i] - p.h[i] - 16 || b.y > p.y[i] + 24) return; for (let k = -2; k <= 2; k++) this.scoop(v, p, b.x + k * 12, p.d < 2 ? 12 : 22, .8, k > 0 ? 1 : -1); });
  }
  // Falling snow settles on the next pile down
  caught(q, dt) {
    const v = q.v; if (!v || q.b < 0) return false;
    const o = this.spots.get(v) || this.spot(v.box, this.out.box); this.spots.set(v, o);
    const x = q.x - o.x, y = q.y - o.y;
    if (y > v.h) return true;
    return v.piles.some((p) => {
      if (p === q.from) return false;
      const i = Math.round((x - p.x) / p.d); if (i < 1 || i > p.h.length - 2) return false;
      const top = p.y[i] - p.h[i]; if (y < top || y - q.b * dt > top + 3) return false;
      const room = p.top * (p.d < 2 ? 1.3 : 2) + 1, w = Math.round(6 / p.d); for (let j = -w; j <= w; j++) if (p.h[i + j] !== undefined) p.h[i + j] = Math.min(Math.max(room, p.h[i + j]), p.h[i + j] + q.m / 12 * (1 - Math.abs(j) / (w + 1)) * 1.8);
      v.wake = 30; p.rest = Math.max(p.rest, 4); p.touched = true; p.loose = .6; return true;
    });
  }
  pile(g, p) {
    const T = this.tone, n = p.h.length, top = Math.max(...p.h); if (top < .5) return;
    let i0 = 0, i1 = n - 1; while (i0 < n && p.h[i0] < .3) i0++; while (i1 > i0 && p.h[i1] < .3) i1--;
    const X = (i) => p.x + i * p.d, low = (i) => p.y[i] + p.lip[i] * Math.min(1, p.h[i] / 4), y0 = Math.min(...p.y);
    const under = (path) => { for (let i = i1; i >= i0; i--) path.lineTo(X(i), low(i)); };
    const shape = new Path2D(); shape.moveTo(X(i0), p.y[i0]); for (let i = i0; i <= i1; i++) shape.lineTo(X(i), p.y[i] - p.h[i]); under(shape); shape.closePath();
    const body = g.createLinearGradient(0, y0 - top, 0, y0 + 5); T.body.forEach(([o, c]) => body.addColorStop(o, c));
    g.save(); g.shadowColor = T.drop; g.shadowBlur = p.d < 2 ? 3 : 7; g.shadowOffsetY = p.d < 2 ? 2 : 4; g.fillStyle = body; g.fill(shape); g.restore();
    if (p.d < 2) return;
    // Soft shade where the snow curls under
    g.save(); g.clip(shape); const e = new Path2D(); e.moveTo(X(i1), low(i1)); under(e);
    g.strokeStyle = T.fold; g.lineWidth = 2.5; g.shadowColor = T.fold; g.shadowBlur = 8; g.stroke(e); g.stroke(e); g.restore();
  }
  snowFrame(v, t, dt) {
    const g = v.g;
    if (v.kind === 'snow') {
      if (dt && v.wake <= 0) return;
      v.wake -= dt;
      g.clearRect(0, 0, v.w, v.h);
      v.piles.forEach((p) => {
        if (dt && p.touched) {
          p.rest -= dt; p.loose -= dt;
          if (p.rest <= 0) p.h.forEach((q, i) => { p.h[i] = q + (p.cap[i] - q) * Math.min(1, p.rate * dt * (.4 + 1.2 * this.rnd())); });
          const soft = p.rest <= 0 ? .06 : p.loose > 0 ? .11 : 0;
          if (soft) for (let i = 1; i < p.h.length - 1; i++) p.h[i] += (p.h[i - 1] + p.h[i + 1] - 2 * p.h[i]) * soft;
        }
        this.pile(g, p);
      });
      return;
    }
    g.fillStyle = this.tone.flake;
    const s = v.sister, m = s && s.at && performance.now() - s.pushed < 160 ? s.at : null;

    v.flakes.forEach((f) => {
      if (m) { const dx = f.x - m.x, dy = f.y - m.y, d = Math.hypot(dx, dy) || 1; if (d < 70) { const w = (1 - d / 70) * 9; f.a = (f.a || 0) + s.push[0] * w * .5 + dx / d * w * 3; f.b = (f.b || 0) + s.push[1] * w * .5 + dy / d * w * 3; } }
      if (f.a || f.b) { const k = Math.max(0, 1 - dt * 2.2); f.x += f.a * dt; f.y += f.b * dt; f.a *= k; f.b *= k; if (f.y < -6) f.y = v.h; if (f.x < -6) f.x = v.w; if (f.x > v.w + 6) f.x = 0; }
      f.y += (14 + 26 * f.z) * dt; f.x += Math.sin(t * .7 + f.p) * 9 * dt * f.z;
      if (f.y > v.h + 4) { f.y = -4; f.x = this.rnd() * v.w; }
      g.globalAlpha = Math.min(1, .16 + .4 * f.z);
      g.beginPath(); g.arc(f.x, f.y, f.z * 1.1, 0, 6.3); g.fill();
    });
    g.globalAlpha = 1;
  }
}
const snow=new PanelSnow();
