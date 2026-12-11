// a short soft two-note tone made with WebAudio, so there is no audio file to ship.
// browsers keep an AudioContext suspended until a user gesture; `arm` is called
// from the click that turns the chime on, and from the first gesture after a reload.

export interface Chime {
  arm(): void;
  play(): void;
}

const NOTES_HZ = [587.33, 880] as const;
const NOTE_GAP_S = 0.14;
const NOTE_LENGTH_S = 0.42;
const ATTACK_S = 0.02;
const PEAK_GAIN = 0.07;
const SILENT_GAIN = 0.0001;

export function createChime(): Chime {
  let context: AudioContext | null = null;

  function ready(): AudioContext | null {
    if (typeof AudioContext === "undefined") return null;
    context ??= new AudioContext();
    if (context.state === "suspended") void context.resume().catch(() => undefined);
    return context;
  }

  return {
    arm() {
      ready();
    },
    play() {
      const audio = ready();
      if (!audio || audio.state !== "running") return;
      NOTES_HZ.forEach((frequency, index) => {
        const start = audio.currentTime + index * NOTE_GAP_S;
        const tone = audio.createOscillator();
        const level = audio.createGain();
        tone.type = "sine";
        tone.frequency.value = frequency;
        level.gain.setValueAtTime(SILENT_GAIN, start);
        level.gain.exponentialRampToValueAtTime(PEAK_GAIN, start + ATTACK_S);
        level.gain.exponentialRampToValueAtTime(SILENT_GAIN, start + NOTE_LENGTH_S);
        tone.connect(level).connect(audio.destination);
        tone.start(start);
        tone.stop(start + NOTE_LENGTH_S);
      });
    },
  };
}
