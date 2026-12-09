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

function jsonResponse(ok, body) {
  return {
    ok,
    status: ok ? 200 : 400,
    json: async () => body
  };
}

// Моки запросов страницы:
//   GET    /api/dev/properties → { properties }
//   GET    /api/dev/materials  → materials
//   POST/PUT/DELETE            → onRequest(url, opts, method), ответ с id
function installFetch(window, { properties, materials, onRequest }) {
  window.fetch = async (url, opts) => {
    const target = String(url);
    const method = (opts && opts.method) || 'GET';

    if (method === 'POST' || method === 'PUT' || method === 'DELETE') {
      const answer = onRequest ? await onRequest(target, opts, method) : null;
      if (answer) return jsonResponse(true, answer);
      if (method === 'DELETE') return jsonResponse(true, { id: 'x', deleted: true });
      return jsonResponse(true, { id: 'prop_n_saved', draft: true, builtIn: false });
    }

    if (target.includes('/api/dev/properties')) {
      return jsonResponse(true, { properties });
    }
    if (target.includes('/api/dev/materials')) {
      return jsonResponse(true, materials);
    }

    return jsonResponse(true, {});
  };
}

// Поднимает страницу лаборатории и ждёт, пока отработает её стартовый `load()`.
async function createLab(options = {}) {
  const {
    pageFile = 'property-lab.html',
    scriptFile = 'property-lab.js',
    properties = [],
    materials = [],
    onRequest = null,
    // jsdom не реализует confirm(): по умолчанию соглашаемся, а тест может отказать.
    confirmResult = true,
    settleMs = 300
  } = options;

  const html = fs.readFileSync(path.join(WWWROOT, pageFile), 'utf8');
  const script = fs.readFileSync(path.join(WWWROOT, scriptFile), 'utf8');

  const dom = new JSDOM(html, {
    runScripts: 'outside-only',
    url: 'http://localhost:5180/' + pageFile
  });

  const { window } = dom;
  installCrypto(window);
  installFetch(window, { properties, materials, onRequest });
  window.confirm = () => confirmResult;

  window.eval(script);

  window.eval(script);

  // load() асинхронный, а тест — нет: даём промисам страницы завершиться.
  await new Promise((resolve) => setTimeout(resolve, settleMs));

  return { dom, window, document: window.document };
}

module.exports = { createLab, WWWROOT, TEST_UUID };
