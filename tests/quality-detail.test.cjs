// Exercise the actual detail entry method without a browser or network.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const source = fs.readFileSync('Web/ratings.js', 'utf8');
const start = source.indexOf('        injectQualityDetailButton: function');
const end = source.indexOf('        /** Comment dialog shown after picking a title. */', start);
assert(start >= 0 && end > start);
let user = 'viewer', current = 'movie', activePage, item, enabled, opens, calls;
const api = { getCurrentUserId: () => user, getItem: async () => { calls++; return item; } };
const document = { createElement: () => ({ style: {}, addEventListener(_, fn) { this.click = fn; } }) };
const method = vm.runInNewContext('({' + source.slice(start, end) + '})', { ApiClient: api, document }).injectQualityDetailButton;
function reset() {
  user = 'viewer'; current = 'movie'; enabled = true; item = { Type: 'Movie', Name: 'Synthetic' }; opens = []; calls = 0;
  const page = { button: null, querySelector(selector) { return selector === '.ratings-quality-detail-button' ? this.button : this; }, appendChild(button) { this.button = button; } };
  activePage = page;
  return { page, plugin: { getVisibleDetailPage: () => activePage, getConfig: async () => ({ EnableQualityRequests: enabled }), getItemIdFromUrl: () => current, t: key => key, openQualityDialog: (...args) => opens.push(args) } };
}
(async () => {
  let { page, plugin } = reset();
  await Promise.all([method.call(plugin, 'movie'), method.call(plugin, 'movie')]);
  assert(page.button); page.button.click(); assert.deepEqual(opens, [['movie', 'Synthetic']]);
  current = 'other'; page.button.click(); assert.equal(opens.length, 1);
  ({ page, plugin } = reset()); enabled = false; await method.call(plugin, 'movie'); assert.equal(calls, 0); assert.equal(page.button, null);
  ({ page, plugin } = reset()); item.Type = 'Folder'; await method.call(plugin, 'movie'); assert.equal(page.button, null);
  ({ page, plugin } = reset()); const pending = method.call(plugin, 'movie'); current = 'other'; await pending; assert.equal(page.button, null);
  ({ page, plugin } = reset()); await method.call(plugin, 'movie'); user = 'other'; page.button.click(); assert.equal(opens.length, 0);
  console.log('PASS quality detail entry');
})().catch(error => { console.error(error); process.exitCode = 1; });
