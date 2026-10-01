"""Rebuild only the bright v02 tentacle sweep; retain other installed sounds."""
from pathlib import Path
import hashlib
import importlib.util
import json
import math
import wave

import numpy as np
from scipy.signal import welch

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / 'ArtDirection/sweep-audio-v02'
ASSET = ROOT / 'Assets/Resources/RegrowthAudio/ability-sweep.wav'
spec = importlib.util.spec_from_file_location('water_audio', ROOT / 'Tools/Generate-RegrowthCombatAudio.py')
audio = importlib.util.module_from_spec(spec)
spec.loader.exec_module(audio)
audio.RNG = np.random.default_rng(2026100175)


def bright_sweep():
    t = audio.clock(.52)
    # Airy preparation; the bright snap starts at the visual wind-up boundary.
    anticipation = audio.water(t, 1250, 4400) * audio.lobe(t, .006, .018, .048) * .34
    flow = audio.water(t, 850, 5000) * audio.lobe(t, .096, .014, .088) * 1.6
    snap = audio.water(t, 2100, 7400) * audio.lobe(t, .132, .0018, .028) * 4.4
    slash = audio.moving_filter(audio.water(t, 1700, 7100),
                               2600 + 4500 * np.exp(-((t-.182)/.048)**2))
    slash *= audio.lobe(t, .139, .005, .064) * 2.0
    # Short falling water drops supply a wet release without a bass thump.
    droplets = audio.bubbles(t, [(.154, 2300, .009, .16),
                                 (.222, 1780, .014, .13),
                                 (.278, 2600, .008, .075)])
    wake = audio.water(t, 1200, 3900) * audio.lobe(t, .231, .012, .040) * .47
    return audio.acoustic_tail(anticipation+flow+snap+slash+droplets+wake,
                               (.013, .026), (.045, .019))


def read(path):
    with wave.open(str(path), 'rb') as f:
        rate = f.getframerate()
        samples = np.frombuffer(f.readframes(f.getnframes()), dtype='<i2').astype(np.float64)/32768
    return samples, rate


def metrics(samples, rate):
    frequencies, power = welch(samples, rate, nperseg=2048)
    rms = math.sqrt(float(np.mean(samples*samples)))
    return dict(duration_seconds=len(samples)/rate, sample_rate=rate, channels=1, bits=16,
                peak=float(np.max(np.abs(samples))), rms_dbfs=20*math.log10(rms),
                centroid_hz=float(np.sum(frequencies*power)/np.sum(power)),
                energy_below_500=float(np.sum(power[frequencies<500])/np.sum(power)),
                energy_above_2000=float(np.sum(power[frequencies>=2000])/np.sum(power)),
                clipped_samples=int(np.sum(np.abs(samples)>=.999)),
                first_sample=float(samples[0]), last_sample=float(samples[-1]))


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    backup = OUT / 'before/Assets/Resources/RegrowthAudio/ability-sweep.wav'
    if not backup.exists():
        raise RuntimeError('Back up the previous sweep before replacing it.')
    original, original_rate = read(backup)
    signal = audio.finish(bright_sweep(), peak=.74, target_rms=.175)
    audio.write_wave(ASSET, signal)
    decoded, rate = read(ASSET)
    before, after = metrics(original, original_rate), metrics(decoded, rate)
    assert after['clipped_samples']==0 and after['peak']<.741
    assert after['first_sample']==after['last_sample']==0
    assert after['centroid_hz']>before['centroid_hz']*1.35
    assert after['energy_below_500']<before['energy_below_500']
    audio.write_wave(OUT / 'sweep-crisp-preview.wav', signal)
    silence = np.zeros(round(.5*rate))
    audio.write_wave(OUT / 'before-after-preview.wav',
                     np.concatenate([silence, original*.72, silence, signal*.72, silence]))
    hashes = json.loads((OUT / 'before-hashes.json').read_text(encoding='utf-8'))
    changed = [p for p,h in hashes.items() if hashlib.sha256((ROOT/p).read_bytes()).hexdigest()!=h]
    assert changed==['Assets/Resources/RegrowthAudio/ability-sweep.wav'], changed
    report = dict(before=before, after=after,
                  changed_audio=changed, sha256=hashlib.sha256(ASSET.read_bytes()).hexdigest(),
                  description='短促破水甩鞭、明亮挥击、水滴尾音；减少低频并保留混音余量')
    (OUT / 'asset-report.json').write_text(json.dumps(report, ensure_ascii=False, indent=2)+'\n', encoding='utf-8')
    print(json.dumps(report, ensure_ascii=False))


if __name__=='__main__':
    main()
