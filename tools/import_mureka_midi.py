"""Import Mureka's downloaded per-stem MIDI archives without changing game charts.

Requires pretty-midi and soundfile. Original MIDI files and tempo maps are preserved.
Run with the Python environment under artifacts/note-extraction/.venv.
"""
from __future__ import annotations

import argparse
import csv
import hashlib
import html
import io
import json
from pathlib import Path
import shutil
import zipfile

import pretty_midi
import soundfile

ROOT = Path(__file__).resolve().parents[1]
MUSIC = ROOT / "gmaejam2026/My project (1)/Assets/Resources/Music"
SONGS = ["검은 파도", "나쁜 예감", "네온 심장", "눈꽃 왈츠", "다도 명상", "달빛 탱고", "달의 정원", "불협화음", "안테나", "프롬프트 비트 메인곡"]
PROMPTS = ["Electric Guitar", "Analog Monophonic Synth", "Analog Monophonic Synth", "Grand Piano", "Gayageum", "Nylon Guitar", "Electric Guitar", "Grand Piano", "Analog Monophonic Synthesizer", "Electric Guitar"]
VERSIONS = ["02:45", "03:12", "02:55", "03:42", "03:45", "02:35", "02:51", "02:37", "02:31", "02:34 (second K-Pop version)"]
FIELDS = ["id", "stem", "track_index", "event_type", "start_seconds", "end_seconds", "duration_seconds", "midi_pitch", "pitch_name", "gm_drum_name", "velocity", "midi_program_zero_based", "midi_is_drum", "source_midi", "audio_boundary_status"]


def write_json(path, value):
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2), encoding="utf-8")


def write_csv(path, rows, fields):
    with path.open("w", encoding="utf-8-sig", newline="") as f:
        writer = csv.DictWriter(f, fieldnames=fields, extrasaction="ignore")
        writer.writeheader()
        writer.writerows(rows)


def convert_song(folder, song):
    rows, tracks = [], []
    originals = folder / "original_midi"
    originals.mkdir(exist_ok=True)
    with zipfile.ZipFile(folder / "midi.zip") as archive:
        names = [n for n in archive.namelist() if n.lower().endswith((".mid", ".midi"))]
        if not names or len({Path(n).name for n in names}) != len(names):
            raise ValueError("Missing or ambiguous MIDI filenames")
        for name in sorted(names):
            basename = Path(name).name
            data = archive.read(name)
            (originals / basename).write_bytes(data)
            midi = pretty_midi.PrettyMIDI(io.BytesIO(data))
            tempos_t, tempos_bpm = midi.get_tempo_changes()
            stem = Path(basename).stem
            for track_index, instrument in enumerate(midi.instruments):
                drum = instrument.is_drum or stem == "drums"
                tracks.append({"source_midi": basename, "stem": stem, "track_index": track_index,
                    "midi_track_name": instrument.name, "midi_program_zero_based": int(instrument.program),
                    "midi_is_drum": instrument.is_drum, "note_count": len(instrument.notes),
                    "pitch_bends": [{"time_seconds": float(b.time), "value": int(b.pitch)} for b in instrument.pitch_bends],
                    "control_changes": [{"time_seconds": float(c.time), "number": int(c.number), "value": int(c.value)} for c in instrument.control_changes],
                    "tempo_map": [{"time_seconds": float(t), "bpm": float(b)} for t, b in zip(tempos_t, tempos_bpm)],
                    "sha256": hashlib.sha256(data).hexdigest()})
                for note in instrument.notes:
                    assert 0 <= note.start < note.end and 0 <= note.pitch <= 127 and 0 < note.velocity <= 127
                    rows.append({"stem": stem, "track_index": track_index,
                        "event_type": "drum_hit" if drum else "pitched_note",
                        "start_seconds": round(float(note.start), 6), "end_seconds": round(float(note.end), 6),
                        "duration_seconds": round(float(note.end - note.start), 6),
                        "midi_pitch": int(note.pitch), "pitch_name": "" if drum else pretty_midi.note_number_to_name(note.pitch),
                        "gm_drum_name": (pretty_midi.note_number_to_drum_name(note.pitch) or "unmapped") if drum else "",
                        "velocity": int(note.velocity), "midi_program_zero_based": int(instrument.program),
                        "midi_is_drum": instrument.is_drum, "source_midi": basename})
    rows.sort(key=lambda n: (n["start_seconds"], n["stem"], n["midi_pitch"], n["end_seconds"]))
    for i, row in enumerate(rows):
        row["id"] = i
        duration = song["original_duration_seconds"]
        row["audio_boundary_status"] = "starts_after_audio" if row["start_seconds"] >= duration else "extends_after_audio" if row["end_seconds"] > duration else "within_audio"
    result = {"schema_version": 1, "song": {k: v for k, v in song.items() if k != "status"}, "source": "Mureka all-MIDI stem export",
        "timebase": "seconds computed using each original MIDI tempo map; audio alignment not yet verified",
        "instrument_label_basis": "Mureka exported stem filenames; generated prompt and MIDI program are separate metadata",
        "limitations": ["Automatic transcription may include missed notes, duplicate notes and instrument misclassification.",
            "Do not replace the variable MIDI tempo maps with a single BPM.",
            "MIDI programs select playback timbres; vocal.mid may use a saxophone program.",
            "Drum pitch numbers are percussion keys, not melodic pitch. Durations are MIDI durations.",
            "Velocity is an exported MIDI value, not calibrated original loudness.",
            "Pitch bends and controller events are retained separately in tracks and in original MIDI.",
            "Original events extending past the game audio end are retained and flagged by audio_boundary_status.",
            "No game chart, lane, red/blue type, quantization, or difficulty assignment has been applied."],
        "tracks": tracks, "notes": rows}
    write_json(folder / "notes.json", result)
    write_csv(folder / "notes.csv", rows, FIELDS)
    for stem in sorted({r["stem"] for r in rows}):
        write_csv(folder / (stem + "_notes.csv"), [r for r in rows if r["stem"] == stem], FIELDS)
    # Validate the serialization against the source MIDI note counts and timestamps.
    restored = json.loads((folder / "notes.json").read_text(encoding="utf-8"))
    assert len(restored["notes"]) == sum(t["note_count"] for t in tracks)
    assert all(n["end_seconds"] > n["start_seconds"] for n in restored["notes"])
    with (folder / "notes.csv").open(encoding="utf-8-sig", newline="") as f:
        assert len(list(csv.DictReader(f))) == len(rows)
    return {"status": "downloaded_and_converted", "note_count": len(rows),
        "pitched_notes": sum(r["event_type"] == "pitched_note" for r in rows),
        "drum_hits": sum(r["event_type"] == "drum_hit" for r in rows),
        "stems": [{"name": stem, "note_count": sum(t["note_count"] for t in tracks if t["stem"] == stem)} for stem in sorted({t["stem"] for t in tracks})],
        "notes_extending_past_audio": sum(r["audio_boundary_status"] != "within_audio" for r in rows),
        "last_note_seconds": max((r["end_seconds"] for r in rows), default=0)}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, default=ROOT / "MusicData/Mureka")
    parser.add_argument("--archive", nargs=2, metavar=("CHART_KEY", "ZIP_PATH"), action="append", default=[])
    args = parser.parse_args()
    args.output.mkdir(parents=True, exist_ok=True)
    catalog = {s["name"]: s for s in json.loads((MUSIC / "bpm_manifest.json").read_text(encoding="utf-8"))["songs"]}
    for key, path in args.archive:
        if key not in {catalog[n]["chartKey"] for n in SONGS}:
            raise ValueError("Unknown selected-song key: " + key)
        folder = args.output / key
        folder.mkdir(exist_ok=True)
        shutil.copyfile(path, folder / "midi.zip")
    songs = []
    for name, prompt, version in zip(SONGS, PROMPTS, VERSIONS):
        entry = catalog[name]
        folder = args.output / entry["chartKey"]
        audio_info = soundfile.info(str(MUSIC / (name + ".mp3")))
        row = {"name": name, "chart_key": entry["chartKey"], "mureka_display_duration": version,
            "generation_prompt_instrument": prompt, "prompt_is_not_verified_instrumentation": True,
            "original_audio": str((MUSIC / (name + ".mp3")).relative_to(ROOT)),
            "original_sha256": hashlib.sha256((MUSIC / (name + ".mp3")).read_bytes()).hexdigest(),
            "original_duration_seconds": audio_info.frames / audio_info.samplerate,
            "original_sample_rate": audio_info.samplerate,
            "source_version_matching": "unique title/duration match within displayed Mureka variants",
            "game_manifest_bpm": entry["bpm"], "status": "stem_extraction_requested_download_pending"}
        if name == "네온 심장":
            row["source_version_matching"] = "Downloaded MP3 and game MP3 decode to exactly identical samples; first 02:55 version"
        elif name == "프롬프트 비트 메인곡":
            row["source_version_matching"] = "Second K-Pop 02:34 version; zero-offset decoded waveform correlation 0.993598; duration difference <0.008 seconds"
        if (folder / "midi.zip").exists():
            row["midi_archive_sha256"] = hashlib.sha256((folder / "midi.zip").read_bytes()).hexdigest()
        if (folder / "midi.zip").exists():
            row.update(convert_song(folder, row.copy()))
        songs.append(row)
    write_json(args.output / "catalog.json", {"retrieved_date": "2026-10-12", "source_url": "https://www.mureka.ai/ko/", "stem_extraction_gold_spent": 1000, "score_gold_spent": 10, "songs": songs})
    write_csv(args.output / "summary.csv", songs, ["name", "chart_key", "status", "generation_prompt_instrument", "note_count", "pitched_notes", "drum_hits", "notes_extending_past_audio"])
    table = []
    for s in songs:
        key = s["chart_key"]
        links = f'<a href="{key}/notes.json">JSON</a> · <a href="{key}/notes.csv">CSV</a> · <a href="{key}/midi.zip">MIDI ZIP</a>' if "note_count" in s else "다운로드 대기"
        if s.get("notes_extending_past_audio"):
            links += f'<br><small>원음 끝 초과 {s["notes_extending_past_audio"]}개 · 검토 필요</small>'
        if (args.output / key / "score/score.zip").exists():
            links += f'<br><a href="{key}/score/score.zip">악보 PRO 원본 (멜로디·코드)</a>'
        stems = ", ".join(f'{t["name"]}: {t["note_count"]}' for t in s.get("stems", []))
        table.append(f'<tr><td>{html.escape(s["name"])}</td><td>{html.escape(s["generation_prompt_instrument"])}</td><td>{s.get("note_count", "—")}</td><td>{html.escape(stems)}</td><td>{links}</td></tr>')
    (args.output / "index.html").write_text('<!doctype html><html lang="ko"><meta charset="utf-8"><title>Mureka 음표 데이터</title><style>body{font:16px/1.6 system-ui;max-width:1400px;margin:40px auto;padding:20px;background:#101820;color:#e7eef5}table{border-collapse:collapse;width:100%}td,th{padding:12px;border-bottom:1px solid #334453;text-align:left}a{color:#6edadd}small{color:#b8c4cf}</style><h1>Mureka 음표 데이터 · 10곡</h1><p>음표는 원본 MIDI의 템포 변화를 반영해 초 단위로 변환했습니다. 자동 채보 결과이며 게임 채보 적용·음원 싱크 검증은 별도입니다.</p><p>생성 프롬프트 악기, 분리 트랙 이름, MIDI 재생 음색은 서로 다를 수 있습니다. 드럼 번호는 타악기 키이며 음높이가 아닙니다.</p><table><thead><tr><th>곡</th><th>생성 설정 악기</th><th>음표/타격 수</th><th>MIDI 트랙별 개수</th><th>파일</th></tr></thead><tbody>' + ''.join(table) + '</tbody></table><p><small>2026-10-12 · 분리 추출 1,000골드 / 안테나 악보 10골드. original_midi 폴더에 원본 MIDI를 보존했습니다. 골드를 다시 사용하지 않고 기존 결과를 다운로드합니다.</small></p></html>', encoding="utf-8")
    print(json.dumps([{k: s[k] for k in ("name", "status", "note_count") if k in s} for s in songs], ensure_ascii=False))


if __name__ == "__main__":
    import sys
    sys.stdout.reconfigure(encoding="utf-8")
    main()
