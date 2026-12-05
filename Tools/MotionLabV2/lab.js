"use strict";

const byId=id=>document.getElementById(id);
const DEFAULT_FIELDS={duration:400,delay:65,easing:"outCubic",x:0,y:0,rotate:0,scale:1,particles:0,shake:0,freeze:0,cutin:0};
const FIELD_INFO={
  duration:["길이 (ms)",80,3000,10],delay:["간격 (ms)",0,1200,5],
  easing:["가감속"],x:["가로 이동 (px)",-320,320,1],y:["세로 이동 (px)",-240,360,1],
  rotate:["회전 (°)",-180,180,1],scale:["크기 배율",.05,2,.01],particles:["입자 수",0,32,1],
  shake:["반동 (px)",0,28,.5],freeze:["히트스톱 (ms)",0,200,1],cutin:["컷인 (ms)",0,3000,10],
};
const A=Object.fromEntries(Object.entries(MOTION).map(([id,clip])=>[id,{...DEFAULT_FIELDS,...clip}]));
const B=copy(A);
const screen=new Renderer(byId("screen")), reference=new Renderer(byId("reference"));

function compile(scene, profile) {
  let clock=0, state=copy(scene.state);
  const events=scene.events.map((event,index)=>{
    const p=profile[event.kind];
    const before=copy(state);
    apply(state,event.ops);
    const after=copy(state);
    const start=clock,end=start+p.duration;
    clock=end+p.delay;
    return {index,event,profile:p,before,after,start,end,next:clock};
  });
  return {events,duration:clock,initial:scene.state,final:state};
}
function sample(queue,time) {
  const entry=queue.events.find(row=>time<row.next);
  if(!entry){
    return {state:queue.final,event:null,progress:1,localTime:0,index:queue.events.length,hold:queue.events.at(-1)?.event};
  }
  const localTime=Math.min(entry.profile.duration,Math.max(0,time-entry.start));
  const progress=localTime/entry.profile.duration;
  return {...entry,localTime,progress,
    event:progress<1?entry.event:null,hold:entry.event,
    state:progress>=(entry.profile.commit??1)?entry.after:entry.before};
}
function matchTime(frame, other) {
  if(!other.events[frame.index])return other.duration;
  const otherEvent=other.events[frame.index];
  return frame.event ? otherEvent.start+frame.progress*otherEvent.profile.duration : otherEvent.end;
}

let scenario="full", queue, baseline, view={}, position=0, playing=false, stamp=0, requested=false, currentIndex=-1;
let cueIndex=-1, audioContext=null;
const ui={scenario:byId("scenario"),clip:byId("clip"),seek:byId("seek"),play:byId("play"),
  loop:byId("loop"),speed:byId("speed"),queue:byId("queue"),markers:byId("markers"),compare:byId("compare")};

const option=(value,caption)=>new Option(caption,value);
const button=(caption,action)=>{const b=document.createElement("button");b.type="button";b.textContent=caption;b.onclick=action;return b;};
const seconds=ms=>(ms/1000).toFixed(3)+" s";

function presentedView(frame, draft) {
  const event=frame.event??frame.hold;
  const options=event?.candidates?.map(id=>findCard(frame.state,id)?.card).filter(Boolean);
  if(!options?.length || frame.state.priority!=="own")return draft;
  return {...draft,response:true,
    gallery:draft.gallery??(draft.hideGallery?null:{options,side:"own",zone:"hand",page:0})};
}

function render() {
  if(!queue)return;
  const frame=sample(queue,position);
  screen.draw(frame,presentedView(frame,view));
  if(ui.compare.checked){
    const origin=sample(baseline,matchTime(frame,baseline));
    reference.draw(origin,presentedView(origin,{}));
  }
  ui.seek.value=Math.round(position);
  byId("time").value=seconds(position);
  byId("current").value=frame.event?.label??(position>=queue.duration?"재생 완료":frame.hold?.label??"준비");
  if(currentIndex!==frame.index) {
    currentIndex=frame.index;
    for(const container of [ui.queue,ui.markers]){
      [...container.querySelectorAll("button")].forEach((b,i)=>b.classList.toggle("active",i===currentIndex));
    }
    if(playing){
      const row=ui.queue.children[currentIndex];
      if(row&&row.offsetTop+row.offsetHeight>ui.queue.scrollTop+ui.queue.clientHeight+ui.queue.offsetTop){
        ui.queue.scrollTop=row.offsetTop-ui.queue.offsetTop-ui.queue.clientHeight+row.offsetHeight;
      }
    }
  }
}

function playSound(kind) {
  if(!audioContext||!byId("audio").checked)return;
  const osc=audioContext.createOscillator(),amp=audioContext.createGain();
  const now=audioContext.currentTime,hit=["impact","direct","destroy","damage"].includes(kind);
  osc.type=hit?"triangle":"sine";
  osc.frequency.setValueAtTime(hit?126:480,now);
  osc.frequency.exponentialRampToValueAtTime(hit?52:320,now+.09);
  amp.gain.setValueAtTime(.045,now);amp.gain.exponentialRampToValueAtTime(.0001,now+.13);
  osc.connect(amp).connect(audioContext.destination);
  osc.start(now);osc.stop(now+.135);
}
function cues(before,after){
  for(const row of queue.events){
    if(row.profile.sound==null)continue;
    const cue=row.start+row.profile.sound/Math.max(1,MOTION[row.event.kind].duration)*row.profile.duration;
    if(cue>=before&&cue<after&&cueIndex!==row.index){cueIndex=row.index;playSound(row.event.kind)}
  }
}
function tick(now) {
  requested=false;
  if(!playing)return;
  const elapsed=(stamp?now-stamp:0)*Number(ui.speed.value);
  stamp=now;
  const next=position+elapsed;
  cues(position,Math.min(next,queue.duration));
  if(next>=queue.duration){
    if(ui.loop.checked){
      position=next%queue.duration;cueIndex=-1;view={};
    } else {position=queue.duration;pause();}
  }else position=next;
  render();
  if(playing&&!requested){requested=true;requestAnimationFrame(tick);}
}
function pause(){
  playing=false;stamp=0;ui.play.textContent="재생";ui.play.setAttribute("aria-pressed","false");
}
function play(){
  if(!queue)return;
  if(playing){pause();return;}
  if(position>=queue.duration){position=0;cueIndex=-1;}
  if(byId("audio").checked){
    audioContext??=new AudioContext();
    if(audioContext.state==="suspended")audioContext.resume().catch(()=>{});
  }
  view.gallery=null;view.hideGallery=false;view.manualLinks=undefined;view.attacker=null;
  playing=true;stamp=0;ui.play.textContent="일시정지";ui.play.setAttribute("aria-pressed","true");
  if(!requested){requested=true;requestAnimationFrame(tick);}
}
function seek(value,{keepView=false}={}){
  pause();
  position=Math.max(0,Math.min(queue.duration,value));
  if(!keepView)view={};
  cueIndex=-1;
  render();
}
function setupQueue(preserve=false) {
  const anchor=preserve&&queue?sample(queue,position):null;
  queue=compile(SCENARIOS[scenario],B);
  baseline=compile(SCENARIOS[scenario],A);
  currentIndex=-1;
  ui.seek.max=queue.duration;
  byId("length").value=seconds(queue.duration);
  byId("queue-count").textContent=queue.events.length+"개";
  ui.queue.replaceChildren();
  ui.markers.replaceChildren();
  for(const {index,start,event} of queue.events) {
    const jump=()=>{ui.clip.value=event.kind;editFields();seek(start);};
    const li=document.createElement("li"),row=button("",jump);
    const cells=[seconds(start),event.label];
    cells.forEach((value,i)=>{
      const span=document.createElement("span");span.textContent=value;
      if(i===0)span.className="event-time";
      row.append(span);
    });
    li.append(row);ui.queue.append(li);
    const mark=button("",jump);mark.title=event.label;mark.setAttribute("aria-label",event.label);
    mark.style.left=(start/queue.duration*100)+"%";mark.dataset.index=index;
    ui.markers.append(mark);
  }
  if(anchor) {
    position=matchTime(anchor,queue);render();
  } else seek(0);
}
function pickScenario(id,at=null) {
  scenario=id;ui.scenario.value=id;
  ui.clip.value=SCENARIOS[id].events[0].kind;
  editFields();setupQueue();
  if(at){
    const index=queue.events.findIndex(entry=>entry.event.kind===at);
    if(index>=0)seek(queue.events[index].start);
  }
}
function editFields() {
  const dest=byId("fields"),id=ui.clip.value;
  dest.replaceChildren();
  for(const [key,[label,min,max,step]] of Object.entries(FIELD_INFO)){
    const l=document.createElement("label");
    l.textContent=label;
    let input;
    if(key==="easing"){
      input=document.createElement("select");
      for(const item of Object.keys(ease))input.add(option(item,item));
    } else {
      input=document.createElement("input");input.type="number";input.min=min;input.max=max;input.step=step;
    }
    input.id="param-"+key;input.value=B[id][key];
    input.addEventListener("input",()=>{
      if(input.value==="")return;
      B[id][key]=key==="easing"?input.value:Math.max(min,Math.min(max,Number(input.value)));
      setupQueue(true);
    });
    input.addEventListener("change",()=>{input.value=B[id][key]});
    l.append(input);dest.append(l);
  }
}
function jsonExport() {
  const clips=Object.fromEntries(Object.entries(B).map(([id,p])=>{
    const previous=MOTION[id];
    return [id,{id,label:p.name,server:p.server,durationMs:p.duration,delayMs:p.delay,easing:p.easing,
      transform:{x:p.x,y:p.y,rotationDeg:p.rotate,scale:p.scale},
      particles:p.particles,localShakePx:p.shake,hitStopMs:p.freeze,cutInMs:Math.min(p.cutin,p.duration),
      sound:p.sound==null?null:{cue:id,timeMs:Math.round(p.sound/previous.duration*p.duration)},
      keyframes:p.keys.map(([ms,note])=>({timeMs:Math.round(ms/previous.duration*p.duration),note})),
      stateCommitMs:Math.round(p.duration*(p.commit??1)),
      completion:"Visual cleanup and release overlay at clip end. Snapshot owns gameplay state.",
      parallel:id==="impact"||id==="direct"?["impact-flash","health-popups"]:id==="response"?["cut-in","chain-panel"]:[]}];
  }));
  return {version:"2.0",stage:{resolution:[1920,1080],origin:"top-left",axisY:"down"},
    timeUnit:"milliseconds",authority:"Authored fixture outcomes only. Never changes server rules, deadlines or Unity Time.timeScale.",
    legacyReference:PROJECT.originalMotion,clips,
    scenarios:Object.fromEntries(Object.entries(SCENARIOS).map(([id,s])=>[id,{label:s.name,initialState:s.state,events:s.events}]))};
}

function saveExport(){
  const url=URL.createObjectURL(new Blob([JSON.stringify(jsonExport(),null,2)+"\n"],{type:"application/json"}));
  const a=document.createElement("a");a.href=url;a.download="ProjectC_Motion_Lab_V2.json";a.click();
  setTimeout(()=>URL.revokeObjectURL(url),1000);
}

function openZone(side,zone){
  pause();view.gallery={side,zone,page:0};view.hideGallery=false;render();
}
function chooseControl(action,frame) {
  if(action==="eye"){
    pause();view.hideGallery=!view.hideGallery;view.gallery=null;render();return;
  }
  if(action==="respond"){
    const response=presentedView(frame,view);
    if(response.response&&view.selection==="ink"){
      if(scenario==="responsePass"){
        pickScenario("chain");
        seek(queue.events.findLast(row=>row.event.candidates).next);
      }
      play();
    }
    return;
  }
  if(action==="manifest"){pickScenario("manifest");play();return;}
  if(action==="defense"){
    if(scenario==="defense"&&view.manualLinks?.length){view.manualLinks=undefined;view.attacker=null;play();return;}
    pickScenario("defense","defense");return;
  }
  const ownPriority=presentedView(frame,view).response;
  if(ownPriority){pickScenario("responsePass","priority");const last=queue.events.findLast(r=>r.event.kind==="priority");seek(last.start+last.profile.duration);play();return;}
  if(scenario==="browse"||view.gallery){view.gallery=null;view.hideGallery=true;render();return;}
  pickScenario("turn");play();
}
function interact(hit) {
  if(!hit)return;
  const frame=sample(queue,position);
  if(hit.type==="zone")openZone(hit.side,hit.zone);
  if(hit.type==="close"){
    view.gallery=null;view.hideGallery=true;render();
  }
  if(hit.type==="page"){
    if(!view.gallery&&frame.hold?.kind==="gallery")view.gallery={side:frame.hold.side,zone:frame.hold.zone,page:0};
    if(view.gallery){
      const length=(view.gallery.options??frame.state[view.gallery.side][view.gallery.zone]).length;
      view.gallery.page=Math.max(0,Math.min(Math.ceil(length/7)-1,(view.gallery.page??0)+hit.dir));render();
    }
  }
  if(hit.type==="action")chooseControl(hit.action,frame);
  if(hit.type==="chain"){
    view.detail=unit("inspect",hit.definition);render();
  }
  if(hit.type==="card"||hit.type==="galleryCard"||hit.type==="field"){
    if(hit.type==="galleryCard")pause();
    const card=hit.card??findCard(frame.state,hit.id)?.card;
    if(card){view.detail=card;view.selection=card.id}
    if(scenario==="defense"&&hit.type==="field"&&!playing){
      if(hit.id==="raider")view.attacker=hit.id;
      if(hit.id==="block"&&view.attacker)view.manualLinks=view.manualLinks?.length?[]:[["raider","block"]];
    }
    render();
  }
}
function hitFrom(event){
  const rect=screen.g.canvas.getBoundingClientRect();
  return screen.hitAt((event.clientX-rect.left)*WIDTH/rect.width,(event.clientY-rect.top)*HEIGHT/rect.height);
}

async function setup() {
  await loadArt();
  for(const [id,s] of Object.entries(SCENARIOS))ui.scenario.add(option(id,s.name));
  for(const [id,m] of Object.entries(MOTION))ui.clip.add(option(id,m.name));
  ui.scenario.onchange=()=>pickScenario(ui.scenario.value);
  ui.clip.onchange=editFields;
  ui.play.onclick=play;
  ui.seek.oninput=()=>seek(Number(ui.seek.value));
  byId("reset").onclick=()=>seek(0);
  byId("prev").onclick=()=>seek(position-1000/60);
  byId("next").onclick=()=>seek(position+1000/60);
  byId("fullscreen").onclick=()=>document.fullscreenElement?document.exitFullscreen():byId("stage").requestFullscreen();
  byId("export").onclick=saveExport;
  byId("restore").onclick=()=>{B[ui.clip.value]=copy(A[ui.clip.value]);editFields();setupQueue(true)};
  ui.compare.onchange=()=>{byId("stage").classList.toggle("split",ui.compare.checked);render()};
  const canvas=screen.g.canvas;
  canvas.onclick=event=>interact(hitFrom(event));
  canvas.onpointermove=event=>{
    const hit=hitFrom(event),hover=hit?.id??null;
    canvas.style.cursor=hit?"pointer":"default";
    if(!playing&&hover!==view.hover){view.hover=hover;render();}
  };
  canvas.onpointerleave=()=>{if(!playing){view.hover=null;render();}};
  document.addEventListener("keydown",event=>{
    if(event.target.matches("input,select,button"))return;
    if(event.code==="Space"){event.preventDefault();play();}
    if(event.key==="ArrowLeft"||event.key==="ArrowRight"){event.preventDefault();seek(position+(event.key==="ArrowLeft"?-1:1)*1000/60);}
    if(event.key==="Escape"&&view.gallery){view.gallery=null;view.hideGallery=true;render();}
  });
  // Compile all scenarios up front. Fixture errors are visible at startup.
  for(const scene of Object.values(SCENARIOS))compile(scene,B);
  pickScenario("full");
  byId("loading").hidden=true;
  window.MotionLab={
    select:pickScenario,seek,play,pause,export:jsonExport,
    inspect:()=>({scenario,position,duration:queue.duration,playing,state:copy(sample(queue,position).state),
      events:queue.events.map(r=>({event:r.event.kind,label:r.event.label,start:r.start,end:r.end})),
      hits:copy(screen.hits)}),
    assetCount:art.size,
  };
}
setup().catch(error=>{byId("loading").textContent=error.message;console.error(error)});
