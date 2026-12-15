// Палитра сессии из цвета команды: общая для боя и страницы просмотра моделей.
//
// Список пресетов в приложении приходит из TeamColors.cs. Значения ниже —
// запасной набор для статических инструментов и совпадают с Shared-контрактом.
(function () {
    "use strict";

    const defaultPresets = [
        "#1b7fc4",
        "#d9302f",
        "#2f9e44",
        "#facc15",
        "#0e7490",
        "#7048e8",
        "#0f172a",
        "#f8fafc"
    ];

    const names = {
        "#1b7fc4": "Синий",
        "#d9302f": "Красный",
        "#2f9e44": "Зелёный",
        "#facc15": "Жёлтый",
        "#0e7490": "Голубой",
        "#7048e8": "Фиолетовый",
        "#0f172a": "Чёрный",
        "#f8fafc": "Белый"
    };

    function parse(value) {
        const match = /^#([0-9a-f]{3}|[0-9a-f]{6})$/i.exec(String(value || "").trim());

        if (!match) {
            return null;
        }

        let digits = match[1];

        if (digits.length === 3) {
            digits = digits.split("").map((part) => part + part).join("");
        }

        return {
            r: parseInt(digits.slice(0, 2), 16),
            g: parseInt(digits.slice(2, 4), 16),
            b: parseInt(digits.slice(4, 6), 16)
        };
    }

    function mix(value, target, amount) {
        const rgb = parse(value);

        if (!rgb) {
            return value;
        }

        const blend = (channel, goal) => Math.round(channel + (goal - channel) * amount);

        return `rgb(${blend(rgb.r, target.r)}, ${blend(rgb.g, target.g)}, ${blend(rgb.b, target.b)})`;
    }

    function lighten(value, amount) {
        return mix(value, { r: 255, g: 255, b: 255 }, amount);
    }

    function darken(value, amount) {
        return mix(value, { r: 4, g: 18, b: 31 }, amount);
    }

    function relativeLuminance(rgb) {
        const linear = [rgb.r, rgb.g, rgb.b].map((channel) => {
            const value = channel / 255;
            return value <= 0.03928
                ? value / 12.92
                : ((value + 0.055) / 1.055) ** 2.4;
        });

        return 0.2126 * linear[0] + 0.7152 * linear[1] + 0.0722 * linear[2];
    }

    function isLight(value) {
        const rgb = parse(value);

        return rgb ? relativeLuminance(rgb) > 0.68 : false;
    }

    // Светлые аппараты нельзя осветлять дальше: белый корпус потерял бы
    // вторичные тона. Для них крылья и детали затемняются к холодному серому.
    function tones(value) {
        if (isLight(value)) {
            return {
                hide: mix(value, { r: 148, g: 163, b: 184 }, 0.55),
                accent: mix(value, { r: 71, g: 85, b: 105 }, 0.45)
            };
        }

        return {
            hide: lighten(value, 0.55),
            accent: lighten(value, 0.85)
        };
    }

    function lift(value, amount) {
        return isLight(value) ? darken(value, amount) : lighten(value, amount);
    }

    function lab(value) {
        const rgb = parse(value);

        if (!rgb) {
            return [0, 0, 0];
        }

        const linear = [rgb.r, rgb.g, rgb.b].map((channel) => {
            const value = channel / 255;
            return value <= 0.04045
                ? value / 12.92
                : ((value + 0.055) / 1.055) ** 2.4;
        });

        let x = (linear[0] * 0.4124 + linear[1] * 0.3576 + linear[2] * 0.1805) / 0.95047;
        let y = linear[0] * 0.2126 + linear[1] * 0.7152 + linear[2] * 0.0722;
        let z = (linear[0] * 0.0193 + linear[1] * 0.1192 + linear[2] * 0.9505) / 1.08883;
        const f = (channel) => channel > 0.008856
            ? Math.cbrt(channel)
            : 7.787 * channel + 16 / 116;

        x = f(x);
        y = f(y);
        z = f(z);
        return [116 * y - 16, 500 * (x - y), 200 * (y - z)];
    }

    function deltaE(left, right) {
        const a = lab(left);
        const b = lab(right);
        return Math.hypot(a[0] - b[0], a[1] - b[1], a[2] - b[2]);
    }

    // Выбирает самый далёкий по восприятию пресет. CIELAB лучше обычного
    // расстояния по RGB различает жёлтый и белый, красный и оранжевый.
    function pickOpponent(host, presets) {
        let best = presets.find((preset) => preset.toLowerCase() !== String(host).toLowerCase())
            || presets[0];
        let bestDistance = -1;

        for (const preset of presets) {
            if (preset.toLowerCase() === String(host).toLowerCase()) {
                continue;
            }

            const distance = deltaE(host, preset);

            if (distance > bestDistance) {
                best = preset;
                bestDistance = distance;
            }
        }

        return best;
    }

    function createPalette(host) {
        const secondary = tones(host);

        return {
            body: host,
            hide: secondary.hide,
            accent: secondary.accent,
            ink: "rgba(4, 18, 31, 0.82)",
            pilotInk: darken(host, 0.72),
            towerLight: lift(host, 0.3)
        };
    }

    function configure(hostColor, presets) {
        const list = Array.isArray(presets)
            ? presets.filter((value) => parse(value))
            : [];
        const available = list.length >= 2 ? list : defaultPresets;
        const wanted = String(hostColor || "").trim().toLowerCase();
        const host = available.find((value) => value.toLowerCase() === wanted) || available[0];
        const guest = pickOpponent(host, available);

        return { host, guest };
    }

    window.myakTeamColors = {
        defaultPresets,
        names,
        parse,
        mix,
        lighten,
        darken,
        lift,
        tones,
        deltaE,
        pickOpponent,
        createPalette,
        configure
    };
})();
