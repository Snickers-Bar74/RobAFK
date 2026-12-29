const priceUI=(()=>{
 let book,unknown=[],warning='',editing,query='',tier='All rarities',position=0;
 const tiers=['All rarities','Common','Uncommon','Epic','Legendary','Exotic'];
 let duplicate=new Set(),sets={},members=new Map(),collection='',hidden=false;
 let draft,full,tab='Labels',seq=0,timer,preview='';
 const mark='<svg aria-hidden="true" class="lootMark" width="15" height="15" viewBox="0 0 21 21"><path fill="currentColor" d="M0 0h18q3 0 3 3v18Z"/><path stroke="#04252a" stroke-width="2" fill="none" d="m11 6 3 2 4-4"/></svg>';
 const listSets=(value,overlay=false)=>Object.entries({...overlay?{Off:'Off',All:'All collections'}:{'':'All items',All:'All collections'},
  ...Object.fromEntries(Object.keys(sets).map(name=>[name,name]))}).map(([v,label])=>'<option value="'+esc(v)+'" '+(value===v?'selected':'')+'>'+esc(label)+'</option>').join('');
 const buttons=(id,options,current)=>'<div class="segments lootSegments">'+options.map(v=>active(btn('price:'+id+':'+v,v,''),v===current)).join('')+'</div>';
 const money=n=>'$'+n.toLocaleString('en-US');
 const thumbnail=r=>!r.icon?'<span class="priceSize">'+r.cols+'×'+r.rows+'</span>':'<img width="54" height="36" alt="" src="data:image/png;base64,'+r.icon+'">';
 const saved=r=>book.items.some(item=>item.id===r.id);
 const toggle=()=>tog('price:toggle',book.enabled,'Show stack prices in game');
 const shortcut=()=>'<div class="row priceShortcut">'+btn('price:open','Stack prices '+icon('arrow',15),'link')+'<em></em>'+toggle()+'</div>';
 function set(m){
  if(m.type==='lootPreview'){
   if(screen==='lootEditor'&&seq===m.seq){
    preview='data:image/png;base64,'+m.png;
    $('lootPreview').src=preview;
   }
   return;
  }
  hidden=!!m.pricesHidden;
  if(m.type==='lootHidden'){if(screen==='prices')render();return}
  if(m.sets){
   sets=m.sets;members.clear();
   for(const [name,requirements] of Object.entries(sets))for(const [key,count] of Object.entries(requirements)){
    if(!members.has(key))members.set(key,[]);
    members.get(key).push({name,count});
   }
  }
  book=m.prices;unknown=m.unpriced;warning=m.pricesWarning;
  const seen=new Set();
  duplicate.clear();
  for(const r of book.items){
   const label=r.name+' '+r.tier;
   if(seen.has(label))duplicate.add(label);
   seen.add(label);
  }
  if(m.type==='init')return;
  if(m.saved&&['priceEdit','confirm','lootEditor'].includes(screen))go('prices');
  else if(screen==='prices'||screen==='worth')render();
 }
 function detail(r){
  if(!r.key)return r.tier;
  const variant=duplicate.has(r.name+' '+r.tier)?r.key.replaceAll('_',' '):r.group;
  return r.tier+' · '+variant;
 }
 function list(items,known){
  return items.map(r=>{
   const uses=members.get(r.key);
   const desc=collection&&uses?uses.filter(u=>collection==='All'||u.name===collection).map(u=>u.name+' ×'+u.count).join(' · '):detail(r);
   return btn('price:edit:'+r.id,thumbnail(r)+'<span class="overflow">'+(uses?mark:'')+esc(r.name||'New item')+
    '<small>'+esc(desc)+'</small></span><em></em><b>'+(known?money(r.price):'Set price')+'</b>'+icon('pen',14),'priceItem');
  }).join('');
 }
 function requirements(r){
  const uses=members.get(r.key);
  if(!uses)return '';
  return '<div class="lootUses">'+uses.map(u=>'<div class="flex">'+mark+esc(u.name)+'<em></em><b>×'+u.count+'</b></div>').join('')+
   '<small>Quantity required for each collection.</small></div>';
 }
 function results(){
  const terms=query.toLowerCase().trim().split(/\s+/);
  function matches(r){
   if(collection==='All'&&!members.has(r.key)||collection&&collection!=='All'&&!sets[collection]?.[r.key])return false;
   const text=[r.name,r.tier,r.group,r.key,...(members.get(r.key)||[]).map(u=>u.name)].join(' ').toLowerCase();
   return (tier===tiers[0]||r.tier===tier)&&terms.every(s=>text.includes(s));
  }
  const extra=unknown.filter(matches),rates=book.items.filter(matches);
  return (extra.length?'<div class="priceLabel">Unpriced items</div>'+list(extra,false):'')+
   (rates.length?'<div class="priceLabel">Price per item · '+rates.length+' of '+book.items.length+'</div>'+list(rates,true):'')+
   (rates.length||extra.length?'':'<p class="info">No matches. Try a shorter name or a different rarity.</p>');
 }
 document.addEventListener('input',e=>{
  if(!['priceQuery','priceTier','priceCollection'].includes(e.target.id))return;
  collection=$('priceCollection').value;
  query=$('priceQuery').value;tier=$('priceTier').value;position=0;
  $('priceList').innerHTML=results();$('priceList').scrollTop=0;
 });
 const palette={common:'#D9DDE1',uncommon:'#63D98F',epic:'#B79CF6',legendary:'#F4C452',exotic:'#FF6B63'};
 const styles={Minimal:[10,55,'Left',false],'Plain ink':[13.5,100,'Left',false],Detailed:[15,95,'Center',true]};
 function requestPreview(){
  clearTimeout(timer);
  const n=++seq;
  timer=setTimeout(()=>{if(screen==='lootEditor')send('prices',{op:'preview',options:draft,full,seq:n})},40);
 }
 function control(label,widget){return '<div class="lootControl"><span>'+label+'</span><em></em>'+widget+'</div>'}
 function slider(key,label,min,max,unit){
  return control(label,'<input type="range" step="'+(key==='size'?.5:1)+'" aria-label="'+label+'" min="'+min+'" max="'+max+'" value="'+draft[key]+'" data-loot="'+key+'">'+
   '<output id="out-'+key+'">'+draft[key]+unit+'</output>');
 }
 function dollars(key,label){
  return control(label,'<span class="lootCash">$<input aria-label="'+label+'" inputmode="numeric" maxlength="11" value="'+draft[key].toLocaleString('en-US')+'" data-loot="'+key+'"></span>');
 }
 function editor(){
  let body='';
  if(tab==='Labels'){
   const preset=Object.keys(styles).find(k=>styles[k].join()===[draft.size,draft.opacity,draft.align,full].join());
   body=buttons('preset',Object.keys(styles),preset)+
    control('Display',buttons('display',['Stack total','Per slot'],draft.perSlot?'Per slot':'Stack total'))+
    control('Position',buttons('align',['Left','Center','Right'],draft.align))+
    slider('size','Font size',10,15,' px')+slider('opacity','Outline opacity',35,100,'%')+
    control('Full amounts',tog('price:flip:full',full,'Full amounts'))+
    control('Solo sale total (+50%)',tog('price:flip:solo',draft.solo,'Solo sale total (+50%)'));
  }else if(tab==='Highlights'){
   body=control(mark+'Collection items','<select class="field" aria-label="Mark collection items" data-loot="collection">'+listSets(draft.collection,true)+'</select>')+
    '<p class="sub">Folded corners stay visible below the price minimum.</p>'+
    dollars('minimum','Minimum per slot')+dollars('highlight','Gold dot from')+
    '<p class="sub">Both use dollars per occupied slot. Set either to 0 to turn it off.</p>'+
    control('Pulse on Exotic items',tog('price:flip:pulse',draft.pulse,'Pulse on Exotic items'));
  }else{
   body=tiers.slice(1).map(t=>{
    const k=t.toLowerCase();
    return control(t,'<output id="out-'+k+'">'+draft[k]+'</output><input type="color" aria-label="'+t+' color" data-loot="'+k+'" value="'+draft[k]+'">');
   }).join('')+btn('price:resetColors','Restore rarity colors','link lootReset');
  }
  return panel(chromeBar('Customize overlay')+
   '<img class="lootPreview" id="lootPreview" alt="Sample inventory with your current labels" '+(preview?'src="'+preview+'"':'')+'>'+
   '<div class="lootLegend">'+mark+'Collection <i></i> High value<em></em>Price by rarity</div>'+
   buttons('tab',['Labels','Highlights','Colors'],tab)+
   '<div class="lootBody">'+body+'</div>'+
   '<p class="sub lootHelp">Press <kbd>Ctrl + Shift + H</kbd> in game to hide or show labels.</p>'+
   actions(btn('back','Cancel'),main('price:apply','Apply changes')),'prices lootEditor');
 }
 document.addEventListener('input',e=>{
  const el=e.target,key=el.dataset?.loot;
  if(!key||screen!=='lootEditor')return;
  if(key==='minimum'||key==='highlight'){
   const digits=el.value.replace(/[^0-9]/g,'').slice(0,9);
   el.value=digits;draft[key]=Number(digits);
  }else if(key==='collection')draft[key]=el.value;
  else if(el.type==='color'){
   draft[key]=el.value.toUpperCase();$('out-'+key).textContent=draft[key];
  }else{
   draft[key]=Number(el.value);$('out-'+key).textContent=el.value+(key==='opacity'?'%':' px');
  }
  requestPreview();
 });
 document.addEventListener('focusout',e=>{
  if(e.target.closest?.('.lootCash'))e.target.value=Number(e.target.value).toLocaleString('en-US');
 });
 function page(){
  if(screen==='lootEditor')return editor();
  if(screen==='priceEdit'){
   const r=editing,custom=r.id.startsWith('local-');
   const reset=custom?(saved(r)?btn('price:remove','Remove'):''):btn('price:reset','Use default');
   return panel(chromeBar(saved(r)?'Edit unit price':'Price a new item')+
    '<div class="row spaced">'+thumbnail(r)+'<b class="overflow">'+esc(r.name||'New item')+'</b><em></em><small>'+esc(r.tier)+'</small></div>'+
    (r.key?'<div class="sub">'+esc(r.group)+' · '+r.cols+'×'+r.rows+' · '+esc(r.key)+'</div>':'')+
    requirements(r)+
    (custom?field('priceName','Item name',r.name):'')+
    '<label>Value per item ($)<input id="priceUnit" inputmode="numeric" class="field" maxlength="11" value="'+(saved(r)?r.price:'')+'"></label>'+
    '<p class="info">'+(r.tier==='Exotic'?'Keep the icon and both lower corners visible for Exotic detection.':
      'This item takes '+(r.cols*r.rows)+' slot'+(r.cols*r.rows===1?'':'s')+'. Only this variant will change.')+'</p>'+
    actions(reset||btn('back','Cancel'),main('price:save','Save price')),'prices');
  }
  return panel(chromeBar('Stack prices','<small>Show in game</small>'+toggle())+
   (warning||hidden?'<p class="info">'+esc(warning||'Labels hidden. Press Ctrl + Shift + H in game to show them.')+'</p>':'')+
   '<div class="row priceStyle">'+btn('price:editor',icon('pen',14)+'Customize','link')+'<em></em>Full amounts<span class="priceExample"><b>$</b>'+(book.fullAmounts?'60,000':'60K')+'</span>'+tog('price:format',!!book.fullAmounts,'Full amounts')+'</div>'+
   '<div class="priceFilter"><input type="search" class="field" id="priceQuery" aria-label="Search items" placeholder="Search items or categories" value="'+esc(query)+'">'+
   '<select class="field" id="priceTier" aria-label="Filter by rarity">'+tiers.map(t=>'<option '+(tier===t?'selected':'')+'>'+t+'</option>').join('')+'</select></div>'+
   '<div class="lootFind">'+mark+'<select id="priceCollection" class="field" aria-label="Filter by collection">'+listSets(collection)+'</select></div>'+
   '<div class="priceList" id="priceList">'+results()+'</div>'+
   '<p class="sub">A folded corner means an item can be turned in. Choose an item to see the required quantities.</p>'+
   actions(btn('price:refresh','Refresh list'),main(book.enabled?'hide':'price:toggle',book.enabled?'Hide popup':'Enable overlay')),'prices');
 }
 function action(key){
  const [,op,id]=key.split(':');
  const change=(op,extra={})=>send('prices',{op,...extra});
  switch(op){
   case 'editor':draft=structuredClone(book.overlay);full=book.fullAmounts;tab='Labels';preview='';position=$('priceList').scrollTop;return go('lootEditor');
   case 'tab':tab=id;return render();
   case 'display':draft.perSlot=id==='Per slot';return render();
   case 'align':draft.align=id;return render();
   case 'preset':{
    const [size,opacity,align,all]=styles[id];Object.assign(draft,{size,opacity,align});full=all;return render();
   }
   case 'flip':if(id==='full')full=!full;else draft[id]=!draft[id];return render();
   case 'resetColors':Object.assign(draft,palette);return render();
   case 'apply':return change('style',{options:draft,full});
   case 'open':collection='';query='';tier=tiers[0];position=0;go('prices');return change('list');
   case 'refresh':return change('list');
   case 'format':return change('format',{full:!book.fullAmounts});
   case 'toggle':return change('toggle',{enabled:!book.enabled});
   case 'edit':position=$('priceList').scrollTop;editing=book.items.concat(unknown).find(r=>r.id===id);return go('priceEdit');
   case 'reset':return change('reset',{id:editing.id});
   case 'remove':return ask('Remove this custom item and its saved price?','Remove',()=>change('remove',{id:editing.id}));
   case 'save':{
    const name=($('priceName')?.value??editing.name).trim(),s=$('priceUnit').value.trim().replace(/^\$\s*/,'');
    if(!name||name.length>40)return warn('Enter an item name up to 40 characters.');
    if(!/^(?:\d{1,9}|\d{1,3}([., ])\d{3}(?:\1\d{3})?)$/.test(s))return warn('Enter a whole dollar value up to 999,999,999.');
    return change('save',{id:editing.id,name,price:Number(s.replace(/[., ]/g,''))});
   }
  }
 }
 return {set,page,action,shortcut,solo:()=>book?.overlay?.solo!==false,restore:()=>{if(screen==='lootEditor')requestPreview();else $('priceList').scrollTop=position}};
})();
