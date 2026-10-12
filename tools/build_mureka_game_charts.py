"""Build game candidates from the preserved Mureka MIDI and verify their PCM timing.

Run with artifacts/note-extraction/.venv/Scripts/python.exe. Unity's imported
mono PCM must first be exported by MurekaChartValidation.ExportPcm.
No beat snapping: every candidate retains its original MIDI event and tempo-map time.
"""
from __future__ import annotations
import hashlib
import json
from pathlib import Path

import numpy as np
import soundfile as sf
import pretty_midi
from scipy import signal, ndimage

ROOT = Path(__file__).resolve().parents[1]
SOURCE = ROOT / 'MusicData/Mureka'
PCM = ROOT / 'artifacts/mureka-sync/pcm'
DEST = ROOT / 'gmaejam2026/My project (1)/Assets/Resources/MurekaCharts'
RATE = 22050
HOP = 110


def write_json(path, data):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(data, ensure_ascii=False, indent=2), encoding='utf-8')


def decode_offset(original, imported, rate):
    """Positive lag means Unity PCM plays the same sound later than source MP3."""
    offsets, correlations = [], []
    for fraction in (.1, .5, .85):
        start = int(min(len(original), len(imported)) * fraction)
        a = original[start:start + 2 * rate]
        margin = int(.15 * rate)
        b = imported[start - margin:start + len(a) + margin]
        corr = signal.correlate(b, a, mode='valid', method='fft')
        best = int(np.argmax(corr))
        offsets.append(best - margin)
        matched = b[best:best + len(a)]
        correlations.append(float(np.dot(a, matched) / np.sqrt(np.dot(a, a) * np.dot(matched, matched))))
    if not np.all(np.isfinite(correlations)) or max(offsets) - min(offsets) > 2 or min(correlations) < .95:
        raise ValueError(f'PCM/source mismatch or drift: {offsets} {correlations}')
    return int(np.median(offsets)), correlations


def onset_features(audio, rate):
    audio = signal.resample_poly(audio, RATE, rate)
    freq, times, spectrum = signal.stft(audio, RATE, nperseg=1024, noverlap=1024-HOP,
                                        boundary='zeros', padded=True)
    magnitude = np.abs(spectrum)
    # Relative spectral flux reduces dominance of a single loud instrument.
    compressed = np.log1p(magnitude / (np.percentile(magnitude, 80, axis=1, keepdims=True) + .00003))
    flux = np.maximum(0, np.diff(compressed, axis=1, prepend=compressed[:, :1]))
    bands = []
    for low, high in ((35, 220), (180, 2200), (2000, 10000), (35, 10000)):
        envelope = flux[(freq >= low) & (freq < high)].mean(axis=0)
        envelope = np.maximum(0, envelope - ndimage.uniform_filter1d(envelope, 101) * .4)
        envelope /= max(float(np.percentile(envelope, 95)), 1e-8)
        bands.append(np.minimum(envelope, 2))
    return times, np.array(bands)


def band_for(note):
    if note['stem'] == 'bass': return 0
    if note['stem'] == 'drums':
        return 0 if note['midi_pitch'] in (35, 36, 41, 43, 45) else 2
    return 1


def estimate_alignment(notes, times, bands):
    # Search only a transcription-sized offset. Broad rhythm correlation can
    # align to an adjacent beat and shift an otherwise correct performance.
    candidates = np.arange(-.100, .1001, .002)
    results = []
    for stem in sorted({n['stem'] for n in notes}):
        events = [n for n in notes if n['stem'] == stem and n['start_seconds'] < times[-1]-.2]
        # Chords count as one attack instead of overweighting dense voicings.
        events = list({(round(n['start_seconds'], 2), band_for(n)): n for n in events}.values())
        scores = []
        for offset in candidates:
            values = [np.interp(n['start_seconds'] + offset, times, bands[band_for(n)]) for n in events]
            scores.append(float(np.mean(values)))
        best = int(np.argmax(scores))
        results.append({'stem': stem, 'attacks': len(events), 'best_offset_ms': round(candidates[best]*1000, 3),
                        'score': round(scores[best], 4), 'zero_score': round(scores[len(candidates)//2], 4)})
    return results


def main():
    manifest = json.loads((PCM/'manifest.json').read_text(encoding='utf-8-sig'))
    by_name = {c['name']: c for c in manifest['clips']}
    catalog = json.loads((SOURCE/'catalog.json').read_text(encoding='utf-8'))
    reports = []
    for song in catalog['songs']:
        source = json.loads((SOURCE/song['chart_key']/'notes.json').read_text(encoding='utf-8'))
        notes = source['notes']
        clip = by_name[song['name']]
        imported = np.fromfile(PCM/clip['file'], dtype='<f4')
        original, rate = sf.read(ROOT/song['original_audio'], dtype='float32', always_2d=True)
        if hashlib.sha256((ROOT/song['original_audio']).read_bytes()).hexdigest() != song['original_sha256']:
            raise ValueError('Music changed since MIDI import: ' + song['name'])
        original = original.mean(axis=1)
        if rate != clip['sampleRate']: raise ValueError('Unexpected sample rate')
        lag, correlations = decode_offset(original, imported, rate)
        times, bands = onset_features(imported, rate)
        aligned = [dict(n, start_seconds=n['start_seconds']+lag/rate) for n in notes]
        alignment = estimate_alignment(aligned, times, bands)
        # These estimates are diagnostics only. Mixed-audio peaks cannot prove
        # which instrument attacked, so do not shift each stem or each note to
        # nearby percussion. Only the verified decoder lag changes MIDI timing.
        candidates, dropped = [], []
        for note in notes:
            sample = int(np.floor(note['start_seconds']*rate + lag + .5))
            if sample < 0 or sample >= len(imported):
                dropped.append(note['id'])
                continue
            time = sample/rate
            frame = int(round(time*RATE/HOP))
            support = float(np.max(bands[band_for(note), max(0, frame-3):frame+4]))
            # Velocity alone is not audio loudness. Require waveform support;
            # use velocity only to rank simultaneous transcription candidates.
            strength = min(1., support) * (.8 + .2*note['velocity']/127)
            red = (note['stem'] == 'bass' or
                   note['stem'] == 'drums' and note['midi_pitch'] in (35, 36, 41, 43, 45, 47, 48, 50) or
                   note['stem'] != 'drums' and note['midi_pitch'] < 60)
            end = min(len(imported), int(np.floor(note['end_seconds']*rate + lag + .5)))
            swipe = note['stem'] != 'drums' and end-sample >= .40*rate and strength >= .85
            candidates.append({'id': note['id'], 'sample': sample, 'endSample': end,
                               'kind': (0 if red else 1) + (2 if swipe else 0),
                               'strength': round(strength, 6), 'stem': note['stem'],
                               'pitch': note['midi_pitch'], 'velocity': note['velocity']})
        # The exports share a variable-tempo map. Take the longest file so
        # sparse stem endings do not truncate the beat clock.
        midis = [pretty_midi.PrettyMIDI(str(p)) for p in (SOURCE/song['chart_key']/'original_midi').glob('*.mid')]
        midi = max(midis, key=lambda m: m.get_end_time())
        beats = midi.get_beats()
        # The export's initial 375 BPM pickup is a timestamp placeholder.
        # Retain the first musical beat following that short interval.
        if len(beats) > 2 and beats[1]-beats[0] < .25: beats = beats[1:]
        beat_samples = [int(np.floor(t*rate+lag+.5)) for t in beats if 0 <= t*rate+lag < len(imported)]
        bpm = float(60/np.median(np.diff(beats)))
        data = {'version': 1, 'songName': song['name'], 'chartKey': song['chart_key'],
                'sourceAudioSha256': song['original_sha256'],
                'sourceMidiSha256': song['midi_archive_sha256'],
                'sampleRate': rate, 'clipSamples': len(imported), 'pcmOffsetSamples': lag,
                'bpm': round(bpm, 6), 'beatSamples': beat_samples, 'notes': candidates}
        write_json(DEST/(song['chart_key']+'.json'), data)
        report = {'song': song['name'], 'chartKey': song['chart_key'], 'pcmOffsetSamples': lag,
                  'pcmOffsetMs': round(lag/rate*1000, 4), 'pcmCorrelationMin': min(correlations),
                  'inputEvents': len(notes), 'candidateEvents': len(candidates), 'droppedOutsideAudioIds': dropped,
                  'timingPolicy': 'Original variable-tempo MIDI seconds + measured PCM decoder offset; no per-note or per-stem snapping',
                  'stems': alignment}
        reports.append(report)
        print(json.dumps(report, ensure_ascii=False), flush=True)
    write_json(SOURCE/'game_sync_analysis.json', {'songs': reports})


if __name__ == '__main__': main()
