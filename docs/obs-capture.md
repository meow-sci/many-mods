---
type: How-to
title: Record KSA with game audio in OBS on Windows
description: Capture a single KSA window with its own audio, verify the recording and return OBS to its previous state.
tags: [harness, obs, audio, video, windows]
resource: ../harness/src/KsaAgent/Video/
generated: { by: OpenAI Codex, at: 2027-01-01T14:55:00Z }
status: stable
---

# Record KSA with game audio in OBS on Windows

**Two settings control sound.** The harness defaults KSA's `audio.masterVolume` to zero. OBS also needs
`capture_audio` enabled on the Windows Window Capture source **after each `video start`**. The harness
resets the source settings when it selects the window. Even a silent OBS recording can have an AAC stream.

This worked on Windows 11 with OBS 33.1.0, obs-websocket 5.7.6, an already running OBS and the
[game test harness](test-harness.md). A 24.5-second take produced 1920×1080 H.264 at 30 fps with audible
game sound. The procedure uses the game's process audio only. Leave desktop audio, microphones,
system volume and the user's own OBS sources alone.

## Prepare the take

Run PowerShell from the repository root. Use Node 24, FFmpeg and ffprobe on PATH. Check
`.\harness\ksa-agent.cmd video setup` and the [harness video guide](../harness/docs/HARNESS.md#video).
Use an idle OBS with WebSocket enabled. If OBS reports `obs_busy`, leave the existing output alone.
The helper below uses an existing unauthenticated loopback server on port 4455. If OBS requires
authentication, use an authenticated v5 client for the same requests. Keep authentication enabled.

Use a separate instance and an ignored layer. The example below builds one mod. Substitute the mod ID
and solution path and include any dependencies, vehicles or content needed from its `ksa-agent.json`.
Layer paths are relative to the layer file. An explicit `--mod` or `KSA_AGENT_MOD` can select a different
layer, so omit both and check `paths`. Save the following as `artifacts/capture.json`.

```json
{
  "mods": [{ "id": "dance-party", "solution": "../mods/dance-party/DanceParty.slnx" }],
  "video": { "window": "Kitten Space Agency" },
  "profiles": {
    "high": {
      "settings": {
        "audio.masterVolume": 65,
        "interface.frameStatistics": false,
        "display.width": 1920,
        "display.height": 1080
      },
      "env": { "KSA_AGENT_FPS": "60", "KSA_AGENT_IDLE_FPS": "60" }
    }
  }
}
```

Use a unique title prefix in `video.window` when running multiple instances. Keep the relevant KSA
audio channels audible. The idle cap above prevents the default 4 fps idle pacing during quiet shots.
If changing a running game instead, save `call bridge.pacing` and restore its values after the take.

```powershell
$agent = '.\harness\ksa-agent.cmd'
$session = '--config','artifacts/capture.json','--instance','media'
& $agent @session paths
& $agent @session setup --profile high  # Once for a new instance
& $agent @session launch --build --profile high
```

Stage the shot and leave the game window unminimized. Plan a short trial with a distinct sound,
such as a click between two quiet intervals, before recording a full sequence.

## Enable audio on the selected source

Save this as `.harness/obs-audio.mjs`. It checks that OBS is recording in the harness collection,
matches the window selected by the harness, and updates only that source. `overlay: true` preserves
the window selection and cursor settings. `method: 2` and `priority: 0` are the Windows capture
and title-match settings used in the successful takes. Other capture kinds need separate validation.

```js
import { once } from 'node:events';

const title = process.argv[2];
if (!title?.startsWith('Kitten Space Agency')) throw Error('Expected the KSA window title');
const ws = new WebSocket('ws://127.0.0.1:4455');
const timeout = setTimeout(() => { console.error('OBS timed out'); process.exit(1); }, 15000);
const receive = async () => JSON.parse((await once(ws, 'message'))[0].data);
const send = (op, d) => ws.send(JSON.stringify({ op, d }));
let seq = 0;
async function call(requestType, requestData = {}) {
  const requestId = String(++seq);
  send(6, { requestType, requestData, requestId });
  const { op, d } = await receive();
  if (op !== 7 || d.requestId !== requestId || !d.requestStatus.result)
    throw Error(requestType + ' failed ' + JSON.stringify(d.requestStatus));
  return d.responseData;
}
try {
  const hello = await receive();
  if (hello.op !== 0 || hello.d.authentication) throw Error('Check OBS connection and authentication');
  send(1, { rpcVersion: 1, eventSubscriptions: 0 });
  if ((await receive()).op !== 2) throw Error('OBS identification failed');
  const collection = (await call('GetSceneCollectionList')).currentSceneCollectionName;
  if (collection !== 'ksa-agent' || !(await call('GetRecordStatus')).outputActive)
    throw Error('Expected an active harness recording');
  const { inputs } = await call('GetInputList');
  const inputName = 'ksa-agent game window';
  if (inputs.length !== 1 || inputs[0].inputName !== inputName || inputs[0].inputKind !== 'window_capture')
    throw Error('Unexpected OBS source');
  const settings = async () => (await call('GetInputSettings', { inputName })).inputSettings;
  const before = await settings();
  if (!before.window?.startsWith(title + ':')) throw Error('KSA window mismatch');
  await call('SetInputSettings', {
    inputName, overlay: true, inputSettings: { capture_audio: true, method: 2, priority: 0 }
  });
  await new Promise(resolve => setTimeout(resolve, 1600));
  const after = await settings();
  if (!after.capture_audio || after.window !== before.window)
    throw Error('Check the OBS source and audio support');
  console.log('Window audio enabled for', title);
} finally {
  clearTimeout(timeout);
  ws.close();
}
```

## Record and restore

Use `video start` and `video stop` separately so there is time to enable audio before the action.
Keep the same config and instance throughout. Replace the wait below with the scenario or bridge
commands for the take. The recording includes setup time, so trim the lead-in when editing.

```powershell
$clip = ".harness/out/video/take-$(Get-Date -Format yyyyMMdd-HHmmss).mkv"
$start = & $agent @session video start --fps 30 --out $clip | ConvertFrom-Json
if ($LASTEXITCODE -ne 0 -or !$start.recording) { throw 'Check video start output' }
try {
    $start.source
    node .harness/obs-audio.mjs $start.source.window
    if ($LASTEXITCODE -ne 0) { throw 'OBS audio setup failed' }
    Start-Sleep -Seconds 8  # Trigger the sound in the game during this trial
} finally {
    & $agent @session video stop
}
```

`inputs.audioInputs: 0` on start counts separate audio inputs. Window audio uses the existing
source. Check the reported game PID, window title and dimensions. On stop check `file.path`,
`restored.profile` and `restored.sceneCollection`. OBS already running before the take stays open.
If interrupted during your capture, run `& $agent @session video stop` again for recovery. Preserve
`.harness/video/session.json` until cleanup succeeds. When finished, use `& $agent @session stop`
only for the game instance you launched.

## Verify the saved file

```powershell
ffprobe -v error -show_entries stream=codec_name,width,height,avg_frame_rate,channels:format=duration,size $clip
ffmpeg -hide_banner -i $clip -map 0:a:0 -af volumedetect -f null -
ffmpeg -v error -ss 3 -i $clip -frames:v 1 "$clip.png"
```

Inspect the frame and listen for the cue at the matching moment. A missing stream, silence or a
peak near the noise floor (often about −91 dB with `volumedetect`) calls for another trial.
For comparison, the 24.5-second capture measured −32.9 dB mean and −15.1 dB peak.
Check KSA's master and channel volumes, the window title and the source's `capture_audio` flag.
For a black picture or the wrong window, check the chosen instance and preview again after the
source settles. For jerky motion check `call bridge.pacing`. Keep raw takes in ignored storage.
