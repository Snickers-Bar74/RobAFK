const winter=(()=>{
 let draft;
 const root=document.documentElement;
 paths.sliders='M4 6h6m4 0h6M4 18h10m4 0h2M4 12h2m4 0h10M10 6a2 2 0 1 0 4 0 2 2 0 1 0-4 0M6 12a2 2 0 1 0 4 0 2 2 0 1 0-4 0M14 18a2 2 0 1 0 4 0 2 2 0 1 0-4 0';
 paths.gear='M10 2h4l.6 2.5 2.2.9L19 4l2 3.5-1.8 1.8.3 2.7 2.5 1-.9 3.8-2.7-.1-1.7 1.8.5 2.6-3.8 1-1.4-2.2-2.6-.3-1.8 1.8L4.3 19l1-2.4-1.1-2.3L2 13.7V10l2.4-.8L5.6 7 4.5 4.9l3-1.8 1.8 1.4zM15.5 12a3.5 3.5 0 1 1-7 0 3.5 3.5 0 0 1 7 0';
 const flake='<svg aria-hidden="true" width="18" height="18" viewBox="-12 -12 24 24" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round">'+
  Array.from({length:6},(_,i)=>'<path transform="rotate('+i*60+')" d="M0 0V-10.5M-3-8L0-5L3-8"/>').join('')+'</svg>';
 // Each flurry is a tile repeated vertically. Only two transform animations
 // run, regardless of how many flakes are visible.
 let seed=812;
 function random(){seed=seed*16807%2147483647;return seed/2147483647}
 function layer(count,scale){
  const dots=[];
  for(let i=0;i<count;i++){
   const x=2+Math.round(random()*456),y=3+Math.round(random()*226);
   const r=((.47+random()*.82)*scale).toFixed(2);
   dots.push('<circle cx="'+x+'" cy="'+y+'" r="'+r+'" opacity="'+(.35+random()*.6).toFixed(2)+'"/>');
  }
  const svg='<svg xmlns="http://www.w3.org/2000/svg" width="460" height="232" fill="white">'+dots.join('')+'</svg>';
  return 'url("data:image/svg+xml;base64,'+btoa(svg)+'")';
 }
 root.style.setProperty('--snow-near',layer(43,1.35));
 root.style.setProperty('--snow-far',layer(121,.82));
 const sky='<div class="winterSky" aria-hidden="true"><div class="flurry"></div></div>';
 const prefs=()=>screen==='settings'&&draft?draft:db;
 const theme=p=>['blackout','winter','classic'].includes(p.theme)?p.theme:p.winter===false?'classic':'blackout';
 function apply(){
  const p=prefs();
  const name=theme(p);
  root.classList.toggle('blackout',name==='blackout');
  root.classList.toggle('winter',name==='winter');
  root.classList.toggle('snowfall',name!=='classic'&&p.snowfall!==false);
  root.dataset.page=screen;
 }
 // Rebuilding the panel used to rewind both snow layers on every refresh.
 function phases(){
  return document.querySelector('.flurry')?.getAnimations({subtree:true})
   .map(animation=>animation.currentTime);
 }
 function decorate(panel){panel.insertAdjacentHTML('afterbegin',sky)}
 function restore(times){
  if(times?.length)document.querySelector('.flurry')?.getAnimations({subtree:true})
   .forEach((animation,i)=>{if(times[i]!=null)animation.currentTime=times[i]});
 }
 function edit(){draft={theme:theme(db),winter:theme(db)!=='classic',snowfall:db.snowfall!==false}}
 function choices(){
  return '<div class="weatherSettings"><div class="segments" role="group" aria-label="Popup theme">'+
   active(btn('winter:blackout','Blackout',''),draft.theme==='blackout')+
   active(btn('winter:scene',flake+'Winter',''),draft.theme==='winter')+
   active(btn('winter:classic','Classic',''),draft.theme==='classic')+
   '</div><div class="row weatherRow">'+flake+'Falling snow<em></em>'+tog('winter:snow',draft.snowfall,'Falling snow')+'</div></div>';
 }
 function update(key){
  if(key==='snow')draft.snowfall=!draft.snowfall;
  else {draft.theme=key==='scene'?'winter':key;draft.winter=key!=='classic'}
  apply();
  // Preserve any unsaved shortcut selections while previewing a theme.
  const controls=document.querySelector('.weatherSettings');
  controls.outerHTML=choices();
  snow.update();
  document.querySelector('[data-act="winter:'+key+'"]')?.focus({preventScroll:true});
 }
 return {apply,phases,decorate,restore,edit,choices,update,selection:()=>draft,
  extra:key=>theme(db)!=='classic'?icon(key,key==='play'?14:15):''};
})();
