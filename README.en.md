<div align="center">

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="assets/brand/pawcursor-horizontal-dark.png"/>
  <img src="assets/brand/pawcursor-horizontal.png" width="272" alt="PawCursor"/>
</picture>

**PawCursor · Desktop companions**

Let a calico chase your cursor, give a red fox a beret, or keep a hamster in the corner of your screen for snack breaks.

[简体中文](README.md) · [繁體中文](README.zh-Hant.md) · **English**

**[Windows 2.4.1 installer](https://github.com/miniongk/PawCursor/releases/download/v2.4.1/PawCursor-2.4.1-Windows-x64.msi) · [Portable ZIP](https://github.com/miniongk/PawCursor/releases/download/v2.4.1/PawCursor-win-x64.zip) · [macOS 2.4.1 DMG](https://github.com/miniongk/PawCursor/releases/download/v2.4.1/PawCursor-2.4.1-macOS-Universal.dmg) · [Mac guide](macos/README.md) · [Linux 2.4.1 downloads & guide](linux/README.md#linux-quick-start)**

[Releases](https://github.com/miniongk/PawCursor/releases) · [Gitee downloads](https://gitee.com/miniongk/PawCursor/releases/tag/v2.4.1) · [See Studio](docs/studio-friends-en.png) · [Feedback](https://github.com/miniongk/PawCursor/issues)

</div>

## Who’s joining you today?

<div align="center">

<img src="docs/desktop-tour-en.gif" width="1240" alt="PawCursor in Smart mode. A calico waits while you select text and follows when you release the mouse button. As the note scrolls, the pointer stays still and the cat moves into the space below the text."/>

<sub>Watch the blue pointer as the note scrolls. It stays put while the calico makes room for the text. This demo uses <a href="docs/studio-smart-en.png">Prefer clear areas nearby</a>, which is off by default.</sub>

</div>

Pick a companion in [Friends](docs/studio-friends-en.png) and move your pointer into the preview on the left to play. Choose from 89 designs across 14 animal groups, from cats and Shibas to geckos and frogs.

| Companion | Give this a try |
| --- | --- |
| **[Cats & Red Panda](docs/studio-cat-en.png)** | Left-click or right-click for a one-paw swat, or middle-click for both paws. Stroke the kitten’s head with the pointer and listen for a purr. |
| **[Hamsters](docs/studio-hamster-en.png)** | Choose from five species, try short or long fur and watch your hamster nibble a snack. |
| **[Ferrets and weasels](docs/studio-ferret-en.png)** | Watch a low scamper turn into an upright peek. |
| **[Birds](docs/studio-bird-en.png)** | Watch a duck waddle, then listen to the different calls of a parrot, a sparrow and a crow. |
| **[Red fox](docs/studio-wear-en.png)** | Try a red beret with a green scarf, then swap the scarf for a bow tie. |
| **[Bubu](docs/studio-bubu-en.png) and [Balls](docs/studio-five-en.png)** | Left-click to see Bubu grin on landing. Choose **All five** and middle-click on either side of the preview to change the direction of [the wave](docs/front-row.gif). |
| **[Duo](docs/studio-duo-en.png)** | Choose **Chase** to watch the Siamese kitten run after the orange Bubu. Right-click for a heart from Bubu and a head tilt from the kitten. |

[13 cats and a red panda](docs/coats.png) · [Ferrets, weasels and birds](docs/friends.png) · [Red Panda and Cameo Maine Coon in motion](docs/new-friends.gif)

## Choose how your companion follows you

Select the [current mode](docs/studio-mode-en.png) at the bottom of **Friends** to switch modes.

- **Classic (2.4.1)** keeps your companion close to the pointer. Your kitten changes sides as you turn, faces you when you pause, and swats toward the spot you click.
- **Smart** gives you room to work. Your kitten waits while you select text and swats when you release a click. Flick the pointer away and stop to coax the kitten into a running pounce.
- **Playful** lets your companion run after the pointer. Try scrolling continuously or circling the kitten to see if it gets dizzy.
- **Rest in place** gives your companion a corner to blink and nap in. Choose **Place freely** to pick a spot anywhere on screen.

**[Pointer settings for Classic](docs/studio-guard-en.png)** let you choose what happens over text and resize handles. Open **Settings → Pointer** on Windows or **Settings** on Mac and choose **Hide briefly** (the default), **Step aside** or **Stay close**. When you start a text selection, your companion waits for you to release the button. When you start dragging with the arrow, it can follow you across text. Pointer clearance, selection protection and click markers have separate switches.

**Play with yarn in Smart mode.** Enable the yarn ball under **Cursor**. On an empty spot with a normal arrow pointer, hold the left button still for at least half a second and release. Your kitten briefly plays with the ball at its paws. Short clicks still get a swat. Dragging, text selection and reduced motion suppress the gesture. It requires a known cursor shape, so it is unavailable on Wayland and unnamed X11 cursors. **Prefer clear areas nearby** is optional.

**Smart distance** can be adjusted in [Settings](docs/studio-smart-en.png). Choose Close, Medium or Extra space.

**Prefer clear areas nearby** is experimental and off by default. In Smart mode, it helps your companion find a clear spot when the pointer stops. On Windows, macOS and Linux X11, it samples colors in a small area around the pointer as needed, at most once per second. Processing stays on your device. No images are saved or uploaded. macOS requires Screen Recording permission for this option. Wayland and XWayland use no screen sampling.

## Customize colors and accessories

Choose a group and a preset in **Friends**. Edit individual [markings](docs/studio-pattern-en.png), then try [scarves and hats](docs/studio-wear-en.png). Check the side and back views before saving. Prefer a softer edge? Turn off **Body outline** in Settings.

Want to make a companion of your own? See the [local authoring guide in Chinese](tools/animals/README.md).

## Download and get started

**Windows 10/11 x64** · 2.4.1 · Installer or portable ZIP

1. Run the [Windows installer](https://github.com/miniongk/PawCursor/releases/download/v2.4.1/PawCursor-2.4.1-Windows-x64.msi) and open PawCursor from the desktop. For the [portable ZIP](https://github.com/miniongk/PawCursor/releases/download/v2.4.1/PawCursor-win-x64.zip), extract the whole folder and run `PawCursor.exe` with the DLLs and `Content` next to it.
2. Press <kbd>Alt</kbd> + <kbd>P</kbd> to open or hide Studio.
3. Choose a preset in **Friends**. Try it in the preview on the left. Press <kbd>Enter</kbd> to apply it or <kbd>Esc</kbd> to keep your current companion.

On the desktop, clicks pass through companions to the app underneath. Try moves in Studio’s preview to avoid clicking other windows.

**macOS 14 or later** · 2.4.1 · Universal for Apple silicon and Intel · Offline

Open the [DMG](https://github.com/miniongk/PawCursor/releases/download/v2.4.1/PawCursor-2.4.1-macOS-Universal.dmg) and drag PawCursor to Applications. Press <kbd>⌥</kbd> + <kbd>P</kbd> or use the menu bar paw to open Studio. Option-click acts as a middle click.

The Mac build is ad hoc signed and has not been notarized by Apple. Read [Apple’s guidance](https://support.apple.com/en-us/102445) before opening. See the [Mac Studio preview](docs/studio-mac.png).

**Linux** · 2.4.1 · x64 and ARM64 · Offline

- x64 (`x86_64`) · [DEB](https://github.com/miniongk/PawCursor/releases/download/v2.4.1/pawcursor_2.4.1_amd64.deb) · [tar.gz](https://github.com/miniongk/PawCursor/releases/download/v2.4.1/PawCursor-2.4.1-Linux-x64.tar.gz) · [RPM](https://github.com/miniongk/PawCursor/releases/download/v2.4.1/pawcursor-2.4.1-1.x86_64.rpm)
- ARM64 (`aarch64`) · [DEB](https://github.com/miniongk/PawCursor/releases/download/v2.4.1/pawcursor_2.4.1_arm64.deb) · [tar.gz](https://github.com/miniongk/PawCursor/releases/download/v2.4.1/PawCursor-2.4.1-Linux-arm64.tar.gz) · [RPM](https://github.com/miniongk/PawCursor/releases/download/v2.4.1/pawcursor-2.4.1-1.aarch64.rpm)

Choose a partner, select **Use on desktop** and launch PawCursor again to reopen Studio. X11 supports desktop-wide tracking and click-through. On Wayland you can use the interactive window or an overlay where supported. Tracking across apps requires desktop integration. [Installation and extensions](linux/README.md#linux-quick-start) · [Linux Studio preview](docs/linux-studio-en.png)

## App and companion updates

On 2.3 or earlier, quit PawCursor from the tray and install 2.4.1 manually once. On 2.4.0, right-click the tray paw and check for an app update.

If the window title says **Runtime Lab**, you are using the preview channel. Run the MSI above to install the stable app or open **PawCursor** if it is already installed. The two editions store preferences separately.

- **App updates** download after you confirm. Follow the system installer after verification. To stay portable on Windows, download and extract the new ZIP manually.
- **Companion updates** can refresh supported looks and sounds while the app is running. Your outfits stay in place. Check manually to discover newly available companions.

Animation and audio work offline. The app checks for updates to the app and companions once a day by default. It tries Gitee first when your system region is mainland China and GitHub first elsewhere. On Windows, right-click the tray paw to check manually, switch sources or turn off automatic checks.

On macOS and Linux, check for updates in **Settings**. X11 recognizes named text and precision cursors. On Wayland, drag protection depends on the desktop integration providing button states.

<details>
<summary><b>Windows · See Studio, pin a companion, switch back or try a toy cursor</b></summary>

![Studio in Duo mode, with a live preview on the left and Chase and Settle buttons on the right](docs/studio-duo-en.png)

- **Pick a spot.** Every companion can stay in a corner. For a custom spot, keep Studio focused and move the pointer there without clicking. Press <kbd>F2</kbd> to mark the spot, then <kbd>Enter</kbd> to confirm.
- **Switch back.** Right-click the tray icon and choose **Back to**. While Studio is open, your desktop companions take a break. Only the preview responds.
- **Try a toy.** With a cat or the red panda selected, try the fish, yarn ball or laser under **Cursor**. Under **Actions**, preview grooming, kneading, a pounce or a triple swat.
- **Pause or quit.** Press <kbd>Alt</kbd> + <kbd>Shift</kbd> + <kbd>P</kbd> to pause or resume. Change the shortcut or reduce motion in **Settings → Focus & shortcuts**. Right-click the tray icon to quit PawCursor.

</details>

<details>
<summary><b>Windows · Sound, screen sharing, languages and upgrades</b></summary>

- **No sound?** Click the [volume indicator](docs/studio-volume-en.png) in the top-right corner of the preview. Animals have distinct sounds and share a volume control. Bubu, Balls and Duo each have their own. Check the selected group, **Mute all**, **Pause** and the Windows volume mixer. The figures nap quietly.
- **Screen sharing.** Enable **Hide companions in screen captures** to hide the desktop overlay and pointer trail. Support varies by Windows version and capture tool. Try a short recording before sharing your screen.
- **Preferences.** Confirm changes to your companion, size and position. Volume, cursor and language settings take effect immediately. Studio supports English, Simplified Chinese, Traditional Chinese, Japanese and Korean.
- **Upgrading.** Quit the running copy from the tray before starting 2.4.1. The release uses your saved preferences in `%LOCALAPPDATA%\PawCursorFusion`. Earlier kernel previews use a separate settings folder.

</details>

## Inspiration and credits

The kitten chasing a pointer in [Bitan Paul’s Cat Cursor](https://www.catcursor.space/) inspired PawCursor. We drew our own kitten, wrote our own animation system and added more companions, toy cursors and a two-companion chase. The two projects now look, move and play quite differently. Thank you, Bitan, for the original inspiration. You can [buy Cat Cursor and support its creator](https://www.catcursor.space/).

## Code license and character artwork

For revisions after the v2.3.0 tag, the code is source-available under [MIT + NO CLAUDE (MITNC-1.0)](LICENSE). Section 2 excludes Anthropic and other specified parties. See Section 2(c) for independent users and their choice of tools. Keep the full license when redistributing. Releases through 2.3.0 retain their original licenses.

The Bubu and Balls interactions are unofficial fan creations. The code license does not cover the Bubu, five-ball or Milk Frog character designs, artwork, logos or derivative images. See [NOTICE.txt](NOTICE.txt) for details.

<details>
<summary><b>Building and testing on Windows</b></summary>

Open 64-bit PowerShell in the repository root with .NET Framework 4.8, Python 3.12, Rust 1.95 and Visual Studio C++ Build Tools installed.

```powershell
.\build.ps1 -Test
```

Run `bin\PawCursor.exe` with its DLLs and `Content` directory. Tests cover movement, Studio, sound and update consent.

</details>

<details>
<summary><b>Support PawCursor and treat Mimi the hamster</b></summary>

If PawCursor made your day, a star on the repo would make ours. You can also use the codes below to support development and buy a snack for our hamster, Mimi. Thank you!

| WeChat Pay | Alipay |
| :---: | :---: |
| <img src="docs/sponsor_wechat.png" alt="WeChat Pay contribution code" width="180"/> | <img src="docs/sponsor_alipay.jpg" alt="Alipay contribution code" width="180"/> |

</details>
