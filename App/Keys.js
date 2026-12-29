const keysUI=(()=>{
 let rooms=[],art={},bag={held:[]},picked='',turn=0,swapped=false;
 paths.scan='M3 8V5a2 2 0 0 1 2-2h3m8 0h3a2 2 0 0 1 2 2v3m0 8v3a2 2 0 0 1-2 2h-3m-8 0H5a2 2 0 0 1-2-2v-3M3 12h18';
 const picture=(key,cls='')=>'<img class="'+cls+'" alt="" draggable="false" src="'+(art[key]||'data:,')+'">';
 const middle=r=>r.low==null?-1:(r.low+r.high)/2;
 const money=n=>n<999500?'$'+Math.round(n/1000)+'k':'$'+ +(n/1e6).toFixed(2)+'M';
 const estimate=r=>r.low==null?'Unknown':money(middle(r));
 const range=r=>r.low==null?'No estimate yet':money(r.low)===money(r.high)?'About '+money(r.low):money(r.low)+' to '+money(r.high);
 const tool=r=>!r.drills?'Not known':r.tool==='drill'?r.drills+' big Drill':r.drills+(r.drills===1?' Mini Drill':' Mini Drills');
 const list=()=>rooms.map(r=>({...r,count:bag.held.find(h=>h.key===r.key)?.count||0}))
  .sort((a,b)=>middle(b)-middle(a)||rooms.findIndex(r=>r.key===a.key)-rooms.findIndex(r=>r.key===b.key));
 const line=(label,value)=>'<div class="keyLine"><span>'+label+'</span><b>'+value+'</b></div>';
 const header=()=>chromeBar('Keys',btn('keys:scan',icon(bag.scanning?'close':'scan',15)+'<span>'+(bag.scanning?'Cancel scan':'Scan bag')+'</span>','link keyScan'));
 const steps='<b>Open your bag in ROB RUN</b><p>Keep it open for a second with the mouse off the items. Scroll down if you have more.</p>';
 function strip(){
  if(!rooms.length)return '';
  const held=bag.held.reduce((n,k)=>n+k.count,0);
  return btn('keys','<span class="keyPile">'+list().slice(0,4).map(k=>picture(k.key)).join('')+'</span>'+
   '<span class="keyText"><b>Keys</b><small>'+(held?held+' in your bag':'What each one opens')+'</small></span>'+icon('arrow'),'keyStrip');
 }
 function page(){
  const keys=list();
  const k=keys.find(x=>x.key===picked)||keys[0];
  picked=k.key;
  return panel(header()+
   '<div class="keyInfo" aria-live="polite"><div class="keyHead'+(swapped?' swap'+turn%2:'')+'">'+picture(k.key)+'<div><h2>'+esc(k.name)+'</h2>'+
   '<p>'+esc(k.place)+(k.count>1?' · You have '+k.count:k.count?' · In your bag':'')+'</p><strong class="'+(k.low==null?'unknown':'')+'">'+estimate(k)+'</strong></div></div>'+
   (bag.scanning?'<div class="keyWait">'+steps+'</div>':
    '<div class="keyLines">'+line(esc(k.label),range(k))+line('Needs',(k.drills?picture(k.tool):'')+tool(k))+'</div>')+'</div>'+
   '<div class="keyGrid'+(keys.length>12?' many':'')+'">'+keys.map((x,i)=>'<button class="keyTile" data-act="keys:pick:'+x.key+'" style="--i:'+Math.min(i,16)+'" aria-pressed="'+(x===k)+
    '" aria-label="'+esc(x.name+', '+x.place+', '+estimate(x)+', '+tool(x)+(x.count?', in your bag':''))+'">'+picture(x.key)+(x.count?'<i class="keyHeld">'+icon('check',10)+'</i>':'')+'<b>'+estimate(x)+'</b><small>'+
    picture('drill_symbol')+(!x.drills?'?':x.tool==='drill'?'Big':x.drills)+'</small></button>').join('')+'</div>','keysPage');
 }
 // The reply to a cancelled scan must not read as an empty Bag.
 function stop(){bag={...bag,scanning:false};send('scanKeys',{on:false})}
 function open(){picked='';swapped=false;go('keys')}
 return {page,strip,open,
  set(m){
   if(m.keyRooms){rooms=m.keyRooms;art=m.keyArt||{}}
   if(!m.bagKeys)return;
   if(bag.scanning&&!m.bagKeys.scanning&&!m.message&&!m.bagKeys.held.length)m={...m,message:'No room keys in your bag right now.'};
   bag=m.bagKeys;
   if(screen==='keys'){if(m.message)notice=m.message;render()}
   else if(screen==='pilot')render();
  },
  action(op){
   const [name,key]=op.split(':');
   if(name==='scan'){notice='';if(bag.scanning)stop();else send('scanKeys',{on:true});return}
   if(name==='pick'&&key!==picked){picked=key;notice='';turn++;swapped=true;render()}
  },
  leave(){if(bag.scanning)stop()}
 };
})();
