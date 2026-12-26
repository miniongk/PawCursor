<div align="center">

# PawCursor 2.0

**In the stands, on the floor, or at your desk… how are you, Mayday fans? 💙**

Bring a kitten, Bubu and five bouncing balls to your Windows desktop. Move your mouse to start the show.

[简体中文](README.md) · [繁體中文](README.zh-Hant.md) · **English**

[Releases](https://github.com/miniongk/PawCursor/releases) · [See Studio](docs/studio-duo-en.png) · [Feedback](https://github.com/miniongk/PawCursor/issues)

<img src="docs/front-row.gif" width="1280" alt="Five colorful balls jump in a wave toward the pointer, reverse direction and send up a shower of hearts."/>

<sub>PawCursor animates the characters. The concert backdrop is just for the demo.</sub>

</div>

## Take your seat

**Windows 10/11 x64** · Single file · Offline

1. Look for the **2.0** Windows x64 ZIP in [Releases](https://github.com/miniongk/PawCursor/releases). The **1.x** releases are the original kitten-only edition.
2. Extract the ZIP and double-click `PawCursor.exe`. No installation needed. Press <kbd>Alt</kbd> + <kbd>P</kbd> to open or hide Studio.
3. Select a card under **Partners** and try it in the preview on the left. Press <kbd>Enter</kbd> or click **Use on desktop** to apply it. Press <kbd>Esc</kbd> to keep your current companion.

On the desktop, clicks pass through companions to the app underneath. Try moves in Studio’s preview to avoid clicking other windows.

## Start a wave

In Studio, choose **[Partners → Balls → All five](docs/studio-five-en.png)** and move your pointer into the preview on the left.

- **Over on the right!** Middle-click in the right half of the preview. Monster jumps first, followed by Guan, Ashin, Masa and Stone.
- **Encore!** Once Stone lands, middle-click in the left half. This time, Stone leads the way back.
- **Everybody together!** Right-click to get a heart from each of the five.

Press the wheel down for a middle click. If you roll it instead, they’ll roll too. On a trackpad, choose **Actions → Wave**.

## Who’s joining you today?

<div align="center">

<img src="docs/desktop-tour.gif" width="1240" alt="A calico pounces and swats. In Studio, Bubu cheers and all five balls roll. In Duo, Bubu vaults over a Siamese kitten and they share hearts before we switch back to the calico."/>

<sub>Watch the top right for key presses and mouse buttons. When the pointer turns back, Bubu jumps right over the kitten. The demo uses Studio in Simplified Chinese.</sub>

</div>

| Companion | Give this a try |
| --- | --- |
| **[Cats](docs/studio-cat-en.png)**<br>[12 coats](docs/coats.png) | Click left or right for a one-paw swat, or middle-click for both paws. Stroke the kitten’s head with the pointer and listen for a purr. |
| **[Bubu](docs/studio-bubu-en.png)**<br>23 looks | Pick the classic orange Bubu. Left-click and watch for the tiny grin on landing. Middle-click to see those starry eyes. |
| **[Balls](docs/studio-five-en.png)**<br>15 + 1 | Pick one of 15 solo looks or pin all five to a corner. A middle click makes a solo character cheer or sends a wave through the group. |
| **[Duo](docs/studio-duo-en.png)**<br>Fixed pair | Click **Chase** to watch the Siamese kitten run after the classic orange Bubu. When they settle, right-click for a heart from Bubu and a head tilt from the kitten. |

<details>
<summary><b>See Studio, pin a companion, switch back or try a toy cursor</b></summary>

![Studio in Duo mode, with a live preview on the left and Chase and Settle buttons on the right](docs/studio-duo-en.png)

- **Pick a spot.** Bubu and the balls can follow your mouse or stay in a corner. For a custom spot, keep Studio focused and move the pointer there without clicking. Press <kbd>F2</kbd> to mark the spot, then <kbd>Enter</kbd> to confirm.
- **Switch back.** Right-click the tray icon and choose **Back to**. While Studio is open, your desktop companions take a break. Only the preview responds.
- **Play with the kitten.** In solo cat mode, try the fish, yarn ball or laser under **Cursor**. Under **Actions**, preview grooming, kneading, a pounce or a triple swat.
- **Pause or quit.** Right-click the tray icon and choose **Pause** or **Quit PawCursor**. The × in Studio hides the window and discards unconfirmed selections.

</details>

<details>
<summary><b>Sound, screen sharing, languages and upgrades</b></summary>

- **No sound?** Click the [volume indicator](docs/studio-volume-en.png) in the top-right corner of the preview. Cats, Bubu, Balls and Duo have separate volume levels. Check the selected group, **Mute all**, **Pause** and the Windows volume mixer. The figures nap quietly.
- **Screen sharing.** Enable **Hide companions in screen captures** to hide the desktop overlay and pointer trail. Support varies by Windows version and capture tool. Try a short recording before sharing your screen.
- **Preferences.** Confirm changes to your companion, size and position. Volume, cursor and language settings take effect immediately. Studio supports English, Simplified Chinese, Traditional Chinese, Japanese and Korean.
- **Upgrading.** If a previous edition is running, use **Legacy app active · switch over** at the top of Studio. On first launch, PawCursor reads existing preferences and keeps its own copies in `%LOCALAPPDATA%\PawCursorFusion`. Animations and sounds run locally.

</details>

## Inspiration and credits

PawCursor began with the little kitten chasing a pointer in [Bitan’s Cat Cursor](https://www.catcursor.space/). We drew our own kitten, wrote a new animation system and added toy cursors, Studio and a two-companion chase. The two projects now look, move and play quite differently. We’re still grateful to Bitan for that first spark. If you enjoyed the idea, please [buy Cat Cursor and support its original creator](https://www.catcursor.space/).

This is an unofficial project for Mayday fans. The PawCursor code is available under the [MIT License](LICENSE). That license does not cover the Bubu and five-ball character designs, artwork, logos or images derived from them.

<details>
<summary><b>Building and testing on Windows</b></summary>

Open 64-bit PowerShell in the complete source directory containing `assets` and `sounds`. The build uses the .NET Framework 4.x compiler included with Windows.

```powershell
.\build.ps1 -Test
.\checks.ps1
```

The first command builds `bin\PawCursor.exe` and runs regression tests. The second checks input, sound cues, layouts and Duo movement. Tests run without moving your mouse or playing test sounds.

</details>

<details>
<summary><b>Support PawCursor and treat Mimi the hamster</b></summary>

If PawCursor made your day, a star on the repo would make ours. You can also use the codes below to support development and buy a snack for our hamster, Mimi. Thank you!

| WeChat Pay | Alipay |
| :---: | :---: |
| <img src="docs/sponsor_wechat.png" alt="WeChat Pay contribution code" width="180"/> | <img src="docs/sponsor_alipay.jpg" alt="Alipay contribution code" width="180"/> |

</details>

---

**Catch any confetti? We saved [your ticket stub](docs/ticket-en.png). 💙**

[![A Siamese kitten and a starry-eyed Bubu on your ticket. Desk section, row 03, seat 29. Alt + P for entry anytime. Same seat next time.](docs/ticket-en.png)](docs/ticket-en.png)
