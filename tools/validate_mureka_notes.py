"""Independently compare exported JSON/CSV to raw MIDI note events via mido."""
from collections import defaultdict, deque
import csv
import hashlib
import json
from pathlib import Path

import mido

ROOT = Path(__file__).resolve().parents[1] / "MusicData/Mureka"
catalog = json.loads((ROOT / "catalog.json").read_text(encoding="utf-8"))
report = []
for song in catalog["songs"]:
    folder = ROOT / song["chart_key"]
    data = json.loads((folder / "notes.json").read_text(encoding="utf-8"))
    assert song["status"] == "downloaded_and_converted"
    assert hashlib.sha256((folder / "midi.zip").read_bytes()).hexdigest() == song["midi_archive_sha256"]
    files_checked = 0
    for filename in sorted({n["source_midi"] for n in data["notes"]}):
        active, raw, now = defaultdict(deque), [], 0.0
        for message in mido.MidiFile(folder / "original_midi" / filename):
            now += message.time
            if message.type == "note_on" and message.velocity > 0:
                active[(message.channel, message.note)].append((now, message.velocity))
            elif message.type == "note_off" or (message.type == "note_on" and message.velocity == 0):
                key = (message.channel, message.note)
                assert active[key], (song["name"], filename, "unmatched note off", key)
                start, velocity = active[key].popleft()
                raw.append((message.note, velocity, start, now))
        assert not any(active.values()), (filename, "unmatched note on")
        expected = sorted(raw)
        actual = sorted((n["midi_pitch"], n["velocity"], n["start_seconds"], n["end_seconds"])
                        for n in data["notes"] if n["source_midi"] == filename)
        assert len(actual) == len(expected), (filename, len(actual), len(expected))
        for a, b in zip(actual, expected):
            assert a[:2] == b[:2] and abs(a[2] - b[2]) < 1e-6 and abs(a[3] - b[3]) < 1e-6, (filename, a, b)
        files_checked += 1
    assert len(data["notes"]) == song["note_count"]
    assert all(0 <= n["start_seconds"] < n["end_seconds"] for n in data["notes"])
    for n in data["notes"]:
        duration = song["original_duration_seconds"]
        status = "starts_after_audio" if n["start_seconds"] >= duration else "extends_after_audio" if n["end_seconds"] > duration else "within_audio"
        assert n["audio_boundary_status"] == status
    with (folder / "notes.csv").open(encoding="utf-8-sig", newline="") as handle:
        assert len(list(csv.DictReader(handle))) == len(data["notes"])
    report.append({"song": song["name"], "midi_files_checked": files_checked, "notes_checked": len(data["notes"]), "result": "conversion_pass", "notes_extending_past_audio": song["notes_extending_past_audio"]})
output = {"validation": "independent mido event timing vs pretty-midi conversion, <=1 microsecond rounding; note ranges, audio-boundary flags, archive hashes and CSV counts", "songs": report, "total_notes": sum(s["notes_checked"] for s in report), "total_midi_files": sum(s["midi_files_checked"] for s in report), "audio_sync_listening_verified": False}
(ROOT / "validation.json").write_text(json.dumps(output, ensure_ascii=False, indent=2), encoding="utf-8")
import sys
sys.stdout.reconfigure(encoding="utf-8")
print(json.dumps(output, ensure_ascii=False))
