# win-util-switchboard

An old telephone switchboard for the sound on a Windows PC. Every microphone, app and speaker is a box with a jack.
Drag a cable from one jack to another and the sound flows along it.

```
SOURCES                 PEDALS               OUTPUTS
Microphone        o--.   Volume               o  Headphones
All PC sound      o   '-o Voice changer o--.  o  Speakers
an app you added  o------------------------'-o  CABLE Input (the virtual microphone)
Soundboard        o     Robot                 o  Recorder
Test tone         o     Echo
```

- **Sources** (left): each microphone, "All PC sound", any app you add with **Add app sound**, the soundboard, a test tone.
- **Pedals** (middle): Volume, Voice changer (pitch, an octave down to an octave up), Robot, Echo. Each has one knob: drag it.
  **Add pedal** adds another of any kind, for example a second Volume so the music and your voice each get their own.
  Three more kinds are only in that menu: **Fuzz** (gritty), **Wobble** (the pitch wavers) and **Telephone** (thin and crackly).
  No pedal changes speed: live sound cannot be played faster than it arrives. The Voice changer turned up is the "chipmunk" one.
  Each kind has its own faceplate behind the knob, so they can be told apart without reading: Volume yellow with fader
  slots, Voice changer purple with slanted stripes, Robot green with a circuit grid, Echo blue with rings, Fuzz red with
  saw teeth, Wobble teal with waves, Telephone grey with mouthpiece holes. The colour is mixed half and half with the
  theme's own box colour, so on a dark theme it is a dark shade of the one named. This paint says what kind of pedal it is;
  the glowing colours on cables and screens still say where a sound came from.
- **Outputs** (right): each speaker, headset or virtual cable, and the **Recorder**.

## Using it

- **Plug:** drag from the jack on a box's right edge and drop on another box.
- **Unplug or move:** drag the plug off a left jack. Drop it on another box to move it, or on empty space to remove it.
- **No rings:** a cable that would feed a box back into itself (Echo into Volume into Echo) is refused, because
  the sound would build up to full volume.
- **Split:** drag a second cable from the same jack. **Mix:** drop several cables on the same box.
- **Chain pedals:** microphone to Voice changer, Voice changer to Echo, Echo to an output.
- **Switch a box off:** click the lamp in its top right corner. A source or an output goes silent. A pedal that is off
  passes the sound straight through, so the voice changer can be turned off without unplugging anything.
- **Right-click a box:** unplug every cable, or remove an app or a pedal.
- **Route a cable:** cables find their own way round the pedals. To choose the way yourself, press on a cable and
  drag (a click alone does nothing): that puts a pin (a small ring) in it, and the cable runs through the pin. Drag a pin to move it. Add up to 40: as many
  as you like. Right-click a pin to remove it, or right-click the cable and choose **Remove every pin**.
- **Name a cable:** right-click it and choose **Name this cable...**. The name hangs on the cable as a tag.
- **Change one cable's look:** right-click it and pick rubber, braided cloth, neon tube or thin wire. The colour
  cannot be changed: it always says where the sound started.
- A tag and a look stay with the cable when you move its plug to another box. Pins stay only if the plug goes back
  into the box it came out of. Unplugging the cable drops all three.
- **Rescan:** press it after you plug in a headset, or put a file in the sounds folder by hand. It restarts the whole board: a short gap in
  everything, sounds that are playing stop, and a recording ends.
- A box that says **stopped (unplugged?)** in red lost its device. Plug the device back in and press **Rescan**.
- A device is only opened while a cable is plugged into it. An unplugged microphone is not listening.
- The board is saved every time you change it and comes back the next time.
- **Turn a knob:** press on it and drag up or right for more, down or left for less.
- The little screen on a box shows the wave inside it. A wave that turns red is louder than an output can play, and
  will crackle. Turn it down with a Volume pedal.
- The five small lights down the right side of a box show how loud it is. The top one is red and means too loud.
- **The top strip:** hold the mouse over a key to read what it does. The first key has a lamp: green when the
  microphones are live, red when muted. Clicking it is the same as Ctrl+Alt+M.
- **Help** (or **F1**) shows one page: how the board works, and the steps for playing music or sounds over your
  microphone in a game.
- **Hold the mouse over anything on the board** (a jack, a lamp, a knob, a box, a cable) to read what it is for.
- The two ends of a virtual cable have backwards names, so their boxes say it in plain words: **CABLE Input** reads
  "games hear this as a mic".
- **Will it be heard?** Hold the mouse over a box: the hint ends with "Heard at: ..." and names every output its
  sound reaches, or says it is not heard anywhere yet. An output's hint names the sources it is getting. A box whose
  cable leads nowhere says so in amber on its small line: "goes nowhere yet" on a pedal with nothing plugged into its
  right jack, "stops at a dead-end pedal" on the source feeding it, "nothing plugged in" on a pedal with a way out
  and no sound coming in. A cable all the way across is not enough: a muted output, a muted source, a closed app or
  an unplugged device also count as not heard ("output is muted", "output is not working", "its source is silent"),
  and the hint names the box in the way. A pedal switched off still passes sound, so it does not count.
- An app you added wears its own icon while the app is running.
- **Add app sound** lists only apps that are open. Open the app first if it is not there.
- **The bottom strip:** one pad for each sound. A pad lights while its sound plays. Right-click a pad for more.

## What the colours and the movement mean

Everything that moves is showing real sound, except the road in the Neon Arcade theme, which is decoration.

- **Colour says where a sound started:** one colour each for voice (a microphone), sound effects (the Soundboard),
  apps and PC sound, and the test tone. Where two kinds meet, the cable after that point takes the "mix" colour.
  A source that is switched off counts as nothing, so the colours after it change to what is still coming through.
  The colour follows the cables, not the loudness: a microphone that is on but silent still colours its route.
  The key is along the bottom of the window. A cable, the band on each of its plugs, the picture on a box and the box's
  screen all take the colour of what is in them.
- **A cable glows where the sound is.** The glow enters at the source end and takes a little under a second to
  cross, so a word or a drum hit can be watched travelling to the next box. A sudden loud moment makes a few sparks
  where it lands. A cable with silence in it is dull.
- **The lamp** on a box is lit while the box is on and swells with the sound. A box that is off is dimmed.

## Themes

The **Theme** button lists the looks; **F6** steps to the next one, **Shift+F6** back. The choice is remembered.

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
folder beside `board.json` and opens the folder. Every colour is `"#RRGGBB"` (six digits). Give the theme a `Name` of its own: a file with no name, or with the name of
a built-in theme, is skipped. Also in the file: the fonts, the texture
behind the boxes (`Pattern`), how a box is built (`BoxLook`: Pedal, Amp, Panel or Hud), how a cable is drawn (`Cable`:
Rubber, Cloth, Neon or Wire), how much glow, and under `Pedals` a colour for each kind of pedal (the whole box takes
it, and the strip behind the knob is a darker shade; a kind left out keeps its usual faceplate colour). Save the file, then
Theme, **Read the themes folder again**. A file that cannot be read is skipped; a colour that cannot be read shows
as bright magenta so it is easy to find. Corner roundness, cable width and glow are held to sensible ranges. If a
theme still cannot be drawn, the window goes back to Night Shift and the bottom line says why.

**Trying the looks with no sound:** `win-util-switchboard --demo` opens a board of made-up devices that play
by themselves into nothing. No real device is opened and your saved board is not touched. The theme you pick there
is the one the real window opens with too. **F2** (or the Note button)
saves a line about what is on screen to `ui-notes.txt` beside `board.json`, with the theme's name.

## It keeps running

Closing the window with the X only hides it: the cables keep carrying sound, and an icon stays in the tray (the row
of small icons by the clock). Double-click the icon to bring the window back. Right-click it to mute the microphones,
stop the sounds, or **Exit**, which is what really stops it. Starting the switchboard again while it is running only
brings the window back.

## Keys that work from inside a game

- `Ctrl+Alt+1` to `Ctrl+Alt+9`: play the first nine sounds.
- `Ctrl+Alt+0`: stop every sound that is playing.
- `Ctrl+Alt+M`: mute every microphone that has a cable; press again to bring them back. A low beep means muted, a
  high beep means back on, and the window title and tray icon say "microphones muted". The mute is remembered: if you
  close the app muted, it starts muted. The second press also turns on a microphone you had switched off by its lamp.
  A long, very low beep means no microphone has a cable, so nothing changed. The beeps play on Windows' default
  speaker: if that is ever the virtual cable, your friends hear them. Any input box with a cable counts as a
  microphone here, including CABLE Output if you plugged it in to listen.

The numbers follow the order of the buttons, which is the alphabetical order of the files, so adding a file that
sorts earlier moves the others up a key. Start file names with `1 `, `2 ` and so on to pin them. If another program already
uses one of these keys, it will not work here: that pad reads "key taken: click", and the line under the board says so. On keyboards where
`Ctrl+Alt` is the same as `AltGr`, these keys can get in the way of typing some characters while the app runs.

## Recorder

Plug anything into the **Recorder** box and it writes a `.wav` file until the cable is pulled. To hear what your
friends hear, plug in the same boxes you plugged into the virtual cable, talk, unplug, and play the file (right-click
the Recorder, **Open the recordings folder**). A recorder cable is never saved, so a recording cannot start by itself,
and one recording stops at 10 minutes: pull the plug and plug it in again for another.

## Soundboard

The pads along the bottom play your sounds. Three starter noises are made the first time. `Ctrl+Alt+1` to
`Ctrl+Alt+9` play the first nine from anywhere, including inside a game, and `Ctrl+Alt+0` or the **Stop** pad cuts
them off. The sound comes out of the **Soundboard** box, so plug that box into wherever it should go.

**Adding a sound.** Press **Add sound** (top strip, or beside the Stop pad) and choose files, or drop files on the
window. Any file Windows itself can play will do, sound or video: wav, mp3, m4a, flac, mp4, mov, mkv and so on. A
file of half a minute or less becomes a pad as it is. A longer one opens in the cutter, below. The new pad goes last,
so the pads you had keep their numbers, and nothing restarts: sound that is playing keeps playing.

**Arranging the pads.** Right-click a pad: rename it, move it left or right (which changes its number and so its
key), cut a piece out of it, or remove it (the file goes to the Recycle Bin).

**The cutter: pulling a sound out of a song or a video.** **Add sound**, then **Cut a piece out of a sound or
video...**. The window draws the file's wave. Drag across the piece you want; drag an edge to adjust it, or type the
seconds. A click on the wave plays four seconds from that spot, to find your place. The mouse wheel zooms in on where
the mouse is. **Listen** plays the piece exactly as it will be saved. All listening in the cutter comes out of
Windows' default speakers only, never down the cables, so nobody on a call hears you hunting. **Add as a pad** saves
it; the window stays open so you can take several pieces from one file.

- Every added sound is saved as a `.wav` copy in the sounds folder (**Add sound**, **Open the sounds folder**). Your
  original file is not touched. Files you put in that folder by hand (`.wav` or `.mp3`) appear after **Rescan**.
- **Even out the loudness** (on by default) sets the piece's loudest moment to the level of the starter noises, so a
  quiet video clip and a loud song come out about the same. Both ends get a 5 millisecond fade so a cut cannot click.
- A pad can be at most 5 minutes long.
- A piece that starts in the first minute and a half of a file is cut exactly where the picture shows it. Later than
  that, in a compressed file (mp3, or the sound of a video), it can start about 30 milliseconds off, because Windows
  can only jump to a block of sound: measured 7 to 31 ms early in four game recordings and 31 ms late in an mp3. Late
  can clip the first sound of a word, so leave a little room before it. What **Listen** plays is exactly what is
  saved. The four-second listen after a click always jumps, so it too can be that far off.
- If Windows' default speaker is a virtual cable (installing one can make it so), the cutter refuses to play and says
  why, because the sound would go out as your microphone.
- A sound louder than full scale is saved at full scale.
- A long video takes a while to draw (a 15 second, 23 MB game recording took one second). You can choose and listen
  before the drawing is finished.
- What Windows cannot play, this cannot open. The words on the cutter's top line say why.

## Sending sound into a game as your microphone

Windows does not let an ordinary app be a microphone. A small free driver called a virtual cable does it: whatever
is played into one end ("CABLE Input", a speaker) comes out of the other ("CABLE Output", a microphone).

1. Install [VB-CABLE](https://vb-audio.com/Cable/). Afterwards check Windows' sound settings: the install can make
   the cable your default speaker, which silences your real one. Set your own speaker back as default.
2. Open the switchboard. A new output box, **CABLE Input**, appears.
3. Plug your **Microphone** into **CABLE Input**. Plug in anything else your friends should hear: a music app, the
   **Soundboard**, or your microphone through the **Voice changer** instead of straight.
4. In the game or in Steam's voice settings, choose **CABLE Output** as the microphone.

Push-to-talk works as before: the game still decides when to transmit. It now transmits the whole mix.

### Without installing anything (untested)

Some PCs already have a device that can stand in for the cable. It is usually switched off. To look: Windows
Settings, System, Sound, More sound settings, the Recording tab, right-click the list, tick "Show Disabled Devices".

- **Stereo Mix** (Realtek sound chips): a recording device that carries whatever plays on the Realtek output.
  Enable it, press **Rescan**, plug your sources into the **Realtek** output box, and choose Stereo Mix as the
  game's microphone. Use a Realtek output you do not listen on, or you will hear the mix too.
- **Headset software devices** (for example SteelSeries Sonar): if the same name appears on both the Playback and
  the Recording tab, it may behave as a cable. Enable both and press **Rescan**.

To check a candidate before trusting it in a game: plug **Test tone** into the output box, plug the matching
recording box (it appears under Sources) into the **Volume** pedal, and watch that box's green level bar. A moving
bar means the sound arrives. Unplug the tone afterwards.

Tips:

- Add the music app with **Add app sound** (start it playing first, so it is at the top of the list) and plug only that in. **All PC sound** would also send the game's own sound.
- To hear the soundboard yourself, plug it into your headphones as well.
- Plugging your microphone into your own headphones plays your voice back about a fifth of a second late.

## Install

Needs Windows 10 version 2004 or later and the .NET 10 SDK.

```
powershell -ExecutionPolicy Bypass -File install.ps1
```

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
```

## Limits

- About a fifth of a second of delay from a microphone to an output (worked out from the parts, not measured end to end), and a little more through the Voice changer.
- The boxes arrange themselves; they cannot be moved, and a column does not scroll. More than about five pedals, or
  a long list of sources or outputs, runs off the bottom of the window (the Recorder is last): make it taller.
- If the board cannot be saved (another program holds the file), a red line at the bottom of the window says so and
  the board keeps working unsaved.
- If `board.json` cannot be read it is copied to `board.json.unreadable` and the board starts empty.
- A headset plugged in while the app runs appears after **Rescan**, not by itself.
- A cable goes round the pedals by itself only on the two commonest routes (a source straight to an output, and one
  pedal to another). A pin's place is kept as a share of the window's width, so pins shift when the window is resized.
- An app is chosen by its program name. Two copies of the same program are heard as one.

## Development

`dotnet test`. A pass is the `Passed: 40` line. The app's icon is drawn by `tools/make-icon.ps1`, which writes
`src/WinUtilSwitchboard/app.ico`; run it only to change the picture. Built on [NAudio](https://github.com/naudio/NAudio) (MIT licence),
the one outside library, and only two of its parts (`NAudio.Wasapi` and `NAudio.Core`): they talk to Windows' sound
devices and to Windows' own decoder for sound and video files. `packages.lock.json` records each package's
fingerprint, and a download that does not match it fails the build.
`tests/.../ClipTests.cs` makes files with one beep at a known moment and measures where a cut lands, in a wav and in
files Windows' own encoders wrote.

`tests/.../SimTests.cs` is a simulated PC: a made-up microphone and music player that each hum one note, and made-up
headphones and a virtual cable that keep what they are sent. Each test is one person's evening (talk, fire the air
horn, mute, switch the voice changer off, restart), measured at the far end. Another test feeds sound the way a real
device does, in uneven chunks from a clock that runs fast or slow, and another plays an output device whose clock is
off for a simulated hour. One test opens the real window off-screen, works
it with mouse events, and saves photos of it to `%TEMP%\switchboard-shots`. None of this can say how anything sounds.
