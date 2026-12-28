namespace SdsStudio.Server;

/// <summary>
/// The phone/tablet page served at "/": one HTML document with inline CSS and JavaScript — no
/// frameworks, no CDN, no external requests — so it works on an isolated network (a Pi in the
/// field). It asks for the access token once (or takes it from ?token= and then removes it from the
/// address bar), loads /api/scanners, then follows the /ws feed and reconnects on its own.
/// Every scanner-supplied string is inserted with textContent, never as HTML.
/// </summary>
public static class WebRemotePage
{
    public const string Html = """
<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1, viewport-fit=cover">
<meta name="color-scheme" content="dark">
<meta name="theme-color" content="#0b0f14">
<title>SDS Studio Station</title>
<style>
  :root {
    --bg:#0b0f14; --card:#121922; --card2:#18212c; --line:#223040; --txt:#e8edf2; --dim:#8a9aab;
    --amber:#ffb020; --amber-dim:#5a4210; --green:#3ddc84; --red:#ff5a5f; --blue:#6cb6ff;
    --mono: ui-monospace, "SF Mono", "Cascadia Mono", "Roboto Mono", Menlo, Consolas, monospace;
  }
  * { box-sizing:border-box; -webkit-tap-highlight-color:transparent; }
  html, body { margin:0; background:var(--bg); color:var(--txt); }
  body { font: 15px/1.35 -apple-system, "Segoe UI", Roboto, "Helvetica Neue", Arial, sans-serif;
         padding: max(12px, env(safe-area-inset-top)) 12px max(24px, env(safe-area-inset-bottom)); max-width: 720px; margin: 0 auto; }
  header { display:flex; align-items:center; justify-content:space-between; gap:8px; margin: 2px 2px 12px; }
  .brand { font-weight:700; letter-spacing:.2px; font-size:16px; }
  .brand small { color:var(--dim); font-weight:500; margin-left:6px; }
  .pill { display:inline-flex; align-items:center; gap:6px; padding:4px 10px; border-radius:999px; background:var(--card); border:1px solid var(--line); font-size:12px; color:var(--dim); white-space:nowrap; }
  .pill i { width:8px; height:8px; border-radius:50%; background:var(--red); display:inline-block; }
  .pill.live i { background:var(--green); }
  .pill.wait i { background:var(--amber); }

  .card { background:var(--card); border:1px solid var(--line); border-radius:16px; padding:14px; margin-bottom:12px; position:relative; overflow:hidden; }
  .card::before { content:""; position:absolute; left:0; top:0; bottom:0; width:4px; background:transparent; transition:background .15s; }
  .card.rx::before { background:var(--amber); box-shadow:0 0 14px var(--amber); }
  .card.down { opacity:.72; }
  .top { display:flex; justify-content:space-between; align-items:center; gap:8px; }
  .name { font-weight:650; font-size:15px; overflow:hidden; text-overflow:ellipsis; white-space:nowrap; }
  .rxbadge { font: 700 12px var(--mono); padding:3px 8px; border-radius:6px; background:var(--card2); color:var(--dim); border:1px solid var(--line); }
  .card.rx .rxbadge { background:var(--amber); color:#1a1200; border-color:var(--amber); animation:pulse 1s ease-in-out infinite; }
  @keyframes pulse { 50% { opacity:.65; } }
  .mode { color:var(--dim); font-size:12px; margin-top:2px; min-height:16px; }
  .channel { font-size: clamp(22px, 6.4vw, 30px); font-weight:700; margin:8px 0 2px; line-height:1.15; word-break:break-word; }
  .card.rx .channel { color:var(--amber); }
  .path { color:var(--txt); opacity:.85; font-size:14px; min-height:19px; word-break:break-word; }
  .meta { display:flex; flex-wrap:wrap; align-items:center; gap:6px 12px; margin-top:10px; font-size:13px; color:var(--dim); }
  .freq { font: 600 16px var(--mono); color:var(--txt); }
  .tag { padding:2px 7px; border-radius:6px; background:var(--card2); border:1px solid var(--line); font-size:12px; }
  .bars { display:inline-flex; align-items:flex-end; gap:2px; height:16px; margin-left:auto; }
  .bars b { width:5px; background:var(--line); border-radius:1px; }
  .bars b:nth-child(1){height:25%} .bars b:nth-child(2){height:50%} .bars b:nth-child(3){height:75%} .bars b:nth-child(4){height:100%}
  .bars b.on { background:var(--green); }

  .seg { display:grid; grid-template-columns:repeat(3,1fr); margin-top:12px; background:var(--card2); border:1px solid var(--line); border-radius:10px; padding:3px; gap:3px; }
  .seg button { background:transparent; border:0; color:var(--dim); padding:7px 4px; border-radius:7px; font-size:13px; font-weight:600; }
  .seg button.sel { background:var(--line); color:var(--txt); }
  .controls { display:grid; grid-template-columns:repeat(4,1fr); gap:8px; margin-top:8px; }
  .controls button { min-height:56px; border-radius:12px; border:1px solid var(--line); background:var(--card2); color:var(--txt); font-size:15px; font-weight:700; touch-action:manipulation; }
  .controls button:active { transform:scale(.97); background:var(--line); }
  .controls button.on { background:var(--amber); color:#1a1200; border-color:var(--amber); }
  .controls button:disabled { opacity:.4; }
  .listen { width:100%; min-height:48px; margin-top:8px; border-radius:12px; border:1px solid var(--line); background:var(--card2); color:var(--txt); font-size:15px; font-weight:700; touch-action:manipulation; }
  .listen[hidden] { display:none; }
  .listen.on { background:var(--green); color:#04210f; border-color:var(--green); }
  .listennote { margin-top:6px; font-size:12px; color:var(--dim); }
  .listennote.bad { color:var(--amber); }
  .foot { margin-top:10px; font-size:12px; color:var(--dim); display:flex; flex-wrap:wrap; gap:4px 10px; }
  .foot .err { color:var(--red); flex-basis:100%; }

  h2 { font-size:13px; text-transform:uppercase; letter-spacing:.08em; color:var(--dim); margin:20px 4px 8px; font-weight:650; }
  #hits { list-style:none; margin:0; padding:0; background:var(--card); border:1px solid var(--line); border-radius:16px; overflow:hidden; }
  #hits li { display:grid; grid-template-columns: 64px 1fr auto; gap:2px 10px; padding:10px 12px; border-top:1px solid var(--line); }
  #hits li:first-child { border-top:0; }
  #hits .t { font: 13px var(--mono); color:var(--dim); grid-row: span 2; padding-top:1px; }
  #hits .c { font-weight:650; overflow:hidden; text-overflow:ellipsis; white-space:nowrap; }
  #hits .d { font: 13px var(--mono); color:var(--dim); text-align:right; }
  #hits .s { grid-column: 2 / span 2; font-size:12px; color:var(--dim); overflow:hidden; text-overflow:ellipsis; white-space:nowrap; }
  #hits .empty { display:block; color:var(--dim); text-align:center; padding:18px; }

  #auth { position:fixed; inset:0; background:rgba(5,8,12,.94); display:flex; align-items:center; justify-content:center; padding:20px; z-index:10; }
  #auth[hidden] { display:none; }
  .authbox { width:100%; max-width:380px; background:var(--card); border:1px solid var(--line); border-radius:18px; padding:22px; }
  .authbox h1 { font-size:19px; margin:0 0 8px; }
  .authbox p { color:var(--dim); margin:0 0 14px; font-size:14px; }
  .authbox input { width:100%; font: 16px var(--mono); padding:13px; border-radius:10px; border:1px solid var(--line); background:var(--bg); color:var(--txt); }
  .authbox button { width:100%; margin-top:10px; min-height:50px; border-radius:12px; border:0; background:var(--amber); color:#1a1200; font-size:16px; font-weight:700; }
  .authbox .bad { color:var(--red); font-weight:600; margin:0 0 12px; }
  #toast { position:fixed; left:50%; bottom:max(18px, env(safe-area-inset-bottom)); transform:translateX(-50%) translateY(calc(100% + 40px)); visibility:hidden; background:var(--card2); border:1px solid var(--line); color:var(--txt); padding:11px 16px; border-radius:12px; font-size:14px; max-width:92vw; transition:transform .2s, visibility .2s; z-index:20; }
  #toast.show { transform:translateX(-50%) translateY(0); visibility:visible; }
  #toast.bad { border-color:var(--red); color:#ffd3d4; }
  .notice { color:var(--dim); text-align:center; padding:28px 10px; }
</style>
</head>
<body>
<header>
  <div class="brand">SDS Studio<small>Station</small></div>
  <span id="conn" class="pill"><i></i><span>Connecting&hellip;</span></span>
</header>

<main>
  <section id="scanners"><div class="notice">Loading scanners&hellip;</div></section>
  <h2>Recent hits</h2>
  <ol id="hits"><li class="empty">Nothing heard yet.</li></ol>
</main>

<div id="auth" hidden>
  <form class="authbox" id="authform" autocomplete="off">
    <h1>Access token needed</h1>
    <p class="bad" id="authbad" hidden>That token wasn't accepted. Check it and try again.</p>
    <p>This station only answers people who know its access token. Type the token that was set up on the station computer. If the station was set up with the one-command setup, the setup made the token (or used the one typed in) and printed it at the end. To see it again, type <b>sudo cat /etc/sdsstudio/server.json</b> on the station computer and copy the text after <b>"token":</b> (without the quotes).</p>
    <input id="tokenin" type="password" placeholder="Access token" autocapitalize="off" autocorrect="off" spellcheck="false" aria-label="Access token">
    <button type="submit">Connect</button>
  </form>
</div>
<div id="toast" role="status" aria-live="polite"></div>

<script>
(function () {
  "use strict";
  var $ = function (id) { return document.getElementById(id); };
  var KEY = "sdsstudio.station.token";
  var token = "", ws = null, retry = 0, retryTimer = null;
  var scanners = {}, order = [], cards = {}, levels = {}, hits = [];
  var MAX_HITS = 50;

  function store(k, v) { try { if (v === null) localStorage.removeItem(k); else localStorage.setItem(k, v); } catch (e) {} }
  function load(k) { try { return localStorage.getItem(k) || ""; } catch (e) { return ""; } }

  // Token: from ?token= (then removed from the address bar), else remembered from last time.
  (function () {
    var q = new URLSearchParams(location.search);
    if (q.get("token")) {
      token = q.get("token");
      store(KEY, token);
      q.delete("token");
      var rest = q.toString();
      history.replaceState(null, "", location.pathname + (rest ? "?" + rest : "") + location.hash);
    } else token = load(KEY);
  })();

  function setConn(kind, text) {
    var p = $("conn");
    p.className = "pill" + (kind ? " " + kind : "");
    p.lastChild.textContent = text;
  }

  var toastTimer = null;
  function toast(msg, bad) {
    var t = $("toast");
    t.textContent = msg;
    t.className = "show" + (bad ? " bad" : "");
    clearTimeout(toastTimer);
    toastTimer = setTimeout(function () { t.className = bad ? "bad" : ""; }, bad ? 4000 : 1800);
  }

  function showAuth(rejected) {
    stopListening();
    $("authbad").hidden = !rejected;
    $("auth").hidden = false;
    setConn("", rejected ? "Token rejected" : "Token needed");
    setTimeout(function () { $("tokenin").focus(); }, 50);
  }
  $("authform").addEventListener("submit", function (e) {
    e.preventDefault();
    var v = $("tokenin").value.trim();
    if (!v) return;
    token = v; store(KEY, v); $("tokenin").value = "";
    $("auth").hidden = true;
    connect();
  });

  function el(tag, cls, text) {
    var e = document.createElement(tag);
    if (cls) e.className = cls;
    if (text !== undefined && text !== null) e.textContent = text;
    return e;
  }

  // ---- scanner cards ------------------------------------------------------------------------
  function buildCard(id) {
    var c = { root: el("article", "card") };
    var top = el("div", "top");
    c.name = el("div", "name"); c.rx = el("span", "rxbadge", "RX");
    top.appendChild(c.name); top.appendChild(c.rx);
    c.mode = el("div", "mode");
    c.channel = el("div", "channel");
    c.path = el("div", "path");
    var meta = el("div", "meta");
    c.freq = el("span", "freq"); c.tgid = el("span", "tag"); c.svc = el("span", "tag");
    c.bars = el("span", "bars");
    for (var i = 0; i < 4; i++) c.bars.appendChild(el("b"));
    meta.appendChild(c.freq); meta.appendChild(c.tgid); meta.appendChild(c.svc); meta.appendChild(c.bars);

    var seg = el("div", "seg");
    c.segButtons = {};
    [["channel", "Channel"], ["department", "Dept"], ["system", "System"]].forEach(function (p) {
      var b = el("button", "", p[1]); b.type = "button";
      b.onclick = function () { levels[id] = p[0]; render(id); };
      c.segButtons[p[0]] = b; seg.appendChild(b);
    });

    var ctl = el("div", "controls");
    c.hold = el("button", "", "Hold"); c.avoid = el("button", "", "Avoid");
    c.scan = el("button", "", "Scan"); c.next = el("button", "", "Next");
    [c.hold, c.avoid, c.scan, c.next].forEach(function (b) { b.type = "button"; ctl.appendChild(b); });
    c.hold.onclick = function () {
      var s = scanners[id], lv = levels[id] || "channel";
      if (s && isHeld(s, lv)) command(id, { action: "release", level: lv }, "Release");
      else command(id, { action: "hold", level: lv }, "Hold");
    };
    c.avoid.onclick = function () {
      var lv = levels[id] || "channel";
      if (lv !== "channel" && !confirm("Avoid this whole " + lv + " until the scanner is turned off?")) return;
      command(id, { action: "avoid", level: lv }, "Avoid");
    };
    c.scan.onclick = function () { command(id, { action: "scan" }, "Scan"); };
    c.next.onclick = function () { command(id, { action: "next", level: levels[id] || "channel" }, "Next"); };

    c.listen = el("button", "listen", "Listen"); c.listen.type = "button";
    c.listen.onclick = function () { toggleListen(id); };
    c.listenNote = el("div", "listennote");

    c.foot = el("div", "foot");
    [top, c.mode, c.channel, c.path, meta, seg, ctl, c.listen, c.listenNote, c.foot].forEach(function (n) { c.root.appendChild(n); });
    return c;
  }

  function isHeld(s, lv) {
    return lv === "system" ? s.systemHold : lv === "department" ? s.departmentHold : s.channelHold;
  }

  function cleanFreq(f) {
    if (!f) return "";
    var m = /^\s*([\d.]+)\s*MHz\s*$/i.exec(f);
    return m ? m[1] + " MHz" : f.trim();
  }

  var STATUS_TEXT = { idle: "Starting", connecting: "Connecting", connected: "Connected", reconnecting: "Reconnecting", stopped: "Stopped" };

  function render(id) {
    var s = scanners[id], c = cards[id];
    if (!s || !c) return;
    var up = s.status === "connected";
    var lv = levels[id] || "channel";
    c.root.classList.toggle("rx", up && !!s.receiving);
    c.root.classList.toggle("down", !up);
    c.name.textContent = s.name;
    c.mode.textContent = up ? [s.mode, s.favoritesList].filter(Boolean).join(" · ") : (STATUS_TEXT[s.status] || s.status) + "…";
    c.channel.textContent = up ? (s.channel || "—") : "No connection";
    c.path.textContent = up ? [s.system, s.department].filter(Boolean).join(" › ") : (s.connection || "");
    c.freq.textContent = up ? cleanFreq(s.frequency) : "";
    c.tgid.textContent = s.tgid ? "TG " + s.tgid : ""; c.tgid.hidden = !(up && s.tgid);
    c.svc.textContent = s.serviceType || ""; c.svc.hidden = !(up && s.serviceType);
    var sig = up && typeof s.signal === "number" ? s.signal : 0;
    for (var i = 0; i < 4; i++) c.bars.children[i].className = i < sig ? "on" : "";
    c.bars.title = "Signal " + sig + " of 4";
    for (var k in c.segButtons) c.segButtons[k].className = k === lv ? "sel" : "";
    var held = up && isHeld(s, lv);
    c.hold.textContent = held ? "Release" : "Hold";
    c.hold.className = held ? "on" : "";
    [c.hold, c.avoid, c.scan, c.next].forEach(function (b) { b.disabled = !up; });

    var on = audio.id === id;
    c.listen.hidden = !s.audioAvailable && !on;
    c.listen.textContent = on ? "Stop listening" : "Listen";
    c.listen.className = "listen" + (on ? " on" : "");
    c.listen.setAttribute("aria-pressed", on ? "true" : "false");
    c.listenNote.hidden = !on;
    c.listenNote.textContent = on ? audio.note : "";
    c.listenNote.className = "listennote" + (on && audio.bad ? " bad" : "");

    c.foot.textContent = "";
    c.foot.appendChild(el("span", "", STATUS_TEXT[s.status] || s.status));
    c.foot.appendChild(el("span", "", s.connection));
    if (s.model) c.foot.appendChild(el("span", "", s.model + (s.firmware ? " " + s.firmware.replace(/^Version\s*/i, "v") : "")));
    if (up && typeof s.volume === "number") c.foot.appendChild(el("span", "", "Vol " + s.volume + " · Sql " + s.squelch));
    if (s.lastError && !up) c.foot.appendChild(el("span", "err", s.lastError));
  }

  function setScanners(list) {
    var host = $("scanners");
    var ids = list.map(function (s) { return s.id; });
    if (ids.join("\n") !== order.join("\n")) {
      host.textContent = ""; cards = {};
      ids.forEach(function (id) { cards[id] = buildCard(id); host.appendChild(cards[id].root); });
      order = ids;
      if (!ids.length) host.appendChild(el("div", "notice", "No scanners are configured on this station."));
    }
    list.forEach(function (s) { scanners[s.id] = s; render(s.id); });
  }

  // ---- listening ----------------------------------------------------------------------------
  // One scanner at a time. The station sends G.711 mu-law (8000 samples a second) over its own WebSocket;
  // each piece is decoded here and queued on the browser's audio clock. AudioWorklet is NOT used: browsers
  // only offer it on https pages, and the station is normally plain http on the home network.
  var AUDIO_LEAD = 0.25;      // seconds held back so Wi-Fi hiccups don't cause gaps
  var AUDIO_MAX_LAG = 1.5;    // further behind than this: skip ahead to stay live
  var audio = { id: null, ws: null, ctx: null, rate: 8000, next: 0, retry: 0, timer: null, note: "", bad: false };

  var MULAW = (function () {
    var t = new Float32Array(256);
    for (var i = 0; i < 256; i++) {
      var u = ~i & 0xff, v = (((u & 0x0f) << 3) + 0x84) << ((u & 0x70) >> 4);
      t[i] = ((u & 0x80) ? 0x84 - v : v - 0x84) / 32768;
    }
    return t;
  })();

  function audioNote(text, bad) {
    audio.note = text; audio.bad = !!bad;
    if (audio.id) render(audio.id);
  }

  function toggleListen(id) {
    var was = audio.id;
    stopListening();
    if (was === id) return;
    var Ctx = window.AudioContext || window.webkitAudioContext;
    if (!Ctx) { toast("This browser can't play live sound.", true); return; }
    // Created inside the tap: phones refuse to play sound that no tap asked for.
    // At the scanner's own rate, pieces join without clicks; a browser that refuses the rate gets its default.
    try { audio.ctx = new Ctx({ sampleRate: 8000 }); } catch (e) { audio.ctx = new Ctx(); }
    if (audio.ctx.resume) audio.ctx.resume();
    audio.id = id; audio.retry = 0;
    audioNote("Connecting to the scanner's sound…");
    openAudio();
  }

  function stopListening() {
    var was = audio.id;
    audio.id = null;
    clearTimeout(audio.timer); audio.timer = null;
    if (audio.ws) { audio.ws.onclose = null; audio.ws.onmessage = null; try { audio.ws.close(); } catch (e) {} audio.ws = null; }
    if (audio.ctx) { try { audio.ctx.close(); } catch (e) {} audio.ctx = null; }
    if (was) render(was);
  }

  function openAudio() {
    var url = (location.protocol === "https:" ? "wss://" : "ws://") + location.host +
      "/ws/audio?scanner=" + encodeURIComponent(audio.id) + "&token=" + encodeURIComponent(token);
    var sock = new WebSocket(url);
    sock.binaryType = "arraybuffer";
    audio.ws = sock; audio.next = 0;
    sock.onmessage = function (ev) {
      if (audio.ws !== sock) return;
      if (typeof ev.data !== "string") { playAudio(new Uint8Array(ev.data)); return; }
      var m; try { m = JSON.parse(ev.data); } catch (e) { return; }
      if (m.type === "audio") audio.rate = m.sampleRate || 8000;
      else if (m.type === "status") {
        audio.retry = 0;
        if (m.state === "playing") audioNote("Listening. It is quiet until the scanner hears something.");
        else if (m.error) audioNote("No sound from the scanner yet; trying again. Another program may be using its sound. (" + m.error + ")", true);
        else audioNote("Connecting to the scanner's sound…");
      }
    };
    sock.onclose = function () {
      if (audio.ws !== sock) return;
      audio.ws = null;
      audioNote("Lost the sound from the station; trying again…", true);
      audio.timer = setTimeout(function () { audio.timer = null; if (audio.id) openAudio(); }, Math.min(10000, 1000 * Math.pow(2, audio.retry++)));
    };
  }

  function playAudio(bytes) {
    var ctx = audio.ctx;
    if (!ctx || !bytes.length) return;
    // A phone call or the lock screen can suspend sound; ask for it back, and don't pile sound up meanwhile.
    if (ctx.state !== "running") { if (ctx.resume) ctx.resume(); return; }
    var now = ctx.currentTime;
    if (audio.next < now) audio.next = now + AUDIO_LEAD;
    else if (audio.next > now + AUDIO_MAX_LAG) return;
    var buf = ctx.createBuffer(1, bytes.length, audio.rate), ch = buf.getChannelData(0);
    for (var i = 0; i < bytes.length; i++) ch[i] = MULAW[bytes[i]];
    var src = ctx.createBufferSource();
    src.buffer = buf; src.connect(ctx.destination); src.start(audio.next);
    audio.next += buf.duration;
  }

  // ---- hits ---------------------------------------------------------------------------------
  function pad(n) { return (n < 10 ? "0" : "") + n; }
  function hitKey(h) { return h.scannerId + "|" + h.start + "|" + h.channel; }
  function addHits(list, atTop) {
    var seen = {};
    hits.forEach(function (h) { seen[hitKey(h)] = 1; });
    list.forEach(function (h) { if (!seen[hitKey(h)]) { seen[hitKey(h)] = 1; if (atTop) hits.unshift(h); else hits.push(h); } });
    hits.sort(function (a, b) { return a.start < b.start ? 1 : a.start > b.start ? -1 : 0; });
    hits = hits.slice(0, MAX_HITS);
    drawHits();
  }
  function drawHits() {
    var ol = $("hits");
    ol.textContent = "";
    if (!hits.length) { ol.appendChild(el("li", "empty", "Nothing heard yet.")); return; }
    var many = order.length > 1;
    hits.forEach(function (h) {
      var li = el("li"), d = new Date(h.start);
      li.appendChild(el("span", "t", isNaN(d) ? "" : pad(d.getHours()) + ":" + pad(d.getMinutes()) + ":" + pad(d.getSeconds())));
      li.appendChild(el("span", "c", h.channel || h.frequency || "?"));
      li.appendChild(el("span", "d", h.seconds + "s"));
      var sub = [];
      if (many) sub.push(h.scannerName);
      if (h.system) sub.push(h.system);
      if (h.department) sub.push(h.department);
      sub.push(h.tgid ? "TG " + h.tgid : cleanFreq(h.frequency));
      li.appendChild(el("span", "s", sub.filter(Boolean).join(" · ")));
      ol.appendChild(li);
    });
  }

  // ---- network ------------------------------------------------------------------------------
  function authHeaders(extra) {
    var h = { "Authorization": "Bearer " + token };
    for (var k in extra || {}) h[k] = extra[k];
    return h;
  }

  function command(id, body, label) {
    fetch("/api/scanners/" + encodeURIComponent(id) + "/command", {
      method: "POST", headers: authHeaders({ "Content-Type": "application/json" }), body: JSON.stringify(body)
    }).then(function (r) {
      if (r.status === 401) { showAuth(true); return null; }
      return r.json().then(function (j) { return { ok: r.ok && j.ok, msg: j.message || label }; });
    }).then(function (res) {
      if (res) toast(res.msg, !res.ok);
    }).catch(function () { toast("Couldn't reach the station.", true); });
  }

  function scheduleReconnect() {
    if (retryTimer) return;
    var wait = Math.min(10000, 1000 * Math.pow(2, retry++));
    setConn("wait", "Reconnecting…");
    retryTimer = setTimeout(function () { retryTimer = null; connect(); }, wait);
  }

  function connect() {
    if (ws) { try { ws.onclose = null; ws.close(); } catch (e) {} ws = null; }
    if (!token) { showAuth(false); return; }
    setConn("wait", "Connecting…");
    // Check the token over HTTP first: a browser can't see why a WebSocket was refused.
    fetch("/api/scanners", { headers: authHeaders(), cache: "no-store" }).then(function (r) {
      if (r.status === 401) { showAuth(true); return null; }
      if (!r.ok) throw new Error("HTTP " + r.status);
      return r.json();
    }).then(function (list) {
      if (!list) return;
      setScanners(list);
      openSocket();
    }).catch(function () { setConn("", "Station unreachable"); scheduleReconnect(); });
  }

  function openSocket() {
    var url = (location.protocol === "https:" ? "wss://" : "ws://") + location.host + "/ws?token=" + encodeURIComponent(token);
    var sock = new WebSocket(url);
    ws = sock;
    sock.onopen = function () { retry = 0; setConn("live", "Live"); };
    sock.onmessage = function (ev) {
      var m; try { m = JSON.parse(ev.data); } catch (e) { return; }
      if (m.type === "hello") { setScanners(m.scanners || []); hits = []; addHits(m.hits || [], false); }
      else if (m.type === "state" && m.scanner) {
        if (!cards[m.scanner.id]) setScanners(order.map(function (id) { return scanners[id]; }).concat([m.scanner]));
        else { scanners[m.scanner.id] = m.scanner; render(m.scanner.id); }
      }
      else if (m.type === "hit" && m.hit) addHits([m.hit], true);
    };
    sock.onclose = function () { if (ws === sock) { ws = null; scheduleReconnect(); } };
  }

  document.addEventListener("visibilitychange", function () {
    // Phones freeze background tabs; reconnect promptly when the page comes back.
    if (!document.hidden && !ws && !retryTimer && $("auth").hidden) { retry = 0; connect(); }
  });

  connect();
})();
</script>
</body>
</html>
""";
}
