// A low temple-gong strike synthesized with Web Audio: no sound files shipped.
type Ctor = typeof AudioContext;

export function gong(kind: 'wake' | 'sleep') {
  const Ctx: Ctor | undefined = window.AudioContext ?? (window as unknown as { webkitAudioContext?: Ctor }).webkitAudioContext;
  if (!Ctx) return;
  try {
    const ctx = new Ctx();
    const now = ctx.currentTime;
    const master = ctx.createGain();
    master.gain.value = 0.3;
    master.connect(ctx.destination);

    // body: 55 Hz fundamental with inharmonic partials, pitch settles after the strike
    const env = ctx.createGain();
    env.gain.setValueAtTime(0.0001, now);
    env.gain.exponentialRampToValueAtTime(1, now + 0.012);
    env.gain.exponentialRampToValueAtTime(0.0001, now + 1.2);
    env.connect(master);
    const base = kind === 'wake' ? 55 : 41.2;
    for (const [mult, level] of [[1, 1], [2.01, 0.35], [3.98, 0.12]] as const) {
      const osc = ctx.createOscillator();
      osc.type = 'sine';
      osc.frequency.setValueAtTime(base * mult * 1.04, now);
      osc.frequency.exponentialRampToValueAtTime(base * mult, now + 0.25);
      const g = ctx.createGain();
      g.gain.value = level;
      osc.connect(g).connect(env);
      osc.start(now);
      osc.stop(now + 1.25);
    }

    // mallet: a short burst of low-passed noise
    const len = Math.floor(ctx.sampleRate * 0.25);
    const buffer = ctx.createBuffer(1, len, ctx.sampleRate);
    const data = buffer.getChannelData(0);
    for (let i = 0; i < len; i++) data[i] = (Math.random() * 2 - 1) * (1 - i / len) ** 3;
    const noise = ctx.createBufferSource();
    noise.buffer = buffer;
    const lowpass = ctx.createBiquadFilter();
    lowpass.type = 'lowpass';
    lowpass.frequency.value = 900;
    const ng = ctx.createGain();
    ng.gain.value = 0.45;
    noise.connect(lowpass).connect(ng).connect(master);
    noise.start(now);

    window.setTimeout(() => void ctx.close(), 1500);
  } catch {
    // no audio device: the demon wakes silently
  }
}
