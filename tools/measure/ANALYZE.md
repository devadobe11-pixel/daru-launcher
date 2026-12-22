# analyze.py: a redacted report of one measurement run

`analyze.py` reads a capture summary, PresentMon CSV and Daru log. `Capture-Scene.ps1` records raw PresentMon
data for an already-running process; it deliberately does not launch the title or invent a summary. Captures
are written under `tools/measure/out` by default (ignored by Git).

```powershell
$game = Get-Process larp | Select-Object -First 1
.\tools\measure\Capture-Scene.ps1 -PresentMon C:\tools\PresentMon.exe `
  -ProcessId $game.Id -Seconds 300 -Tag town-a1
```

Repeat the same route and settings for each tag. Preserve the CSV and console log. To obtain an analyzer
verdict, pair them with a truthful summary and a contemporaneous Daru log; the capture wrapper does not
create those because it cannot establish scene validity, load time, title health or Daru-specific memory
metrics by itself.

`analyze.py` needs Python 3.10+ and the standard library. It never starts the title, GPU or PresentMon.

`analyze.py` checks one run's evidence and writes a redacted
`<tag>.report.json` (schema `larp-measure-report@1`, see `report.schema.json`) plus a short `<tag>.summary.md`
that is safe to review before attaching. It never starts the title and never parses or runs a game file. The
identity hashes (`--game`, `--save`, ...) read the whole files you name, locally; only their SHA-256 digests go into
the report.

```powershell
python tools\measure\analyze.py --summary measure-out\main-1.summary.json `
  --scene-id town --measure-sec 300 --presentmon-exit 0 `
  --game D:\game\<title>.exe --save D:\larp-measure\data\<title id>\saves\<save> `
  --presentmon C:\tools\PresentMon.exe
```

The CSV and log are inferred beside the summary (`--csv` / `--log` override). PresentMon v2 (`TimeInMs` /
`CPUStartTimeInMs` / `CPUStartTime`), v1 (`TimeInSeconds`) and older CSVs are all read; without a usable time
column the duration is the sum of the frame gaps. Exit code and `status`:

- **pass (0)** — summary `valid`, usable PresentMon capture, recognized log, no crash or device removal,
  log not stale, full timing versus `--measure-sec`.
- **fail (1)** — a confirmed crash or GPU device removal in the log or exit code.
- **inconclusive (2)** — the evidence does not support a verdict: unreadable/invalid summary, black/menu
  run, missing or unusable CSV/log, unknown or stale log, incomplete timing, non-zero PresentMon exit.

Usernames, absolute paths, hostnames, e-mails and IPs are stripped from the report; version fields and
hashes are kept. Metrics are observations, not gates. Tests: `python -m unittest discover -s tools/measure/tests -v`.
