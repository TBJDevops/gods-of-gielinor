// Files of the browser version (State/Files.cs).
mergeInto(LibraryManager.library, {
  // A file from the server, at once: the game's code asks for models when it draws them. Usually it is in the browser's cache
  // by then (GacPrefetch). Returns the length, or -1; the bytes wait for GacTake.
  GacFetch: function (url) {
    try {
      var x = new XMLHttpRequest();
      x.open('GET', UTF8ToString(url), false);
      x.overrideMimeType('text/plain; charset=x-user-defined');
      x.send();
      if (x.status !== 200) return -1;
      Module.gacBytes = x.responseText;
      return x.responseText.length;
    } catch (e) { return -1; }
  },
  GacTake: function (to) {
    var s = Module.gacBytes;
    for (var i = 0; i < s.length; i++) HEAPU8[to + i] = s.charCodeAt(i);
    Module.gacBytes = null;
  },
  GacPrefetch: function (base, names, query) {
    if (navigator.connection && navigator.connection.saveData) return;
    var list = UTF8ToString(names).split('\n'), b = UTF8ToString(base), q = UTF8ToString(query);
    function next() {
      if (!list.length) return;
      fetch(b + list.shift() + q, { priority: 'low' }).then(function (r) { return r.arrayBuffer(); }).catch(function () { }).then(next);
    }
    next(); next();
  },
  GacReady: function () { if (window.gacReady) window.gacReady(); },
  GacFailed: function () { if (window.gacFailed) window.gacFailed(); },
  // What was saved goes from memory to the browser's storage.
  GacSync: function () { FS.syncfs(false, function (e) { if (e) console.warn('not saved', e); }); }
});
