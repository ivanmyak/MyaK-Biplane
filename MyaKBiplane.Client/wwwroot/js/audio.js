// Музыка и звуки из BT Biplanes.
//
// В оригинале весь звук — один MIDI-файл (ресурс `r` в bluetoothb.jar) и отрезки
// времени из `h.java`. Здесь файл разделён по событиям: theme/hit/explosion/result/eject,
// а короткие эффекты записаны отдельными файлами. Всё играется через Web Audio —
// отдельные MIDI-файлы весят меньше любого жёсткого рендера и звучат как на телефоне.

(function () {
    "use strict";

    const AUDIO_DIR = "audio/";
    const STORAGE_KEY = "myakSoundEnabled";
    const MUSIC_VOLUME_KEY = "myakMusicVolume";
    const EFFECTS_VOLUME_KEY = "myakEffectsVolume";
    const MUSIC_RESTORE_KEY = "myakMusicRestore";
    const EFFECTS_RESTORE_KEY = "myakEffectsRestore";

    // Базовая громкость каналов при ползунке на 100%.
    const MUSIC_BASE = 0.6;
    const EFFECT_BASE = 0.85;
    const DEFAULT_VOLUME = 0.7;

    const MIDI_EFFECTS = new Set(["hit", "explosion", "result", "eject"]);
    const SAMPLE_EFFECTS = {
        shot: "shot.wav",
        spearCharged: "spear-charge.wav",
        spearThrown: "spear-throw.wav",
        planeCrash: "plane-crash.wav",
        pilotCrash: "pilot-crash.wav",
        wingFlap: "wing-flap.wav"
    };

    // Записанные крики при натяжении и броске заметно громче остальных эффектов.
    const EFFECT_VOLUME = { spearCharged: 0.65, spearThrown: 0.65, wingFlap: 0.4 };

    const TIMBRES = {
        keys: { type: "triangle", attack: 0.006, release: 0.22, sustain: 0.3, decay: 2.4, cutoff: 4200 },
        pluck: { type: "sawtooth", attack: 0.004, release: 0.1, sustain: 0.18, decay: 4, cutoff: 3200 },
        brass: { type: "sawtooth", attack: 0.035, release: 0.12, sustain: 0.75, decay: 0.6, cutoff: 2400 },
        organ: { type: "square", attack: 0.02, release: 0.14, sustain: 0.7, decay: 0.4, cutoff: 1800 },
        bell: { type: "sine", attack: 0.005, release: 0.9, sustain: 0.45, decay: 1.4, cutoff: 5200 },
        bass: { type: "sine", attack: 0.012, release: 0.18, sustain: 0.65, decay: 1, cutoff: 900 },
        strings: {
            type: "sawtooth", attack: 0.07, release: 0.35, sustain: 0.85,
            decay: 1.2, cutoff: 2600, vibrato: true
        },
        lead: { type: "triangle", attack: 0.012, release: 0.18, sustain: 0.55, decay: 1.1, cutoff: 3400 }
    };

    let context = null;
    let master = null;
    let musicGain = null;
    let effectGain = null;
    let noiseBuffer = null;

    // В картах раздельно лежат незавершённые загрузки и готовые данные:
    // loadAsset всегда возвращает Promise, иначе повторный вызов .then упадёт.
    const pending = new Map();
    const loaded = new Map();
    // Громкость хранится раздельно: музыка и эффекты. Ноль означает mute.
    let musicVolume = readStoredVolume(MUSIC_VOLUME_KEY);
    let effectsVolume = readStoredVolume(EFFECTS_VOLUME_KEY);

    // Старая настройка «звук вкл/выкл» переносится в обе новые громкости.
    if (musicVolume === null || effectsVolume === null) {
        const legacy = readEnabled();
        const fallback = legacy ? 1 : 0;

        if (musicVolume === null) {
            musicVolume = fallback;
        }

        if (effectsVolume === null) {
            effectsVolume = fallback;
        }
    }

    let musicRestore = readStoredVolume(MUSIC_RESTORE_KEY)
        ?? (musicVolume > 0 ? musicVolume : DEFAULT_VOLUME);
    let effectsRestore = readStoredVolume(EFFECTS_RESTORE_KEY)
        ?? (effectsVolume > 0 ? effectsVolume : DEFAULT_VOLUME);
    let battleMode = false;
    let themeBeforeMute = false;
    let unlocked = false;
    let wantedTheme = false;
    let themePlaying = false;
    let themeNodes = [];
    let themeTimer = 0;
    let chargeVoice = null;
    // Звуки действий глушатся на паузе, в окне обучения и после матча.
    let effectsPaused = false;
    // Итоговая тема живёт дольше кадра и останавливается отдельно.
    let resultNodes = [];
    const lastEffectAt = {};
    const EFFECT_GAP = {
        hit: 0.12, explosion: 0.08, eject: 0.25,
        shot: 0.05, spearCharged: 0.2, spearThrown: 0.15,
        planeCrash: 0.2, pilotCrash: 0.2,
        wingFlap: 0.34,
        result: 30 // итоговая тема длиннее любого интервала между кадрами
    };

    window.addEventListener("pointerdown", unlock, { passive: true });
    window.addEventListener("keydown", unlock);
    window.addEventListener("touchstart", unlock, { passive: true });

    /** Запускает главную тему один раз. До первого жеста запрос запоминается. */
    function playTheme() {
        wantedTheme = true;

        if (musicVolume <= 0 || !unlocked) {
            return;
        }

        loadAsset("theme", "midi")
            .then(() => {
                stopThemeInternal();
                const when = context.currentTime + 0.06;
                themeNodes = scheduleMidi("theme", musicGain, 1, when);
                wantedTheme = false;
                setThemeState(true);

                // Когда мелодия доиграет, кнопка снова становится «play».
                var themeEnd = 0;

                for (const voice of themeNodes) {
                    themeEnd = Math.max(themeEnd, voice.endsAt);
                }

                themeTimer = window.setTimeout(
                    () => {
                        themeTimer = 0;
                        setThemeState(false);
                    },
                    Math.max(0, (themeEnd - context.currentTime) * 1000));
            })
            .catch(() => { });
    }

    /** Останавливает тему и запрещает её автозапуск. */
    function stopTheme() {
        wantedTheme = false;
        themeBeforeMute = false;
        stopThemeInternal();
    }

    /** Переключает состояние кнопки: play или pause. */
    function toggleTheme() {
        if (themePlaying) {
            stopTheme();
        } else {
            playTheme();
        }
    }

    function isThemePlaying() {
        return themePlaying;
    }

    function setThemeState(value) {
        themePlaying = value;

        if (typeof document !== "undefined") {
            document.body.dataset.themePlaying = value ? "true" : "false";
        }
    }

    /**
     * Включает или выключает весь звук: при выключении обе громкости падают в ноль,
     * при включении восстанавливаются прежние позиции.
     */
    function setEnabled(value) {
        if (value) {
            if (musicVolume <= 0) {
                musicVolume = musicRestore > 0 ? musicRestore : DEFAULT_VOLUME;
            }

            if (effectsVolume <= 0) {
                effectsVolume = effectsRestore > 0 ? effectsRestore : DEFAULT_VOLUME;
            }

            const resumeTheme = themeBeforeMute;
            themeBeforeMute = false;
            persistVolumes();
            applyMusicGain();
            applyEffectsGain();

            if (wantedTheme || resumeTheme) {
                playTheme();
            }

            unlock();
            return;
        }

        if (musicVolume > 0) {
            musicRestore = musicVolume;
        }

        if (effectsVolume > 0) {
            effectsRestore = effectsVolume;
        }

        const wasPlaying = themePlaying || wantedTheme;
        musicVolume = 0;
        effectsVolume = 0;
        persistVolumes();
        applyMusicGain();
        applyEffectsGain();
        stopTheme();
        stopCharge();
        themeBeforeMute = wasPlaying;
    }

    /** Звук включён, если хотя бы один канал слышен. */
    function isEnabled() {
        return musicVolume > 0 || effectsVolume > 0;
    }

    /** Слышна ли музыка: главная и итоговая темы. */
    function isMusicEnabled() {
        return musicVolume > 0;
    }

    /** Возвращает текущие громкости в диапазоне 0..1 и состояние mute. */
    function getVolumes() {
        return {
            music: musicVolume,
            effects: effectsVolume,
            musicMuted: musicVolume <= 0,
            effectsMuted: effectsVolume <= 0
        };
    }

    /** Меняет громкость музыки; ноль оставляет запомненную позицию для unmute. */
    function setMusicVolume(value) {
        const volume = clampVolume(value);
        musicVolume = volume;

        if (volume > 0) {
            musicRestore = volume;
        }

        persistVolumes();
        applyMusicGain();
        unlock();
        return getVolumes();
    }

    /** Меняет громкость эффектов; ноль оставляет запомненную позицию для unmute. */
    function setEffectsVolume(value) {
        const volume = clampVolume(value);
        effectsVolume = volume;

        if (volume > 0) {
            effectsRestore = volume;
        } else {
            stopCharge();
        }

        persistVolumes();
        applyEffectsGain();
        unlock();
        return getVolumes();
    }

    /** Заглушает или возвращает музыку на прежнюю громкость. */
    function toggleMusicMute() {
        if (musicVolume > 0) {
            musicRestore = musicVolume;
            const wasPlaying = themePlaying || wantedTheme;
            stopTheme();
            themeBeforeMute = wasPlaying;
            musicVolume = 0;
        } else {
            musicVolume = musicRestore > 0 ? musicRestore : DEFAULT_VOLUME;

            if (themeBeforeMute || wantedTheme) {
                themeBeforeMute = false;
                playTheme();
            }
        }

        persistVolumes();
        applyMusicGain();
        unlock();
        return getVolumes();
    }

    /** Заглушает или возвращает эффекты на прежнюю громкость. */
    function toggleEffectsMute() {
        if (effectsVolume > 0) {
            effectsRestore = effectsVolume;
            effectsVolume = 0;
            stopCharge();
        } else {
            effectsVolume = effectsRestore > 0 ? effectsRestore : DEFAULT_VOLUME;
        }

        persistVolumes();
        applyEffectsGain();
        unlock();
        return getVolumes();
    }

    function applyMusicGain() {
        if (!context || !musicGain) {
            return;
        }

        const level = MUSIC_BASE * musicVolume * (battleMode ? 0.5 : 1);
        musicGain.gain.setTargetAtTime(level, context.currentTime, 0.05);
    }

    function applyEffectsGain() {
        if (!context || !effectGain) {
            return;
        }

        const level = effectsPaused ? 0 : EFFECT_BASE * effectsVolume;
        effectGain.gain.setTargetAtTime(level, context.currentTime, 0.05);
    }

    /**
     * Останавливает и возобновляет звуки действий, не трогая музыку:
     * так пауза гасит выстрелы и взрывы, но оставляет тему боя.
     */
    function setEffectsPaused(paused) {
        const value = Boolean(paused);

        if (effectsPaused === value) {
            return;
        }

        effectsPaused = value;

        if (effectsPaused) {
            stopCharge();
        }

        applyEffectsGain();
    }

    /** Останавливает итоговую тему матча, чтобы она не тянулась в меню. */
    function stopResult() {
        stopResultInternal();
        lastEffectAt.result = -1;
    }

    /** Останавливает всю музыку матча: тему и итоговый проигрыш. */
    function stopMusic() {
        stopTheme();
        stopResult();
        // Канвас остановлен, поэтому кадров для паузы звуков больше не будет.
        setEffectsPaused(true);
    }

    function stopResultInternal() {
        for (const voice of resultNodes) {
            voice.stop();
        }

        resultNodes = [];
    }

    function clampVolume(value) {
        const volume = Number(value);

        if (!Number.isFinite(volume)) {
            return 0;
        }

        return Math.max(0, Math.min(1, volume));
    }

    function persistVolumes() {
        writeStoredValue(MUSIC_VOLUME_KEY, musicVolume);
        writeStoredValue(EFFECTS_VOLUME_KEY, effectsVolume);
        writeStoredValue(MUSIC_RESTORE_KEY, musicRestore);
        writeStoredValue(EFFECTS_RESTORE_KEY, effectsRestore);
    }

    /** Проигрывает звук события: MIDI-отрезок или записанный файл. */
    function playEffect(name) {
        if (!unlocked || !context) {
            return;
        }

        // Итоговая тема относится к музыке, остальные эффекты — к звукам действий.
        const isMusic = name === "result";

        if (isMusic ? musicVolume <= 0 : effectsVolume <= 0) {
            return;
        }

        // На паузе события не должны звучать, даже если рендерер их пропустил.
        if (!isMusic && effectsPaused) {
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

        // Бросок завершает натяжение — голосовой звук должен оборваться.
        if (name === "spearThrown") {
            stopCharge();
        }

        if (isMusic) {
            loadAsset(name, "midi")
                .then(() => {
                    stopResultInternal();
                    resultNodes = scheduleMidi(name, musicGain, 1, now + 0.02);
                })
                .catch(() => { });
            return;
        }

        if (MIDI_EFFECTS.has(name)) {
            loadAsset(name, "midi")
                .then(() => scheduleMidi(name, effectGain, 1, now + 0.02))
                .catch(() => { });
            return;
        }

        if (SAMPLE_EFFECTS[name]) {
            loadAsset(name, "sample")
                .then((buffer) => playBuffer(buffer, effectGain, now + 0.01, EFFECT_VOLUME[name] || 1))
                .catch(() => { });
        }
    }

    /**
     * Тянет звук натяжения вместе с зарядом копья: громкость и темп растут
     * до полного натяжения, дальше рост останавливается.
     */
    function setCharge(value) {
        const charge = Math.max(0, Math.min(1, value || 0));

        // На паузе и после матча натяжение не должно звучать.
        if (effectsPaused) {
            stopCharge();
            return;
        }

        if (effectsVolume <= 0 || !unlocked || !context) {
            return;
        }

        if (charge <= 0) {
            stopCharge();
            return;
        }

        loadAsset("spearCharged", "sample")
            .then((buffer) => {
                if (charge <= 0) {
                    return;
                }

                const now = context.currentTime;

                if (!chargeVoice) {
                    const source = context.createBufferSource();
                    const gain = context.createGain();
                    const filter = context.createBiquadFilter();
                    filter.type = "lowpass";
                    filter.frequency.value = 700;
                    gain.gain.value = 0.0001;
                    source.buffer = buffer;
                    source.connect(filter);
                    filter.connect(gain);
                    gain.connect(effectGain);
                    source.start(now);
                    chargeVoice = { source, gain, filter };
                }

                const volume = (0.35 + (0.65 * charge)) * (EFFECT_VOLUME.spearCharged || 1);
                chargeVoice.gain.gain.setTargetAtTime(volume, now, 0.05);
                chargeVoice.source.playbackRate.setTargetAtTime(0.85 + (0.35 * charge), now, 0.05);
                chargeVoice.filter.frequency.setTargetAtTime(700 + (3500 * charge), now, 0.05);
            })
            .catch(() => { });
    }

    function stopCharge() {
        if (!chargeVoice) {
            return;
        }

        const voice = chargeVoice;
        chargeVoice = null;
        const now = context.currentTime;
        voice.gain.gain.setTargetAtTime(0.0001, now, 0.02);
        voice.source.stop(now + 0.1);
    }

    /** Приглушает музыку во время боя, не меняя пользовательскую громкость. */
    function setBattleMode(inBattle) {
        battleMode = Boolean(inBattle);
        applyMusicGain();
    }

    function unlock() {
        if (!isEnabled()) {
            return;
        }

        ensureContext()
            .then(() => {
                unlocked = true;

                if (context.state === "suspended") {
                    context.resume().catch(() => { });
                }

                if (wantedTheme) {
                    playTheme();
                }
            })
            .catch(() => { });
    }

    function ensureContext() {
        if (context) {
            return Promise.resolve();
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
        musicGain.gain.value = MUSIC_BASE * musicVolume * (battleMode ? 0.5 : 1);
        musicGain.connect(master);

        effectGain = context.createGain();
        effectGain.gain.value = effectsPaused ? 0 : EFFECT_BASE * effectsVolume;
        effectGain.connect(master);

        noiseBuffer = createNoiseBuffer();

        return Promise.resolve();
    }

    function loadAsset(name, kind) {
        const key = `${kind}:${name}`;

        if (loaded.has(key)) {
            return Promise.resolve(loaded.get(key));
        }

        if (pending.has(key)) {
            return pending.get(key);
        }

        const url = AUDIO_DIR + (kind === "midi" ? name + ".mid" : SAMPLE_EFFECTS[name]);
        const promise = fetch(url)
            .then((response) => {
                if (!response.ok) {
                    throw new Error("Не удалось загрузить " + url);
                }

                return response.arrayBuffer();
            })
            .then((buffer) => (kind === "midi" ? parseMidi(buffer) : context.decodeAudioData(buffer)))
            .then((value) => {
                loaded.set(key, value);
                pending.delete(key);
                return value;
            })
            .catch((error) => {
                pending.delete(key);
                console.warn("MyaKBiplane: звук недоступен", error);
                throw error;
            });

        pending.set(key, promise);
        return promise;
    }

    function scheduleMidi(name, destination, level, when) {
        const song = loaded.get(`midi:${name}`);

        if (!song || !song.notes) {
            return [];
        }

        const voices = [];

        for (const note of song.notes) {
            const voice = playVoice(note, when + note.time, note.duration, destination, level);

            if (voice) {
                voices.push(voice);
            }
        }

        return voices;
    }

    function playBuffer(buffer, destination, when, volume) {
        const source = context.createBufferSource();
        const gain = context.createGain();
        gain.gain.value = volume || 1;
        source.buffer = buffer;
        source.connect(gain);
        gain.connect(destination);
        source.start(when);
    }

    function stopThemeInternal() {
        if (themeTimer) {
            window.clearTimeout(themeTimer);
            themeTimer = 0;
        }

        for (const voice of themeNodes) {
            voice.stop();
        }

        themeNodes = [];
        setThemeState(false);
    }

    function playVoice(note, when, duration, destination, level) {
        if (!context || !destination) {
            return null;
        }

        if (note.channel === 9) {
            return playDrum(note.note, when, destination);
        }

        const timbre = TIMBRES[timbreFor(note.program)];
        const frequency = 440 * Math.pow(2, (note.note - 69) / 12);
        const peak = Math.max(0.0001, (note.velocity / 127) * 0.22 * (level || 1));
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

        const sources = [oscillator];

        if (timbre.vibrato) {
            const lfo = context.createOscillator();
            const depth = context.createGain();
            lfo.frequency.value = 5.5;
            depth.gain.value = frequency * 0.006;
            lfo.connect(depth);
            depth.connect(oscillator.frequency);
            lfo.start(when);
            lfo.stop(end + 0.02);
            sources.push(lfo);
        }

        return voiceOf(sources, end);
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

        if ((program >= 40 && program <= 43) || (program >= 48 && program <= 51)) {
            return "strings";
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
            return "keys";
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

    /** Читает громкость 0..1; null означает, что настройки ещё нет. */
    function readStoredVolume(key) {
        try {
            const raw = window.localStorage.getItem(key);

            if (raw === null) {
                return null;
            }

            const value = Number(raw);
            return Number.isFinite(value) ? Math.max(0, Math.min(1, value)) : null;
        } catch (error) {
            return null;
        }
    }

    function writeStoredValue(key, value) {
        try {
            window.localStorage.setItem(key, String(value));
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
        playTheme,
        stopTheme,
        toggleTheme,
        isThemePlaying,
        setBattleMode,
        setEffectsPaused,
        stopResult,
        stopMusic,
        setCharge,
        playEffect,
        setEnabled,
        isEnabled,
        isMusicEnabled,
        getVolumes,
        setMusicVolume,
        setEffectsVolume,
        toggleMusicMute,
        toggleEffectsMute
    };
})();
