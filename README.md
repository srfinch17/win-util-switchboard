# win-util-switchboard

An old telephone switchboard for the sound on a Windows PC. Every microphone, app and speaker is a box with a jack.
Drag a cable from one jack to another and the sound flows along it.

```
SOURCES                 PEDALS               OUTPUTS
Microphone        o--.   Volume               o  Headphones
All PC sound      o   '-o Voice changer o--.  o  Speakers
an app you added  o------------------------'-o  CABLE Input (the virtual microphone)
Soundboard        o     Robot
Test tone         o     Echo
```

- **Sources** (left): each microphone, "All PC sound", any app you add with **+ App**, the soundboard, a test tone.
- **Pedals** (middle): Volume, Voice changer (pitch, an octave down to an octave up), Robot, Echo. Each has one knob: drag it.
- **Outputs** (right): each speaker, headset or virtual cable.

## Using it

- **Plug:** drag from the jack on a box's right edge and drop on another box.
- **Unplug or move:** drag the plug off a left jack. Drop it on another box to move it, or on empty space to remove it.
- **Split:** drag a second cable from the same jack. **Mix:** drop several cables on the same box.
- **Chain pedals:** microphone to Voice changer, Voice changer to Echo, Echo to an output.
- **Right-click a box:** unplug every cable, or remove an app.
- **Rescan:** press it after you plug in a headset or add a sound file.
- A device is only opened while a cable is plugged into it. An unplugged microphone is not listening.
- The board is saved every time you change it and comes back the next time.

## Soundboard

The buttons along the bottom play the files in the sounds folder (**Sounds folder** opens it). Put `.wav` or `.mp3`
files there and press **Rescan**. Three starter noises are made the first time. `Ctrl+Alt+1` to `Ctrl+Alt+9` play the
first nine from anywhere, including inside a game. The sound comes out of the **Soundboard** box, so plug that box
into wherever it should go.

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

- Add the music app with **+ App** and plug only that in. **All PC sound** would also send the game's own sound.
- To hear the soundboard yourself, plug it into your headphones as well.
- Plugging your microphone into your own headphones plays your voice back about a tenth of a second late.

## Install

Needs Windows 10 version 2004 or later and the .NET 10 SDK.

```
powershell -ExecutionPolicy Bypass -File install.ps1
```

## Command line

For scripts and testing. These change the saved board, so close the window first. From PowerShell add `| Out-String`
to see the output.

```
win-util-switchboard --status                    every box (title and id) and every cable
win-util-switchboard --connect <from> <to>       a box is named by its id or a piece of its title
win-util-switchboard --disconnect <from> <to>
win-util-switchboard --apps                      apps that can be added, the ones making sound first
win-util-switchboard --add-app <process name>
win-util-switchboard --run <seconds>             run with no window, then print how loud each box got
```

## Limits

- About a tenth of a second of delay from input to output.
- Once in a long while (15 minutes or more) a source drops a fraction of a second to stay in step with its device.
- One of each pedal. The boxes arrange themselves; they cannot be moved.
- An app is chosen by its program name. Two copies of the same program are heard as one.

## Development

`dotnet test`. A pass is the `Passed: 9` line. Built on [NAudio](https://github.com/naudio/NAudio) (MIT licence).
