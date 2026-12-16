// WebSockets for the browser version (Net/Sockets.cs). Messages wait here until the game asks for them.
var PantheonSockets = {
  $pantheon: { next: 1, all: {} },
  PantheonSocketOpen: function (url) {
    var id = pantheon.next++, s = { state: 0, code: 1006, inbox: [], ws: null };
    pantheon.all[id] = s;
    try {
      s.ws = new WebSocket(UTF8ToString(url));
      s.ws.onopen = function () { if (s.state === 0) s.state = 1; };
      s.ws.onmessage = function (e) { if (typeof e.data === 'string') s.inbox.push(e.data); };
      s.ws.onclose = function (e) { s.state = 2; s.code = e.code; };
    } catch (e) { s.state = 2; }
    return id;
  },
  PantheonSocketState: function (id) { var s = pantheon.all[id]; return s ? s.state : 2; },
  PantheonSocketCode: function (id) { var s = pantheon.all[id]; return s ? s.code : 1006; },
  PantheonSocketSend: function (id, text) { var s = pantheon.all[id]; if (s && s.state === 1) s.ws.send(UTF8ToString(text)); },
  PantheonSocketNext: function (id) { var s = pantheon.all[id]; return s && s.inbox.length ? lengthBytesUTF8(s.inbox[0]) + 1 : 0; },
  PantheonSocketRead: function (id, buffer, size) { var s = pantheon.all[id]; if (s && s.inbox.length) stringToUTF8(s.inbox.shift(), buffer, size); },
  PantheonSocketClose: function (id) {
    var s = pantheon.all[id];
    if (!s) return;
    delete pantheon.all[id];
    if (s.ws) { s.ws.onopen = s.ws.onmessage = s.ws.onclose = null; try { s.ws.close(1000, 'bye'); } catch (e) { } }
  }
};
autoAddDeps(PantheonSockets, '$pantheon');
mergeInto(LibraryManager.library, PantheonSockets);
