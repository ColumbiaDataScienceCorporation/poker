// Web Audio API sound system — no audio files needed
let ctx: AudioContext | null = null;
let muted = false;

function getCtx(): AudioContext {
  if (!ctx) ctx = new AudioContext();
  if (ctx.state === 'suspended') ctx.resume();
  return ctx;
}

function playTone(freq: number, duration: number, type: OscillatorType = 'sine', volume = 0.3) {
  if (muted) return;
  try {
    const ac   = getCtx();
    const osc  = ac.createOscillator();
    const gain = ac.createGain();
    osc.connect(gain); gain.connect(ac.destination);
    osc.type = type;
    osc.frequency.setValueAtTime(freq, ac.currentTime);
    osc.frequency.exponentialRampToValueAtTime(freq * 0.5, ac.currentTime + duration);
    gain.gain.setValueAtTime(volume, ac.currentTime);
    gain.gain.exponentialRampToValueAtTime(0.001, ac.currentTime + duration);
    osc.start(ac.currentTime);
    osc.stop(ac.currentTime + duration);
  } catch { /* ignore */ }
}

export function playCardDeal() {
  // Soft swish — white noise burst
  if (muted) return;
  try {
    const ac     = getCtx();
    const buf    = ac.createBuffer(1, ac.sampleRate * 0.08, ac.sampleRate);
    const data   = buf.getChannelData(0);
    for (let i = 0; i < data.length; i++) data[i] = (Math.random() * 2 - 1) * (1 - i / data.length) * 0.4;
    const src    = ac.createBufferSource();
    const filter = ac.createBiquadFilter();
    filter.type = 'bandpass'; filter.frequency.value = 3000; filter.Q.value = 0.5;
    src.buffer  = buf;
    src.connect(filter); filter.connect(ac.destination);
    src.start();
  } catch { /* ignore */ }
}

export function playChipBet() {
  // Three short clicks — ascending pitch
  [800, 1000, 1200].forEach((f, i) => setTimeout(() => playTone(f, 0.06, 'square', 0.15), i * 40));
}

export function playWin() {
  // Ascending arpeggio
  [523, 659, 784, 1047].forEach((f, i) => setTimeout(() => playTone(f, 0.2, 'sine', 0.25), i * 120));
}

export function playFold() {
  playTone(300, 0.15, 'sawtooth', 0.1);
}

export function toggleMute(): boolean {
  muted = !muted;
  return muted;
}

export function isMuted(): boolean { return muted; }
