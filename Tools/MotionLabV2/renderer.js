"use strict";

const WIDTH=1920, HEIGHT=1080;
const art=new Map(), faces=new Map(), masks=new Map();
const imagePath=key=>key.startsWith("cards/")||key.startsWith("leaders/") ? "assets/"+key : "assets/sprites/"+key+".png";

async function loadArt() {
  const keys=[...PROJECT.sprites,...Object.values(PROJECT.cards).map(c=>"cards/"+c.art),"leaders/Megachiyo.png","leaders/Barbaros.png"];
  await Promise.all([...new Set(keys)].map(key=>new Promise((resolve,reject)=>{
    const img=new Image();
    img.onload=()=>{art.set(key,img);resolve()};
    img.onerror=()=>reject(new Error("이미지 로드 실패: "+imagePath(key)));
    img.src=imagePath(key);
  })));
  await document.fonts.ready;
}

const clip01=n=>Math.min(1,Math.max(0,n));
const mix=(a,b,t)=>a+(b-a)*t;
const ease={
  linear:t=>t,
  outCubic:t=>1-(1-t)**3,
  inCubic:t=>t**3,
  inOutCubic:t=>t<.5?4*t**3:1-(-2*t+2)**3/2,
  outQuart:t=>1-(1-t)**4,
  outBack:t=>1+2.2*(t-1)**3+1.2*(t-1)**2,
};
const span=(t,start,end)=>clip01((t-start)/(end-start));
const between=(a,b,t)=>[mix(a[0],b[0],t),mix(a[1],b[1],t)];
const dimensions={hand:[190,234],back:[96,151],field:[168,198],tile:[116,162]};
const box=key=>PROJECT.boxes[key];
const center=rect=>[rect[0]+rect[2]/2,rect[1]+rect[3]/2];
const fieldQuad=(side,index)=>PROJECT.field[side][index];
const fieldCenter=(side,index)=>{
  const q=fieldQuad(side,index);
  const x=q.map(v=>v[0]);
  return [(Math.min(...x)+Math.max(...x))/2,(q[0][1]+q[2][1])/2];
};
const zoneName={deck:"덱",grave:"묘지",exile:"제외",hand:"손패"};
const zoneIcon={deck:"deck",grave:"grave",exile:"exile",hand:"hand"};
const zoneRect=(side,name)=>box("hud/zone_chip_"+side+"_instances")[Object.keys(zoneName).indexOf(name)];
const portraitRect=side=>box("hud/portrait_mask_"+(side==="own"?"player":"enemy"));
const resourceRect=(side,index)=>box("hud/resource_chip_instances")[(side==="own"?2:0)+index];

function fan(side,index,count) {
  const enemy=side==="enemy";
  const radius=enemy?900:PROJECT.hand.arcRadius;
  const max=enemy?204:332;
  const half=(count-1)*.5;
  const step=count<2?0:Math.min(PROJECT.hand.stepDegreesAtFive,Math.asin(max/radius)*180/Math.PI/half);
  const theta=(index-half)*step, rad=theta*Math.PI/180;
  return {point:[(enemy?1038:PROJECT.hand.ownCenterX)+radius*Math.sin(rad),
    (enemy?60:PROJECT.hand.arcCenterY)+(enemy?-1:1)*radius*(1-Math.cos(rad))],angle:enemy?-theta:theta};
}

function findCard(state,id) {
  if (!id) return null;
  for (const side of ["own","enemy"]) {
    for (const zone of ["field","hand","grave","exile","deck"]) {
      const index=state[side][zone].findIndex(x=>x?.id===id);
      if (index>=0) return {card:state[side][zone][index],side,zone,index,
        point:zone==="field"?fieldCenter(side,index):zone==="hand"?fan(side,index,state[side].hand.length).point:center(zoneRect(side,zone))};
    }
  }
  return null;
}

function texture(width,height) {
  const canvas=document.createElement("canvas");
  canvas.width=width;canvas.height=height;
  return canvas;
}
function cover(g,img,x,y,w,h,zoom=1,dy=0) {
  const s=Math.max(w/img.width,h/img.height)*zoom;
  const dw=img.width*s,dh=img.height*s;
  g.drawImage(img,x+(w-dw)/2,y+(h-dh)/2+dy,dw,dh);
}
function masked(key,imageKey,w,h,zoom=1,dy=0) {
  const tag=[key,imageKey,w,h,zoom,dy].join(":");
  if (masks.has(tag)) return masks.get(tag);
  const c=texture(w,h),g=c.getContext("2d");
  cover(g,art.get(imageKey),0,0,w,h,zoom,dy);
  g.globalCompositeOperation="destination-in";
  g.drawImage(art.get(key),0,0,w,h);
  masks.set(tag,c);
  return c;
}
function face(card,kind) {
  const key=kind+":"+card.definition;
  if (faces.has(key)) return faces.get(key);
  const [w,h]=dimensions[kind];
  const f=texture(w*2,h*2),g=f.getContext("2d");
  const item=PROJECT.cards[card.definition];
  const root=kind==="tile"?"gallery/tile":"card/"+kind;
  g.drawImage(masked(root+"_art_mask","cards/"+item.art,f.width,f.height,kind==="field"?1.38:1,kind==="field"?22:0),0,0);
  g.drawImage(art.get(root+"_frame"),0,0,f.width,f.height);
  faces.set(key,f);
  return f;
}

function mesh(g,img,q) {
  // Map the same quadrilateral used by click/hover and action endpoints.
  // Small affine triangles approximate the perspective texture projection.
  const columns=5, rows=5, w=img.width, h=img.height;
  const [tl,tr,br,bl]=q;
  const a=[tr[0]-br[0],tr[1]-br[1]], b=[bl[0]-br[0],bl[1]-br[1]];
  const c=[tl[0]-tr[0]+br[0]-bl[0],tl[1]-tr[1]+br[1]-bl[1]];
  const cross=(a,b)=>a[0]*b[1]-a[1]*b[0];
  const det=cross(a,b), r=cross(c,b)/det,s=cross(a,c)/det;
  const point=(u,v)=>[0,1].map(i=>(tl[i]+((1+r)*tr[i]-tl[i])*u+((1+s)*bl[i]-tl[i])*v)/(1+r*u+s*v));
  for(let y=0;y<rows;y++)for(let x=0;x<columns;x++) {
    const u=x/columns,v=y/rows, uu=(x+1)/columns,vv=(y+1)/rows;
    const src=[[u*w,v*h],[uu*w,v*h],[uu*w,vv*h],[u*w,vv*h]];
    const dst=[point(u,v),point(uu,v),point(uu,vv),point(u,vv)];
    for (const ids of [[0,1,2],[0,2,3]]) {
      const [i,j,k]=ids;
      const [A,B,C]=[src[i],src[j],src[k]], [D,E,F]=[dst[i],dst[j],dst[k]];
      const sx=B[0]-A[0], sy=B[1]-A[1], tx=C[0]-A[0],ty=C[1]-A[1];
      const denom=sx*ty-tx*sy;
      const xx=((E[0]-D[0])*ty-(F[0]-D[0])*sy)/denom;
      const xy=((E[1]-D[1])*ty-(F[1]-D[1])*sy)/denom;
      const yx=((F[0]-D[0])*sx-(E[0]-D[0])*tx)/denom;
      const yy=((F[1]-D[1])*sx-(E[1]-D[1])*tx)/denom;
      g.save();
      g.beginPath();
      // Extend each triangle by a subpixel to avoid antialias seams on opaque art.
      const mid=ids.reduce((p,i)=>[p[0]+dst[i][0]/3,p[1]+dst[i][1]/3],[0,0]);
      ids.forEach((n,index)=>{
        const p=dst[n],d=Math.hypot(p[0]-mid[0],p[1]-mid[1]);
        const a=[p[0]+(p[0]-mid[0])*.38/d,p[1]+(p[1]-mid[1])*.38/d];
        index===0?g.moveTo(...a):g.lineTo(...a);
      });
      g.closePath();g.clip();
      g.transform(xx,xy,yx,yy,D[0]-xx*A[0]-yx*A[1],D[1]-xy*A[0]-yy*A[1]);
      g.drawImage(img,0,0);g.restore();
    }
  }
}
const projectedCache=new Map();
function projected(g,img,q,key) {
  if (!projectedCache.has(key)) {
    const x=Math.floor(Math.min(...q.map(p=>p[0])))-2,y=Math.floor(Math.min(...q.map(p=>p[1])))-2;
    const c=texture(Math.ceil(Math.max(...q.map(p=>p[0]))-x)+2,Math.ceil(Math.max(...q.map(p=>p[1]))-y)+2);
    mesh(c.getContext("2d"),img,q.map(p=>[p[0]-x,p[1]-y]));
    projectedCache.set(key,{c,x,y});
  }
  const result=projectedCache.get(key);
  g.drawImage(result.c,result.x,result.y);
}

class Renderer {
  constructor(canvas) {this.g=canvas.getContext("2d",{alpha:false});this.hits=[];}
  sprite(key,rect) {const image=art.get(key);if(image)this.g.drawImage(image,...rect);}
  glyph(value,rect,size,color="#f7f7f6",options={}) {
    const g=this.g;
    const [x,y,w,h]=rect;
    g.save();
    const style=(options.italic?"italic ":"")+(options.bold===false?"400 ":"800 ");
    let font=size;
    g.font=style+font+"px Pretendard, system-ui, sans-serif";
    let m=g.measureText(value);
    const ratio=Math.min(1,(w-2)/Math.max(1,m.width),h/Math.max(1,m.actualBoundingBoxAscent+m.actualBoundingBoxDescent));
    font*=ratio; g.font=style+font+"px Pretendard, system-ui, sans-serif"; m=g.measureText(value);
    g.fillStyle=color;
    const baseline=y+h/2+(m.actualBoundingBoxAscent-m.actualBoundingBoxDescent)/2;
    const left=options.left?x:x+(w+m.actualBoundingBoxLeft-m.actualBoundingBoxRight)/2;
    if (options.stroke) {g.lineWidth=options.stroke;g.strokeStyle="#11131a";g.strokeText(value,left,baseline)}
    g.fillText(value,left,baseline);g.restore();
  }
  wrapped(value,[x,y,w,h],size=24) {
    const g=this.g;
    g.save();g.beginPath();g.rect(x,y,w,h);g.clip();
    g.font="500 "+size+"px Pretendard, system-ui, sans-serif";g.fillStyle="#15181e";
    let lines=[],line="";
    for(const part of value) {
      if (part==="\n" || (g.measureText(line+part).width>w && line)) {lines.push(line);line="";}
      if (part!=="\n") line+=part;
    }
    if(line) lines.push(line);
    const max=Math.floor(h/(size*1.27));
    if(lines.length>max){lines=lines.slice(0,max);lines[max-1]=lines[max-1].slice(0,-2)+"…";}
    lines.forEach((s,i)=>g.fillText(s,x,y+size+i*size*1.27));
    g.restore();
  }
  icon(key,rect,hue) {
    const source=art.get("icon/"+key);
    const cacheKey="ink:"+key+":"+hue;
    if (!masks.has(cacheKey)) {
      const c=texture(source.width,source.height),ctx=c.getContext("2d");
      ctx.drawImage(source,0,0);
      const [l,t,r,b]=ICON_BOUNDS[key]??[0,0,c.width,c.height];
      if(hue){ctx.globalCompositeOperation="source-in";ctx.fillStyle=hue;ctx.fillRect(0,0,c.width,c.height);}
      masks.set(cacheKey,{c,l,t,w:r-l,h:b-t});
    }
    const o=masks.get(cacheKey),[x,y,w,h]=rect;
    const k=Math.min(w/o.w,h/o.h);
    this.g.drawImage(o.c,o.l,o.t,o.w,o.h,x+(w-o.w*k)/2,y+(h-o.h*k)/2,o.w*k,o.h*k);
  }
  hit(type,rect,extra={}){this.hits.push({type,rect,...extra})}
  hitAt(x,y) {
    for(let i=this.hits.length-1;i>=0;i--){
      const hit=this.hits[i],r=hit.rect;
      if(hit.quad){
        if(hit.quad.every((a,j)=>{const b=hit.quad[(j+1)%4];return (b[0]-a[0])*(y-a[1])-(b[1]-a[1])*(x-a[0])>=0}))return hit;
      } else if(x>=r[0]&&x<=r[0]+r[2]&&y>=r[1]&&y<=r[1]+r[3])return hit;
    }
    return null;
  }
  board(){
    this.sprite("board/base",[0,0,WIDTH,HEIGHT]);
    this.sprite("board/diagonal_pattern",[0,0,WIDTH,HEIGHT]);
    this.sprite("board/halftone_corner",[1354,99,215,110]);
    this.sprite("board/halftone_corner",[1741,717,179,158]);
    for(const key of ["corner_accent","corner_bottom_right","divider_cap_left","divider_cap_right"])this.sprite("board/"+key,box("board/"+key));
    this.sprite("board/divider_center",[614,477,713,6]);
    for(const side of ["enemy","own"])for(let i=0;i<5;i++){
      projected(this.g,art.get("card/field_slot"),fieldQuad(side,i),"slot:"+side+i);
      const p=fieldCenter(side,i);
      this.sprite("card/slot_plus",[p[0]-9,p[1]-9,18,18]);
      this.hit("field",null,{side,index:i,quad:fieldQuad(side,i)});
    }
  }
  badge(value,key,r,color){
    this.sprite(key,r);
    this.glyph(String(value),[r[0]+5,r[1]+3,r[2]-10,r[3]-6],r[3]*.87,color,{italic:true});
  }
  field(card,side,i,selected=false) {
    const q=fieldQuad(side,i),g=this.g;
    const p=fieldCenter(side,i);
    this.sprite("card/shadow_field",[p[0]-94,p[1]-103,188,214]);
    projected(g,face(card,"field"),q,"face:"+card.definition+":"+side+i);
    if(selected)projected(g,art.get("card/outline_selected"),q,"outline:"+side+i);
    if(card.counter!=null)this.badge(card.counter,"card/counter_badge",[q[0][0]-12,q[0][1]-16,62,62],"#13151a");
    if(card.hp!=null){
      this.badge(card.atk,"card/stat_attack",[q[3][0]+2,q[3][1]-49,68,47],"#13151a");
      this.badge(card.hp,"card/stat_health",[q[2][0]-70,q[2][1]-49,68,47],"#fff");
    }
    this.hit("field",null,{side,index:i,id:card.id,quad:q});
  }
  floating(card,kind,p,{angle=0,scale=1,alpha=1,badges=false,selected=false}={}) {
    const g=this.g;
    const [w,h]=dimensions[kind];
    g.save();g.translate(...p);g.rotate(angle*Math.PI/180);g.scale(scale,scale);g.globalAlpha*=clip01(alpha);
    if(kind==="back")this.sprite("card/back",[-w/2,-h/2,w,h]);
    else {
      if(kind==="hand")this.sprite("card/shadow_hand",[-w/2-8,-h/2-4,w+16,h+16]);
      g.drawImage(face(card,kind),-w/2,-h/2,w,h);
      if(selected)this.sprite("card/outline_selected",[-w/2,-h/2,w,h]);
      if(badges&&card.counter!=null)this.badge(card.counter,"card/counter_badge",[-w/2-11,-h/2-12,62,62],"#13151a");
      if(badges&&card.hp!=null){
        this.badge(card.atk,"card/stat_attack",[-w/2+2,h/2-49,68,47],"#13151a");
        this.badge(card.hp,"card/stat_health",[w/2-70,h/2-49,68,47],"#fff");
      }
    }
    g.restore();
  }
  hands(state,skip,selection,hover){
    // Enemy identity never reaches the artwork renderer.
    state.enemy.hand.forEach((card,i)=>{if(!skip.has(card.id)){
      const {point,angle}=fan("enemy",i,state.enemy.hand.length);
      this.floating(null,"back",point,{angle});
    }});
    const cards=state.own.hand.map((card,index)=>({card,index}));
    cards.sort((a,b)=>Number(a.card.id===hover||a.card.id===selection)-Number(b.card.id===hover||b.card.id===selection));
    for(const {card,index} of cards){
      if(skip.has(card.id))continue;
      const {point,angle}=fan("own",index,state.own.hand.length);
      const picked=hover===card.id||selection===card.id;
      if(picked)point[1]-=PROJECT.hand.hoverLift;
      this.floating(card,"hand",point,{angle,selected:picked});
      const [w,h]=dimensions.hand,rad=angle*Math.PI/180;
      const q=[[-w/2,-h/2],[w/2,-h/2],[w/2,h/2],[-w/2,h/2]].map(([x,y])=>
        [point[0]+x*Math.cos(rad)-y*Math.sin(rad),point[1]+x*Math.sin(rad)+y*Math.cos(rad)]);
      this.hit("card",null,{id:card.id,quad:q});
    }
  }
  hud(state){
    for(const side of ["enemy","own"]) {
      const isOwn=side==="own", suffix=isOwn?"player":"enemy";
      const player=state[side];
      const port=portraitRect(side);
      this.g.drawImage(masked("hud/portrait_mask_"+suffix,
        "leaders/"+(isOwn?"Megachiyo.png":"Barbaros.png"),port[2],port[3]),...port);
      this.sprite("hud/portrait_accent_"+suffix,port);
      this.sprite("hud/life_"+suffix,box("hud/life_"+suffix));
      this.sprite("hud/"+suffix+"_underbar",box("hud/"+suffix+"_underbar"));
      const ink=isOwn?"#4b97e5":"#ed394f";
      this.glyph(isOwn?"PLAYER":"ENEMY",isOwn?[267,862,106,45]:[286,15,89,38],34,ink,{italic:true});
      this.glyph("HP",isOwn?[330,906,65,46]:[308,52,66,46],43,ink,{italic:true});
      this.glyph(String(player.life),isOwn?[394,860,106,96]:[372,11,112,91],98,"#fff",{italic:true});
      Object.entries(player.resources).slice(0,2).forEach(([name,amount],i)=>{
        const r=resourceRect(side,i);
        this.sprite("hud/resource_chip",r);
        const [x,y]=r;
        const icon=PROJECT.alignment.resourceLocal.icon;
        const value=PROJECT.alignment.resourceLocal.value;
        this.icon(name,[x+icon[0],y+icon[1],icon[2],icon[3]]);
        this.glyph(String(amount),[x+value[0],y+value[1],value[2],value[3]],41,"#fff",{italic:true});
      });
      for(const zone of Object.keys(zoneName)){
        const r=zoneRect(side,zone),[x,y,w,h]=r;
        this.sprite("hud/zone_chip",r);
        this.icon(zoneIcon[zone],[x+12,y+(h-28)/2,28,28]);
        this.glyph(String(player[zone].length),[x+42,y+3,w-51,h-6],36,"#fff",{italic:true});
        if(zone==="grave"||zone==="exile"||(isOwn&&zone==="hand"))this.hit("zone",r,{side,zone});
      }
    }
    const align=PROJECT.alignment.header;
    for(const key of ["timer_frame","timer_track","turn_badge","phase_plate","settings_plate"])this.sprite("hud/"+key,box("hud/"+key));
    const [x,y,w,h]=box("hud/timer_fill");
    this.g.save();this.g.beginPath();this.g.rect(x,y,w*.91,h);this.g.clip();this.sprite("hud/timer_fill",[x,y,w,h]);this.g.restore();
    this.icon("hourglass",align.timerIcon);
    this.glyph(state.timer,align.timerText,51,"#fff",{italic:true});
    this.glyph("TURN",align.turnLabel,34,"#111318",{italic:true});
    this.glyph(String(state.turn),align.turnNumber,69,"#111318",{italic:true});
    this.glyph(state.phase==="메인"?"MAIN PHASE":state.phase,align.phasePrimary,31,"#fff",{italic:true});
    this.glyph(state.phase==="메인"?"메인 페이즈":state.active==="own"?"내 턴":"상대 턴",align.phaseSecondary,25);
    this.icon("settings",align.settingsIcon);
  }
  detail(card,chainActive=false){
    if (!card) return;
    const d=PROJECT.cards[card.definition], g=this.g;
    this.sprite("detail/outer_frame",box("detail/outer_frame"));
    this.sprite("detail/paper",box("detail/paper"));
    const aperture=box("detail/art_mask");
    g.drawImage(masked("detail/art_mask","cards/"+d.art,aperture[2],aperture[3]),...aperture);
    this.sprite("detail/art_frame",box("detail/art_frame"));
    this.sprite("detail/title_strip",box("detail/title_strip"));
    this.sprite("detail/type_strip",box("detail/type_strip"));
    this.glyph(d.name,[61,431,298,52],44,"#14161d",{left:true,italic:true});
    this.glyph(d.type==="Spell"?"주문":d.type==="Manifestation"?"현현체":"몬스터",[68,491,274,36],27,"#15171f",{left:true});
    if(d.type!=="Spell"){
      [[52,"ATK",card.atk,"#4b97e5"],[216,"HP",card.hp,"#ef4557"]].forEach(([x,caption,value,color])=>{
        this.sprite("detail/stat_plate",[x,541,159,49]);
        this.glyph(caption,[x+17,541,68,49],38,color,{italic:true});
        this.glyph(String(value),[x+84,541,64,49],43,"#fff",{italic:true});
      });
    }
    this.sprite("detail/rule",box("detail/rule"));
    if(chainActive){
      this.sprite("detail/effect_tag",box("detail/effect_tag"));
      this.glyph("발동",[54,613,94,40],28,"#171819",{italic:true});
    }
    this.wrapped(d.text,[57,chainActive?660:613,303,chainActive?109:154],23);
  }
  action(state,active,view) {
    if(state.chain.length&&(state.phase==="주문 응전"||
      ["spell","priority","response","pass","chainIntro","chainLink"].includes(active?.kind))){
      this.chain(state,active,view);
      return;
    }
    this.sprite("action/panel",box("action/panel"));
    this.sprite("hud/priority_base",box("hud/priority_base"));
    const a=PROJECT.alignment.priority;
    this.icon("double_arrow",a.arrow,"#ffdc22");
    this.glyph("우선권",a.label,34,"#fff",{italic:true});
    this.glyph(state.priority==="own"?"PLAYER":state.priority==="enemy"?"ENEMY":"—",a.owner,43,"#111318",{italic:true});
    const controls=[
      ["action/button_primary","raid",state.phase==="방어자 배정"?"방어 확정":"습격","defense"],
      ["action/button_secondary","manifest","현현","manifest"],
      ["action/button_outline","pass","패스","pass"],
    ];
    for(const [key,icon,label,action] of controls){
      const r=box(key),y=r[1]+r[3]/2;
      this.sprite(key,r);
      const shade=action==="pass"?"#fff":"#111318";
      this.icon(icon,[1617,y-28,56,56],shade);
      this.glyph(label,[1685,r[1]+5,158,r[3]-10],51,shade,{italic:true});
      if(action==="defense")this.icon("double_arrow",[1830,y-20.5,45,41],"#13151a");
      this.hit("action",r,{action});
    }
  }
  chain(state,active,view){
    this.sprite("action/panel",box("action/panel"));
    this.sprite("hud/priority_base",box("hud/priority_base"));
    this.icon("double_arrow",PROJECT.alignment.priority.arrow,"#ffdc22");
    this.glyph("체인",PROJECT.alignment.priority.label,34,"#fff",{italic:true});
    this.glyph(String(state.chain.length)+" LINK",PROJECT.alignment.priority.owner,38,"#111318",{italic:true});
    const status={Pending:["대기","pending"],Resolved:["해결","resolved"],Fizzled:["불발","fizzled"],Negated:["무효","negated"]};
    const pitch=Math.min(view.response?88:112,(view.response?262:423)/Math.max(1,state.chain.length));
    state.chain.forEach((item,index)=>{
      const row=[1568,278+index*pitch,328,pitch-10];
      const current=active?.n===item.n;
      this.sprite(current?"chain/row_current":"chain/row",row);
      const y=row[1]+row[3]/2;
      this.sprite("chain/number_plate",[1583,y-24,48,48]);
      this.glyph(String(item.n),[1586,y-21,40,42],31,"#14161b",{italic:true});
      this.glyph(PROJECT.cards[item.definition].name,[1640,y-35,239,43],31,"#fff",{left:true});
      const [caption,key]=status[item.result];
      this.sprite("chain/status_"+key,[1640,y+10,91,30]);
      this.glyph(caption,[1643,y+10,86,29],22,item.result==="Resolved"?"#15171e":"#fff");
      this.glyph(item.side==="own"?"나":"상대",[1831,y+9,45,31],22,"#ddd");
      this.hit("chain",row,{definition:item.definition});
    });
    if(view.response){
      const buttons=[
        ["action/button_secondary","eye",view.hideGallery?"후보 보기":"필드 열람","eye",559],
        ["action/button_primary","check","응전 발동","respond",622],
        ["action/button_outline","pass","패스","pass",622],
      ];
      for(const [asset,icon,label,action,y] of buttons){
        const pass=action==="pass", r=action==="eye"?[1576,y,306,49]:[pass?1738:1576,y,144,64];
        this.sprite(asset,r);
        const text=pass?"#fff":"#111318";
        this.icon(icon,[r[0]+14,r[1]+15,32,32],text);
        this.glyph(label,[r[0]+48,r[1]+5,r[2]-56,r[3]-10],32,text);
        this.hit("action",r,{action});
      }
    }
  }
  connections(state,links,activeId) {
    const g=this.g;
    for(const [from,to] of links){
      const a=findCard(state,from),b=findCard(state,to);
      if(!a||!b)continue;
      const start=[a.point[0],a.point[1]+(a.side==="own"?-90:90)];
      const end=[b.point[0],b.point[1]+(b.side==="own"?-90:90)];
      const dy=(end[1]-start[1])*.56;
      g.save();g.beginPath();g.moveTo(...start);
      g.bezierCurveTo(start[0],start[1]+dy,end[0],end[1]-dy,...end);
      g.lineWidth=8;g.strokeStyle="#11131a";g.stroke();
      g.lineWidth=4;g.strokeStyle="#ffdc22";g.stroke();g.restore();
      this.icon("defense",[end[0]-18,end[1]-18,36,36],"#ffdc22");
    }
    if(activeId){
      const item=findCard(state,activeId);
      if(item)this.icon("arrow_right",[item.point[0]-21,item.point[1]-151,42,38],"#ffdc22");
    }
  }
  gallery(state,view,t=1) {
    const config=view.gallery;
    if(!config)return;
    const entries=config.options??state[config.side][config.zone];
    const page=Math.min(config.page??0,Math.max(0,Math.ceil(entries.length/7)-1));
    const list=entries.slice(page*7,page*7+7);
    const g=this.g;
    const y=HEIGHT-274+(1-ease.outCubic(t))*260;
    const x=592;
    g.save();g.globalAlpha*=.48+.52*t;
    this.sprite("gallery/body",[x,y,912,274]);
    this.sprite("gallery/header_tag",[x+22,y+12,318,42]);
    const label=config.options?"응전 후보":(config.side==="own"?"내 ":"상대 ")+zoneName[config.zone];
    this.glyph(label,[x+41,y+14,230,37],31,"#fff",{left:true,italic:true});
    this.glyph(entries.length+"장  ·  "+(entries.length?page+1:0)+" / "+Math.ceil(entries.length/7),[x+625,y+15,215,34],27);
    this.icon("close",[x+856,y+16,32,32]);
    this.hit("close",[x+839,y+4,72,60]);
    if(!entries.length)this.glyph("표시할 카드 없음",[x+242,y+62,430,145],26);
    const offset=(912-(list.length*116+Math.max(0,list.length-1)*10))/2;
    list.forEach((card,i)=>{
      const p=[x+offset+i*126+58,y+137];
      this.floating(card,"tile",p,{selected:view.selection===card.id});
      if(view.selection===card.id)this.sprite("gallery/tile_selected",[p[0]-58,p[1]-81,116,162]);
      this.hit("galleryCard",[p[0]-58,p[1]-81,116,162],{id:card.id,card});
    });
    if(entries.length>7) {
      for(const dir of [-1,1]){
        const px=dir<0?x+18:x+854;
        this.sprite("gallery/nav_button",[px,y+217,40,38]);
        this.icon(dir<0?"arrow_left":"arrow_right",[px+8,y+222,24,26]);
        this.hit("page",[px,y+216,44,40],{dir});
      }
      for(let i=0;i<Math.ceil(entries.length/7);i++)this.sprite("gallery/page_dot_"+(page===i?"active":"inactive"),[x+450+(i-page)*23,y+238,14,14]);
    }
    g.restore();
  }
  ribbon(active,t,profile){
    if(!profile.cutin||t<=0||t>=1)return;
    const type={turn:active.side==="enemy"?"enemy_turn":"your_turn",manifest:"manifest",
      defense:"defense",raidIntro:"raid",chainIntro:"chain_resolution",response:"response",priority:"response",spell:"response"}[active.kind];
    if(!type)return;
    const g=this.g, enter=ease.outQuart(span(t,0,.33)),out=ease.inCubic(span(t,.69,1));
    const opacity=Math.min(1,span(t,0,.12),1-span(t,.81,1));
    const x=-1550*(1-enter)+1550*out;
    g.save();g.globalAlpha*=opacity;
    g.fillStyle="rgba(8,11,16,.32)";g.fillRect(0,0,WIDTH,HEIGHT);
    this.sprite("motion/speed_streak",[x-105,287,1830,200]);
    this.sprite("motion/ribbon_black",[x-82,364,1770,246]);
    this.sprite("motion/ribbon_yellow",[x-98,545,1300,74]);
    this.sprite("title/ko/"+type,[x+302,389,584,153]);
    const subtitle=active.definition?PROJECT.cards[active.definition].name:active.kind==="chainIntro"?"CHAIN RESOLUTION":
      active.kind==="priority"?"응전 우선권":active.kind==="raidIntro"?"RAID":"";
    if(subtitle)this.glyph(subtitle,[x+330,546,497,55],43,"#13151a",{italic:true});
    if(active.definition&&enter>.45){
      const portrait=[x+1060,314,378,330], d=PROJECT.cards[active.definition];
      g.drawImage(masked("motion/cutin_portrait_mask","cards/"+d.art,378,330),...portrait);
      this.sprite("motion/cutin_portrait_outline",portrait);
    }
    g.restore();
  }
  particles(point,t,count,color="#ffdb22"){
    if(t<=0||t>=1||!count)return;
    const g=this.g;
    g.save();g.globalAlpha=(1-t)**1.6;g.fillStyle=color;
    for(let i=0;i<count;i++){
      const ang=(i*2.39996323)%Math.PI/Math.PI*10;
      const len=(42+(i*53)%83)*ease.outCubic(t);
      g.save();g.translate(point[0]+Math.cos(ang)*len,point[1]+Math.sin(ang)*len*.66);
      g.rotate(ang+.15);g.fillRect(-8,-1.4,15*(1-t*.7),2.8);g.restore();
    }
    g.restore();
  }
  impact(point,t,profile){
    const g=this.g;
    if(t<=0||t>=1)return;
    const rad=mix(23,124,ease.outCubic(t));
    g.save();g.globalAlpha=(1-t)**2*.74;g.lineWidth=3;g.strokeStyle="#f9dd51";
    g.beginPath();g.ellipse(...point,rad,rad*.58,-.25,0,Math.PI*2);g.stroke();
    this.sprite("motion/impact_slash",[point[0]-121,point[1]-80,242,160]);g.restore();
    this.particles(point,t,profile.particles);
  }
  amount(point,delta,t,profile) {
    if(t<=0||t>=1)return;
    const g=this.g;
    const up=ease.outCubic(t)*profile.y;
    g.save();g.globalAlpha=1-span(t,.72,1);
    this.glyph((delta>0?"+":"−")+Math.abs(delta),[point[0]-77+profile.x*t,point[1]-67-up,154,83],
      69*mix(1.24,1,ease.outCubic(t)),delta>0?"#b9f1c4":"#fff5e7",{italic:true,stroke:7});
    g.restore();
  }
  amountAnchor(state,side,id){
    return findCard(state,id)?.point??center(box("hud/life_"+(side==="own"?"player":"enemy")));
  }
  motion(frame,view) {
    if(!frame.event)return;
    const {event:e,progress:t,profile:p,before,after,localTime}=frame;
    const curve=ease[p.easing]??ease.outCubic;
    const origin=findCard(before,e.id);
    let s=curve(t);
    if(e.from&&e.to&&origin){
      const from=origin.point;
      const end=e.to==="field"?fieldCenter(e.side,e.slot):e.to==="hand"
        ?fan(e.side,after[e.side].hand.length-1,after[e.side].hand.length).point:center(zoneRect(e.side,e.to));
      const point=between(from,end,s);
      point[0]+=p.x*Math.sin(Math.PI*s);point[1]-=p.y*4*s*(1-s);
      const hidden=(e.kind==="draw"&&e.side==="enemy")||e.kind==="mill";
      const shrinking=["discard","necromancy","devour","destroy","mill"].includes(e.kind);
      const kind=hidden?"back":e.from==="field"?"field":"hand";
      const fromScale=e.from==="deck"?.45:e.from==="grave"?.57:1;
      this.floating(origin.card,kind,point,{angle:p.rotate*Math.sin(Math.PI*s),
        scale:mix(fromScale,p.scale,s),alpha:shrinking?1-span(t,.73,1):1});
      if(["summon","special"].includes(e.kind))this.particles(end,span(t,.55,1),p.particles);
      if(e.kind==="destroy"||e.kind==="devour")this.particles(from,span(t,.05,.9),p.particles,"#f5e7bd");
      return;
    }
    if(e.kind==="impact"||e.kind==="direct"){
      const defender=findCard(before,e.target);
      const target=defender?.point??this.amountAnchor(before,e.side==="own"?"enemy":"own",null);
      const start=origin.point, dir=e.side==="own"?1:-1;
      const wind=[start[0]+p.x,start[1]+dir*p.y];
      const contact=between(start,target,e.kind==="direct"?.91:.8);
      const hold=Math.min(.23,p.freeze/Math.max(1,p.duration));
      const motionT=t<.51?t:Math.max(.51,(t-hold)/(1-hold));
      let point=motionT<.31?between(start,wind,ease.outCubic(span(motionT,0,.31))):
        motionT<.52?between(wind,contact,ease.inCubic(span(motionT,.31,.52))):
        between(contact,start,ease.outCubic(span(motionT,.52,1)));
      const recoil=Math.sin(span(t,.52,.92)*Math.PI*6)*p.shake*(1-span(t,.52,.92));
      if(defender)this.floating(t>.52?findCard(after,e.target)?.card??defender.card:defender.card,"field",
        [target[0]+recoil,target[1]-Math.sin(Math.PI*span(t,.52,.89))*12*dir],{scale:1,badges:true});
      const attacker= t>=p.commit ? findCard(after,e.id)?.card??origin.card : origin.card;
      this.floating(attacker,"field",point,{angle:p.rotate*Math.sin(Math.PI*t),scale:1+(p.scale-1)*Math.sin(Math.PI*t),badges:true});
      this.impact(contact,span(t,.5,1),p);
      for(const [side,id,delta] of e.hits??[])this.amount(id===origin.card.id?point:target,delta,span(t,.5,1),{...p,y:60});
    }
    if(e.kind==="damage"||e.kind==="heal"){
      const point=this.amountAnchor(before,e.side,e.id);
      if(e.kind==="damage")this.impact(point,span(t,0,.9),p);
      else this.particles(point,t,p.particles,"#c9f4d3");
      this.amount(point,e.amount,span(t,.05,1),p);
    }
    if(e.kind==="resource"){
      const index=Object.keys(before[e.side].resources).indexOf(e.resource);
      const r=resourceRect(e.side,index),point=center(r);
      const g=this.g, pulse=Math.sin(Math.PI*t);
      g.save();g.translate(...point);g.scale(1+(p.scale-1)*pulse,1+(p.scale-1)*pulse);
      this.sprite("hud/resource_chip",[-r[2]/2,-r[3]/2,r[2],r[3]]);
      this.icon(e.resource,[-46,-18,36,36]);
      this.glyph(String(frame.state[e.side].resources[e.resource]),[0,-22,44,44],41,"#fff",{italic:true});
      g.restore();
      this.amount([point[0],point[1]+(e.side==="enemy"?106:0)],e.amount,span(t,.1,1),{...p,y:23});
    }
    if(e.kind==="manifest"&&origin){
      const card=t<.64?origin.card:findCard(after,e.id).card;
      const scale=t<.64?mix(1,.72,span(t,0,.64)):mix(.8,1,span(t,.64,1))*mix(p.scale,1,span(t,.64,1));
      this.floating(card,"field",origin.point,{scale,badges:true});
      this.particles(origin.point,span(t,.63,1),p.particles);
    }
    if(e.kind==="effect"){
      for(const item of [origin,findCard(before,e.target)])if(item?.zone==="field"){
        const g=this.g;g.save();g.globalAlpha=Math.sin(Math.PI*t);
        projected(g,art.get("card/outline_selected"),fieldQuad(item.side,item.index),"outline:"+item.side+item.index);
        g.restore();this.particles(item.point,span(t,.2,1),p.particles);
      }
    }
    if(e.kind==="defense"){
      const g=this.g;g.save();g.globalAlpha=ease.outCubic(span(t,.15,.67));
      this.connections(before,e.links??[],view.attacker);g.restore();
    }
    const cutIn=Math.min(p.duration,p.cutin);
    if(cutIn>0)this.ribbon(e,span(localTime,0,cutIn),p);
  }
  draw(frame,view){
    const state=frame.state,e=frame.event;
    this.hits.length=0;
    this.board();
    const skip=new Set();
    if(e&&(e.from||["manifest","impact","direct"].includes(e.kind)))skip.add(e.id);
    if(e?.kind==="impact")skip.add(e.target);
    for(const side of ["enemy","own"])state[side].field.forEach((card,i)=>{
      if(card&&!skip.has(card.id))this.field(card,side,i,view.selection===card.id||view.hover===card.id||view.attacker===card.id);
    });
    this.hands(state,skip,view.selection,view.hover);
    this.hud(state);
    this.action(state,e??frame.hold,view);
    const inspected=view.detail??findCard(state,view.hover??view.selection)?.card
      ??(e?.definition?unit("show",e.definition):null)??state.own.field.find(card=>card);
    this.detail(inspected,!!e?.definition);
    this.connections(state,view.manualLinks??(e?.kind==="defense"?[]:state.links),view.attacker);
    this.motion(frame,view);
    const browsing=e??frame.hold;
    if(browsing?.kind==="gallery"&&!view.gallery&&!view.hideGallery){
      this.gallery(state,{...view,gallery:{side:browsing.side,zone:browsing.zone}},frame.progress);
    }
    this.gallery(state,view);
  }
}
