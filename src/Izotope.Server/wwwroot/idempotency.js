// Единый генератор Idempotency-Key для страниц IZOTOPE.
// На LAN по HTTP браузер не считает контекст безопасным, и `crypto.randomUUID`
// может отсутствовать. Тогда берём `crypto.getRandomValues`, а если нет и его —
// `Math.random` + `Date.now`. Формат результата — UUID-подобная строка.
(function (global) {
  'use strict';

  function bytesToUuid(bytes) {
    bytes[6] = (bytes[6] & 0x0f) | 0x40;
    bytes[8] = (bytes[8] & 0x3f) | 0x80;
    var hex = [];
    for (var i = 0; i < bytes.length; i++) {
      hex.push((bytes[i] + 0x100).toString(16).slice(1));
    }
    return hex.slice(0, 4).join('') + '-' + hex.slice(4, 6).join('') + '-' +
      hex.slice(6, 8).join('') + '-' + hex.slice(8, 10).join('') + '-' +
      hex.slice(10, 16).join('');
  }

  function fallbackKey() {
    try {
      if (global.crypto && typeof global.crypto.getRandomValues === 'function') {
        var bytes = new Uint8Array(16);
        global.crypto.getRandomValues(bytes);
        return bytesToUuid(bytes);
      }
    } catch (err) {
      // getRandomValues недоступен или бросил — уходим на Math.random
    }
    var seed = Date.now().toString(16);
    return 'xxxxxxxx-xxxx-4xxx-yxxx-xxxxxxxxxxxx'.replace(/[xy]/g, function (ch, index) {
      var r = Math.floor(Math.random() * 16);
      if (index < 4) r = (r + parseInt(seed[index] || '0', 16)) & 0x0f;
      if (ch === 'x') return r.toString(16);
      return ((r & 0x3) | 0x8).toString(16);
    });
  }

  function izoIdempotencyKey() {
    try {
      if (global.crypto && typeof global.crypto.randomUUID === 'function') {
        return global.crypto.randomUUID();
      }
    } catch (err) {
      // randomUUID недоступен в небезопасном контексте
    }
    return fallbackKey();
  }

  global.izoIdempotencyKey = izoIdempotencyKey;
  global.uiIdempotencyKey = izoIdempotencyKey;
})(typeof window !== 'undefined' ? window : this);
