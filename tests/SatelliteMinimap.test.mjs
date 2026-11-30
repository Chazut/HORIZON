import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { runInNewContext } from 'node:vm';

const adapter = readFileSync(new URL('../src/SatelliteMinimap.js', import.meta.url), 'utf8');

test('only the minimap substitutes spectator frames and restores its native view', () => {
  const handlers = new Map(), frames = [];
  const style = { textContent: '' };
  const window = {
    SatelliteOverlay: { mode: 'panel', prefs: { player: { sid: 'local' } } },
    SatelliteOverlayKit: { overlay: { setShape() {} }, on: (key, fn) => handlers.set(key, fn) },
    EventSource: EventTarget, devicePixelRatio: 2
  };
  const document = { baseURI: 'http://localhost/satellite/', createElement: () => style,
    head: { appendChild() {} }, getElementById: () => ({}) };
  const run = () => runInNewContext(adapter, { window, document, MessageEvent, URL });
  run();
  assert.equal(handlers.size, 0);

  window.SatelliteOverlay.mode = 'mini';
  run();
  const stream = new window.EventSource('api/stream?session=local');
  stream.addEventListener('message', e => frames.push(JSON.parse(e.data)));
  const report = (d, sid = 'local') => stream.dispatchEvent(new MessageEvent('message', { data: JSON.stringify({ sid, d }) }));
  const camera = handlers.get('horizon.camera');
  const frame = { t: 'full', raid: true, loc: 'bigmap', me: [1, 2, 3, 4], markers: [
    { id: 1, c: 'Main Player', p: [1, 2, 3] }, { id: 2, c: 'Friendly Player', p: [3, 4, 5] }
  ] };
  report(frame);
  assert.deepEqual(frames.at(-1).d, frame);
  camera('10|20|30|45|100|60|bigmap');
  camera('');
  assert.equal(frames.length, 1, 'stopping before a full report leaves the raid intact');
  camera('10|20|30|45|100|60|bigmap');
  report(frame, 'another-client');
  assert.deepEqual(frames.at(-1).d, frame);
  report(frame);
  const display = frames.at(-1).d;
  assert.deepEqual(display.me, [10, 20, 30, 45]);
  assert.deepEqual(display.markers[0], frame.markers[1]);
  assert.equal(display.markers[1].c, 'Main Player');
  assert.match(style.textContent, /left:50px.*top:30px/);
  camera('22|33|44|55|100|60|bigmap');
  assert.deepEqual(frames.at(-1).d.m[0], [display.markers[1].id, 22, 33, 44, 55]);
  camera('');
  assert.deepEqual(frames.at(-1).d, frame);
  assert.equal(style.textContent, '');
  camera('10|20|30|45|100|60|bigmap');
  report({ t: 'idle', raid: false });
  assert.equal(frames.at(-1).d.loc, 'bigmap');
  assert.equal(frames.at(-1).d.markers.length, 1);
  camera('');
  assert.equal(frames.at(-1).d.raid, false);
  assert.deepEqual(frames.at(-1).d.markers, []);
});
