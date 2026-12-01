// Usage: node tests/compare-satellite-actions.mjs <Satellite livemap.js> <raid.rec.gz> [...]
import { readFileSync, writeFileSync, mkdtempSync, rmSync } from 'node:fs';
import { gunzipSync } from 'node:zlib';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { runInNewContext } from 'node:vm';
import { execFileSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const [mapFile, ...raids] = process.argv.slice(2);
if (!mapFile || !raids.length) throw Error('Provide livemap.js and at least one .rec.gz archive');
const source = readFileSync(mapFile, 'utf8');
function definition(name, kind) {
  const pattern = kind === 'function'
    ? new RegExp('^  function ' + name + '\\([^]*?^  }', 'm')
    : new RegExp('^  const ' + name + ' = [^]*?;(?=\\r?$)', 'm');
  const match = pattern.exec(source);
  if (!match) throw Error('Satellite renderer definition missing: ' + name);
  return match[0];
}
const constants = ['SAIN_LAYERS', 'COMET_MOVES', 'words', 'squadOver', 'SAMPLED_SAIN_ACTIONS'];
const functions = ['cometMove', 'squadPart', 'brainOf', 'tacticWord', 'currentAction',
  'orbitGoalName', 'squadHunt', 'mapContext', 'movementContext', 'extractReason', 'isFullLootSweep'];
const renderer = { T: s => s, gameLayer: s => s, replay: null, list: x => x || [], orbitMain: null };
// Exercise the live renderer with the recorded marker, without the browser or a replay event overlay.
const render = runInNewContext([
  ...constants.map(n => definition(n, 'const')),
  ...functions.map(n => definition(n, 'function')),
  'let huntSnapshot; const huntsByMember = new Map();',
  'const modOn = name => activeMods.includes(name);',
  `(m) => {
    const b = brainOf(m), q = m.sq;
    const top = !m.gh && q?.a && modOn('COMET') && !squadOver(q) && !['declined','interrupted'].includes(q.u) ? tacticWord(q) : '';
    const action = b && b.by !== 'EFT' ? currentAction(m, b, true) : '';
    const context = b ? mapContext(m, b) : '';
    const clip = (s, n) => s && s.length > n ? s.slice(0, n - 1) + '…' : s || '';
    return [top, clip(action, 30), context === action ? '' : clip(context, 40)];
  }`
].join('\n'), renderer);
const samples = new Map();
let total = 0;
for (const path of raids) {
  renderer.orbitMain = null;
  const memberGoals = new Map();
  for (const line of gunzipSync(readFileSync(path)).toString().split('\n')) {
    if (!line.trim()) continue;
    const frame = JSON.parse(line.slice(line.indexOf('\t') + 1));
    if (frame.t !== 'full') continue;
    renderer.activeMods = frame.brains || [];
    for (const e of frame.ev || []) {
      if (e.k !== 'orbit.main') continue;
      renderer.orbitMain = e;
      memberGoals.clear();
      for (const s of e.d.s || []) {
        const goals = (s.MainObjectives || []).filter(g => g.Type === 'Kills').map(g => ({
          Type: g.Type, CampState: g.CampState || '', Completed: !!g.Completed,
          KillAmbush: !!g.KillAmbush, KillsRoamStartedAt: g.KillsRoamStartedAt > 0 ? 1 : 0
        }));
        for (const id of s.MemberProfileIds || []) memberGoals.set(id, goals);
      }
    }
    for (const m of frame.markers || []) {
      if (!m.pid || !m.dyn || !(m.ly || m.gh || m.ob || m.sq)) continue;
      const q = m.sq;
      const sample = { Marker: { Layer: m.ly, Decision: m.dc, Tactic: m.cm, Objective: m.ob,
        ObjectiveBy: m.os, Ghost: !!m.gh, Leaving: m.xr, Squad: q ? {
          Applied: !!q.a, Feature: q.f, Role: q.r, Sub: q.u, State: q.s, AssaultReason: q.why } : null },
        Mods: renderer.activeMods, Goals: memberGoals.get(m.pid) || [], Expected: render(m) };
      samples.set(JSON.stringify(sample), sample);
      total++;
    }
  }
}
if (!total) throw Error('No recorded bot samples found');
const dir = mkdtempSync(join(tmpdir(), 'horizon-satellite-'));
try {
  const file = join(dir, 'samples.json');
  writeFileSync(file, JSON.stringify([...samples.values()]));
  execFileSync('dotnet', ['run', '--project', fileURLToPath(new URL('./CameraHarness', import.meta.url)),
    '-c', 'Release', '--', '--satellite-samples', file], { stdio: 'inherit' });
  console.log(`Matched ${total} bot samples in ${raids.length} recorded raids.`);
} finally {
  rmSync(dir, { recursive: true, force: true });
}
