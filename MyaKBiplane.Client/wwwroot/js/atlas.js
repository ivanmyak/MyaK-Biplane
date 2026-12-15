// Спрайт-атласы моделей: PNG + JSON с кадрами, якорем и анимациями.
//
// Формат не зависит от игры: те же файлы можно показать в tools/model-preview.html.
// Анимация считается от игрового elapsed, а не от Date.now(), поэтому не ломает
// детерминизм симуляции. Звуки моделей — только косметика на клиенте.

(function () {
    "use strict";

    const models = new Map();
    const images = new Map();
    const tinted = new Map();
    const white = new WeakMap();
    // Ключ события — стабильная строка вида "plane:7", а не объект из снимка:
    // снимок парсится заново каждый кадр, и WeakMap терял бы minInterval.
    const eventState = new Map();

    function resolve(url) {
        try {
            return new URL(url, document.baseURI).href;
        } catch {
            return url;
        }
    }

    function parseColor(value) {
        if (typeof value !== "string") {
            return { r: 255, g: 255, b: 255, a: 255 };
        }

        const hex = value.trim();

        if (hex.startsWith("#")) {
            let digits = hex.slice(1);

            if (digits.length === 3) {
                digits = digits.split("").map((part) => part + part).join("");
            }

            if (digits.length === 6 || digits.length === 8) {
                const alpha = digits.length === 8
                    ? parseInt(digits.slice(6, 8), 16)
                    : 255;

                return {
                    r: parseInt(digits.slice(0, 2), 16),
                    g: parseInt(digits.slice(2, 4), 16),
                    b: parseInt(digits.slice(4, 6), 16),
                    a: alpha
                };
            }
        }

        const match = hex.match(/rgba?\(([^)]+)\)/i);

        if (match) {
            const parts = match[1].split(",").map((part) => part.trim());

            return {
                r: parseInt(parts[0], 10) || 0,
                g: parseInt(parts[1], 10) || 0,
                b: parseInt(parts[2], 10) || 0,
                a: parts.length > 3
                    ? Math.round((parseFloat(parts[3]) || 0) * 255)
                    : 255
            };
        }

        return { r: 255, g: 255, b: 255, a: 255 };
    }

    function makeCanvas(width, height) {
        const canvas = document.createElement("canvas");
        canvas.width = Math.max(1, Math.round(width));
        canvas.height = Math.max(1, Math.round(height));
        return canvas;
    }

    function loadImage(url) {
        const key = resolve(url);

        if (images.has(key)) {
            return images.get(key);
        }

        const promise = new Promise((resolveImage, rejectImage) => {
            const image = new Image();
            image.decoding = "async";
            image.onload = () => resolveImage(image);
            image.onerror = () => rejectImage(new Error(`atlas: не удалось загрузить ${key}`));
            image.src = key;
        });

        images.set(key, promise);
        return promise;
    }

    function luminance(color) {
        return 0.299 * color.r + 0.587 * color.g + 0.114 * color.b;
    }

    function clampByte(value) {
        return Math.max(0, Math.min(255, Math.round(value)));
    }

    // Перекрашивает служебные цвета PNG в палитру команды. Кэш на палитру,
    // чтобы не перебирать пиксели каждый кадр.
    //
    // Сравнение идёт по ближайшему ключу, а не по точному совпадению: у
    // сглаженных моделей края и полупрозрачные тени дают промежуточные цвета.
    // Яркость пикселя относительно ключа сохраняется как коэффициент, поэтому
    // тень на крыле не исчезает после перекраски в другой цвет.
    function tintImage(image, mapping, palette) {
        const signature = [
            image.src,
            palette?.body,
            palette?.hide,
            palette?.accent,
            palette?.ink
        ].join("|");

        if (tinted.has(signature)) {
            return tinted.get(signature);
        }

        const canvas = makeCanvas(image.naturalWidth, image.naturalHeight);
        const ctx = canvas.getContext("2d", { willReadFrequently: true });
        ctx.drawImage(image, 0, 0);

        let data;

        try {
            data = ctx.getImageData(0, 0, canvas.width, canvas.height);
        } catch {
            return image;
        }

        const keys = Object.entries(mapping).map(([from, role]) => {
            const source = parseColor(from);

            return {
                source,
                target: parseColor(palette?.[role] || from),
                luminance: Math.max(4, luminance(source))
            };
        });

        const bytes = data.data;

        for (let i = 0; i < bytes.length; i += 4) {
            if (bytes[i + 3] === 0) {
                continue;
            }

            let entry = keys[0];
            let best = Infinity;

            for (const candidate of keys) {
                const dr = bytes[i] - candidate.source.r;
                const dg = bytes[i + 1] - candidate.source.g;
                const db = bytes[i + 2] - candidate.source.b;
                const distance = dr * dr + dg * dg + db * db;

                if (distance < best) {
                    best = distance;
                    entry = candidate;
                }
            }

            const value = luminance({
                r: bytes[i],
                g: bytes[i + 1],
                b: bytes[i + 2]
            });

            const shade = Math.max(0.45, Math.min(1.35, value / entry.luminance));

            bytes[i] = clampByte(entry.target.r * shade);
            bytes[i + 1] = clampByte(entry.target.g * shade);
            bytes[i + 2] = clampByte(entry.target.b * shade);

            if (entry.target.a !== 255) {
                // Полупрозрачные тени должны остаться тенями: масштабируем
                // исходную альфу, а не заменяем её альфой палитры.
                bytes[i + 3] = Math.round(bytes[i + 3] * entry.target.a / 255);
            }
        }

        ctx.putImageData(data, 0, 0);
        tinted.set(signature, canvas);
        return canvas;
    }

    // Белый силуэт для hitFlash: сохраняет форму, но убирает цвета.
    // Ключ — сам объект Image/Canvas: у tinted-canvas нет src.
    function whiteImage(image) {
        if (white.has(image)) {
            return white.get(image);
        }

        const canvas = makeCanvas(image.naturalWidth, image.naturalHeight);
        const ctx = canvas.getContext("2d", { willReadFrequently: true });
        ctx.drawImage(image, 0, 0);

        let data;

        try {
            data = ctx.getImageData(0, 0, canvas.width, canvas.height);
        } catch {
            return image;
        }

        const bytes = data.data;

        for (let i = 0; i < bytes.length; i += 4) {
            if (bytes[i + 3] === 0) {
                continue;
            }

            bytes[i] = 255;
            bytes[i + 1] = 255;
            bytes[i + 2] = 255;
        }

        ctx.putImageData(data, 0, 0);
        white.set(image, canvas);
        return canvas;
    }

    function validate(data, id) {
        if (!data || !Array.isArray(data.frames) || data.frames.length === 0) {
            throw new Error(`atlas ${id}: нет кадров frames`);
        }

        if (!data.animations || typeof data.animations !== "object") {
            throw new Error(`atlas ${id}: нет animations`);
        }

        for (const [name, animation] of Object.entries(data.animations)) {
            if (!Array.isArray(animation.frames) || animation.frames.length === 0) {
                throw new Error(`atlas ${id}: анимация ${name} без кадров`);
            }

            for (const frame of animation.frames) {
                if (!Number.isInteger(frame) || frame < 0 || frame >= data.frames.length) {
                    throw new Error(`atlas ${id}: анимация ${name} ссылается на кадр ${frame}`);
                }
            }
        }
    }

    async function loadModel(id, url) {
        const modelUrl = resolve(url);
        const response = await fetch(modelUrl, { cache: "no-cache" });

        if (!response.ok) {
            throw new Error(`atlas ${id}: HTTP ${response.status} для ${url}`);
        }

        const data = await response.json();
        validate(data, id);

        const sources = data.variants
            ? Object.values(data.variants)
            : [data.image];

        const loaded = new Map();

        await Promise.all(sources.filter(Boolean).map(async (source) => {
            // Картинки лежат рядом с model.json, а не рядом со страницей.
            const image = await loadImage(new URL(source, modelUrl).href);

            for (const frame of data.frames) {
                if (frame.x + frame.w > image.naturalWidth
                    || frame.y + frame.h > image.naturalHeight) {
                    console.warn(
                        `atlas ${id}: кадр ${frame.x},${frame.y} ${frame.w}×${frame.h} `
                        + `выходит за пределы ${source} (${image.naturalWidth}×${image.naturalHeight})`);
                    break;
                }
            }

            loaded.set(source, image);
        }));

        const model = { id, data, images: loaded };
        models.set(id, model);
        return model;
    }

    // manifest.json: { "models": { "biplane": "models/biplane/model.json" } }
    async function loadManifest(url) {
        const response = await fetch(resolve(url), { cache: "no-cache" });

        if (!response.ok) {
            throw new Error(`atlas: HTTP ${response.status} для ${url}`);
        }

        const manifest = await response.json();
        const entries = Object.entries(manifest.models || {});

        const results = await Promise.allSettled(
            entries.map(([id, path]) => loadModel(id, path)));

        for (const result of results) {
            if (result.status === "rejected") {
                console.warn("atlas:", result.reason);
            }
        }

        return models;
    }

    function frameAt(model, animation, elapsed) {
        const list = animation.frames;
        const fps = animation.fps || 0;
        let position = 0;

        if (fps > 0) {
            const tick = Math.floor(Math.max(0, elapsed || 0) * fps);

            position = animation.loop === false
                ? Math.min(list.length - 1, tick)
                : tick % list.length;
        }

        const index = list[position];
        const rect = model.data.frames[index];

        return rect ? { ...rect, index } : null;
    }

    function selectImage(model, slot, flash, palette) {
        const source = model.data.variants?.[String(slot)] || model.data.image;
        const image = model.images.get(source);

        if (!image) {
            return null;
        }

        const colored = model.data.tint
            ? tintImage(image, model.data.tint, palette)
            : image;

        return flash ? whiteImage(colored) : colored;
    }

    function emitEvents(model, state, frameIndex, elapsed, key, enabled) {
        if (!enabled || !key) {
            return;
        }

        const list = model.data.events?.[state];

        if (!list || list.length === 0) {
            return;
        }

        let entry = eventState.get(key);

        if (!entry) {
            entry = { state, frame: -1, last: {} };
            eventState.set(key, entry);
        }

        if (entry.state !== state) {
            entry.state = state;
            entry.frame = -1;
        }

        if (entry.frame === frameIndex) {
            return;
        }

        entry.frame = frameIndex;

        for (const event of list) {
            if (event.frame !== frameIndex || !event.sound) {
                continue;
            }

            const minInterval = event.minInterval ?? 0;
            const last = entry.last[event.sound];

            // elapsed может откатиться в новом матче — тогда паузу не держим.
            if (minInterval > 0
                && last !== undefined
                && elapsed >= last
                && elapsed - last < minInterval) {
                continue;
            }

            entry.last[event.sound] = elapsed;
            window.myakAudio?.playEffect?.(event.sound);
        }
    }

    /**
     * Рисует кадр модели в текущем трансформе Canvas.
     * Возвращает false, если модели нет — вызывающий код рисует запасной вариант.
     */
    function draw(ctx, id, state, elapsed, options = {}) {
        const model = models.get(id);

        if (!model) {
            return false;
        }

        const animation = model.data.animations[state] || model.data.animations.idle;

        if (!animation) {
            return false;
        }

        const frame = frameAt(model, animation, elapsed);

        if (!frame) {
            return false;
        }

        const image = selectImage(model, options.slot ?? 0, options.flash, options.palette);

        if (!image) {
            return false;
        }

        const anchor = animation.anchor || model.data.anchor || {
            x: frame.w / 2,
            y: frame.h / 2
        };

        const scale = options.scale ?? 1;
        const scaleY = options.scaleY ?? scale;
        const facing = options.facing === -1 ? -1 : 1;
        const smooth = options.smooth ?? model.data.smooth;

        ctx.save();
        ctx.translate(options.x || 0, options.y || 0);
        ctx.scale(scale * facing, scaleY);

        if (options.alpha !== undefined) {
            ctx.globalAlpha *= options.alpha;
        }

        if (smooth === false) {
            ctx.imageSmoothingEnabled = false;
        }

        ctx.drawImage(
            image,
            frame.x,
            frame.y,
            frame.w,
            frame.h,
            -anchor.x,
            -anchor.y,
            frame.w,
            frame.h);

        ctx.restore();

        emitEvents(
            model,
            state,
            frame.index,
            elapsed,
            options.key ?? options.instance,
            options.events !== false);

        return true;
    }

    window.myakAtlas = {
        loadModel,
        loadManifest,
        draw,
        isReady: (id) => models.has(id),
        getModel: (id) => models.get(id) || null,
        getModels: () => Array.from(models.values())
    };
})();
