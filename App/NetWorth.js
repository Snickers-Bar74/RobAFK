const worthUI=(()=>{
 let from='pilot',state={enabled:false,points:[]},warning='';
 const cash=n=>'$'+n.toLocaleString('en-US');
 const date=at=>new Date(at).toLocaleString(undefined,{month:'short',day:'numeric',year:'numeric',hour:'2-digit',minute:'2-digit'});
 const delta=n=>(n>0?'+':n<0?'−':'')+cash(Math.abs(n));
 const set=m=>{state=m.worth;warning=m.worthWarning};
 const save=(op,fields={})=>send('worth',{op,...fields});
 paths.bag='M5 9a7 7 0 0 1 14 0v10a2 2 0 0 1-2 2H7a2 2 0 0 1-2-2zM8 21v-8h8v8M10 7h4';
 function chart(points){
  const totals=points.map(p=>p.values.total),min=Math.min(...totals),max=Math.max(...totals);
  const xy=totals.map((t,i)=>[5+i*350/(totals.length-1),max===min?39:70-62*(t-min)/(max-min)]);
  const line='M'+xy.map(pair=>pair.join(',')).join(' L');
  // The bright upper edge follows the actual readings. Vary only the
  // underside of the snow so the decoration can't invent a price change.
  let plot='<defs><linearGradient id="worthShade" x2="0" y2="1"><stop stop-color="white" stop-opacity=".20"/><stop offset="1" stop-color="white" stop-opacity="0"/></linearGradient></defs>'+
   '<path d="M5 8H355M5 39H355M5 70H355" stroke="#ffffff22" stroke-dasharray="2 5"/>'+
   '<path d="'+line+' L355 80H5Z" fill="url(#worthShade)"/><path d="'+line+'" stroke="currentColor" fill="none" stroke-width="2" stroke-linejoin="round"/>';
  if(document.documentElement.classList.contains('blackout')){
   const base=[];
   for(let i=1;i<xy.length;i++){
    const [x,y]=xy[i-1],[nx,ny]=xy[i],steps=Math.ceil((nx-x)/10);
    for(let j=0;j<steps;j++)base.push([x+(nx-x)*j/steps,y+(ny-y)*j/steps+5+(base.length*7%5)]);
   }
   plot='<path d="'+line+' L355 80H5Z" fill="#1b1c1e"/><path d="'+line+' v7 L'+base.reverse().map(p=>p.join(',')).join(' L')+' Z" fill="#f4f5f7"/>';
  }
  return '<svg class="worthPlot" viewBox="0 0 360 80" role="img" aria-label="Net worth across '+points.length+' snapshots, low '+cash(min)+', high '+cash(max)+'">'+
   plot+
   xy.map(([x,y],i)=>'<circle cx="'+x+'" cy="'+y+'" r="'+(i===xy.length-1?4:xy.length<32?2:1)+'" fill="white"><title>'+date(points[i].at)+' · '+cash(totals[i])+'</title></circle>').join('')+'</svg>';
 }
 function history(){
  const rows=state.points.toReversed().map(p=>'<div class="worthRecord"><div class="flex"><b>'+cash(p.values.total)+'</b><em></em><small>'+date(p.at)+'</small></div>'+
   '<small>Bag '+cash(p.values.bag)+' · Nightstand '+cash(p.values.nightstand)+(p.manual?' · Manual':'')+'</small>'+
   (priceUI.solo()&&p.eligible!=null&&p.soloPayout!=null?'<small class="worthBonus">Solo '+cash(p.soloPayout)+' · '+delta(p.soloPayout-p.eligible)+' bonus</small>':'')+'</div>').join('');
  return panel(chromeBar('Net worth history')+'<div class="worthList" tabindex="0">'+rows+'</div>'+
   '<div class="foot">Up to 250 changes on this PC<em></em>'+btn('worth:clear','Clear history','link')+'</div>','worth');
 }
 function entry(last){
  const input=(id,label,n)=>'<label>'+label+'<input class="field" id="'+id+'" inputmode="numeric" placeholder="$0" maxlength="16" value="'+(n??'')+'"></label>';
  return panel(chromeBar('Add snapshot')+'<p class="info">Enter the two totals shown together in the open Large Nightstand. Use 0 for an empty balance.</p>'+
   input('bagValue','Bag',last?.values.bag)+input('storageValue','Large Nightstand',last?.values.nightstand)+
   (priceUI.solo()?input('excludedValue','Value excluded from the Solo total')+
    '<p class="info">Add up cash, armor, healing items and ammo in both totals. Enter 0 if none, or leave blank to skip the estimate.</p>'+
    '<output class="worthBonus" id="soloPreview" for="bagValue storageValue excludedValue" aria-live="polite">Solo estimate —</output>':'')+
   actions(btn('back','Cancel'),main('worth:save','Save snapshot')),'worth');
 }
 function page(){
  const points=state.points,last=points.at(-1),v=last?.values;
  if(screen==='worthHistory')return history();
  if(screen==='worthEntry')return entry(last);
  const heading=chromeBar('Net worth','<small>Auto-scan</small>'+tog('worth:toggle',state.enabled,'Auto-scan net worth'));
  const headline=last?'<div class="worthTotal" style="--digits:'+cash(v.total).length+'">'+cash(v.total)+'</div>'+
   (points.length>1?'<div class="sub"><b>'+delta(v.total-points[0].values.total)+'</b> since '+date(points[0].at)+'</div>'+chart(points):
   '<p class="sub">Your first total sets the starting point for the chart.</p>'):
   '<h2 class="spaced">Track your first total</h2><p class="info">RobAFK adds the value of your Bag and one Large Nightstand. Moving items between them keeps your total the same.</p>';
  const soloLabel=last?.manual?'Solo · loot +50%':'Solo · visible loot +50%';
  const solo=priceUI.solo()&&last?.soloPayout!=null?row('store',soloLabel,'<b class="soloPayout">'+cash(last.soloPayout)+'</b>'):'';
  const table='<div class="surface spaced">'+row('bag','Bag','<b>'+(v?cash(v.bag):'—')+'</b>')+row('store','Large Nightstand','<b>'+(v?cash(v.nightstand):'—')+'</b>')+solo+'</div>';
  const caption=last?'<div class="foot">'+(last.manual?'Entered':'Scanned')+' '+date(last.at)+'<em></em>'+btn('worth:history','History '+icon('arrow',14),'link')+'</div>':'';
  const hint=warning||(state.enabled?'Keep both totals visible for a second each time you open the same Large Nightstand.':
   'Enable Auto-scan to read both totals when you open your Large Nightstand, or enter them yourself.');
  return panel(heading+headline+table+caption+'<p class="info">'+esc(hint)+'</p>'+priceUI.shortcut()+
   actions(btn('worth:add',icon('plus',16)+'Add snapshot'),main(state.enabled?'hide':'worth:toggle',state.enabled?'Hide popup':'Enable auto-scan')),'worth');
 }
 function amount(id){
  let s=$(id).value.trim().replace(/^\$\s*/,'');
  if(!/^(?:\d{1,12}|\d{1,3}([., ])\d{3}(?:\1\d{3}){0,2})$/.test(s))return null;
  return Number(s.replace(/[., ]/g,''));
 }
 document.addEventListener('input',()=>{
  if(screen!=='worthEntry'||!$('soloPreview'))return;
  const bag=amount('bagValue'),stored=amount('storageValue'),excluded=amount('excludedValue');
  let text='Solo estimate —';
  if(bag!=null&&stored!=null&&excluded!=null){
   const eligible=bag+stored-excluded,bonus=Math.ceil(eligible/2);
   text=eligible<0?'Excluded value exceeds your balance.':
    'Solo '+cash(eligible+bonus)+' · '+delta(bonus)+' bonus';
  }
  $('soloPreview').textContent=text;
 });
 function action(op){
  switch(op){
   case 'open':from=screen;return go('worth');
   case 'back':return go(screen==='worth'?from:'worth');
   case 'toggle':return save('toggle',{enabled:!state.enabled});
   case 'history':return go('worthHistory');
   case 'add':return go('worthEntry');
   case 'save':{
    const bag=amount('bagValue'),nightstand=amount('storageValue');
    if(bag===null||nightstand===null)return warn('Enter both amounts as whole dollars, up to 12 digits each.');
    const filled=$('excludedValue')?.value.trim();
    const excluded=filled?amount('excludedValue'):null;
    if(filled&&(excluded===null||excluded>bag+nightstand))
      return warn('Enter an excluded value between 0 and the combined balance.');
    return save('add',{bag,nightstand,excluded});
   }
   case 'clear':return ask('Delete all net worth snapshots on this PC and turn off auto-scan?','Clear history',()=>save('clear'));
  }
 }
 return {page,set,action};
})();
