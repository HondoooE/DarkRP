# Wiremod Assets

Source: https://github.com/wiremod/wire

License: Apache-2.0. See `ThirdParty/wiremod/LICENSE`.

Imported folders:

- `ThirdParty/wiremod/models`
- `ThirdParty/wiremod/materials`
- `ThirdParty/wiremod/sound`
- `ThirdParty/wiremod/resource/fonts`

These are Garry's Mod / Source 1 assets (`.mdl`, `.vvd`, `.vtx`, `.phy`, `.vmt`, `.vtf`).
They are vendored here as source material and need conversion before S&Box can load them as
Source 2 assets (`.vmdl`, `.vmat`, `.vtex`, `.vsnd`).

Initial device candidates:

- Button: `models/bull/dynamicbutton.mdl`
- Button variants: `models/bull/buttons/*.mdl`, `models/cheeze/buttons2/*_small.mdl`
- Lamp/indicator: `models/led.mdl`, `models/blacknecro/ledboard60.mdl`
- E2/chips: `models/beer/wiremod/gate_e2*.mdl`, `models/cheeze/wires/*.mdl`
- Ports/plugs: `models/wingf0x/*plug.mdl`, `models/wingf0x/*socket.mdl`

Converted first pass:

- `models/bull/dynamicbutton.mdl`
  - Decompiled source: `Assets/models/wiremod/source1_decompiled/dynamicbutton`
  - S&Box ModelDoc: `Assets/models/wiremod/button.vmdl`
  - Texture: `Assets/textures/wiremod/bull/dynamic_button_clean.png`
  - Material: `Assets/materials/wiremod/bull/dynamic_button_clean.vmat`
- `models/bull/buttons/toggle_switch.mdl`
  - Decompiled source: `Assets/models/wiremod/source1_decompiled/toggle_switch`
  - S&Box ModelDoc: `Assets/models/wiremod/button_toggle.vmdl`
  - Texture: `Assets/textures/wiremod/bull/buttons/toggle_switch.png`
  - Material: `Assets/materials/wiremod/bull/buttons/toggle_switch.vmat`
- `models/led.mdl`
  - Decompiled source: `Assets/models/wiremod/source1_decompiled/led`
  - S&Box ModelDoc: `Assets/models/wiremod/led.vmdl`
  - Texture: `Assets/textures/wiremod/models/black.png`
  - Material: `Assets/materials/wiremod/models/black.vmat`

Tools used locally:

- Crowbar 0.68 command-line fork for `.mdl` -> `.smd/.qc`
- VTFEdit Reloaded 2.1.10 `VTFCmd.exe` for `.vtf` -> `.png`
