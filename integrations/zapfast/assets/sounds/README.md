# WhatBar notification sounds

`alert.wav` and `receive.wav` are original procedural assets authored for the
WhatBar ZapFast compatibility build in 2026. They are synthesized entirely from
sine tones and envelopes by `generate-sounds.ps1`.

They do **not** derive from, sample, resample or contain any portion of the
Pidgin notification sounds or any other third-party recording.

- `alert.wav`: mono, 22050 Hz, 16-bit PCM, about 0.525 s, three rising pulses.
- `receive.wav`: stereo, 22050 Hz, 16-bit PCM, about 0.62 s, a two-note bell.

The formats and the `NotificationSound` mappings in ZapFast's `src/notify.rs`
are unchanged. The reconstruction overlay replaces the upstream `assets/sounds`
files after the patch series is applied.

License: MIT, as part of the WhatBar integration. The generated files may be
redistributed under the MIT license. Regenerate them with:

```powershell
pwsh -NoProfile -File generate-sounds.ps1
```

The generator is deterministic; the committed WAV files are the canonical
assets and are verified by `integrations/zapfast/upstream.lock`.
