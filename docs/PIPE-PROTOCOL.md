# Pipe protocol: cards and live activities from your own code

WinOrbit's island has one plug-in point: a local named pipe that scripts and apps on your PC can write to. Use it to show a short **card** ("Backup done") or keep a **live activity** in the capsule (a progress ring, a countdown or a value) while your job runs.

This page is the exact format, taken from the code (`Services/IslandPipe.cs`, `Services/AppActivities.cs`; tests in `IslandPipeTests` and `AppActivityTests`). The user guide has the short version.

## Turning it on

Everything is **off by default**. While it's off the pipe doesn't exist. In WinOrbit: **Settings › Dynamic Island › From your scripts and apps**, then switch on **Cards from your scripts and apps**, **Live activities from your scripts and apps**, or both.

## The connection

| | |
|---|---|
| Name | `\\.\pipe\WinOrbit.Island` |
| Who can connect | Only programs running as **your own Windows user** (`PipeOptions.CurrentUserOnly`). Connections from another computer are refused even for your account. |
| One message per connection | Connect, write **one line** of UTF-8 JSON ending in `\n`, read the one-line reply, then close. |
| One connection at a time | The pipe serves one client, then reopens a moment later. Sending messages back to back, a connect can find it busy: wait for it (PowerShell's `Connect(2000)` does) or retry for a second or two (the Python example does). |
| Size | At most **2048 bytes** for the line. |
| Time | A client that connects and sends nothing is dropped after 3 seconds. |
| Who sent it | WinOrbit reads the sending process's name (for example `python` or `pwsh`) from the pipe itself. You can't set or fake it in the message. |

### Replies

| Reply | Meaning |
|---|---|
| `ok` | Shown (or applied). |
| `busy: …` | Too many messages. Wait and send again. The text says the limit. |
| `error: …` | The message was refused. The text says why, for example `"title" is required` or `live activities from scripts and apps are turned off in WinOrbit`. |

### How a line is sorted

1. It has an `"agent"` field → a coding-agent update (sent by `WinOrbit.exe --agent`; see the user guide's *Coding agents*). Its optional `"window"` number is the window the agent runs in; `--agent` fills it in.
2. Else it has an `"activity"` field → a live activity.
3. Else → a card.

## Cards

```json
{"title":"Backup done","text":"42 files","icon":"done","seconds":5}
```

| Field | Required | Allowed |
|---|---|---|
| `title` | yes | Text, up to 60 characters. |
| `text` | no | Text, up to 120 characters. |
| `icon` | no | `info` (default), `done`, `warning`, `error`, `bell`. Anything else becomes `info`. |
| `seconds` | no | How long it shows, 2–10 (default 4). |

Unknown fields are ignored.

**Limits:** each program gets 3 cards at once, then one every 5 seconds. All programs together get 6 at once, then one every 2 seconds.

## Live activities

Send several lines over time (one per connection), all with the same `activity` name:

```json
{"activity":"backup","title":"Backup","text":"Photos","icon":"cloud","color":"teal","progress":0.42}
{"activity":"backup","value":"312 / 740"}
{"activity":"backup","state":"attention","text":"Disk almost full"}
{"activity":"backup","state":"done","title":"Backup finished","text":"740 photos"}
```

| Field | Allowed |
|---|---|
| `activity` | **Required.** A name for it, up to 40 characters. It's the key: later lines with the same name from the same program update the same activity. |
| `state` | `running` (default), `attention` (turns orange and pops a card once), `done` (a short card with the last title and text, then it leaves) or `ended` (leaves quietly). |
| `title` | Up to 40 characters. Before the first title, the activity's name is shown. |
| `text` | Up to 80 characters. |
| `icon` | `info`, `done`, `warning`, `error`, `bell`, `sync`, `upload`, `download`, `build`, `timer`, `game`, `music`, `code`, `cloud`, `heart`, `print`, `mail`, `car`, `cafe`, `walk`. Anything else becomes `info`. |
| `color` | `accent` (your theme's colour), `blue`, `green`, `orange`, `red`, `purple`, `pink`, `teal`, `yellow`. Anything else becomes `accent`. |

The right side of the capsule shows **one** of these. Sending one switches the look to it. If a line has more than one, the first in this order wins:

| Field | Shows |
|---|---|
| `progress` | A ring that fills, and the percentage. 0–1, or 1–100 read as a percentage. |
| `until` | A countdown to that moment, in Unix seconds. A time in the past counts as now. More than 24 hours ahead is refused. |
| `seconds` | A countdown that many seconds from now (more than 0, at most 86400). |
| `value` | Your own short text, up to 16 characters ("Step 3 of 5", a score). |

Fields you leave out keep what's already showing.

**Rules:**

- Each program can run **2** activities at once, and the island shows **4** in all. Over that you get `busy: …`.
- A program can only change its own activities, even if another program uses the same name.
- An activity that isn't updated for **10 minutes** ends by itself. A countdown stays until half a minute or so after it has run out, updated or not.
- About **4 updates a second** per activity (8 at once); the gate is per activity.
- One that needs you (`attention`) goes first. A second activity waits in the side bubble while **Two live activities** is on (it is by default).
- Nothing is written to disk. When WinOrbit closes, the activities are gone.

## What a message can never do

- No pictures, files, links, buttons or commands. Icons and colours come from closed lists; text is plain.
- Text is cleaned: control characters and invisible direction marks (which can disguise text) are removed, runs of spaces collapse, and long text is cut with "…".
- A card's or activity's second line always starts with the sending program's name, so a script can't pretend to be another app.
- Nothing a program sends can open or run anything.

## Examples

**PowerShell** (the recipe the user guide uses):

```powershell
function Send-Island($json) {
  $p = [IO.Pipes.NamedPipeClientStream]::new('.', 'WinOrbit.Island', 'InOut')
  $p.Connect(2000)
  $w = [IO.StreamWriter]::new($p); $w.WriteLine($json); $w.Flush()
  $reply = [IO.StreamReader]::new($p).ReadLine()
  $p.Dispose(); $reply
}
Send-Island '{"activity":"build","title":"Build","icon":"build","progress":0.3}'
Send-Island '{"activity":"build","state":"done","title":"Build finished","text":"0 warnings"}'
```

**Python** (standard library only):

```python
import json, time

def send_island(message: dict, wait: float = 2.0) -> str:
    deadline = time.monotonic() + wait
    while True:
        try:
            pipe = open(r"\\.\pipe\WinOrbit.Island", "r+b", buffering=0)
            break
        except OSError:  # busy with another message, or WinOrbit isn't listening
            if time.monotonic() > deadline:
                raise
            time.sleep(0.05)
    with pipe:
        pipe.write((json.dumps(message) + "\n").encode("utf-8"))
        return pipe.readline().decode("utf-8").strip()

print(send_island({"activity": "render", "title": "Render", "icon": "timer", "seconds": 90}))
print(send_island({"activity": "render", "progress": 0.5}))
print(send_island({"activity": "render", "state": "done", "title": "Render finished"}))
```

Both examples were run on 11 December 2026 against a portable test copy of WinOrbit (Python 3.13, PowerShell 7): every message answered `ok`, and a bad `state` answered `error: "state" must be running, attention, done or ended`.

Check the reply: `busy` means wait a moment, and `error` tells you what to fix. If WinOrbit isn't running or the switch is off, connecting fails. Treat that as "nobody is listening", not as an error in your script.

## Try it without code

**Dynamic Island › From your scripts and apps › Preview › App activity** plays a sample activity under the name `Preview`. It shows even while the switch is off.
