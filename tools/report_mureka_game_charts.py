"""Publish the completed Unity validation and PCM evidence beside the MIDI sources."""
import csv
import html
import json
import re
import hashlib
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT/'MusicData/Mureka'
sync = json.loads((OUT/'game_sync_analysis.json').read_text(encoding='utf-8'))
with (OUT/'game-chart-validation.csv').open(encoding='utf-8-sig') as f:
    rows = list(csv.DictReader(f))
log = (ROOT/'artifacts/mureka-chart-validation-final.log').read_text(encoding='utf-8', errors='replace')
checks = int(re.search(r'MUREKA_CHART_VALIDATION_OK checks=(\d+)', log)[1])
report = {
    'date': '2026-10-12', 'songs': 10, 'difficultyCharts': 30,
    'sourceEvents': 24916, 'unityChecksPassed': checks,
    'notesPerDifficulty': {d: sum(int(r['notes']) for r in rows if r['difficulty'] == d) for d in ('Easy', 'Normal', 'Hard')},
    'sampleRatesVerified': [44100, 48000], 'maximumResamplingErrorTargetSamples': 0.5,
    'pcmVerification': 'Waveform cross-correlation at 10%, 50%, 85% of each imported Unity clip; same 2257-sample offset in all windows',
    'pcmCorrelationMinimum': min(s['pcmCorrelationMin'] for s in sync['songs']),
    'timingPolicy': 'Original variable-tempo MIDI event times + 2257/44100 seconds. No beat, stem, or note snapping.',
    'mapping': {'red': 'Bass, kick/toms, and pitched notes below MIDI 60', 'blue': 'Other percussion and pitched notes at MIDI 60 or above',
                'swipe': 'Pitched notes lasting at least 0.4 seconds with strong waveform support; difficulty cooldown and visual clearance still apply'},
    'selection': 'Audio-supported MIDI events, nested Hard -> Normal -> Easy selection. Simultaneous chords compete for one playable slot. All selected notes retain source event IDs.',
    'preserved': ['Original MIDI exports and JSON/CSV', 'Per-device user latency calibration', 'Existing input and swipe semantics', 'Audio-analysis fallback for unregistered or mismatched songs'],
    'limits': ['Automatic MIDI transcription is not a manually corrected score.', 'Mixed-audio per-stem onset estimates are diagnostics, not applied corrections.', 'Android hardware output/Bluetooth latency was not measured.'],
}
apk = ROOT/'gmaejam2026/My project (1)/Builds/Android/PromptBeat-Mureka-MIDI-Synced.apk'
if apk.exists():
    import UnityPy
    with zipfile.ZipFile(apk) as archive:
        bundle = UnityPy.load(archive.read('assets/bin/Data/data.unity3d'))
    text_assets = []
    for obj in bundle.objects:
        if obj.type.name == 'TextAsset':
            text = obj.read().m_Script
            text_assets.append(text.encode('utf-8', errors='surrogateescape') if isinstance(text, str) else text)
    charts = list((ROOT/'gmaejam2026/My project (1)/Assets/Resources/MurekaCharts').glob('*.json'))
    assert len(charts) == 10 and all(p.read_bytes() in text_assets for p in charts), 'APK chart content differs from validated source'
    report['apk'] = {'path': str(apk.relative_to(ROOT)), 'sha256': hashlib.sha256(apk.read_bytes()).hexdigest(),
                     'bytes': apk.stat().st_size, 'version': '1.6.0', 'versionCode': 9,
                     'allTenChartFilesByteVerifiedInApk': True}
(OUT/'game_integration.json').write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding='utf-8')
table = []
for song in sync['songs']:
    counts = {r['difficulty']: int(r['notes']) for r in rows if r['song'] == song['song']}
    links = ' · '.join(f'<a href="game_selected_notes/{song["chartKey"]}_{d}.csv">{d}</a>' for d in ('Easy', 'Normal', 'Hard'))
    table.append(f'<tr><td>{html.escape(song["song"])}</td><td>{counts["Easy"]}</td><td>{counts["Normal"]}</td><td>{counts["Hard"]}</td><td>+51.18 ms</td><td>{links}</td></tr>')
page = '''<!doctype html><html lang="ko"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>10곡 MIDI 적용 · 싱크 검증</title>
<style>body{font:16px/1.7 system-ui;max-width:1100px;margin:40px auto;padding:24px;background:#101820;color:#e7eef5}table{border-collapse:collapse;width:100%}td,th{padding:12px;text-align:left;border-bottom:1px solid #334453}a{color:#6edadd}.table{overflow:auto}small{color:#b8c4cf}</style>
<h1>10곡 MIDI 채보 적용</h1><p>원본 MIDI 24,916개 이벤트를 바탕으로 3난이도 채보를 연결했습니다. 악기·음높이로 빨강/파랑을 정하고, 소리의 강도와 기존 간격 규칙으로 플레이할 음표를 선택합니다. 긴 음표 중 강한 소리는 기존 스와이프 입력에 연결됩니다.</p>
<p>10곡 모두 원음과 Unity 재생 PCM을 앞·중간·뒤에서 대조했습니다. Unity 디코딩으로 생긴 <b>2,257샘플(51.18ms)</b> 차이를 반영했습니다. 원본 MIDI 템포 변화와 음표 시작 시각을 유지하며, 기기별 사용자 싱크 설정도 유지합니다.</p>
<div class="table"><table><thead><tr><th>곡</th><th>쉬움</th><th>보통</th><th>어려움</th><th>PCM 보정</th><th>실제 게임 노트 CSV</th></tr></thead><tbody>'''+''.join(table)+'''</tbody></table></div>
<p>30개 채보의 시각·간격·난이도 포함 관계·재시작·곡 전환을 검사했습니다. 44.1kHz/48kHz 변환 오차는 반 샘플 이내입니다. 자동 채보의 개별 음표 정확도와 휴대폰/블루투스 출력 지연은 별도의 한계로 남습니다.</p>
<p><a href="game_integration.json">검증 요약</a> · <a href="game_sync_analysis.json">파형 대조 결과</a> · <a href="game-chart-validation.csv">난이도별 검증 결과</a> · <a href="index.html">원본 MIDI 데이터</a></p><small>2026-10-12 · 원본 추출 파일은 보존되어 있습니다.</small></html>'''
(OUT/'game_report.html').write_text(page, encoding='utf-8')
index = OUT/'index.html'
text = index.read_text(encoding='utf-8')
text = text.replace('자동 채보 결과이며 게임 채보 적용·음원 싱크 검증은 별도입니다.', '자동 채보 원본입니다. <a href="game_report.html">10곡 게임 적용·PCM 싱크 검증 결과</a>를 확인할 수 있습니다.')
index.write_text(text, encoding='utf-8')
print('Game report saved; Unity checks:', checks)
