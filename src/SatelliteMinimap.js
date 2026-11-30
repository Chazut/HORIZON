// Runs only inside SatelliteOverlay's minimap. Keep Satellite's marker filters, tiles,
// floor logic and zoom. Substitute the viewpoint in the local copy of its live feed.
(() => {
  'use strict';
  const config = window.SatelliteOverlay;
  const kit = window.SatelliteOverlayKit;
  if (config?.mode !== 'mini' || !kit?.overlay || !window.EventSource) return;

  const markerId = -2147483647;
  const session = config.prefs?.player?.sid;
  const localEvents = new WeakSet();
  let pose = null, stream = null, sid = null, original = null;
  const style = document.createElement('style');
  document.head.appendChild(style);

  function setPosition(css) {
    if (style.textContent === css) return;
    style.textContent = css;
    const stage = document.getElementById('stage');
    if (stage) kit.overlay.setShape([stage]);
  }

  function pointOfView(data) {
    const marker = { id: markerId, c: 'Main Player', t: 'HORIZON', p: pose.me.slice(0, 3), r: pose.me[3], dyn: 1 };
    return { ...data, t: 'full', raid: true, loc: data.raid && data.loc || pose.loc, me: pose.me,
      markers: [...(data.raid ? data.markers || [] : []).filter(m => m.c !== 'Main Player'), marker] };
  }

  function deliver(data) {
    if (!stream || !sid) return;
    const e = new MessageEvent('message', { data: JSON.stringify({ sid, age: 0, d: data }) });
    localEvents.add(e);
    stream.dispatchEvent(e);
  }

  // Subscribe before Satellite assigns onmessage. Its named events (loot, quests,
  // maps, games) and its original stream/reconnection behavior are left alone.
  window.EventSource = class extends window.EventSource {
    constructor(url, options) {
      super(url, options);
      const endpoint = new URL(url, document.baseURI);
      if (!endpoint.pathname.endsWith('/api/stream')) return;
      stream = this;
      sid = session || endpoint.searchParams.get('session');
      original = null;
      this.addEventListener('message', e => {
        if (!pose || this !== stream || localEvents.has(e)) return;
        let packet;
        try { packet = JSON.parse(e.data); } catch { return; }
        const d = packet?.d;
        if (!d || packet.sid !== sid || !sid || packet.age > 5000) return;
        if (d.t === 'idle' && d.raid && original?.raid && d.loc === original.loc) return;
        if (d.t === 'full' || d.t === 'idle') {
          // A native idle only changes raid status. On restore clear our synthetic
          // marker if there was no native full frame to put back.
          if (d.t === 'idle') original = { ...d, t: 'full', markers: [] };
          else original = d;
          packet.d = pointOfView(d);
        } else if (d.t === 'fast' && original) {
          packet.d = { ...d, me: pose.me, m: [...(d.m || []), [markerId, ...pose.me]] };
        } else return;
        Object.defineProperty(e, 'data', { value: JSON.stringify(packet) });
      });
    }
  };

  kit.on('horizon.camera', payload => {
    if (!payload) {
      pose = null;
      setPosition('');
      if (original) deliver(original);
      original = null;
      return;
    }
    const fields = payload.split('|');
    const nums = fields.slice(0, 6).map(Number);
    if (fields.length !== 7 || !nums.every(Number.isFinite) || !fields[6]) return;
    pose = { me: nums.slice(0, 4), loc: fields[6] };
    const dpi = window.devicePixelRatio || 1;
    setPosition('html body #stage{left:' + nums[4] / dpi + 'px!important;top:' + nums[5] / dpi +
      'px!important;right:auto!important;bottom:auto!important}');
    if (original) deliver({ t: 'fast', own: 1, me: pose.me, m: [[markerId, ...pose.me]] });
  });
})();
