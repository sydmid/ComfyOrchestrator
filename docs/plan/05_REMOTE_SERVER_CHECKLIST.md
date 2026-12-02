# 05 — Remote ComfyUI Server Checklist (STRICTLY READ-ONLY)

Run **later today** on the Windows 11 server that hosts ComfyUI in WSL2.

## Ground rules
- ✅ Only inspection commands: `Get-*`, `show`, `cat`, `ls`, `ps`, `ss`, `curl` **GET**, `git rev-parse/describe`, `grep`.
- ⛔ Do **not**: edit/restart ComfyUI, `pip/conda install|update`, `git pull|checkout|status` (status refreshes the index), touch `custom_nodes/`, `models/`, `.wslconfig`, `portproxy`, firewall, or POST to any ComfyUI endpoint.
- Probe output goes to **new files outside the ComfyUI tree** (`%TEMP%\comfy-probe\` on Windows, `~/comfy-probe/` in WSL). Delete them afterwards if you like.
- Replace `<COMFY_DIR>` with your ComfyUI folder inside WSL (e.g. discover it from §B3). Replace `<IP>`/`<PORT>` only after you've learned them.
- Paste results back to the agent (redact anything private). They feed register items R01–R19 in `01_...`.

---

## A. Windows host (PowerShell, no admin needed unless stated)

```powershell
New-Item -ItemType Directory -Force "$env:TEMP\comfy-probe" | Out-Null   # new scratch dir, outside ComfyUI
$o = "$env:TEMP\comfy-probe\windows-facts.txt"
```

### A1. Identity & LAN addressing (R01)
```powershell
& { hostname
    [Environment]::OSVersion.VersionString
    Get-NetIPAddress -AddressFamily IPv4 | Where-Object { $_.IPAddress -notlike '169.254*' } | Format-Table InterfaceAlias,IPAddress,PrefixLength
    Get-NetConnectionProfile | Format-Table Name,InterfaceAlias,NetworkCategory
    Get-DnsClientServerAddress -AddressFamily IPv4 | Format-Table InterfaceAlias,ServerAddresses } *>&1 | Tee-Object -FilePath $o
```

### A2. GPU / VRAM (R05)
```powershell
nvidia-smi
nvidia-smi --query-gpu=name,driver_version,memory.total,memory.used,memory.free,power.limit,temperature.gpu --format=csv
nvidia-smi --query-compute-apps=pid,process_name,used_memory --format=csv
```

### A3. WSL2 networking, portproxy, firewall, listeners (R02, R03, R15)
```powershell
wsl --version
wsl --status
wsl -l -v
if (Test-Path "$env:USERPROFILE\.wslconfig") { Get-Content "$env:USERPROFILE\.wslconfig" } else { ".wslconfig: not present (defaults)" }
netsh interface portproxy show all
Get-NetTCPConnection -State Listen | Where-Object LocalPort -in 8188,8189,8000,8080 | Format-Table LocalAddress,LocalPort,OwningProcess
Get-NetFirewallPortFilter -Protocol TCP | Where-Object LocalPort -match '8188|8189' | ForEach-Object { Get-NetFirewallRule -AssociatedNetFilter $_ } |
  Format-Table DisplayName,Enabled,Direction,Action,Profile
Get-NetFirewallProfile | Format-Table Name,Enabled
```
Windows-side reachability (GET only):
```powershell
Invoke-RestMethod http://127.0.0.1:8188/system_stats | ConvertTo-Json -Depth 6
```
*Interpretation:* `127.0.0.1:8188` works ⇒ Co-Located mode can use `ComfyUi:BaseUrl=http://127.0.0.1:8188`. A `portproxy` line for 8188 or a firewall rule ⇒ ComfyUI is already exposed on LAN (note which interface/scope).

### A4. Disk (R19)
```powershell
Get-PSDrive -PSProvider FileSystem | Format-Table Name,@{n='FreeGB';e={[math]::Round($_.Free/1GB,1)}},@{n='UsedGB';e={[math]::Round($_.Used/1GB,1)}}
```

### A5. 24/7 uptime posture (R18)
```powershell
powercfg /getactivescheme
powercfg /query SCHEME_CURRENT SUB_SLEEP | Select-String 'Current (AC|DC) Power Setting|Power Setting GUID|Sleep after|Hibernate after'
Get-ScheduledTask | Where-Object { $_.TaskName -match 'comfy|wsl' -or $_.TaskPath -match 'comfy' } | Format-Table TaskName,State,TaskPath
Get-CimInstance Win32_OperatingSystem | Select-Object LastBootUpTime
(Get-Service WSLService).Status
```

---

## B. Inside WSL2 (open the distro that hosts ComfyUI; read-only)

```bash
mkdir -p ~/comfy-probe && exec > >(tee ~/comfy-probe/wsl-facts.txt) 2>&1
```

### B1. Distro & networking (R02)
```bash
cat /etc/os-release | head -4; uname -r
cat /etc/wsl.conf 2>/dev/null || echo "wsl.conf: not present"
ip -4 addr show | grep -E 'inet |^[0-9]+:'
cat /etc/resolv.conf | head -3
free -h; df -h / "$HOME" 2>/dev/null
nvidia-smi --query-gpu=name,memory.total,memory.free --format=csv
```

### B2. ComfyUI process, flags & version (R04, R06, R11, R12)
```bash
# Startup flags of the running ComfyUI (reveals --listen / --port / python path / conda env):
ps -eo pid,etime,args | grep -i '[m]ain.py'
ss -ltnp 2>/dev/null | grep -E ':8188|python'

# Version (read-only git plumbing; do NOT use 'git status'):
git -C <COMFY_DIR> describe --tags --always
git -C <COMFY_DIR> rev-parse HEAD
cat <COMFY_DIR>/comfyui_version.py 2>/dev/null

# Capability facts straight from the source (grep only):
grep -nE '@routes\.(get|post)\("/(prompt|upload/image|view|history|queue|free|interrupt|system_stats|object_info)' <COMFY_DIR>/server.py
grep -n 'prompt_id' <COMFY_DIR>/server.py | head -20          # R11: client-supplied prompt_id accepted?
grep -n -A12 'async def post_interrupt' <COMFY_DIR>/server.py   # R12: interrupt scoped to prompt_id?
```

### B3. Locate install, env & Python stack (R04, R06)
```bash
ls -la <COMFY_DIR> | head -40
conda info --envs 2>/dev/null
# replace <ENV> with the env name seen above:
conda list -n <ENV> 2>/dev/null | grep -Ei '^(torch|torchvision|torchaudio|xformers|sageattention|triton|numpy|transformers) '
```

### B4. Custom nodes & MiniMax H3 assets (R07) — list only
```bash
ls -1 <COMFY_DIR>/custom_nodes
for d in <COMFY_DIR>/custom_nodes/*/; do [ -d "$d/.git" ] && echo "$(basename "$d") $(git -C "$d" rev-parse --short HEAD)"; done
find <COMFY_DIR>/custom_nodes <COMFY_DIR>/models -maxdepth 4 -iname '*minimax*' 2>/dev/null
find <COMFY_DIR>/models -maxdepth 2 -type f -printf '%s\t%p\n' | sort -rn | head -30   # largest model files (names/sizes only)
```

### B5. Input/output dirs & shared-path feasibility (R13)
```bash
ls -ld <COMFY_DIR>/input <COMFY_DIR>/output <COMFY_DIR>/temp
df -h <COMFY_DIR>/output
echo "WSL path as seen from Windows:  \\\\wsl\$\\$WSL_DISTRO_NAME$(readlink -f <COMFY_DIR>/input | sed 's#/#\\#g')"
```

### B6. Auto-start after reboot / idle shutdown (R18)
```bash
crontab -l 2>/dev/null; systemctl list-units --type=service --state=running 2>/dev/null | grep -i comfy
grep -iE 'systemd|boot' /etc/wsl.conf 2>/dev/null
```

---

## C. ComfyUI HTTP API (GET-only; run **inside WSL**, or from Windows via `Invoke-RestMethod` — same URLs)

```bash
B=http://127.0.0.1:8188           # inside WSL; adjust only if §B2 shows a different bind/port
curl -sS $B/system_stats | tee ~/comfy-probe/system_stats.json | head -c 2000   # R05/R06: devices[].vram_total / vram_free field names
curl -sS $B/queue         | tee ~/comfy-probe/queue.json         | head -c 600
curl -sS "$B/history?max_items=3" > ~/comfy-probe/history_sample.json; wc -c ~/comfy-probe/history_sample.json
curl -sS $B/object_info   > ~/comfy-probe/object_info.json;        wc -c ~/comfy-probe/object_info.json
curl -sS $B/object_info/LoadImage | head -c 800         # lists files in input/
curl -sS $B/extensions    | head -c 800
```
Quick node discovery (R07, R09; read-only parse of the saved file):
```bash
python3 - <<'PY'
import json,os
d=json.load(open(os.path.expanduser('~/comfy-probe/object_info.json')))
print(len(d),"node classes")
for k in sorted(d):
    if any(s in k.lower() for s in ("minimax","video","audio","savevideo","loadvideo","loadaudio","vhs_")):
        print(k, "->", list(d[k].get("input",{}).get("required",{}).keys())[:12])
PY
```
**C4 — Learn the output shape (R09/R17):** after you generate one video **in the normal ComfyUI UI** (your usual manual run), capture its history entry:
```bash
curl -sS "$B/history?max_items=1" | python3 -m json.tool > ~/comfy-probe/last_history.json
python3 - <<'PY'
import json,os
h=json.load(open(os.path.expanduser('~/comfy-probe/last_history.json')))
for pid,e in h.items():
    print("prompt_id:",pid)
    for node,out in e.get("outputs",{}).items(): print(" node",node,"->",{k:v for k,v in out.items()})
PY
```
Then `ffprobe` that MP4 (if ffmpeg exists in WSL) to confirm audio streams: `ffprobe -v error -show_streams -of json <file>.mp4 | grep -E 'codec_type|channels|codec_name'`.

---

## D. Export your MiniMax H3 workflows in **API Format** (R07, R08, R16)

1. In ComfyUI frontend open your working **t2v** workflow (graph that you already run successfully).
2. Enable *Settings → Comfy → Dev mode* (or newer frontends: *Workflow menu → Export (API)*).
3. Click **Save (API Format)** / **Export (API)** → file like `minimax_h3_t2v.json`. It must be a flat object keyed by node ids, each with `class_type` and `inputs` (**not** a file containing `"nodes"` / `"links"` — that is UI format and the importer will reject it).
4. Repeat for **i2v** (with its `LoadImage` start/end image nodes) — and later **r2v**.
5. Optionally also *Save* (normal UI format) next to each export as a human reference.
6. Copy into the project (dev machine):
   ```
   <project>\workflows\_incoming\t2v\minimax_h3_t2v.api.json
   <project>\workflows\_incoming\i2v\minimax_h3_i2v.api.json
   <project>\workflows\_incoming\ui-reference\*.json     (optional)
   ```
7. Write down (or screenshot) for each workflow, in a `workflows/_incoming/NOTES.md`:
   - which nodes are the **prompt**, **seed**, **start/end image**, **duration/frames**, **size/aspect/megapixels**, **steps**, **save/output** nodes;
   - the maximum duration / resolution you consider valid (R16);
   - whether audio is muxed into the MP4 (R17).
   The agent will generate draft `descriptor.json` bindings from the export; you confirm them in the Template Import UI (dry-run shows exactly which `{nodeId}.{inputKey}` each logical field writes).

> Tip: export with values from a **known-good run**; the backend freezes this JSON and only overwrites the bound inputs.

---

## E. Result sheet (fill in and paste back)

| Item | Value |
|---|---|
| LAN IP / hostname (R01) | |
| WSL networking mode / portproxy (R02,R03) | |
| ComfyUI bind & port & flags (R04) | |
| GPU / VRAM / driver (R05) | |
| ComfyUI version/commit (R06) | |
| MiniMax node pack + commit (R07) | |
| `prompt_id` client-supplied? (R11) / interrupt scoped? (R12) | |
| Output history key + extension (R09) / audio muxed? (R17) | |
| Input dir + share feasible? (R13) | |
| Auto-start / sleep posture (R18) | |
| Workflows exported to `workflows/_incoming/` (R08) | |
