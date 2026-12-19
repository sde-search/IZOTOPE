
// Общий контракт иконок: ключ → SVG. Unity маппит тот же ключ на свой спрайт.
var UI_ICONS = {
  speed: '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M4 18a8 8 0 1 1 16 0h-3a5 5 0 1 0-10 0H4Z"/><path d="M12 14l4-5" stroke="currentColor" stroke-width="2" fill="none"/></svg>',
  fuel: '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M6 3h7l1 3h3v15H5V6h1V3Zm2 2v3h3V5H8Zm0 7h5v6H8v-6Z"/></svg>',
  cargo: '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M3 7h18v12H3V7Zm3 3v6h12v-6H6Z"/><path d="M8 3h8v4H8V3Z"/></svg>',
  course: '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M3 12l18-7-7 18-2-8-9-3Z"/></svg>',
  heading: '<svg viewBox="0 0 24 24" aria-hidden="true"><circle cx="12" cy="12" r="9" fill="none" stroke="currentColor" stroke-width="2"/><path d="M12 5v3M12 16v3M5 12h3M16 12h3M12 7l4 9-4-2-4 2 4-9Z"/></svg>',
  scan: '<svg viewBox="0 0 24 24" aria-hidden="true"><circle cx="12" cy="12" r="3"/><path d="M5 12a7 7 0 0 1 7-7M19 12a7 7 0 0 1-7 7" fill="none" stroke="currentColor" stroke-width="2"/><path d="M2 12a10 10 0 0 1 10-10M22 12a10 10 0 0 1-10 10" fill="none" stroke="currentColor" stroke-width="2"/></svg>',
  antenna: '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M12 3v18M5 7l14 10M19 7L5 17" fill="none" stroke="currentColor" stroke-width="2"/><circle cx="12" cy="12" r="2"/></svg>',
  turn: '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M20 12a8 8 0 1 1-2.3-5.7L20 9V4h-5l2.1 2.1A10 10 0 1 0 22 12h-2Z"/></svg>',
  build: '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M4 20h16v-8H4v8Zm2-10h12l-2-4H8l-2 4Z"/><path d="M12 2v4" stroke="currentColor" stroke-width="2"/></svg>',
  ship: '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M12 2l3 7h5l-8 13L4 9h5l3-7Z"/></svg>',
  planet: '<svg viewBox="0 0 24 24" aria-hidden="true"><circle cx="12" cy="12" r="7"/><path d="M3 15c6-3 12-3 18 0" fill="none" stroke="currentColor" stroke-width="2"/></svg>',
  star: '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M12 2l3 7 7 1-5 5 1 7-6-4-6 4 1-7-5-5 7-1 3-7Z"/></svg>'
};

function uiEscape(value) {
  return String(value == null ? '' : value).replace(/[&<>"']/g, function (ch) {
    return ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[ch];
  });
}

function uiIcon(name, size) {
  var key = String(name || '');
  var svg = UI_ICONS[key] || UI_ICONS.star;
  var px = Number(size) > 0 ? Number(size) : 16;
  return '<span class="ui-icon" data-icon="' + uiEscape(key) + '" style="width:' + px +
    'px;height:' + px + 'px">' + svg + '</span>';
}

function uiStat(options) {
  var o = options || {};
  var tone = o.tone ? ' ui-stat-' + uiEscape(o.tone) : '';
  return '<div class="ui-stat' + tone + '" data-stat="' + uiEscape(o.icon) + '">' +
    uiIcon(o.icon, 18) +
    '<div class="ui-stat-body"><span class="ui-stat-label">' + uiEscape(o.label) + '</span>' +
    '<span class="ui-stat-value">' + uiEscape(o.value) + '</span>' +
    (o.unit ? '<span class="ui-unit">' + uiEscape(o.unit) + '</span>' : '') +
    '</div>' +
    (o.hint ? '<span class="ui-hint">' + uiEscape(o.hint) + '</span>' : '') +
    '</div>';
}

function uiButton(options) {
  var o = options || {};
  var classes = 'ui-btn' + (o.primary ? ' ui-btn-primary' : '');
  return '<button type="button" class="' + classes + '"' +
    (o.id ? ' id="' + uiEscape(o.id) + '"' : '') +
    ' data-action="' + uiEscape(o.action) + '"' +
    ' data-icon="' + uiEscape(o.icon) + '"' +
    (o.disabled ? ' disabled' : '') +
    (o.title ? ' title="' + uiEscape(o.title) + '"' : '') +
    (o.action ? ' onclick="' + uiEscape(o.action) + '()"' : '') + '>' +
    uiIcon(o.icon, 16) + '<span>' + uiEscape(o.label) + '</span></button>';
}

// Длительность в формате «N д N ч N мин N с» (целые неотрицательные секунды).
function formatDuration(seconds) {
  var value = Number(seconds);
  if (!isFinite(value) || value < 0) value = 0;
  var total = Math.floor(value);
  var days = Math.floor(total / 86400);
  var hours = Math.floor((total % 86400) / 3600);
  var minutes = Math.floor((total % 3600) / 60);
  var secs = total % 60;
  return days + ' д ' + hours + ' ч ' + minutes + ' мин ' + secs + ' с';
}
