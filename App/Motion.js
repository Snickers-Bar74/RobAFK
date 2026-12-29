// Keep live controls in the document. The outgoing panel has its own ID
// namespace, cannot receive input, and is discarded when the spring settles.
const motion=(()=>{
 const app=$('app'),sheet=$('sheet'),scroller=$('scroller'),frame=$('frame');
 const ghost=$('ghost').attachShadow({mode:'closed'});
 const calm=snow.calm;
 let page,spot,moved,previous,css,height=0,edge,finish,hit,entrance,focus,old;
 let effects=[],entered=new WeakSet(),morphed=false;
 const rect=el=>el.getBoundingClientRect();
 const disabled=()=>calm.matches||document.hidden||document.documentElement.classList.contains('popupHidden');
 function spring(z){
  const d=5.3*Math.sqrt(1-z*z)/z;
  const samples=Array.from({length:41},(_,i)=>{
   const t=i/40;
   return i===40?1:(1-Math.exp(-5.3*t)*(Math.cos(d*t)+5.3/d*Math.sin(d*t))).toFixed(4);
  });
  return 'linear('+samples.join(',')+')';
 }
 const soft=spring(.74),lively=spring(.56);
 function play(el,frames,duration,delay=0,easing='ease-out'){
  effects.push(el.animate(frames,{duration,delay,easing,fill:'both'}));
 }
 // Match siblings by control identity, keeping focus, ranges, scroll and
 // native input state on data updates (including harvest progress).
 function key(n){
  if(n.nodeType!==1)return n.nodeName;
  return n.tagName+':'+(n.id||n.dataset.act||n.dataset.field||n.dataset.loot||n.classList[0]||'');
 }
 function patch(node,next){
  if(node.isEqualNode(next))return;
  if(node.nodeType!==1){node.data=next.data;return}
  for(const a of [...node.attributes])if(!next.hasAttribute(a.name))node.removeAttribute(a.name);
  for(const a of next.attributes)if(node.getAttribute(a.name)!==a.value)node.setAttribute(a.name,a.value);
  if(node.matches('input,select')&&node!==document.activeElement)node.value=next.value;
  let cur=node.firstChild;
  for(const child of [...next.childNodes]){
   if(cur&&key(cur)!==key(child)&&cur.nextSibling&&key(cur.nextSibling)===key(child)){
    const stale=cur;cur=cur.nextSibling;stale.remove();
   }
   if(!cur||key(cur)!==key(child))node.insertBefore(child,cur);
   else{patch(cur,child);cur=cur.nextSibling}
  }
  while(cur){const stale=cur;cur=cur.nextSibling;stale.remove()}
 }
 function clear(){
  clearTimeout(finish);clearTimeout(hit);
  effects.forEach(a=>a.cancel());effects=[];
  ghost.replaceChildren();old=null;
  frame.querySelectorAll('.splitHalf').forEach(el=>el.remove());
 }
 function before(){
  // A run that starts waiting or gets stuck is another page to look at,
  // though it is the same screen to the app.
  const next=screen+(screen==='mini'?liveHold():'');
  previous=page;moved=spot!==next;spot=next;
  if(!moved)return;
  clear();entered=new WeakSet();morphed=false;
  focus=app.contains(document.activeElement)&&document.activeElement.matches(':focus-visible');
  if(previous&&!disabled()){
   if(!css){
    css=new CSSStyleSheet();
    css.replaceSync(document.querySelector('style').textContent);
    ghost.adoptedStyleSheets=[css];
   }
   const wrap=document.createElement('div');
   wrap.className=document.documentElement.className;
   wrap.dataset.page=previous;
   wrap.style.marginTop=-scroller.scrollTop+'px';
   old=app.firstElementChild;
   wrap.append(old);
   ghost.append(wrap);
  }
  scroller.scrollTop=0;
 }
 function mount(html){
  const temp=document.createElement('template');
  temp.innerHTML=html;
  const next=temp.content.firstElementChild;
  if(screen!=='mini'&&screen!=='snapshot')winter.decorate(next);
  if(notice)next.insertAdjacentHTML('beforeend',message());
  if(!moved&&app.firstElementChild)patch(app.firstElementChild,next);
  else app.replaceChildren(next);
 }
 function pieces(panel,skipActions){
  const parts=[];
  for(const el of panel.children){
   if(el.matches('.winterSky')||skipActions&&el.matches('.actions'))continue;
   if(el.matches('.progressStops,header'))parts.push(...el.children);
   else parts.push(el);
  }
  // Icons are SVG and have no offsetHeight.
  return parts.filter(el=>!el.matches('em')&&rect(el).height);
 }
 function shared(a,b){
  const from=rect(a),to=rect(b),scale=parseFloat(getComputedStyle(a).fontSize)/parseFloat(getComputedStyle(b).fontSize);
  const x=from.left-to.left+parseFloat(getComputedStyle(a).paddingLeft)-parseFloat(getComputedStyle(b).paddingLeft);
  const y=from.top-to.top+(from.height-to.height*scale)/2;
  play(a,{opacity:[1,0]},150,50);
  play(a,{translate:['0px',-x+'px '+-y+'px'],scale:[1,1/scale],transformOrigin:['0 0','0 0']},560,0,soft);
  play(b,{opacity:[0,1]},150,50);
  play(b,{translate:[x+'px '+y+'px','0px'],scale:[scale,1],transformOrigin:['0 0','0 0']},560,0,soft);
 }
 // Two inert halves bridge the actual buttons in viewport coordinates,
 // independent of the edge spring and of incoming status messages.
 function split(panel){
  const start=panel.querySelector('[data-act=farm]')||old.querySelector('[data-act=farm]');
  const pair=(panel.matches('.live')?panel:old.matches('.live')?old:null)?.querySelector('.actions');
  if(!start||pair?.children.length!==2)return false;
  const shrinking=old.contains(start);
  const a=rect(start),style=getComputedStyle(start);
  const shift=el=>panel.contains(el)?innerHeight-height-rect(sheet).top:0;
  [...pair.children].forEach((button,i)=>{
   const r=rect(button),half=document.createElement('div');
   half.className='splitHalf';
   frame.append(half);
   const one={left:a.left+i*a.width/2+'px',top:a.top+shift(start)+'px',height:a.height+'px',width:a.width/2+.5+'px',
    backgroundColor:style.backgroundColor,borderRadius:i?'0 13px 13px 0':'13px 0 0 13px'};
   const two={left:r.left+'px',top:r.top+shift(button)+'px',height:r.height+'px',width:r.width+'px',
    backgroundColor:getComputedStyle(button).backgroundColor,borderRadius:'11px'};
   play(half,shrinking?[one,two]:[two,one],600,shrinking?40:0,soft);
   play(half,{opacity:[0,1,1,0],offset:[0,.12,.68,1]},510);
  });
  play(start,{opacity:shrinking?[1,0]:[0,1]},140,shrinking?0:320);
  play(pair,{opacity:shrinking?[0,1]:[1,0]},170,shrinking?300:0);
  return true;
 }
 function enter(list,small){
  list.forEach((el,i)=>{
   entered.add(el);
   const tile=el.parentElement.matches('.progressStops'),wait=(small?130:90)+Math.min(i,10)*(tile?34:30);
   play(el,{opacity:[0,1]},160,wait);
   play(el,{transform:[tile?'translateY(-34px) scale(.35)':'translateY('+(small?-14:42)+'px) scale(.95)','none']},tile?620:560,wait,lively);
  });
 }
 function exchange(panel,small){
  const morph=morphed=split(panel),out=pieces(old,morph).reverse(),into=pieces(panel,morph);
  const title=panel.querySelector('.pageTitle'),prior=old.querySelector('.pageTitle');
  const match=(list,label)=>label&&list.find(el=>el.matches('button')&&el.textContent.trim()===label.textContent.trim());
  const a=match(out,title)||prior,b=match(into,prior)||title;
  const travel=a&&b&&a.textContent===b.textContent;
  if(travel)shared(a,b);
  out.filter(el=>!travel||el!==a).forEach((el,i)=>{
   play(el,{opacity:[1,0],transform:['none','translateY('+(small?16:-10)+'px) scale(.96)']},190,Math.min(i,8)*14);
  });
  into.forEach(el=>entered.add(el));
  enter(into.filter(el=>!travel||el!==b),small);
  for(const sky of old.querySelectorAll('.winterSky'))play(sky,{opacity:[1,0]},200);
  if(!blackout())play(old,{opacity:[1,0]},290);
  const chart=panel.querySelector('.worthPlot');
  if(chart)play(chart,{clipPath:['inset(0 100% 0 0)','inset(0)']},700,210);
 }
 function settle(){
  clear();edge?.cancel();edge=null;
  if(height)send('size',{height,reach:height});
  snow.transition(false);
 }
 function layout(change=false){
  const end=Math.ceil(rect(scroller).height);
  if(!end||!page)return;
  if(!change&&end===height){snow.update();return}
  const from=height?rect(sheet).height:end,small=from>end;
  const animate=!!height&&!disabled()&&(change||Math.abs(from-end)>2);
  edge?.cancel();edge=null;
  height=end;sheet.style.height=end+'px';
  if(!animate){settle();return}
  clearTimeout(finish);clearTimeout(hit);
  send('size',{height,reach:Math.ceil(Math.max(from,end)+85)});
  edge=sheet.animate({height:[from+'px',end+'px']},{duration:660,delay:small?50:0,easing:soft,fill:'both'});
  snow.transition(true);
  if(change&&old)exchange(app.firstElementChild,small);
  // The first status of a run lands while Start is still turning into Stop.
  // What it adds joins the entrance instead of appearing over the old page.
  else if(old)enter(pieces(app.firstElementChild,morphed).filter(el=>!entered.has(el)),small);
  if(Math.abs(from-end)>40)hit=setTimeout(()=>snow.burst(),small?370:300);
  finish=setTimeout(settle,change||old?1120:750);
 }
 function after(){
  const first=!page,changed=moved;
  page=screen;
  layout(changed);
  if(first)show(true);
  if(changed&&focus)app.querySelector('button:not(:disabled),input')?.focus({preventScroll:true});
 }
 function show(visible){
  entrance?.cancel();
  if(!visible){settle();return}
  snow.update();
  if(!disabled())entrance=frame.animate({opacity:[0,1],transform:['translateY(24px)','none']},{duration:440,easing:soft});
 }
 function dismiss(){
  entrance?.cancel();
  if(!disabled())entrance=frame.animate({opacity:[1,0],transform:['none','translateY(12px)']},{duration:130,fill:'forwards',easing:'ease-in'});
 }
 new ResizeObserver(()=>layout()).observe(scroller);
 calm.addEventListener('change',()=>{entrance?.cancel();settle()});
 return {before,mount,after,show,dismiss};
})();
