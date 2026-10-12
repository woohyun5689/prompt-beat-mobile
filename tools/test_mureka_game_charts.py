"""Independent provenance/rounding checks for generated resources and Unity selections."""
import csv
import json
import unittest
import numpy as np
from build_mureka_game_charts import ROOT, SOURCE, DEST, decode_offset


class MurekaCharts(unittest.TestCase):
    def test_decoder_offset_direction(self):
        rng = np.random.default_rng(17)
        original = rng.normal(size=20000).astype('float32')
        for offset in (-37, 0, 51):
            imported = np.roll(original, offset)
            lag, scores = decode_offset(original, imported, 1000)
            self.assertEqual(lag, offset)
            self.assertGreater(min(scores), .9999)

    def test_wrong_audio_rejected(self):
        rng = np.random.default_rng(9)
        with self.assertRaises(ValueError):
            decode_offset(rng.normal(size=20000), rng.normal(size=20000), 1000)

    def test_all_resources_and_unity_selections(self):
        catalog = json.loads((SOURCE/'catalog.json').read_text(encoding='utf-8'))
        self.assertEqual(len(catalog['songs']), 10)
        for song in catalog['songs']:
            key = song['chart_key']
            original = json.loads((SOURCE/key/'notes.json').read_text(encoding='utf-8'))
            chart = json.loads((DEST/(key+'.json')).read_text(encoding='utf-8'))
            self.assertEqual(chart['sourceAudioSha256'], song['original_sha256'])
            self.assertEqual(chart['sourceMidiSha256'], song['midi_archive_sha256'])
            by_id = {n['id']: n for n in original['notes']}
            candidates = {n['id']: n for n in chart['notes']}
            self.assertEqual(len(chart['notes']), len(candidates))
            for n in chart['notes']:
                source = by_id[n['id']]
                expected = source['start_seconds'] + chart['pcmOffsetSamples']/chart['sampleRate']
                self.assertLessEqual(abs(n['sample']/chart['sampleRate']-expected), .5001/chart['sampleRate'])
                self.assertLess(n['sample'], chart['clipSamples'])
                self.assertLessEqual(n['endSample'], chart['clipSamples'])
                self.assertEqual(n['stem'], source['stem'])
                self.assertEqual(n['pitch'], source['midi_pitch'])
                self.assertEqual(n['velocity'], source['velocity'])
            previous = None
            for difficulty in ('Hard', 'Normal', 'Easy'):
                selected_file = ROOT/'artifacts/mureka-sync/selected'/f'{key}_{difficulty}.csv'
                with selected_file.open(encoding='utf-8-sig') as f:
                    selected = list(csv.DictReader(f))
                ids = set()
                for n in selected:
                    event = candidates[int(n['id'])]
                    self.assertEqual(int(n['sample']), event['sample'])
                    self.assertEqual(int(n['kind'])%2, event['kind']%2)
                    ids.add(int(n['id']))
                self.assertEqual(len(ids), len(selected))
                if previous is not None: self.assertLess(ids, previous)
                previous = ids


if __name__ == '__main__': unittest.main()
