<div align="center">

# 🏜️ Dune Drift

**An endless desert sandboarding game. Ride the dunes, chain backflips and race the sunset into night.**

<img src="media/gameplay.gif" width="720" alt="Dune Drift gameplay" />

### [⬇️ Download APK (Android)](https://github.com/smritinukula16/DuneDrift/releases/latest) &nbsp;·&nbsp; [▶️ Watch full gameplay](https://github.com/smritinukula16/DuneDrift/releases/latest/download/DuneDrift_Gameplay.mp4)

![Unity](https://img.shields.io/badge/Unity-6000.3.8f1-000000?logo=unity&logoColor=white)
![URP 2D](https://img.shields.io/badge/URP-2D%20Renderer-4B3787)
![C#](https://img.shields.io/badge/Language-C%23-512BD4)
![Platform](https://img.shields.io/badge/Platform-Android%20%7C%20macOS-3DDC84?logo=android&logoColor=white)
![Tests](https://img.shields.io/badge/PlayMode%20tests-49-2ea44f)

</div>

---

## 📸 Screenshots

| Main menu | Sunset run |
|:---:|:---:|
| <img src="media/title.jpg" width="420" alt="Main menu over the live desert" /> | <img src="media/sunset-run.jpg" width="420" alt="Clean landing at sunset" /> |
| **Twilight** | **Night backflip** |
| <img src="media/twilight.jpg" width="420" alt="Riding into purple twilight" /> | <img src="media/night-backflip.jpg" width="420" alt="Backflip under the moon" /> |

---

## ✨ Features

**Gameplay**
- 🏂 Momentum-based sandboarding physics: uphills bleed speed, downhills build it.
- 🔄 Hold to backflip in the air. Every landing is judged **Perfect / Good / Sloppy / Crash** by the board angle against the slope.
- 🔥 Combo multiplier (up to ×8) for chained flips, plus air-time and landing bonuses.
- 🪙 Coin trails and arcs, and fair obstacles (rocks, cacti, thorn brambles) that ramp up with distance.
- 🏆 Best score saved between sessions.

**World**
- 🌄 Endless, seeded procedural dunes that are smooth at every seam, with no impossible slopes.
- 🌗 A full day/night cycle (golden sunset → dusk → purple twilight → starry night) driving 2D lighting, sky, sun, moon and stars.
- 🏛️ 5-layer procedural parallax with distant ruins, mesas and atmospheric haze.
- 💨 Sand spray, landing dust, trick sparkles, wind and a cape that flutters with speed.

**Polish**
- 🎵 Original music and sound effects, all **synthesised from code**, so everything is royalty-free.
- 📱 Keyboard, mouse, touch and gamepad input, de-duplicated so they never double-jump.
- ⏸️ Main menu over the live desert, HUD, pause, settings (music / SFX / camera shake) and game-over screens.
- ✅ 49 automated PlayMode tests, including autopilot runs that prove every generated course is fair.

---

## 🎮 Controls

| Action | Touch | Keyboard / Mouse | Gamepad |
|---|---|---|---|
| Start / jump | Tap | Space, W, ↑ or left click | South (A / ✕) |
| Backflip | **Hold** while in the air | **Hold** the jump input | Hold South |
| Pause | ⏸ button (top right) | Esc / P | Start |
| Retry | Retry button, or tap on Game Over | R, or Space on Game Over | Select |

---

## 📲 Install the APK on Android

1. Open the [latest release](https://github.com/smritinukula16/DuneDrift/releases/latest) on your phone and download **`DuneDrift.apk`**.
2. Open the downloaded file. If Android asks, allow your browser or file manager to **install unknown apps**
   (Settings → Apps → *your browser* → Install unknown apps → Allow).
3. Tap **Install**, then open **Dune Drift**. The game plays in landscape.

> Requires Android 8.0 (API 26) or newer on an ARM64 device. A macOS build is also attached to the release.

---

## 🛠️ Tech stack

| | |
|---|---|
| Engine | **Unity 6** (6000.3.8f1) |
| Rendering | URP 17 with the **2D Renderer**, Global Light 2D, linear colour space |
| Language | **C#** (runtime, editor tooling and tests in separate assemblies) |
| Input | Unity **Input System** (keyboard, mouse, touch, gamepad) |
| Physics | Rigidbody2D + EdgeCollider2D terrain chunks |
| Testing | Unity Test Framework (PlayMode) |
| Builds | Android (IL2CPP, ARM64) and macOS |
| Fonts | Josefin Sans and Poppins (SIL OFL 1.1) |

### Project structure
```
Assets/
  Scripts/        Core, Player, World (terrain), Gameplay, Visuals, Audio, Camera, UI
  Editor/         Scene builder, procedural art and audio synthesiser, build script
  Tests/PlayMode/ End-to-end gameplay, terrain, input, visuals and fairness tests
  Art/ Audio/ Materials/ Prefabs/ Scenes/ Settings/
```

### Run it locally
1. Clone the repo and open the folder in **Unity Hub** with Unity **6000.3.8f1** (add Android Build Support to build the APK).
2. Open `Assets/Scenes/Gameplay.unity` and press **Play**.
3. Build from the menu **Dune Drift ▸ Build ▸ Android / macOS**.

---

## 👩‍💻 My role

I designed and built Dune Drift solo, end to end:
- **Gameplay programming:** the momentum physics, jump and backflip system, landing judgement, scoring and combos, and the game state flow.
- **Procedural generation:** the seeded dune terrain, chunk streaming and pooling, and the course director that places coins and obstacles fairly.
- **Art direction and visuals:** the minimalist desert style, day/night atmosphere, parallax layers, particles and rider animation, all generated procedurally and original.
- **Audio:** a code-based synthesiser for the music loop, ambience and every sound effect.
- **UI/UX and QA:** menus, HUD and settings for every screen ratio, plus an automated PlayMode test suite.
