(function () {
  'use strict';
  var $ = function (s, inside) { return (inside || document).querySelector(s); };
  var $$ = function (s, inside) { return Array.from((inside || document).querySelectorAll(s)); };
  function make(tag, cls, text) {
    var e = document.createElement(tag);
    if (cls) e.className = cls;
    if (text != null) e.textContent = text;
    return e;
  }
  function picture(src, alt) { var i = make('img'); i.src = src; i.alt = alt || ''; i.loading = 'lazy'; return i; }
  var site = window.SITE || {}, content = window.CONTENT;

  $$('[data-link]').forEach(function (a) { var to = site[a.dataset.link]; if (to) { a.href = to; a.hidden = false; } });
  $('#soon').hidden = !!site.windows;

  // ---------- pictures of the game ----------
  var shots = $$('.thumbs button');
  shots.forEach(function (b) {
    b.onclick = function () {
      shots.forEach(function (o) { o.setAttribute('aria-pressed', o === b); });
      var film = 'film' in b.dataset;
      $('#film').hidden = !film;
      $('#shot').hidden = film;
      if (film) return;
      $('#film').pause();
      $('#shot').src = $('img', b).src;
      $('#shot').alt = b.dataset.alt;
    };
  });

  // ---------- gods ----------
  var tabs = $('.tabs'), shown = 0;
  function show(i, focus) {
    var g = content.gods[i], view = $('#god');
    shown = i;
    $('#gods').style.setProperty('--god', g.color);
    $('#gods').style.setProperty('--art', 'url(img/art/' + g.id + '.jpg)');
    $$('button', tabs).forEach(function (b, k) { b.setAttribute('aria-selected', k === i); b.tabIndex = k === i ? 0 : -1; if (k === i && focus) b.focus(); });
    var about = make('div', 'about'), power = make('p');
    about.append(make('h3', '', g.name), make('p', '', g.text), power);
    power.append(make('b', '', 'His power: '), g.power);
    var cards = make('div', 'cards');
    g.units.forEach(function (u) {
      var c = make('div', 'card'), cost = make('i', '', u.cost);
      cost.title = u.cost + ' gold';
      c.append(picture('img/units/' + u.id + '.webp'), cost, make('span', '', u.name));
      cards.append(c);
    });
    view.replaceChildren(about, cards);
    view.setAttribute('aria-label', g.name);
  }
  content.gods.forEach(function (g, i) {
    var b = make('button');
    b.setAttribute('role', 'tab');
    b.append(picture('img/gods/' + g.id + '.webp'), g.name);
    b.onclick = function () { show(i); };
    tabs.append(b);
  });
  tabs.onkeydown = function (e) {
    var step = e.key === 'ArrowRight' ? 1 : e.key === 'ArrowLeft' ? -1 : 0, n = content.gods.length;
    if (step) show((shown + step + n) % n, true);
  };
  show(0);

  // ---------- boards ----------
  content.boards.forEach(function (b) {
    var f = make('figure'), c = make('figcaption', '', b.name);
    c.append(make('small', '', b.price == null ? 'Won in the campaign' : b.price ? b.price + ' points' : 'Yours from the start'));
    f.append(picture('img/boards/' + b.id + '.jpg', b.name), c);
    $('#strip').append(f);
  });

  // ---------- what the server says ----------
  if (!site.server) return;
  function ask(path) { return fetch(site.server + path, { signal: AbortSignal.timeout(8000) }).then(function (r) { if (!r.ok) throw r.status; return r.json(); }); }
  ask('/v1/info').then(function (i) {
    if (!(i.online > 0)) return;
    $('#online').textContent = i.online === 1 ? '1 player online' : i.online + ' players online';
    $('#online').hidden = false;
  }).catch(function () { });
  ask('/v1/top').then(function (t) {
    if (!t.players.length) return;
    t.players.forEach(function (p) {
      var r = make('tr');
      [p.place, p.name, p.rating, p.wins].forEach(function (v) { r.append(make('td', '', v)); });
      $('#top10 tbody').append(r);
    });
    $('#top10').hidden = false;
    $('#notop').hidden = true;
  }).catch(function () { });
})();
