'use strict';

// Общий помощник для поведенческих тестов фронтенда.
//
// Загружает настоящие HTML и JS из `src/Izotope.Server/wwwroot/`, поднимает их
// в jsdom и подменяет `fetch`/`crypto`, чтобы страница работала без запущенного
// сервера. Тесты видят тот же код, что отдаёт прод: копий в репозитории нет.

const fs = require('node:fs');
const path = require('node:path');
const { JSDOM } = require('jsdom');

// Корень wwwroot считаем от самого файла: tests/ui/harness.js → ../../src/...
const WWWROOT = path.resolve(__dirname, '../../src/Izotope.Server/wwwroot');

// Фиксированный, но валидный UUID. Тесты проверяют формат ключа, а не значение,
// поэтому подмена не влияет на их смысл.
const TEST_UUID = '00000000-0000-0000-0000-000000000000';

// jsdom объявляет `window.crypto` только для чтения. Пробуем переопределить,
// а если не вышло — правим метод у настоящего объекта. В худшем случае останется
// настоящий `crypto.randomUUID()`: тесты к конкретному значению не привязаны.
function installCrypto(window) {
  const stub = {
    randomUUID: () => TEST_UUID,
    getRandomValues: (array) => array
  };

  try {
    Object.defineProperty(window, 'crypto', {
      value: stub,
      configurable: true,
      writable: true
    });
    return;
  } catch (err) {
    // свойство защищено — идём дальше
  }

  try {
    window.crypto.randomUUID = () => TEST_UUID;
  } catch (err) {
    // остаётся настоящий randomUUID jsdom
  }
}

// Имитирует небезопасный HTTP-контекст: `crypto` есть, `randomUUID` нет,
// остаётся только `getRandomValues`.
function disableRandomUUID(window) {
  const stub = {
    getRandomValues: (array) => {
      for (let i = 0; i < array.length; i++) array[i] = Math.floor(Math.random() * 256);
      return array;
    }
  };
  try {
    Object.defineProperty(window, 'crypto', {
      value: stub,
      configurable: true,
      writable: true
    });
  } catch (err) {
    try {
      window.crypto.randomUUID = undefined;
    } catch (e) {
      // не удалось убрать randomUUID
    }
  }
}

function jsonResponse(ok, body) {
  return {
    ok,
    status: ok ? 200 : 400,
    json: async () => body
  };
}

function defaultAiStatus() {
  return {
    entityId: '',
    hasAiProperty: false,
    program: null,
    enabled: false,
    status: 'idle',
    message: '',
    stepIndex: 0,
    stepsTotal: 0,
    currentStep: null,
    lastTickTurn: null,
    automatableProperties: [],
    availableActions: []
  };
}

function statusError(answer) {
  if (answer && typeof answer.status === 'number' && answer.status >= 400) {
    return { ok: false, status: answer.status, json: async () => answer };
  }
  return null;
}

// Канонический порядок осей вещества — как в `/api/dev/trait-axes`.
const AXIS_KEYS = [
  'density', 'conductivity', 'thermalResistance', 'shielding',
  'energyOutput', 'quantumFactor', 'bioCompatibility', 'decayPower'
];

function defaultTraitAxes() {
  return AXIS_KEYS.map((key, index) => {
    const title = 'axis' + String(index).padStart(2, '0');
    return { key, title, defaultTitle: title, overridden: false };
  });
}

// Моки запросов страницы:
//   GET    /api/dev/properties          → { properties }
//   GET    /api/dev/materials           → [{ ledgerId, name, tier, traits }]
//   GET    /api/dev/blueprint-materials → тот же каталог веществ
//   GET    /api/dev/blueprints          → blueprints (список)
//   GET    /api/dev/blueprints/{id}     → blueprintDetails[id]
//   POST   /api/dev/blueprints/preview  → preview (объект или функция)
//   GET    /api/version                 → versionInfo (по умолчанию 0.0.42 + хэш)
//   GET    /api/world/map               → worldMap (объект или функция)
//   GET    /api/world/entity/{id}       → worldEntity (объект или функция; { status: 404 } — ошибка)
//   POST/PUT/DELETE                     → onRequest(url, opts, method), ответ с id
//   GET    /api/mechanics/construction/plan|status, craft/blueprints|plan|status
//   POST   /api/mechanics/construction/execute, /api/mechanics/craft.{tier}/execute
//   GET    /api/mechanics/ai/status, PUT|DELETE /api/mechanics/ai/program,
//   POST   /api/mechanics/ai/control → aiStatus/aiProgram/aiClear/aiControl
//   GET    /api/events                  → events
//   GET    /api/auth/me                 → authMe (по умолчанию 400 Unauthorized)
//   GET    /api/dev/trait-axes          → traitAxes (массив или функция) — имена восьми осей
// Имена веществ (`name`) приходят с API по-английски (Protium, Anchor):
// страница больше не подключает `/substance-names.js` с русским словарём.
function installFetch(window, {
  properties, mechanics, materials, blueprints, blueprintDetails, preview, onRequest,
  authMe, catalog, constructionPlan, constructionStatus, onConstructionExecute, speedCalc, events,
  craftBlueprints, craftPlan, craftStatus, onCraftExecute, onFuelPump,
  aiStatus, aiProgram, aiControl, aiClear,
  ownedObjects, miningStatus, miningSettings,
  shipCargo, shipFuel, serverClock,
  blueprintSamples, worldMap, worldEntity, traitAxes, versionInfo,
  adminKey, adminKeyError, navigationStatus, scanWaves,
  civilizations, onCivilizationRequest
}) {
  window.fetch = async (url, opts) => {
    const target = String(url);
    const method = (opts && opts.method) || 'GET';
    const body = opts && opts.body ? JSON.parse(opts.body) : null;

    if (target.includes('/api/admin/auto-key')) {
      if (onRequest) await onRequest(target, opts, method);
      if (adminKeyError) {
        return { ok: false, status: 503, json: async () => ({ error: 'Администрирование не настроено.' }) };
      }
      return jsonResponse(true, { adminKey: adminKey === undefined ? 'test-admin-key' : adminKey });
    }

    if (target.includes('/api/navigation/status')) {
      const answer = typeof navigationStatus === 'function'
        ? await navigationStatus(target, opts)
        : navigationStatus;
      return jsonResponse(true, answer || {
        shipEntityId: '33720',
        currentGlyph: '⟨ship⟩',
        currentX: 0,
        currentY: 0,
        isInTransit: false,
        targetGlyph: null,
        targetX: null,
        targetY: null,
        speed: 42,
        maxSpeed: 42,
        speedUnit: 'ед./ч',
        speedIcon: 'speed',
        remainingDistance: '0',
        estimatedTicks: 0,
        currentTurn: 1
      });
    }

    if (target.includes('/api/scan/waves')) {
      const answer = typeof scanWaves === 'function' ? await scanWaves(target, opts) : scanWaves;
      return jsonResponse(true, answer || []);
    }

    if (target.includes('/api/version')) {
      const answer = typeof versionInfo === 'function' ? await versionInfo(target) : versionInfo;
      return jsonResponse(true, answer || {
        name: 'IZOTOPE',
        version: '0.0.42',
        commit: 'abcdef1234567890abcdef1234567890abcdef12',
        commitShort: 'abcdef1',
        assemblyVersion: '0.0.42.0'
      });
    }

    if (target.includes('/api/world/map')) {
      if (typeof worldMap === 'function') return jsonResponse(true, await worldMap(target, opts));
      return jsonResponse(true, worldMap || {
        defaultSpeed: 42,
        bounds: { minX: -1000, maxX: 1000, minY: -1000, maxY: 1000 },
        points: []
      });
    }

    const entity = /\/api\/world\/entity\/(\d+)$/.exec(target);
    if (entity) {
      const answer = typeof worldEntity === 'function'
        ? await worldEntity(Number(entity[1]))
        : worldEntity;
      if (answer && typeof answer.status === 'number' && answer.status >= 400) {
        return {
          ok: false,
          status: answer.status,
          json: async () => answer
        };
      }
      return jsonResponse(true, answer || {});
    }

    if (target.includes('/api/events')) {
      return jsonResponse(true, events || []);
    }

    if (target.includes('/api/auth/me')) {
      return authMe ? jsonResponse(true, authMe) : jsonResponse(false, { error: 'Unauthorized' });
    }

    if (target.includes('/api/ship/cargo')) {
      const answer = typeof shipCargo === 'function' ? await shipCargo(target, opts) : shipCargo;
      return jsonResponse(true, answer || { lines: [], capacity: '0', used: '0' });
    }

    if (target.includes('/api/ship/fuel')) {
      const answer = typeof shipFuel === 'function' ? await shipFuel(target, opts) : shipFuel;
      return jsonResponse(true, answer || {});
    }

    if (target.includes('/api/mechanics/objects') && method === 'GET') {
      const answer = typeof ownedObjects === 'function'
        ? await ownedObjects(target, opts)
        : ownedObjects;
      const error = statusError(answer);
      if (error) return error;
      return jsonResponse(true, answer || { objects: [] });
    }

    if (target.includes('/api/mechanics/mining/status') && method === 'GET') {
      const answer = typeof miningStatus === 'function'
        ? await miningStatus(target, opts)
        : miningStatus;
      const error = statusError(answer);
      if (error) return error;
      return jsonResponse(true, answer || { entityId: '', channels: [] });
    }

    if (target.includes('/api/mechanics/mining/settings')) {
      const answer = typeof miningSettings === 'function'
        ? await miningSettings(target, opts, body)
        : miningSettings;
      const error = statusError(answer);
      if (error) return error;
      return jsonResponse(true, answer || {
        entityId: body && body.entityId ? String(body.entityId) : '',
        enabled: !!(body && body.enabled),
        keys: []
      });
    }

    if (target.includes('/api/turns/clock')) {
      const answer = typeof serverClock === 'function' ? await serverClock(target) : serverClock;
      return jsonResponse(true, answer || {
        currentTurn: 0,
        autoTickEnabled: false,
        intervalSeconds: 3600,
        nextTickUtc: null
      });
    }

    if (target.includes('/api/mechanics/construction/plan')) {
      if (typeof constructionPlan === 'function') return jsonResponse(true, await constructionPlan(target));
      return jsonResponse(true, constructionPlan || {});
    }

    if (target.includes('/api/mechanics/construction/status')) {
      if (typeof constructionStatus === 'function') return jsonResponse(true, await constructionStatus(target));
      return jsonResponse(true, constructionStatus || { orders: [], queue: { used: 0, max: 3 } });
    }

    if (target.includes('/api/mechanics/construction/execute') && method === 'POST') {
      const answer = onConstructionExecute ? await onConstructionExecute(target, opts, method) : { applied: 1 };
      return jsonResponse(true, answer);
    }

    if (target.includes('/api/mechanics/craft/blueprints')) {
      const answer = typeof craftBlueprints === 'function'
        ? await craftBlueprints(target)
        : craftBlueprints;
      if (answer && typeof answer.status === 'number' && answer.status >= 400) {
        return { ok: false, status: answer.status, json: async () => answer };
      }
      return jsonResponse(true, answer || { blueprints: [] });
    }

    if (target.includes('/api/mechanics/craft/plan')) {
      const answer = typeof craftPlan === 'function'
        ? await craftPlan(target, body)
        : craftPlan;
      if (answer && typeof answer.status === 'number' && answer.status >= 400) {
        return { ok: false, status: answer.status, json: async () => answer };
      }
      return jsonResponse(true, answer || {});
    }

    if (target.includes('/api/mechanics/craft/status')) {
      const answer = typeof craftStatus === 'function'
        ? await craftStatus(target)
        : craftStatus;
      if (answer && typeof answer.status === 'number' && answer.status >= 400) {
        return { ok: false, status: answer.status, json: async () => answer };
      }
      return jsonResponse(true, answer || { mechanicKey: '', order: null });
    }

    if (target.includes('/api/mechanics/tank/execute') && method === 'POST') {
      const answer = onFuelPump ? await onFuelPump(target, opts, body) : { applied: 1 };
      if (answer && typeof answer.status === 'number' && answer.status >= 400) {
        const errBody = answer.body && typeof answer.body === 'object' ? answer.body : answer;
        return { ok: false, status: answer.status, json: async () => errBody };
      }
      return jsonResponse(true, answer || { applied: 1 });
    }

    if (/\/api\/mechanics\/craft\.[^/]+\/execute$/.test(target) && method === 'POST') {
      const answer = onCraftExecute ? await onCraftExecute(target, opts, method) : { applied: 1 };
      if (answer && typeof answer.status === 'number' && answer.status >= 400) {
        const body = answer.body && typeof answer.body === 'object' ? answer.body : answer;
        return { ok: false, status: answer.status, json: async () => body };
      }
      return jsonResponse(true, answer || { applied: 1 });
    }

    if (target.includes('/api/mechanics/ai/status') && method === 'GET') {
      const answer = typeof aiStatus === 'function' ? await aiStatus(target) : aiStatus;
      const error = statusError(answer);
      if (error) return error;
      return jsonResponse(true, answer || defaultAiStatus());
    }

    if (target.includes('/api/mechanics/ai/program')) {
      if (method === 'PUT') {
        const answer = typeof aiProgram === 'function'
          ? await aiProgram(target, opts, body)
          : aiProgram;
        const error = statusError(answer);
        if (error) return error;
        return jsonResponse(true, answer || defaultAiStatus());
      }
      if (method === 'DELETE') {
        const answer = typeof aiClear === 'function' ? await aiClear(target, opts) : aiClear;
        const error = statusError(answer);
        if (error) return error;
        return jsonResponse(true, answer || { entityId: '', cleared: true });
      }
      return jsonResponse(true, defaultAiStatus());
    }

    if (target.includes('/api/mechanics/ai/control') && method === 'POST') {
      const answer = typeof aiControl === 'function'
        ? await aiControl(target, opts, body)
        : aiControl;
      const error = statusError(answer);
      if (error) return error;
      return jsonResponse(true, answer || defaultAiStatus());
    }

    if (target.includes('/api/dev/mechanics/speed/calc')) {
      if (typeof speedCalc === 'function') return jsonResponse(true, await speedCalc(body));
      return jsonResponse(true, speedCalc || { speed: 0 });
    }

    if (target.includes('/api/dev/blueprints/preview')) {
      if (typeof preview === 'function') return jsonResponse(true, await preview(body));
      return jsonResponse(true, preview || {});
    }

    if (target.includes('/api/dev/trait-axes') && method === 'GET') {
      const axes = typeof traitAxes === 'function' ? await traitAxes(target) : traitAxes;
      return jsonResponse(true, axes || defaultTraitAxes());
    }

    // GET /api/dev/civilizations, GET /api/dev/civilizations/{id} → цивилизации
    // POST/PUT/DELETE /api/dev/civilizations → onCivilizationRequest (с опцией {status, body}).
    if (target.includes('/api/dev/civilizations')) {
      const single = /\/api\/dev\/civilizations\/([^/?]+)/.exec(target);
      if (method === 'GET') {
        const listAnswer = typeof civilizations === 'function'
          ? await civilizations(target, opts)
          : civilizations;
        const listError = statusError(listAnswer);
        if (listError) return listError;
        const items = Array.isArray(listAnswer)
          ? listAnswer
          : (listAnswer && Array.isArray(listAnswer.civilizations) ? listAnswer.civilizations : []);
        if (single) {
          const found = items.find((civ) => civ && civ.id === decodeURIComponent(single[1]));
          return found
            ? jsonResponse(true, found)
            : jsonResponse(false, { error: 'Цивилизация не найдена' });
        }
        if (Array.isArray(listAnswer)) return jsonResponse(true, { civilizations: listAnswer });
        if (listAnswer && typeof listAnswer === 'object') return jsonResponse(true, listAnswer);
        return jsonResponse(true, { civilizations: [] });
      }
      const answer = onCivilizationRequest
        ? await onCivilizationRequest(target, opts, method, body)
        : null;
      if (answer) {
        if (typeof answer.status === 'number' && answer.status >= 400) {
          const errBody = answer.body && typeof answer.body === 'object' ? answer.body : answer;
          return { ok: false, status: answer.status, json: async () => errBody };
        }
        if (answer.body && typeof answer.body === 'object' && !Array.isArray(answer.body)) {
          return jsonResponse(true, answer.body);
        }
        return jsonResponse(true, answer);
      }
      if (method === 'DELETE') return jsonResponse(true, { id: 'civ_n_deleted', deleted: true });
      const fallback = Object.assign({}, body || {}, {
        id: (body && body.id) || 'civ_n_saved',
        updatedAt: '2026-12-22T00:00:00.0000000+00:00'
      });
      return jsonResponse(true, fallback);
    }

    if (method === 'POST' || method === 'PUT' || method === 'DELETE') {
      const answer = onRequest ? await onRequest(target, opts, method) : null;
      if (answer) return jsonResponse(true, answer);
      if (method === 'DELETE') return jsonResponse(true, { id: 'x', deleted: true });
      if (target.includes('/api/dev/properties/seed-examples')) return jsonResponse(true, { seeded: 4 });
      if (target.includes('/api/dev/properties/clear-all')) return jsonResponse(true, { cleared: 2 });
      if (target.includes('/api/dev/blueprints')) {
        return jsonResponse(true, {
          blueprintId: (body && body.blueprintId) || 'bp_lab_saved_00000001',
          name: (body && body.name) || 'Сохранённый',
          category: (body && body.category) || 'Custom',
          nodes: (body && body.nodes) || [],
          properties: (body && body.properties) || []
        });
      }
      return jsonResponse(true, { id: 'prop_n_saved', draft: true, reader: '', substances: [] });
    }

    const samples = /\/api\/dev\/blueprints\/([^/?]+)\/samples/.exec(target);
    if (samples) {
      if (typeof blueprintSamples === 'function') return jsonResponse(true, await blueprintSamples(target));
      return jsonResponse(true, blueprintSamples || { samples: [] });
    }

    const detail = /\/api\/dev\/blueprints\/([^/?]+)$/.exec(target);
    if (detail) {
      const id = decodeURIComponent(detail[1]);
      const found = (blueprintDetails || {})[id];
      return found ? jsonResponse(true, found) : jsonResponse(false, { error: 'Лабораторный чертёж не найден' });
    }
    if (target.includes('/api/dev/blueprints')) {
      return jsonResponse(true, blueprints || []);
    }
    if (/\/api\/blueprints(?:\?|$)/.test(target)) {
      return jsonResponse(true, catalog || []);
    }
    if (target.includes('/api/dev/properties')) {
      return jsonResponse(true, { properties });
    }
    if (target.includes('/api/dev/consumers')) {
      return jsonResponse(true, mechanics || []);
    }
    if (target.includes('/api/dev/mechanics')) {
      return jsonResponse(true, mechanics || []);
    }
    if (target.includes('/api/dev/materials') || target.includes('/api/dev/blueprint-materials')) {
      return jsonResponse(true, materials);
    }

    return jsonResponse(true, {});
  };
}

// Скрипты страницы подключаются так же, как в проде: по порядку тегов <script>.
// Внешние URL не тянем, инлайновые выполняем как есть.
// `runScripts: 'dangerously'` нужен, чтобы работали инлайновые onclick/onchange
// в разметке — иначе тест не сможет нажать настоящую кнопку страницы.
function scriptsOf(html) {
  const scripts = [];
  const pattern = /<script\b([^>]*)>([\s\S]*?)<\/script>/gi;
  let match;
  while ((match = pattern.exec(html)) !== null) {
    const attrs = match[1] || '';
    const srcMatch = /\bsrc\s*=\s*["']([^"']+)["']/i.exec(attrs);
    if (srcMatch) {
      scripts.push({ src: srcMatch[1] });
    } else {
      scripts.push({ code: match[2] || '' });
    }
  }
  return scripts;
}

// Поднимает страницу лаборатории и ждёт, пока отработает её стартовый `load()`.
async function createLab(options = {}) {
  const {
    pageFile = 'property-lab.html',
    properties = [],
    mechanics = [],
    materials = [],
    blueprints = [],
    blueprintDetails = {},
    preview = null,
    onRequest = null,
    apiKey = '',
    authMe = null,
    catalog = [],
    constructionPlan = null,
    constructionStatus = null,
    onConstructionExecute = null,
    craftBlueprints = null,
    craftPlan = null,
    craftStatus = null,
    onCraftExecute = null,
    onFuelPump = null,
    aiStatus = null,
    aiProgram = null,
    aiControl = null,
    aiClear = null,
    ownedObjects = null,
    miningStatus = null,
    miningSettings = null,
    shipCargo = null,
    shipFuel = null,
    serverClock = null,
    speedCalc = null,
    events = [],
    blueprintSamples = null,
    worldMap = null,
    worldEntity = null,
    traitAxes = null,
    versionInfo = null,
    adminKey = 'test-admin-key',
    adminKeyError = false,
    navigationStatus = null,
    scanWaves = null,
    civilizations = [],
    onCivilizationRequest = null,
    // jsdom не реализует canvas: страница с getContext('2d') падает без заглушки.
    beforeScripts = null,
    // jsdom не реализует confirm(): по умолчанию соглашаемся, а тест может отказать.
    confirmResult = true,
    // Необязательная query-строка страницы (например '?embed=1'); можно задать и в pageFile.
    query = '',
    settleMs = 300
  } = options;

  const rawFile = String(pageFile);
  const qIndex = rawFile.indexOf('?');
  const pagePath = qIndex >= 0 ? rawFile.slice(0, qIndex) : rawFile;
  const pageSearch = qIndex >= 0 ? rawFile.slice(qIndex) : '';
  const html = fs.readFileSync(path.join(WWWROOT, pagePath), 'utf8');

  const dom = new JSDOM(html, {
    runScripts: 'dangerously',
    url: 'http://localhost:5180/' + pagePath + (query || pageSearch)
  });

  const { window } = dom;
  installCrypto(window);
  if (apiKey) window.localStorage.setItem('izo_api_key', apiKey);
  installFetch(window, {
    properties, mechanics, materials, blueprints, blueprintDetails, preview, onRequest,
    authMe, catalog, constructionPlan, constructionStatus, onConstructionExecute, speedCalc, events,
    craftBlueprints, craftPlan, craftStatus, onCraftExecute, onFuelPump,
    aiStatus, aiProgram, aiControl, aiClear,
    ownedObjects, miningStatus, miningSettings,
    shipCargo, shipFuel, serverClock,
    blueprintSamples, worldMap, worldEntity, traitAxes, versionInfo,
    adminKey, adminKeyError, navigationStatus, scanWaves,
    civilizations, onCivilizationRequest
  });
  window.confirm = () => confirmResult;
  if (beforeScripts) beforeScripts(window);

  for (const script of scriptsOf(html)) {
    if (script.code !== undefined) {
      window.eval(script.code);
      continue;
    }
    // Оставляем только локальные файлы страницы.
    const clean = script.src.split('?')[0];
    if (!clean.startsWith('/')) continue;
    const file = path.join(WWWROOT, clean);
    if (!fs.existsSync(file)) continue;
    window.eval(fs.readFileSync(file, 'utf8'));
  }

  // load() асинхронный, а тест — нет: даём промисам страницы завершиться.
  await new Promise((resolve) => setTimeout(resolve, settleMs));

  return { dom, window, document: window.document };
}

module.exports = { createLab, disableRandomUUID, WWWROOT, TEST_UUID };
