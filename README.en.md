<div align="center">

# 🐾 PawCursor

**A Pure C# Real-Time 3D Desktop Kitten for Windows**  
Offline Single-File · Zero Dependencies · Transparent Click-Through · Auto-Hidden in Screen Captures

[简体中文](README.md) · **English**

[![Release](https://img.shields.io/badge/Release-v1.5.5-E87A2E?style=for-the-badge)](https://github.com/miniongk/PawCursor/releases/latest)
[![Platform](https://img.shields.io/badge/Windows-10%20%2F%2011%20x64-0078D6?style=for-the-badge&logo=windows)](https://github.com/miniongk/PawCursor/releases/latest)
[![Runtime](https://img.shields.io/badge/Pure%20C%23-Zero%20Deps-512BD4?style=for-the-badge)](src/)
[![Languages](https://img.shields.io/badge/i18n-5%20Languages-2EA043?style=for-the-badge)](src/Locale.cs)
[![License](https://img.shields.io/badge/License-MIT-6E7681?style=for-the-badge)](LICENSE)

<br/>

**[⬇️ Download Windows x64 (v1.5.5)](https://github.com/miniongk/PawCursor/releases/latest/download/PawCursor-win-x64.zip)** &nbsp;·&nbsp; [📦 Releases](https://github.com/miniongk/PawCursor/releases) &nbsp;·&nbsp; [🐞 Issues & Ideas](https://github.com/miniongk/PawCursor/issues)

<br/>

<img src="docs/actions.gif" alt="A Siamese kitten runs, pounces, bats at the pointer with both paws, leans into a head scratch and gives chase again" width="1200"/>

<sub>Choreographed with PawCursor’s animation engine. The camera follows the chase and holds still while the kitten sits. Your desktop stays still.</sub>

</div>

## Inspiration and thanks

Bitan’s **Cat Cursor** inspired PawCursor. Watching that little cat chase the pointer and settle down for a nap made us want a companion like that on our own Windows desktops.

Since then, PawCursor has grown its own animation system, 12 coats, interactive cursor toys and the Studio control panel. The two products now differ considerably in features and how you interact with them. We’re grateful to Bitan for the idea that got us started.

If you enjoy the idea, please [support Bitan by buying the original Cat Cursor on its official website](https://www.catcursor.space/).

## Play with your kitten

Move the pointer away to coax your kitten into a run and a pounce. Once it sits down, gently stroke its head. Click the left, right or middle button for a left, right or two-paw swat. Leave the pointer still and you might catch the kitten washing its face, kneading or batting at an imaginary butterfly.

**v1.5.5** adds two soft swishes as the kitten washes its face, a purr while kneading, a soft thump on landing and a chirp as it yawns.

---

## 🐱 12 Seamless 3D Plush Coats

Real-time articulated 3D projection with **C1 polynomial smooth-max limb fusion** eliminates shoulder and hip creases while flowing every stripe, saddle, shaded tipping, and bicolor patch continuously across the body:

<div align="center">
  <img src="docs/coats.png" alt="12 coats: Black Cat, Orange Tabby, White Heart, Calico, Silver Tabby, Mackerel Tabby, Siamese, Tuxedo Cat, Ragdoll, British Blue, Golden Shaded, and Silver Shaded" width="900"/>
</div>

---

## 🎛️ PawCursor Studio Control Panel

No more clunky taskbar right-click menus! Press **`Alt + P`** anytime (or `Alt + Middle-Click`, or click the tray icon) to open the frameless rounded Studio window:

- **Live 60fps 3D Interactive Stage** on the left — preview coats, toy cursors, gestures, and live eye-tracking
- Clean 4-tab layout for **12 Coats (+ Surprise Me) & Size / Toy Cursor Pointers (Laser Dot, Dried Fish, Yarn Ball, Feather, Toy Mouse & Custom Import) / 12 Action Previews / Volume, Yarn, Capture Hide & 5 Languages**
- Automatic **Windows Light & Dark theme** adaptation and crisp **100%–200% multi-monitor HiDPI** rendering

<div align="center">
  <img src="docs/studio.png" alt="PawCursor Studio Light (Chinese) and Dark (English) mode showcase" width="900"/>
</div>

---

## ✨ Highlights

| Area | What Makes It Special |
| --- | --- |
| 🎨 **Pure C# 3D Engine** | Single-file offline executable with zero WebView2/runtime installs; smooth-max plush limb fusion, sub-millisecond direct renderer (`0.88 ms/frame`) & true 3D Z-buffered yarn ball |
| 🎯 **Toy Cursor Pointers** | Turn your Windows main cursor into a **Laser Dot (with optional dynamic glow trail), Dried Fish, Yarn Ball, Feather Toy, Toy Mouse**, or custom `.cur/.ico/.png` — with live feline toy reactions and automatic restore on exit/pause |
| 👀 **True Feline Expressions** | **Dynamic hunter pupil dilation** (relaxed vertical almond vs. excited boba orbs), irregular natural blinking & affectionate slow-blinks, independent ear flicks & spring ear physics |
| 🏃 **Liquid-Cat Dynamics** | Unified Walk → Trot → Gallop blendspace, **head-first wave turning** (head → shoulders → hips → rudder tail), high-speed brake dip & organic rest-distance variation |
| 🙈 **Invisible in Screen Capture** | Powered by native Windows `WDA_EXCLUDEFROMCAPTURE` — stays visible on your monitor while automatically hiding from screenshots, recordings & screen shares (toggleable anytime) |
| 🌐 **5 Built-in Languages** | **简体中文, 繁體中文, English, 日本語, 한국어** — auto-detects Windows locale on first launch and switches live without restarting |

---

## 🎮 Interactive Guide

| Your Input | Kitten Reaction |
| --- | --- |
| **Gently stroke kitten's head / back** | Stops, closes eyes into happy crescents, leans cheek into your cursor, raises a question-mark tail, purrs & floats hearts |
| **Move mouse slowly / briskly** | Smoothly blends between calm walking, light trotting & full galloping with anti-slip footwork |
| **Move mouse very far away** | Sprints into striking range, then probabilistically pauses in a hunter crouch and leaps parabolically onto your cursor |
| **Dart cursor rapidly right onto resting cat** | Rare Easter egg: startled arched-back mini-hop, airplane ears, puffed tail & dilated hunter pupils |
| **Left / Right / Middle click** | Winds up left, right, or both paws and arc-swats onto cursor with sound & comic impact rays |
| **Left-click & drag** | Crouches and playfully bats a rolling pink yarn ball (toggleable in Studio) |
| **Scroll mouse wheel** | Tucks into a ball and somersault-rolls |
| **Press volume keys** | Looks up, meows aloud & pops a `MEOW!` speech bubble |
| **Gentle / Rapid mouse shake** | Happy 360° spin with hearts / Dizzy tumble onto belly with orbiting stars |
| **Pause mouse** | Keeps natural arrival angle → sits (watches nearby cursor moves; occasionally washes, kneads, pokes, scratches ear or bats invisible butterflies) → curls up & sleeps (`Zzz`) |
| **Tiny nudge vs. clear move while asleep** | Tiny nudge triggers a lazy ear-twitch & eye-slit peek; moving away wakes it with a big stretch & yawn |

---

## 🚀 Getting Started

1. Download [**`PawCursor-win-x64.zip`**](https://github.com/miniongk/PawCursor/releases/latest/download/PawCursor-win-x64.zip) (Windows 10 / 11 x64, uses built-in .NET Framework 4.8).
2. Extract and double-click **`PawCursor.exe`** — no installer, no admin privileges required.
3. Press **`Alt + P`** (or **`Alt + Middle-Click`**, or click the tray icon) anytime to open **PawCursor Studio**:
   - Closing the panel (`×` or `Esc`) hides the window while your kitten stays active on the desktop.
   - Click **Quit PawCursor** (or double-click the tray icon) to exit completely.

---

## 🔒 Audio & Privacy

Default volume is `35%` and can be muted anytime. If all interactions are silent, check the Windows mute setting, output device and Volume Mixer, then press Alt + P to check the app volume. PawCursor listens solely to local pointer movement, scroll wheel, volume keys, and cursor busy state. Everything is rendered and played 100% locally — **zero telemetry, zero network requests, zero Registry edits, and zero startup entries**. Toy cursors replace only the in-memory main arrow while active and automatically restore your Windows default cursor on pause or exit.

Preferences are saved in `%LOCALAPPDATA%\PawCursor\settings.txt`.

---

## ☕ Support PawCursor development

If PawCursor brightens your day, a **Star ⭐** is always welcome. The donation codes below support the development of PawCursor. Thank you!

<div align="center">
  <table>
    <tr>
      <td align="center" width="240">
        <img src="docs/sponsor_wechat.png" alt="WeChat Pay QR Code" height="270"/><br/>
        <b>💚 WeChat Pay</b>
      </td>
      <td align="center" width="240">
        <img src="docs/sponsor_alipay.jpg" alt="Alipay QR Code" height="270"/><br/>
        <b>💙 Alipay</b>
      </td>
    </tr>
  </table>
</div>

---

<details>
<summary><b>🛠️ Building Locally, Deterministic Testing & Architecture (Click to expand)</b></summary>

### Build & Test

Run from 64-bit Windows PowerShell in the repository root using the built-in 64-bit `.NET Framework` compiler:

```powershell
.\build.ps1 -Test
.\bin\PawCursor.exe
```

The automated test renders **800 deterministic frames** in a hidden window and silently verifies all 12 coats, 16 core actions, timed left/right/both paw impacts, yarn dragging, queued meow during fall, 11 audio cues, and all 5 UI locales across `100%–200%` physical DPI snapshots. Additional tests simulate ordinary input at 30, 60 and 120 Hz, including long chases on a 4K display, direction changes, waking up, busy pointers, all 12 Studio actions and their sound triggers, triple swats, muting, gesture transitions, petting, 17 rapid clicks, recovery from a roll and paw placement. Set `PAWCURSOR_TEST_FRAMES` to an existing empty directory to export every frame as PNG.

### Project Layout

- **Window, Studio UI & Localization**: [Desktop.cs](src/Desktop.cs), [StudioWindow.cs](src/StudioWindow.cs), [Locale.cs](src/Locale.cs), [Effects.cs](src/Effects.cs)
- **Pure C# 3D Surface & Fur Renderer**: [Posture.cs](src/Posture.cs), [Cat.cs](src/Cat.cs), [Surface.cs](src/Surface.cs), [Fur.cs](src/Fur.cs), [Accents.cs](src/Accents.cs)
- **Chasing Physics, Gait Blendspace & State Machine**: [Movement.cs](src/Movement.cs), [Gestures.cs](src/Gestures.cs), [Pursuit.cs](src/Pursuit.cs), [Footwork.cs](src/Footwork.cs), [Kitten.cs](src/Kitten.cs), [Renderer.cs](src/Renderer.cs)

Pure C# implementation released under the [MIT License](LICENSE).

</details>
