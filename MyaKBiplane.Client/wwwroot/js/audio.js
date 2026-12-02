// Музыка и звуки из BT Biplanes.
//
// В оригинале весь звук — один MIDI-файл (ресурс `r` в bluetoothb.jar) и шесть
// отрезков времени из `h.java`, которые J2ME-плеер проигрывал по событиям.
// Отдельных wav/mp3 в ресурсах не было, поэтому здесь тот же файл разбирается
// и играется через Web Audio: дешевле по трафику и ближе к звучанию телефона.

(function () {
    "use strict";

    const MIDI_URL = "audio/bt-biplanes.mid";
    const STORAGE_KEY = "myakSoundEnabled";

    // Отрезки единственной мелодии, как в оригинале (в микросекундах):
    // тема, попадание, взрыв, итоги матча и катапульта.
    const SEGMENTS = {
        theme: [0, 23999976],
        hit: [27333308, 28296308],
        explosion: [29296308, 30629640],
        result: [31629640, 57879613],
        eject: [58879613, 60479613]
    };

    const MUSIC_ALIASES = {
        menu: "theme",
        match: "theme",
        result: "result"
    };

    const TIMBRES = {
        piano: { type: "triangle", attack: 0.006, release: 0.22, sustain: 0.3, decay: 2.4, cutoff: 4200 },
        pluck: { type: "sawtooth", attack: 0.004, release: 0.1, sustain: 0.18, decay: 4, cutoff: 3200 },
        brass: { type: "sawtooth", attack: 0.035, release: 0.12, sustain: 0.75, decay: 0.6, cutoff: 2400 },
        organ: { type: "square", attack: 0.02, release: 0.14, sustain: 0.7, decay: 0.4, cutoff: 1800 },
        bell: { type: "sine", attack: 0.005, release: 0.9, sustain: 0.45, decay: 1.4, cutoff: 5200 },
        bass: { type: "sine", attack: 0.012, release: 0.18, sustain: 0.65, decay: 1, cutoff: 900 },
        lead: { type: "triangle", attack: 0.012, release: 0.18, sustain: 0.55, decay: 1.1, cutoff: 3400 }
    };

    let context = null;
    let master = null;
    let musicGain = null;
    let effectGain = null;
    let noiseBuffer = null;
    let song = null;
    let loadPromise = null;

    let enabled = readEnabled();
    let unlocked = false;
    let wantedMusic = null;
    let playingMusic = null;
    let musicTimer = 0;
    let musicNodes = [];
    const lastEffectAt = {};
    const EFFECT_GAP = { hit: 0.12, explosion: 0.08, eject: 0.25 };

    window.addEventListener("pointerdown", unlock, { passive: true });
    window.addEventListener("keydown", unlock);
    window.addEventListener("touchstart", unlock, { passive: true });

    /** Запускает музыку. До первого жеста пользователя запрос запоминается. */
    function playMusic(name) {
        const segment = MUSIC_ALIASES[name] || name;

        if (!SEGMENTS[segment]) {
            return;
        }

        wantedMusic = segment;

        if (!enabled || !unlocked) {
            return;
        }

        startMusic(segment);
    }

    /** Останавливает музыку и запрещает её автозапуск до следующего вызова. */
    function stopMusic() {
        wantedMusic = null;
        stopMusicInternal();
    }

    /** Включает или выключает звук и запоминает выбор. */
    function setEnabled(value) {
        enabled = Boolean(value);
        writeEnabled(enabled);

        if (!enabled) {
            stopMusicInternal();
            return;
        }

        if (unlocked && wantedMusic) {
            startMusic(wantedMusic);
        }
    }

    /** Проигрывает короткий звук события. */
    function playEffect(name) {
        if (!enabled || !unlocked || !context || !song) {
            return;
        }

        const segment = SEGMENTS[name];

        if (!segment) {
            return;
        }

        const now = context.currentTime;
        const gap = EFFECT_GAP[name] || 0.05;
        const last = lastEffectAt[name] ?? -1;

        // Серия пуль за один выстрел не должна превращаться в кашу.
        if (last >= 0 && last + gap > now) {
            return;
        }

        lastEffectAt[name] = now;

        const start = segment[0] / 1e6;
        const end = segment[1] / 1e6;
        const when = now + 0.02;

        for (const note of song.notes) {
            if (note.time < start) {
                continue;
            }

            if (note.time >= end) {
                break;
            }

            playVoice(
                note,
                when + (note.time - start),
                Math.min(note.duration, end - note.time),
                effectGain);
        }
    }

    function unlock() {
        if (!enabled) {
            return;
        }

        ensureContext()
            .then(() => {
                unlocked = true;

                if (context.state === "suspended") {
                    context.resume().catch(() => { });
                }

                if (wantedMusic) {
                    startMusic(wantedMusic);
                }
            })
            .catch(() => { });
    }

    function ensureContext() {
        if (context) {
            return loadSong();
        }

        const AudioContextType = window.AudioContext || window.webkitAudioContext;

        if (!AudioContextType) {
            return Promise.reject(new Error("Web Audio не поддерживается"));
        }

        context = new AudioContextType();
        master = context.createGain();
        master.gain.value = 0.55;

        const compressor = context.createDynamicsCompressor();
        master.connect(compressor);
        compressor.connect(context.destination);

        musicGain = context.createGain();
        musicGain.gain.value = 0.6;
        musicGain.connect(master);

        effectGain = context.createGain();
        effectGain.gain.value = 0.85;
        effectGain.connect(master);

        noiseBuffer = createNoiseBuffer();

        return loadSong();
    }

    function loadSong() {
        if (song) {
            return Promise.resolve(song);
        }

        if (!loadPromise) {
            loadPromise = fetch(MIDI_URL)
                .then((response) => {
                    if (!response.ok) {
                        throw new Error("Не удалось загрузить " + MIDI_URL);
                    }

                    return response.arrayBuffer();
                })
                .then((buffer) => {
                    song = parseMidi(buffer);
                    return song;
                })
                .catch((error) => {
                    loadPromise = null;
                    console.warn("MyaKBiplane: музыка недоступна", error);
                    throw error;
                });
        }

        return loadPromise;
    }

    function startMusic(segment) {
        if (!context || !song || playingMusic === segment) {
            return;
        }

        stopMusicInternal();
        playingMusic = segment;
        scheduleMusicLoop(segment);
    }

    function scheduleMusicLoop(segment) {
        if (!context || !song || playingMusic !== segment || !enabled) {
            return;
        }

        const start = SEGMENTS[segment][0] / 1e6;
        const end = SEGMENTS[segment][1] / 1e6;
        const when = context.currentTime + 0.08;

        for (const note of song.notes) {
            if (note.time < start) {
                continue;
            }

            if (note.time >= end) {
                break;
            }

            const voice = playVoice(
                note,
                when + (note.time - start),
                Math.min(note.duration, end - note.time),
                musicGain);

            if (voice) {
                musicNodes.push(voice);
            }
        }

        pruneMusicNodes();

        const loopMilliseconds = Math.max(300, (end - start) * 1000);
        musicTimer = window.setTimeout(() => {
            musicTimer = 0;
            scheduleMusicLoop(segment);
        }, loopMilliseconds);
    }

    function stopMusicInternal() {
        if (musicTimer) {
            window.clearTimeout(musicTimer);
            musicTimer = 0;
        }

        for (const voice of musicNodes) {
            voice.stop();
        }

        musicNodes = [];
        playingMusic = null;
    }

    function pruneMusicNodes() {
        if (!context) {
            return;
        }

        const now = context.currentTime;
        musicNodes = musicNodes.filter((voice) => voice.endsAt > now);
    }

    function playVoice(note, when, duration, destination) {
        if (!context || !destination) {
            return null;
        }

        if (note.channel === 9) {
            return playDrum(note.note, when, destination);
        }

        const timbre = TIMBRES[timbreFor(note.program)];
        const frequency = 440 * Math.pow(2, (note.note - 69) / 12);
        const peak = Math.max(0.0001, (note.velocity / 127) * 0.22);
        const hold = Math.max(0.04, Math.min(duration, 4));
        const end = when + hold + timbre.release;

        const gain = context.createGain();
        const filter = context.createBiquadFilter();
        filter.type = "lowpass";
        filter.frequency.value = timbre.cutoff;
        filter.Q.value = 0.8;

        gain.connect(filter);
        filter.connect(destination);

        gain.gain.setValueAtTime(0.0001, when);
        gain.gain.exponentialRampToValueAtTime(peak, when + timbre.attack);
        gain.gain.exponentialRampToValueAtTime(
            Math.max(0.0001, peak * timbre.sustain),
            when + timbre.attack + Math.min(timbre.decay, hold));
        gain.gain.exponentialRampToValueAtTime(0.0001, end);

        const oscillator = context.createOscillator();
        oscillator.type = timbre.type;
        oscillator.frequency.value = frequency;
        oscillator.connect(gain);
        oscillator.start(when);
        oscillator.stop(end + 0.02);

        return voiceOf([oscillator], end);
    }

    function playDrum(note, when, destination) {
        if (note === 35 || note === 36) {
            return playKick(when, destination);
        }

        if (note === 38 || note === 40) {
            return playNoise(when, 0.14, 1800, "bandpass", 0.5, destination);
        }

        if (note === 42 || note === 44 || note === 46) {
            return playNoise(when, 0.045, 7200, "highpass", 0.24, destination);
        }

        return playNoise(when, 0.08, 3200, "bandpass", 0.3, destination);
    }

    function playKick(when, destination) {
        const oscillator = context.createOscillator();
        const gain = context.createGain();
        oscillator.type = "sine";
        oscillator.frequency.setValueAtTime(140, when);
        oscillator.frequency.exponentialRampToValueAtTime(45, when + 0.12);
        gain.gain.setValueAtTime(0.5, when);
        gain.gain.exponentialRampToValueAtTime(0.0001, when + 0.16);
        oscillator.connect(gain);
        gain.connect(destination);
        oscillator.start(when);
        oscillator.stop(when + 0.18);
        return voiceOf([oscillator], when + 0.18);
    }

    function playNoise(when, duration, frequency, filterType, volume, destination) {
        const source = context.createBufferSource();
        source.buffer = noiseBuffer;

        const filter = context.createBiquadFilter();
        filter.type = filterType;
        filter.frequency.value = frequency;

        const gain = context.createGain();
        gain.gain.setValueAtTime(volume, when);
        gain.gain.exponentialRampToValueAtTime(0.0001, when + duration);

        source.connect(filter);
        filter.connect(gain);
        gain.connect(destination);
        source.start(when);
        source.stop(when + duration + 0.02);

        return voiceOf([source], when + duration + 0.02);
    }

    function voiceOf(sources, endsAt) {
        return {
            endsAt,
            stop: () => {
                for (const source of sources) {
                    try {
                        source.stop();
                    } catch (error) {
                        // Источник уже остановлен — это нормально.
                    }
                }
            }
        };
    }

    function createNoiseBuffer() {
        const length = Math.max(1, Math.floor(context.sampleRate));
        const buffer = context.createBuffer(1, length, context.sampleRate);
        const data = buffer.getChannelData(0);

        for (let i = 0; i < length; i += 1) {
            data[i] = (Math.random() * 2) - 1;
        }

        return buffer;
    }

    function timbreFor(program) {
        if (program >= 56 && program <= 63) {
            return "brass";
        }

        if (program >= 16 && program <= 23) {
            return "organ";
        }

        if (program >= 13 && program <= 15) {
            return "bell";
        }

        if (program >= 104 && program <= 107) {
            return "pluck";
        }

        if (program >= 32 && program <= 39) {
            return "bass";
        }

        if (program >= 0 && program <= 7) {
            return "piano";
        }

        return "lead";
    }

    function readEnabled() {
        try {
            return window.localStorage.getItem(STORAGE_KEY) !== "false";
        } catch (error) {
            return true;
        }
    }

    function writeEnabled(value) {
        try {
            window.localStorage.setItem(STORAGE_KEY, value ? "true" : "false");
        } catch (error) {
            // Без хранилища настройка живёт только до перезагрузки.
        }
    }

    /** Разбирает MIDI в список нот с абсолютным временем в секундах. */
    function parseMidi(buffer) {
        const bytes = new Uint8Array(buffer);
        let position = 0;

        const readByte = () => bytes[position++];
        const readShort = () => (readByte() << 8) | readByte();
        const readInt = () => ((readShort() << 16) | readShort()) >>> 0;
        const readTag = () => {
            let text = "";

            for (let i = 0; i < 4; i += 1) {
                text += String.fromCharCode(readByte());
            }

            return text;
        };
        const readVariable = () => {
            let value = 0;
            let byte;

            do {
                byte = readByte();
                value = (value << 7) | (byte & 0x7f);
            } while (byte & 0x80);

            return value;
        };

        if (readTag() !== "MThd") {
            throw new Error("Файл не является MIDI");
        }

        const headerLength = readInt();
        readShort();
        const trackCount = readShort();
        const division = readShort() || 480;
        position += Math.max(0, headerLength - 6);

        const notes = [];
        const tempos = [];

        for (let track = 0; track < trackCount; track += 1) {
            const trackLength = readTag() === "MTrk" ? readInt() : 0;

            if (!trackLength) {
                break;
            }

            const trackEnd = position + trackLength;
            const programs = new Array(16).fill(0);
            const open = new Map();
            let tick = 0;
            let running = 0;

            while (position < trackEnd) {
                tick += readVariable();
                let status = bytes[position];

                if (status & 0x80) {
                    position += 1;
                } else {
                    status = running;
                }

                if (status < 0xf0) {
                    running = status;
                }

                if (status === 0xff) {
                    const meta = readByte();
                    const length = readVariable();

                    if (meta === 0x51 && length === 3) {
                        tempos.push({
                            tick,
                            microseconds: (readByte() << 16) | (readByte() << 8) | readByte()
                        });
                    } else {
                        position += length;
                    }

                    continue;
                }

                if (status === 0xf0 || status === 0xf7) {
                    position += readVariable();
                    continue;
                }

                const channel = status & 0x0f;
                const kind = status & 0xf0;
                const first = readByte();
                const second = kind === 0xc0 || kind === 0xd0 ? 0 : readByte();

                if (kind === 0xc0) {
                    programs[channel] = first;
                    continue;
                }

                const key = (channel << 8) | first;

                if (kind === 0x90 && second > 0) {
                    if (!open.has(key)) {
                        open.set(key, []);
                    }

                    open.get(key).push({
                        tick,
                        channel,
                        note: first,
                        velocity: second,
                        program: programs[channel]
                    });
                } else if (kind === 0x80 || (kind === 0x90 && second === 0)) {
                    const stack = open.get(key);

                    if (stack && stack.length) {
                        const note = stack.pop();
                        note.duration = Math.max(1, tick - note.tick);
                        notes.push(note);
                    }
                }
            }

            // Незакрытые ноты тоже должны звучать.
            for (const stack of open.values()) {
                for (const note of stack) {
                    note.duration = division;
                    notes.push(note);
                }
            }

            position = trackEnd;
        }

        tempos.sort((left, right) => left.tick - right.tick);

        if (tempos.length === 0 || tempos[0].tick > 0) {
            tempos.unshift({ tick: 0, microseconds: 500000 });
        }

        const secondsAt = (tick) => {
            let seconds = 0;
            let lastTick = 0;
            let tempo = 500000;

            for (const change of tempos) {
                if (change.tick >= tick) {
                    break;
                }

                seconds += ((change.tick - lastTick) * tempo) / (division * 1e6);
                lastTick = change.tick;
                tempo = change.microseconds;
            }

            return seconds + ((tick - lastTick) * tempo) / (division * 1e6);
        };

        for (const note of notes) {
            note.time = secondsAt(note.tick);
            note.duration = Math.max(0.02, secondsAt(note.tick + note.duration) - note.time);
        }

        notes.sort((left, right) => left.time - right.time);

        return { notes };
    }

    window.myakAudio = {
        playMusic,
        stopMusic,
        playEffect,
        setEnabled,
        isEnabled: () => enabled
    };
})();
