namespace WinUtilSwitchboard;

/// <summary>
/// The picture a pad gets by itself: the words of its name are looked up here. The pictures are Windows' own emoji,
/// drawn as one-colour line art, so nothing is shipped and they take the theme's colour.
/// </summary>
static class PadIcons
{
    // Each line: one picture, then the words that mean it. A name of two words ("air horn") is tried before its single words.
    const string List = """
        🚪 door knock knocking doorbell gate
        🔔 bell ding dong chime notification notify alert ping
        📯 horn airhorn air horn honk vuvuzela
        🎺 trumpet trombone sad trombone fanfare tada ta da brass womp wah cena
        🎷 sax saxophone jazz
        🎸 guitar riff rock shred
        🎹 piano keyboard keys organ synth
        🥁 drum drums rimshot badum snare tss ba dum
        🎻 violin strings sad violin fiddle
        🎵 music song tune melody jingle theme note
        🎤 mic microphone sing singing karaoke
        📢 announce announcement megaphone attention psa
        😂 laugh laughing laughter lol lmao haha giggle chuckle cackle funny
        😭 cry crying sob sobbing tears wail
        😱 scream screaming shriek yell aah scared nooo noooo dun
        😡 angry rage mad furious
        😴 snore snoring sleep yawn boring
        😮 gasp shock shocked wow omg surprise surprised sheesh
        🤔 hmm think thinking suspense sus amogus impostor imposter
        🤢 gross ew eww yuck puke vomit
        🥳 party celebrate celebration yay hooray woohoo lets gooo poggers pog hype
        😈 evil villain devil muahaha
        🤡 clown circus honk honk
        👻 ghost spooky boo haunted
        💀 dead death skull rip oof bruh
        👽 alien ufo
        🤖 robot beep boop bot
        💩 poop fart toot
        👏 clap clapping applause cheer cheering ovation crowd
        👎 boo booing fail failure wrong nope denied
        👍 yes correct nice good approve
        👋 slap smack hit whack bonk hello hi bye goodbye
        👊 punch fight kick
        🦶 step steps footstep footsteps walk walking run running
        💋 kiss smooch mwah
        🐶 dog bark barking woof puppy
        🐱 cat meow purr kitten
        🐮 cow moo
        🐷 pig oink
        🐔 chicken rooster cluck cock
        🦆 duck quack
        🐸 frog ribbit croak
        🐴 horse neigh gallop
        🐑 sheep goat baa bleat
        🐺 wolf howl
        🦁 lion roar tiger growl
        🐵 monkey ape
        🐘 elephant
        🐦 bird tweet chirp crow seagull
        🦉 owl hoot
        🐝 bee buzz bug fly mosquito
        🐍 snake hiss
        🦗 cricket crickets silence awkward
        🦖 dinosaur dino monster godzilla
        🐉 dragon
        💥 boom explosion explode blast bang crash kaboom
        💣 bomb
        🔫 gun gunshot shot pew laser shoot
        ⚔ sword slash clash blade
        🏹 arrow bow
        🔥 fire burn flame fireball
        ⚡ zap electric lightning shock thunder
        💨 whoosh swoosh swish wind woosh dash yeet
        💧 drip drop water splash bloop pop bubble
        🌊 wave ocean sea
        🌧 rain storm
        ❄ ice freeze frozen cold
        ⏰ alarm clock timer tick tock time
        📞 phone ring ringing ringtone call telephone
        📻 radio static
        📺 tv television
        📸 camera shutter photo snap
        🚨 siren police alarm emergency warning
        🚗 car engine vroom drive tires skid
        🚂 train choo
        ✈ plane jet airplane
        🚀 rocket launch liftoff
        🚁 helicopter chopper
        🚢 ship boat foghorn
        🔨 hammer anvil clang build
        🔧 wrench fix tool
        🪚 saw
        🔑 key keys unlock lock
        🪙 coin coins
        💰 money cash kaching ka ching cha ching register jackpot
        🎰 slot casino
        🎲 dice
        🎮 game gaming level up powerup jump mario
        🏆 win winner victory champion trophy gg clutch
        🎯 hit bullseye target headshot
        ❌ error buzzer incorrect
        ✅ success done complete
        ❓ huh question
        ❗ alert exclamation
        🎉 confetti congrats congratulations sub subscribe subscriber follow follower donation dono raid bits cheer
        🎂 birthday
        🎄 christmas xmas
        🎃 halloween
        ❤ love heart aww
        💔 heartbreak emotional damage
        ⭐ star sparkle magic twinkle shine
        🔮 wizard spell
        👑 king queen royal
        ⚽ goal soccer football
        🏀 basketball
        ⚾ baseball
        🥊 boxing knockout
        🏁 race finish
        📣 cheerleader
        🔊 loud noise sound
        🔇 mute quiet shh shush
        🍺 beer cheers drink burp
        🍕 pizza food eat crunch munch
        🥤 slurp sip gulp
        🧻 flush toilet
        💤 zzz
        👶 baby
        👨 man guy dude bro
        👩 woman girl lady
        🧓 old
        🕺 dance disco
        🪩 groove
        🌈 rainbow
        🤫 secret whisper
        🧨 firework fireworks firecracker
        🪄 wand poof
        🧱 brick thud thump
        🪵 wood creak
        🥶 brr
        🥵 hot
        🧟 zombie groan
        🧛 vampire dracula
        🏴 pirate arr
        🤠 cowboy yeehaw western
        🥷 ninja
        🛎 reception service desk
        """;

    static readonly Dictionary<string, string> words = [];

    /// <summary>Every picture there is, each once, for the grid a person chooses from.</summary>
    public static readonly string[] All;

    static PadIcons()
    {
        var all = new List<string>();
        foreach (string line in List.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] parts = line.Split(' ');
            all.Add(parts[0]);
            foreach (string w in parts.Skip(1)) words.TryAdd(w, parts[0]);   // the first picture to claim a word keeps it
            // two neighbours on a line also count as a phrase: "air horn", "sad trombone"
            for (int i = 1; i < parts.Length - 1; i++) words.TryAdd(parts[i] + " " + parts[i + 1], parts[0]);
        }
        All = [.. all];
    }

    /// <summary>The picture for a sound called this, or null when no word of its name is known.</summary>
    public static string? For(string name)
    {
        string[] said = [.. new string(name.ToLowerInvariant().Select(c => char.IsLetter(c) ? c : ' ').ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries)];
        for (int i = 0; i < said.Length - 1; i++)
            if (words.TryGetValue(said[i] + " " + said[i + 1], out var pair)) return pair;
        foreach (string w in said)
            foreach (string form in new[] { w, w.TrimEnd('s'), w.EndsWith("ing") ? w[..^3] : w, w.EndsWith("ed") ? w[..^2] : w })
                if (words.TryGetValue(form, out var one)) return one;
        // "doorbell", "gunshots": a known word inside a longer one. The longest wins; short words would match by accident.
        return said.SelectMany(w => words.Keys.Where(k => k.Length >= 4 && w.Contains(k))).OrderByDescending(k => k.Length).Select(k => words[k]).FirstOrDefault();
    }
}
