(function () {
  'use strict';
  const frame = document.getElementById('screen'), viewport = document.getElementById('viewport');
  const surface = document.getElementById('surface');
  const status = document.getElementById('status'), offline = document.getElementById('offline');
  const side = document.getElementById('side');
  const controls = document.getElementById('lan-controls');
  const reconnect = document.getElementById('reconnect');
  const aircraft = document.getElementById('lan-aircraft');
  let currentAircraft='', lastAircraft='';
  let socket, retry, timeout, epoch, sequence = 0, width = 1280, height = 1024, scale = 1, online = false;
  let serverTime = 0, localTime = 0, lastReceive = 0;
  let contentRect = null, rootId, nativeDocumentStyle;
  let gestures, maps, pinch;
  let nodes = new Map(), records = new Map(), inputGuard = new WeakMap(), images = new Map();
  let doc = frame.contentDocument;
  doc.open(); doc.write('<!doctype html><html><head><style id="native-css"></style><style>html,body{margin:0;overflow:hidden}iframe{border:0}html{font-family:Arial,sans-serif}canvas[data-incomplete] {outline:1px dashed #a98b4d}</style></head><body></body></html>'); doc.close();
  const css = doc.getElementById('native-css');
  const fixes = doc.createElement('link');
  fixes.rel = 'stylesheet'; fixes.href = '/client-fixes.css';
  doc.head.appendChild(fixes);
  const stylesheetNodes = new Map();
  pinch=window.EfbLanPinch?.({doc,record:n=>records.get(n.__efbId),online:()=>online,action:(...args)=>action(...args),repaint:(n,deep)=>render(viewRecords(n,deep)),cancelLegacy:()=>{finishMapTouch(true);if(gestures?.cancelAll())render(Array.from(records.values()));}});
  gestures = window.EfbLanGestures({doc,blocked:n=>pinch?.deferred(n),record:n=>records.get(n.__efbId),online:()=>online,action:(...args)=>action(...args),repaint:(n,deep)=>render(viewRecords(n,deep))});
  maps=window.EfbLanMaps?.({doc,online:()=>online,send,action:(...args)=>action(...args),scale:()=>scale});
  const quick=window.LefbQuick?.({doc,send,closeMap:()=>maps?.closeApp(),tap:(n,x,y)=>action(n,'tap',{x,y})});
  window.addEventListener('lefb-quick-settings',e=>quick?.configure(e.detail.enabled,e.detail.opacity));
  window.addEventListener('lefb-quick-dismiss',()=>quick?.close());
  function cancelGestures(){const first=gestures?.cancelAll(),second=pinch?.cancelAll(),third=dropPan();return first||second||third;}
  function held(n){return !!(panPreview?.target.contains(n)||gestures?.deferred(n)||pinch?.deferred(n));}
  function viewRecords(n,deep) {
    if(!n)return Array.from(records.values());
    const found=[];function visit(id){const r=records.get(id);if(!r)return;found.push(r);if(deep)for(const child of r.children||[])visit(child);}visit(n.__efbId);return found;
  }
  function fit() {
    // Keep native layout/coordinates intact, but exclude unused simulator texture
    // space from the fit calculation. The outer surface clips that space away.
    frame.style.width = width + 'px'; frame.style.height = height + 'px';
    const measured = (doc.querySelector('pmdg-tablet,ini-efb-a380-int,ini-efb-a380-ext') || doc.getElementById('FullScreen'))?.getBoundingClientRect();
    let r = contentRect || measured;
    if (!r || ![r.x,r.y,r.width,r.height].every(Number.isFinite) || r.width <= 0 || r.height <= 0)
      r = {x:0,y:0,width,height};
    // Auto Cruise is nested inside the status bar. Its fixed overlay must cover
    // the visible tablet, not the unused part of the simulator texture.
    for (const key of ['x','y','width','height'])
      doc.documentElement.style.setProperty('--efb-lan-view-' + key, r[key] + 'px');
    const availableHeight = Math.max(1, viewport.clientHeight);
    scale = Math.min(viewport.clientWidth / r.width, availableHeight / r.height);
    surface.style.width = r.width * scale + 'px'; surface.style.height = r.height * scale + 'px';
    surface.style.left = (viewport.clientWidth - r.width * scale) / 2 + 'px';
    surface.style.top = (availableHeight - r.height * scale) / 2 + 'px';
    frame.style.transform = 'scale(' + scale + ')';
    frame.style.left = -r.x * scale + 'px'; frame.style.top = -r.y * scale + 'px';
    maps?.refresh();
  }
  // Installed web apps need an opaque top-level surface, outside the mirrored iframe.
  // navigator.standalone covers iOS versions without display-mode media support.
  const standaloneMode = window.matchMedia('(display-mode: standalone)');
  function updateDisplayMode() {
    document.documentElement.classList.toggle('efb-standalone', navigator.standalone === true || standaloneMode.matches);
    fit();
  }
  if (standaloneMode.addEventListener) standaloneMode.addEventListener('change', updateDisplayMode);
  else standaloneMode.addListener(updateDisplayMode);
  window.addEventListener('pageshow', updateDisplayMode);
  updateDisplayMode();
  window.addEventListener('resize', fit);
  if (window.ResizeObserver) new ResizeObserver(fit).observe(viewport);
  window.visualViewport?.addEventListener('resize', fit);
  fit();
  function state(text, enabled) {
    if(!enabled&&cancelGestures())render(Array.from(records.values()));
    status.textContent = text; online = enabled; offline.hidden = enabled;
    quick?.update(enabled);
    const label=enabled?(currentAircraft||'—'):(lastAircraft?'Last used: '+lastAircraft:'—');
    if(aircraft.textContent!==label)aircraft.textContent=label;
    aircraft.setAttribute('aria-label',enabled?'Current aircraft':'Last used aircraft');
    maps?.refresh();
  }
  function send(m) { if (socket && socket.readyState === 1) socket.send(JSON.stringify(m)); }
  function safeUrl(v) { return /^(\/assets\/|\/resources\/|https?:\/\/|data:image\/|#)/i.test(v) ? v : ''; }
  const valueTimers = new WeakMap();
  function reportTileDisplay(event) {
    const image = event.target;
    if (image.matches?.('img[data-efb-lan-tile="bridged"]') && image.getAttribute('src')?.startsWith('/resources/')) {
      image.setAttribute('data-efb-lan-tile-display', event.type === 'load' ? 'loaded' : 'error');
    }
  }
  doc.addEventListener('load', reportTileDisplay, true);
  doc.addEventListener('error', reportTileDisplay, true);
  function syncValue(n, r, sourceEpoch) {
    clearTimeout(valueTimers.get(n)); valueTimers.delete(n);
    if (sourceEpoch !== epoch || nodes.get(r.id) !== n || !('value' in r)) return;
    const remaining = 1201 - (Date.now() - (inputGuard.get(n) || 0));
    if (remaining > 0) {
      // Do not discard a server-side conversion while protecting active typing.
      // Reconcile the newest record once the existing input guard expires.
      if (n.value !== r.value || n.checked !== r.checked) valueTimers.set(n, setTimeout(() => {
        const latest = records.get(r.id);
        if (latest) syncValue(n, latest, sourceEpoch);
      }, remaining));
      return;
    }
    if (n.value !== r.value) n.value = r.value;
    if ('checked' in r) n.checked = r.checked;
  }
  function update(r) {
    let n = nodes.get(r.id);
    if (!n) { n = r.tag ? doc.createElementNS(r.ns || 'http://www.w3.org/1999/xhtml', r.tag) : doc.createTextNode(''); nodes.set(r.id, n); n.__efbId = r.id; }
    if (!r.tag) { if (n.nodeValue !== r.text) n.nodeValue = r.text; return; }
    if (n.getAttribute('src') !== r.attrs.src || r.attrs['data-efb-lan-tile'] !== 'bridged')
      n.removeAttribute('data-efb-lan-tile-display');
    for (const a of Array.from(n.attributes)) if (!(a.name in r.attrs) && a.name !== 'data-incomplete' && a.name !== 'data-efb-lan-tile-display') n.removeAttribute(a.name);
    for (const [k, v] of Object.entries(r.attrs)) {
      if (/^on/i.test(k) || /^(srcdoc|autofocus)$/i.test(k)) continue;
      const value = /^(src|href|xlink:href)$/i.test(k) ? safeUrl(v) : v;
      if (n.getAttribute(k) !== value) {
        if(k==='xlink:href' && r.ns==='http://www.w3.org/2000/svg')n.setAttributeNS('http://www.w3.org/1999/xlink',k,value);
        else n.setAttribute(k, value);
      }
    }
    if (r.tag === 'iframe') { n.setAttribute('sandbox','allow-scripts allow-same-origin allow-forms'); if (r.frameUnavailable) n.title = '此嵌入页面需要单独适配，请使用模拟器内 EFB'; }
    if ('value' in r) syncValue(n, r, epoch);
    if (r.canvas) draw(n, r.canvas);
  }
  async function draw(n, data) {
    const revision = (n.__revision || 0) + 1; n.__revision = revision;
    const loaded = new Map();
    for (const cmd of data.commands) if (cmd[0] === 'drawImage' && cmd[1]?.image) {
      const url = safeUrl(cmd[1].image); if (!url) continue;
      if (!images.has(url)) images.set(url, new Promise(resolve => { const img = new Image(); img.onload = () => resolve(img); img.onerror = () => resolve(null); img.src = url; }));
      loaded.set(url, await images.get(url));
    }
    if (n.__revision !== revision) return;
    n.width = data.width; n.height = data.height; const ctx = n.getContext('2d');
    n.toggleAttribute('data-incomplete', data.unsupported); n.title = data.unsupported ? '此图形含暂未支持的绘图操作，请以模拟器内显示为准' : '';
    const allowed = new Set(['save','restore','beginPath','closePath','moveTo','lineTo','bezierCurveTo','quadraticCurveTo','arc','arcTo','ellipse','rect','fill','stroke','clip','fillRect','strokeRect','clearRect','fillText','strokeText','translate','rotate','scale','transform','setTransform','resetTransform','setLineDash','drawImage']);
    for (const cmd of data.commands) { try { if (cmd[0] === 'set' && typeof ctx[cmd[1]] !== 'function' && cmd[1] !== '__proto__') ctx[cmd[1]] = cmd[2]; else if (allowed.has(cmd[0])) { const a = cmd.slice(1); if (cmd[0] === 'drawImage') { a[0] = loaded.get(a[0].image); if (!a[0]) continue; } ctx[cmd[0]](...a); } } catch (_) {} }
  }
  function apply(m) {
    if (m.type === 'frame') { if (epoch !== m.epoch) { maps?.reset();cancelGestures();nodes.clear(); doc.body.replaceChildren(); } epoch = m.epoch; sequence = 0; records.clear(); }
    else if (m.epoch !== epoch || m.seq !== sequence + 1) { send({type:'resync'}); return; }
    sequence = m.seq; rootId=m.root; width = m.width; height = m.height;
    contentRect = m.contentRect || null;
    if(m.documentStyle){
      const next=m.documentStyle;
      if(!nativeDocumentStyle||next.className!==nativeDocumentStyle.className){
        for(const name of (nativeDocumentStyle?.className||'').split(/\s+/).filter(Boolean))doc.documentElement.classList.remove(name);
        for(const name of (next.className||'').split(/\s+/).filter(Boolean))doc.documentElement.classList.add(name);
      }
      if(!nativeDocumentStyle||next.style!==nativeDocumentStyle.style)doc.documentElement.setAttribute('style',next.style||'');
      if(next.fontSize&&doc.documentElement.style.fontSize!==next.fontSize)doc.documentElement.style.fontSize=next.fontSize;
      nativeDocumentStyle=next;
    }
    if (m.css !== undefined && css.textContent!==m.css) css.textContent = m.css;
    if (m.stylesheets) {
      for (const [url, link] of stylesheetNodes) if (!m.stylesheets.includes(url)) { link.remove(); stylesheetNodes.delete(url); }
      for (const url of m.stylesheets) if (safeUrl(url) && !stylesheetNodes.has(url)) {
        const link = doc.createElement('link'); link.rel = 'stylesheet'; link.href = safeUrl(url); link.onload = fit; doc.head.insertBefore(link, css); stylesheetNodes.set(url, link);
      }
    }
    for (const r of m.nodes) records.set(r.id, r);
    for (const id of m.removed || []) records.delete(id);
    const refresh=[...gestures.receive(m),...(pinch?.receive(m)||[])];
    if(panPreview && (!records.has(panPreview.target.__efbId) || !records.has(panPreview.pane.__efbId) ||
        m.viewAcks?.some(a=>a.id===panPreview.target.__efbId && a.token===panPreview.token))){
      refresh.push({n:panPreview.target,deep:true});dropPan();
    }
    for (const id of m.removed || []) { const n=nodes.get(id);if(!n||held(n))continue;n.remove();nodes.delete(id); }
    if(refresh.length){
      const updated=new Map(m.nodes.map(r=>[r.id,r]));
      for(const item of refresh)for(const r of viewRecords(item.n,item.deep))updated.set(r.id,r);
      render(Array.from(updated.values()));
    }else render(m.nodes);
    // This selector is visible only in native Navigraph mode. Keep the marker on
    // the LAN document root so it is never sent back to the simulator's DOM.
    doc.documentElement.classList.toggle('efb-lan-navi-mode', !!doc.getElementById('efb_dashboard_map_leaflet_source')?.classList.contains('visible'));
    maps?.receive(m);
    currentAircraft=typeof m.aircraft === 'string'&&m.aircraft&&m.aircraft!=='—'?m.aircraft:'';
    if(currentAircraft)lastAircraft=currentAircraft;
    state('Connected · ' + side.value + ' · lEFB', true); fit();
  }
  function render(updated) {
    for (const r of updated) if(!nodes.has(r.id)||!held(nodes.get(r.id)))update(r);
    // Reconcile in place: unchanged native inputs and GSX/BATC frames retain their state.
    for (const r of records.values()) if (r.children) {
      const n = nodes.get(r.id);if(!n||held(n))continue;let at = n.firstChild;
      for (const id of r.children) { const child = nodes.get(id); if (!child) continue; if (at !== child) n.insertBefore(child, at); at = child.nextSibling; }
      while (at) { const next = at.nextSibling; if (!maps?.owned(at)) at.remove(); at = next; }
    }
    const root = nodes.get(rootId); if (root && doc.body !== root) doc.body.replaceWith(root);
    for (const [id, n] of nodes) if (!records.has(id)&&!held(n)) { n.remove(); nodes.delete(id); }
    for (const r of updated) if(r.scroll&&nodes.has(r.id)&&!held(nodes.get(r.id)))gestures.applyScroll(nodes.get(r.id),r.scroll);
    if(gestures.afterPatch()||pinch?.afterPatch())render(Array.from(records.values()));
  }
  function action(n, event, extra) { if (!online || !serverTime || !n?.__efbId) return; send(Object.assign({type:'action',epoch,id:n.__efbId,event,createdAt:Math.round(serverTime + performance.now() - localTime)}, extra)); }
  for (const name of ['input','change']) doc.addEventListener(name, e => { inputGuard.set(e.target, Date.now()); action(e.target, name, {value:e.target.value,checked:e.target.checked}); }, true);
  for (const name of ['keydown','keyup']) doc.addEventListener(name, e => { if (e.key === 'Enter') e.preventDefault(); action(e.target, name, {key:e.key,code:e.code,keyCode:e.keyCode}); }, true);
  let controlTouch = null, lastControlTouch = null;
  function iniHeaderButton(target) {
    if(!target?.closest?.('.ini-efb .menu-bar'))return null;
    const button=target.closest('button');
    if(button)return button.matches('.btn--back,.btn--hamburger')?button:null;
    return target.matches('.menu-item')?target.querySelector(':scope > button.btn--back,:scope > button.btn--hamburger'):null;
  }
  function touchControl(target) {
    if (!target?.closest || maps?.owned(target) || target.closest('input,select,textarea,[contenteditable]')) return null;
    const iniButton=iniHeaderButton(target) || target.closest('.ini-efb button,.ini-efb .charts-chart-viewer__controls .control-button');
    if(iniButton)return iniButton;
    if(target.closest('.leaflet-container'))return null;
    return target.closest('.custom-select .option') || target.closest('button,.custom-select,#statusbar_home');
  }
  function disabledControl(n) { return !n || n.matches(':disabled') || !!n.closest('[aria-disabled="true"],.custom-select.disabled,.custom-select-disabled'); }
  function compatibilityMouse(e) {
    if (!lastControlTouch || Date.now() > lastControlTouch.until) return false;
    if(lastControlTouch.ini && e.sourceCapabilities?.firesTouchEvents!==false && (e.sourceCapabilities?.firesTouchEvents || e.detail!==0 || e.type!=='click'))
      return Math.hypot(e.clientX-lastControlTouch.x,e.clientY-lastControlTouch.y)*scale<25;
    if(e.detail===0)return false;
    if (e.sourceCapabilities?.firesTouchEvents === false || e.pointerType === 'mouse') return false;
    return Math.hypot(e.clientX-lastControlTouch.x,e.clientY-lastControlTouch.y)*scale < 25;
  }
  // Wait for release before sending a single bounded tap. Do not prevent touchstart:
  // users must still be able to scroll a long options list or the ground-ops page.
  doc.addEventListener('touchstart', e => {
    if (e.touches.length !== 1) { if (controlTouch) controlTouch.cancelled = true; return; }
    const target = touchControl(e.target);
    if (!target?.__efbId || disabledControl(target)) return;
    const t=e.touches[0];
    controlTouch={target,id:t.identifier,x:t.clientX,y:t.clientY,started:Date.now(),cancelled:false};
  },{capture:true,passive:true});
  doc.addEventListener('touchmove', e => {
    if (!controlTouch) return;
    const t=Array.from(e.touches).find(t=>t.identifier===controlTouch.id);
    if (!t || e.touches.length!==1 || Math.hypot(t.clientX-controlTouch.x,t.clientY-controlTouch.y)*scale>10) controlTouch.cancelled=true;
  },{capture:true,passive:true});
  for (const name of ['touchend','touchcancel']) doc.addEventListener(name,e=>{
    const g=controlTouch; if (!g) return;
    const t=Array.from(e.changedTouches).find(t=>t.identifier===g.id); if (!t) return;
    controlTouch=null;
    lastControlTouch={x:t.clientX,y:t.clientY,ini:!!g.target.closest('.ini-efb'),until:Date.now()+800};
    if (e.cancelable) e.preventDefault();
    if (name==='touchcancel' || g.cancelled || e.touches.length || Date.now()-g.started>650 ||
        Math.hypot(t.clientX-g.x,t.clientY-g.y)*scale>10 || disabledControl(g.target)) return;
    const hit=doc.elementFromPoint(t.clientX,t.clientY);
    // The status/menu bar can be re-rendered between touchstart and release.
    // Match the same logical header button in the current DOM after a patch.
    const header=iniHeaderButton(hit);
    const logical=g.target.matches('.btn--back')?'btn--back':g.target.matches('.btn--hamburger')?'btn--hamburger':null;
    const target=header && logical && header.classList.contains(logical)?header:g.target;
    if (!target.isConnected || disabledControl(target) || !hit || (!target.contains(hit) && target!==header)) return;
    action(target,'tap',{x:t.clientX,y:t.clientY});
  },{capture:true,passive:false});
  doc.addEventListener('scroll',e=>{if(controlTouch && e.target.contains?.(controlTouch.target))controlTouch.cancelled=true;},true);
  window.addEventListener('blur',()=>{controlTouch=null;});
  let mouseDragTarget = null;
  for (const name of ['mousedown','mouseup','click']) doc.addEventListener(name, e => {
    if(maps?.owned(e.target))return;
    if (compatibilityMouse(e)) { e.preventDefault(); return; }
    if (Date.now() < suppressMapMouseUntil && e.target.closest?.('.leaflet-container')) { e.preventDefault(); return; }
    if (name === 'click' && e.target.closest('a')) e.preventDefault();
    if (name === 'mousedown') mouseDragTarget = e.target.closest?.('.leaflet-container');
    // The final mousemove can fall inside the throttle window. Deliver its end
    // position before mouseup so native dragging never stops short of the finger.
    if (name === 'mouseup' && mouseDragTarget) { action(mouseDragTarget,'mousemove',{x:e.clientX,y:e.clientY,buttons:1}); mouseDragTarget = null; }
    action(e.target, name, {x:e.clientX,y:e.clientY,buttons:e.buttons});
  }, true);
  let lastMove = 0; doc.addEventListener('mousemove', e => { if (e.buttons && Date.now() - lastMove > 40) { lastMove = Date.now(); action(e.target,'mousemove',{x:e.clientX,y:e.clientY,buttons:e.buttons}); } }, true);
  // Leaflet in the simulator expects a continuous mouse drag. iPad only emits
  // compatibility mouse events for taps, so convert a single-finger map gesture.
  const iniChart='.ini-efb .charts-chart-viewer__image';
  let mapTouch = null, suppressMapMouseUntil = 0, panPreview=null, panSerial=0;
  const panSession=Math.random().toString(36).slice(2);
  function dropPan(){
    const g=panPreview;if(!g)return false;
    panPreview=null;clearTimeout(g.deadline);cancelAnimationFrame(g.raf);
    if(mapTouch===g)mapTouch=null;
    g.pane.style.translate=g.original;
    g.target.style.removeProperty('--lefb-pan');
    return true;
  }
  function restorePan(){
    const n=panPreview?.target;
    if(dropPan())render(viewRecords(n,true));
  }
  function paintPan(g){
    g.raf=0;if(g!==panPreview)return;
    const delta=(g.baseX+g.x-g.startX)+'px '+(g.baseY+g.y-g.startY)+'px';
    // Independent translation preserves Leaflet's native transform, chart zoom and rotation.
    g.pane.style.translate=delta;
    if(!g.chart && g.target.hasAttribute('data-lefb-aerial-image'))g.target.style.setProperty('--lefb-pan',delta);
  }
  function finishMapTouch(cancelled) {
    if (!mapTouch) return;
    const g = mapTouch; mapTouch = null; suppressMapMouseUntil = Date.now()+800;
    const wait=g===panPreview && g.moved && !cancelled;
    if(wait){
      cancelAnimationFrame(g.raf);paintPan(g);
      g.token=panSession+'-'+(++panSerial);
      g.deadline=setTimeout(()=>{if(panPreview===g)restorePan();},1500);
    }
    action(g.target,'mousemove',{x:g.x,y:g.y,buttons:1});
    action(g.target,'mouseup',{x:g.x,y:g.y,buttons:0,token:wait?g.token:undefined});
    if(!wait && panPreview===g)restorePan();
    if (!cancelled && !g.moved) action(g.target,'click',{x:g.x,y:g.y,buttons:0});
  }
  doc.addEventListener('touchstart', e => {
    if (e.touches.length !== 1) { finishMapTouch(true); return; }
    const chart=e.target.closest?.(iniChart)?.querySelector('.pan-container');
    const map = chart || e.target.closest?.('.leaflet-container');
    if (!map) return;
    if(pinch?.deferred(map)){e.preventDefault();return;}
    if (e.target.closest('.leaflet-control,button,a,input,select,textarea')) { suppressMapMouseUntil = 0; return; }
    e.preventDefault(); const t = e.touches[0];
    const pane=chart || (map.closest('.ini-efb .tab-enroute') && map.querySelector('.leaflet-map-pane'));
    if(panPreview && (panPreview.target!==map || panPreview.pane!==pane))restorePan();
    mapTouch = {target:map,id:t.identifier,x:t.clientX,y:t.clientY,startX:t.clientX,startY:t.clientY,moved:false,last:0};
    if(pane){
      const prev=panPreview;
      if(prev){clearTimeout(prev.deadline);cancelAnimationFrame(prev.raf);}
      panPreview=Object.assign(mapTouch,{pane,chart:!!chart,original:prev?.original??pane.style.translate,
        baseX:prev?prev.baseX+prev.x-prev.startX:0,baseY:prev?prev.baseY+prev.y-prev.startY:0});
    }
    suppressMapMouseUntil = Date.now()+800;
    action(map,'mousedown',{x:t.clientX,y:t.clientY,buttons:1});
  },{capture:true,passive:false});
  doc.addEventListener('touchmove', e => {
    if (!mapTouch) return; e.preventDefault();
    const t = Array.from(e.touches).find(t=>t.identifier===mapTouch.id); if (!t) { finishMapTouch(true); return; }
    const g = mapTouch; g.x = t.clientX; g.y = t.clientY;
    g.moved ||= Math.abs(g.x-g.startX)+Math.abs(g.y-g.startY)>5;
    if(g===panPreview && g.moved && !g.raf)g.raf=requestAnimationFrame(()=>paintPan(g));
    if (Date.now()-g.last>=40) { g.last=Date.now(); action(g.target,'mousemove',{x:g.x,y:g.y,buttons:1}); }
  },{capture:true,passive:false});
  for (const name of ['touchend','touchcancel']) doc.addEventListener(name,e=>{
    if (!mapTouch) return; e.preventDefault();
    const t = Array.from(e.changedTouches).find(t=>t.identifier===mapTouch.id);
    if (t) { mapTouch.x=t.clientX; mapTouch.y=t.clientY; finishMapTouch(name==='touchcancel'); }
  },{capture:true,passive:false});
  window.addEventListener('blur',()=>{finishMapTouch(true);restorePan();});
  function connect() {
    quick?.disconnected();
    cancelGestures();finishMapTouch(true); controlTouch=null;
    clearTimeout(retry); if (socket) { socket.onclose = null; socket.close(); }
    state('Connecting to lEFB…', false);
    const s = new WebSocket((location.protocol === 'https:' ? 'wss://' : 'ws://') + location.host + '/ws/client?side=' + side.value); socket = s;
    timeout = setTimeout(() => s.close(), 8000);
    s.onopen = () => { clearTimeout(timeout); lastReceive = Date.now(); serverTime = 0; maps?.socketOpened(); };
    s.onmessage = e => { if (socket !== s) return; lastReceive = Date.now(); const m = JSON.parse(e.data);
      if(m.type==='apps')quick?.receiveApps(m);
      else if (m.type === 'ping') { serverTime = m.now; localTime = performance.now(); send({type:'pong'}); } else if (m.type === 'host') state(m.online ? 'Synchronizing EFB…' : 'Waiting for MSFS to load an aircraft and open the EFB…', false); else if (m.type === 'frame' || m.type === 'patch') apply(m); };
    s.onclose = () => { if (socket !== s) return; clearTimeout(timeout); state('Disconnected. Reconnecting…', false); retry = setTimeout(connect, 3000); };
  }
  setInterval(() => { if (socket?.readyState === 1 && Date.now() - lastReceive > 35000) { state('Connection timed out. Retrying…',false); socket.close(); } }, 1000);
  // A new browser session always opens the captain's tablet, regardless of old preferences.
  side.value = 'CA';
  side.onclick = () => {
    side.value = side.value === 'CA' ? 'FO' : 'CA';
    side.setAttribute('aria-checked',String(side.value === 'FO'));
    maps?.reset();cancelGestures();epoch = null; sequence = 0; nodes.clear(); records.clear(); doc.body.replaceChildren(); connect();
  };
  function resync() {
    if(cancelGestures())render(Array.from(records.values()));
    if(socket?.readyState===WebSocket.OPEN)send({type:'resync',retryResources:true});
    else connect();
  }
  const openSettings=document.getElementById('drawer-open');
  const hostInput=document.getElementById('lan-host'), portInput=document.getElementById('lan-port');
  hostInput.value=location.hostname;
  portInput.value=location.port || (location.protocol==='https:'?'443':'80');
  const reduced=()=>matchMedia('(prefers-reduced-motion: reduce)').matches;
  let drawerTimer,closingDrawer=false;
  // Session only: a new client document starts with the two launchers hidden.
  let modelPress=null;
  function cancelModelPress(){
    if(modelPress)clearTimeout(modelPress.timer);
    modelPress=null;
  }
  window.addEventListener('lefb-test-mode',()=>maps?.enableTestMode());
  aircraft.addEventListener('contextmenu',e=>e.preventDefault());
  aircraft.addEventListener('pointerdown',e=>{
    if(!e.isPrimary||e.button!==0||closingDrawer)return;
    cancelModelPress();aircraft.setPointerCapture(e.pointerId);
    modelPress={x:e.clientX,y:e.clientY,id:e.pointerId,timer:setTimeout(()=>{
      maps?.enableTestMode();hideDrawer();
    },5000)};
  });
  aircraft.addEventListener('pointermove',e=>{
    if(modelPress?.id===e.pointerId&&Math.hypot(e.clientX-modelPress.x,e.clientY-modelPress.y)>12)cancelModelPress();
  });
  aircraft.addEventListener('pointerup',e=>{if(modelPress?.id===e.pointerId)hideDrawer();});
  for(const type of ['pointercancel','lostpointercapture'])aircraft.addEventListener(type,cancelModelPress);
  window.addEventListener('blur',cancelModelPress);
  document.addEventListener('visibilitychange',cancelModelPress);
  openSettings.onclick=()=>{
    if(controls.open)return;
    document.documentElement.classList.add('drawer-active');
    controls.showModal();controls.getBoundingClientRect();controls.classList.add('shown');
    drawerTimer=setTimeout(()=>controls.classList.add('settled'),reduced()?0:255);
  };
  function hideDrawer(){
    cancelModelPress();
    if(!controls.open||closingDrawer)return;
    closingDrawer=true;clearTimeout(drawerTimer);
    controls.classList.remove('settled','shown');
    drawerTimer=setTimeout(()=>{
      controls.close();document.documentElement.classList.remove('drawer-active');closingDrawer=false;
    },reduced()?0:265);
  }
  controls.addEventListener('cancel',e=>{e.preventDefault();hideDrawer();});
  controls.addEventListener('click',e=>{
    if(e.target!==controls)return;
    const b=controls.getBoundingClientRect();
    if(e.clientX<b.left || e.clientX>=b.right || e.clientY<b.top || e.clientY>=b.bottom)hideDrawer();
  });
  reconnect.addEventListener('lefb-resync',resync);
  hostInput.oninput=()=>hostInput.setCustomValidity('');
  document.getElementById('connection-form').onsubmit=e=>{
    e.preventDefault();
    const raw=hostInput.value.trim();
    let target;
    try {
      let name=raw;
      if(raw!==location.hostname && raw.toLowerCase()!=='localhost'){
        if(raw.includes(':')){
          const ip=raw.replace(/^\[([\da-f:.]+)\]$/i,'$1');
          if(!/^[\da-f:.]+$/i.test(ip))throw Error();
          name='['+ip+']';
        } else {
          const octets=raw.split('.');
          if(octets.length!==4 || octets.some(n=>!/^\d{1,3}$/.test(n)||Number(n)>255))throw Error();
          name=octets.map(Number).join('.');
        }
      }
      target=new URL(location.protocol+'//'+name+':'+portInput.value+'/');
    } catch (_) {
      hostInput.setCustomValidity('Enter a valid host IP address.');
      hostInput.reportValidity();return;
    }
    if(target.origin!==location.origin){location.assign(target.href);return;}
    hideDrawer();resync();
  };

  connect();
}());
