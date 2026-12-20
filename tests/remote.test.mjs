import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import test from 'node:test';
import { setImmediate as flush } from 'node:timers/promises';
import { runInNewContext } from 'node:vm';

const html = readFileSync(new URL('../windows/Remote.html', import.meta.url), 'utf8');
const [, script] = html.match(/<script>([\s\S]*?)<\/script>/);
const state = {
  online: true, mode: '2021', id: 1, level: 42, color: '#ff00aa',
  effects: ['Color', '2021', 'Aurora'],
};

// Run the shipped script with an in-memory DOM and manually completed requests.
// Keeping a request open lets the tests exercise the queue without real timers.
function openRemote(lang = 'en', hash = '') {
  const fields = {};
  for (const [tag, id] of html.matchAll(/<[^>]*?\bid="([^"]+)"[^>]*>/g)) {
    fields[id] = {
      hidden: /\bhidden\b/.test(tag), children: [],
      append(child) { this.children.push(child); },
    };
  }
  const requests = [];
  const timers = new Map();
  let nextId = 0;
  const location = { hash };
  runInNewContext(script, {
    document: {
      documentElement: { lang },
      getElementById: id => fields[id],
      createElement: () => ({}),
    },
    location,
    history: {
      replaceState(_, title, path) {
        assert.equal(path, '/');
        location.hash = '';
      },
    },
    fetch: (url, options) => new Promise(resolve => {
      requests.push({ url, ...options, resolve });
    }),
    setTimeout(callback) {
      timers.set(++nextId, callback);
      return nextId;
    },
    clearTimeout: id => timers.delete(id),
  }, { filename: 'Remote.html' });

  return {
    fields, requests, location,
    submit(pin) {
      fields.code.value = pin;
      fields.pair.onsubmit({ preventDefault() {} });
    },
    drag(...values) {
      for (const value of values) {
        fields.bright.value = String(value);
        fields.bright.oninput({ target: fields.bright });
      }
      assert.equal(timers.size, 1);
      for (const callback of timers.values()) callback();
      timers.clear();
    },
    async reply(data = state, ok = true) {
      requests.at(-1).resolve({ ok, json: async () => data });
      await flush();
    },
  };
}

test('manual pairing stays idle until submit and loads the PC state', async () => {
  const ui = openRemote();
  const { fields, requests } = ui;
  assert.equal(requests.length, 0);
  assert.equal(fields.remote.hidden, true);
  assert.equal(fields.join.textContent, 'Connect');
  ui.submit('0012345678');
  assert.equal(requests.length, 1);
  const req = requests[0];
  assert.equal(req.url, '/control');
  assert.equal(req.method, 'POST');
  assert.equal(req.headers['X-Luma'], '0012345678');
  assert.equal(req.body, 'hello');
  await ui.reply();
  assert.equal(fields.pair.hidden, true);
  assert.equal(fields.remote.hidden, false);
  assert.equal(fields.color.value, state.color);
  assert.equal(fields.pct.value, '42%');
  assert.deepEqual(fields.fx.children.map(b => b.textContent), state.effects);
  assert.equal(fields.fx.children[1].className, 'sel');
});

test('QR pairing clears the fragment and reports a disconnected strip in Russian', async () => {
  const ui = openRemote('ru', '#0123456789');
  assert.equal(ui.location.hash, '');
  assert.equal(ui.requests.length, 1);
  assert.equal(ui.requests[0].headers['X-Luma'], '0123456789');
  assert.equal(ui.requests[0].body, 'hello');
  await ui.reply({ ...state, online: false });
  assert.equal(ui.fields.status.textContent, 'Подключи ленту на ПК');
  assert.equal(ui.fields.on.textContent, 'Вкл');
});

test('power, RGB and effect commands are sent in order, one at a time', async () => {
  const ui = openRemote('en', '#0123456789');
  await ui.reply();
  const { fields, requests } = ui;
  fields.on.onclick();
  fields.color.onchange({ target: { value: '#97ff00' } });
  fields.fx.children[2].onclick();
  fields.off.onclick();
  for (const [index, body] of ['on', 'rgb=97ff00', 'fx=2', 'off'].entries()) {
    assert.equal(requests.length, index + 2);
    assert.equal(requests.at(-1).body, body);
    await ui.reply({ ...state, id: 2 });
  }
  assert.equal(fields.fx.children.length, state.effects.length);
  assert.equal(fields.fx.children[2].className, 'sel');
  assert.equal(fields.fx.children[1].className, '');
});

test('brightness drops stale values without moving changes across power commands', async () => {
  const ui = openRemote('en', '#0123456789');
  await ui.reply();
  ui.drag(5, 12, 20);
  ui.drag(30);
  ui.drag(40);
  ui.fields.off.onclick();
  ui.drag(60, 80);
  ui.drag(100);
  assert.equal(ui.fields.pct.value, '100%');
  assert.equal(ui.requests.length, 2);
  for (let i = 0; i < 4; i++) await ui.reply();
  assert.deepEqual(ui.requests.map(r => r.body),
    ['hello', 'level=20', 'level=40', 'off', 'level=100']);
});

test('rejected command clears pending actions before a new pairing', async () => {
  const ui = openRemote('en', '#0123456789');
  await ui.reply();
  ui.fields.off.onclick();
  ui.fields.on.onclick();
  await ui.reply(null, false);
  assert.equal(ui.fields.remote.hidden, true);
  assert.equal(ui.fields.pair.hidden, false);
  assert.equal(ui.requests.length, 2);
  ui.submit('1122334455');
  assert.equal(ui.requests.at(-1).headers['X-Luma'], '1122334455');
  await ui.reply();
  assert.deepEqual(ui.requests.map(r => r.body), ['hello', 'off', 'hello']);
  assert.equal(ui.fields.remote.hidden, false);
});
