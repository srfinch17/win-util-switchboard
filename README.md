# Switchboard

A soundboard and a patch board for the sound on a Windows PC, in one window.

- **Bottom half, the soundboard:** a pad for every sound effect. Click a pad, or press its key, and it plays.
- **Top half, the board:** every microphone, app and speaker is a box with a jack. Drag a cable from one box to
  another and the sound flows along it. Pedals in the middle change the sound on the way.

![The window: the board on top, the soundboard below](docs/screenshot.png)

What people use it for:

- Play sound effects on a stream, from a pad or a key, while the game is on screen.
- Play sounds or music over your microphone in Discord or a game's voice chat.
- Change your voice (higher, lower, robot, echo, telephone) before your friends hear it.
- Send one app's sound to one place and everything else to another.
- Record exactly what your friends hear.

(The program file is called `win-util-switchboard`. On screen and in the Start Menu it is **Switchboard**.)

## Contents

- [Download and install](#download-and-install)
- [The first five minutes](#the-first-five-minutes)
- [Streaming](#streaming)
- [Sounds in voice chat (Discord, games)](#sounds-in-voice-chat-discord-games)
- [The soundboard](#the-soundboard)
- [The board](#the-board)
- [Working the board](#working-the-board)
- [Will it be heard?](#will-it-be-heard)
- [What the colours and the movement mean](#what-the-colours-and-the-movement-mean)
- [Recorder](#recorder)
- [Keys that work from inside a game](#keys-that-work-from-inside-a-game)
- [It keeps running](#it-keeps-running)
- [Themes](#themes)
- [If something is wrong](#if-something-is-wrong)
- [Command line](#command-line)
- [Limits](#limits)
- [Development](#development)
- [License](#license)

## Download and install

Needs Windows 11, or Windows 10 version 2004 or later, on an ordinary 64-bit PC (Intel or AMD).

1. Open the [latest release](https://github.com/srfinch17/win-util-switchboard/releases/latest) and download
   `win-util-switchboard.exe`. It is one file of about 50 MB. Nothing else is needed.
2. Open the file. **Windows will show a blue box that says "Windows protected your PC".** Click **More info**, then
   **Run anyway**. (Why the box appears is explained below.)
3. Switchboard asks **Install Switchboard on this PC?** Click **Install**. It copies itself into your own user
   folder, adds itself to the Start Menu, and opens. You can delete the downloaded file afterwards.

What the install does and does not do:

- No administrator password. Nothing is put anywhere but your own user folder
  (`%LOCALAPPDATA%\Programs\win-util-switchboard`), a Start Menu shortcut, and one entry in Windows' list of
  installed apps.
- No other program is installed and nothing runs when Windows starts.
- **Run without installing** on that same question runs it once, straight from the downloaded file.
- **To update:** download the newer file and open it. It offers **Update**. Your sounds, pads and cables are kept.
- **To remove it:** Windows Settings, Apps, Installed apps, Switchboard, Uninstall. It asks whether your sounds,
  recordings and settings should go to the Recycle Bin as well; by default they stay.

### Why Windows warns about it

The blue box means "this program is not signed by a company Windows knows, and not many people have run it yet".
It is shown for nearly every small free program. Signing costs money every month and would print the maintainer's
legal name and home town on the program, so this one is not signed. The whole source is in this repository, and the
release file is built from it by `install.ps1`.

One case has no way round: some new Windows 11 PCs have **Smart App Control** switched on (Windows Security, App &
browser control). It blocks every unsigned program with no "Run anyway". On such a PC Switchboard cannot run for now.

## The first five minutes

**Play a sound.** Click a pad in the bottom half. Three starter sounds are there (boing, air horn, sad trombone).
On a new install the pads are already plugged into your speakers or headset, so you hear them straight away.

**No sound?** If a red key reading **Nobody hears the pads: click to fix** shows above the pads, click it. It plugs
the soundboard into your speakers or headset.

**Add your own sound.** Click the dashed **Add sound** pad (or the **Add sound** key above the pads), or drop a file
on the window. Any sound or video file Windows can play will do. A file of half a minute or less becomes a pad as it
is. A longer one opens in the cutter so you can pick the piece you want.

**It gets a picture by itself.** The pad looks at the words in the sound's name: "door knock" gets a door, "dog
bark" a dog, "applause" clapping hands. A name with no word it knows shows the shape of the sound's wave.

**Change a pad.** Click the three dots in the pad's corner (they show when the mouse is over it), or right-click the
pad, and choose **Change its name, picture or key...**. One box holds all three, and a **Remove this pad** button.

**Move a pad.** Drag it onto another pad.

**Too loud?** The slider beside **Add sound** turns all the pads down.

**Play it from the keyboard.** The first nine pads have `Ctrl+Alt+1` to `Ctrl+Alt+9`, and the key is written on each
pad. These work while a game is on screen. `Ctrl+Alt+0` stops every sound.

**Close the window.** The X only hides it, and the keys keep working. To really stop, right-click its icon by the
clock and choose **Exit**.

## Streaming

Usually there is nothing to set up. OBS and Streamlabs record what your speakers or headset play ("Desktop Audio"),
and that includes the pads. To be sure, play a pad and watch the Desktop Audio meter move. If it does not, set
Desktop Audio in OBS to Default, or to the same device the pads play on.

- Use the pad keys while the game has the screen.
- A Stream Deck or a macro keyboard can press them for you. Give a pad a key of its own (an F key such as `F13`
  works by itself) in **Change its name, picture or key...**.
- `Ctrl+Alt+M` and the **Mics** key mute only microphones that have a cable on the board. They do not mute the
  microphone OBS listens to. Use OBS's own mute for that.
- If you plug in a headset and Windows moves its sound there, a key above the pads offers to move the pads too.
- To send the pads to the stream but not to your own ears, or the other way round, see the board below: the
  **Soundboard** box can be plugged into any output.

## Sounds in voice chat (Discord, games)

Discord and the voice chat inside games only listen to a microphone. To play pads or music to your friends there,
the sound has to arrive as a microphone. Windows cannot do that by itself, so one extra piece is needed: a
**virtual cable**.

Press **Voice chat** on the top strip. That window does each step with you:

1. **Get the cable.** Switchboard uses [VB-CABLE](https://vb-audio.com/Cable/), a free virtual cable from VB-Audio,
   the people behind Voicemeeter. Press **Get VB-CABLE from vb-audio.com**: the app downloads it from VB-Audio's own
   site, checks that the signature on it is VB-Audio's, and opens VB-Audio's own installer. Windows asks for
   permission and names the publisher as BUREL VINCENT, the person who is VB-Audio (say Yes), you click **Install
   Driver**, and you restart the PC.
2. **Plug it in.** Press **Plug in my pads and my microphone**. Cables appear on the board from the Soundboard and
   the microphone Windows uses for calls to a box called **CABLE Input**. The window names the microphone it chose.
3. **Tell Discord or the game.** Choose **CABLE Output** as the microphone (Discord: User Settings, Voice & Video,
   Input Device). On the same page turn **Noise Suppression** off, or Discord cuts sound effects and music out.

**Switchboard has to be running** while you chat (closing its window is fine). When it is not, your friends hear
nothing, not even your voice. It does not start with Windows, so open it after a restart.

### What VB-CABLE is, plainly

- It is a driver: a small piece of software that adds sound devices called CABLE to Windows, with a small settings
  program of its own. Nothing of theirs starts by itself or keeps running.
- Whatever is played into **CABLE Input** comes out of **CABLE Output**, which Windows lists as a microphone. The
  names are from the cable's point of view, which is why they read backwards. On the board the CABLE Input box
  reads "games hear this as a mic".
- Windows refuses to load a driver unless Microsoft has signed it. VB-CABLE's driver carries that signature.
- It is donationware: free to use, and you can pay its maker what you like at <https://vb-audio.com/Cable/>.
- Switchboard does not contain it and does not install it silently. It comes from VB-Audio at the moment you ask.
- Why not build our own? Writing a sound driver that Windows will load needs a company account with Microsoft and
  a costly certificate. VB-CABLE has been the common answer for years.
- Everything in Switchboard except voice chat works without it: the pads, streaming, the pedals, the recorder.

### Things to know

- **After installing the cable, check you can still hear.** Its installer can make the cable your default speaker,
  and then all sound goes into it and you hear nothing. Switchboard says so on the line under the board and in the
  Voice chat window, with a key that opens Windows' sound settings. Under Output, choose your speakers or headset.
- **You still hear the pads yourself.** Step 2 keeps them plugged into your speakers too.
- **Music:** open the music app and start a song. Press **Add app sound** and pick the app. Drag a cable from its
  box to **CABLE Input**. You still hear the music as before; the cable only carries a copy.
- **To change your voice,** run the microphone through a pedal on the way: Microphone to **Voice changer**, then
  Voice changer to **CABLE Input**. Take out the straight Microphone to CABLE Input cable, or your friends hear both.
- **Do not plug All PC sound into CABLE Input.** Your friends would hear the game and their own voices.
- **Music too loud under your voice?** Put a **Volume** pedal between the music app and CABLE Input.
- Push-to-talk works as before. The game still decides when to transmit. It now transmits the whole mix.
- Plugging your microphone into your own headphones plays your voice back about a fifth of a second late.

### Without installing a driver (untested)

Some PCs already have a device that can stand in for the cable. It is usually switched off. To look: Windows
Settings, System, Sound, More sound settings, the Recording tab, right-click the list, tick "Show Disabled Devices".

- **Stereo Mix** (Realtek sound chips): a recording device that carries whatever plays on the Realtek output.
  Enable it, plug your sources into the **Realtek** output box, and choose Stereo Mix as the game's microphone. Use
  a Realtek output you do not listen on, or you will hear the mix too.
- **Headset software devices** (for example SteelSeries Sonar): if the same name appears on both the Playback and
  the Recording tab, it may behave as a cable. Enable both.

To check a candidate before trusting it in a game: plug **Test tone** into the output box, plug the matching
recording box (it appears under Sources) into the **Volume** pedal, and watch the level lights on that box. Moving
lights mean the sound arrives. Unplug the tone afterwards.

## The soundboard

The bottom half of the window. Drag the dotted line between the halves to give one of them more room; the window
remembers. When there are more pads than fit, the pads scroll.

**A pad** shows a picture, the sound's name, and its key. It lights up while its sound plays. Pressing it again
plays the sound again on top of itself. **Stop** (above the pads) or `Ctrl+Alt+0` stops everything. The slider
beside **Add sound** is the volume of all the pads together.

**Where the sound goes.** All pads come out of the **Soundboard** box on the board above. Whatever that box is
plugged into hears the pads. If it is plugged into nothing that plays, the red **Nobody hears the pads** key shows.

**Adding a sound.** The **Add sound** pad or key, then **Choose sound or video files...**, or drop files on the
window. Any file Windows itself can play: wav, mp3, m4a, flac, mp4, mov, mkv and so on. The new pad goes last and
nothing restarts: sound that is playing keeps playing.

**Changing a pad.** The three dots in its corner, or a right-click:

| Choice | What it does |
|---|---|
| **Change its name, picture or key...** | One box. Type a new name. Pick a picture from the grid, or **Pick for me** to let the name decide again. Click the key box and press the keys you want. |
| **Cut a piece out of it...** | Opens the sound in the cutter, to make a shorter pad from it. |
| **Remove** | The pad goes and its file goes to the Recycle Bin, so it can be brought back. |

**Pictures.** The app knows about 470 sound words (laugh, boom, bell, drum, cat, siren, money and so on) and 136
pictures. They are Windows' own symbols, drawn in the theme's sound-effects colour. Renaming a pad picks again,
unless you chose its picture yourself.

**Keys.**

- The first nine pads get `Ctrl+Alt+1` to `Ctrl+Alt+9` by their place. Move a pad and its key changes with its place.
- A key you give a pad yourself stays with that pad wherever it moves. It must be two of `Ctrl`, `Alt` and `Shift`
  with another key (`Ctrl+Shift+D`), or an F key by itself. One of them with a letter is refused, because that is
  somebody's copy, paste or save, and a pad's key is taken away from every other program.
- A held key plays its sound once.
- If another program already has a key, the pad says "is taken". Click the pad instead, or give it another key.

**The cutter: pulling a sound out of a song or a video.** **Add sound**, then **Cut a piece out of a long sound or
a video...**. The window draws the file's wave.

- Drag across the piece you want. Drag an edge to adjust it, or type the seconds.
- A click on the wave plays four seconds from that spot, to find your place.
- The mouse wheel zooms in on where the mouse is.
- **Listen** plays the piece exactly as it will be saved.
- **Add as a pad** saves it. The window stays open so you can take several pieces from one file.
- All listening in the cutter comes out of Windows' default speakers only, never down the cables, so nobody on a
  call hears you hunting.

The small print:

- Every added sound is saved as a `.wav` copy in the sounds folder (**Add sound**, **Open the sounds folder**). Your
  original file is not touched. Files you put in that folder by hand (`.wav` or `.mp3`) appear after **Rescan**.
- A pad's name is its file's name. Renaming the pad renames the file.
- **Even out the loudness** (on by default) sets the piece's loudest moment to the level of the starter noises, so a
  quiet video clip and a loud song come out about the same. Both ends get a 5 millisecond fade so a cut cannot click.
- A pad can be at most 5 minutes long.
- A piece that starts in the first minute and a half of a file is cut exactly where the picture shows it. Later than
  that, in a compressed file (mp3, or the sound of a video), it can start about 30 milliseconds off, because Windows
  can only jump to a block of sound: measured 7 to 31 ms early in four game recordings and 31 ms late in an mp3. Late
  can clip the first sound of a word, so leave a little room before it. What **Listen** plays is exactly what is
  saved. The four-second listen after a click always jumps, so it too can be that far off.
- If Windows' default speaker is a virtual cable, the cutter refuses to play and says why, because the sound would
  go out as your microphone.
- A sound louder than full scale is saved at full scale.
- What Windows cannot play, this cannot open. The words on the cutter's top line say why.

## The board

The top half of the window. Three columns. Sound moves from left to right.

| Column | What is in it |
|---|---|
| **Sources** (left): where sound comes from | Each microphone, **All PC sound**, any app you add with **Add app sound**, the **Soundboard**, a **Test tone**. |
| **Pedals** (middle): change the sound | Volume, Voice changer, Robot, Echo. **Add pedal** adds more, and three kinds found only there: Fuzz, Wobble, Telephone. |
| **Outputs** (right): where sound goes | Each speaker, headset or virtual cable, and the **Recorder**. |

When a column is longer than the top half, the board scrolls: turn the mouse wheel over it, or drag the thin bar on
its right edge. A cable held near the top or bottom edge pulls the board along.

The pedals:

| Pedal | What it does | The knob |
|---|---|---|
| Volume | Quieter or louder | How loud |
| Voice changer | A voice higher or lower. Turned up, it is the "chipmunk" one. | How far, from an octave down to an octave up |
| Robot | A voice that buzzes like a robot | How deep |
| Echo | Repeats the sound after a short wait | How long the wait is |
| Fuzz | Gritty and loud | How much drive |
| Wobble | The pitch wavers up and down | How deep the waver is |
| Telephone | Thin and crackly, like an old telephone | How much crackle |

- Add as many of one kind as you like, for example a second Volume so the music and your voice each get their own.
- No pedal changes speed. Live sound cannot be played faster than it arrives.
- Each kind has its own faceplate behind the knob, so pedals can be told apart without reading: Volume yellow with
  fader slots, Voice changer purple with slanted stripes, Robot green with a circuit grid, Echo blue with rings, Fuzz
  red with saw teeth, Wobble teal with waves, Telephone grey with mouthpiece holes.
- An app you added wears its own icon while the app is running.

## Working the board

**Hold the mouse still over anything** (a jack, a lamp, a knob, a box, a cable, a key on a strip) to read what it is
for.

### Cables

- **Plug:** drag from the round jack on a box's right edge and drop on another box.
- **Unplug or move:** drag the plug off a left jack. Drop it on another box to move it, or on empty space to remove it.
- **Split:** drag a second cable from the same jack. **Mix:** drop several cables on the same box.
- **Chain pedals:** microphone to Voice changer, Voice changer to Echo, Echo to an output.
- **No rings:** a cable that would feed a box back into itself (Echo into Volume into Echo) is refused, because
  the sound would build up to full volume.
- **Route a cable:** cables find their own way round the pedals. To choose the way yourself, press on a cable and
  drag. That puts a pin (a small ring) in it, and the cable runs through the pin. A click alone does nothing. Drag a
  pin to move it. A cable can hold up to 40. Right-click a pin to remove it, or right-click the cable and choose
  **Remove every pin**.
- **Name a cable:** right-click it and choose **Name this cable...**. The name hangs on the cable as a tag.
- **Change one cable's look:** right-click it and pick rubber, braided cloth, neon tube or thin wire. The colour
  cannot be changed: it always says where the sound started.
- A tag and a look stay with the cable when you move its plug to another box. Pins stay only if the plug goes back
  into the box it came out of. Unplugging the cable drops all three.

### Boxes

- **Switch a box off:** click the lamp in its top right corner. A source or an output goes silent. A pedal that is
  off passes the sound straight through, so the voice changer can be turned off without unplugging anything.
- **Turn a knob:** press on it and drag up or right for more, down or left for less.
- **Right-click a box:** unplug every cable, or remove an app or a pedal.
- The little screen on a box shows the wave inside it. A wave that turns red is louder than an output can play, and
  will crackle. Turn it down with a Volume pedal.
- The five small lights down the right side of a box show how loud it is. The top one is red and means too loud.
- A box that says **stopped (unplugged?)** in red lost its device. Plug the device back in.
- A device is only opened while a cable is plugged into it. An unplugged microphone is not listening.

### The top strip

| Key | What it does |
|---|---|
| **Mics** | Mutes or unmutes every microphone that has a cable. Its lamp is green when they are live, red when muted. The same as `Ctrl+Alt+M`. |
| **Help** | One page on the pads, the board, streaming and voice chat. Also **F1**. |
| **Voice chat** | The steps for Discord and games: get the virtual cable, plug it in, what to choose in Discord. |
| **Add app sound** | Puts one program's sound on the board as its own box. It lists only apps that are open, so open the app first. |
| **Add pedal** | Another pedal of any kind. |
| **Rescan** | Looks again for headsets, speakers and sound files. It restarts the whole board: a short gap in everything, sounds that are playing stop, and a recording ends. |
| **Theme** | Chooses the look. Shows the name of the current one. |

The board is saved every time you change it and comes back the next time.

**A headset plugged in or pulled out** is noticed by itself a second or two later. If only the pads are plugged in
and none is playing, the board is read again at once. If a microphone or an app is on the board, reading it again
would cut your voice for a moment, so the line under the pads asks you to press **Rescan** when it suits you.

## Will it be heard?

A cable in the wrong place fails silently, so the board says when sound cannot arrive.

**On the box, in amber:**

| The box says | What is wrong |
|---|---|
| goes nowhere yet | A pedal with sound coming in and no cable from its right jack |
| stops at a dead-end pedal | A source whose only cable ends at such a pedal |
| nothing plugged in | A pedal with a way out and no sound coming in |
| output is muted | Every output this sound reaches is switched off |
| output is not working | The output's device has stopped |
| its source is silent | Everything feeding this pedal is muted, closed or unplugged |

**In the hint, when you hold the mouse over a box:**

- A source or a pedal: "Heard at: CABLE Input, Headphones." or "Not heard anywhere yet". An output that is in the
  way is named: "Not at: Headphones (muted)."
- An output: "Gets sound from: Microphone, Spotify." or "Gets nothing: Spotify (not working)."

A pedal that is switched off still passes sound, so it never counts as a block.

What the board cannot know: whether Discord or the game is set to use **CABLE Output** as its microphone. "Heard at:
CABLE Input" means the sound reaches the cable.

## What the colours and the movement mean

Everything that moves is showing real sound, except the road in the Neon Arcade theme, which is decoration.

- **Colour says where a sound started:** one colour each for voice (a microphone), sound effects (the Soundboard),
  apps and PC sound, and the test tone. Where two kinds meet, the cable after that point takes the "mix" colour.
  The key is along the bottom of the board.
- A cable, the band on each of its plugs, the picture on a box and the box's screen all take the colour of what is
  in them. The pictures on the pads are the sound-effects colour.
- A source that is switched off counts as nothing, so the colours after it change to what is still coming through.
- The colour follows the cables, not the loudness: a microphone that is on but silent still colours its route.
- **A cable glows where the sound is.** The glow enters at the source end and takes a little under a second to
  cross, so a word or a drum hit can be watched travelling to the next box. A sudden loud moment makes a few sparks
  where it lands. A cable with silence in it is dull.
- **The lamp** on a box is lit while the box is on and swells with the sound. A box that is off is dimmed.
- **The paint behind a pedal's knob** says what kind of pedal it is. It is not a sound colour.

## Recorder

Plug anything into the **Recorder** box and it writes a `.wav` file until the cable is pulled.

- **To hear what your friends hear:** plug in the same boxes you plugged into the virtual cable, talk, unplug, and
  play the file. Right-click the Recorder and choose **Open the recordings folder**.
- A recorder cable is never saved, so a recording cannot start by itself.
- One recording stops at 10 minutes. Pull the plug and plug it in again for another.

## Keys that work from inside a game

| Key | What it does |
|---|---|
| `Ctrl+Alt+1` to `Ctrl+Alt+9` | Play the first nine pads |
| A key you gave a pad | Plays that pad |
| `Ctrl+Alt+0` | Stop every sound that is playing |
| `Ctrl+Alt+M` | Mute every microphone that has a cable. Press again to bring them back. |

About the mute key:

- In a game you cannot see the window, so the answer is a beep. Low means muted. High means back on. Long and very
  low means no microphone has a cable, so nothing changed.
- The window title and the tray icon also say "microphones muted".
- The mute is remembered: if you close the app muted, it starts muted.
- The second press also turns on a microphone you had switched off by its lamp.
- The beeps play on Windows' default speaker. If that is ever the virtual cable, your friends hear them.
- Any source box for a recording device counts as a microphone here, including CABLE Output if you plugged it in to
  listen.

About the sound keys:

- On keyboards where `Ctrl+Alt` is the same as `AltGr`, the `Ctrl+Alt` number keys can get in the way of typing
  some characters while the app runs.
- A game that runs as administrator can keep keys from reaching other programs. If the keys work on the desktop but
  not in one game, that is the likely reason.

## It keeps running

Closing the window with the X only hides it. The pads' keys and the cables keep working, and an icon stays in the
tray (the row of small icons by the clock).

- Double-click the icon to bring the window back.
- Right-click it to mute the microphones, stop the sounds, or **Exit**. Exit is what really stops it.
- Starting Switchboard again while it is running only brings the window back.
- It does not start with Windows. Open it from the Start Menu when you want it.

## Themes

The **Theme** key lists the looks. **F6** steps to the next one, **Shift+F6** back. The choice is remembered.

| Theme | Look |
|---|---|
| Night Shift | dark and calm; the plain one |
| Tangerine Stack | orange amp covering, cream panels, basket-weave cloth |
| Plexi Gold | black amp, gold panels, white piping |
| Stompbox Row | a pedalboard on a plank; each kind of pedal has its own enamel colour |
| Operator 1920 | a telephone exchange: bakelite, brass, cloth cords |
| Glass HUD | thin lines of light, corner brackets, no solid boxes |
| Neon Arcade | neon tube cables and a moving road to the horizon |
| Studio Rack | the light one: brushed aluminium rack units |
| Tweed '59 | tweed cloth and an oxblood panel |
| Phosphor | a green screen terminal with scanlines |

**Make your own:** Theme, then **Save a copy of this theme to edit**. That writes a `.json` file into the `themes`
folder beside `board.json` and opens the folder. Edit it, save it, then Theme, **Read the themes folder again**.

- Every colour is `"#RRGGBB"` (six digits).
- Give the theme a `Name` of its own. A file with no name, or with the name of a built-in theme, is skipped.
- Also in the file: the fonts, the texture behind the boxes (`Pattern`), how a box is built (`BoxLook`: Pedal, Amp,
  Panel or Hud), how a cable is drawn (`Cable`: Rubber, Cloth, Neon or Wire), and how much glow.
- Under `Pedals`, a colour for each kind of pedal. The whole box takes it, and the strip behind the knob is a darker
  shade. A kind left out keeps its usual faceplate colour.
- A file that cannot be read is skipped. A colour that cannot be read shows as bright magenta so it is easy to find.
- If a theme cannot be drawn, the window goes back to Night Shift and the line under the board says why.
- **F2** saves a one-line note about what is on screen to `ui-notes.txt` beside `board.json`, for keeping notes on a
  theme you are making.

**Trying the looks with no sound:** `win-util-switchboard --demo` opens a board of made-up devices that play by
themselves into nothing. No real device is opened and your saved board is not touched.

## If something is wrong

| What you see | What to do |
|---|---|
| "Windows protected your PC" when opening the download | Click **More info**, then **Run anyway**. See [Why Windows warns about it](#why-windows-warns-about-it). |
| Windows blocks it with no "Run anyway" | Smart App Control is on. Switchboard cannot run on that PC for now. |
| A pad lights up but you hear nothing | Click the red **Nobody hears the pads** key if it shows. If not, hold the mouse over the **Soundboard** box: it says where the pads are heard. Check that box's lamp and the output's lamp are lit. |
| No sound from anything on the PC after installing VB-CABLE | Windows made the cable the default speaker. Press **Voice chat**, then **Open Windows sound settings**, and choose your speakers or headset under Output. |
| Friends in Discord do not hear the pads | In Discord the Input Device must be **CABLE Output**. On the board, the Soundboard must have a cable to **CABLE Input**. |
| Friends hear the pads but not your voice | Your microphone needs its own cable to **CABLE Input**. **Voice chat**, step 2, adds it. |
| A pad says its key "is taken" | Another program has that key. Click the pad, or give it another key in **Change its name, picture or key...**. |
| A new headset does not show on the board | Press **Rescan**. (With only the pads plugged in it shows by itself in a couple of seconds.) |
| The pads still play on the old speakers after plugging in a headset | Click the key above the pads that says the pads play on another device. |
| Friends say the pads cut in and out in Discord | Turn off Noise Suppression in Discord (Voice & Video). |
| A box says "stopped (unplugged?)" | Its device went away. Plug it back in, or press **Rescan**. |
| The picture on a pad is wrong | **Change its name, picture or key...** and pick another from the grid. |
| The window is gone but sound still plays | It is hidden, not closed. Double-click its icon by the clock. |

Your pads, cables and themes live in `%APPDATA%\win-util-switchboard`. Deleting that folder (with the app closed)
starts over from nothing.

## Command line

For scripts and testing. These change the saved board. An open window notices within a second or two and restarts
its board to match, the same as **Rescan**: a short gap, and a recording ends. `--run` refuses while the window is
open, because everything would play twice. From PowerShell add `| Out-String` to see the output.

```
win-util-switchboard --status                    every box (title and id) and every cable
win-util-switchboard --connect <from> <to>       a box is named by its id or a piece of its title
win-util-switchboard --disconnect <from> <to>
win-util-switchboard --apps                      apps that can be added, the ones making sound first
win-util-switchboard --add-app <process name>
win-util-switchboard --add-pedal <kind>          volume, pitch, robot, echo, fuzz, wobble or phone
win-util-switchboard --remove <box>              an added app or a pedal
win-util-switchboard --mute <box>                the lamp on a box; --unmute puts it back
win-util-switchboard --sounds                    the sound pads, in order
win-util-switchboard --add-sound <file>          a new pad from a sound or video file, all of it
win-util-switchboard --add-sound <file> 12.5 15  only from 12.5 to 15 seconds into it
win-util-switchboard --quit                      close the running switchboard, tray icon included
win-util-switchboard --demo                      a window of made-up devices, to look at the themes
win-util-switchboard --run <seconds>             run with no window, then print how loud each box got
win-util-switchboard --run <seconds> --play 2    the same, pressing the second sound button at the start
win-util-switchboard --install                   install this copy without asking (what install.ps1 uses)
win-util-switchboard --uninstall                 remove it (asks first)
```

## Limits

- About a fifth of a second of delay from a microphone to an output (worked out from the parts, not measured end to
  end), and a little more through the Voice changer. Pads have no such delay to notice.
- The boxes arrange themselves. They cannot be moved.
- In a window narrower than it opens, the keys at the right end of the top strip run off the edge. Mics and Help are
  first, so they stay.
- Only the first nine pads get a key by their place. Later pads need a key of their own, or a click.
- A pad's picture is guessed from English words.
- An app's icon shows only while the app is running.
- An app is chosen by its program name. Two copies of the same program are heard as one.
- Reading the board again (Rescan, a headset plugged in, a change from the command line) stops sounds that are
  playing and ends a recording.
- A cable goes round the pedals by itself only on the two commonest routes (a source straight to an output, and one
  pedal to another). A pin's place is kept as a share of the window's width, so pins shift when the window is resized.
- The release is for 64-bit Intel and AMD PCs. It is not signed (see [Download and install](#download-and-install)).
- If the board cannot be saved (another program holds the file), a red line under the board says so and the board
  keeps working unsaved.
- If `board.json` cannot be read it is copied to `board.json.unreadable` and the board starts empty.

## Development

Needs the .NET 10 SDK.

```
dotnet test                                                    run the tests
powershell -ExecutionPolicy Bypass -File install.ps1           build the one-file app and install it on this PC
powershell -ExecutionPolicy Bypass -File install.ps1 -Out dist  only build it, into .\dist (this is a release file)
```

- **One outside library:** [NAudio](https://github.com/naudio/NAudio) (MIT licence), and only two of its parts
  (`NAudio.Wasapi` and `NAudio.Core`). They talk to Windows' sound devices and to Windows' own decoder for sound and
  video files. `packages.lock.json` records each package's fingerprint, and a download that does not match it fails
  the build. Everything else is written here, the installer included.
- **The release file** is a self-contained single-file build: .NET itself is inside it, which is why it is 50 MB and
  why the PC it lands on needs nothing installed first.
- **The installer** is the app itself (`Setup.cs`): it copies its own file into the user's folder, writes a Start
  Menu shortcut and the uninstall entry. No installer tool is used.
- **VB-CABLE is not in this repository or in the release.** `Setup.cs` downloads it from vb-audio.com when the
  person asks, checks the file's signature with Windows (WinVerifyTrust) and the name on it, and only then opens it.
- **The pad pictures** are a word list in `PadIcons.cs`: one line per picture, then the words that mean it. Adding a
  word is adding it to a line.
- **The icon** is drawn by `tools/make-icon.ps1`, which writes `src/WinUtilSwitchboard/app.ico`. Run it only to
  change the picture.
- **`tests/.../SimTests.cs`** is a simulated PC: a made-up microphone and music player that each hum one note, and
  made-up headphones and a virtual cable that keep what they are sent. Each test is one person's evening (talk, fire
  the air horn, mute, switch the voice changer off, restart), measured at the far end. Another test feeds sound the
  way a real device does, in uneven chunks from a clock that runs fast or slow, and another plays an output device
  whose clock is off for a simulated hour. One test opens the real window off-screen, works it with mouse events,
  and saves photos of it to `%TEMP%\switchboard-shots`. The picture at the top of this page is one of those photos.
- **`tests/.../PadTests.cs`** covers the soundboard half: the pictures, a pad's own key, moving and renaming, the
  scrolling board, the one-click cables, which microphone voice chat picks, the signature check, the Start Menu
  shortcut, and the last step of an uninstall.
- **`tests/.../ClipTests.cs`** makes files with one beep at a known moment and measures where a cut lands, in a wav
  and in files Windows' own encoders wrote.
- None of the tests can say how anything sounds, and none of them runs a whole install or uninstall.

## License

PolyForm Noncommercial 1.0.0: free to use, change and share for anything that is not commercial. See
[LICENSE.md](LICENSE.md).

VB-CABLE is a separate product of VB-Audio Software (<https://vb-audio.com/Cable/>), donationware, under its own
licence. It is not part of this project.
