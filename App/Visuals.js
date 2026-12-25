// Visuals is edited as a draft. Only Apply sends the desktop effect to the host.
const displayUI=(()=>{
 const palette=['#FFFFFF','#48F6FF','#8CFF52','#FFDA38','#FF515B','#FF81CC','#C59DFF','#FF9046'];
 const shapes=['cross','dot','ring','x','t','box','chevron','corners','diamond','scope'];
 const looks=[
  ['Original',0,0,0,0,'No colour filter'],
  ['Competitive',40,8,3,-4,'Richer colours and stronger contrast'],
  ['Vivid',65,3,0,0,'Bold, saturated colours'],
  ['Shadows',12,-12,6,0,'Lift dark areas in dim rooms'],
  ['Warm',-5,-5,-2,22,'Softer light with a warm tint'],
  ['Muted',-32,2,0,0,'Tone down bright colours']
 ];
 const tone=([,saturation,contrast,brightness,warmth])=>({saturation,contrast,brightness,warmth});
 const factory=[
  ['Precision','cross',1,5,3,2],['Fine plus','cross',0,6,0,1],['Lime split','cross',2,6,3,2],
  ['Sunburst','cross',3,8,4,2,2],['Pinpoint','dot',4,2],['Snow','dot',0,2],
  ['Mint dot','dot',2,3],['Fine ring','ring',0,6,0,1],['Orbit','ring',1,9,0,2,3],
  ['Halo','ring',3,5,0,2],['Focus','scope',0,8,3,1,2],['Radar','scope',2,10,2,2],
  ['Split X','x',1,6,3,2],['Coral X','x',4,7,0,2],['Wide T','t',3,8,3,2],
  ['Fine T','t',0,6,2,1],['Chevron','chevron',2,7,0,2],['Peak','chevron',0,10,0,2,3],
  ['Frame','corners',1,8,3,2],['Finder','corners',0,11,4,1,3],['Box','box',3,6,0,2],
  ['Square dot','box',5,8,0,1,3],['Diamond','diamond',0,6,0,1],['Crystal','diamond',1,9,0,2,3]
 ].map(([name,shape,col,size,gap=0,width=2,dot=0])=>({name,shape,hex:palette[col],size,gap,width,dot,outline:1,opacity:100}));
 const defaults=()=>({colour:tone(looks[0]),enabled:false,sight:{...factory[0]},saved:[]});
 const match=(a,b)=>Object.keys(a).every(k=>a[k]===b[k]);
 const look=()=>looks.findIndex(v=>match(tone(v),draft.colour));
 const copy=structuredClone;
 const isOn=()=>state.enabled||!match(tone(looks[0]),state.colour);
 let state=defaults(),draft,from,tab='colour',details=false,editing=null,index=-1,shelf=false,zoom=false,error='';
 const choice=(key,title,on,cls='',tip='')=>active(btn('vis:'+key,title,cls,tip),on);
 const command=(key,title,cls='link',tip='')=>btn('vis:'+key,title,cls,tip);
 const canvas=(w,h)=>{let a=document.createElement('canvas');a.width=w;a.height=h;return a};
 // The editor, thumbnails and native layered window use this same pixel renderer.
 function drawSight(r,factor=1){
  const a=canvas(96*factor,96*factor),g=a.getContext('2d');
  g.scale(factor,factor);
  g.translate(48,48);
  const {shape,size:s,gap:h,width:w,outline:o}=r;
  const p=new Path2D();
  function line(x,y,X,Y){p.moveTo(x,y);p.lineTo(X,Y)}
  if(w%2&&['cross','t','box','corners','scope'].includes(shape))g.translate(.5,.5);
  if(shape==='x')g.rotate(Math.PI/4);
  if(['cross','x','t','scope'].includes(shape)){
   const gap=shape==='scope'?s+h:h,length=shape==='scope'?Math.min(7,Math.ceil(s/2)):s;
   for(let i=0;i<4;i++){
    if(shape==='t'&&i===3)continue;
    const d=i%2?0:(i===0?1:-1),e=i%2?(i===1?1:-1):0;
    line(d*gap,e*gap,d*(gap+length),e*(gap+length))
   }
  }
  if(shape==='chevron'){p.moveTo(-s,s*.75);p.lineTo(0,0);p.lineTo(s,s*.75)}
  if(shape==='ring'||shape==='scope'){p.moveTo(s,0);p.arc(0,0,s,0,2*Math.PI)}
  if(shape==='box')p.rect(-s,-s,2*s,2*s);
  if(shape==='diamond'){p.moveTo(0,-s);p.lineTo(s,0);p.lineTo(0,s);p.lineTo(-s,0);p.closePath()}
  if(shape==='corners')for(const x of [-1,1])for(const y of [-1,1]){
   const radius=s+h;p.moveTo(x*h,y*radius);p.lineTo(x*radius,y*radius);p.lineTo(x*radius,y*h)
  }
  g.lineJoin='round';
  function layer(n,colour){
   g.lineWidth=w+n*2;g.strokeStyle=g.fillStyle=colour;
   g.lineCap=n?'square':'butt';
   if(shape!=='dot')g.stroke(p);
   const radius=shape==='dot'?s:r.dot/2;
   if(radius){g.beginPath();g.arc(0,0,radius+n,0,Math.PI*2);g.fill()}
  }
  if(o)layer(o,'#080809');
  layer(0,r.hex);
  g.resetTransform();g.globalCompositeOperation='destination-in';
  g.globalAlpha=r.opacity/100;g.fillRect(0,0,a.width,a.height);
  return a
 }
 function bytes(sight){
  const px=drawSight(sight).getContext('2d').getImageData(0,0,96,96).data;
  let bin='';
  for(let i=0;i<px.length;i+=4096)bin+=String.fromCharCode(...px.subarray(i,i+4096));
  return btoa(bin)
 }
 // Load the bundled ROB RUN screenshot on first use. Keep the game HUD outside the crop.
 let scene,source,loading=false;
 function loadScene(jpeg){
  const image=new Image();
  image.onload=()=>{
   scene=canvas(728,232);
   const g=scene.getContext('2d');
   g.imageSmoothingQuality='high';
   g.drawImage(image,244,190,1512,482,0,0,728,232);
   source=g.getImageData(0,0,728,232).data;
   loading=false;
   if(screen==='visuals')paint()
  };
  image.onerror=()=>{
   loading=false;
   if(screen==='visuals')warn('Could not load the preview. Reopen Visuals to try again.')
  };
  image.src='data:image/jpeg;base64,'+jpeg
 }
 const thumbnails=new Map();
 function filtered(v){
  const img=new ImageData(new Uint8ClampedArray(source),728,232),p=img.data;
  const s=v.saturation/100+1,k=v.contrast/100+1,b=255*((1-k)*.5+v.brightness/100);
  for(let i=0;i<p.length;i+=4){
   const l=(.2126*p[i]+.7152*p[i+1]+.0722*p[i+2])*(1-s);
   for(let j=0;j<3;j++)p[i+j]=((l+p[i+j]*s)*k+b)*(1+(1-j)*v.warmth/200)
  }
  const imgCanvas=canvas(728,232);imgCanvas.getContext('2d').putImageData(img,0,0);return imgCanvas
 }
 const swatch=(s,i)=>choice('pick:'+i,'<canvas width="96" height="96"></canvas>',match(s,draft.sight),'vTile',esc(s.name));
 const list=()=>shelf?draft.saved:factory;
 const preview=()=>'<div class="vScene"><canvas id="vScene" width="728" height="232" aria-label="ROB RUN street preview"></canvas>'+
   (tab==='colour'?command('compare','Compare','vCompare','Toggle original colours'):command('zoom',zoom?'3×':'1×','vCompare','Change preview zoom'))+'</div>';
 function ranges(obj,items){
  return '<div class="vRanges">'+items.map(([key,title,min,max])=>'<label><span>'+title+'</span><input data-range="'+key+'" min="'+min+'" max="'+max+'" type="range" value="'+obj[key]+'"><output>'+obj[key]+'</output></label>').join('')+'</div>'
 }
 function colourPage(){
  const i=look();
  const sliders=ranges(draft.colour,[['saturation','Vibrance',-70,100],['contrast','Contrast',-30,35],['brightness','Brightness',-20,20],['warmth','Warmth',-40,40]]);
  return (details?sliders:'<div class="vPresets">'+looks.map(([title],j)=>choice('tone:'+j,'<canvas width="216" height="84"></canvas>'+title ,i===j,'vLook')).join('')+'</div>')+
   '<div class="vRow"><small id="vLabel">'+esc(looks[i]?.[5]||'Custom colours')+'</small><em></em>'+command('adjust',details?'Presets':'Adjust '+icon('down',14))+'</div>'+
   '<p class="vNote">Applies to all monitors while ROB RUN has focus. Pauses during macros and calibration.</p>'
 }
 function sights(){
  return '<div class="vRow"><b class="overflow">'+esc(draft.sight.name)+'</b><em></em>Show in game'+tog('vis:toggle',draft.enabled,'Show in game')+'</div>'+
    '<div class="vChoices">'+choice('library','Presets',!shelf)+choice('saved','Saved ('+draft.saved.length+')',shelf)+'<em></em>'+command('create',icon('plus',15)+'New')+'</div>'+
    (list().length?'<div class="vGrid">'+list().map(swatch).join('')+'</div>':'<p class="vNote vEmpty">Create a crosshair or customise a preset to save it here.</p>')+
    '<p class="vNote">Hover to preview at screen centre. Click a crosshair and apply to use it in ROB RUN.</p>'
 }
 function editPage(){
  const r=editing;
  const lines=[['size',r.shape==='dot'?'Radius':r.shape==='cross'?'Length':'Size',1,22]];
  if(['cross','x','t','scope','corners'].includes(r.shape))lines.push(['gap','Gap',0,12]);
  if(r.shape!=='dot')lines.push(['width','Thickness',1,6],['dot','Centre dot',0,8]);
  lines.push(['outline','Outline',0,3],['opacity','Opacity %',15,100]);
  return '<div class="vRow"><input class="field" id="vName" aria-label="Crosshair name" placeholder="Name your crosshair" maxlength="28" value="'+esc(r.name)+'">'+
    (index>=0?command('delete',icon('trash',18),'icon','Delete crosshair'):'')+'</div>'+
    '<div class="vShape">'+shapes.map((name,i)=>choice('shape:'+i,'<canvas width="96" height="96"></canvas>',name===r.shape,'vTile',name)).join('')+'</div>'+
    '<div class="vPalette">'+palette.map((hex,i)=>choice('hex:'+i,'<i style="background:'+hex+'"></i>',hex===r.hex,'vChip',hex)).join('')+
    '<input class="field" id="vHex" aria-label="Hex colour" maxlength="7" spellcheck="false" value="'+esc(r.hex)+'"></div>'+ranges(r,lines)
 }
 function page(){
  const body=editing?editPage():tab==='colour'?colourPage():sights();
  const controls=editing?actions(command('reset','Reset','pill'),main('vis:save','Save & use')):
   actions(tab==='colour'?command('tone:0','Reset','pill'):command('edit',icon('pen',15)+(draft.saved.some(v=>match(v,draft.sight))?'Edit':'Customise'),'pill'),main('vis:apply','Apply'));
  return panel(chromeBar(editing?(index<0?'New crosshair':'Edit crosshair'):'Visuals',
   !editing&&isOn()?command('off','All off'):'')+
   (!editing?'<div class="segments modeTabs">'+choice('colour','Colours',tab==='colour')+choice('sights','Crosshairs',tab==='sights')+'</div>':'')+
   preview()+'<div class="vScroll">'+(error?'<p class="info">'+esc(error)+'</p>':'')+body+'</div>'+controls,'visuals')
 }
 // Preview uses the exact same 96px buffer as Apply. The zoom control only
 // magnifies the sample image, never the desktop overlay.
 let previewKey='';
 function stopPreview(){
  if(!previewKey)return;
  previewKey='';
  send('previewSight')
 }
 function previewSight(sight){
  const key=JSON.stringify(sight);
  if(previewKey===key)return;
  previewKey=key;
  send('previewSight',{pixels:bytes(sight)})
 }
 function repaint(original=false,sight=editing||draft.sight){
  const a=$('vScene');if(!a)return;
  if(tab==='sights')previewSight(sight);else stopPreview();
  const g=a.getContext('2d');
  if(scene){
   g.drawImage(original?scene:filtered(draft.colour),0,0);
   a.dataset.ready='true'
  }else{
   g.fillStyle='#242426';g.fillRect(0,0,a.width,a.height)
  }
  if(tab==='sights'||draft.enabled){
   const px=96*(zoom&&tab==='sights'?3:1)/(window.devicePixelRatio||1);
   const w=728*px/a.clientWidth,h=232*px/a.clientHeight;
   g.imageSmoothingEnabled=false;g.drawImage(drawSight(sight),(728-w)/2,(232-h)/2,w,h)
  }
  if(tab==='colour'){
    const i=look();
    document.querySelectorAll('.vLook').forEach((b,j)=>b.setAttribute('aria-pressed',i===j));
    $('vLabel').textContent=looks[i]?.[5]||'Custom colours'
  }
 }
 function thumb(a,sight){
  const g=a.getContext('2d'),size=2*Math.max(5,sight.size+sight.gap+sight.outline+sight.width/2+(sight.shape==='scope'?7:0)+3);
  g.drawImage(drawSight(sight,4),192-2*size,192-2*size,4*size,4*size,0,0,96,96)
 }
 function paint(){
  repaint(document.querySelector('.vCompare')?.textContent==='Show filter');
  if(scene)document.querySelectorAll('.vLook canvas').forEach((a,i)=>{
   if(!thumbnails.has(i))thumbnails.set(i,filtered(tone(looks[i])));
   a.getContext('2d').drawImage(thumbnails.get(i),66,0,596,232,0,0,216,84)
  });
  document.querySelectorAll('.vGrid canvas').forEach((a,i)=>{
   const sight=list()[i],tile=a.parentElement;
   thumb(a,sight);
   // Pointer movement auditions a tile without changing the selected preset.
   tile.onpointermove=e=>{
    if(e.pointerType==='mouse'&&!tile.hasAttribute('data-audition')){
     tile.dataset.audition='';
     repaint(false,sight)
    }
   };
   tile.onpointerleave=()=>{
    if(tile.isConnected&&tile.hasAttribute('data-audition')){
     delete tile.dataset.audition;
     repaint()
    }
   }
  });
  document.querySelectorAll('.vShape canvas').forEach((a,i)=>thumb(a,{...factory[0],shape:shapes[i],size:i===1?3:8,hex:'#ffffff',outline:0}));
  if(shelf)document.querySelector('.vGrid [aria-pressed=true]')?.scrollIntoView({block:'nearest'})
 }
 function apply(){send('visuals',{prefs:draft,pixels:draft.enabled?bytes(draft.sight):''})}
 function back(){
  if(editing){editing=null;zoom=false;go('visuals')}
  else go(from)
 }
 let initial;
 function act(action){
  const [key,number]=action.split(':'),n=Number(number);
  switch(key){
   case 'off':draft=copy(state);draft.colour=tone(looks[0]);draft.enabled=false;return apply();
   case 'compare':{
    const b=document.querySelector('.vCompare'),original=b.textContent==='Compare';
    b.textContent=original?'Show filter':'Compare';repaint(original);return
   }
   case 'zoom':zoom=!zoom;break;
   case 'sights':case 'colour':tab=key;zoom=false;break;
   case 'tone':draft.colour=tone(looks[n]);break;
   case 'adjust':details=!details;break;
   case 'toggle':draft.enabled=!draft.enabled;break;
   case 'library':case 'saved':shelf=key==='saved';break;
   case 'pick':draft.sight=copy(list()[n]);draft.enabled=true;break;
   case 'edit':case 'create':{
    index=key==='edit'?draft.saved.findIndex(v=>match(v,draft.sight)):-1;
    if(index<0&&draft.saved.length>=32)return warn('You can save 32 crosshairs. Delete one to make space.');
    editing=copy(key==='edit'?draft.sight:factory[0]);
    if(index<0){
     let i=1;
     while(draft.saved.some(v=>v.name.toLowerCase()==='custom '+i))i++;
     editing.name='Custom '+i
    }
    initial=copy(editing);zoom=true;break
   }
   case 'reset':editing=copy(initial);break;
   case 'delete':return ask('Delete “'+editing.name+'”?','Delete',()=>{
    draft.saved.splice(index,1);draft.enabled=false;draft.sight=copy(factory[0]);apply()
   });
   case 'shape':editing.shape=shapes[n];break;
   case 'hex':editing.hex=palette[n];break;
   case 'save':{
    const r=copy(editing);r.name=r.name.trim();
    if(!r.name)return warn('Give your crosshair a name.');
    if(!/^#?[0-9a-f]{6}$/i.test($('vHex').value))return warn('Enter a six-digit hex colour.');
    if([...draft.saved,...factory].some((s,i)=>i!==index&&s.name.toLowerCase()===r.name.toLowerCase()))return warn('That name is taken. Pick another one.');
    draft.saved[index<0?draft.saved.length:index]=r;draft.sight=copy(r);draft.enabled=true;
    index=draft.saved.indexOf(r);return apply()
   }
   case 'apply':return apply();
  }
  go('visuals')
 }
 document.addEventListener('input',e=>{
  if(screen!=='visuals')return;
  const el=e.target;
  if(el.id==='vName'){editing.name=el.value;return}
  if(el.id==='vHex'){
   const ok=/^#?[0-9a-f]{6}$/i.test(el.value);
   el.setAttribute('aria-invalid',!ok);
   if(!ok)return;
   editing.hex='#'+el.value.replace('#','').toUpperCase();
   document.querySelectorAll('.vChip').forEach((b,i)=>b.setAttribute('aria-pressed',palette[i]===editing.hex))
  }else if(el.dataset.range){
   (editing||draft.colour)[el.dataset.range]=Number(el.value);el.nextElementSibling.textContent=el.value
  }else return;
  if(tab==='colour')document.querySelector('.vCompare').textContent='Compare';
  repaint()
 });
 return {page,paint,back,act,isOn,loadScene,stopPreview,
  init(m){
   state=m.visuals||defaults();error=m.visualWarning||'';
   if(state.enabled)send('visualPixels',{pixels:bytes(state.sight)})
  },
  open(){
   if(!scene&&!loading){loading=true;send('visualScene')}
   from=screen;editing=null;draft=copy(state);details=zoom=false;
   shelf=draft.saved.some(s=>match(s,draft.sight));go('visuals')
  },
  warning(message){error=message;if(screen==='visuals')warn(error);else if(screen==='home'||screen==='pilot')warn(error)},
  saved(prefs){
   state=prefs;error='';editing=null;
   if(screen==='visuals'||screen==='confirm')go(from)
  }
 }
})();
