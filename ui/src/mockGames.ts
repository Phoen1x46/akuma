// Fake game sessions for the mock bridge: 9 sessions, every rank, 4 games.
import type { Culprit, Dip, Rank, SessionHeader, SessionRecord } from './bridge';

type Seed = [game: string, exe: string, daysAgo: number, time: string, minutes: number,
  avgFps: number, low1Fps: number, smoothness: number, causes: string[]];

const SEEDS: Seed[] = [
  ['Dota 2', 'dota2.exe', 0, '18:36', 74, 158, 121, 96, []],
  ['Cyberpunk 2077', 'Cyberpunk2077.exe', 1, '21:10', 52, 71, 49, 81, ['gpu']],
  ['Counter-Strike 2', 'cs2.exe', 1, '16:02', 38, 287, 140, 77, ['cpu', 'background']],
  ['Fortnite', 'FortniteClient-Win64-Shipping.exe', 2, '20:45', 95, 143, 62, 64, ['disk', 'gpu-thermal', 'disk']],
  ['Dota 2', 'dota2.exe', 3, '19:30', 61, 149, 71, 52, ['background', 'cpu', 'ram', 'background']],
  ['Cyberpunk 2077', 'Cyberpunk2077.exe', 4, '22:15', 27, 58, 19, 31, ['gpu-thermal', 'gpu-thermal', 'gpu-power', 'gpu', 'unknown']],
  ['Counter-Strike 2', 'cs2.exe', 5, '17:40', 44, 301, 221, 92, ['unknown']],
  ['Fortnite', 'FortniteClient-Win64-Shipping.exe', 6, '20:05', 83, 162, 98, 68, ['gpu-power', 'disk']],
  ['Fortnite', 'FortniteClient.exe', 9, '19:12', 71, 121, 44, 47, ['gpu-thermal', 'cpu', 'unknown']],
];

function rank(smoothness: number): Rank {
  return smoothness >= 90 ? 'S' : smoothness >= 75 ? 'A' : smoothness >= 60 ? 'B' : smoothness >= 40 ? 'C' : 'D';
}

/** Deterministic noise so screenshots and tests stay the same. */
function rng(seed: number) {
  return () => {
    seed = (seed + 0x6d2b79f5) | 0;
    let t = Math.imul(seed ^ (seed >>> 15), 1 | seed);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

const pad = (n: number) => String(n).padStart(2, '0');

function make(seed: Seed, index: number): SessionRecord {
  const [game, exe, daysAgo, time, minutes, avg, low1, smoothness, causes] = seed;
  const [h, m] = time.split(':').map(Number);
  const start = new Date(2026, 11, 8 - daysAgo, h, m);
  const seconds = minutes * 60;
  const stepS = Math.ceil(seconds / 600);
  const points = Math.ceil(seconds / stepS);
  const r = rng(index * 7919 + minutes);

  const dips: Dip[] = causes.map((cause, i) => {
    const atS = Math.round(((i + 1) / (causes.length + 1)) * seconds + r() * 60);
    const toFps = Math.round(low1 * (0.35 + r() * 0.3));
    return {
      atS, seconds: Math.round(4 + r() * 20), fromFps: Math.round(avg * (0.95 + r() * 0.1)), toFps, cause,
      culprit: cause === 'background' ? (i % 2 ? 'Discord' : 'chrome') : null,
    };
  });

  const fps: (number | null)[] = [];
  const worstMs: (number | null)[] = [];
  const cpu: (number | null)[] = [];
  const gpu: (number | null)[] = [];
  const gpuTemp: (number | null)[] = [];
  const pause = index % 3 === 1 ? [Math.floor(points * 0.62), Math.floor(points * 0.66)] : [-1, -1]; // alt-tab
  for (let p = 0; p < points; p++) {
    const t = p * stepS;
    if (p >= pause[0] && p < pause[1]) {
      fps.push(null); worstMs.push(null); cpu.push(12 + r() * 6); gpu.push(4 + r() * 4); gpuTemp.push(48 + r() * 3);
      continue;
    }
    const dip = dips.find(d => t >= d.atS - stepS && t <= d.atS + d.seconds);
    const value = dip ? dip.toFps + r() * 10 : avg * (0.9 + 0.12 * Math.sin(p / 9) + r() * 0.06);
    fps.push(Math.round(value * 10) / 10);
    worstMs.push(Math.round((1000 / Math.max(10, value)) * (1.4 + r() * (dip ? 3 : 0.8)) * 10) / 10);
    cpu.push(Math.round(35 + 20 * Math.sin(p / 17) + r() * 15));
    gpu.push(Math.round(Math.min(99, 70 + 20 * Math.sin(p / 13) + r() * 10)));
    gpuTemp.push(Math.round(62 + 10 * (p / points) + (dip?.cause === 'gpu-thermal' ? 15 : 0) + r() * 3));
  }

  const stuttersPerMin = Math.round(Math.max(0, (100 - smoothness) / 6) * 10) / 10;
  const cpuBoundPct = exe === 'cs2.exe' ? 64 : 18;
  const counts = new Map<string, number>();
  causes.forEach(c => counts.set(c, (counts.get(c) ?? 0) + 1));
  const advice = [...counts.entries()].sort((a, b) => b[1] - a[1]).slice(0, 3).map(([c]) => c);
  if (stuttersPerMin >= 5) advice.push('stutters');
  if (cpuBoundPct >= 60) advice.push('cpu-bound');

  const culprits: Culprit[] = causes.includes('background')
    ? [{ name: 'chrome', avgCpuPct: 9.4, peakCpuPct: 31, protected: false },
       { name: 'Discord', avgCpuPct: 3.2, peakCpuPct: 17.5, protected: false },
       { name: 'MsMpEng', avgCpuPct: 2.8, peakCpuPct: 14, protected: false, system: true },
       { name: 'AmneziaVPN', avgCpuPct: 2.1, peakCpuPct: 6.3, protected: true }]
    : [];

  const stamp = `${start.getFullYear()}${pad(start.getMonth() + 1)}${pad(start.getDate())}-${pad(h)}${pad(m)}00`;
  return {
    id: `${stamp}-${exe.replace(/\.exe$/, '').toLowerCase().replace(/[^a-z0-9]/g, '')}`,
    game, exe, start: start.toISOString(), end: new Date(start.getTime() + seconds * 1000).toISOString(),
    source: 'akuma',
    summary: {
      frames: Math.round(seconds * avg), seconds, avgFps: avg, low1Fps: low1, low01Fps: Math.round(low1 * 0.72),
      medianMs: Math.round((1000 / avg) * 10) / 10, p99Ms: Math.round((1000 / low1) * 10) / 10,
      stutters: Math.round(stuttersPerMin * minutes), stuttersPerMin, smoothness, rank: rank(smoothness),
      gpuBoundPct: 100 - cpuBoundPct - 12, cpuBoundPct,
    },
    fps, worstMs: worstMs, stepS, cpu, gpu, gpuTemp, dips, culprits, advice,
    gpuName: 'NVIDIA GeForce RTX 3070 Ti',
  };
}

let sessions: SessionRecord[] | null = null;

export function mockSessions(empty: boolean): SessionRecord[] {
  sessions ??= empty ? [] : SEEDS.map((s, i) => make(s, i));
  return sessions;
}

export function header(r: SessionRecord): SessionHeader {
  const s = r.summary;
  return { id: r.id, game: r.game, start: r.start, seconds: s.seconds, avgFps: s.avgFps, low1Fps: s.low1Fps,
    smoothness: s.smoothness, rank: s.rank, source: r.source };
}
