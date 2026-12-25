// C# / WinForms / .NET 10 (net10.0-windows) — patched sektxnt music: WebView2 shell over vk.com/audio.
// Original behavior kept (blocked ad hosts, ad-hiding script); added per-row download buttons
// that resolve track URLs in page and save files to Downloads\VkMusicPortable_Downloads.
using System.Collections.Concurrent;
using System.Drawing;
using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace VkMusicPortable;

public sealed class MainForm : Form
{
    private readonly WebView2 _web = new() { Dock = DockStyle.Fill };
    private CoreWebView2Environment? _env;
    private readonly ConcurrentDictionary<string, byte> _active = new();
    private static readonly object LogSync = new();

    private static readonly string LogPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "VkMusicPortable",
        "sektxnt_music.log");

    private static readonly string DownloadDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        "Downloads",
        "VkMusicPortable_Downloads");

    private static readonly string[] BlockedHosts =
    [
        "ads.vk.com", "ad.vk.com", "ads.mail.ru", "ad.mail.ru", "top-fwz1.mail.ru",
        "doubleclick.net", "googlesyndication.com", "googleadservices.com",
        "adfox.yandex.ru", "an.yandex.ru", "yandexadexchange.net", "ads.adfox.ru", "mc.yandex.ru"
    ];

    private const string AdsScript =
        """
(() => {
  const css = document.createElement('style');
  css.textContent = "[class*='ads_'], [id*='ads_'], [class*='_ads'], .ads_box, .audio_ad, [class*='AudioAd'], [data-ad], iframe[src*='ads'], .vkuiBanner, [class*='banner_ads'], [class*='promo_banner'], .audio_page_player_wrap, .audio_page_player, .top_audio_player, [class*='AudioPlayer__'], [class*='audioPlayer__'] { display: none !important; visibility: hidden !important; }";
  const attach = () => (document.head || document.documentElement).appendChild(css);
  if (document.head) attach(); else document.addEventListener('DOMContentLoaded', attach);
  const clean = () => document.querySelectorAll("[class*='ads_'], .ads_box, .audio_ad, [data-ad]").forEach(el => el.remove());
  new MutationObserver(clean).observe(document.documentElement, {childList:true, subtree:true});
  document.addEventListener('DOMContentLoaded', clean);
})();
""";

    private const string DownloadScript =
        """
(() => {
  if (window.top !== window) return;
  if (window.__sektxntDl) return;
  window.__sektxntDl = true;

  var parseOrig = JSON.parse;
  var byId = {};
  var byKey = {};
  var rowsSeen = new WeakMap();
  var keySeq = 0;
  var diagSent = false;
  var lastUrl = '';
  var emptyLogged = false;
  var emptyScans = 0;
  log('dl script active');
  window.addEventListener('error', function (ev) { log('js error: ' + String(ev.message || (ev.error && ev.error.message) || 'unknown')); });

  var ICON_DOWNLOAD = '<svg viewBox="0 0 24 24" width="18" height="18" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4"/><polyline points="7 10 12 15 17 10"/><line x1="12" y1="15" x2="12" y2="3"/></svg>';
  var ICON_DONE = '<svg viewBox="0 0 24 24" width="18" height="18" fill="none" stroke="currentColor" stroke-width="2.5" stroke-linecap="round" stroke-linejoin="round"><polyline points="20 6 9 17 4 12"/></svg>';

  var CSS = ''
    + '.sektxnt-dl-btn{position:absolute;top:50%;right:88px;width:28px;height:28px;margin-top:-14px;display:flex;align-items:center;justify-content:center;border-radius:50%;color:#99a2ad;cursor:pointer;z-index:60;opacity:0;pointer-events:none;transition:opacity .15s;background:transparent;}'
    + '.sektxnt-dl-btn svg{pointer-events:none;display:block;}'
    + '.sektxnt-dl-btn:hover{background:rgba(0,0,0,.12);color:#fff;}'
    + '.sektxnt-dl-btn--inline{position:static;margin:0 4px;margin-top:0;top:auto;right:auto;align-self:center;flex:none;}'
    + '.sektxnt-dl-btn--busy{opacity:1;pointer-events:auto;color:#71aaeb;}'
    + '.sektxnt-dl-btn--done{opacity:1;pointer-events:auto;color:#4bb34b;}'
    + '.sektxnt-dl-btn--error{opacity:1;pointer-events:auto;color:#e64646;}'
    + '.sektxnt-dl-btn--busy svg{animation:sektxnt-pulse .8s ease-in-out infinite alternate;}'
    + '@keyframes sektxnt-pulse{from{opacity:.35}to{opacity:1}}'
    + '.sektxnt-dl-row:hover .sektxnt-dl-btn{opacity:1;pointer-events:auto;}'
    + '.audio_row.playing .sektxnt-dl-btn,.audio_row--playing .sektxnt-dl-btn,.audio_row.is_playing .sektxnt-dl-btn{opacity:1;pointer-events:auto;}';

  var cssEl = document.createElement('style');
  cssEl.textContent = CSS;
  var attachCss = function () { (document.head || document.documentElement).appendChild(cssEl); };
  if (document.head) attachCss(); else document.addEventListener('DOMContentLoaded', attachCss);

  function log(msg) {
    try { window.chrome.webview.postMessage({ type: 'sektxnt_log', msg: String(msg).slice(0, 3000) }); } catch (e) {}
  }
  function dump(name, html) {
    try { window.chrome.webview.postMessage({ type: 'sektxnt_dump', name: String(name).slice(0, 60), html: String(html) }); } catch (e) {}
  }

  function rememberUrl(url, key) {
    if (url && url.indexOf('http') === 0 && key) byId[key] = url;
  }

  function collect(v, depth) {
    if (v == null || depth > 8) return;
    if (typeof v !== 'object') return;
    var url = null, owner = null, aid = null;
    for (var k in v) {
      var val = v[k];
      if (typeof val === 'string') { if ((val.indexOf('.mp3') !== -1 || val.indexOf('.m3u8') !== -1) && val.indexOf('http') === 0) url = val; }
      else if (typeof val === 'number') { if (k === 'owner_id') owner = val; else if (k === 'id' || k === 'audio_id') aid = val; }
    }
    if (url) rememberUrl(url, owner !== null && aid !== null ? owner + '_' + aid : null);
    for (var k2 in v) { var v2 = v[k2]; if (v2 && typeof v2 === 'object') collect(v2, depth + 1); }
  }

  try {
  var openOrig = XMLHttpRequest.prototype.open;
  XMLHttpRequest.prototype.open = function () { this.__sekUrl = arguments[1]; return openOrig.apply(this, arguments); };
  var sendOrig = XMLHttpRequest.prototype.send;
  XMLHttpRequest.prototype.send = function () {
    var xhr = this;
    this.addEventListener('load', function () {
      try {
        var ct = xhr.getResponseHeader ? (xhr.getResponseHeader('content-type') || '') : '';
        var data = null;
        if (ct.indexOf('json') !== -1 || ct.indexOf('text') !== -1 || ct.indexOf('javascript') !== -1) {
          try { data = xhr.responseText; } catch (e) { data = null; }
          if (typeof data === 'string') { collect(parseOrig.call(JSON, data), 0); return; }
        }
        try { data = xhr.response; } catch (e) { data = null; }
        if (data && typeof data === 'object' && typeof data.tagName !== 'string') collect(data, 0);
      } catch (e) {}
    });
    return sendOrig.apply(this, arguments);
  };
  if (window.fetch) {
    var fetchOrig = window.fetch;
    window.fetch = function () {
      var p = fetchOrig.apply(window, arguments);
      p.then(function (r) {
        try {
          var ct = r.headers.get('content-type') || '';
          if (ct.indexOf('json') === -1 && ct.indexOf('text') === -1 && ct.indexOf('javascript') === -1) return;
          r.clone().text().then(function (t) { try { collect(parseOrig.call(JSON, t), 0); } catch (e) {} });
        } catch (e) {}
      });
      return p;
    };
  }
  JSON.parse = function (text, reviver) {
    var v = parseOrig.call(JSON, text, reviver);
    try { collect(v, 0); } catch (e) {}
    return v;
  };
  } catch (hookErr) { log('hook error: ' + (hookErr && hookErr.message ? hookErr.message : String(hookErr))); }
  log('dl hooks ready');

  function cleanLines(text) {
    return String(text || '').split('\n').map(function (s) { return s.trim(); }).filter(function (s) { return s && s !== 'E'; });
  }

  function squeeze(s) { return String(s || '').replace(/[\u200e\u200f\u00a0]/g, ' ').replace(/\s+/g, ' ').trim(); }

  function findRows() {
    var found = new Set();
    var sel = document.querySelectorAll('[data-audio-id]');
    for (var i = 0; i < sel.length; i++) {
      var el = sel[i];
      if (el.parentElement && el.parentElement.closest('[data-audio-id]')) continue;
      if (!/\S/.test(el.textContent || '')) continue;
      found.add(el);
    }
    if (!found.size) {
      var legacy = document.querySelectorAll('.audio_row, [data-testid="MusicTrackRow"]');
      for (var j = 0; j < legacy.length; j++) found.add(legacy[j]);
    }
    return found;
  }

  function rowMeta(row) {
    var title = '', artist = '';
    var ta = row.querySelector('a[href^="/audio"]');
    if (ta) title = squeeze(ta.textContent || '');
    var aa = row.querySelector('a[href^="/artist/"]') || row.querySelector('a[href*="performer=1"]');
    if (aa) artist = squeeze(aa.textContent || '');
    if (!title || !artist) {
      var lines = cleanLines(row.innerText);
      if (!title && lines.length) title = lines[0];
      if (!artist && lines.length > 1) artist = lines[1];
    }
    if (!artist && title) {
      var idx = title.indexOf(' - ');
      if (idx > 0) { artist = title.slice(0, idx); title = title.slice(idx + 3); }
    }
    return { title: squeeze(title), artist: squeeze(artist) };
  }

  function rowId(row) {
    var el = row;
    for (var hop = 0; hop < 3 && el; hop++) {
      var fi = el.getAttribute && el.getAttribute('data-full-id');
      if (fi && /^-?\d+_-?\d+$/.test(fi)) return fi;
      var ai = el.getAttribute && el.getAttribute('data-audio-id');
      if (ai && /^-?\d+_-?\d+$/.test(ai)) return ai;
      el = el.parentElement;
    }
    var nodes = [row].concat([].slice.call(row.querySelectorAll('*')));
    for (var i = 0; i < nodes.length; i++) {
      var nd = nodes[i];
      if (!nd.attributes) continue;
      var attrs = nd.attributes;
      for (var t = 0; t < attrs.length; t++) {
        if (attrs[t].name.indexOf('data-') === 0 && /^-?\d+_-?\d+$/.test(attrs[t].value)) return attrs[t].value;
      }
      var oc = nd.getAttribute('onclick') || '';
      if (oc) { var m = oc.match(/(-?\d+)_(\d+)/); if (m) return m[1] + '_' + m[2]; }
    }
    return null;
  }

  function findDuration(row) {
    var d = row.querySelector('[data-testid="MusicTrackRow_Duration"], .audio_row__duration');
    if (d) return d;
    var all = row.querySelectorAll('*');
    for (var i = 0; i < all.length; i++) {
      var el = all[i];
      if (el.childElementCount === 0 && /^\d{1,2}:\d\d$/.test((el.textContent || '').trim())) return el;
    }
    return null;
  }

  function inlineOk(el) {
    try {
      var d = getComputedStyle(el.parentElement).display;
      return d === 'flex' || d === 'inline-flex';
    } catch (e) { return false; }
  }

  function positionedHost(row) {
    var el = row;
    while (el && el !== document.body) {
      try {
        var p = getComputedStyle(el).position;
        if (p === 'relative' || p === 'absolute' || p === 'fixed') return el;
      } catch (e) {}
      el = el.parentElement;
    }
    if (getComputedStyle(row).position === 'static') row.style.position = 'relative';
    return row;
  }

  function swallow(e) { e.stopPropagation(); if (e.stopImmediatePropagation) e.stopImmediatePropagation(); }

  function setState(btn, state, note, percent) {
    if (!btn) return;
    btn.__sekState = state;
    btn.classList.remove('sektxnt-dl-btn--busy', 'sektxnt-dl-btn--done', 'sektxnt-dl-btn--error');
    if (state === 'busy' || state === 'done' || state === 'error') btn.classList.add('sektxnt-dl-btn--' + state);
    btn.innerHTML = state === 'done' ? ICON_DONE : ICON_DOWNLOAD;
    btn.title = state === 'busy'
      ? ('Загрузка…' + (percent != null ? ' ' + percent + '%' : ''))
      : state === 'done'
        ? ('Сохранено' + (note ? ': ' + note : ''))
        : state === 'error'
          ? ('Ошибка: ' + (note || 'неизвестно'))
          : 'Скачать';
  }

  function toB64(buffer) {
    var bytes = new Uint8Array(buffer);
    var bin = '';
    var CH = 0x8000;
    for (var i = 0; i < bytes.length; i += CH) bin += String.fromCharCode.apply(null, bytes.subarray(i, Math.min(i + CH, bytes.length)));
    return btoa(bin);
  }

  function hostCandidates(url) {
    var m = /^(https:\/\/)(cs\d+-\d+v\d+)\.vkuseraudio\.ru(\/.*)$/.exec(url);
    if (!m) return [url];
    var mirrors = ['cs1-1v4', 'cs2-1v4', 'cs3-1v4', 'cs4-1v4', 'cs5-1v4', 'cs6-1v4', 'cs8-1v4', 'cs9-1v4', 'cs10-1v4', 'cs11-1v4'];
    var list = [url];
    for (var i = 0; i < mirrors.length; i++) {
      if (mirrors[i] !== m[2]) list.push(m[1] + mirrors[i] + '.vkuseraudio.ru' + m[3]);
    }
    return list;
  }

  function fetchWithMirrors(url) {
    var list = hostCandidates(url);
    var idx = 0;
    function attempt() {
      if (idx >= list.length) return Promise.reject(new Error('все зеркала CDN недоступны'));
      var u = list[idx++];
      return fetch(u, { credentials: 'omit' }).then(function (r) {
        if (!r.ok) throw new Error('HTTP ' + r.status);
        if (idx > 1) log('cdn mirror: ' + u.slice(0, 60));
        return r;
      }).catch(function (err) {
        if (idx >= list.length) return Promise.reject(err);
        return attempt();
      });
    }
    return attempt();
  }

  function resolveM3u8(url) {
    return fetchWithMirrors(url).then(function (r) {
      return r.text();
    }).then(function (t) {
      if (t.indexOf('#EXTM3U') !== 0) throw new Error('плейлист без медиа-сегментов');
      var lines = t.split('\n');
      for (var i = 0; i < lines.length; i++) {
        var ln = lines[i].trim();
        if (!ln || ln.charAt(0) === '#') continue;
        try { return new URL(ln, url).href; } catch (e) { return ln; }
      }
      throw new Error('плейлист без медиа-сегментов');
    });
  }

  function browserDownload(key, url, meta) {
    var btn = byKey[key];
    var started = url.indexOf('.m3u8') !== -1 ? resolveM3u8(url) : Promise.resolve(url);
    started.then(function (u) {
      return fetchWithMirrors(u).then(function (r) {
        var total = parseInt(r.headers.get('content-length') || '0', 10);
        var lastPct = -1;
        if (!r.body || !r.body.getReader) return r.arrayBuffer();
        var reader = r.body.getReader();
        var parts = [];
        var done = 0;
        function pump() {
          return reader.read().then(function (res) {
            if (res.done) {
              var all = new Uint8Array(done);
              var off = 0;
              for (var i = 0; i < parts.length; i++) { all.set(new Uint8Array(parts[i]), off); off += parts[i].byteLength; }
              return all.buffer;
            }
            parts.push(res.value);
            done += res.value.byteLength;
            if (total > 0) {
              var pct = Math.floor(done * 100 / total);
              if (pct >= lastPct + 5) { lastPct = pct; setState(btn, 'busy', null, pct); }
            }
            return pump();
          });
        }
        return pump();
      });
    }).then(function (ab) {
      var b64 = toB64(ab);
      try {
        window.chrome.webview.postMessage({ type: 'sektxnt_blob', id: key, artist: meta.artist, title: meta.title, b64: b64 });
        log('blob sent: ' + (meta.artist ? meta.artist + ' - ' : '') + meta.title + ' (' + ab.byteLength + ' bytes)');
      } catch (e) { setState(btn, 'error', 'нет связи с приложением'); }
    }).catch(function (err) {
      var msg = String(err && err.message ? err.message : err);
      log('fetch fail (' + msg + '), fallback to app download');
      try {
        window.chrome.webview.postMessage({ type: 'sektxnt_download', id: key, url: url, artist: meta.artist, title: meta.title });
      } catch (e2) { setState(btn, 'error', 'нет связи с приложением'); }
    });
  }

  function sendDownload(key, url, meta) {
    log('download requested: ' + (meta.artist ? meta.artist + ' - ' : '') + meta.title + ' <- ' + url.slice(0, 250));
    browserDownload(key, url, meta);
  }

  function onClick(e) {
    swallow(e);
    e.preventDefault();
    var btn = e.currentTarget;
    var row = btn.__sekRow;
    var key = btn.__sekKey;
    if (!row || !document.contains(row)) { delete byKey[key]; return; }
    if (btn.__sekState === 'busy') return;
    var meta = rowMeta(row);
    var id = rowId(row);
    setState(btn, 'busy');
    var url = id ? byId[id] : null;
    if (url) { sendDownload(key, url, meta); return; }
    var attrEl = row.matches && row.matches('[data-audio-url]') ? row : row.querySelector('[data-audio-url]');
    var attrUrl = attrEl ? attrEl.getAttribute('data-audio-url') : null;
    var tryAttr = function () {
      if (attrUrl && attrUrl.indexOf('http') === 0) { sendDownload(key, attrUrl, meta); return true; }
      return false;
    };
    if (tryAttr()) return;
    if (!id) { setState(btn, 'error', 'не найден ID трека'); return; }
    fetch('/al_audio.php', {
      method: 'POST',
      credentials: 'include',
      headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
      body: 'act=reload_audio&al=1&ids=' + encodeURIComponent(id)
    }).then(function (r) { return r.text(); }).then(function (text) {
      var m = text.match(/<!json>([\s\S]*?)<!>/);
      if (!m) throw new Error('нет ссылки (трек недоступен или не выполнен вход в VK)');
      var data = parseOrig.call(JSON, m[1]);
      var entry = Array.isArray(data) && data.length && Array.isArray(data[0]) ? data[0] : data;
      var u = entry && entry[2];
      if (typeof u !== 'string' || u.indexOf('http') !== 0) throw new Error('нет ссылки в ответе VK');
      byId[id] = u;
      sendDownload(key, u, rowMeta(row));
    }).catch(function (err) {
      if (tryAttr()) return;
      setState(btn, 'error', String(err && err.message ? err.message : err));
    });
  }

  function placeButton(btn, row) {
    var dur = findDuration(row);
    if (dur) {
      var side = dur;
      while (side.parentElement && side.parentElement !== row && side.parentElement !== document.body && side.parentElement.childElementCount === 1) side = side.parentElement;
      var line = side.parentElement;
      if (line && line !== row && line !== document.body) {
        try {
          var d = getComputedStyle(line).display;
          if (d === 'flex' || d === 'inline-flex' || d === 'grid' || d === 'inline-grid') {
            btn.classList.add('sektxnt-dl-btn--inline');
            btn.__sekMode = 'inline';
            line.insertBefore(btn, side);
            return true;
          }
        } catch (e) {}
      }
    }
    var actions = row.querySelector('.audio_row__actions');
    if (actions) {
      btn.classList.add('sektxnt-dl-btn--inline');
      btn.__sekMode = 'inline';
      actions.insertBefore(btn, actions.firstChild);
      return true;
    }
    btn.__sekMode = 'abs';
    positionedHost(row).appendChild(btn);
    return false;
  }

  function makeButton(row) {
    var btn = document.createElement('div');
    btn.className = 'sektxnt-dl-btn';
    btn.innerHTML = ICON_DOWNLOAD;
    btn.title = 'Скачать';
    var key = 'dl' + (++keySeq);
    btn.__sekKey = key;
    btn.__sekRow = row;
    btn.__sekState = 'idle';
    byKey[key] = btn;
    row.classList.add('sektxnt-dl-row');
    placeButton(btn, row);
    btn.addEventListener('pointerdown', swallow);
    btn.addEventListener('mousedown', swallow);
    btn.addEventListener('click', onClick);
    return btn;
  }

  function ensureButtons() {
    var rows = findRows();
    if (location.href !== lastUrl) { lastUrl = location.href; emptyLogged = false; log('nav: ' + location.href); }
    if (!rows.size) {
      emptyScans++;
      if (emptyScans === 1) log('no rows yet: ' + location.href);
      if (emptyScans > 1 && emptyScans % 20 !== 0) return;
      if (emptyScans > 1) {
        var rowCls = {};
        document.querySelectorAll('[class*="Row"],[role="listitem"]').forEach(function (el) { var c = el.getAttribute('class'); if (!c) return; if (!rowCls[c]) rowCls[c] = { n: 0, kids: 0 }; rowCls[c].n++; if (el.children.length > rowCls[c].kids) rowCls[c].kids = el.children.length; });
        log('rowish classes: ' + Object.keys(rowCls).slice(0, 30).map(function (k) { return k + '(x' + rowCls[k].n + ',kids' + rowCls[k].kids + ')'; }).join(' || '));
        dump('dom_full', document.documentElement.outerHTML);
      }
      return;
    }
    emptyLogged = false;
    var added = 0;
    rows.forEach(function (row) {
      var btn = rowsSeen.get(row);
      if (!btn || !document.contains(btn) || !row.contains(btn)) {
        var made = makeButton(row);
        if (made) { rowsSeen.set(row, made); added++; }
      } else if (btn.__sekMode === 'abs') {
        if (placeButton(btn, row)) added++;
      }
    });
    if (!diagSent) {
      diagSent = true;
      var sample = null;
      rows.forEach(function (r) { if (!sample) sample = r; });
      var meta = rowMeta(sample);
      log('page ready: rows=' + rows.size + ' injected=' + added);
      log('row parsed: id=' + rowId(sample) + ' artist="' + meta.artist + '" title="' + meta.title + '"');
    } else if (added) {
      log('rows=' + rows.size + ' new buttons=' + added);
    }
  }

  if (window.chrome && window.chrome.webview && window.chrome.webview.addEventListener) {
    window.chrome.webview.addEventListener('message', function (ev) {
      try {
        var d = ev.data;
        if (typeof d === 'string') d = parseOrig.call(JSON, d);
        if (!d || d.type !== 'sektxnt_status') return;
        var btn = byKey[d.id];
        if (!btn) return;
        if (d.state === 'progress') setState(btn, 'busy', null, d.percent);
        else if (d.state === 'done') setState(btn, 'done', d.path);
        else if (d.state === 'error') setState(btn, 'error', d.message);
      } catch (e) {}
    });
  }

  var scanTimer = null;
  function scheduleScan() {
    if (scanTimer) return;
    scanTimer = setTimeout(function () { scanTimer = null; safeScan(); }, 300);
  }
  function safeScan() { try { ensureButtons(); } catch (e) { log('scan error: ' + (e && e.message ? e.message : String(e))); } }
  try { new MutationObserver(scheduleScan).observe(document.documentElement, { childList: true, subtree: true }); } catch (e) {}
  setInterval(safeScan, 2000);
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', safeScan);
  else safeScan();
})();
""";

    private static readonly HttpClient Http = CreateHttp();

    public MainForm()
    {
        Text = "sektxnt music";
        Width = 1180;
        Height = 760;
        MinimumSize = new Size(860, 560);
        BackColor = Color.FromArgb(18, 18, 22);
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { /* exe icon fallback */ }
        Controls.Add(_web);
        Load += async (_, _) => await InitAsync();
    }

    private async Task InitAsync()
    {
        try
        {
            Log("startup v" + typeof(MainForm).Assembly.GetName().Version + ", downloads -> " + DownloadDir);
            string userData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VkMusicPortable", "VkMusicData");
            Directory.CreateDirectory(userData);
            _env = await CoreWebView2Environment.CreateAsync(null, userData);
            await _web.EnsureCoreWebView2Async(_env);
            CoreWebView2 core = _web.CoreWebView2;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = true;
            core.WebMessageReceived += OnWebMessageReceived;
            await core.AddScriptToExecuteOnDocumentCreatedAsync(AdsScript);
            await core.AddScriptToExecuteOnDocumentCreatedAsync(DownloadScript);
            core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += OnWebResourceRequested;
            core.NewWindowRequested += (_, e) =>
            {
                e.Handled = true;
                core.Navigate(e.Uri);
            };
            Log("init ok, webview2 " + core.Environment.BrowserVersionString);
            core.Navigate("https://vk.com/audio");
        }
        catch (Exception ex)
        {
            Log("init error: " + ex);
            MessageBox.Show("Нужен Microsoft Edge WebView2 Runtime (обычно уже установлен с Edge)." + Environment.NewLine + Environment.NewLine + ex.Message, "sektxnt music", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
        }
    }

    private void OnWebResourceRequested(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        if (_env != null && Uri.TryCreate(e.Request.Uri, UriKind.Absolute, out Uri? result) && result != null)
        {
            string host = result.Host.ToLowerInvariant();
            if (BlockedHosts.Any(h => host == h || host.EndsWith("." + h)))
            {
                e.Response = _env.CreateWebResourceResponse(null, 403, "Blocked", "Content-Type: text/plain");
            }
        }
    }

    private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(e.WebMessageAsJson);
            JsonElement root = doc.RootElement;
            string type = root.TryGetProperty("type", out JsonElement typeEl) ? typeEl.GetString() ?? "" : "";
            if (type == "sektxnt_log")
            {
                Log(root.TryGetProperty("msg", out JsonElement msgEl) ? msgEl.GetString() ?? "" : "");
            }
            else if (type == "sektxnt_blob")
            {
                string key = root.TryGetProperty("id", out JsonElement blobIdEl) ? blobIdEl.GetString() ?? "" : "";
                string artist = root.TryGetProperty("artist", out JsonElement blobArtistEl) ? blobArtistEl.GetString() ?? "" : "";
                string title = root.TryGetProperty("title", out JsonElement blobTitleEl) ? blobTitleEl.GetString() ?? "" : "";
                string b64 = root.TryGetProperty("b64", out JsonElement b64El) ? b64El.GetString() ?? "" : "";
                if (key.Length == 0 || b64.Length == 0)
                {
                    PostStatus(key, "error", null, "пустой ответ загрузки");
                    return;
                }
                if (!_active.TryAdd(key, 0)) return;
                _ = Task.Run(() => SaveBlobAsync(key, artist, title, b64));
            }
            else if (type == "sektxnt_dump")
            {
                string name = root.TryGetProperty("name", out JsonElement nameEl) ? nameEl.GetString() ?? "dom" : "dom";
                string html = root.TryGetProperty("html", out JsonElement htmlEl) ? htmlEl.GetString() ?? "" : "";
                foreach (char bad in Path.GetInvalidFileNameChars()) name = name.Replace(bad, '_');
                string dumpDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VkMusicPortable");
                Directory.CreateDirectory(dumpDir);
                File.WriteAllText(Path.Combine(dumpDir, name + ".html"), html);
                Log("dump saved: " + name + " (" + html.Length + " chars)");
            }
            else if (type == "sektxnt_download")
            {
                string key = root.TryGetProperty("id", out JsonElement idEl) ? idEl.GetString() ?? "" : "";
                string url = root.TryGetProperty("url", out JsonElement urlEl) ? urlEl.GetString() ?? "" : "";
                string artist = root.TryGetProperty("artist", out JsonElement artistEl) ? artistEl.GetString() ?? "" : "";
                string title = root.TryGetProperty("title", out JsonElement titleEl) ? titleEl.GetString() ?? "" : "";
                if (key.Length == 0 || !Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) || uri.Scheme != Uri.UriSchemeHttps)
                {
                    PostStatus(key, "error", null, "некорректная ссылка на трек");
                    return;
                }
                if (!_active.TryAdd(key, 0)) return;
                Log("download start: " + (artist.Length > 0 ? artist + " - " : "") + title);
                _ = Task.Run(() => DownloadTrackAsync(key, uri, artist, title));
            }
        }
        catch (Exception ex)
        {
            Log("webmessage error: " + ex.Message);
        }
    }

    private async Task SaveBlobAsync(string key, string artist, string title, string b64)
    {
        string displayName = artist.Length > 0 ? artist + " - " + title : title;
        try
        {
            Directory.CreateDirectory(DownloadDir);
            string finalPath = UniquePath(Path.Combine(DownloadDir, BuildFileName(artist, title)));
            byte[] data = Convert.FromBase64String(b64);
            await File.WriteAllBytesAsync(finalPath, data);
            PostStatus(key, "done", finalPath, null);
            Log("downloaded: " + displayName + " -> " + finalPath);
        }
        catch (Exception ex)
        {
            PostStatus(key, "error", null, ex.Message);
            Log("download error (" + displayName + "): " + ex.Message);
        }
        finally
        {
            _active.TryRemove(key, out _);
        }
    }

    private static readonly string[] CdnMirrors = ["cs1-1v4", "cs2-1v4", "cs3-1v4", "cs4-1v4", "cs5-1v4", "cs6-1v4", "cs8-1v4", "cs9-1v4", "cs10-1v4", "cs11-1v4"];

    private static List<Uri> ExpandMirrors(Uri uri)
    {
        List<Uri> list = [uri];
        Match m = Regex.Match(uri.Host, @"^cs\d+-\d+v\d+\.vkuseraudio\.ru$");
        if (!m.Success) return list;
        string current = uri.Host[..uri.Host.IndexOf('.')];
        foreach (string mirror in CdnMirrors)
        {
            if (mirror == current) continue;
            UriBuilder b = new(uri) { Host = mirror + ".vkuseraudio.ru" };
            list.Add(b.Uri);
        }
        return list;
    }

    private static async Task<HttpResponseMessage> GetWithMirrorsAsync(Uri uri, HttpCompletionOption option)
    {
        Exception? lastErr = null;
        foreach (Uri candidate in ExpandMirrors(uri))
        {
            try
            {
                using HttpRequestMessage request = new(HttpMethod.Get, candidate);
                request.Headers.Referrer = new Uri("https://vk.com/");
                HttpResponseMessage attempt = await Http.SendAsync(request, option);
                if (attempt.IsSuccessStatusCode) return attempt;
                attempt.Dispose();
            }
            catch (HttpRequestException ex) { lastErr = ex; }
        }
        throw lastErr ?? new HttpRequestException("все зеркала CDN недоступны");
    }

    private async Task DownloadTrackAsync(string key, Uri uri, string artist, string title)
    {
        string displayName = artist.Length > 0 ? artist + " - " + title : title;
        try
        {
            Directory.CreateDirectory(DownloadDir);
            if (uri.AbsolutePath.EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase))
            {
                uri = await ResolvePlaylistAsync(uri);
            }
            string finalPath = UniquePath(Path.Combine(DownloadDir, BuildFileName(artist, title)));
            string tempPath = finalPath + ".part";
            using HttpResponseMessage response = await GetWithMirrorsAsync(uri, HttpCompletionOption.ResponseHeadersRead);
            long total = response.Content.Headers.ContentLength ?? -1;
            await using Stream source = await response.Content.ReadAsStreamAsync();
            await using FileStream target = new(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true);
            byte[] buffer = new byte[1 << 16];
            long done = 0;
            int lastPercent = -1;
            int read;
            while ((read = await source.ReadAsync(buffer)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read));
                done += read;
                if (total > 0)
                {
                    int percent = (int)(done * 100 / total);
                    if (percent >= lastPercent + 5)
                    {
                        lastPercent = percent;
                        PostStatus(key, "progress", null, null, percent);
                    }
                }
            }
            await target.DisposeAsync();
            File.Move(tempPath, finalPath);
            PostStatus(key, "done", finalPath, null);
            Log("downloaded: " + displayName + " -> " + finalPath);
        }
        catch (Exception ex)
        {
            PostStatus(key, "error", null, ex.Message);
            Log("download error (" + displayName + "): " + ex.Message);
        }
        finally
        {
            _active.TryRemove(key, out _);
        }
    }

    // VK audio HLS playlists usually carry a single media segment; take the first one.
    private static async Task<Uri> ResolvePlaylistAsync(Uri playlistUri)
    {
        using HttpResponseMessage playlist = await GetWithMirrorsAsync(playlistUri, HttpCompletionOption.ResponseContentRead);
        string text = await playlist.Content.ReadAsStringAsync();
        if (!text.StartsWith("#EXTM3U", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("трек отдаётся потоком, который нельзя скачать напрямую");
        foreach (string rawLine in text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            string line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            if (Uri.TryCreate(playlistUri, line, out Uri? media)) return media;
        }
        throw new InvalidOperationException("плейлист без медиа-сегментов");
    }

    private void PostStatus(string key, string state, string? path, string? message, int percent = -1)
    {
        Dictionary<string, object?> payload = new()
        {
            ["type"] = "sektxnt_status",
            ["id"] = key,
            ["state"] = state,
        };
        if (path is not null) payload["path"] = path;
        if (message is not null) payload["message"] = message;
        if (percent >= 0) payload["percent"] = percent;
        string json = JsonSerializer.Serialize(payload);
        if (IsDisposed || _web.CoreWebView2 is null) return;
        try
        {
            BeginInvoke((Action)(() =>
            {
                try { _web.CoreWebView2.PostWebMessageAsJson(json); }
                catch (Exception ex) { Log("post status fail: " + ex.Message); }
            }));
        }
        catch (Exception ex)
        {
            Log("post status invoke fail: " + ex.Message);
        }
    }

    private static HttpClient CreateHttp()
    {
        HttpClientHandler handler = new()
        {
            UseCookies = false,
            AutomaticDecompression = DecompressionMethods.All,
        };
        HttpClient client = new(handler) { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36 Edg/131.0.0.0");
        client.DefaultRequestHeaders.Referrer = new Uri("https://vk.com/");
        return client;
    }

    private static string BuildFileName(string artist, string title)
    {
        string raw = artist.Length > 0 ? artist + " - " + title : (title.Length > 0 ? title : "track");
        StringBuilder sb = new(raw.Length);
        foreach (char c in raw)
        {
            sb.Append(c switch
            {
                '\\' or '/' or ':' or '*' or '?' or '"' or '<' or '>' or '|' => ' ',
                < ' ' => ' ',
                _ => c
            });
        }
        string collapsed = Regex.Replace(sb.ToString(), @"\s+", " ").Trim().Trim('.');
        if (collapsed.Length > 120) collapsed = collapsed[..120].Trim().Trim('.');
        if (collapsed.Length == 0) collapsed = "track";
        return collapsed + ".mp3";
    }

    private static string UniquePath(string path)
    {
        if (!File.Exists(path)) return path;
        string dir = Path.GetDirectoryName(path)!;
        string name = Path.GetFileNameWithoutExtension(path);
        string ext = Path.GetExtension(path);
        for (int i = 2; i < 1000; i++)
        {
            string candidate = Path.Combine(dir, name + " (" + i + ")" + ext);
            if (!File.Exists(candidate)) return candidate;
        }
        return Path.Combine(dir, name + " (" + Guid.NewGuid().ToString("N")[..8] + ")" + ext);
    }

    private static void Log(string message)
    {
        try
        {
            lock (LogSync)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
                File.AppendAllText(LogPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " | " + message + Environment.NewLine, Encoding.UTF8);
            }
        }
        catch
        {
            // logging must never break the app
        }
    }
}
