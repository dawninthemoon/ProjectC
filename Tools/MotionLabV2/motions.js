"use strict";

const MOTION = {
  turn:       {name:"턴 전환", server:"ActivePlayerId snapshot transition", duration:720, easing:"outCubic", keys:[[0,"판 진입"],[150,"홀드"],[485,"퇴장"]], cutin:720, sound:150},
  draw:       {name:"드로우", server:"Draw", duration:650, easing:"outCubic", keys:[[0,"덱에서 출발"],[300,"정점"],[650,"손패 도착"]], y:115, rotate:22, scale:1, sound:430},
  summon:     {name:"일반 소환", server:"Summon", duration:340, easing:"outCubic", keys:[[0,"이동 시작"],[235,"슬롯 도착"],[340,"정착"]], y:68, rotate:-10, scale:1.06, particles:7, sound:235},
  special:    {name:"특수 소환", server:"SpecialSummon", duration:460, easing:"outCubic", keys:[[0,"묘지에서 출발"],[320,"슬롯 도착"],[460,"정착"]], y:90, scale:1.05, particles:8, sound:320},
  discard:    {name:"폐기 · 손패 → 묘지", server:"Discard", duration:355, easing:"inOutCubic", keys:[[0,"비용 카드 이탈"],[355,"묘지 도착"]], y:70, rotate:24, scale:.27, sound:235},
  necromancy: {name:"강령 · 묘지 → 제외", server:"Necromancy", duration:330, easing:"inOutCubic", keys:[[0,"묘지에서 비용 이동"],[330,"제외 반영"]], y:80, rotate:-28, scale:.35, sound:240},
  devour:     {name:"포식 · 재료 이동", server:"Devour", duration:395, easing:"inCubic", keys:[[0,"재료 이탈"],[290,"소환 슬롯으로 수렴"],[395,"재료 처리"]], y:38, rotate:16, scale:.15, particles:8, sound:300},
  manifest:   {name:"현현", server:"Manifest (PreviousCard → Card)", duration:760, easing:"outCubic", keys:[[0,"기존 카드"],[230,"현현 컷인"],[480,"카드 교체"],[760,"정착"]], cutin:590, scale:1.12, particles:10, sound:480},
  effect:     {name:"효과 · 대상 강조", server:"Effect / EffectTarget", duration:440, easing:"outCubic", keys:[[0,"효과 원천"],[125,"대상 강조"],[440,"상태 출력"]], particles:5, sound:125},
  mill:       {name:"밀링 · 덱 → 묘지", server:"Effect + authorized zone snapshot delta (preview movement)", duration:290, easing:"outCubic", keys:[[0,"덱 출발"],[290,"묘지 반영"]], y:72, scale:.29, rotate:15, sound:180},
  salvage:    {name:"회수 · 묘지 → 손패", server:"Effect + authorized zone snapshot delta (preview movement)", duration:440, easing:"outCubic", keys:[[0,"묘지 출발"],[440,"손패 도착"]], y:80, scale:1, rotate:-13, sound:300},
  spell:      {name:"주문 발동", server:"Spell", duration:520, easing:"outCubic", keys:[[0,"주문 공개"],[120,"발동 컷인"],[520,"응전 창"]], cutin:470, y:55, rotate:-12, scale:.95, sound:120},
  priority:   {name:"응전 가능 · 우선권", server:"PriorityPlayerId and ResponseOptions", duration:550, easing:"outCubic", keys:[[0,"우선권 교대"],[120,"안내"],[340,"안내 퇴장"]], cutin:550, sound:120},
  response:   {name:"응전 발동", server:"Spell / Effect + ResponseStack append", duration:760, easing:"outCubic", keys:[[0,"진입"],[230,"발동 카드 컷인"],[510,"퇴장"]], cutin:760, sound:160},
  pass:       {name:"응전 패스", server:"PassSpellResponse / PassRaidResponse snapshot", duration:240, easing:"linear", keys:[[0,"패스"],[240,"우선권 갱신"]]},
  chainIntro: {name:"체인 해결 시작", server:"Chain", duration:720, easing:"outCubic", keys:[[0,"체인 컷인"],[130,"홀드"],[470,"퇴장"]], cutin:720, sound:130},
  chainLink:  {name:"체인 링크 해결", server:"ChainResolution[].Result, in published order", duration:600, easing:"outCubic", keys:[[0,"현재 링크 강조"],[100,"효과 단계"],[380,"결과 공개"],[600,"다음 링크"]], sound:380, commit:.64},
  raidIntro:  {name:"습격 선언", server:"Raid declaration snapshot", duration:540, easing:"outCubic", keys:[[0,"습격 컷인"],[110,"홀드"],[320,"퇴장"]], cutin:540, sound:110},
  defense:    {name:"방어자 배정", server:"AssignBlockers / Raid.Assignments", duration:500, easing:"outCubic", keys:[[0,"방어 창"],[140,"연결선 표시"],[500,"확정"]], cutin:430, sound:140},
  impact:     {name:"공격 · 방어 충돌", server:"Raid (Defender) + consecutive Health", duration:680, easing:"inOutCubic", keys:[[0,"준비"],[220,"돌진"],[350,"충돌"],[680,"복귀"]], particles:12, shake:7, freeze:46, y:30, scale:1.06, sound:350, commit:.52},
  direct:     {name:"직접 습격", server:"Raid (Direct) + consecutive Health", duration:690, easing:"inOutCubic", keys:[[0,"준비"],[210,"돌진"],[350,"타격"],[690,"복귀"]], particles:11, shake:7, freeze:38, y:32, scale:1.05, sound:350, commit:.51},
  damage:     {name:"피해", server:"Health (Delta < 0)", duration:415, easing:"outCubic", keys:[[0,"타격"],[85,"피해 숫자"],[415,"소멸"]], y:65, particles:7, shake:4, sound:45, commit:.14},
  heal:       {name:"회복", server:"Health (Delta > 0)", duration:480, easing:"outCubic", keys:[[0,"회복 강조"],[90,"회복량"],[480,"소멸"]], y:62, particles:7, sound:90, commit:.18},
  destroy:    {name:"파괴 · 필드 → 묘지", server:"Destroy", duration:470, easing:"inCubic", keys:[[0,"파괴 판정"],[120,"카드 수축"],[470,"묘지 도착"]], y:50, rotate:16, scale:.21, particles:12, sound:100},
  resource:   {name:"특수 자원 증감", server:"Resource (Previous → Value)", duration:400, easing:"outCubic", keys:[[0,"아이콘 강조"],[100,"수치 갱신"],[400,"정착"]], scale:1.12, sound:100, commit:.25},
  gallery:    {name:"공개 영역 열람", server:"Local browse; public snapshot only", duration:220, easing:"outCubic", keys:[[0,"하단 시작"],[100,"목록 표시"],[220,"정착"]], y:260},
};

const unit = (id, definition, attrs={}) => {
  const card = PROJECT.cards[definition];
  if (!card) throw new Error("Missing fixture definition: "+definition);
  return {id, definition, hp:card.hp, atk:card.atk, counter:card.counter, ...attrs};
};
const units = (prefix, ids) => ids.map((id,index)=>unit(prefix+index,id));
const base = {
  turn:5, active:"own", priority:"own", phase:"메인", timer:"02:58",
  own:{life:20, resources:{ki:3,spirit:5},
    field:[null,unit("raider",3009,{counter:0}), unit("ally",4010),null,null],
    hand:[unit("bell",2009),unit("ink",4020),unit("guide",2003),unit("inspector",5109),unit("ronin",5201)],
    deck:units("draw",[2001,3001,3004,4010,2002,3007,4016,4001,3011,3020,2009,4019,4008,2004,4014,4002,3006,3014]),
    grave:[unit("pay1",3001),unit("pay2",4010),unit("keeper",2001)], exile:[]},
  enemy:{life:20, resources:{ki:2,blood:4},
    field:[null,null,unit("block",3007),unit("enemyRaider",3010,{counter:0}),null],
    hand:[unit("rewind",3020),unit("drop1",3001),unit("drop2",4009),unit("mist",4018),unit("spare",3004)],
    deck:units("enemyDeck",[2001,3001,3011,3005,4019,2008,3018,4008,4005,4007,4006,4004,4002,4014,4015]),
    grave:[unit("enemyGrave",3002)], exile:[]},
  chain:[], links:[],
};

const copy = value=>structuredClone(value);
const set = (path,value)=>({op:"set",path,value});
const move = (side,id,from,to,slot)=>({op:"move",side,id,from,to,slot});
const link = (n,side,definition)=>({op:"link",n,side,definition});
const outcome = (n,result)=>({op:"result",n,result});
const evt = (kind,label,options={})=>({kind,label,ops:[],...options});
const mv = (kind,label,side,id,from,to,slot)=>evt(kind,label,{side,id,from,to,slot,ops:[move(side,id,from,to,slot)]});
const mark = (kind,label,phase,priority)=>evt(kind,label,{side:priority,ops:[set(["phase"],phase),set(["priority"],priority)]});
const changeHP = (kind,side,id,amount,life)=>evt(kind,MOTION[kind].name,{side,id,amount,ops:[set(id?[side,"field",id,"hp"]:[side,"life"],life)]});

function apply(state, ops) {
  for (const item of ops) {
    if (item.op === "set") {
      const path = item.path.slice();
      const key = path.pop();
      const target = path.reduce((entity, part) => Array.isArray(entity) && typeof part === "string"
        ? entity.find(card=>card?.id===part) : entity[part], state);
      if (!target) throw new Error("Unknown patch: "+item.path.join("."));
      target[key] = copy(item.value);
    } else if (item.op === "move") {
      const owner = state[item.side];
      const from = owner[item.from];
      const i = from.findIndex(card=>card?.id===item.id);
      if (i < 0) throw new Error("Card missing before movement: "+item.id);
      const card = from[i];
      if (item.from === "field") from[i]=null; else from.splice(i,1);
      if (item.to === "field") {
        if (owner.field[item.slot]) throw new Error("Fixture slot occupied: "+item.slot);
        owner.field[item.slot] = card;
      } else owner[item.to].push(card);
    } else if (item.op === "link") {
      state.chain.push({n:item.n,side:item.side,definition:item.definition,result:"Pending"});
    } else if (item.op === "result") {
      const entry=state.chain.find(entry=>entry.n===item.n);
      if (!entry || entry.result!=="Pending") throw new Error("Duplicate/unknown chain result");
      const latest=state.chain.findLast(candidate=>candidate.result==="Pending");
      if (entry!==latest) throw new Error("Results must follow reverse activation order");
      entry.result=item.result;
    }
  }
}

const summonNormal = [
  evt("draw","등불동자 드로우",{side:"own",id:"draw0",from:"deck",to:"hand",
    ops:[move("own","draw0","deck","hand"),set(["phase"],"메인")]}),
  mv("summon","등불동자 일반 소환","own","draw0","hand","field",0),
  evt("effect","등불동자의 소환 효과",{side:"own",id:"draw0"}),
  mv("mill","밀링 1/2","own","draw1","deck","grave"),
  mv("mill","밀링 2/2","own","draw2","deck","grave"),
];
const spellChain = [
  evt("spell","야행의 징 발동",{side:"own",id:"bell",definition:2009,ops:[move("own","bell","hand","grave"),link(1,"own",2009)]}),
  mark("priority","상대에게 주문 응전 우선권","주문 응전","enemy"),
  mv("discard","상대 폐기 비용 1/2","enemy","drop1","hand","grave"),
  mv("discard","상대 폐기 비용 2/2","enemy","drop2","hand","grave"),
  evt("response","역행의 주문 응전",{side:"enemy",id:"rewind",definition:3020,ops:[move("enemy","rewind","hand","grave"),link(2,"enemy",3020),set(["priority"],"own")]}),
  {...mark("priority","내게 주문 응전 우선권","주문 응전","own"),candidates:["ink"]},
  mv("necromancy","내 강령 비용 1/2","own","pay1","grave","exile"),
  mv("necromancy","내 강령 비용 2/2","own","pay2","grave","exile"),
  evt("response","봉쇄의 먹 재응전",{side:"own",id:"ink",definition:4020,ops:[move("own","ink","hand","grave"),link(3,"own",4020),set(["priority"],"enemy")]}),
  mark("pass","상대 패스","주문 응전","own"),
  mark("pass","내 패스","주문 응전",null),
  evt("chainIntro","체인 해결 시작"),
  evt("chainLink","3 · 봉쇄의 먹 해결",{n:3,ops:[outcome(3,"Resolved")]}),
  evt("chainLink","2 · 역행의 주문 무효",{n:2,ops:[outcome(2,"Negated")]}),
  evt("chainLink","1 · 야행의 징 해결",{n:1,ops:[outcome(1,"Resolved"),set(["priority"],"own"),set(["phase"],"메인")]}),
];
const combat = [
  evt("raidIntro","황혼의 방랑자 습격",{side:"own",id:"raider",ops:[set(["phase"],"방어자 배정"),set(["priority"],"enemy")]}),
  evt("defense","까마귀 전령 방어",{side:"enemy",links:[["raider","block"]],ops:[set(["links"],[["raider","block"]]),set(["phase"],"습격 응전")]}),
  mark("pass","습격 응전 패스 · 상대","습격 응전","own"),
  mark("pass","습격 응전 패스 · 나","습격 응전",null),
  evt("impact","충돌 · 양쪽 HP 1 감소",{side:"own",id:"raider",target:"block",
    hits:[["own","raider",-1],["enemy","block",-1]],ops:[set(["own","field","raider","hp"],2),set(["enemy","field","block","hp"],0),set(["own","field","raider","counter"],2),set(["links"],[])]}),
  mv("destroy","까마귀 전령 파괴","enemy","block","field","grave"),
];
const solo = (name, events, edit=()=>{})=>{const state=copy(base);edit(state);return {name,state,events};};
const SCENARIOS = {
  full:solo("자동 · 드로우부터 전투까지",[
    ...summonNormal, ...spellChain.slice(0,-1),
    mv("mill","야행의 징 · 밀링 1/2","own","draw3","deck","grave"),
    mv("mill","야행의 징 · 밀링 2/2","own","draw4","deck","grave"),
    spellChain.at(-1),
    ...combat, evt("turn","상대 턴",{side:"enemy",ops:[set(["active"],"enemy"),set(["priority"],"enemy"),set(["turn"],6),set(["phase"],"턴 시작")]})
  ],s=>{s.phase="턴 시작"}),
  draw:solo("드로우 · 공개/비공개",[
    summonNormal[0],mv("draw","상대 드로우 · 뒷면 유지","enemy","enemyDeck0","deck","hand")
  ]),
  summon:solo("일반 소환과 소환 효과",summonNormal),
  discard:solo("폐기 소환 · 까마귀 전령",[
    mv("discard","폐기 비용 지불","own","ronin","hand","grave"),
    mv("summon","까마귀 전령 소환","own","crow","hand","field",0),
    evt("effect","아군 공격 카운터 감소",{side:"own",id:"crow",target:"ally",ops:[set(["own","field","ally","counter"],1)]})
  ],s=>s.own.hand.push(unit("crow",3007))),
  necromancy:solo("강령 소환 · 회수 효과",[
    mv("necromancy","묘지 비용 제외","own","pay1","grave","exile"),
    mv("summon","망령 수집가 강령 소환","own","collector","hand","field",0),
    evt("effect","강령 소환 효과",{side:"own",id:"collector"}),
    mv("salvage","선택한 몬스터 회수","own","keeper","grave","hand"),
  ],s=>s.own.hand.push(unit("collector",2002))),
  devour:solo("포식 소환 · 탐식귀",[
    evt("devour","재료 몬스터 포식",{side:"own",id:"ally",from:"field",to:"field",slot:2,ops:[move("own","ally","field","grave")]}),
    evt("summon","탐식귀 소환 · 원본 스탯 계승",{side:"own",id:"devourer",from:"hand",to:"field",slot:2,
      ops:[move("own","devourer","hand","field",2),set(["own","field","devourer","atk"],3),set(["own","field","devourer","hp"],6)]}),
    mv("mill","포식 소환 효과 밀링","own","draw0","deck","grave"),
  ],s=>s.own.hand.push(unit("devourer",2008))),
  special:solo("특수 소환 · 묘지에서 필드로",[
    mv("necromancy","특수 소환 주문 강령 비용 1/2","own","pay1","grave","exile"),
    mv("necromancy","특수 소환 주문 강령 비용 2/2","own","pay2","grave","exile"),
    evt("spell",PROJECT.cards[2010].name+" 발동",{side:"own",id:"revive",definition:2010,ops:[move("own","revive","hand","grave"),link(1,"own",2010)]}),
    mark("pass","상대 패스","주문 응전","own"),
    mark("pass","내 패스","주문 응전",null),
    evt("chainIntro","체인 해결 시작"),
    mv("special","등불동자 특수 소환","own","keeper","grave","field",0),
    evt("chainLink","1 · 특수 소환 주문 해결",{n:1,ops:[outcome(1,"Resolved"),set(["phase"],"메인"),set(["priority"],"own")]}),
    evt("effect","등불동자 소환 효과",{side:"own",id:"keeper"}),
    mv("mill","소환 효과 밀링 1/2","own","draw0","deck","grave"),
    mv("mill","소환 효과 밀링 2/2","own","draw1","deck","grave"),
  ],s=>s.own.hand.push(unit("revive",2010))),
  manifest:solo("현현 · 여우불 길잡이 → 귀화의 길잡이",[
    evt("resource","기력 2 지불",{side:"own",resource:"ki",amount:-2,ops:[set(["own","resources","ki"],1)]}),
    evt("manifest","귀화의 길잡이 현현",{side:"own",id:"form",definition:2101,ops:[set(["own","field",0],unit("form",2101))]}),
    evt("effect","현현 효과 · 아군 카운터 감소",{side:"own",id:"form",target:"ally",ops:[set(["own","field","ally","counter"],1)]}),
  ],s=>{s.own.field[0]=unit("form",2003)}),
  defense:solo("방어 배정과 충돌",combat),
  direct:solo("직접 습격 · 리더 피해",[
    evt("raidIntro","직접 습격",{side:"own",id:"raider"}),
    evt("direct","상대 리더에게 피해 2",{side:"own",id:"raider",hits:[["enemy",null,-2]],ops:[set(["enemy","life"],18),set(["own","field","raider","counter"],2)]}),
  ],s=>{s.enemy.field=[null,null,null,null,null]}),
  recovery:solo("주문 · 피해와 회복",[
    evt("resource","영력 2 지불",{side:"own",resource:"spirit",amount:-2,ops:[set(["own","resources","spirit"],3)]}),
    evt("spell",PROJECT.cards[5112].name+" 발동",{side:"own",id:"damageSpell",definition:5112,target:"enemyRaider",
      ops:[move("own","damageSpell","hand","grave"),link(1,"own",5112)]}),
    mark("pass","상대 패스","주문 응전","own"),
    mark("pass","내 패스","주문 응전",null),
    evt("chainIntro","체인 해결 시작"),
    changeHP("damage","enemy","enemyRaider",-2,2),
    evt("chainLink","피해 주문 해결",{n:1,ops:[outcome(1,"Resolved")]}),
    evt("turn","상대 턴",{side:"enemy",ops:[set(["active"],"enemy"),set(["priority"],"enemy"),set(["turn"],6),set(["phase"],"메인"),set(["chain"],[])]}),
    evt("spell",PROJECT.cards[3014].name+" 발동",{side:"enemy",id:"healSpell",definition:3014,target:"enemyRaider",
      ops:[move("enemy","healSpell","hand","grave"),link(1,"enemy",3014)]}),
    mark("pass","내 패스","주문 응전","enemy"),
    mark("pass","상대 패스","주문 응전",null),
    evt("chainIntro","회복 주문 해결 시작"),
    changeHP("heal","enemy","enemyRaider",2,4),
    evt("chainLink","회복 주문 해결",{n:1,ops:[outcome(1,"Resolved")]}),
  ],s=>{s.own.hand.push(unit("damageSpell",5112));s.enemy.hand.push(unit("healSpell",3014))}),
  chain:solo("응전과 3링크 주문 체인",[
    ...spellChain.slice(0,-1),
    mv("mill","야행의 징 · 밀링 1/2","own","draw0","deck","grave"),
    mv("mill","야행의 징 · 밀링 2/2","own","draw1","deck","grave"),
    spellChain.at(-1),
  ]),
  fizzle:solo("방어 응전 · 교체와 불발",[
    mark("priority","방어자 배정 후 습격 응전","습격 응전","enemy"),
    mv("discard","그림자 바꿔치기 폐기 비용","enemy","drop1","hand","grave"),
    evt("response","교체 응전 L1",{side:"enemy",definition:3018,
      ops:[move("enemy","swap1","hand","grave"),link(1,"enemy",3018)]}),
    mark("pass","공격 측 패스","습격 응전","enemy"),
    mv("discard","바꿔치기 부적 폐기 비용 1/2","enemy","drop2","hand","grave"),
    mv("discard","바꿔치기 부적 폐기 비용 2/2","enemy","spare","hand","grave"),
    evt("response","같은 새 방어자를 지정하는 L2",{side:"enemy",definition:4017,
      ops:[move("enemy","swap2","hand","grave"),link(2,"enemy",4017)]}),
    mark("pass","공격 측 패스","습격 응전","enemy"),
    mark("pass","방어 측 패스","습격 응전",null),
    evt("chainIntro","확정된 해결 결과 순서"),
    evt("chainLink","2 · 교체 해결",{n:2,ops:[outcome(2,"Resolved"),set(["links"],[["raider","enemyRaider"]])]}),
    evt("chainLink","1 · 이미 배정된 대상이라 불발",{n:1,ops:[outcome(1,"Fizzled")]}),
  ],s=>{s.links=[["raider","block"]];s.enemy.hand.push(unit("swap1",3018),unit("swap2",4017))}),
  resources:solo("특수 자원 증감",[
    evt("resource","영력 +1",{side:"own",resource:"spirit",amount:1,ops:[set(["own","resources","spirit"],6)]}),
    evt("resource","혈력 −2",{side:"enemy",resource:"blood",amount:-2,ops:[set(["enemy","resources","blood"],2)]}),
  ]),
  turn:solo("턴 전환",[
    evt("turn","상대 턴",{side:"enemy",ops:[set(["active"],"enemy"),set(["priority"],"enemy"),set(["turn"],6),set(["phase"],"턴 시작")]}),
    mv("draw","상대 드로우","enemy","enemyDeck0","deck","hand")
  ]),
  browse:solo("공개 묘지 열람 · 15장",[evt("gallery","공개 묘지 열기",{side:"own",zone:"grave"})],
    s=>{s.own.grave=units("browse",[2001,2005,2009,3001,3003,3004,3005,3006,3007,3009,3011,3014,4007,4018,4020]);}),
};

// Two passes close a response window. All costs and final outcomes are explicit
// preview records rather than rule calculations inside the animation player.
SCENARIOS.responsePass=solo("응전 · 패스 선택",[
  ...spellChain.slice(0,6),
  mark("pass","내 패스","주문 응전","enemy"),
  mark("pass","상대 패스","주문 응전",null),
  evt("chainIntro","체인 해결 시작"),
  evt("chainLink","2 · 역행의 주문 해결",{n:2,ops:[outcome(2,"Resolved")]}),
  evt("chainLink","1 · 야행의 징 무효",{n:1,ops:[outcome(1,"Negated"),set(["priority"],"own"),set(["phase"],"메인")]}),
]);
