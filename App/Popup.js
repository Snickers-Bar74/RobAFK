const paths={
close:'M6 6l12 12M6 18 18 6',arrow:'M4 12h16m-6-6 6 6-6 6',
back:'M20 12H4m7-7-7 7 7 7',down:'M6 9l6 6 6-6',pen:'M4 16 17 3l4 4-13 13-5 1zM14 6l4 4',clock:'M21 12a9 9 0 1 1-18 0 9 9 0 1 1 18 0M12 6v6l4 2',jump:'M4 20h16M12 16V3M6 9l6-6 6 6M5 13v2m14-2v2',repeat:'M3 11V9q0-4 4-4h13m-4-4 4 4-4 4M21 13v2q0 4-4 4H4m4-4-4 4 4 4',play:'M6 4Q6 2 8 3L21 11Q22 12 21 13L8 21Q6 22 6 20Z',pause:'M6 4h4v16H6zM14 4h4v16h-4z',stop:'M5 5h14v14H5z',plus:'M4 12h16M12 4v16',check:'M3 12l6 6L21 6',mouse:'M5 9a7 7 0 1 1 14 0v6a7 7 0 1 1-14 0zM12 6v4',flag:'M5 21V3l14 4-14 6',expand:'M4 10V4h6m4 0h6v6M4 14v6h6m4 0h6v-6',trash:'M3 6h18M6 6l1 15h10l1-15M9 6V3h6v3m-5 4v7m4-7v7',return:'M20 5v6a4 4 0 0 1-4 4H4m5-5-5 5 5 5',more:'M5 12v.2M12 12v.2M19 12v.2',next:'M5 5l10 7-10 7zM18 5v14'};
paths.target='M3 9V5a2 2 0 0 1 2-2h4m6 0h4a2 2 0 0 1 2 2v4m0 6v4a2 2 0 0 1-2 2h-4m-6 0H5a2 2 0 0 1-2-2v-4m6-3h6m-3-3v6';
paths.store='M3 10h18v10H3zM2 10l3-6h14l3 6M9 14h6';
const icon=(k,s=17)=>'<svg aria-hidden="true" width="'+s+'" height="'+s+'" viewBox="0 0 24 24" fill="'+(['play','pause','stop'].includes(k)?'currentColor':'none')+'" stroke="currentColor" stroke-width="'+(k=='more'?3.5:1.8)+'" stroke-linejoin="round" stroke-linecap="round"><path d="'+paths[k]+'"/></svg>';
const esc=s=>String(s).replaceAll('&','&amp;').replaceAll('<','&lt;').replaceAll('>','&gt;').replaceAll('"','&quot;');
const btn=(act,t,c='pill',tip='')=>'<button class="'+c+'" data-act="'+act+'" '+(tip?'title="'+tip+'" aria-label="'+tip+'"':'')+'>'+t+'</button>';
const dot='<i class="dot"></i>',brand='<svg class="routeMark" aria-hidden="true" width="21" height="21" viewBox="110 167 1004 1004" fill="currentColor"><path d="M321 254H846C983 254 1095 360 1095 500C1095 642 980 756 838 756H759L1049 1053Q1068 1086 1033 1086H862Q829 1086 807 1064L537 788Q511 764 476 764H154C130 764 124 746 136 728L210 621Q237 583 297 583H817C921 583 921 437 821 437H178C160 437 157 426 166 414L256 285Q279 254 321 254Z"/></svg>';
const closeButton=()=>btn('hide',icon('close',20),'icon close','Close popup');
const toolsMenu=()=>btn('worth:open','Net worth','link')+visualMenu();
const visualMenu=()=>typeof displayUI==='undefined'?'':btn('visuals','Visuals','link visualLink'+(displayUI.isOn()?' visualOn':''));
const chromeBar=(name='',tools='')=>'<header>'+(name?btn('back',icon('back',19),'icon','Back')+'<span class="pageTitle">'+name+'</span>':brand+'<span class="brandName">RobAFK</span>')+'<em></em>'+(!name&&screen==='home'?toolsMenu():tools)+closeButton()+'</header>';
const panel=(body,cls='')=>'<section class="panel '+cls+'">'+body+'</section>';
const row=(i,label,v)=>'<div class="row">'+icon(i,18)+label+'<em></em>'+v+'</div>';
const tog=(a,x,t)=>'<button class="switch" data-act="'+a+'" role="switch" aria-label="'+t+'" aria-checked="'+x+'"></button>';
const select=(key,title,options,current)=>'<div class="select"><select aria-label="'+title+'" data-field="'+key+'">'+options.map(x=>'<option '+(x==current?'selected':'')+'>'+x+'</option>').join('')+'</select>'+icon('down',14)+'</div>';
const field=(key,title,value,type='text')=>'<label>'+title+'<input class="field" id="'+key+'" type="'+type+'" value="'+esc(value)+'" '+(type=='number'?'min="0.01" step="any"':'maxlength="50"')+'></label>';
const actions=(x,y,z='')=>'<div class="actions">'+x+y+z+'</div>';
const main=(a,t)=>btn(a,t,'pill primary');

const $=id=>document.getElementById(id);
const send=(action,data={})=>window.chrome.webview.postMessage({action,...data});
const createRoute=(name,count=6)=>({name,note:'Start at the door, facing Table 1',motion:false,deposit:false,minutes:30,delay:5,limit:0,parts:Array.from({length:count+1},()=>[])});
const duration=p=>p.reduce((n,s)=>Math.max(n,Math.max(0,n-s.overlap)+s.ms),0);
const total=r=>r.parts.reduce((n,p)=>n+duration(p),0);
const tm=n=>[Math.floor(n/60),n%60].map(t=>String(t).padStart(2,'0')).join(':');
const seconds=n=>+(n/1000).toFixed(3);
const names={W:'Move forward',A:'Move left',S:'Move back',D:'Move right',E:'Interact',Wait:'Wait',Move:'Mouse movement',Space:'Jump',Shift:'Sprint',Ctrl:'Crouch'};
let db,keys,jumps,draft,original,editId=-1,section=0,step=0,screen='home',notice='',confirmation='',status={},kind='',retake=-1,marker=0,returnTo='home',afterSave=null,scroll=0;
const hot=i=>'F'+db.keys[i];
const current=()=>db.routes[db.active];
const title=(r,i)=>i===r.parts.length-1?'Return':r.deposit&&i===r.parts.length-2?'Deposit':'Table '+(i+1);
const active=(b,on)=>b.replace('<button','<button aria-pressed="'+on+'"');
const message=()=>'<div class="notice"><span>'+esc(notice)+'</span>'+btn('dismiss',icon('close',15),'icon','Dismiss')+'</div>';
const startLabel=r=>r.delay===-1?'One interval':r.delay===5?'5 seconds':(r.delay/60).toFixed(2).replace(/\.?0+$/,'')+' min';
function settingsFooter(){
 return '<div class="foot">'+btn('settings',winter.extra('gear')+'Settings','link')+'<em></em>'+btn('jump','Jump only','link')+'<span>·</span>'+hot(3)+' stops all</div>'
}
function builtInMacro(){
 const r=profiles.find(p=>p.builtIn);
 if(!r)return '';
 return btn('selectRoom:'+r.id,'<div>'+esc(r.name)+' + nightstand<small>Built-in macro · Automatic scaling</small></div><em></em>'+icon('arrow'),'route');
}
function home(){
 let r=current();
 if(!r)return panel(chromeBar()+modeTabs()+'<div class="surface library spaced">'+builtInMacro()+'</div><h2 class="spaced">Record your own route</h2><p class="info">Start in a corner, visit each table, then walk back to the same spot.</p><div class="surface spaced">'+row('flag','Mark next table','<kbd>'+hot(1)+'</kbd>')+row('check','Finish and review','<kbd>'+hot(2)+'</kbd>')+'</div>'+actions(btn('manual',icon('plus',15)+'Build manually'),main('new',dot+'Record new'))+settingsFooter());
 let options=['30 min','1 hour',r.minutes===30||r.minutes===60?'Custom':+r.minutes.toFixed(2)+' min'].map((x,i)=>active(btn(['half','hour','other'][i],x,''),[r.minutes===30,r.minutes===60,![30,60].includes(r.minutes)][i])).join('');
 let length=Math.ceil(total(r)/1000);
 let delays=[...new Set(['5 seconds','One interval',startLabel(r),'Custom…'])];
 return panel(chromeBar()+modeTabs()+'<div class="summary flex"><div>'+btn('library','<span>'+esc(r.name)+'</span>'+icon('down',17),'name','Choose saved route')+'<div class="sub">'+countOf(r)+(countOf(r)===1?' table':' tables')+' &nbsp;·&nbsp; '+Math.floor(length/60)+'m '+length%60+(r.smart?.enabled?'s recorded':'s per run')+'</div></div><em></em>'+btn('edit',icon('pen',15)+'Edit')+'</div>'+
 '<div class="sub startnote">'+icon('flag',15)+'<span class="overflow" title="'+esc(r.note)+'">'+esc(r.note||'Line up at your starting position')+'</span></div><div class="surface">'+
 row('repeat','Repeat every','')+'<div class="segments">'+options+'</div>'+
 row('clock','Start after',select('delay','Start after',delays,startLabel(r)))+
 (r.deposit?row('next','Auto deposit',r.smart?.enabled?'<small>On with Smart farming</small>':tog('autoDeposit',!!r.autoDeposit,'Auto deposit')):'')+
 row('flag','Smart farming',btn('smart',(r.smart?.enabled?'On':'Off')+' '+icon('down',14),'link'))+row('jump','Anti-AFK jump <small>Every 2 min</small>',tog('afk',db.afk,'Anti-AFK jump'))+'</div>'+
 actions(btn('new',dot+'Record new'),main('run','Start loop'+icon('arrow',17)))+
 '<div class="foot">'+btn('settings',winter.extra('gear')+'Settings','link')+(r.deposit?btn('depositNow','Deposit now','link'):'')+'<em></em>'+btn('limit',r.limit?'Stop after '+r.limit+(r.limit===1?' run':' runs'):'No run limit','link')+'<span>·</span>'+hot(3)+' stops all</div>');
}
function library(){
 return panel(chromeBar('Saved routes')+'<div class="surface library spaced">'+builtInMacro()+db.routes.map((r,i)=>btn('load:'+i,'<div class="overflow">'+esc(r.name)+'<small>'+countOf(r)+' tables · '+tm(Math.floor(total(r)/1000))+'</small></div><em></em>'+(i===db.active?icon('check'):''),'route')).join('')+'</div>'+actions(btn('manual','Build manually'),main('new',dot+'Record new')))
}
function dropdown(id,text,items,chosen){
 return '<label>'+esc(text)+'<select class="field" id="'+id+'">'+items.map(x=>'<option '+(x===chosen?'selected':'')+'>'+esc(x)+'</option>').join('')+'</select></label>'
}
function setup(){
 let creating=screen==='new'||screen==='manual';
 return panel(chromeBar(creating?(screen==='new'?'New recording':'New route'):'Route details')+field('name','Route name',draft.name)+field('note','Starting position',draft.note)+'<div class="surface">'+
 row('flag','Tables',select('count','Number of tables',[1,2,3,4,5,6],countOf(draft)))+row('next','Deposit before return',tog('deposit',!!draft.deposit,'Include deposit'))+
 row('mouse','Record mouse movement',tog('motion',draft.motion,'Record mouse movement'))+'</div>'+
 '<p class="info">'+(draft.motion?'Capture relative mouse movement, clicks and gameplay keys.':'Capture clicks and gameplay keys. Keep the camera fixed.')+'</p>'+
 (creating?'':'<div class="inline">'+btn('duplicate','Save as copy')+(editId>=0?btn('delete','Delete route'):'')+'</div>')+
 (screen==='new'?'<p class="info">Recording begins 3 seconds after ROB RUN has focus. Press '+hot(1)+' after each table, '+(draft.deposit?'again after depositing, ':'')+'walk back, then press '+hot(2)+' to review.</p>':'')+
 actions(btn('back','Cancel'),screen==='new'?main('capture',dot+'Start recording'):main('detailsDone','Continue')));
}
function editor(){
 let p=draft.parts[section];
 let tabs='<div class="tables">'+draft.parts.map((_,i)=>active(btn('part:'+i,i>=countOf(draft)?title(draft,i):i+1,i===countOf(draft)&&draft.deposit?'deposit':'','Edit '+title(draft,i)),i===section)).join('')+'</div>';
 let steps=p.map((s,i)=>'<div><kbd>'+(s.key==='Wait'?icon('clock',14):s.key.includes('click')||s.key==='Move'?icon('mouse',14):esc(s.key))+'</kbd>'+
 btn('step:'+i,'<span class="overflow">'+esc(names[s.key]||s.key)+(s.overlap?' ↔':'')+'</span>','overflow')+
 '<em></em>'+btn('step:'+i,seconds(s.ms)+' s','val')+btn('step:'+i,icon('more',16),'icon','Edit step '+(i+1))+'</div>').join('');
 return panel(chromeBar('Edit route')+'<div class="flex title">'+btn('rename','<span class="overflow">'+esc(draft.name)+'</span>'+icon('pen',15),'nameEdit','Route details')+'<em></em>'+btn('test','Test once','link')+'</div><div class="flex sub">'+icon('flag',15)+'<span class="overflow">'+esc(draft.note)+'</span></div>'+tabs+
 '<div class="flex group">'+title(draft,section)+' &nbsp;<small>'+seconds(duration(p))+' s</small><em></em>'+btn('sectionTest','Test section','link')+btn('retake',icon('repeat',14)+'Re-record','link')+'</div><div class="steps step-list">'+(steps||'<p class="info" style="margin:15px 0">No actions here yet. Add a step or record this section.</p>')+'</div>'+
 actions(btn('add',icon('plus',16)+'Add step'),main('save',icon('check',17)+'Save route'))+'<div class="foot">'+btn('rename','Details','link')+'<em></em>'+btn('split','Auto-split','link')+'<em></em>'+btn('smart','Smart farming','link')+'<em></em>'+btn('duplicate','Save copy','link')+'</div>','editor');
}
function editStep(){
 let p=draft.parts[section],s=p[step],v=s||{key:'Wait',ms:500,overlap:0};
 return panel(chromeBar(s?'Edit step':'Add step')+dropdown('action','Action',keys.filter(k=>v.key==='Move'||k!=='Move'),v.key)+
 '<div class="formgrid">'+field('length','Duration (seconds)',seconds(v.ms),'number')+field('overlap','Overlap (seconds)',seconds(v.overlap),'number')+'</div><p class="sub">Overlap starts this action before the previous actions finish. Use 0 to run in sequence.</p>'+
 (v.key==='Move'?'<p class="info">Changing duration stretches the recorded path.</p>':'')+
 (s?'<div class="inline">'+(step>0?btn('up','Move up'):'')+(step<p.length-1?btn('down','Move down'):'')+btn('insert','Insert after')+btn('move','Move to…')+'</div>':'')+
 actions(s?btn('remove',icon('trash',16)+'Delete'):btn('back','Cancel'),main('update',s?'Apply changes':'Add step')));
}
let version='';
function settings(){
 let list=Array.from({length:11},(_,i)=>'F'+(i+1));
 return panel(chromeBar('Settings · '+esc(version))+winter.choices()+'<div class="inline">'+btn('calibrate','Calibration')+btn('diagnostics','Failure images')+'</div>'+'<div class="surface spaced">'+['Start / pause','Next table','Finish recording','Stop all','Show / hide'].map((label,i)=>row(['repeat','next','check','stop','expand'][i],label,select('key'+i,label,list,hot(i)))).join('')+row('jump','Jump key',select('jump','Jump key',jumps,db.jump))+'</div><p class="info">Use different function keys. Jump only sends one jump every two minutes while ROB RUN has focus.</p>'+actions(btn('jump','Jump only'),main('saveSettings','Save settings')));
}
function tableStrip(p){
 const tiles=Array.from({length:p.tables},(_,i)=>{
  const done=p.collected&(1<<i),waiting=p.growing&(1<<i),active=p.active===i+1;
  const state=done?'harvested':waiting?'growing':active?'current':'pending';
  const text='Table '+(i+1)+' · '+state;
  if(active&&p.fill>0)return '<span class="current filling"><b>'+p.fill+'%</b><progress aria-label="Table '+(i+1)+' harvest" max="100" value="'+p.fill+'"></progress></span>';
  return '<span class="'+(done?'complete':waiting?'growing':'')+(active?' current':'')+'" role="img" aria-label="'+text+'" title="'+text+'">'+
   (done?icon('check',15):waiting?icon('clock',13)+(i+1):i+1)+'</span>';
 });
 return '<div class="progressStops">'+tiles.join('')+'</div>';
}
function pilotStatus(p){
 const bits=n=>n.toString(2).split('1').length-1;
 const growing=bits(p.growing);
 const bag=p.locating&&!status.paused?'Hold still':p.depositing?'At storage':p.carrying?'Carrying bags':p.returning?'Heading back':'';
 return tableStrip(p)+'<div class="foot tracker"><span>'+bits(p.collected)+' of '+p.tables+' harvested'+
  (growing?' · '+growing+' growing':'')+'</span><em></em>'+
  (bag|| (status.transferred?status.transferred+' moved':''))+'</div>'+
  (status.paused&&p.pendingTable?harvestQuestion(p.pendingTable,true):'');
}
function cornerPause(){
 return panel('<header>'+icon('flag',19)+'Paused<em></em>'+closeButton()+'</header>'+
  '<h2 class="spaced">The corner looks different</h2>'+
  '<p class="info">Stand in your usual corner and face the wall'+(room().builtIn?' near 208°':'')+'. Hold still for 5 seconds so RobAFK can remember this view.</p>'+
  actions(main('setStart','Use this corner &amp; start'), '')+
  '<div class="foot">'+btn('resume','Check again · '+hot(0),'link')+'<em></em>'+btn('stop','Stop · '+hot(3),'link')+'</div>','mini cornerPause');
}
function harvestQuestion(table,paused){
 return '<div class="interrupted"><span>Did Table '+table+' finish?</span>'+
  btn((paused?'resumeHarvested:':'confirmTable:')+table,paused?'Yes, resume':'Mark harvested','link')+
  '<small>Otherwise '+(paused?'Resume':'Resume farming')+' will check it again.</small></div>';
}
const blackout=()=>document.documentElement.classList.contains('blackout');
function headline(first,second,clock=false){
 const line=(text,cls='')=>'<span class="'+cls+'" data-ledge="7" data-stretch="semi-expanded">'+esc(text)+'</span>';
 return '<h1 class="headline">'+line(first)+' '+line(second,clock?'clock':'')+'</h1>';
}
let runUntil=null;
// What stops a run long enough to be the headline of its strip.
function liveHold(){
 if(!blackout()||kind!=='pilot'||status.paused&&status.pilot?.canSetStart)return '';
 if(status.paused&&status.message&&status.pilot?.pendingTable)return 'stuck';
 return status.phase==='waiting'&&status.detail!=='Starts in'?'waiting':'';
}
function mini(){
 if(kind==='pilot'&&status.paused&&status.pilot?.canSetStart)return cornerPause();
 if(['learn','map','sample'].includes(kind))return panel('<div class="flex">'+dot+'<div><b>'+(kind==='sample'?'Learn harvest':kind==='map'?'Walk only':'Learn room')+'</b><small>'+esc(status.detail)+'</small></div><em></em><span class="clock">'+tm(status.seconds)+'</span></div>'+
 (status.phase==='learn'?'<p class="info">'+(kind==='sample'?'':status.passed+(kind==='map'?' tables marked':' interactions seen')+' · '+hot(2)+' to finish · ')+hot(3)+' to cancel</p>'+(status.message?'<p class="info">'+esc(status.message)+'</p>':''):actions(btn('stop','Cancel'),'','')),'mini');
 let recording=kind==='record',take=status.phase==='record',titleText=recording?'Recording':kind==='jump'?'Anti-AFK':kind==='test'?'Testing route':kind==='pilot'?room().name:current().name;
 const countdown=kind==='pilot'&&status.phase==='waiting'&&status.detail==='Starts in';
 const detail=countdown?(learningCorner?'Hold still · Saving corner in':'Hold still · Starting in'):status.detail;
 let end=retake!==-1||marker===draft?.parts.length-1;
 let controls=take?actions(btn('finish','Review <kbd>'+hot(2)+'</kbd>'),end?'':main('next',(marker+1>=countOf(draft)?title(draft,marker+1):'Next table')+' <kbd>'+hot(1)+'</kbd>')):
 actions(status.phase==='arming'?(blackout()&&kind==='pilot'?'<button class="pill" disabled>Pause</button>':''):btn(status.paused?'resume':'pause',status.paused?'Resume':'Pause'),btn('stop','Stop all <kbd>'+hot(3)+'</kbd>'));
 const live=blackout()&&kind==='pilot';
 const hold=liveHold(),stuck=hold==='stuck'&&status.pilot.pendingTable,waiting=hold==='waiting';
 if(live){
  titleText=detail.replace(/^Table (\d+) · navigating$/,'Walking to table $1');
 }
 const subtitle=live?(runUntil?'Until '+runUntil:chosenMode()==='once'?'One harvest':'Repeats every '+delayText(room().settings.minutes*60)):take?title(draft,marker):detail;
 const head=waiting||stuck?'<header>'+icon('clock',19)+'<span class="overflow">'+esc(detail)+'</span><em></em>'+closeButton()+'</header>'+
  (waiting?headline('Ready in',tm(status.seconds),true):headline('Stuck at','table '+stuck)):
  '<div class="flex">'+(recording?dot:icon('clock',19))+'<div class="overflow"><b class="overflow">'+esc(titleText)+'</b><small>'+esc(subtitle)+'</small></div><em></em><span class="clock">'+tm(status.seconds)+'</span>'+closeButton()+'</div>';
 return panel(head+
 (status.pilot?pilotStatus(status.pilot):status.guided&&kind!=='pilot'?'<div class="foot">'+(status.depositOnly?'':status.passed+' harvested · ')+status.failed+' failures · '+status.transferred+' stacks moved</div>':'')+(status.message?'<p class="info">'+esc(status.message)+'</p>':'')+
 (runUntil?'<div class="foot">Overnight · until '+esc(runUntil)+'<em></em>'+status.completed+' passes</div>':'')+
 (kind==='run'&&status.completed?'<div class="foot">'+status.completed+' runs completed'+(current().limit?' of '+current().limit:'')+'</div>':'')+controls,'mini'+(live?' live':''))
}
function view(){
 switch(screen){
 case 'prices':case 'priceEdit':case 'lootEditor':return priceUI.page();
 case 'worth':case 'worthHistory':case 'worthEntry':return worthUI.page();
 case 'visuals':return displayUI.page();
 case 'keys':return keysUI.page();
 case 'pilot':return pilotPage();
 case 'roomOptions':return roomOptions();
 case 'rooms':return roomList();
 case 'teach':return teachPage();
 case 'schedule':return schedulePage();
 case 'calibration':return calibration();
 case 'snapshot':return snapshotPage();
 case 'smart':return optionsPage();
 case 'home':return home();
 case 'library':return library();
 case 'editor':return editor();
 case 'step':return editStep();
 case 'settings':return settings();
 case 'new':case 'manual':case 'rename':return setup();
 case 'mini':return mini();
 case 'move':return panel(chromeBar('Move to section')+'<p class="info">Append this step to another section.</p><div class="inline">'+draft.parts.map((p,i)=>section!==i?btn('to:'+i,title(draft,i)):'').join('')+'</div>');
 case 'confirm':return panel(chromeBar('Confirm')+'<p class="info">'+esc(confirmation.text)+'</p>'+actions(btn('back','Cancel'),main('yes',confirmation.label)));
 default:{
  let r=current();
  let [t,l,v]=screen==='interval'?['Custom interval','Minutes between starts',r.minutes]:screen==='limit'?['Run limit','Stop after this many runs (0 for unlimited)',r.limit]:['Start after','Minutes until the first run',r.delay>5?r.delay/60:30];
  return panel(chromeBar(t)+field('value',l,v,'number')+actions(btn('back','Cancel'),main('apply','Apply')));
 }
 }
}
function render(){
 const snowTimes=winter.phases();
 motion.before();
 winter.apply();
 motion.mount(view());
 winter.restore(snowTimes);
 if(screen==='visuals')displayUI.paint();else displayUI.stopPreview();
 if(screen==='snapshot')wireCrop();
 if(screen==='prices'||screen==='lootEditor')priceUI.restore();
 motion.after();
 if(document.querySelector('.step-list'))document.querySelector('.step-list').scrollTop=scroll;
}
function go(page,text=''){screen=page;notice=text;render()}
function warn(t){notice=t;let m=document.querySelector('.notice');if(m)m.remove();$('app').firstElementChild.insertAdjacentHTML('beforeend',message())}
function save(next,done){afterSave=done;send('save',{library:next})}
function change(patch){let next=structuredClone(db);Object.assign(next.routes[next.active],patch);save(next,()=>go('home'))}
function ask(text,label,callback){confirmation={text,label,callback,prev:screen};go('confirm')}
function remember(){draft.name=$('name').value.trim();draft.note=$('note').value.trim()}
function begin(action,r,part=-1){
 if(action==='record'&&!r.name)return warn('Enter a route name.');
 retake=part;returnTo=screen;send(action,{route:r,section:part})
}

function saveDraft(copy){
 if(!draft.name)return warn('Give the route a name in Route details.');
 if(!draft.parts.some(p=>p.some(s=>s.key!=='Wait')))return warn('Add or record a game action before saving.');
 let next=structuredClone(db),r=structuredClone(draft);
 if(copy)r.name=r.name.slice(0,43)+' (copy)';
 next.active=copy||editId<0?next.routes.length:editId;
 next.routes[next.active]=r;
 save(next,()=>{draft=null;go('home')})
}
function back(){
 if(screen==='lootEditor')return go('prices');
 if(screen==='prices'||screen==='priceEdit')return go(screen==='prices'?'worth':'prices');
 if(screen.startsWith('worth'))return worthUI.action('back');
 if(screen==='visuals')return displayUI.back();
 if(screen==='keys'){keysUI.leave();return go('pilot')}
 if(['teach','rooms','schedule','roomOptions'].includes(screen))return go('pilot');
 if(screen==='settings')return go(settingsFrom);
 if(screen==='pilot')return send('hide');
 if(screen==='snapshot'){send('discardRef');photo=null;return go('calibration')}
 if(screen==='calibration')return go(calFrom);
 if(screen==='smart')return go(smartFrom);
 if(screen==='editor'&&original!==JSON.stringify(draft))return ask('Discard unsaved changes to this route?','Discard',()=>go('home'));
 if(screen==='confirm')return go(confirmation.prev);
 if(screen==='move')return go('step');
 if(screen==='rename')draft=beforeRename;
 go(['rename','step'].includes(screen)?'editor':'home')
}
let beforeRename;
function act(key){
 if(key.startsWith('price:'))return priceUI.action(key);
 if(key.startsWith('worth:'))return worthUI.action(key.slice(6));
 if(key==='visuals')return displayUI.open();
 if(key==='keys')return keysUI.open();
 if(key.startsWith('keys:'))return keysUI.action(key.slice(5));
 if(key.startsWith('vis:'))return displayUI.act(key.slice(4));
 let [a,j]=key.split(':'),n=+j;
 if(['new','manual','rename'].includes(screen)&&a!=='back')remember();
 if(document.querySelector('.step-list'))scroll=document.querySelector('.step-list').scrollTop;
 switch(a){
 case 'pilot':case 'roomOptions':case 'rooms':case 'schedule':case 'home':go(a);break;
 case 'teach':walkOnly=true;teachStorage=!!refs.bag;newName='Grow Room '+(profiles.length+1);go('teach');break;
 case 'walkMode':case 'fullMode':newName=$('roomName').value;walkOnly=a==='walkMode';render();break;
 case 'learnStorage':newName=$('roomName').value;teachStorage=!teachStorage;render();break;
 case 'learn':returnTo='pilot';send(walkOnly?'map':'learn',{name:$('roomName').value.trim(),storage:teachStorage});break;
 case 'sample':returnTo='pilot';send('sample',{id:room().id});break;
 case 'farm':startFarm();break;
 case 'mode':farmMode=j;go('pilot');break;
 case 'hours':nightEnd=localTimeAfter(n);go('pilot');break;
 case 'selectRoom':send('selectRoom',{id:j});break;
 case 'setStart':learningCorner=true;send('setStart');break;
 case 'forgetStart':send('forgetStart',{id:room().id});break;
 case 'clearProgress':ask('Forget completed tables for this pass? The learned room will stay saved.','Reset pass',()=>send('clearProgress',{id:room().id}));break;
 case 'resumeHarvested':send(a,{table:n});break;
 case 'confirmTable':send(a,{id:room().id,table:n});break;
 case 'bagEmptied':case 'bagChanged':{
  const emptied=a==='bagEmptied',id=room().id;
  ask(emptied?'Confirm that you moved all harvest bags yourself. Finished tables stay saved.':
   'Discard the old slot positions and scan the bag again when you resume? Finished tables stay saved.',
   emptied?'Bags deposited':'Rescan bag',()=>send('resolveStorage',{id,emptied}));break;
 }
 case 'roomOption':setOptions({[j]:!room().settings[j]});break;
 case 'period':case 'begin':case 'passes':{
  const input=$(a),label=input.closest('label'),custom=j==='custom';
  for(const button of label.parentElement.querySelectorAll('button'))
   button.setAttribute('aria-pressed',String(button.dataset.act===key));
  if(!label.hidden)input.dataset.last=input.value;
  label.hidden=!custom;
  input.value=custom?input.dataset.last:n;
  if(custom){input.focus();input.select()}
  break;
 }
 case 'setSchedule':{
  if(['period','passes','begin'].some(id=>!$(id).value))return warn('Fill in each custom value.');
  let minutes=+$('period').value,limit=+$('passes').value,delay=+$('begin').value;
  if(minutes<.1||minutes>1440||!Number.isInteger(limit)||limit<0||limit>9999||!Number.isInteger(delay)||delay< -1||delay>86400)return warn('Use 0.1–1440 minutes, 0–9999 runs and a whole number of seconds.');
  if(farmMode!=='night')farmMode=limit===1?'once':'repeat';
  setOptions({minutes,limit,delay});break;
 }
 case 'smart':smartFrom=screen;smartDraft=structuredClone((screen==='editor'?draft:current()).smart||defaults());go('smart');break;
 case 'smartOn':case 'shots':
  if(!readSmart())break;
  let toggleKey=a==='smartOn'?'enabled':'screenshot';smartDraft[toggleKey]=!smartDraft[toggleKey];render();break;
 case 'smartSave':
  if(!readSmart())break;
  if(smartFrom==='editor'){draft.smart=smartDraft;go('editor')}else change({smart:smartDraft});break;
 case 'calibrate':
  if(screen==='smart'&&!readSmart())break;
  calFrom=screen;go('calibration');break;
 case 'grab':case 'checkRef':send('calibrate',{key:j,test:a==='checkRef'});break;
 case 'pair':send('calibrate',{key:'harvest',test:false,pair:true});break;
 case 'saveRef':send('reference',{rect,margin:+$('margin').value,threshold:+$('score').value/100});break;
 case 'diagnostics':send('diagnostics');break;
 case 'deposit':
  if(draft.deposit){
   if(draft.parts.at(-2).length)return warn('Move or remove the deposit steps first.');
   draft.parts.splice(-2,1)
  }else draft.parts.splice(-1,0,[]);
  draft.deposit=!draft.deposit;render();break;
 case 'sectionTest':ask('Stand at the beginning of '+title(draft,section)+'. This runs real game actions once, including any transfers.','Test section',()=>{go('editor');begin('test',draft,section)});break;
 case 'split':send('split',{route:draft});break;
 case 'dismiss':notice='';document.querySelector('.notice')?.remove();break;
 case 'hide':send('hide');break;
 case 'back':back();break;
 case 'yes':confirmation.callback();break;
 case 'settings':settingsFrom=screen;winter.edit();go('settings');break;
 case 'winter':winter.update(j);break;
 case 'library':case 'limit':case 'move':go(a);break;
 case 'half':case 'hour':change({minutes:a==='half'?30:60});break;
 case 'afk':save({...db,afk:!db.afk},()=>go('home'));break;
 case 'autoDeposit':change({autoDeposit:!current().autoDeposit});break;
 case 'depositNow':ask('Stand near the closed nightstand. After five seconds RobAFK will look for Open and transfer matching bags. Keep the mouse still.','Deposit now',()=>{
   go('home');
   const r=createRoute('Storage',1);
   r.deposit=true;r.autoDeposit=true;r.parts=[[],[{key:'E',ms:150,overlap:0}],[]];
   begin('test',r,1);
 });break;
 case 'load':save({...db,active:n},()=>go('home'));break;
 case 'other':go('interval');break;
 case 'apply':{
  let v=+$('value').value;
  if(screen==='limit'){
   if(!$('value').value||!Number.isInteger(v)||v<0||v>9999)return warn('Enter a whole number from 0 to 9999.');
   change({limit:v})
  }else{
   if(v<.1||v>1440)return warn('Enter 0.1 to 1440 minutes.');
   change(screen==='interval'?{minutes:v}:{delay:Math.round(v*60)})
  }break
 }
 case 'saveSettings':{
  let selected=k=>document.querySelector('select[data-field="'+k+'"]').value;
  let ks=db.keys.map((_,i)=>+selected('key'+i).slice(1));
  save({...db,...winter.selection(),keys:ks,jump:selected('jump')},()=>go(settingsFrom));break
 }
 case 'edit':case 'manual':case 'new':
  editId=a==='edit'?db.active:-1;
  draft=a==='edit'?structuredClone(current()):createRoute('Grow Room '+(db.routes.length+1));
  original=JSON.stringify(draft);section=0;scroll=0;
  go(a==='edit'?'editor':a);break;
 case 'motion':draft.motion=!draft.motion;render();break;
 case 'rename':beforeRename=structuredClone(draft);go('rename');break;
 case 'detailsDone':
  if(!draft.name)return warn('Enter a route name.');
  section=Math.min(draft.parts.length-1,section);go('editor');break;
 case 'part':scroll=0;section=n;render();break;
 case 'step':case 'add':step=a==='add'?draft.parts[section].length:n;go('step');break;
 case 'insert':draft.parts[section].splice(++step,0,{key:'Wait',ms:250,overlap:0});go('step');break;
 case 'up':case 'down':{
  let p=draft.parts[section];p.splice(step+(a==='up'?-1:1),0,p.splice(step,1)[0]);go('editor');break
 }
 case 'to':draft.parts[n].push(...draft.parts[section].splice(step,1));section=n;scroll=1e7;go('editor');break;
 case 'remove':draft.parts[section].splice(step,1);go('editor');break;
 case 'update':{
  let p=draft.parts[section],old=p[step],key=$('action').value;
  let ms=Math.round(+$('length').value*1000),overlap=Math.round(+$('overlap').value*1000);
  if(ms<1||ms>3600000||overlap<0||overlap>duration(p.slice(0,step)))return warn('Use a duration from 0.001 to 3600 seconds. Overlap cannot exceed the preceding steps.');
  if(!old)scroll=1e7;
  let points=key==='Move'?old.points.map(([t,x,y])=>[Math.round(t*ms/old.ms),x,y]):undefined;
  p[step]={key,ms,overlap,points};go('editor');break
 }
 case 'save':case 'duplicate':saveDraft(a==='duplicate');break;
 case 'delete':ask('Delete the saved route “'+draft.name+'”?','Delete',()=>{
   let next=structuredClone(db);next.routes.splice(editId,1);next.active=0;save(next,()=>go('home'))
 });break;
 case 'capture':case 'retake':begin('record',draft,a==='capture'?-1:section);break;
 case 'test':begin('test',draft);break;
 case 'run':if(current())begin('run',current());else warn('Create a route first.');break;
 case 'jump':begin('jump',createRoute('Jump only',1));break;
 case 'pause':case 'resume':case 'stop':case 'next':case 'finish':send(a);break;
 }
}
document.addEventListener('click',e=>{let b=e.target.closest('[data-act]');if(b)act(b.dataset.act)});
document.addEventListener('mousedown',e=>{if(e.button===0&&!e.target.closest('button')&&e.target.closest('header,.mini .flex')){e.preventDefault();send('drag')}});
document.addEventListener('keydown',e=>{if(e.key==='Escape')act(screen==='home'||screen==='mini'?'hide':'back')});
document.addEventListener('change',e=>{
 let v=e.target.value;
 if(e.target.id==='endTime')nightEnd=v;
 if(e.target.dataset.field==='interval'){
  if(v==='Custom…')go('schedule');
  else setOptions({minutes:Number(v)});
  return;
 }
 if(e.target.dataset.field==='count'){
  remember();let count=+v;
  if(draft.parts.slice(count,countOf(draft)).some(p=>p.length)){e.target.value=countOf(draft);return warn('Move or remove the steps in those tables before reducing the count.')}
  let end=draft.parts.splice(countOf(draft));draft.parts=Array.from({length:count},(_,i)=>draft.parts[i]||[]);draft.parts.push(...end);
 }
 if(e.target.dataset.field==='delay'){
  if(v==='Custom…')go('delay');
  else if(v==='5 seconds'||v==='One interval')change({delay:v==='5 seconds'?5:-1})
 }
});
window.chrome.webview.addEventListener('message',({data:m})=>{
 switch(m.type){
 case 'visibility':document.documentElement.classList.toggle('popupHidden',!m.visible);motion.show(m.visible);break;
 case 'dismissing':motion.dismiss();break;
 case 'split':draft=m.route;section=0;editId=-1;scroll=0;go('editor','Review '+countOf(draft)+' tables'+(draft.deposit?', Deposit':'')+' and Return. Save creates a new route.');break;
 case 'snapshot':{
  photo=m;const r=refs[m.key];
  rect=r&&r.width===m.width&&r.height===m.height?[r.x,r.y,r.w,r.h]:[Math.round(m.width*.4),Math.round(m.height*.45),Math.round(m.width*.2),Math.round(m.height*.1)];
  go('snapshot');break
 }
 case 'refs':refs=Object.fromEntries(m.refs.map(r=>[r.key,r]));break;
 case 'calibration':photo=null;refs=Object.fromEntries(m.refs.map(r=>[r.key,r]));go('calibration',m.message);break;
 case 'visualScene':displayUI.loadScene(m.jpeg);break;
 case 'visualWarning':displayUI.warning(m.message);break;
 case 'visualsSaved':displayUI.saved(m.prefs);break;
 case 'worth':
  worthUI.set(m);
  // Background scans may update the chart while a snapshot is being typed.
  if(screen==='worthEntry'&&!m.manualSaved)break;
  if(screen.startsWith('worth')||screen==='confirm'&&confirmation.prev==='worthHistory')go('worth');
  break;
 case 'prices':case 'lootHidden':case 'lootPreview':priceUI.set(m);break;
 case 'bagKeys':keysUI.set(m);break;
 case 'init':priceUI.set(m);worthUI.set(m);keysUI.set(m);displayUI.init(m);version=m.version;refs=Object.fromEntries(m.refs.map(r=>[r.key,r]));db=m.library;keys=m.keys;jumps=m.jumps;profiles=m.rooms;selected=m.selected||profiles[0]?.id;go(room()&&(m.selected||!current())?'pilot':'home');break;
 case 'rooms':
  if(selected!==m.selected){farmMode=null;nightEnd=null}
  profiles=m.rooms;selected=m.selected;if(screen!=='mini')go(screen==='roomOptions'?'roomOptions':'pilot',m.message);else roomMessage=m.message;break;
 case 'learned':go('pilot',roomMessage);break;
 case 'error':afterSave=null;warn(m.message);break;
 case 'saved':{db=m.library;let f=afterSave;afterSave=null;f?.();break}
 case 'shortcut':if(screen==='home')act('run');else if(screen==='pilot'&&room())act('farm');break;
 case 'started':kind=m.kind;if(kind==='pilot')returnTo='pilot';runUntil=m.until||null;marker=m.section;status={phase:'arming',detail:'Focus ROB RUN',seconds:0,completed:0};go('mini');break;
 case 'status':{
  if(m.status.phase==='running')learningCorner=false;
  const time=document.querySelector('.mini .clock');
  const layout=s=>JSON.stringify({...s,seconds:0,pilot:s.pilot?{...s.pilot,fill:s.pilot.fill>0}:null});
  const same=screen==='mini'&&time&&marker===m.section&&layout(status)===layout(m.status);
  const collected=screen==='mini'&&status?.pilot&&m.status.pilot&&status.completed===m.status.completed
    ?m.status.pilot.collected&~status.pilot.collected:0;
  status=m.status;marker=m.section;
  if(same){
   if(time.textContent!==tm(status.seconds)){
    time.textContent=tm(status.seconds);
    if(time.hasAttribute('data-ledge'))snow.letters();
   }
   const meter=document.querySelector('.filling progress');
   if(meter){meter.value=status.pilot.fill;meter.previousElementSibling.textContent=status.pilot.fill+'%'}
  }
  else {
   go('mini');
   if(collected)document.querySelectorAll('.mini .progressStops span').forEach((tile,i)=>{
    if(collected&(1<<i))tile.classList.add('justCollected');
   });
  }
  break;
 }
 case 'stopped':learningCorner=false;if(runUntil){farmMode=null;nightEnd=null;runUntil=null}if(screen==='mini')go(returnTo,m.message);else if(m.message)warn(m.message);break;
 case 'take':{
  let hasAction=m.parts.some(p=>p.some(s=>s.key!=='Wait'));
  if(hasAction){
   if(m.section<0)m.parts.forEach((p,i)=>draft.parts[i]=p);
   else draft.parts[m.section]=m.parts[0];
  }
  section=Math.max(0,m.section);scroll=0;
  go('editor',hasAction?m.message:'No gameplay inputs captured. Your previous steps are unchanged.');break
 }
 }
});





let refs={},calFrom='home',photo,rect,dragStart,smartFrom='home',smartDraft;
const refInfo={
 start:['Start landmark','At your starting position, select a fixed, detailed object such as a picture frame. Avoid your character and HUD.'],
 hud:['Gameplay HUD','Select a fixed HUD label, such as SHIPMENTS.'],
 harvest:['Ready to harvest','Face a ripe table. Select just the bright Harvest lettering, excluding the border and key.'],
 progress:['Harvest in progress','During the 5-second bar, select the HARVEST heading. Exclude the moving fill.'],
 container:['Container prompt','Select the nightstand name and its Open label.'],
 inventory:['Open nightstand','Select the LARGE NIGHTSTAND heading in the open container.'],
 bag:['Harvest bag icon','Select the inside of one harvest bag icon in your Bag. Avoid the stack number.'],
 grid:['Your Bag grid','Select only the item slots under BAG. Exclude the nightstand and equipment.']
};
const countOf=r=>r.parts.length-(r.deposit?2:1);
const defaults=()=>({enabled:false,retries:3,nudge:70,turn:18,screenshot:true});
function optionsPage(){
 const o=smartDraft,r=smartFrom==='editor'?draft:current();
 const required=Object.keys(refInfo).slice(0,r?.deposit?8:4);
 const missing=required.filter(k=>!refs[k]);
 return panel(chromeBar('Smart farming')+
 '<p class="info">Check the starting view, find each Harvest prompt and wait for the five-second bar to clear. A missed check pauses the route.</p>'+
 '<div class="surface spaced">'+row('check','Smart farming',tog('smartOn',o.enabled,'Smart farming'))+
 row('flag','References',btn('calibrate',missing.length?missing.length+' missing':'Calibrated','link'))+
 row('expand','Save failure screenshots',tog('shots',o.screenshot,'Save failure screenshots'))+'</div>'+
 '<div class="formgrid spaced">'+field('tries','Retries (0–6)',o.retries,'number')+field('nudge','Movement (ms)',o.nudge,'number')+'</div>'+
 field('turn','Camera correction (mouse counts)',o.turn,'number')+
 '<p class="sub">Use 0 to disable a correction. Start with one interaction per table. Auto-split in Edit can separate a continuous recording.</p>'+
 (r?.deposit?'<p class="info">Deposit uses Ctrl-click on detected harvest stacks in your Bag. Other recorded inventory actions are skipped.</p>':'')+
 actions(btn('diagnostics','Failure images'),main('smartSave','Apply')),'smart');
}
function readSmart(){
 let values=['tries','nudge','turn'].map(k=>$(k).value.trim()===''?NaN:+$(k).value);
 if(values.some((v,i)=>!Number.isInteger(v)||v<0||v>[6,250,100][i])){
  warn('Use whole numbers. Maximums are 6 retries, 250 ms and 100 mouse counts.');return false;
 }
 [smartDraft.retries,smartDraft.nudge,smartDraft.turn]=values;
 return true;
}
function calibration(){
 return panel(chromeBar('Calibration')+
 '<p class="info">For both harvest views, press '+hot(1)+' at the ready prompt, start harvesting, then '+hot(2)+' as the bar fills. Select the lettering in each image.</p>'+
 actions(main('pair','Capture both harvest views'),'')+
 '<p class="info">For individual checks, pick a view below and press '+hot(2)+' in the game. '+hot(3)+' cancels.</p>'+
 '<div class="surface refList">'+Object.entries(refInfo).map(([k,[name]])=>'<div class="row">'+(refs[k]?icon('check'):icon('plus'))+name+'<em></em>'+(refs[k]?btn('checkRef:'+k,'Test','link'):'')+btn('grab:'+k,refs[k]?'Replace':'Set','link')+'</div>').join('')+'</div>'+
 '<p class="sub">Start and HUD are used for navigation. The last four references are for automatic deposits. Saved only on this PC.</p>'+actions(main('back','Done'),''));
}
function snapshotPage(){
 return panel(chromeBar(refInfo[photo.key][0])+'<p class="info">'+refInfo[photo.key][1]+'</p>'+
 '<div class="crop" id="crop"><img draggable="false" id="shot" src="data:image/png;base64,'+photo.image+'"><span id="selection"></span></div>'+
 '<canvas width="337" height="85" class="zoom" id="zoom"></canvas><p class="sub" id="sizeText"></p>'+
 '<div class="formgrid">'+field('margin','Search radius (px)',refs[photo.key]?.margin??(photo.key==='start'?42:8),'number')+field('score','Minimum match (%)',Math.round((refs[photo.key]?.threshold??.8)*100),'number')+'</div>'+
 actions(btn('back','Cancel'),main('saveRef','Save reference')));
}
function drawCrop(){
 const el=$('selection'),[x,y,w,h]=rect;
 if(!el)return;
 Object.assign(el.style,{left:x*100/photo.width+'%',top:y*100/photo.height+'%',width:w*100/photo.width+'%',height:h*100/photo.height+'%'});
 const c=$('zoom'),g=c.getContext('2d'),ratio=Math.min(c.width/w,c.height/h);
 g.clearRect(0,0,c.width,c.height);
 if(w&&h&&$('shot').naturalWidth)g.drawImage($('shot'),x,y,w,h,(c.width-w*ratio)/2,(c.height-h*ratio)/2,w*ratio,h*ratio);
 $('sizeText').textContent='Drag to select · '+w+' × '+h+' px';
}
function wireCrop(){
 let el=$('crop');
 const pos=e=>{let b=el.getBoundingClientRect();return [Math.round(Math.min(1,Math.max(0,(e.clientX-b.left)/b.width))*photo.width),Math.round(Math.min(1,Math.max(0,(e.clientY-b.top)/b.height))*photo.height)]};
 el.onpointerdown=e=>{el.setPointerCapture(e.pointerId);dragStart=pos(e)};
 el.onpointermove=e=>{
  if(!dragStart)return;
  const [a,b]=dragStart,[x,y]=pos(e);
  rect=[Math.min(x,a),Math.min(y,b),Math.abs(x-a),Math.abs(y-b)];drawCrop()
 };
 el.onpointerup=el.onpointercancel=()=>dragStart=null;
 $('shot').onload=drawCrop;drawCrop()
}










let profiles=[],selected='',teachStorage=true,walkOnly=true,newName='',roomMessage='';
const room=()=>profiles.find(r=>r.id===selected)||profiles[0];
const setOptions=patch=>send('roomSettings',{id:room().id,settings:{...room().settings,...patch}});
const modeTabs=()=>'<div class="segments modeTabs">'+active(btn('home','Macros',''),screen==='home')+active(btn('pilot','Autopilot',''),screen==='pilot')+'</div>';
let farmMode=null,nightEnd=null,learningCorner=false,settingsFrom='home';
const chosenMode=()=>farmMode||(room().settings.limit===1?'once':'repeat');
const delayText=seconds=>seconds===0?'Immediately':seconds<60?seconds+' sec':seconds%3600===0?seconds/3600+' hr':+(seconds/60).toFixed(2)+' min';
function startFarm(){
 const r=room(),mode=chosenMode();
 const request={id:r.id,mode};
 if(mode==='night'){
  const end=new Date($('endTime').value).getTime(),left=end-Date.now();
  if(!Number.isFinite(end)||left<60000||left>16*3600000)return warn('Choose a stop time between one minute and 16 hours from now.');
  request.until=Math.floor(end/1000);
 }
 returnTo='pilot';learningCorner=false;
 send(mode==='once'&&!r.settings.waitForAll?'singleTrip':'pilot',request);
}
function positionGuide(r){
 const o=r.settings;
 if(r.inStorage&&!o.deposit)return '<p class="info">Enable Auto deposit in Options to finish unloading your bag.</p>';
 if(r.unloaded)return '<p class="info">Your bag is empty. Resume at the nightstand or the starting corner.</p>';
 if(r.carrying&&o.deposit)return '<p class="info">Your harvest is saved. Face the nightstand or leave it open, then resume.</p>';
 return '<div class="guide"><svg aria-hidden="true" width="38" height="38" viewBox="0 0 40 40" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linejoin="round">'+
  '<path d="M3 13 20 5 37 13V29L20 21 3 29Z" fill="#ffffff0d"/><path d="M20 5V21"/><path d="m20 24 6 12-6-3-6 3z" fill="currentColor"/></svg>'+
  '<div><b>Stand in your usual corner</b><p>Face the wall and hold still.</p></div></div>';
}
function quickInterval(minutes){
 const choices=[...new Set([15,30,60,minutes])].sort((a,b)=>a-b);
 return '<div class="select"><select aria-label="Harvest interval" data-field="interval">'+
  choices.map(m=>'<option value="'+m+'"'+(m===minutes?' selected':'')+'>'+delayText(m*60)+'</option>').join('')+
  '<option>Custom…</option></select>'+icon('down',14)+'</div>';
}
function pilotPage(){
 const r=room(),top='<header>'+brand+'<span class="brandName">RobAFK</span><em></em>'+toolsMenu()+btn('home','Macros','link')+closeButton()+'</header>';
 if(!r)return panel(top+'<h2 class="spaced">Walk your room once</h2>'+actions(main('teach','Map room'),'')+settingsFooter());
 const mode=chosenMode(),o=r.settings,done=r.collected.toString(2).split('1').length-1;
 const resume=!!(done||r.carrying||r.pendingTable);
 const label=resume?'Resume farming':mode==='night'?'Start overnight':'Start farming';
 const delay=mode==='night'||(mode==='once'&&!o.waitForAll)?5:o.delay===-1?o.minutes*60:o.delay;
 const schedule=mode==='once'?'':row('repeat','Harvest every',quickInterval(o.minutes));
 const description=mode==='once'?(o.waitForAll?'Stops after all plants are harvested.':'Skips unripe plants and stops after one trip.'):
  mode==='night'?'Jumps every 2 minutes while waiting.':
  o.limit>1?'Stops after '+o.limit+' full harvests.':'Repeats until you press '+hot(3)+'.';
 const black=blackout();
 const sub=resume?done+' of '+r.tables+' harvested':r.storage?(o.deposit?'Auto deposit on':'Auto deposit off'):'Tables only';
 const summary=black?'<div class="summary flex">'+
  btn('rooms','<span class="overflow">'+esc(r.name)+'</span>'+icon('down',14),'roomPicker','Choose room')+
  '<span class="overflow">'+sub+'</span><em></em>'+btn('roomOptions',icon('sliders',15)+'Options','link')+'</div>':
  '<div class="summary flex"><div>'+btn('rooms','<span>'+esc(r.name)+'</span>'+icon('down',17),'name','Choose room')+
 '<div class="sub">'+sub+'</div></div><em></em>'+btn('roomOptions',winter.extra('sliders')+'Options')+'</div>';
 return panel(top+(black?(r.pendingTable?headline('Stuck at','table '+r.pendingTable):headline('Let it','grow')):'')+summary+keysUI.strip()+
 (resume?tableStrip(r):'')+(r.pendingTable?harvestQuestion(r.pendingTable,false):positionGuide(r))+
 '<div class="segments runMode" role="group" aria-label="How long to farm">'+
 [['once','Once'],['repeat','Repeat'],['night','Overnight']].map(([key,name])=>active(btn('mode:'+key,name,''),mode===key)).join('')+'</div>'+
 (mode==='night'?nightControls():'')+
 '<div class="runRows">'+schedule+
 (delay!==5?row('clock','Start after',btn('schedule',delayText(delay)+' '+icon('down',14),'link')):'')+'</div>'+
 (black&&mode==='repeat'&&o.limit<=1?'':'<p class="runNote">'+description+'</p>')+
 actions(main('farm',winter.extra('play')+label+' <kbd>'+hot(0)+'</kbd>'),'')+
 '<div class="foot">'+btn('settings',winter.extra('gear')+'Settings','link')+'<em></em>'+(delay?'Starts in '+delayText(delay):'Starts immediately')+' &nbsp; · &nbsp; '+hot(3)+' stops</div>','pilotPage');
}
function roomOptions(){
 const r=room(),o=r.settings;
 return panel(chromeBar('Room options')+'<h2 class="spaced overflow">'+esc(r.name)+'</h2>'+
 '<div class="surface spaced">'+
 (r.storage?row('store','Auto deposit',tog('roomOption:deposit',o.deposit,'Auto deposit')):'')+
 row('repeat','Wait for all plants <small>Once</small>',tog('roomOption:waitForAll',o.waitForAll,'Wait for all plants'))+
 row('jump','Anti-AFK jump <small>Every 2 min</small>',tog('roomOption:afk',o.afk,'Anti-AFK jump'))+
 row('repeat','Auto recovery <small>Find my position</small>',tog('roomOption:recover',o.recover,'Auto recovery'))+
 row('clock','Schedule',btn('schedule','Edit schedule '+icon('down',14),'link'))+
 (r.localStart?row('flag','Corner on this PC',btn('forgetStart','Reset corner','link')):'')+'</div>'+
 (r.storage&&r.carrying?'<div class="surface spaced">'+
  (r.inStorage?row('repeat','Bag changed',btn('bagChanged','Rescan bag','link')):'')+
  row('check','Unloaded manually',btn('bagEmptied','Confirm','link'))+'</div>':'')+
 '<p class="info">Only use Learn harvest if RobAFK misses the bar. Face a ripe table and press E after the countdown.</p>'+
 actions(btn('sample','Learn harvest'),main('teach','Map another room'))+
 '<div class="foot">'+btn('diagnostics','Failure images','link')+'<em></em>'+((r.collected||r.carrying)?btn('clearProgress','Reset pass','link'):'')+'</div>');
}

function roomList(){
 return panel(chromeBar('Choose room')+'<div class="surface library spaced">'+profiles.map(r=>btn('selectRoom:'+r.id,'<div class="overflow">'+esc(r.name)+'<small>'+(r.builtIn?'Built-in · Nightstand':r.tables+' tables · '+(r.storage?'Storage':'Tables only'))+'</small></div><em></em>'+(r.id===selected?icon('check'):''),'route')).join('')+'</div>'+actions(main('teach','Learn another room'),''));
}
function scheduleGroup(id,name,value,choices,title,fallback,min){
 const custom=!choices.some(([v])=>v===value);
 const buttons=choices.map(([v,t])=>active(btn(id+':'+v,t,''),v===value)).join('')+
  active(btn(id+':custom','Custom',''),custom);
 return '<div class="scheduleGroup"><b>'+name+'</b><div class="segments" role="group" aria-label="'+name+'">'+buttons+'</div>'+
  '<label '+(custom?'':'hidden')+'>'+title+'<input class="field" id="'+id+'" type="number" min="'+min+'" step="'+(id==='period'?'any':'1')+'" value="'+value+'" data-last="'+(custom?value:fallback)+'"></label></div>';
}
function localTimeAfter(hours){
 const end=new Date(Date.now()+hours*3600000);
 return new Date(end.getTime()-end.getTimezoneOffset()*60000).toISOString().slice(0,16);
}
function nightControls(){
 if(nightEnd===null)nightEnd=localTimeAfter(8);
 return '<div class="nightTime"><label>Stop at<input class="field" id="endTime" type="datetime-local" value="'+esc(nightEnd)+'"></label>'+
 '<div class="quickTimes">'+[2,4,8,12].map(n=>btn('hours:'+n,n+' hr','')).join('')+'</div></div>';
}
function schedulePage(){
 const o=room().settings;
 const limit=chosenMode()==='repeat'&&o.limit===1?0:chosenMode()==='once'?1:o.limit;
 return panel(chromeBar('Harvest schedule')+
  scheduleGroup('passes','Runs',limit,[[1,'Once'],[0,'Repeat']],'Number of harvests',3,1)+
  scheduleGroup('period','Interval',o.minutes,[[15,'15 min'],[30,'30 min'],[60,'1 hour']],'Minutes between starts',45,.1)+
  scheduleGroup('begin','Start after',o.delay,[[5,'5 seconds'],[-1,'One interval']],'Seconds before starting',10,0)+
  '<p class="info">One harvest covers all tables. RobAFK checks growing tables again in 2–8 minutes.</p>'+
  actions(btn('back','Cancel'),main('setSchedule','Save schedule')));
}
function teachPage(){
 const mode='<div class="segments modeTabs">'+active(btn('walkMode','Walk only',''),walkOnly)+active(btn('fullMode','Harvest as you go',''),!walkOnly)+'</div>';
 const heading=chromeBar('Learn room')+mode+field('roomName','Room name',newName)+'<div class="surface">'+row('next','Include storage',tog('learnStorage',teachStorage,'Include storage'))+'</div>';
 if(walkOnly)return panel(heading+
 '<p class="info">1. Start in a corner. Face Harvest at each table for a second. Grey text is fine.</p>'+
 '<p class="info">2. Watch the count. Press '+hot(1)+' only if a table is missed.</p>'+
 (teachStorage?'<p class="info">3. Pause at Open on the nightstand. If prompted, open with E, wait a second and close with Tab.</p>':'')+
 '<p class="info">Stand still back at the start to save, or press '+hot(2)+'. '+hot(3)+' cancels.</p><p class="sub">Game inputs and visual landmarks are learned locally.</p>'+
 actions(btn('back','Cancel'),main('learn','Begin in 3 seconds')));
 return panel(heading+
 '<p class="info">1. Start at a distinctive corner. Hold still until the countdown ends.</p><p class="info">2. Walk to each ready table. Pause at the bright Harvest prompt, press E and keep the camera steady until the bar clears.</p>'+
 (teachStorage?'<p class="info">3. Open storage with E. Wait a second, deposit only harvest bags, wait a second and close with Tab.</p>':'')+
 '<p class="info">Return to the same spot and view. When you see Start matched, press '+hot(2)+' to finish. '+hot(3)+' cancels.</p><p class="info">During learning, RobAFK observes game inputs and screen images. It stores route actions and cropped visual references locally.</p>'+
 actions(btn('back','Cancel'),main('learn','Begin in 3 seconds')));
}
/*WINTER_JS*/
/*SNOW_JS*/
/*MOTION_JS*/
/*WORTH_JS*/
/*VISUALS_JS*/
send('hello');
