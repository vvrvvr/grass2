# VHSLab

Port of the YourHappyPlace (UE 5.1, level 0) camcorder look to URP (Unity 6.7).

## How to use
1. Open the scene you want, menu **VHSLab → Setup (active scene)**. It adds the `VHSLab` renderer feature to the active URP renderer (once), builds `Data/VHS_Level0_Profile.asset` and `Sky/VHS_Sky.mat` from `Data/level0_preset.json`, then adds a `VHSLab` object (global Volume) to the scene, sets the HDRI sky, turns off directional lights and fog, sets the camera FOV and adds `VHSHandheldCamera`. The scene is not saved.
2. Tweak numbers in `Data/level0_preset.json` → **VHSLab → Update profile from preset**, or edit the profile directly.
3. **VHSLab → Revert (active scene)** puts the scene back.
4. **VHSLab → Capture …** saves a 1920×1080 PNG to `<project>/VHSLab_Out/`.

## What the game does (extracted from the cooked files)
| Layer | UE value | Unity |
|---|---|---|
| Frame | camera constrained to 4:3, FOV 110° horizontal; on 1080p frames the picture is 1512 px wide (≈1.40) with a ~12 px soft fade at the side edges | crop to 1.40 + 12 px smoothstep fade in `VHS.shader`, vertical FOV 93.9° |
| LensDistortion (post material) | Intensity 0.3, AreaRadius 1, AreaFalloff 2 | pass "Lens" (reconstruction) |
| Sharpen2 (post material) | SharpenIntensity 5, Offset 5 px, Intensity 1 | pass "Sharpen" (reconstruction), tuned to 1.2 / 4 px |
| — | not in the game | pass "Soften" 3 px: Unity image is much crisper than the game's, sharpen on top of it gave ringing |
| P_DigiClamp (post material) | output always within 13…204 of 255 (measured on frames) | pass "Clamp" |
| Bloom | Intensity 250, dirt mask `lensDirt2` ×400, threshold default | Bloom + procedural dirt, tuned by eye |
| Exposure | auto, bias −8.84, max brightness 0 | fixed, tuned by eye |
| Color | contrast 1.2, gamma shadows/mid 1.48 | Color Adjustments / Lift Gamma Gain |
| Chromatic aberration | 1.56 | 0.35 |
| Vignette | 0.32 | 0.32 |
| Film grain | 1.0, mids 0.012, highlights 0.008, texel 0.768 | Film Grain Medium3 |
| Motion blur | amount 1.0, max 100 | Motion Blur camera only |
| Depth of field | focal distance 40 cm, sensor 30 mm | Bokeh, focus 0.4 m, 10.5 mm, f/4 |
| Sky / light | HDRI `mud_road_puresky` (color graded), sky light 16.96, one point light, no sun | Poly Haven `mud_road_puresky_2k.hdr` (CC0), skybox ambient |
| Camera | spring arm rotation lag 5, idle/walk/run Perlin shakes | `VHSHandheldCamera` (values from the BPs) |

`Textures/LensDirt_Procedural.png` is generated (`make_dirt.py` style: grey haze, soft out-of-focus dust discs, hair streaks, specks), modelled on the look of the game's lensDirt2, not copied from it.

The VHS passes are skipped in the Scene view by default (renderer feature → `Apply In Scene View`), the warp and crop made navigation and picking feel wrong. `VHSHandheldCamera` applies its sway only while the camera renders, so mouse-look scripts never see it.

## Status
First pass, matched by eye and by frame statistics against game level 0 (sky ≈ 87/118/184 vs game 96/123/164 RGB, blacks 13, same grain/edge energy).
Scenes: `Scenes/Backup_BeforeVHS.unity` (your scene before setup), `Scenes/Street_VHS.unity` (with VHSLab).
