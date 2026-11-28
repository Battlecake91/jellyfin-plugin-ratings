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
  for (const type of ['Movie', 'Episode', 'Series', 'Season', 'Audio', 'MusicAlbum', 'MusicArtist', 'MusicVideo', 'Video', 'Book', 'AudioBook', 'Photo', 'PhotoAlbum', 'BoxSet', 'Trailer', 'LiveTvProgram']) {
    ({ page, plugin } = reset()); item.Type = type;
    await method.call(plugin, 'movie');
    assert(page.button, 'missing quality button for ' + type);
    page.button.click(); assert.deepEqual(opens, [['movie', 'Synthetic']]);
  }
  for (const type of ['Folder', 'CollectionFolder', 'UserView', 'AggregateFolder', 'UserRootFolder', 'BasePluginFolder', 'PlaylistsFolder', 'ManualPlaylistsFolder', undefined]) {
    ({ page, plugin } = reset()); item.Type = type;
    await method.call(plugin, 'movie'); assert.equal(page.button, null, 'unexpected entry for ' + type);
  }
  ({ page, plugin } = reset()); const pending = method.call(plugin, 'movie'); current = 'other'; await pending; assert.equal(page.button, null);
  ({ page, plugin } = reset()); await method.call(plugin, 'movie'); user = 'other'; page.button.click(); assert.equal(opens.length, 0);
  console.log('PASS quality detail entry');
})().catch(error => { console.error(error); process.exitCode = 1; });

// Quality notices share the existing request notification mechanism and are user/server scoped.
const noticeStart = source.indexOf('        announceNewQualityRequests: function');
const noticeEnd = source.indexOf('        openQualityRequestById: function', noticeStart);
const noticeMethod = vm.runInNewContext('({' + source.slice(noticeStart, noticeEnd) + '})', { ApiClient: { getCurrentUserId: () => user, serverAddress: () => 'http://test' } }).announceNewQualityRequests;
{
  const storage = new Map(); const notices = []; const opened = [];
  const plugin = { _readAnnounced: k => storage.get(k) || null, _writeAnnounced: (k, ids) => storage.set(k, ids), t: k => k === 'requestNotifyNewBy' ? 'By {user}' : k, showRequestNotification: n => notices.push(n), openQualityRequestById: id => opened.push(id) };
  const previousUser = user; user = 'admin'; noticeMethod.call(plugin, []);
  const report = { id: 'report', status: 'open', itemName: 'Movie', username: 'viewer' };
  noticeMethod.call(plugin, [report]); noticeMethod.call(plugin, [report]);
  assert.equal(notices.length, 1); assert.equal(notices[0].title, 'Movie'); assert.equal(notices[0].detail, 'By viewer');
  notices[0].onClick(); assert.deepEqual(opened, ['report']);
  user = 'other'; notices[0].onClick(); assert.equal(opened.length, 1);
  noticeMethod.call(plugin, [report]); assert.equal(notices.length, 1);
  user = previousUser;
  console.log('PASS quality notifications');
}

// Visible pages must update even without keyboard focus; hidden and signed-out pages must not.
{
  const start = source.indexOf('        isPollingActive: function');
  const end = source.indexOf('        startForegroundPoll: function', start);
  assert(start >= 0 && end > start);
  const doc = { hidden: false, hasFocus: () => false };
  const client = { getCurrentUserId: () => 'admin' };
  const win = { ApiClient: client };
  const active = vm.runInNewContext('({' + source.slice(start, end) + '})', { document: doc, window: win, ApiClient: client }).isPollingActive;
  assert.equal(active(), true);
  doc.hidden = true; assert.equal(active(), false);
  doc.hidden = false; client.getCurrentUserId = () => null; assert.equal(active(), false);
  win.ApiClient = null; assert.equal(active(), false);
  console.log('PASS polling visibility gate');
}
